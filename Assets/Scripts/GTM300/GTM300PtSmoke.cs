using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace Panacea.GTM300
{
    // Opt-in Windows player integration test. No microphone or saved-layout writes.
    public sealed class GTM300PtSmoke : MonoBehaviour
    {
        public static bool Requested { get; } = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtSmoke") >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Requested) new GameObject("PT Playback Test").AddComponent<GTM300PtSmoke>();
        }

        private bool rendered = true;
        private bool demosPassed = true;
        internal static void RenderFrame(Texture2D frame, Canvas desktop = null)
        {
            // A hidden Windows player can skip presentation. Render the same world-space
            // canvases from the active camera to a readable surface.
            var camera = desktop != null ? GameObject.Find("ARCamera").GetComponent<Camera>() :
                GameObject.Find("EyeLeft")?.GetComponent<Camera>() ?? Camera.main;
            var previous = RenderTexture.active;
            var original = camera.targetTexture;
            var target = RenderTexture.GetTemporary(frame.width, frame.height, 24);
            Camera overlay = null;
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                // ScreenSpaceOverlay is not part of a hidden player's back
                // buffer. Composite it in pixel space after the calibrated PC
                // view so the off-axis lens shift never moves the guide.
                if (desktop != null)
                {
                    overlay = new GameObject("PT guide capture").AddComponent<Camera>();
                    overlay.enabled = false;
                    overlay.targetTexture = target;
                    overlay.clearFlags = CameraClearFlags.Depth;
                    overlay.orthographic = true;
                    overlay.orthographicSize = frame.height*.5f;
                    overlay.transform.position = Vector3.back*100;
                    overlay.farClipPlane = 2;
                    desktop.renderMode = RenderMode.ScreenSpaceCamera;
                    desktop.worldCamera = overlay;
                    desktop.planeDistance = 1;
                    Canvas.ForceUpdateCanvases();
                    overlay.Render();
                }
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0,0,target.width,target.height), 0,0);
                frame.Apply();
            }
            finally
            {
                if (desktop != null)
                {
                    desktop.worldCamera = null;
                    desktop.renderMode = RenderMode.ScreenSpaceOverlay;
                }
                if (overlay != null)
                {
                    overlay.targetTexture = null;
                    Destroy(overlay.gameObject);
                }
                camera.targetTexture = original;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            var frame = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            RenderFrame(frame);
            File.WriteAllBytes(path, frame.EncodeToPNG());
            var pixels = frame.GetPixels32();
            int top = 0, bottom = 0;
            for (int i = 0; i < pixels.Length; i += 9)
            {
                if (pixels[i].g < 75) continue;
                if (i < pixels.Length * .36f) bottom++;
                else top++;
            }
            Debug.Log($"[PT-TEST] {Path.GetFileName(path)} top={top} bottom={bottom}");
            rendered &= top > 100 && bottom > 100;
            Destroy(frame);
        }

        private IEnumerator Start()
        {
            // A hidden player has no display vblank and can otherwise run thousands
            // of UI checks per second, competing with the local speech worker.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            string folder = Path.Combine(Application.dataPath, "..", "PTChecks");
            Directory.CreateDirectory(folder);
            var args = Environment.GetCommandLineArgs();
            bool preview = Array.IndexOf(args, "-gtmPtPreview") >= 0;
            bool early = Array.IndexOf(args, "-gtmPtWelcomeEarly") >= 0;
            if (preview || early) yield return null;
            else yield return new WaitForSecondsRealtime(GTM300Welcome.Duration+.1f);
            var tuner = FindObjectOfType<GTM300RuntimeTuner>();
            if (tuner != null) tuner.ResetToDefault();
            var speech = FindObjectOfType<GTM300KoreanSpeechCaption>();
            var signs = FindObjectOfType<GTM300SignVideoPlayer>();
            if (speech == null || signs == null) { Debug.LogError("[PT-TEST] scene missing"); Application.Quit(2); yield break; }
            if (early)
            {
                var initialHud = speech.GetComponent<GTM300GlassHud>();
                bool earlyOk = initialHud.ShowingWelcome;
                speech.ReportOfflineListening("test");
                earlyOk &= initialHud.ShowingWelcome;
                speech.ReportOfflinePartial("플랭크 10초");
                earlyOk &= !initialHud.ShowingWelcome && speech.captionText.text == "플랭크 10초" && !signs.Busy;
                speech.PublishOfflineResult(GTM300PtLexicon.Phrases[3]);
                earlyOk &= signs.Busy && !initialHud.ShowingWelcome;
                yield return new WaitForSecondsRealtime(.5f);
                earlyOk &= signs.CurrentId == "57" && !initialHud.ShowingWelcome &&
                      signs.GetComponent<CanvasGroup>().alpha == 1 &&
                      speech.captionText.transform.parent.GetComponent<CanvasGroup>().alpha == 1;
                speech.ResetCaption();
                earlyOk &= !signs.Busy && !initialHud.ShowingWelcome;
                Debug.Log($"[PT-WELCOME] early={earlyOk}");
                Application.Quit(earlyOk ? 0 : 14);
                yield break;
            }
            if (preview)
            {
                yield return RecordPreview(speech, signs, folder);
                yield break;
            }
            if (Array.IndexOf(args, "-gtmPtPreload") >= 0)
            {
                yield return TestPreload(speech, signs);
                yield break;
            }
            if (Array.IndexOf(args, "-gtmPtTempo") >= 0)
            {
                yield return TestTempo(tuner, speech, signs);
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtRecovery") >= 0)
            {
                yield return CheckRecovery(speech, signs);
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtAllClips") >= 0)
            {
                yield return CheckAllClips(speech, signs);
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtFit") >= 0)
            {
                yield return CheckFit(tuner, speech, signs, folder);
                yield break;
            }
            if (Array.IndexOf(args, "-gtmPtLatency") >= 0 || Array.IndexOf(args, "-gtmPtField") >= 0)
            {
                yield return GTM300PtLatency.Run(speech, signs, folder);
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtQueue") >= 0)
            {
                yield return TestQueue(speech, signs);
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtSync") >= 0)
            {
                yield return TestSync(speech, signs, folder);
                yield break;
            }
            if (Array.IndexOf(args, "-gtmPtPhrases") >= 0)
            {
                yield return TestDemos(speech, signs, true);
                Application.Quit(demosPassed ? 0 : 3);
                yield break;
            }
            yield return Capture(Path.Combine(folder, "idle.png"));
            yield return new WaitForSecondsRealtime(.5f);
            var observed = new List<string>();
            void Record(string id) { if (id != null) observed.Add(id); }
            signs.OnSign += Record;
            string wav = Path.Combine(folder, "test3.wav");
            bool audio = File.Exists(wav);
            if (audio)
            {
                using (var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(wav).AbsoluteUri, AudioType.WAV))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success) { Debug.LogError("[PT-TEST] wav failed"); Application.Quit(4); yield break; }
                    var clip = DownloadHandlerAudioClip.GetContent(request);
                    float before = Time.realtimeSinceStartup;
                    speech.offlineWhisper.TestAudio(clip);
                    while (speech.offlineWhisper.HasPendingAudio && Time.realtimeSinceStartup-before < 25) yield return null;
                    Debug.Log($"[PT-TEST] audio {Time.realtimeSinceStartup-before:F2}s {speech.LastRecognizedText}");
                    Destroy(clip);
                }
            }
            else speech.ShowExample(3);
            float limit = Time.realtimeSinceStartup + 32;
            int shots = 0;
            while (signs.Busy && Time.realtimeSinceStartup < limit)
            {
                if (observed.Count > shots && signs.Progress >= .45)
                {
                    shots = observed.Count;
                    yield return Capture(Path.Combine(folder, "word" + shots + ".png"));
                }
                yield return null;
            }
            bool ok = signs.Completed == 3 && signs.Failed == 0 && string.Join(",",observed) == "67,55,69"
                && speech.captionText.text == (audio ? speech.LastRecognizedText : GTM300PtLexicon.Phrases[2]);
            signs.OnSign -= Record;
            speech.ShowExample(13);
            ok &= !signs.Busy && speech.captionText.text == GTM300PtLexicon.Phrases[12];
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture(Path.Combine(folder, "caption.png"));
            speech.PublishOfflineResult(GTM300PtLexicon.Phrases[6]);
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture(Path.Combine(folder, "history.png"));
            speech.ShowExample(7);
            yield return Capture(Path.Combine(folder, "twoLines.png"));
            var hud = speech.GetComponent<GTM300GlassHud>();
            hud.SetMode(true);
            yield return Capture(Path.Combine(folder, "keywords.png"));
            hud.SetMode(false);
            speech.ResetCaption();
            ok &= rendered && shots == 3;
            Debug.Log($"[PT-TEST] success={ok} completed={signs.Completed} failed={signs.Failed} sequence={string.Join(",",observed)}");
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtSuite") >= 0)
                yield return TestSentences(speech, signs, folder);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtDemos") >= 0)
                yield return TestDemos(speech, signs);
            yield return new WaitForSecondsRealtime(.5f);
            Application.Quit(ok && demosPassed ? 0 : 3);
        }

        // Opt-in preview from the eye camera only. Use actual presentation times
        // so a slower readback never changes the apparent signing speed.
        private IEnumerator RecordPreview(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs, string folder)
        {
            Application.targetFrameRate = 30;
            string path = Path.Combine(folder, "preview-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            Directory.CreateDirectory(path);
            var frame = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            var sync = new GTM300PtSyncCheck();
            StartCoroutine(sync.Watch(speech, signs));
            var end = new WaitForEndOfFrame();
            int count = 0;
            bool first = false, second = false;
            double start = Time.realtimeSinceStartupAsDouble, previous = start, done = double.PositiveInfinity;
            var hud = speech.GetComponent<GTM300GlassHud>();
            bool appeared = hud.ShowingWelcome;
            double shown = -1;
            using (var output = new StreamWriter(Path.Combine(path, "frames.ffconcat")))
            {
                output.WriteLine("ffconcat version 1.0");
                while (Time.realtimeSinceStartupAsDouble-start < 20)
                {
                    yield return end;
                    double now = Time.realtimeSinceStartupAsDouble;
                    RenderFrame(frame);
                    if (shown < 0 && !hud.ShowingWelcome) shown = now-start;
                    string name = $"{count:D4}.jpg";
                    File.WriteAllBytes(Path.Combine(path, name), frame.EncodeToJPG(97));
                    if (count > 0) output.WriteLine(FormattableString.Invariant($"duration {now-previous:F6}"));
                    output.WriteLine("file " + name);
                    output.WriteLine("option framerate 1000");
                    previous = now;
                    count++;
                    if (!first && shown >= 0 && now-start >= shown+.5) { first = true; speech.ShowExample(3); }
                    if (!second && signs.CurrentId == "69" && signs.Progress > .58)
                    { second = true; speech.ShowExample(4); }
                    if (second && !signs.Busy) done = Math.Min(done, now);
                    if (now-done > .65) break;
                }
            }
            Destroy(frame);
            bool welcomeOk = appeared && shown > .75 && shown < GTM300Welcome.Duration+.25 && !hud.ShowingWelcome;
            Debug.Log($"[PT-WELCOME] success={welcomeOk} seconds={shown:F3}");
            bool ok = sync.Finish(5, true) && signs.Completed == 5 && !signs.Busy && signs.Failed == 0 && welcomeOk;
            Debug.Log($"[PT-PREVIEW] success={ok} frames={count} seconds={previous-start:F2}");
            Application.Quit(ok ? 0 : 11);
        }

        // Test the actual active decoder, never the preloaded slot. Time the
        // first advancing source frame after recovery, not the call to Play().
        internal sealed class Interruption
        {
            private readonly string word;
            private readonly double position;
            private readonly bool reopen, freeze;
            private float started, speed;
            private long frozenFrame;
            private GTM300SignCue frozenCue;
            private int resumes, reopens, attempts;
            private float recoveredMs = -1;

            internal Interruption(string word, double position, bool reopen, bool freeze)
            {
                this.word = word;
                this.position = position;
                this.reopen = reopen;
                this.freeze = freeze;
            }

            internal bool Matches(GTM300SignCue cue, long frame) => cue == frozenCue && frame == frozenFrame;

            internal void Tick(GTM300SignVideoPlayer signs)
            {
                if (recoveredMs >= 0 || signs.CurrentId != word || signs.Progress < position) return;
                if (attempts == 0 || (reopen && attempts == 1 && signs.Resumes > resumes))
                {
                    var surface = signs.transform.Find("PT Sign").GetComponent<UnityEngine.UI.RawImage>();
                    var video = signs.GetComponents<VideoPlayer>().FirstOrDefault(v => v.texture == surface.texture);
                    if (video == null) return;
                    if (attempts == 0)
                    {
                        started = Time.realtimeSinceStartup;
                        speed = signs.CurrentSpeed;
                        resumes = signs.Resumes;
                        reopens = signs.Reopens;
                    }
                    frozenCue = signs.CurrentCue;
                    frozenFrame = signs.PresentedFrame;
                    if (freeze) video.playbackSpeed = 0;
                    else video.Pause();
                    attempts++;
                    return;
                }
                if (signs.Resumes == resumes+1 && signs.Reopens == reopens+(reopen ? 1 : 0) &&
                    signs.PresentedFrame > frozenFrame && Mathf.Abs(signs.CurrentSpeed-speed) < .01f)
                    recoveredMs = (Time.realtimeSinceStartup-started)*1000;
            }

            internal bool Finish()
            {
                bool ok = attempts == (reopen ? 2 : 1) && recoveredMs > 0 && recoveredMs < (reopen ? 750 : 400);
                Debug.Log($"[PT-STALL] success={ok} word={word} freeze={freeze} attempts={attempts} recoveredMs={recoveredMs:F1}");
                return ok;
            }
        }

        private IEnumerator CheckRecovery(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
        {
            var events = new List<string>();
            void Record(string id) { if (id != null) events.Add(id); }
            signs.OnSign += Record;
            var sync = new GTM300PtSyncCheck();
            StartCoroutine(sync.Watch(speech, signs));
            var surface = signs.transform.Find("PT Sign").GetComponent<UnityEngine.UI.RawImage>();
            var rest = surface.texture;
            speech.ShowExample(4);
            float limit = Time.realtimeSinceStartup + 15;
            bool reopen = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtReopen") >= 0;
            bool freeze = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtFreeze") >= 0;
            var interruption = new Interruption("46", .3, reopen, freeze);
            sync.IsForcedHold = interruption.Matches;
            while (signs.Busy && Time.realtimeSinceStartup < limit)
            {
                interruption.Tick(signs);
                yield return null;
            }
            signs.OnSign -= Record;
            bool ok = sync.Finish(2) && signs.Reopens == (reopen ? 1 : 0) &&
                      !signs.Busy && signs.Failed == 0 &&
                      signs.Completed == 2 && signs.Resumes == 1 && string.Join(",",events) == "57,46" &&
                      surface.texture == rest && rest != null && signs.MotionWeight == 0;
            ok &= interruption.Finish();
            Debug.Log($"[PT-RECOVERY] success={ok} resumes={signs.Resumes} reopens={signs.Reopens} completed={signs.Completed}");
            Application.Quit(ok ? 0 : 9);
        }

        private IEnumerator CheckAllClips(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
        {
            var items = new GTM300PtLexicon(Application.streamingAssetsPath).Items.Where(x => x.HasMotion).ToArray();
            var sync = new GTM300PtSyncCheck { KeywordsOnly = true };
            var hud = speech.GetComponent<GTM300GlassHud>();
            hud.SetMode(true);
            var played = new List<string>();
            void Record(string id) { if (id != null) played.Add(id); }
            signs.OnSign += Record;
            StartCoroutine(sync.Watch(speech, signs));
            bool ok = items.Length >= 54;
            for (int i = 0; i < items.Length; i += 3)
            {
                var group = items.Skip(i).Take(3).ToArray();
                var labels = group.Select(x => x.label).ToList();
                var cues = group.Select((x,k) => new GTM300SignCue(x,k,0,0)).ToArray();
                hud.Keywords(new GTM300KeywordResult(string.Join(" ",labels), labels, cues));
                float limit = Time.realtimeSinceStartup + 25;
                while (signs.Busy && Time.realtimeSinceStartup < limit) yield return null;
                if (signs.Busy) { ok = false; break; }
            }
            signs.OnSign -= Record;
            ok &= sync.Finish(items.Length) && signs.Failed == 0 && signs.Completed == items.Length &&
                  played.SequenceEqual(items.Select(x => x.wordId));
            Debug.Log($"[PT-CLIPS] success={ok} completed={signs.Completed} primed={signs.Primed} resumes={signs.Resumes}");
            Application.Quit(ok ? 0 : 10);
        }

        private IEnumerator TestSync(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs, string folder)
        {
            var sync = new GTM300PtSyncCheck();
            var hud = speech.GetComponent<GTM300GlassHud>();
            var text = speech.captionText;
            var header = text.transform.parent.Find("Previous").GetComponent<UnityEngine.UI.Text>();
            bool ok = true;
            StartCoroutine(sync.Watch(speech, signs));
            IEnumerator WaitForCue(string id)
            {
                float limit = Time.realtimeSinceStartup + 8;
                while ((signs.CurrentId != id || signs.Progress < .25) && Time.realtimeSinceStartup < limit) yield return null;
                ok &= signs.CurrentId == id && signs.MotionWeight > 0;
            }

            speech.PublishOfflineResult("좋아요, · 5개ㆍ남았어요. 조금만•더!");
            yield return WaitForCue("55");
            yield return Capture(Path.Combine(folder, "synced.png"));
            ok &= text.text == GTM300PtLexicon.Phrases[2];
            speech.ReportOfflinePartial("플랭크 · 10초");
            yield return Capture(Path.Combine(folder, "partial.png"));
            ok &= text.text == "플랭크 10초" && header.text.Contains("5개 남음");
            speech.RestoreFinal();
            yield return null;
            ok &= text.text == GTM300PtLexicon.Phrases[2] && !header.text.Contains("이전 수어");

            yield return WaitForCue("69");
            speech.ReportOfflinePartial("플랭크 10초 남았어요");
            float until = Time.realtimeSinceStartup + 1;
            while (!signs.Preloaded && Time.realtimeSinceStartup < until) yield return null;
            ok &= signs.CurrentId == "69" && signs.Preloaded;
            speech.PublishOfflineResult(GTM300PtLexicon.Phrases[3]);
            ok &= signs.PreloadHits == 1;
            yield return Capture(Path.Combine(folder, "overlap.png"));
            ok &= text.text == GTM300PtLexicon.Phrases[3] && header.text == "이전 수어   조금 더";
            hud.SetMode(true);
            sync.KeywordsOnly = true;
            yield return Capture(Path.Combine(folder, "focused.png"));
            ok &= text.text == "" && header.text == "";
            yield return WaitForCue("57");
            hud.SetMode(false);
            sync.KeywordsOnly = false;
            yield return null;
            ok &= text.text == GTM300PtLexicon.Phrases[3] && header.text == GTM300PtLexicon.Phrases[2];
            // An identical new transcript cannot inherit the previous one's emphasis.
            speech.PublishOfflineResult(GTM300PtLexicon.Phrases[3]);
            yield return null;
            ok &= header.text.Contains("10초 남음");
            speech.ShowExample(19);
            yield return WaitForCue("75");
            speech.ResetCaption();
            yield return null;
            ok &= !signs.Busy && header.text == "" && signs.Failed == 0;
            ok &= sync.Finish(5, true) && rendered;
            Debug.Log($"[PT-SYNC-TEST] success={ok}");
            Application.Quit(ok ? 0 : 7);
        }

        private IEnumerator CheckFit(GTM300RuntimeTuner tuner, GTM300KoreanSpeechCaption speech,
                                     GTM300SignVideoPlayer signs, string folder)
        {
            var left = GameObject.Find("EyeLeft")?.GetComponent<Camera>();
            var right = GameObject.Find("EyeRight")?.GetComponent<Camera>();
            if (tuner == null || left == null || right == null) { Application.Quit(8); yield break; }
            speech.ShowExample(7);
            Canvas.ForceUpdateCanvases();
            var desktop = GameObject.Find("ARCamera").GetComponent<Camera>();
            int checkedViews = 0, errors = 0, pcViews = 0;
            float pcMargin = 1;
            float margin = 1, handGap = 1;
            var corners = new Vector3[4];
            float CaptionClearance(Camera camera)
            {
                // Sample both ends of the fingertip envelope against the
                // projected caption edge. Optical calibration can tilt this line.
                ((RectTransform)tuner.captionObject).GetWorldCorners(corners);
                Vector2 leftTop = camera.WorldToViewportPoint(corners[1]);
                Vector2 rightTop = camera.WorldToViewportPoint(corners[2]);
                if (rightTop.x <= leftTop.x) return -1;
                ((RectTransform)tuner.avatarObject).GetWorldCorners(corners);
                float clearance = 1;
                for (int i = 0; i < 2; i++)
                {
                    var point = corners[0] + (corners[3]-corners[0]) * (i == 0 ? .06f : .84f)
                                            + (corners[1]-corners[0]) * .06f;
                    Vector2 p = camera.WorldToViewportPoint(point);
                    float t = (p.x-leftTop.x)/(rightTop.x-leftTop.x);
                    clearance = Mathf.Min(clearance, p.y-Mathf.LerpUnclamped(leftTop.y, rightTop.y, t));
                }
                return clearance;
            }
            float Bounds(Camera camera, Transform target, Rect region, float leftAllowance = 0)
            {
                var rect = (RectTransform)target;
                rect.GetWorldCorners(corners);
                float inset = 1;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 world = corners[0] + (corners[3]-corners[0]) * (i < 2 ? region.xMin : region.xMax)
                        + (corners[1]-corners[0]) * (i == 1 || i == 2 ? region.yMax : region.yMin);
                    var p = camera.WorldToViewportPoint(world);
                    if (p.z < camera.nearClipPlane || p.z > camera.farClipPlane) return -1;
                    inset = Mathf.Min(inset, Mathf.Min(p.x + leftAllowance, 1-p.x), Mathf.Min(p.y, 1-p.y));
                }
                return inset;
            }
            foreach (GTM300EyeMode eyes in Enum.GetValues(typeof(GTM300EyeMode)))
            {
                // Include independently adjusted positions, especially a low
                // avatar facing a high caption in the opposite screen corner.
                for (int opposite = 0; opposite <= 1; ++opposite)
                for (int x = 0; x < 5; x++)
                for (int y = 0; y < 5; y++)
                for (int size = 0; size < 5; size++)
                {
                    tuner.TestLayout(eyes, x, y, size, opposite == 1);
                    float pc = Mathf.Min(Bounds(desktop, tuner.captionObject, new Rect(0,0,1,1)),
                                         Bounds(desktop, tuner.avatarObject, Rect.MinMaxRect(.06f,.06f,.84f,.89f)));
                    pcMargin = Mathf.Min(pcMargin, pc);
                    pcViews++;
                    if (pc < .025f && ++errors <= 5)
                        Debug.LogWarning($"[PT-FIT] Desktop {eyes} x={x} y={y} size={size} opposite={opposite} margin={pc:F3}");
                    foreach (var camera in new[] { left, right })
                    {
                        if (!camera.enabled) continue;
                        checkedViews++;
                        float caption = Bounds(camera, tuner.captionObject, new Rect(0,0,1,1));
                        // Include the lowered fingertips in the 54 PT clips.
                        float avatar = Bounds(camera, tuner.avatarObject, Rect.MinMaxRect(.06f,.06f,.84f,.89f));
                        float gap = CaptionClearance(camera);
                        handGap = Mathf.Min(handGap, gap);
                        margin = Mathf.Min(margin, caption, avatar);
                        bool leftmost = (opposite == 1 ? 4-x : x) == 0;
                        bool captionFits = caption >= .029f || (leftmost &&
                            Bounds(camera, tuner.captionObject, new Rect(0,0,1,1), .006f) >= .029f);
                        if (captionFits && avatar >= .029f && gap >= .01f) continue;
                        if (++errors <= 5) Debug.LogWarning($"[PT-FIT] {eyes} {camera.name} x={x} y={y} size={size} opposite={opposite} cap={caption:F3} avatar={avatar:F3} handGap={gap:F3}");
                    }
                }
                yield return null;
            }
            tuner.ResetToDefault();
            // Test the actual startup preset separately from the coupled size sweep.
            var avatarRect = (RectTransform)tuner.avatarObject;
            var captionRect = (RectTransform)tuner.captionObject;
            Vector2 centre = left.WorldToViewportPoint(avatarRect.position);
            Vector2 captionCentre = left.WorldToViewportPoint(captionRect.position);
            var preset = tuner.CurrentLayout();
            bool lowerLeft = captionCentre.x > .28f && captionCentre.x < .29f &&
                Mathf.Abs(centre.x-captionCentre.x) < .002f && centre.y > captionCentre.y &&
                captionCentre.y < .22f && centre.y < .64f && CaptionClearance(left) >= .01f &&
                Bounds(left, avatarRect, Rect.MinMaxRect(.06f,.06f,.84f,.89f)) >= .029f &&
                Bounds(left, captionRect, new Rect(0,0,1,1), .006f) >= .029f &&
                captionRect.Find("Glass").GetComponent<UnityEngine.UI.Image>().material.GetFloat("_Stroke") == 0;
            Debug.Log($"[PT-DOCK] success={lowerLeft} avatar={centre:F3} caption={captionCentre:F3} size={preset.avatarSizeLevel} gap={CaptionClearance(left):F3}");
            float deadline = Time.realtimeSinceStartup + 15;
            while (signs.Busy && signs.Progress < .30 && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Capture(Path.Combine(folder,"fit.png"));
            // Let both clips finish before shutting down the Windows decoder.
            while (signs.Busy && Time.realtimeSinceStartup < deadline) yield return null;
            lowerLeft &= !signs.Busy && signs.Completed == 2 && signs.Failed == 0;
            tuner.PreviewDevices();
            yield return null;
            yield return new WaitForEndOfFrame();
            Debug.Log($"[PT-DEVICE] inputCount={speech.InputDevices.Length} matchingInput={speech.IsGlassesMicrophoneDetected} recording={speech.offlineWhisper.IsRecording}");
            bool ok = rendered && lowerLeft && checkedViews == 1000 && pcViews == 750 && errors == 0;
            Debug.Log($"[PT-FIT] success={ok} views={checkedViews} margin={margin:F3} handGap={handGap:F3} desktop={pcViews} desktopMargin={pcMargin:F3} errors={errors}");
            Application.Quit(ok ? 0 : 8);
        }

        private IEnumerator TestTempo(GTM300RuntimeTuner tuner, GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
        {
            var sync = new GTM300PtSyncCheck();
            StartCoroutine(sync.Watch(speech, signs));
            var seen = new List<string>();
            void Record(string id) { if (id != null) seen.Add(id); }
            signs.OnSign += Record;
            bool ok = signs.Pace == GTM300SignVideoPlayer.Tempo.Adaptive;
            IEnumerator CheckCue(string id, float speed)
            {
                float limit = Time.realtimeSinceStartup + 8;
                while ((signs.CurrentId != id || signs.Progress < .15) && Time.realtimeSinceStartup < limit)
                    yield return null;
                ok &= signs.CurrentId == id && Mathf.Abs(signs.CurrentSpeed-speed) < .01f;
            }

            tuner.SetSignTempo(GTM300SignVideoPlayer.Tempo.Slow);
            var json = JsonUtility.ToJson(tuner.CurrentLayout());
            tuner.ResetToDefault();
            ok &= signs.Pace == GTM300SignVideoPlayer.Tempo.Adaptive;
            tuner.RestoreLayout(JsonUtility.FromJson<GTM300RuntimeTuner.SavedLayout>(json));
            ok &= signs.Pace == GTM300SignVideoPlayer.Tempo.Slow;
            speech.ShowExample(3);
            float slow = signs.signingSpeed*.8f;
            yield return CheckCue("67", slow);
            speech.ShowExample(4); // even with a pending phrase, fixed rates must be respected
            tuner.SetSignTempo(GTM300SignVideoPlayer.Tempo.Steady);
            yield return new WaitForSecondsRealtime(.15f);
            ok &= signs.CurrentId == "67" && Mathf.Abs(signs.CurrentSpeed-slow) < .01f;
            yield return CheckCue("55", signs.signingSpeed);
            tuner.SetSignTempo(GTM300SignVideoPlayer.Tempo.Slow);
            yield return CheckCue("69", slow);
            yield return CheckCue("57", slow);
            yield return CheckCue("46", slow);
            float until = Time.realtimeSinceStartup + 7;
            while (signs.Busy && Time.realtimeSinceStartup < until) yield return null;
            signs.OnSign -= Record;
            ok &= !signs.Busy && signs.Completed == 5 && signs.Failed == 0 && signs.Superseded == 0 &&
                string.Join(",",seen) == "67,55,69,57,46";
            tuner.RestoreLayout(JsonUtility.FromJson<GTM300RuntimeTuner.SavedLayout>("{\"version\":4}"));
            ok &= signs.Pace == GTM300SignVideoPlayer.Tempo.Adaptive;
            ok &= sync.Finish(5,true);
            Debug.Log($"[PT-TEMPO] success={ok} sequence={string.Join(",",seen)}");
            Application.Quit(ok ? 0 : 17);
        }

        private IEnumerator TestPreload(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
        {
            var sync = new GTM300PtSyncCheck();
            StartCoroutine(sync.Watch(speech, signs));
            var extractor = speech.GetComponent<GTM300KoreanKeywordExtractor>();
            var avatar = signs.transform.Find("PT Sign").GetComponent<UnityEngine.UI.RawImage>();
            var rest = avatar.texture;
            var seen = new List<string>();
            void Record(string id) { if (id != null) seen.Add(id); }
            signs.OnSign += Record;
            bool ok = true;
            IEnumerator Draft(string text)
            {
                int count = seen.Count;
                var before = extractor.LastResult;
                speech.ReportOfflinePartial(text);
                float limit = Time.realtimeSinceStartup + 3;
                do
                {
                    yield return null;
                    ok &= !signs.Busy && signs.CurrentId == null && signs.SigningResult == null &&
                        avatar.texture == rest && extractor.LastResult == before && seen.Count == count;
                } while (!signs.Preloaded && Time.realtimeSinceStartup < limit);
                ok &= signs.Preloaded;
            }
            IEnumerator Started(string id)
            {
                float limit = Time.realtimeSinceStartup + 4;
                while (signs.Progress < .15 && Time.realtimeSinceStartup < limit) yield return null;
                ok &= signs.CurrentId == id && signs.CurrentResult == extractor.LastResult &&
                    signs.CurrentCue == extractor.LastResult.Motions[0];
            }

            speech.ReportOfflinePartial("플랭크 10초");
            yield return new WaitForSecondsRealtime(.4f);
            ok &= !signs.Preloaded && !signs.Busy && avatar.texture == rest;
            yield return Draft("플랭크 10초 남았어요");
            speech.PublishOfflineResult("지금 " + GTM300PtLexicon.Phrases[3]);
            yield return Started("57");
            ok &= signs.PreloadHits == 1 && signs.CurrentCue?.Start >= 3;
            speech.ReportOfflinePartial("멈추세요");
            yield return new WaitForSecondsRealtime(.2f);
            ok &= signs.CurrentId == "57" && !signs.Preloaded;
            speech.ResetCaption();

            yield return Draft("좋아요");
            speech.PublishOfflineResult(GTM300PtLexicon.Phrases[3]);
            yield return Started("57");
            ok &= signs.PreloadHits == 1;
            speech.ResetCaption();
            yield return Draft("앉아서");
            speech.PublishOfflineResult("앉지 마세요");
            yield return new WaitForSecondsRealtime(.3f);
            ok &= !signs.Preloaded && !signs.Busy && extractor.LastResult.CancelSigns;
            yield return Draft("좋아요");
            speech.RestoreFinal();
            ok &= !signs.Preloaded;
            yield return Draft("좋아요");
            speech.ResetCaption();
            ok &= !signs.Preloaded;
            yield return Draft("좋아요");
            speech.ShowExample(13);
            ok &= !signs.Preloaded && !signs.Busy;
            yield return Draft("멈추세요");
            speech.ShowExample(19);
            yield return Started("75");
            ok &= signs.PreloadHits == 2 && signs.Failed == 0 && string.Join(",", seen) == "57,57,75";
            ok &= sync.Finish(3);
            signs.OnSign -= Record;
            Debug.Log($"[PT-PRELOAD] success={ok} hits={signs.PreloadHits} sequence={string.Join(",", seen)}");
            Application.Quit(ok ? 0 : 16);
        }

        private IEnumerator TestQueue(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
        {
            var seen = new List<string>();
            void Record(string id) { if (id != null) seen.Add(id); }
            signs.OnSign += Record;
            bool ok = true;
            int completed = signs.Completed;
            IEnumerator WaitForFrame()
            {
                float limit = Time.realtimeSinceStartup + 4;
                while (signs.Progress < .15 && Time.realtimeSinceStartup < limit) yield return null;
                ok &= signs.CurrentId != null;
            }
            IEnumerator Check(string test, string expected, int count)
            {
                float limit = Time.realtimeSinceStartup + 20;
                while (signs.Busy && Time.realtimeSinceStartup < limit) yield return null;
                string actual = string.Join(",", seen);
                bool pass = !signs.Busy && signs.CurrentId == null && signs.Failed == 0 &&
                    actual == expected && signs.Completed - completed == count;
                Debug.Log($"[PT-QUEUE] {test} ok={pass} sequence={actual}");
                ok &= pass;
                seen.Clear();
                completed = signs.Completed;
            }

            speech.ShowExample(3);
            yield return WaitForFrame();
            speech.ShowExample(13); // caption only
            ok &= signs.CurrentId == "67" && speech.captionText.text == GTM300PtLexicon.Phrases[12];
            speech.ShowExample(4);
            ok &= signs.CurrentResult?.SourceText == GTM300PtLexicon.Phrases[2] &&
                speech.captionText.text == GTM300PtLexicon.Phrases[3];
            yield return Check("overlap", "67,55,69,57,46", 5);

            speech.ShowExample(3);
            yield return WaitForFrame();
            speech.ShowExample(4);
            speech.ShowExample(19); // interrupt both decoders
            yield return Check("stop", "67,75,12", 2);

            speech.ShowExample(1);
            yield return WaitForFrame();
            speech.ShowExample(3);
            yield return null; // the oldest waiting sentence is already being prepared
            speech.ShowExample(4);
            speech.ShowExample(7);
            yield return Check("overload", "49,57,46,30,40", 5);
            ok &= signs.Superseded == 3;

            speech.ShowExample(3);
            yield return WaitForFrame();
            speech.ShowExample(4);
            speech.ResetCaption();
            ok &= !signs.Busy;
            speech.ShowExample(7);
            speech.PublishOfflineResult("앉지 마세요");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Check("reset-negation", "67", 0);
            signs.OnSign -= Record;
            Debug.Log($"[PT-QUEUE] success={ok}");
            Application.Quit(ok ? 0 : 6);
        }

        private IEnumerator TestDemos(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs, bool all = false)
        {
            var sync = new GTM300PtSyncCheck();
            StartCoroutine(sync.Watch(speech, signs));
            var pt = new GTM300PtLexicon(Application.streamingAssetsPath);
            var played = new List<string>();
            void Record(string id) { if (id != null) played.Add(id); }
            signs.OnSign += Record;
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-gtmPtCycles");
            int cycles = option >= 0 && option+1 < args.Length && int.TryParse(args[option+1], out int n)
                ? Mathf.Clamp(n, 1, 50) : 1;
            float started = Time.realtimeSinceStartup;
            int initial = signs.Completed;
            int[] order = all ? Enumerable.Range(1, GTM300PtLexicon.Phrases.Length).ToArray() : GTM300PtLexicon.DemoOrder;
            var row = speech.captionText.transform.parent.Find("Keywords");
            int multiple = 0, single = 0, textOnly = 0;
            for (int round = 0; round < cycles; ++round)
            foreach (int number in order)
            {
                played.Clear();
                int startCount = signs.Completed;
                string text = GTM300PtLexicon.Phrases[number-1];
                var result = pt.Match(text);
                var expected = result.Motions.Select(x=>x.WordId).ToArray();
                if (all) speech.ShowNextTestPhrase(true);
                else speech.ShowExample(number);
                // Text-only prompts must also reach the canvas before reset.
                yield return new WaitForEndOfFrame();
                var labels = row.GetComponentsInChildren<UnityEngine.UI.Text>()
                    .Select(label => label.text).ToArray();
                float limit = Time.realtimeSinceStartup+36;
                while (signs.Busy && Time.realtimeSinceStartup < limit) yield return null;
                bool ok = !signs.Busy && signs.Failed == 0 && (all || expected.Length >= 2) && expected.Length <= 3 &&
                    labels.Length >= 2 && labels.Length <= 3 && labels.SequenceEqual(result.Keywords) &&
                    played.SequenceEqual(expected) && signs.Completed-startCount == expected.Length &&
                    speech.captionText.text.Replace('\n',' ') == text;
                if (played.Count > 1) multiple++;
                else if (played.Count == 1) single++;
                else textOnly++;
                Debug.Log($"[PT-DEMO] #{number} ok={ok} sequence={string.Join(",",played)} keywords={string.Join(",",labels)}");
                demosPassed &= ok;
                speech.ResetCaption();
            }
            signs.OnSign -= Record;
            demosPassed &= sync.Finish((all ? 37 : 25) * cycles);
            if (all)
            {
                demosPassed &= multiple == 13*cycles && single == 6*cycles && textOnly == 3*cycles;
                Debug.Log($"[PT-PHRASES] success={demosPassed} multi={multiple} single={single} textOnly={textOnly}");
            }
            Debug.Log($"[PT-DEMO] success={demosPassed} cycles={cycles} completed={signs.Completed-initial} elapsed={Time.realtimeSinceStartup-started:F1} primed={signs.Primed} resumes={signs.Resumes}");
        }

        private IEnumerator TestSentences(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs, string folder)
        {
            var pt = new GTM300PtLexicon(Application.streamingAssetsPath);
            int success = 0, count = 0;
            string Ids(GTM300KeywordResult r) => r == null ? "" : string.Join(",", r.Motions.Select(x=>x.WordId));
            var extractor = speech.GetComponent<GTM300KoreanKeywordExtractor>();
            foreach (int id in GTM300PtLexicon.DemoOrder)
            {
                speech.ResetCaption();
                var path = Path.Combine(folder, "test" + id + ".wav");
                if (!File.Exists(path)) continue;
                using (var r = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV))
                {
                    yield return r.SendWebRequest();
                    if (r.result != UnityWebRequest.Result.Success) continue;
                    var clip = DownloadHandlerAudioClip.GetContent(r);
                    float t = Time.realtimeSinceStartup;
                    speech.offlineWhisper.TestAudio(clip);
                    while (speech.offlineWhisper.HasPendingAudio && Time.realtimeSinceStartup-t < 25) yield return null;
                    string expected = Ids(pt.Match(GTM300PtLexicon.Phrases[id-1]));
                    string actual = string.IsNullOrEmpty(speech.LastRecognizedText) ? "" : Ids(extractor.LastResult);
                    count++;
                    if (actual == expected) success++;
                    Debug.Log($"[PT-AUDIO] #{id} time={Time.realtimeSinceStartup-t:F2} expected={expected} actual={actual}");
                    Destroy(clip);
                    signs.Clear();
                }
            }
            Debug.Log($"[PT-AUDIO] match={success}/{count}");
        }
    }
}
