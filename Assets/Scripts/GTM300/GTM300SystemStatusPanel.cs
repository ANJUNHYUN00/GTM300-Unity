// -----------------------------------------------------------------------------
// GTM300SystemStatusPanel.cs
// 음성 입력부터 키워드 자막, TTS까지의 준비 상태를 한 화면에 요약합니다.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300SystemStatusPanel : MonoBehaviour
    {
        [Header("Desktop Status")]
        public bool showDesktopStatus = true;
        public KeyCode toggleKey = KeyCode.F8;

        private GTM300KoreanSpeechCaption speech;
        private GTM300KoreanKeywordExtractor keywordExtractor;
        private GTM300LocalResponseProvider responseProvider;
        private GTM300WindowsTextToSpeech textToSpeech;
        private GTM300RuntimeTuner tuner;
        private GUISkin skin;

        private void Awake() => ResolveComponents();

        private void Update()
        {
            if (Input.GetKeyDown(toggleKey)) showDesktopStatus = !showDesktopStatus;
        }

        private void ResolveComponents()
        {
            if (speech == null) speech = FindObjectOfType<GTM300KoreanSpeechCaption>();
            if (keywordExtractor == null) keywordExtractor = FindObjectOfType<GTM300KoreanKeywordExtractor>();
            if (responseProvider == null) responseProvider = FindObjectOfType<GTM300LocalResponseProvider>();
            if (textToSpeech == null) textToSpeech = FindObjectOfType<GTM300WindowsTextToSpeech>();
            if (tuner == null) tuner = FindObjectOfType<GTM300RuntimeTuner>();
        }

        private void OnGUI()
        {
            if (!showDesktopStatus) return;

            ResolveComponents();
            EnsureSkin();
            var previousSkin = GUI.skin;
            GUI.skin = skin;

            var card = new Rect(Screen.width - 326f, 462f, 300f, 242f);
            GUI.Box(card, GUIContent.none);
            GUI.Label(new Rect(card.x + 16f, card.y + 12f, card.width - 32f, 24f),
                "시스템 준비 상태", GTM300DesktopUi.MakeTitleStyle(18));

            float y = card.y + 42f;
            DrawStatusRow(card, ref y, "입력", MicrophoneStatus());
            DrawStatusRow(card, ref y, "음성 인식", speech == null ? "연결 안 됨" :
                (speech.IsRecognizerReady ? speech.StatusMessage : "초기화 중"));
            DrawStatusRow(card, ref y, "자막", tuner == null ? "연결 안 됨" :
                (tuner.IsKeywordCaptionMode ? "핵심 키워드 모드" : "전체 문장 모드"));
            DrawStatusRow(card, ref y, "키워드", keywordExtractor == null || keywordExtractor.LastResult == null
                ? "대기 중" : keywordExtractor.LastResult.DisplayText);
            DrawStatusRow(card, ref y, "TTS", textToSpeech == null ? "연결 안 됨" : textToSpeech.StatusMessage);

            var previous = GUI.backgroundColor;
            GUI.backgroundColor = GTM300DesktopUi.Accent;
            if (GUI.Button(new Rect(card.x + 16f, card.y + 194f, 174f, 34f), "마이크 다시 확인 (F5)"))
                speech?.RefreshMicrophoneStatus();
            GUI.backgroundColor = GTM300DesktopUi.CardRaised;
            if (GUI.Button(new Rect(card.x + 200f, card.y + 194f, 84f, 34f), "숨기기"))
                showDesktopStatus = false;
            GUI.backgroundColor = previous;

            GUI.Label(new Rect(card.x + 16f, card.y + 230f, card.width - 32f, 18f),
                "F8 상태 패널 표시/숨기기", GTM300DesktopUi.MakeMetaStyle(12));
            GUI.skin = previousSkin;
        }

        private string MicrophoneStatus()
        {
            if (speech == null) return "연결 안 됨";
            if (!speech.IsGlassesMicrophoneDetected)
                return speech.requireGlassesMicrophone ? "글래스 마이크 필요" : "Windows 기본 입력 사용";
            return "감지됨: " + speech.PreferredMicrophoneDevice;
        }

        private static void DrawStatusRow(Rect card, ref float y, string label, string value)
        {
            GUI.Label(new Rect(card.x + 16f, y, 78f, 24f), label, GTM300DesktopUi.MakeMetaStyle(13));
            GUI.Label(new Rect(card.x + 94f, y, card.width - 110f, 24f), Truncate(value, 30),
                GTM300DesktopUi.MakeMetaStyle(13));
            y += 29f;
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return "대기 중";
            return value.Length <= maxLength ? value : value.Substring(0, maxLength - 1) + "…";
        }

        private void EnsureSkin()
        {
            if (skin == null) skin = GTM300DesktopUi.CreateSkin(14, 14, 14);
        }
    }
}
