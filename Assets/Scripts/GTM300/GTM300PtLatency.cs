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
            var sync = new GTM300PtSyncCheck();
            speech.StartCoroutine(sync.Watch(speech, signs));
            engine.BeginReplay(stream);
            var latency = new List<float>();
            var expected = new List<string>();
            var observed = new List<string>();
            var firstFrames = new Dictionary<int, float>();
            var waits = new List<float>();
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
                var target = Compact(reference);
                characters += target.Length;
                errors += Distance(target, Compact(text));
                if (ids.Length > 0) firstFrames.Add(expected.Count, lastFinal);
                expected.AddRange(ids);
                Debug.Log($"[PT-LAG] #{order[i]} lag={lag:F3} signs={string.Join(",",ids)}");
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
            while (Time.realtimeSinceStartup-started < stream.length)
            {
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
            while (signs.Busy && Time.realtimeSinceStartup < deadline) yield return null;
            signs.OnSign -= OnSign;
            bool played = !signs.Busy && signs.Failed == 0 && signs.Superseded == 0 &&
                signs.Completed == expected.Count && observed.SequenceEqual(expected) && waits.Count == firstFrames.Count;
            played &= sync.Finish(expected.Count);
            if (gapFrames == 7680 && signs.SpeechPaced == 0) played = false;
            Debug.Log($"[PT-SIGNS] speechPaced={signs.SpeechPaced} primed={signs.Primed}");
            Debug.Log($"[PT-SIGNS] success={played} selected={expected.Count} started={observed.Count} completed={signs.Completed} " +
                      $"failed={signs.Failed} superseded={signs.Superseded} maxGap={maxGap:F3} " +
                      $"meanWait={waits.DefaultIfEmpty().Average():F3} maxWait={waits.DefaultIfEmpty().Max():F3} " +
                      $"drain={Time.realtimeSinceStartup-lastFinal:F3} sequence={string.Join(",",observed)}");
            bool meterOk = crossed && engine.InputLevel == 0;
            Debug.Log($"[PT-DEVICE] meter={meterOk} peakRms={peakInput:F3}");
            if (latency.Count == order.Length && extra == 0)
                Debug.Log($"[PT-LAG] characterErrors={errors}/{characters}");
            int required = engine.StudyVocabulary ? order.Length : 9;
            bool ok = meterOk && latency.Count == order.Length && extra == 0 && latency.All(x=>x >= 0) && matches >= required;
            Debug.Log($"[PT-LAG] gapMs={gapFrames*1000/Hz} burst={burst} success={ok} results={latency.Count} extra={extra} match={matches}/{order.Length} " +
                      $"mean={latency.DefaultIfEmpty().Average():F3} max={latency.DefaultIfEmpty().Max():F3}");
            Application.Quit(ok && played ? 0 : 5);
        }

        private static bool CheckBackground(GTM300OfflineWhisperStt engine)
        {
            // Exercise the microphone ring and end-of-speech logic, including
            // one short tap. There must be no pending transcript to display.
            var samples = new float[Hz*4];
            for (int i = 0; i < samples.Length; ++i)
                samples[i] = .026f*(float)Math.Sin(2*Math.PI*120*i/Hz);
            for (int i = Hz; i < Hz+Block; ++i) samples[i] += .14f;
            var clip = AudioClip.Create("PT background", samples.Length, 1, Hz, false);
            bool written = clip.SetData(samples, 0);
            if (written) engine.TestAudio(clip);
            UnityEngine.Object.Destroy(clip);
            return written && !engine.IsRecording && !engine.HasPendingAudio;
        }

        private static string Compact(string text) =>
            new string(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        private static int Distance(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int previous = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int old = row[j];
                    row[j] = Math.Min(Math.Min(row[j-1], old)+1, previous+(a[i-1] == b[j-1] ? 0 : 1));
                    previous = old;
                }
            }
            return row[b.Length];
        }
    }
}
