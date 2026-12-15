using UnityEngine;
using UnityEngine.UI;

namespace Panacea.GTM300
{
    // Colour the existing glyphs. Keep the plain transcript, its line breaks and
    // the measured text bounds unchanged; never treat microphone input as tags.
    [RequireComponent(typeof(Text))]
    public sealed class GTM300CaptionHighlight : BaseMeshEffect
    {
        private GTM300SignCue cue;
        private float weight;
        private static readonly Color32 Mint = new Color32(89, 255, 225, 255);
        internal GTM300SignCue Painted { get; private set; }

        internal void SetCue(GTM300SignCue next, float amount)
        {
            if (cue == next && weight == amount) return;
            cue = next;
            weight = amount;
            graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            Painted = null;
            if (!IsActive() || cue == null || cue.Length == 0 || weight <= 0) return;
            string text = ((Text)graphic).text;
            int first = cue.Start, end = first + cue.Length;
            if (first < 0 || end > text.Length) return;
            int quads = mesh.currentVertCount / 4;
            // Depending on the font, Unity may omit whitespace quads. Never guess
            // at an offset if the generator truncated or substituted other glyphs.
            if (quads != text.Length)
            {
                int spaces = 0, breaks = 0;
                foreach (char c in text)
                {
                    if (char.IsWhiteSpace(c)) spaces++;
                    if (c == '\n') breaks++;
                }
                bool allSpaces = quads == text.Length - spaces;
                if (!allSpaces && quads != text.Length - breaks) return;
                for (int i = end-1; i >= 0; --i)
                {
                    if (allSpaces ? !char.IsWhiteSpace(text[i]) : text[i] != '\n') continue;
                    if (i < first) first--;
                    end--;
                }
            }
            if (end <= first) return;
            var vertex = new UIVertex();
            for (int i = first * 4; i < end * 4; ++i)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                vertex.color = Color32.Lerp(vertex.color, Mint, weight);
                mesh.SetUIVertex(vertex, i);
            }
            Painted = cue;
        }
    }
}
