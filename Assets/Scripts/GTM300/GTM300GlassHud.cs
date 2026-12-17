using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Panacea.GTM300
{
    // World-space UI: the laptop and the calibrated glasses cameras see the same content.
    public sealed class GTM300GlassHud : MonoBehaviour
    {
        private readonly List<Material> materials = new List<Material>();
        private readonly Text[] chips = new Text[3];
        private readonly Material[] fills = new Material[3];
        private readonly RectTransform[] bars = new RectTransform[5];
        private readonly float[] emphasis = new float[3];
        private readonly float[] widths = new float[3];
        private static readonly Color Mint = new Color(.61f, .985f, .96f);
        private static readonly Color Ink = new Color(.035f,.13f,.18f);
        private static readonly Color History = new Color(.76f,.84f,.91f);
        private Text body, context;
        private GTM300CaptionHighlight highlight;
        private RectTransform row, signal;
        private Shader glass;
        private GTM300SignVideoPlayer player;
        internal GTM300SignVideoPlayer Player => player;
        private GTM300Welcome welcome;
        internal bool ShowingWelcome => welcome != null;
        private GTM300KeywordResult result, rowSource, previousSource;
        private GTM300SignCue previousCue;
        private string sentence = "", prior = "";
        private bool onlyKeywords, listening, error;

        private static RectTransform RectOf(Transform parent, string title, float w, float h, float x, float y)
        {
            var rect = new GameObject(title, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Place(rect, w, h, x, y);
            return rect;
        }

        private static void Place(RectTransform rect, float w, float h, float x, float y)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
        }

        private Material Pane(RectTransform rect, float radius, int style)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            var mat = new Material(glass);
            materials.Add(mat);
            mat.SetVector("_Shape", new Vector4(rect.sizeDelta.x, rect.sizeDelta.y, radius, style));
            image.material = mat;
            return mat;
        }

        private static Text Label(RectTransform rect, int max, int min, Color color)
        {
            var t = rect.GetComponent<Text>() ?? rect.gameObject.AddComponent<Text>();
            t.enabled = true;
            t.font = GTM300TextUtil.GetFont();
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.fontStyle = FontStyle.Bold;
            t.fontSize = max;
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = max;
            t.resizeTextMinSize = min;
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            t.text = "";
            return t;
        }

        public void Build(Text main, RectTransform avatar, GTM300OfflineWhisperStt speechInput)
        {
            glass = Resources.Load<Shader>("GTM300Glass");
            var panel = (RectTransform)main.transform.parent;
            panel.sizeDelta = new Vector2(1180, 310);
            var old = panel.GetComponent<Image>();
            if (old != null) old.enabled = false;
            foreach (var fx in main.GetComponents<Shadow>()) fx.enabled = false;
            var backdrop = RectOf(panel, "Glass", 1180, 310, 0, 0);
            Pane(backdrop, 57, 0).SetFloat("_Stroke", 0);
            backdrop.SetAsFirstSibling();
            body = Label(main.rectTransform, 53, 22, Color.white);
            highlight = body.gameObject.AddComponent<GTM300CaptionHighlight>();
            context = Label(RectOf(panel, "Previous", 1040, 48, 0, 0), 30, 21, History);
            context.fontStyle = FontStyle.Normal;
            row = RectOf(panel, "Keywords", 1100, 82, 0, 0);
            for (int i = 0; i < 3; i++)
            {
                var chip = RectOf(row, "Word " + (i+1), 200, 82, 0, 0);
                fills[i] = Pane(chip, 34, 1);
                chips[i] = Label(RectOf(chip, "Label", 160, 74, 0, 0), 42, 27, Mint);
            }
            signal = RectOf(panel, "Voice", 92, 56, 0, 53);
            for (int i = 0; i < bars.Length; i++)
            {
                bars[i] = RectOf(signal, "Level", 8, 36, (i-2)*16, 0);
                var img = bars[i].gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.color = Mint;
            }
            if (avatar != null)
            {
                avatar.sizeDelta = new Vector2(864, 864);
                player = avatar.GetComponent<GTM300SignVideoPlayer>() ?? avatar.gameObject.AddComponent<GTM300SignVideoPlayer>();
                player.SpeechInput = speechInput;
                var glow = RectOf(avatar, "Edge light", 975, 890, 0, 0);
                Pane(glow, 0, 2);
                glow.SetAsFirstSibling();
            }
            var intro = Resources.Load<Shader>("GTM300Welcome");
            if (intro != null && intro.isSupported) welcome = new GTM300Welcome(panel, avatar, intro);
            Sync(true);
        }

        public void Keywords(GTM300KeywordResult words)
        {
            if (words != null) DismissWelcome();
            result = words;
            if (player != null) player.Submit(words);
            Sync(true);
        }

        public void Display(string text, string previous, bool waiting, bool failed, bool idle = false)
        {
            if (!idle) DismissWelcome();
            sentence = GTM300TextUtil.Caption(text);
            prior = GTM300TextUtil.Caption(previous);
            listening = waiting;
            error = failed;
            Sync(true);
        }

        public void SetMode(bool keywordsOnly)
        {
            onlyKeywords = keywordsOnly;
            Sync(true);
        }

        // Run after both the recognizer and the video player's Update, before the
        // canvas rebuild. Compare utterance identity even if the text is repeated.
        private void Sync(bool layout)
        {
            if (body == null) return;
            var signing = player == null || error ? null : player.SigningResult;
            var cue = signing == null ? null : player.CurrentCue;
            float weight = cue == null ? 0 : player.MotionWeight;
            // In full-text mode the transcript is live. In keyword-only mode the
            // row belongs to the signing utterance until its final clip ends.
            var words = error ? null : onlyKeywords ? signing ?? result : listening ? null : result;
            var previous = signing != words ? signing : null;
            var carried = previous == null ? null : cue ?? (previous == previousSource ? previousCue : null);
            if (layout || rowSource != words || previousSource != previous || previousCue != carried)
            {
                rowSource = words;
                previousSource = previous;
                previousCue = carried;
                Layout();
            }
            if (carried != null) context.color = Color.Lerp(History, Mint, weight);
            var current = signing == words ? cue : null;
            highlight.SetCue(!onlyKeywords && !listening && sentence == words?.SourceText ? current : null, weight);
            for (int i = 0; i < chips.Length; i++)
            {
                float to = current?.KeywordIndex == i ? weight : 0;
                if (emphasis[i] == to) continue;
                emphasis[i] = to;
                fills[i].SetFloat("_Active", to);
                chips[i].color = Color.Lerp(Mint, Ink, to);
            }
        }

        // Measure the glyphs after Unity wraps and fits the text. Font line boxes
        // include different amounts of unused space above and below Korean glyphs.
        private static (float height, float center) Measure(Text label)
        {
            if (string.IsNullOrEmpty(label.text)) return (0, 0);
            var generator = label.cachedTextGeneratorForLayout;
            var settings = label.GetGenerationSettings(label.rectTransform.rect.size);
            if (!generator.Populate(label.text, settings)) return (label.rectTransform.rect.height, 0);
            var vertices = generator.verts;
            if (vertices.Count == 0) return (0, 0);
            float low = vertices[0].position.y, high = low;
            for (int i = 1; i < vertices.Count; i++)
            {
                float y = vertices[i].position.y;
                low = Mathf.Min(low, y);
                high = Mathf.Max(high, y);
            }
            return ((high-low)/label.pixelsPerUnit, (high+low)*.5f/label.pixelsPerUnit);
        }

        private void CenterRows(bool history, bool showSignal, bool showChips, bool focus)
        {
            row.anchoredPosition = Vector2.zero;
            if (focus) return;
            float panelHeight = ((RectTransform)row.parent).rect.height;
            float header = history ? context.rectTransform.rect.height : showSignal ? signal.rect.height : 0;
            float footer = showChips ? row.rect.height : 0;
            int spaces = 2 + (header > 0 ? 1 : 0) + (showChips ? 1 : 0);
            float maxHeight = panelHeight - header - footer - 16 * spaces;
            Place(body.rectTransform, 1100, maxHeight, 0, 0);
            var text = Measure(body);
            var previous = Measure(context);
            if (history) header = previous.height;
            float gap = (panelHeight - header - text.height - footer) / spaces;
            float top = panelHeight * .5f - gap;
            if (history)
                context.rectTransform.anchoredPosition = new Vector2(0, top-header*.5f-previous.center);
            else if (showSignal)
                signal.anchoredPosition = new Vector2(0, top-header*.5f);
            if (header > 0) top -= header + gap;
            body.rectTransform.anchoredPosition = new Vector2(0, top-text.height*.5f-text.center);
            if (showChips)
                row.anchoredPosition = new Vector2(0, -panelHeight*.5f+gap+footer*.5f);
        }

        private void Layout()
        {
            if (body == null) return;
            int count = rowSource == null ? 0 : Mathf.Min(3, rowSource.Keywords.Length);
            bool focus = onlyKeywords && count > 0;
            bool history = !focus && !error && (previousCue != null || (!string.IsNullOrEmpty(prior) && prior.Length <= 43));
            context.text = previousCue != null ? "이전 수어   " + GTM300TextUtil.Caption(previousCue.Item.label) : history ? prior : "";
            context.color = History;
            context.fontStyle = previousCue == null ? FontStyle.Normal : FontStyle.Bold;
            body.text = focus ? "" : sentence;
            // Keep two clauses on separate lines when the whole sentence won't fit.
            // The recognition result remains unchanged.
            if (!focus && !listening && body.preferredWidth > 1100 && sentence.Length <= 48)
            {
                int split = sentence.IndexOfAny(new[] { '.', '!', '?', '。' });
                if (split > sentence.Length/4 && split < sentence.Length*3/4 &&
                    split+1 < sentence.Length && sentence[split+1] == ' ')
                    body.text = sentence.Substring(0,split+1) + "\n" + sentence.Substring(split+2);
            }
            body.color = error ? new Color(1,.75f,.6f) : Color.white;
            signal.gameObject.SetActive(listening && !history && !focus);
            CenterRows(history, signal.gameObject.activeSelf, count > 0, focus);
            float total = 0;
            const float gap = 19;
            for (int i = 0; i < 3; i++)
            {
                chips[i].transform.parent.gameObject.SetActive(i < count);
                if (i >= count) continue;
                chips[i].text = GTM300TextUtil.Caption(rowSource.Keywords[i]);
                widths[i] = Mathf.Clamp(chips[i].preferredWidth + 90, 188, 510);
                total += widths[i];
            }
            if (count == 0) return;
            float scale = Mathf.Min(1, (1090 - gap*(count-1))/total);
            float x = -(total*scale + gap*(count-1))/2;
            for (int i = 0; i < count; i++)
            {
                float w = widths[i] * scale;
                var chip = (RectTransform)chips[i].transform.parent;
                Place(chip, w, 82, x+w/2, 0);
                Place(chips[i].rectTransform, w-36, 74, 0, 0);
                chips[i].rectTransform.anchoredPosition = new Vector2(0, -Measure(chips[i]).center);
                fills[i].SetVector("_Shape", new Vector4(w,82,34,1));
                x += w + gap;
            }
        }

        private void LateUpdate()
        {
            if (body == null) return;
            if (welcome != null && (player?.SpeechInput?.SpeechUnderway == true || welcome.Tick()))
                DismissWelcome();
            Sync(false);
            if (signal.gameObject.activeInHierarchy)
                for (int i = 0; i < bars.Length; i++)
                {
                    float h = 13 + (2 - Mathf.Abs(i-2))*9 + 14*(.5f+.5f*Mathf.Sin(Time.unscaledTime*5+i*1.3f));
                    bars[i].sizeDelta = new Vector2(8,h);
                }
        }

        internal void DismissWelcome()
        {
            welcome?.Dispose();
            welcome = null;
        }

        private void OnDisable() => DismissWelcome();

        private void OnDestroy()
        {
            foreach (var mat in materials) Destroy(mat);
        }
    }
}
