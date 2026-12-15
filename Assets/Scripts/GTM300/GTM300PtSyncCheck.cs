using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Panacea.GTM300
{
    // Player-only test probe. Read the generated text mesh and the materials that
    // reached the canvas, rather than counting an OnSign callback as a highlight.
    internal sealed class GTM300PtSyncCheck
    {
        private readonly HashSet<GTM300SignCue> observed = new HashSet<GTM300SignCue>();
        private int frames, mismatches, previousFrames;
        private int handoffs, blankFrames;
        private float sumGap, longestGap, lastVisible, largestStep, lastWeight;
        private GTM300SignCue lastCue;
        private GTM300KeywordResult lastResult;
        private bool stopped;
        internal bool KeywordsOnly;
        internal System.Action FirstHighlight;

        internal IEnumerator Watch(GTM300KoreanSpeechCaption speech, GTM300SignVideoPlayer signs)
        {
            var text = speech.captionText;
            var panel = text.transform.parent;
            var highlight = text.GetComponent<GTM300CaptionHighlight>();
            var history = panel.Find("Previous").GetComponent<Text>();
            var extractor = speech.GetComponent<GTM300KoreanKeywordExtractor>();
            var avatar = signs.transform.Find("PT Sign").GetComponent<RawImage>();
            var chips = new Image[3];
            var labels = new Text[3];
            for (int i = 0; i < chips.Length; ++i)
            {
                chips[i] = panel.Find("Keywords/Word " + (i+1)).GetComponent<Image>();
                labels[i] = chips[i].GetComponentInChildren<Text>(true);
            }
            var end = new WaitForEndOfFrame();
            while (!stopped)
            {
                yield return end;
                if (stopped) yield break;
                frames++;
                var cue = signs.CurrentCue;
                float weight = cue == null ? 0 : avatar.material.GetFloat("_Motion");
                if (!avatar.enabled || avatar.texture == null) blankFrames++;
                largestStep = Mathf.Max(largestStep, Mathf.Abs(weight-lastWeight));
                lastWeight = weight;
                if (cue != null)
                {
                    float now = Time.realtimeSinceStartup;
                    if (lastCue != null && cue != lastCue && lastResult == signs.CurrentResult)
                    {
                        // End of the last displayed frame to end of the first
                        // displayed frame, including one normal render interval.
                        float gap = now - lastVisible;
                        sumGap += gap;
                        longestGap = Mathf.Max(longestGap, gap);
                        handoffs++;
                    }
                    lastVisible = now;
                    lastCue = cue;
                    lastResult = signs.CurrentResult;
                }
                bool previous = cue != null && !KeywordsOnly && (signs.CurrentResult != extractor.LastResult ||
                    text.text.Replace('\n',' ') != signs.CurrentResult.SourceText);
                bool ok = true;
                if (cue != null && weight > 0)
                {
                    if (observed.Add(cue) && cue == signs.CurrentResult.Motions[0]) FirstHighlight?.Invoke();
                    if (previous)
                    {
                        previousFrames++;
                        ok &= history.text == "이전 수어   " + cue.Item.label;
                    }
                    else
                    {
                        int slot = cue.KeywordIndex;
                        ok &= chips[slot].gameObject.activeInHierarchy && labels[slot].text == cue.Item.label;
                    }
                }
                for (int i = 0; i < chips.Length; ++i)
                {
                    float expected = !previous && cue?.KeywordIndex == i ? weight : 0;
                    ok &= Mathf.Abs(chips[i].material.GetFloat("_Active") - expected) < .001f;
                }
                var painted = !KeywordsOnly && !previous && weight > 0 ? cue : null;
                ok &= highlight.Painted == painted;
                if (!ok && ++mismatches <= 4)
                    Debug.LogError($"[PT-SYNC] mismatch sign={cue?.WordId} weight={weight:F2} previous={previous} painted={highlight.Painted?.WordId}");
            }
        }

        internal bool Finish(int expected, bool requireOverlap = false)
        {
            stopped = true;
            bool ok = frames > 0 && blankFrames == 0 && mismatches == 0 && observed.Count == expected && (!requireOverlap || previousFrames > 0);
            Debug.Log($"[PT-TRANSITION] count={handoffs} meanMs={sumGap*1000/Mathf.Max(1,handoffs):F1} maxMs={longestGap*1000:F1} maxWeightStep={largestStep:F3} blankFrames={blankFrames}");
            Debug.Log($"[PT-SYNC] success={ok} signs={observed.Count}/{expected} frames={frames} previous={previousFrames} mismatches={mismatches}");
            return ok;
        }
    }
}
