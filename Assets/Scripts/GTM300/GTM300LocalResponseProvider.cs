// -----------------------------------------------------------------------------
//  GTM300LocalResponseProvider.cs
//  외부 서비스 없이 동작하는 한국어 규칙 기반 응답기입니다.
//
//  STT 결과를 받고 짧은 응답 문장을 만들며, 다음 TTS 단계는
//  IGTM300ResponseConsumer 를 구현해 이 결과를 받을 수 있습니다.
// -----------------------------------------------------------------------------
using System;
using UnityEngine;

namespace Panacea.GTM300
{
    [Serializable]
    public sealed class GTM300Response
    {
        public string InputText { get; private set; }
        public string Text { get; private set; }
        public DateTime CreatedAtUtc { get; private set; }

        public GTM300Response(string inputText, string text)
        {
            InputText = inputText;
            Text = text;
            CreatedAtUtc = DateTime.UtcNow;
        }
    }

    /// <summary>향후 TTS 또는 응답 표시 UI가 구현할 수신 계약입니다.</summary>
    public interface IGTM300ResponseConsumer
    {
        void ReceiveResponse(GTM300Response response);
    }

    public class GTM300LocalResponseProvider : MonoBehaviour, IGTM300SpeechResultConsumer
    {
        [Header("Options")]
        [Tooltip("테스트 자막도 응답 생성 흐름에 보냅니다.")]
        public bool respondToTestResults = true;
        public bool showDesktopPreview = true;

        public GTM300Response LastResponse { get; private set; }
        public event Action<GTM300Response> OnResponseCreated;

        private GUISkin desktopSkin;

        public void ReceiveSpeechResult(GTM300SpeechResult result)
        {
            if (result == null || string.IsNullOrWhiteSpace(result.Text)) return;
            if (result.Source == GTM300SpeechResultSource.Test && !respondToTestResults) return;

            string responseText = CreateResponse(result.Text);
            LastResponse = new GTM300Response(result.Text, responseText);
            OnResponseCreated?.Invoke(LastResponse);
            DispatchToConsumers(LastResponse);

            Debug.Log($"[GTM300-RESPONSE] 입력=\"{result.Text}\" → 응답=\"{responseText}\"");
        }

        private static string CreateResponse(string input)
        {
            string normalized = input.Replace(" ", "");

            if (normalized.Contains("안녕")) return "안녕하세요. 무엇을 도와드릴까요?";
            if (normalized.Contains("고마") || normalized.Contains("감사")) return "천만에요. 더 필요한 점이 있으면 말씀해 주세요.";
            if (normalized.Contains("이름")) return "저는 GTM300 음성 자막 도우미입니다.";
            if (normalized.Contains("도움") || normalized.Contains("할수있"))
                return "현재는 말씀을 한국어 자막으로 표시하고 있습니다.";

            return "말씀하신 내용을 확인했습니다.";
        }

        private void DispatchToConsumers(GTM300Response response)
        {
            int receiverCount = 0;
            foreach (var behaviour in FindObjectsOfType<MonoBehaviour>())
            {
                if (behaviour == this) continue;
                if (!(behaviour is IGTM300ResponseConsumer consumer)) continue;

                consumer.ReceiveResponse(response);
                receiverCount++;
            }

            Debug.Log($"[GTM300-RESPONSE] 다음 단계 전달: receivers={receiverCount}");
        }

        private void OnGUI()
        {
            if (!showDesktopPreview || LastResponse == null) return;

            var previousSkin = GUI.skin;
            EnsureDesktopSkin();
            GUI.skin = desktopSkin;
            GUI.Box(new Rect(Screen.width - 310f, 222f, 280f, 78f),
                "응답 준비됨 (TTS 연결 대기)\n" + LastResponse.Text);
            GUI.skin = previousSkin;
        }

        private void EnsureDesktopSkin()
        {
            if (desktopSkin != null) return;
            desktopSkin = Instantiate(GUI.skin);
            var font = GTM300TextUtil.GetFont();
            if (font != null) desktopSkin.font = font;
            desktopSkin.box.fontSize = 14;
            desktopSkin.box.alignment = TextAnchor.MiddleCenter;
            desktopSkin.box.wordWrap = true;
        }
    }
}
