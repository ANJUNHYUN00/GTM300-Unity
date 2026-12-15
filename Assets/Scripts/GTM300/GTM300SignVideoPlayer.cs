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
        public string CurrentId { get; private set; }
        public GTM300KeywordResult CurrentResult => visible ? active.utterance.result : null;
        internal double Progress => visible && active.video.length > 0 ? active.video.time / active.video.length : 0;
        public int Completed { get; private set; }
        public int Failed { get; private set; }
        public int Superseded { get; private set; }
        public bool Busy => queue.Count != 0;
        public event Action<string> OnSign;

        private sealed class Utterance
        {
            public GTM300KeywordResult result;
            public readonly List<GTM300SignManifestItem> items = new List<GTM300SignManifestItem>();
            public float received = Time.realtimeSinceStartup;
            public float interval;
            public int prepared, finished;
        }

        private sealed class Slot
        {
            public VideoPlayer video;
            public Utterance utterance;
            public GTM300SignManifestItem item;
            public float deadline;
            public bool failed, ended;
        }

        private readonly List<Utterance> queue = new List<Utterance>(MaxUtterances);
        private Slot a, b, active, next;
        private RawImage surface;
        private Material material;
        private Texture2D idle;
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
            if (result.Motions.Length == 0) return; // A caption alone does not cancel a gesture.

            if (Array.Exists(result.Motions, x => x.wordId == GTM300PtLexicon.StopId)) Clear();
            var sentence = new Utterance { result = result };
            foreach (var item in result.Motions)
            {
                if (sentence.items.Count == GTM300PtLexicon.Limit) break;
                if (!File.Exists(Path.Combine(Application.streamingAssetsPath, item.path)))
                {
                    Debug.LogWarning("[GTM300-SIGN] 누락 " + item.wordId);
                    Failed++;
                    continue;
                }
                sentence.items.Add(item);
            }
            if (sentence.items.Count == 0) return;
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

        private void PrepareNext()
        {
            if (next != null) return;
            var sentence = queue.Find(q => q.prepared < q.items.Count);
            if (sentence == null) return;
            next = active == a ? b : a;
            next.utterance = sentence;
            next.item = sentence.items[sentence.prepared++];
            next.failed = next.ended = false;
            next.deadline = Time.realtimeSinceStartup + 6;
            next.video.url = Path.Combine(Application.streamingAssetsPath, next.item.path);
            next.video.Prepare();
        }

        private void Retire(Slot slot)
        {
            slot.video.Stop();
            if (++slot.utterance.finished == slot.utterance.items.Count) queue.Remove(slot.utterance);
            slot.utterance = null;
        }

        private float Speed(Utterance sentence, float now)
        {
            // Change tempo only at neutral boundaries. Give longer, queued phrases
            // a head start, then recover the normal pace on the next fresh phrase.
            float delay = Mathf.Max(0, now - sentence.received - sentence.finished * 1.5f);
            float pressure = queue.Count > 1 ? 1 : Mathf.Clamp01(delay / 1.5f);
            // When three gestures have to fit a short speaking turn, start catching
            // up at the first one, before a visible backlog develops.
            float pace = sentence.items.Count == 3
                ? Mathf.Lerp(1.12f, 1.28f, Mathf.InverseLerp(5.5f, 4, sentence.interval)) : 1;
            return Mathf.Min(2, signingSpeed * Mathf.Lerp(pace, 1.28f, pressure));
        }

        private void Update()
        {
            if (!Busy) return;
            float now = Time.realtimeSinceStartup;
            if (active != null)
            {
                var v = active.video;
                if (!visible && v.texture != null && v.frame >= 0)
                {
                    surface.texture = v.texture;
                    surface.enabled = visible = true;
                    CurrentId = active.item.wordId;
                    OnSign?.Invoke(CurrentId);
                    Debug.Log("[GTM300-SIGN] start " + CurrentId);
                }
                if (visible && idle != null && v.length > 0)
                {
                    // Only blend the neutral lead-in and return. Keep all moving hands sharp.
                    float edge = (float)Math.Min(v.time, v.length-v.time);
                    material.SetFloat("_Motion", Mathf.SmoothStep(0, 1, edge/.08f));
                }
                if (active.ended || active.failed || now > active.deadline)
                {
                    if (visible && active.ended && !active.failed) Completed++;
                    else { Failed++; Debug.LogWarning("[GTM300-SIGN] 재생 실패 " + active.item.wordId); }
                    ResetSurface();
                    Retire(active);
                    active = null;
                }
            }
            if (next != null && (next.failed || (!next.video.isPrepared && now > next.deadline)))
            {
                Debug.LogWarning("[GTM300-SIGN] 준비 실패 " + next.item.wordId);
                Retire(next);
                next = null;
                Failed++;
            }
            if (active == null && next != null && next.video.isPrepared)
            {
                active = next;
                next = null;
                var v = active.video;
                if (v.canSetPlaybackSpeed) v.playbackSpeed = Speed(active.utterance, now);
                active.deadline = now + Mathf.Max(8, (float)v.length * 1.6f + 2);
                v.Play();
            }
            PrepareNext();
        }

        private void ResetSurface()
        {
            visible = false;
            CurrentId = null;
            if (material != null) material.SetFloat("_Motion", 1);
            if (surface != null) { surface.texture = idle; surface.enabled = idle != null; }
            OnSign?.Invoke(null);
        }

        public void Clear()
        {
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
