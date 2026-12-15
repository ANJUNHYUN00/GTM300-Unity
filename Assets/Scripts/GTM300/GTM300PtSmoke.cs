using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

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
        private IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            // A hidden Windows player can skip presentation. Render the same world-space
            // canvases from the active camera to a readable surface.
            var camera = GameObject.Find("EyeLeft")?.GetComponent<Camera>() ?? Camera.main;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
            var frame = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0,0,target.width,target.height), 0,0);
            frame.Apply();
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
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
            yield return new WaitForSecondsRealtime(1f);
            var tuner = FindObjectOfType<GTM300RuntimeTuner>();
            if (tuner != null) tuner.ResetToDefault();
            var speech = FindObjectOfType<GTM300KoreanSpeechCaption>();
            var signs = FindObjectOfType<GTM300SignVideoPlayer>();
            if (speech == null || signs == null) { Debug.LogError("[PT-TEST] scene missing"); Application.Quit(2); yield break; }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtFit") >= 0)
            {
                yield return CheckFit(tuner, speech, folder);
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtLatency") >= 0)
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
            speech.PublishOfflineResult(GTM300PtLexicon.Phrases[3]);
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

        private IEnumerator CheckFit(GTM300RuntimeTuner tuner, GTM300KoreanSpeechCaption speech, string folder)
        {
            var left = GameObject.Find("EyeLeft")?.GetComponent<Camera>();
            var right = GameObject.Find("EyeRight")?.GetComponent<Camera>();
            if (tuner == null || left == null || right == null) { Application.Quit(8); yield break; }
            speech.ShowExample(7);
            Canvas.ForceUpdateCanvases();
            int checkedViews = 0, errors = 0;
            float margin = 1;
            var corners = new Vector3[4];
            float Bounds(Camera camera, Transform target, Rect region)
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
                    inset = Mathf.Min(inset, Mathf.Min(p.x, 1-p.x), Mathf.Min(p.y, 1-p.y));
                }
                return inset;
            }
            foreach (GTM300EyeMode eyes in Enum.GetValues(typeof(GTM300EyeMode)))
            {
                for (int x = 0; x < 5; x++)
                for (int y = 0; y < 5; y++)
                for (int size = 0; size < 5; size++)
                {
                    tuner.TestLayout(eyes, x, y, size);
                    foreach (var camera in new[] { left, right })
                    {
                        if (!camera.enabled) continue;
                        checkedViews++;
                        float caption = Bounds(camera, tuner.captionObject, new Rect(0,0,1,1));
                        // Alpha silhouette envelope above the lower fade in the 54 PT clips.
                        float avatar = Bounds(camera, tuner.avatarObject, Rect.MinMaxRect(.06f,.18f,.84f,.89f));
                        margin = Mathf.Min(margin, caption, avatar);
                        if (caption >= .01f && avatar >= .01f) continue;
                        if (++errors <= 5) Debug.LogWarning($"[PT-FIT] {eyes} {camera.name} x={x} y={y} size={size} cap={caption:F3} avatar={avatar:F3}");
                    }
                }
                yield return null;
            }
            tuner.ResetToDefault();
            yield return Capture(Path.Combine(folder,"fit.png"));
            tuner.PreviewDevices();
            yield return null;
            yield return new WaitForEndOfFrame();
            Debug.Log($"[PT-DEVICE] inputCount={speech.InputDevices.Length} matchingInput={speech.IsGlassesMicrophoneDetected} recording={speech.offlineWhisper.IsRecording}");
            bool ok = rendered && checkedViews == 500 && errors == 0;
            Debug.Log($"[PT-FIT] success={ok} views={checkedViews} margin={margin:F3} errors={errors}");
            Application.Quit(ok ? 0 : 8);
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

        private IEnumerator TestDemos(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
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
            for (int round = 0; round < cycles; ++round)
            foreach (int number in GTM300PtLexicon.DemoOrder)
            {
                played.Clear();
                int startCount = signs.Completed;
                string text = GTM300PtLexicon.Phrases[number-1];
                var expected = pt.Match(text).Motions.Select(x=>x.WordId).ToArray();
                speech.ShowExample(number);
                float limit = Time.realtimeSinceStartup+36;
                while (signs.Busy && Time.realtimeSinceStartup < limit) yield return null;
                bool ok = !signs.Busy && signs.Failed == 0 && expected.Length >= 2 && expected.Length <= 3 &&
                    played.SequenceEqual(expected) && signs.Completed-startCount == expected.Length &&
                    speech.captionText.text.Replace('\n',' ') == text;
                Debug.Log($"[PT-DEMO] #{number} ok={ok} sequence={string.Join(",",played)}");
                demosPassed &= ok;
                speech.ResetCaption();
            }
            signs.OnSign -= Record;
            demosPassed &= sync.Finish(25 * cycles);
            Debug.Log($"[PT-DEMO] success={demosPassed} cycles={cycles} completed={signs.Completed-initial} elapsed={Time.realtimeSinceStartup-started:F1}");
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
