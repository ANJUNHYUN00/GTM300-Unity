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
            var vocabulary = new GTM300PtLexicon(Application.streamingAssetsPath);
            var samples = new List<float>(Hz*64);
            var ends = new List<float>();
            int[] order = GTM300PtLexicon.DemoOrder;
            bool fast = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtFast") >= 0;
            bool burst = Array.IndexOf(Environment.GetCommandLineArgs(), "-gtmPtBurst") >= 0;
            int gapFrames = fast ? 9600 : 17920;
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
                    int first = -1, end = -1;
                    for (int pos = 0; pos+Block <= audio.Length; pos += Block)
                    {
                        double sum = 0;
                        for (int j = pos; j < pos+Block; ++j) sum += audio[j]*audio[j];
                        if (sum < .015*.015*Block) continue;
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
            int matches = 0, extra = 0;
            float peakInput = 0;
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
                if (ids.SequenceEqual(Ids(GTM300PtLexicon.Phrases[order[i]-1]))) matches++;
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
            Debug.Log($"[PT-SIGNS] success={played} selected={expected.Count} started={observed.Count} completed={signs.Completed} " +
                      $"failed={signs.Failed} superseded={signs.Superseded} maxGap={maxGap:F3} " +
                      $"meanWait={waits.DefaultIfEmpty().Average():F3} maxWait={waits.DefaultIfEmpty().Max():F3} " +
                      $"drain={Time.realtimeSinceStartup-lastFinal:F3} sequence={string.Join(",",observed)}");
            bool meterOk = peakInput >= engine.voiceThreshold && engine.InputLevel == 0;
            Debug.Log($"[PT-DEVICE] meter={meterOk} peakRms={peakInput:F3}");
            bool ok = meterOk && latency.Count == order.Length && extra == 0 && latency.All(x=>x >= 0) && matches >= 9;
            Debug.Log($"[PT-LAG] gapMs={gapFrames*1000/Hz} burst={burst} success={ok} results={latency.Count} extra={extra} match={matches}/{order.Length} " +
                      $"mean={latency.DefaultIfEmpty().Average():F3} max={latency.DefaultIfEmpty().Max():F3}");
            Application.Quit(ok && played ? 0 : 5);
        }
    }
}
