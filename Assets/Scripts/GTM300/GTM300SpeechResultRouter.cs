// -----------------------------------------------------------------------------
//  GTM300SpeechResultRouter.cs
//  STT 최종 문장을 다음 기능(규칙 응답, AI 응답, TTS 등)에 전달하는 공용 연결점입니다.
//
//  아직 응답이나 TTS를 구현하지 않습니다. 이후 컴포넌트가
//  IGTM300SpeechResultConsumer 를 구현하면 자동으로 결과를 받을 수 있습니다.
// -----------------------------------------------------------------------------
using System;
using UnityEngine;

namespace Panacea.GTM300
{
    public enum GTM300SpeechResultSource { Dictation, Test }

    [Serializable]
    public sealed class GTM300SpeechResult
    {
        public string Text { get; private set; }
        public GTM300SpeechResultSource Source { get; private set; }
        public DateTime ReceivedAtUtc { get; private set; }

        public GTM300SpeechResult(string text, GTM300SpeechResultSource source)
        {
            Text = text;
            Source = source;
            ReceivedAtUtc = DateTime.UtcNow;
        }
    }

    /// <summary>향후 응답 생성기나 TTS 컴포넌트가 구현할 수신 계약입니다.</summary>
    public interface IGTM300SpeechResultConsumer
    {
        void ReceiveSpeechResult(GTM300SpeechResult result);
    }

    public class GTM300SpeechResultRouter : MonoBehaviour
    {
        public event Action<GTM300SpeechResult> OnResultPublished;

        public void Publish(string text, GTM300SpeechResultSource source)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            var result = new GTM300SpeechResult(text.Trim(), source);
            OnResultPublished?.Invoke(result);

            int receiverCount = 0;
            foreach (var behaviour in FindObjectsOfType<MonoBehaviour>())
            {
                if (behaviour == this || !behaviour.isActiveAndEnabled) continue;
                if (!(behaviour is IGTM300SpeechResultConsumer consumer)) continue;

                consumer.ReceiveSpeechResult(result);
                receiverCount++;
            }

            Debug.Log($"[GTM300-SPEECH] source={source}, receivers={receiverCount}");
        }
    }
}
