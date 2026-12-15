using UnityEngine;
using UnityEngine.UI;

namespace Panacea.GTM300
{
    // One short presentation per HUD. Keep both live canvases running, even
    // when the selected viewing mode hides either one of them.
    internal sealed class GTM300Welcome
    {
        internal const float Duration = 1.2f;
        private readonly CanvasGroup caption, avatar, intro;
        private readonly float captionAlpha, avatarAlpha;
        private readonly RectTransform root;
        private readonly Material art;
        private readonly Canvas canvas;
        private double start = -1;
        private float scale;
        private int width, height;

        public GTM300Welcome(RectTransform panel, RectTransform model, Shader shader)
        {
            var go = new GameObject("PT Welcome", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            root = (RectTransform)go.transform;
            root.SetParent(panel.parent, false);
            root.sizeDelta = new Vector2(1120, 720);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            intro = go.GetComponent<CanvasGroup>();
            intro.blocksRaycasts = false;
            art = new Material(shader);
            var mark = new GameObject("Wave", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            mark.rectTransform.SetParent(root, false);
            mark.rectTransform.sizeDelta = root.sizeDelta;
            mark.material = art;
            mark.raycastTarget = false;

            var title = new GameObject("Introduction", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            title.rectTransform.SetParent(root, false);
            title.rectTransform.sizeDelta = new Vector2(1100, 96);
            title.rectTransform.anchoredPosition = new Vector2(0, -93);
            title.font = GTM300TextUtil.GetFont();
            title.fontStyle = FontStyle.Bold;
            title.fontSize = 48;
            title.alignment = TextAnchor.MiddleCenter;
            title.raycastTarget = false;
            title.supportRichText = true;
            title.text = "말하면 <color=#94F6EA>자막과 수어</color>로 보여드려요";

            caption = panel.GetComponent<CanvasGroup>() ?? panel.gameObject.AddComponent<CanvasGroup>();
            captionAlpha = caption.alpha;
            if (model != null)
            {
                avatar = model.GetComponent<CanvasGroup>() ?? model.gameObject.AddComponent<CanvasGroup>();
                avatarAlpha = avatar.alpha;
            }
            Reveal(0);
        }

        private void Reveal(float t)
        {
            if (caption != null) caption.alpha = captionAlpha*t;
            if (avatar != null) avatar.alpha = avatarAlpha*t;
        }

        // Start the clock on the first rendered scene frame, after synchronous
        // setup. A slow microphone or a paused game clock cannot extend the intro.
        internal bool Tick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (start < 0) start = now;
            float elapsed = (float)(now-start);
            if (elapsed >= Duration) return true;
            var eye = GTM300RuntimeTuner.FindGlassesLayoutCamera();
            if (eye == null) return true;
            if (eye != canvas.worldCamera || width != eye.pixelWidth || height != eye.pixelHeight)
            {
                width = eye.pixelWidth;
                height = eye.pixelHeight;
                canvas.worldCamera = eye;
                var centre = eye.ViewportToWorldPoint(new Vector3(.5f, .5f, 1.6f));
                var top = eye.ViewportToWorldPoint(new Vector3(.5f, 1, 1.6f));
                var right = eye.ViewportToWorldPoint(new Vector3(1, .5f, 1.6f));
                root.position = centre;
                scale = Mathf.Min(Vector3.Distance(top, centre)*2.2f, Vector3.Distance(right, centre)*1.76f) / root.rect.width;
            }
            float appear = Mathf.SmoothStep(0, 1, elapsed/.18f);
            intro.alpha = (.55f+.45f*appear) * Mathf.SmoothStep(1, 0, (elapsed-.88f)/.20f);
            root.localScale = Vector3.one * (scale * (.958f+.042f*appear));
            art.SetFloat("_Phase", elapsed);
            Reveal(Mathf.SmoothStep(0, 1, (elapsed-.98f)/.22f));
            return false;
        }

        public void Dispose()
        {
            Reveal(1);
            if (root != null)
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
            Object.Destroy(art);
        }
    }
}
