// -----------------------------------------------------------------------------
// GTM300DesktopUi.cs
// 데스크톱 검증 화면에 공통으로 쓰는 가벼운 IMGUI 시각 스타일입니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    public static class GTM300DesktopUi
    {
        public static readonly Color Ink = new Color(0.055f, 0.075f, 0.12f, 0.96f);
        public static readonly Color Card = new Color(0.095f, 0.135f, 0.21f, 0.98f);
        public static readonly Color CardRaised = new Color(0.13f, 0.19f, 0.28f, 1f);
        public static readonly Color Accent = new Color(0.18f, 0.72f, 0.93f, 1f);
        public static readonly Color AccentHover = new Color(0.29f, 0.80f, 1f, 1f);
        public static readonly Color Text = new Color(0.91f, 0.95f, 1f, 1f);
        public static readonly Color MutedText = new Color(0.63f, 0.72f, 0.82f, 1f);

        public static GUISkin CreateSkin(int labelSize, int buttonSize, int boxSize)
        {
            var skin = Object.Instantiate(GUI.skin);
            var font = GTM300TextUtil.GetFont();
            if (font != null) skin.font = font;

            skin.label.fontSize = labelSize;
            skin.label.normal.textColor = Text;
            skin.label.wordWrap = true;

            skin.button = MakeButtonStyle(buttonSize);
            skin.box = MakeCardStyle(boxSize);
            skin.window = MakeCardStyle(labelSize + 6);
            skin.window.fontStyle = FontStyle.Bold;
            skin.window.padding = new RectOffset(24, 24, 48, 24);
            skin.window.normal.textColor = Text;
            return skin;
        }

        public static GUIStyle MakeTitleStyle(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
            };
            style.normal.textColor = Text;
            return style;
        }

        public static GUIStyle MakeMetaStyle(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                wordWrap = true,
            };
            style.normal.textColor = MutedText;
            return style;
        }

        private static GUIStyle MakeButtonStyle(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.button)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(14, 14, 8, 8),
            };
            style.normal.background = MakeTexture(CardRaised);
            style.hover.background = MakeTexture(new Color(0.19f, 0.30f, 0.42f, 1f));
            style.active.background = MakeTexture(Accent);
            style.normal.textColor = Text;
            style.hover.textColor = Color.white;
            style.active.textColor = Ink;
            return style;
        }

        private static GUIStyle MakeCardStyle(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.box)
            {
                fontSize = fontSize,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                padding = new RectOffset(16, 16, 14, 14),
            };
            style.normal.background = MakeTexture(Card);
            style.normal.textColor = Text;
            return style;
        }

        private static Texture2D MakeTexture(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
