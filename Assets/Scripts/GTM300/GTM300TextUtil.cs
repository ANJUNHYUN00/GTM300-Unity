// -----------------------------------------------------------------------------
//  GTM300TextUtil.cs
//  런타임에 OS 폰트를 직접 불러옵니다.
//
//  AssetDatabase.GetBuiltinExtraResource<Font>("Arial.ttf" / "LegacyRuntime.ttf") 는
//  Unity 버전에 따라 둘 다 없을 수 있고, 실패 시 예외를 던져 씬 생성을 중단시킵니다.
//  (이 프로젝트에서 실제로 그랬습니다)
//  그래서 에디터 타임에 폰트를 묶지 않고, 실행 시점에 OS 에서 가져옵니다.
// -----------------------------------------------------------------------------
using UnityEngine;
using System.Text.RegularExpressions;

namespace Panacea.GTM300
{
    public static class GTM300TextUtil
    {
        private static Font cached;
        // Keep decimal points and sentence punctuation. Replace middle dots between
        // words with one space so adjacent Korean words don't run together.
        private static readonly Regex MiddleDots = new Regex(
            @"[ \t]*[·ㆍ•∙⋅・‧･·⸱][·ㆍ•∙⋅・‧･·⸱ \t]*");

        public static string Caption(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return MiddleDots.Replace(text, " ").Trim();
        }

        /// <summary>한글이 되는 OS 폰트를 우선 찾습니다. 실패하면 설치된 아무 폰트나 씁니다.</summary>
        public static Font GetFont()
        {
            if (cached != null) return cached;

            string[] preferred =
            {
                "Malgun Gothic", "맑은 고딕", "NanumGothic", "나눔고딕",
                "Segoe UI", "Arial", "Tahoma", "Verdana",
            };

            foreach (var name in preferred)
            {
                try
                {
                    var f = Font.CreateDynamicFontFromOSFont(name, 48);
                    if (f != null)
                    {
                        cached = f;
                        Debug.Log($"[GTM300-UI] 폰트: {name}");
                        return cached;
                    }
                }
                catch { /* 없는 폰트 */ }
            }

            try
            {
                var names = Font.GetOSInstalledFontNames();
                if (names != null && names.Length > 0)
                {
                    cached = Font.CreateDynamicFontFromOSFont(names[0], 48);
                    Debug.LogWarning($"[GTM300-UI] 선호 폰트 없음 → '{names[0]}' 사용");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[GTM300-UI] 폰트를 하나도 불러오지 못했습니다: {e.Message}");
            }

            return cached;
        }

        /// <summary>자식의 모든 Text 에 런타임 폰트를 채워 넣습니다.</summary>
        public static void ApplyFont(GameObject root)
        {
            if (root == null) return;
            var font = GetFont();
            if (font == null) return;

            foreach (var t in root.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                t.font = font;
            }
        }
    }
}
