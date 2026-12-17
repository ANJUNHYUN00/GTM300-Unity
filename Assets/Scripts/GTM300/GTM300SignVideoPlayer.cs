using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Panacea.GTM300
{
    // Keep utterances together while the second muted decoder prepares the next sign.
    public sealed class GTM300SignVideoPlayer : MonoBehaviour
    {
        private const int MaxUtterances = 3; // current + two waiting
        [Range(0.75f, 2f)] public float signingSpeed = 1.45f;
        internal enum Tempo { Adaptive, Steady, Slow }
        internal Tempo Pace { get; set; }
        internal float CurrentSpeed => visible ? active.video.playbackSpeed : 0;
        public GTM300SignCue CurrentCue => visible ? active.cue : null;
        public string CurrentId => CurrentCue?.WordId;
        public GTM300KeywordResult CurrentResult => visible ? active.utterance.result : null;
        // Retain the row across the short decoder handoff within an utterance.
        internal GTM300KeywordResult SigningResult => Busy ? queue[0].result : null;
        internal float MotionWeight { get; private set; }
        internal double Progress => visible && active.video.length > 0 ? active.video.time / active.video.length : 0;
        public int Completed { get; private set; }
        public int Failed { get; private set; }
        internal int Resumes { get; private set; }
        internal int Reopens { get; private set; }
        internal long PresentedFrame => visible ? active.lastFrame : -1;
        internal int Primed { get; private set; }
        internal int PreloadHits { get; private set; }
        internal bool Preloaded => draft != null && draft.parked;
        internal bool CanPreload => isActiveAndEnabled && next == null;
        internal int SpeechPaced { get; private set; }
        internal GTM300OfflineWhisperStt SpeechInput { get; set; }
        public int Superseded { get; private set; }
        public bool Busy => queue.Count != 0;
        public event Action<string> OnSign;
        internal event Action<GTM300KeywordResult> SignCompleted;

        private sealed class Utterance
        {
            public GTM300KeywordResult result;
            public readonly List<GTM300SignCue> items = new List<GTM300SignCue>();
            public float received = Time.realtimeSinceStartup;
            public float interval;
            public int prepared, finished;
        }

        private sealed class Slot
        {
            public VideoPlayer video;
            public Utterance utterance;
            public GTM300SignCue cue;
            public float deadline;
            public bool failed, ended;
            public bool warming, parked, retried, reopening, reopened;
            public long lastFrame, retryFrame;
            public float progressAt, speed;
            public int unchangedUpdates;
        }

        private readonly List<Utterance> queue = new List<Utterance>(MaxUtterances);
        private Slot a, b, active, next, draft;
        private RawImage surface;
        private Material material;
        private Texture2D idle;
        private RenderTexture heldFrame;
        private bool visible;
        private float lastSubmission = float.NegativeInfinity;

        private void Awake()
        {
            var shader = Resources.Load<Shader>("GTM300Avatar");
            if (shader == null) { Debug.LogError("[GTM300-SIGN] Shader missing"); enabled = false; return; }
            material = new Material(shader);
            var go = new GameObject("PT Sign", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(transform, false);
            surface = go.GetComponent<RawImage>();
            surface.material = material;
            surface.raycastTarget = false;
            surface.rectTransform.anchorMin = Vector2.zero;
            surface.rectTransform.anchorMax = Vector2.one;
            surface.rectTransform.offsetMin = surface.rectTransform.offsetMax = Vector2.zero;
            foreach (var image in GetComponentsInChildren<Graphic>(true))
                if (image != surface) image.enabled = false;
            var photo = GetComponent<GTM300PhotoAvatar>();
            if (photo != null) photo.bobAmplitude = 0;
            try
            {
                idle = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!idle.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath,
                    "SignVideos/PT/idle.png")), true)) throw new InvalidDataException("idle.png");
                idle.wrapMode = TextureWrapMode.Clamp;
                material.SetTexture("_Rest", idle);
                surface.texture = idle;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GTM300-SIGN] 대기 이미지 누락 " + e.Message);
                Destroy(idle);
                idle = null;
                surface.enabled = false;
            }
            a = CreateSlot();
            b = CreateSlot();
        }

        private Slot CreateSlot()
        {
            var video = gameObject.AddComponent<VideoPlayer>();
            var slot = new Slot { video = video };
            video.playOnAwake = false;
            video.isLooping = false;
            video.audioOutputMode = VideoAudioOutputMode.None;
            video.source = VideoSource.Url;
            video.renderMode = VideoRenderMode.APIOnly;
            video.waitForFirstFrame = true;
            video.errorReceived += (_, error) =>
            {
                slot.failed = true;
                Debug.LogWarning("[GTM300-SIGN] " + error);
            };
            video.loopPointReached += _ => slot.ended = true;
            return slot;
        }

        public void Submit(GTM300KeywordResult result)
        {
            if (!isActiveAndEnabled) return;
            if (result == null || result.CancelSigns) { Clear(); return; }
            if (result.Motions.Length == 0) { CancelPreload(); return; } // Keep committed gestures.

            if (Array.Exists(result.Motions, x => x.WordId == GTM300PtLexicon.StopId))
            {
                if (Busy)
                {
                    Debug.Log($"[GTM300-SIGN] stop interrupted {CurrentId} progress={Progress:F2}");
                    Clear();
                }
                else lastSubmission = float.NegativeInfinity;
            }
            var sentence = new Utterance { result = result };
            foreach (var cue in result.Motions)
            {
                if (sentence.items.Count == GTM300PtLexicon.Limit) break;
                if (!File.Exists(Path.Combine(Application.streamingAssetsPath, cue.Item.path)))
                {
                    Debug.LogWarning("[GTM300-SIGN] 누락 " + cue.WordId);
                    Failed++;
                    continue;
                }
                sentence.items.Add(cue);
            }
            if (sentence.items.Count == 0) { CancelPreload(); return; }
            sentence.interval = sentence.received - lastSubmission;
            lastSubmission = sentence.received;
            if (queue.Count == MaxUtterances)
            {
                // Sustained overload: keep the current sentence intact, retire the oldest
                // unstarted one as a unit, and never silently drop a word in the middle.
                var stale = queue[1];
                if (next?.utterance == stale) { next.video.Stop(); next = null; }
                queue.RemoveAt(1);
                Superseded += stale.items.Count - stale.finished;
                Debug.LogWarning("[GTM300-SIGN] 대기 문장 교체, 누적 생략 " + Superseded);
            }
            queue.Add(sentence);
            PrepareNext();
        }

        // Borrow only an unused decoder. A draft has no utterance, cannot be
        // presented and never competes with the next confirmed word.
        internal void Preload(GTM300SignCue cue)
        {
            if (!CanPreload) return;
            if (draft != null && draft.cue.WordId == cue?.WordId && !draft.failed && !draft.ended) return;
            CancelPreload();
            if (cue == null || !File.Exists(Path.Combine(Application.streamingAssetsPath, cue.Item.path))) return;
            draft = active == a ? b : a;
            Prepare(draft, cue, null);
        }

        internal void CancelPreload()
        {
            if (draft != null && draft.video != null) draft.video.Stop();
            draft = null;
        }

        private static void Prepare(Slot slot, GTM300SignCue cue, Utterance sentence)
        {
            slot.utterance = sentence;
            slot.cue = cue;
            slot.failed = slot.ended = slot.warming = slot.parked = slot.retried = false;
            slot.reopening = slot.reopened = false;
            slot.lastFrame = -1;
            slot.unchangedUpdates = 0;
            slot.deadline = Time.realtimeSinceStartup + 6;
            slot.video.url = Path.Combine(Application.streamingAssetsPath, cue.Item.path);
            slot.video.Prepare();
        }

        private void PrepareNext()
        {
            if (next != null) return;
            var sentence = queue.Find(q => q.prepared < q.items.Count);
            if (sentence == null) return;
            var cue = sentence.items[sentence.prepared++];
            if (draft != null && draft.cue.WordId == cue.WordId && !draft.failed && !draft.ended &&
                Time.realtimeSinceStartup < draft.deadline)
            {
                // Reuse only the decoder. All offsets and labels come from the final text.
                next = draft;
                draft = null;
                next.utterance = sentence;
                next.cue = cue;
                PreloadHits++;
                return;
            }
            CancelPreload();
            next = active == a ? b : a;
            Prepare(next, cue, sentence);
        }

        private void Retire(Slot slot)
        {
            slot.video.Stop();
            if (++slot.utterance.finished == slot.utterance.items.Count) queue.Remove(slot.utterance);
            slot.utterance = null;
        }

        private float Speed(Utterance sentence, float now)
        {
            // A reader who chose a fixed pace should never have to chase the
            // backlog. Sample the choice only at the start of a new sign.
            if (Pace == Tempo.Steady) return signingSpeed;
            if (Pace == Tempo.Slow) return signingSpeed * .8f;
            // Change tempo only at neutral boundaries. Give longer, queued phrases
            // a head start, then recover the normal pace on the next fresh phrase.
            float delay = Mathf.Max(0, now - sentence.received - sentence.finished * 1.5f);
            float pressure = queue.Count > 1 ? 1 : Mathf.Clamp01(delay / 1.5f);
            // When three gestures have to fit a short speaking turn, start catching
            // up at the first one, before a visible backlog develops.
            float pace = sentence.items.Count == 3
                ? Mathf.Lerp(1.12f, 1.28f, Mathf.InverseLerp(5.5f, 4, sentence.interval)) : 1;
            // The next voice can already be in the microphone buffer before
            // its caption arrives. Adjust only at a gesture boundary. A partial
            // transcript never enqueues a sign or cancels one in progress.
            bool speaking = sentence.items.Count > 1 && SpeechInput != null && SpeechInput.SpeechUnderway;
            if (speaking)
            {
                SpeechPaced++;
                pace = Mathf.Max(pace, 1.24f);
            }
            // Three consecutive gestures can outlast a short spoken instruction.
            // Reserve the higher ceiling for this overlap, never change speed mid-sign.
            if (sentence.items.Count == 3 && (speaking || queue.Count > 1))
                return Mathf.Min(2, signingSpeed * 1.38f);
            return Mathf.Min(2, signingSpeed * Mathf.Lerp(pace, 1.28f, pressure));
        }

        private static void SetClock(Slot slot, float speed)
        {
            // Silent, independent clips. Avoid catch-up seeks in the middle
            // of a gesture when a render frame arrives late.
            var video = slot.video;
            if (video.canSetSkipOnDrop && video.skipOnDrop) video.skipOnDrop = false;
            if (video.canSetPlaybackSpeed && !Mathf.Approximately(video.playbackSpeed, speed))
                video.playbackSpeed = speed;
            slot.speed = video.playbackSpeed;
        }

        // Prepare() opens the decoder, but its texture may still be empty. Decode
        // the first frame off screen while the preceding gesture is playing.
        private void Warm(Slot slot)
        {
            if (slot == null || slot.failed || slot.parked || !slot.video.isPrepared) return;
            var video = slot.video;
            if (!slot.warming)
            {
                slot.warming = true;
                // Keep the same clock rate when parking the next word of
                // this utterance. Re-evaluate the pace at the actual handoff.
                SetClock(slot, active != null && slot.utterance == active.utterance
                    ? active.speed : signingSpeed);
                video.Play();
                return;
            }
            if (video.frame < 0 || video.texture == null) return;
            video.Pause();
            slot.parked = true;
        }

        private void PresentFrame(float now)
        {
            var v = active.video;
            if (active.reopening)
            {
                if (!v.isPrepared) return;
                active.reopening = false;
                SetClock(active, active.speed);
                if (v.canSetTime && active.lastFrame >= 0) v.frame = active.lastFrame;
                v.Play();
                return;
            }
            long frame = v.frame;
            if (v.texture == null || frame < 0 || frame < active.lastFrame) return;
            if (frame > active.lastFrame)
            {
                active.lastFrame = frame;
                active.progressAt = now;
                active.unchangedUpdates = 0;
                // A separate interruption after sustained playback gets its
                // own quick retry. A frozen decoder cannot reset this budget.
                if (active.retried && frame-active.retryFrame >= 6)
                    active.retried = active.reopened = false;
                if (heldFrame != null)
                {
                    surface.texture = v.texture;
                    ReleaseHeldFrame();
                }
            }
            // Blend only the short neutral edges. A single decoded pose drives
            // the avatar and all three highlights, including after a restart.
            float edge = v.frameCount > 1 ? Mathf.Min(frame, (long)v.frameCount - 1 - frame) : frame;
            MotionWeight = idle == null ? 1 : Mathf.SmoothStep(0, 1, edge / Mathf.Max(1, v.frameRate * .11f));
            material.SetFloat("_Motion", MotionWeight);
            if (visible) return;
            surface.texture = v.texture;
            surface.enabled = visible = true;
            OnSign?.Invoke(CurrentId);
            Debug.Log("[GTM300-SIGN] start " + CurrentId);
            if (GTM300PtSmoke.Requested)
                Debug.Log($"[PT-PLAY] id={CurrentId} offset={now-active.utterance.received:F3} speed={v.playbackSpeed:F2} frame={frame} skip={v.skipOnDrop}");
        }

        private void CheckProgress(float now)
        {
            var v = active.video;
            float still = now - active.progressAt;
            // Some decoders present the last frame without reporting the loop
            // point. Never infer completion from elapsed wall time alone.
            if (visible && v.frameCount > 1 && active.lastFrame >= (long)v.frameCount-1)
            {
                if (still >= .08f) active.ended = true;
                return;
            }
            // Distinguish a paused decoder from an unchanged video frame.
            // Don't perform a destructive seek on the first render update
            // after a long Unity frame. Allow extra time for a cold start.
            if (active.reopened)
            {
                if (still >= 1.5f) active.failed = true;
                return;
            }
            if (!visible)
            {
                if (still < .65f) return;
            }
            else if (!v.isPaused)
            {
                float budget = Mathf.Clamp(5f / Mathf.Max(1, v.frameRate*active.speed), .14f, .30f);
                if (++active.unchangedUpdates < 3 || still < budget) return;
            }
            active.unchangedUpdates = 0;
            if (active.retried)
            {
                // Play() alone can leave a decoder frozen. Reopen the same
                // slot once, keeping the last pose and highlight until the
                // decoder advances. Never enqueue the word or fire OnSign twice.
                if (visible && surface.texture != null)
                {
                    heldFrame = RenderTexture.GetTemporary(surface.texture.width, surface.texture.height, 0);
                    Graphics.Blit(surface.texture, heldFrame);
                    surface.texture = heldFrame;
                }
                Reopens++;
                Debug.LogWarning($"[GTM300-SIGN] reopen {active.cue.WordId} frame={active.lastFrame} still={still:F3}");
                active.reopening = active.reopened = true;
                active.progressAt = now;
                v.Stop();
                v.Prepare();
                return;
            }
            active.retried = true;
            active.retryFrame = active.lastFrame;
            active.progressAt = now;
            Resumes++;
            Debug.LogWarning($"[GTM300-SIGN] resume {active.cue.WordId} frame={active.lastFrame} still={still:F3} paused={v.isPaused}");
            if (v.isPlaying) v.Pause();
            SetClock(active, active.speed);
            v.Play();
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (draft != null)
            {
                if (draft.failed || draft.ended || now >= draft.deadline) CancelPreload();
                else Warm(draft);
            }
            if (!Busy) return;
            if (active != null)
            {
                if (!active.failed) PresentFrame(now);
                if (!active.failed && !active.ended) CheckProgress(now);
                if (active.ended || active.failed || now > active.deadline)
                {
                    if (visible && active.ended && !active.failed)
                    {
                        Completed++;
                        SignCompleted?.Invoke(active.utterance.result);
                    }
                    else { Failed++; Debug.LogWarning("[GTM300-SIGN] 재생 실패 " + active.cue.WordId); }
                    ResetSurface();
                    Retire(active);
                    active = null;
                }
            }
            if (next != null && (next.failed || (!next.video.isPrepared && now > next.deadline)))
            {
                Debug.LogWarning("[GTM300-SIGN] 준비 실패 " + next.cue.WordId);
                Retire(next);
                next = null;
                Failed++;
            }
            if (active != null) Warm(next);
            else if (next != null && next.video.isPrepared)
            {
                active = next;
                next = null;
                var v = active.video;
                SetClock(active, Speed(active.utterance, now));
                active.progressAt = now;
                active.deadline = now + Mathf.Max(8, (float)v.length * 1.6f + 2);
                if (active.parked)
                {
                    Primed++;
                    PresentFrame(now);
                }
                if (!active.warming || active.parked) v.Play();
            }
            PrepareNext();
        }

        private void ReleaseHeldFrame()
        {
            if (heldFrame == null) return;
            RenderTexture.ReleaseTemporary(heldFrame);
            heldFrame = null;
        }

        private void ResetSurface()
        {
            visible = false;
            MotionWeight = 0;
            if (material != null) material.SetFloat("_Motion", 1);
            if (surface != null) { surface.texture = idle; surface.enabled = idle != null; }
            ReleaseHeldFrame();
            OnSign?.Invoke(null);
        }

        public void Clear()
        {
            CancelPreload();
            queue.Clear();
            lastSubmission = float.NegativeInfinity;
            ResetSurface();
            if (active != null && active.video != null) active.video.Stop();
            if (next != null && next.video != null) next.video.Stop();
            if (a != null) a.utterance = null;
            if (b != null) b.utterance = null;
            active = next = null;
        }

        private void OnDisable() => Clear();
        private void OnDestroy()
        {
            if (idle != null) Destroy(idle);
            if (material != null) Destroy(material);
        }
    }
}
