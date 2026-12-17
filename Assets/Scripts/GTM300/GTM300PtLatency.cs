using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Panacea.GTM300
{
    // Play the fixtures at wall-clock speed, including the pauses inside each utterance.
    // Measure from the final voiced frame, not from the beginning of a file decode.
    internal static class GTM300PtLatency
    {
        private const int Hz = 16000, Block = 320;
        internal static IEnumerator Run(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs, string folder)
        {
            var engine = speech.offlineWhisper;
            if (engine == null || signs.SpeechInput != engine)
            {
                Debug.LogError("[PT-LAG] Avatar is not connected to the caption input");
                Application.Quit(5);
                yield break;
            }
            if (!CheckBackground(engine))
            {
                Debug.LogError("[PT-LAG] Background alone started recognition");
                Application.Quit(5);
                yield break;
            }
            var vocabulary = new GTM300PtLexicon(Application.streamingAssetsPath);
            var samples = new List<float>(Hz*64);
            var ends = new List<float>();
            int[] order = GTM300PtLexicon.DemoOrder;
            var args = Environment.GetCommandLineArgs();
            // Repeated speech goes through one decoder session and one playback
            // queue. Keep the normal inter-phrase gap even between repetitions.
            int cycleOption = Array.IndexOf(args, "-gtmPtCycles");
            int cycles = 1;
            if (cycleOption >= 0 && (cycleOption+1 >= args.Length ||
                !int.TryParse(args[cycleOption+1], out cycles) || cycles < 1 || cycles > 10 ||
                Array.IndexOf(args, "-gtmPtField") >= 0))
            { Debug.LogError("[PT-LAG] Expected 1-10 latency test cycles"); Application.Quit(4); yield break; }
            int phrasesPerCycle = order.Length;
            if (cycles > 1) order = Enumerable.Repeat(order, cycles).SelectMany(group => group).ToArray();
            Debug.Log($"[PT-LAG] study={engine.StudyVocabulary}");
            int sourceIndex = Array.IndexOf(args, "-gtmPtSamples");
            if (sourceIndex >= 0)
            {
                if (sourceIndex+1 >= args.Length || !Directory.Exists(args[sourceIndex+1]))
                { Debug.LogError("[PT-LAG] Invalid sample folder"); Application.Quit(4); yield break; }
                folder = args[sourceIndex+1];
            }
            Debug.Log($"[PT-LAG] externalSamples={sourceIndex >= 0}");
            bool burst = Array.IndexOf(args, "-gtmPtBurst") >= 0;
            bool quiet = Array.IndexOf(args, "-gtmPtQuiet") >= 0;
            bool hum = Array.IndexOf(args, "-gtmPtHum") >= 0;
            int gapFrames = Array.IndexOf(args, "-gtmPtRapid") >= 0 ? 7680 :
                Array.IndexOf(args, "-gtmPtFast") >= 0 ? 9600 : 17920;
            int lastEnd = -1;
            samples.AddRange(new float[Hz/2]);
            foreach (int id in order)
            {
                string path = Path.Combine(folder, "test" + id + ".wav");
                using (var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    { Debug.LogError("[PT-LAG] Missing " + id); Application.Quit(4); yield break; }
                    var source = DownloadHandlerAudioClip.GetContent(request);
                    var audio = new float[source.samples];
                    if (source.frequency != Hz || source.channels != 1 || !source.GetData(audio, 0))
                    { Debug.LogError("[PT-LAG] Need 16k mono"); Application.Quit(4); yield break; }
                    UnityEngine.Object.Destroy(source);
                    // External recordings may be below the legacy RMS threshold.
                    // Bound the trim level by their peak without altering the signal.
                    float cut = .015f;
                    if (sourceIndex >= 0)
                    {
                        float peak = 0;
                        foreach (float value in audio) peak = Mathf.Max(peak, Mathf.Abs(value));
                        cut = Mathf.Clamp(peak*.04f, .001f, cut);
                    }
                    int first = -1, end = -1;
                    for (int pos = 0; pos+Block <= audio.Length; pos += Block)
                    {
                        double sum = 0;
                        for (int j = pos; j < pos+Block; ++j) sum += audio[j]*audio[j];
                        if (sum < cut*cut*Block) continue;
                        if (first < 0) first = pos;
                        end = pos+Block;
                    }
                    if (first < 0) { Debug.LogError("[PT-LAG] Silent " + id); Application.Quit(4); yield break; }
                    if (lastEnd >= 0 && samples.Count-lastEnd != gapFrames)
                    { Debug.LogError("[PT-LAG] Invalid inter-utterance interval"); Application.Quit(4); yield break; }
                    samples.AddRange(new ArraySegment<float>(audio,first,end-first));
                    lastEnd = samples.Count;
                    ends.Add(lastEnd / (float)Hz);
                    samples.AddRange(new float[gapFrames]);
                }
            }
            // Drain the final segment only once, after all inter-utterance gaps.
            samples.AddRange(new float[Hz*2]);
            // Apply changes AFTER fixing the reference times. Even a missed phrase
            // must be counted against the original ten utterances.
            if (quiet || hum)
            {
                var random = new System.Random(300);
                for (int i = 0; i < samples.Count; i++)
                {
                    float noise = (float)(random.NextDouble()*2-1);
                    samples[i] = quiet ? samples[i]*.05f + .00025f*noise
                        : Mathf.Clamp(samples[i] + .026f*(float)Math.Sin(2*Math.PI*120*i/Hz) + .002f*noise,-1,1);
                }
            }
            Debug.Log($"[PT-LAG] quiet={quiet} hum={hum}");
            Debug.Log($"[PT-LAG] checkedGaps={ends.Count-1} gapFrames={gapFrames} totalFrames={samples.Count}");
            var stream = AudioClip.Create("PT replay", samples.Count, 1, Hz, false);
            if (!stream.SetData(samples.ToArray(),0)) { Application.Quit(4); yield break; }
            if (Array.IndexOf(args, "-gtmPtField") >= 0)
            {
                yield return CheckField(speech, signs, stream, ends, gapFrames);
                yield break;
            }
            var sync = new GTM300PtSyncCheck();
            speech.StartCoroutine(sync.Watch(speech, signs));
            engine.BeginReplay(stream);
            var latency = new List<float>();
            var expected = new List<string>();
            var observed = new List<string>();
            var firstFrames = new Dictionary<int, float>();
            var waits = new List<float>();
            // A parked first frame may be entirely neutral. Also time the first
            // rendered frame on which the avatar and its emphasis have weight.
            var highlights = new List<float>();
            sync.FirstHighlight = () =>
            {
                if (firstFrames.TryGetValue(observed.Count-1, out float received))
                    highlights.Add(Time.realtimeSinceStartup-received);
            };
            float lastFinal = 0, transition = -1, maxGap = 0;
            int matches = 0, extra = 0, errors = 0, characters = 0;
            float peakInput = 0;
            bool crossed = false;
            float started = Time.realtimeSinceStartup;
            string[] Ids(string text) => vocabulary.Match(text)?.Motions.Select(x => x.WordId).ToArray()
                                         ?? Array.Empty<string>();
            void OnFinal(string text)
            {
                int i = latency.Count;
                if (i >= order.Length) { extra++; return; }
                lastFinal = Time.realtimeSinceStartup;
                float lag = lastFinal - started - ends[i];
                latency.Add(lag);
                var ids = Ids(text);
                string reference = GTM300PtLexicon.Phrases[order[i]-1];
                if (ids.SequenceEqual(Ids(reference))) matches++;
                var target = GTM300PtLexicon.Compact(reference);
                characters += target.Length;
                int differences = GTM300PtLexicon.Distance(target, GTM300PtLexicon.Compact(text));
                errors += differences;
                if (ids.Length > 0) firstFrames.Add(expected.Count, lastFinal);
                expected.AddRange(ids);
                Debug.Log($"[PT-LAG] #{order[i]} lag={lag:F3} signs={string.Join(",",ids)} errors={differences}");
                if (cycles > 1 && latency.Count % phrasesPerCycle == 0)
                {
                    var batch = latency.Skip(latency.Count-phrasesPerCycle);
                    Debug.Log($"[PT-CYCLE] round={latency.Count/phrasesPerCycle} mean={batch.Average():F3} max={batch.Max():F3} elapsed={lastFinal-started:F1}");
                }
            }
            void OnSign(string id)
            {
                float now = Time.realtimeSinceStartup;
                if (id == null)
                {
                    transition = observed.Count < expected.Count ? now : -1;
                    return;
                }
                if (transition >= 0) maxGap = Mathf.Max(maxGap, now-transition);
                transition = -1;
                if (firstFrames.TryGetValue(observed.Count, out float received))
                {
                    waits.Add(now-received);
                    Debug.Log($"[PT-SIGNS] first={id} wait={now-received:F3}");
                }
                observed.Add(id);
            }
            speech.OnFinalResult += OnFinal;
            signs.OnSign += OnSign;
            var interruption = Array.IndexOf(args, "-gtmPtStall") >= 0
                ? new GTM300PtSmoke.Interruption("47", .57, true, false) : null;
            if (interruption != null) sync.IsForcedHold = interruption.Matches;
            while (Time.realtimeSinceStartup-started < stream.length)
            {
                interruption?.Tick(signs);
                // Simulate a capture backlog spanning internal pauses AND the start
                // of sentence two. The same samples reach the normal ring reader.
                if (burst && Time.realtimeSinceStartup-started < ends[0] + gapFrames/(float)Hz + .2f)
                {
                    yield return null;
                    continue;
                }
                engine.FeedReplay(Math.Min(stream.samples,(int)((Time.realtimeSinceStartup-started)*Hz)));
                peakInput = Mathf.Max(peakInput, engine.InputLevel);
                crossed |= engine.InputLevel >= engine.DetectionThreshold;
                yield return null;
            }
            engine.FeedReplay(stream.samples);
            while (engine.HasPendingAudio && Time.realtimeSinceStartup-started < stream.length+12)
            {
                yield return null;
                engine.FeedReplay(stream.samples);
            }
            speech.OnFinalResult -= OnFinal;
            engine.EndCapture();
            float deadline = Time.realtimeSinceStartup + 25;
            while (signs.Busy && Time.realtimeSinceStartup < deadline)
            {
                interruption?.Tick(signs);
                yield return null;
            }
            signs.OnSign -= OnSign;
            bool played = !signs.Busy && signs.Failed == 0 && signs.Superseded == 0 &&
                signs.Completed == expected.Count && observed.SequenceEqual(expected) && waits.Count == firstFrames.Count;
            played &= sync.Finish(expected.Count);
            played &= sync.LongHolds == 0;
            if (interruption != null) played &= interruption.Finish();
            played &= highlights.Count == firstFrames.Count;
            Debug.Log($"[PT-HIGHLIGHT] count={highlights.Count} mean={highlights.DefaultIfEmpty().Average():F3} max={highlights.DefaultIfEmpty().Max():F3}");
            if (gapFrames == 7680 && signs.SpeechPaced == 0) played = false;
            Debug.Log($"[PT-SIGNS] speechPaced={signs.SpeechPaced} primed={signs.Primed} preloadHits={signs.PreloadHits} resumes={signs.Resumes} reopens={signs.Reopens}");
            Debug.Log($"[PT-SIGNS] success={played} selected={expected.Count} started={observed.Count} completed={signs.Completed} " +
                      $"failed={signs.Failed} superseded={signs.Superseded} maxGap={maxGap:F3} " +
                      $"meanWait={waits.DefaultIfEmpty().Average():F3} maxWait={waits.DefaultIfEmpty().Max():F3} " +
                      $"drain={Time.realtimeSinceStartup-lastFinal:F3} sequence={string.Join(",",observed)}");
            bool meterOk = crossed && engine.InputLevel == 0;
            Debug.Log($"[PT-DEVICE] meter={meterOk} peakRms={peakInput:F3}");
            if (latency.Count == order.Length && extra == 0)
                Debug.Log($"[PT-LAG] characterErrors={errors}/{characters}");
            int required = engine.StudyVocabulary ? order.Length : order.Length-cycles;
            bool ok = meterOk && latency.Count == order.Length && extra == 0 && latency.All(x=>x >= 0) && matches >= required;
            Debug.Log($"[PT-LAG] gapMs={gapFrames*1000/Hz} burst={burst} success={ok} results={latency.Count} extra={extra} match={matches}/{order.Length} " +
                      $"mean={latency.DefaultIfEmpty().Average():F3} max={latency.DefaultIfEmpty().Max():F3}");
            Application.Quit(ok && played ? 0 : 5);
        }

        // Feed one phrase at a time through the normal decoder. Freeze the
        // synthetic source during review, then resume at the next prompt.
        private static IEnumerator CheckField(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs,
                                               AudioClip stream, List<float> ends, int gap)
        {
            var check = speech.GetComponent<GTM300PtFieldCheck>();
            var engine = speech.offlineWhisper;
            var end = new WaitForEndOfFrame();
            bool rendered = true;
            string path = Path.Combine(Application.dataPath, "..", "PTChecks");
            void Save(string name)
            {
                var frame = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                var desktop = GameObject.Find("PT Field Check").GetComponent<Canvas>();
                GTM300PtSmoke.RenderFrame(frame,desktop);
                var pixels = frame.GetPixels32();
                int guidePixels = 0, avatarPixels = 0, captionPixels = 0, clipped = 0;
                for (int y=0; y<frame.height; y+=3)
                for (int x=0; x<frame.width; x+=3)
                {
                    var pixel = pixels[y*frame.width+x];
                    if (y >= frame.height-4 && x > frame.width*3/4 && pixel.g > 36) ++clipped;
                    if (pixel.g < 120) continue;
                    if (x > frame.width*3/4 && y > frame.height*2/3) ++guidePixels;
                    if (x < frame.width/2 && y > frame.height*2/5 && y < frame.height*4/5) ++avatarPixels;
                    if (x < frame.width*3/5 && y < frame.height/3) ++captionPixels;
                }
                rendered &= guidePixels > 50 && avatarPixels > 50 && captionPixels > 50 && clipped == 0;
                Debug.Log($"[PT-FIELD-VIEW] {name} guide={guidePixels} avatar={avatarPixels} caption={captionPixels} clipped={clipped}");
                rendered &= desktop.targetDisplay == 0 && desktop.renderMode == RenderMode.ScreenSpaceOverlay;
                File.WriteAllBytes(Path.Combine(path, "field-" + name + ".png"), frame.EncodeToPNG());
                UnityEngine.Object.Destroy(frame);
            }
            check.Open();
            yield return end;
            bool ok = check.State == GTM300PtFieldCheck.Phase.Waiting && !engine.IsRecording;
            Save("offline");
            // Skip to prompt two, deliberately read prompt one. Verify that the
            // reference cannot turn a wrong answer into a successful trial.
            var first = new float[Mathf.RoundToInt(ends[0]*Hz)+Mathf.Min(gap,Hz)];
            var practice = AudioClip.Create("PT retry", first.Length,1,Hz,false);
            ok &= stream.GetData(first,0) && practice.SetData(first,0);
            engine.BeginReplay(practice);
            yield return end;
            check.Skip();
            ok &= check.Results.Count == 1 && check.Results[0].skipped;
            yield return end;
            float before = Time.realtimeSinceStartup;
            while (check.State != GTM300PtFieldCheck.Phase.Review && Time.realtimeSinceStartup-before < 18)
            {
                engine.FeedReplay(Mathf.Min(first.Length,(int)((Time.realtimeSinceStartup-before)*Hz)));
                yield return end;
            }
            ok &= check.Current != null && !check.Current.Exact && !check.Current.selected && !check.Current.played;
            Save("mismatch");
            check.Retry();
            yield return end;
            ok &= check.Current == null && check.Results.Count == 1 && check.Number == GTM300PtLexicon.DemoOrder[1];
            check.Close();
            check.Open();
            for (int i = 1; i < ends.Count; ++i) { yield return end; check.Skip(); }
            ok &= check.State == GTM300PtFieldCheck.Phase.Summary;
            engine.EndCapture();
            int beforeCount = signs.Completed;
            engine.BeginReplay(stream);
            check.Advance();
            yield return end;
            speech.ShowExample(13);
            speech.ReportOfflinePartial("연습");
            yield return end;
            ok &= check.Results.Count == 0 && check.Current == null;
            speech.ResetCaption();
            var sync = new GTM300PtSyncCheck();
            speech.StartCoroutine(sync.Watch(speech, signs));
            int cursor = 0;
            for (int i=0; i<ends.Count; ++i)
            {
                yield return end;
                if (check.State != GTM300PtFieldCheck.Phase.Listen) { ok = false; break; }
                if (i == 0) Save("ready");
                int stopAt = Mathf.RoundToInt(ends[i]*Hz) + Mathf.Min(gap,Hz*11/10);
                float start = Time.realtimeSinceStartup;
                bool saved = false;
                while (check.State != GTM300PtFieldCheck.Phase.Review && Time.realtimeSinceStartup-start < 20)
                {
                    int current = Mathf.Min(stopAt, cursor+(int)((Time.realtimeSinceStartup-start)*Hz));
                    engine.FeedReplay(current);
                    yield return end;
                    if (i == 0 && !saved && signs.CurrentId != null && signs.Progress > .4)
                    { Save("playing"); saved = true; }
                }
                if (check.State != GTM300PtFieldCheck.Phase.Review) { ok = false; break; }
                if (i == 0) Save("review");
                var row = check.Current;
                ok &= row.number == GTM300PtLexicon.DemoOrder[i] && row.captionMs > 0 &&
                      row.study == engine.StudyVocabulary && !row.skipped && row.firstMs >= 0;
                Debug.Log($"[PT-FIELD] #{row.number} errors={row.errors} selected={row.selected} played={row.played} completed={row.completed} captionMs={row.captionMs:F0} firstMs={row.firstMs:F0}");
                check.Advance();
                if (i == 0 && row.Exact && row.played)
                {
                    // A second pass should keep the first good row, then
                    // replace the nine skips in place without inflating totals.
                    for (int j = 1; j < ends.Count; ++j) { yield return end; check.Skip(); }
                    ok &= check.State == GTM300PtFieldCheck.Phase.Summary;
                    check.Retry();
                    ok &= check.Index == 1 && check.Results[0] == row;
                }
                cursor = stopAt;
            }
            engine.EndCapture();
            yield return end;
            var rows = check.Results;
            int completed = rows.Sum(x=>x.completed);
            ok &= check.State == GTM300PtFieldCheck.Phase.Summary && rows.Count == ends.Count &&
                  rows.Count(x=>x.played) >= (engine.StudyVocabulary ? ends.Count : ends.Count-1);
            ok &= sync.Finish(completed) && signs.Completed-beforeCount == completed && signs.Failed == 0;
            if (check.State == GTM300PtFieldCheck.Phase.Summary)
            {
                Save("summary");
                check.Export();
                ok &= File.Exists(check.SavedPath) && File.ReadAllLines(check.SavedPath).Length == ends.Count+1;
            }
            check.Close();
            ok &= rendered;
            Debug.Log($"[PT-FIELD] success={ok} trials={rows.Count} exact={rows.Count(x=>x.Exact)} signs={rows.Count(x=>x.played)} completed={completed}");
            Application.Quit(ok ? 0 : 16);
        }

        private static bool CheckBackground(GTM300OfflineWhisperStt engine)
        {
            // A fan and tap, then intermittent hiss, repeated clicks and a beep.
            // No segment should reach Whisper, even after the silence timeout.
            var samples = new float[Hz*4];
            for (int i = 0; i < Hz*3/2; ++i)
                samples[i] = .026f*(float)Math.Sin(2*Math.PI*120*i/Hz);
            for (int i = Hz; i < Hz+Block; ++i) samples[i] += .14f;
            var random = new System.Random(300);
            for (int i = Hz*2; i < Hz*2+10*Block; ++i)
                samples[i] = .04f*(float)(2*random.NextDouble()-1);
            for (int i = 0; i < 5; ++i) samples[Hz*5/2 + 2*i*Block] = .8f;
            for (int i = Hz*3; i < Hz*3+10*Block; ++i)
                samples[i] = .02f*(float)Math.Sin(2*Math.PI*650*i/Hz);
            var clip = AudioClip.Create("PT background", samples.Length, 1, Hz, false);
            bool written = clip.SetData(samples, 0);
            if (written) engine.TestAudio(clip);
            UnityEngine.Object.Destroy(clip);
            bool clean = written && !engine.IsRecording && !engine.HasPendingAudio;
            Debug.Log($"[PT-LAG] backgroundRejected={clean}");
            return clean;
        }

    }
}
