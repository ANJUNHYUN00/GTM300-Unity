// -----------------------------------------------------------------------------
//  GTM300WindowsTextToSpeech.cs
//  Windows에 기본 포함된 SAPI(SpVoice)로 응답 문장을 재생합니다.
//
//  System.Speech DLL을 직접 참조하지 않고 COM 리플렉션을 사용하므로,
//  Unity 프로젝트에 별도 패키지나 플러그인을 추가하지 않습니다.
// -----------------------------------------------------------------------------
using System;
using System.Reflection;
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300WindowsTextToSpeech : MonoBehaviour, IGTM300ResponseConsumer
    {
        private const int SpeakAsync = 1;
        private const int PurgeBeforeSpeak = 2;

        [Header("Voice")]
        [Range(0, 100)] public int volume = 80;
        [Range(-10, 10)] public int rate = 0;
        [Tooltip("설치된 음성 이름에 이 단어가 있으면 우선 선택합니다. 쉼표로 구분합니다.")]
        public string preferredKoreanVoiceTerms = "Korean,한국,Heami,SunHi";
        [Tooltip("새 응답이 오면 이전 음성을 중단하고 최신 응답을 말합니다.")]
        public bool interruptPreviousSpeech = true;
        public bool showDesktopStatus = true;

        public bool IsAvailable { get; private set; }
        public string StatusMessage { get; private set; } = "TTS 준비 중";
        public string LastSpokenText { get; private set; } = "";

        private object voice;
        private Type voiceType;
        private GUISkin desktopSkin;

        private void Awake() => InitializeVoice();

        public void ReceiveResponse(GTM300Response response)
        {
            if (response == null) return;
            Speak(response.Text);
        }

        /// <summary>테스트 버튼이나 다른 응답 제공자가 직접 호출할 수 있습니다.</summary>
        public void Speak(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (!IsAvailable)
            {
                Debug.LogWarning("[GTM300-TTS] Windows 음성을 사용할 수 없습니다: " + StatusMessage);
                return;
            }

            try
            {
                int flags = SpeakAsync | (interruptPreviousSpeech ? PurgeBeforeSpeak : 0);
                InvokeMember(voice, "Speak", text, flags);
                LastSpokenText = text;
                StatusMessage = "재생 중: " + text;
                Debug.Log("[GTM300-TTS] 재생: " + text);
            }
            catch (Exception e)
            {
                StatusMessage = "음성 재생 실패";
                Debug.LogError("[GTM300-TTS] 재생 실패: " + e.Message);
            }
        }

        public void StopSpeaking()
        {
            if (!IsAvailable) return;

            try
            {
                InvokeMember(voice, "Speak", "", SpeakAsync | PurgeBeforeSpeak);
                StatusMessage = "음성 재생 중지";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GTM300-TTS] 중지 실패: " + e.Message);
            }
        }

        private void InitializeVoice()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (voiceType == null)
                {
                    StatusMessage = "Windows SAPI 음성 엔진을 찾지 못했습니다.";
                    return;
                }

                voice = Activator.CreateInstance(voiceType);
                SetProperty(voice, "Volume", volume);
                SetProperty(voice, "Rate", rate);

                string selected = SelectPreferredKoreanVoice();
                IsAvailable = true;
                StatusMessage = string.IsNullOrEmpty(selected)
                    ? "Windows 기본 음성 준비됨"
                    : "음성 준비됨: " + selected;
                Debug.Log("[GTM300-TTS] " + StatusMessage);
            }
            catch (Exception e)
            {
                StatusMessage = "Windows 음성 초기화 실패";
                Debug.LogError("[GTM300-TTS] 초기화 실패: " + e.Message);
            }
#else
            StatusMessage = "Windows Standalone에서만 사용할 수 있습니다.";
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private string SelectPreferredKoreanVoice()
        {
            object voices;
            try { voices = InvokeMember(voice, "GetVoices", "", ""); }
            catch { return ""; }

            int count;
            try { count = Convert.ToInt32(GetProperty(voices, "Count")); }
            catch { return ""; }

            string[] terms = preferredKoreanVoiceTerms.Split(',');
            for (int i = 0; i < count; i++)
            {
                object token = InvokeMember(voices, "Item", i);
                string description = "";
                try { description = Convert.ToString(InvokeMember(token, "GetDescription", 0)); }
                catch { /* 일부 SAPI 음성은 설명 조회를 지원하지 않습니다. */ }

                foreach (string rawTerm in terms)
                {
                    string term = rawTerm.Trim();
                    if (term.Length == 0 || description.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    SetProperty(voice, "Voice", token);
                    return description;
                }
            }
            return "";
        }

        private static object InvokeMember(object target, string name, params object[] args)
        {
            return target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args);
        }

        private static object GetProperty(object target, string name)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);
        }

        private static void SetProperty(object target, string name, object value)
        {
            target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new[] { value });
        }
#endif

        private void OnGUI()
        {
            if (!showDesktopStatus) return;

            var previousSkin = GUI.skin;
            EnsureDesktopSkin();
            GUI.skin = desktopSkin;
            GUI.Box(new Rect(Screen.width - 310f, 308f, 280f, 68f),
                "Windows TTS\n" + StatusMessage);
            if (IsAvailable && GUI.Button(new Rect(Screen.width - 166f, 382f, 136f, 34f), "음성 중지")) StopSpeaking();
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
            desktopSkin.button.fontSize = 15;
        }

        private void OnDestroy()
        {
            StopSpeaking();
            voice = null;
            voiceType = null;
        }
    }
}
