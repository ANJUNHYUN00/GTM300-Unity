// -----------------------------------------------------------------------------
//  GTM300KoreanSpeechCaption.cs
//  Windows 내장 받아쓰기(DictationRecognizer)로 한국어 발화를 자막에 표시합니다.
//
//  - Space를 누르고 있는 동안 듣습니다.
//  - 노트북 화면의 [듣기 시작/중지] 버튼과 테스트 자막 버튼을 사용할 수 있습니다.
//  - 음성은 앱 밖으로 전송하거나 파일로 저장하지 않습니다.
//
//  Windows 설정 > 개인 정보 및 보안 > 음성에서 온라인 음성 인식이 허용되어야 하며,
//  한국어 음성 인식 기능이 설치되어 있어야 합니다.
// -----------------------------------------------------------------------------
using System;
using UnityEngine;
using UnityEngine.UI;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using UnityEngine.Windows.Speech;
#endif

namespace Panacea.GTM300
{
    public class GTM300KoreanSpeechCaption : MonoBehaviour
    {
        [Header("Caption")]
        [Tooltip("비우면 PhotoAvatar 씬의 Caption 하위 Text를 자동으로 찾습니다.")]
        public Text captionText;
        [TextArea] public string waitingCaption = "버튼을 누르고 말씀해 주세요.";
        [Tooltip("자막에 테두리를 넣어 밝은 배경에서도 읽기 쉽게 만듭니다.")]
        public bool improveCaptionReadability = true;
        [Tooltip("자막 뒤에 반투명 배경 카드를 표시해 글래스 화면에서 대비를 높입니다.")]
        public bool useCaptionBackdrop = true;
        public Color captionBackdropColor = new Color(0.02f, 0.04f, 0.08f, 0.72f);

        [Header("Push To Talk")]
        [Tooltip("이 키를 누르고 있는 동안만 듣습니다.")]
        public KeyCode pushToTalkKey = KeyCode.Space;
        [Range(3f, 20f)] public float initialSilenceTimeoutSeconds = 8f;
        [Range(2f, 12f)] public float autoSilenceTimeoutSeconds = 4f;
        public bool showDesktopControl = true;

        [Header("Preferred Glasses Microphone")]
        [Tooltip("Windows에 표시되는 글래스 마이크 이름입니다. 정확한 이름을 알면 여기에 입력하세요.")]
        public string preferredMicrophoneName = "";
        [Tooltip("정확한 이름이 없을 때 글래스 마이크 후보를 찾는 키워드입니다.")]
        public string[] preferredMicrophoneKeywords = { "GTM", "PANACEA", "USB Audio", "USB PnP" };
        [Tooltip("켜면 글래스 마이크 후보가 감지되지 않을 때 음성 인식을 시작하지 않습니다. Windows 기본 입력도 글래스 마이크로 설정해야 합니다.")]
        public bool requireGlassesMicrophone = true;

        [Header("Test Mode")]
        [Tooltip("마이크 없이도 자막 배치와 다음 단계 연결을 확인할 수 있습니다.")]
        public bool showTestControls = true;
        public bool publishTestResults = true;

        [Header("Result Pipeline")]
        [Tooltip("비우면 같은 컨트롤러 오브젝트에서 자동으로 찾습니다.")]
        public GTM300SpeechResultRouter resultRouter;

        public bool IsListening { get; private set; }
        public string LastRecognizedText { get; private set; } = "";
        public string StatusMessage { get; private set; } = "준비 중";
        public string PreferredMicrophoneDevice { get; private set; } = "";
        public bool IsRecognizerReady => initialized;
        public bool IsGlassesMicrophoneDetected => !string.IsNullOrEmpty(PreferredMicrophoneDevice);

        /// <summary>최종 인식 문장이 나왔을 때 호출됩니다. 이후 응답/TTS 단계의 연결점입니다.</summary>
        public event Action<string> OnFinalResult;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private DictationRecognizer recognizer;
#endif
        private bool initialized;
        private string displayedText = "";
        private GUISkin desktopSkin;

        private static readonly string[] TestPhrases =
        {
            "안녕하세요. 무엇을 도와드릴까요?",
            "오늘 오후 두 시에 회의가 있습니다.",
            "환자 상태를 확인해 주세요.",
            "약물 복용 시간을 알려 주세요.",
            "내일 오전 열 시에 진료가 있습니다.",
            "회의실 위치를 다시 안내해 주세요.",
            "혈압 수치를 기록해 주세요.",
            "검사 결과를 확인하고 싶습니다.",
            "보호자에게 연락해 주세요.",
            "응급 상황이 발생했습니다.",
            "체온과 맥박을 측정해 주세요.",
            "다음 예약 일정을 알려 주세요.",
            "처방전을 다시 확인해 주세요.",
            "현재 위치에서 길을 안내해 주세요.",
            "안전 장비를 점검해 주세요.",
            "작업 순서를 다시 설명해 주세요.",
            "오류 메시지를 확인해 주세요.",
            "필요한 도구를 가져다 주세요.",
            "글래스 배터리 상태를 확인해 주세요.",
            "이 문장은 조금 더 길어서 자막 줄바꿈과 가독성을 확인합니다.",
        };

        /// <summary>키워드 검증과 런타임 F6 테스트가 공유하는 기본 발화입니다.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> DefaultTestPhrases => TestPhrases;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachToPhotoAvatarScene()
        {
            // 현재 주력 씬에만 자동으로 붙입니다. 다른 데모 씬에는 영향을 주지 않습니다.
            var caption = GameObject.Find("Caption");
            if (caption == null) return;

            var host = GameObject.Find("GTM300Controller");
            if (host == null) host = new GameObject("GTM300VoiceCaptionController");

            var router = host.GetComponent<GTM300SpeechResultRouter>();
            if (router == null) router = host.AddComponent<GTM300SpeechResultRouter>();
            if (host.GetComponent<GTM300KoreanKeywordExtractor>() == null)
                host.AddComponent<GTM300KoreanKeywordExtractor>();
            if (host.GetComponent<GTM300LocalResponseProvider>() == null)
                host.AddComponent<GTM300LocalResponseProvider>();
            if (host.GetComponent<GTM300WindowsTextToSpeech>() == null)
                host.AddComponent<GTM300WindowsTextToSpeech>();
            if (host.GetComponent<GTM300SystemStatusPanel>() == null)
                host.AddComponent<GTM300SystemStatusPanel>();

            // 이전 버전에서 생성한 씬에도 새 키워드 추출기를 연결합니다.
            // 이미 음성 자막이 있더라도 여기서 끝내면 안 됩니다.
            var existing = host.GetComponent<GTM300KoreanSpeechCaption>();
            if (existing != null)
            {
                existing.resultRouter = router;
                if (existing.captionText == null)
                    existing.captionText = caption.GetComponentInChildren<Text>(true);
                return;
            }

            var component = host.AddComponent<GTM300KoreanSpeechCaption>();
            component.captionText = caption.GetComponentInChildren<Text>(true);
            component.resultRouter = router;
        }

        private void Awake()
        {
            ResolveCaption();
            ResolveRouter();
            ConfigureCaptionPresentation();
            FindPreferredMicrophone();
            InitializeRecognizer();
        }

        private void Update()
        {
            if (!initialized) return;

            if (Input.GetKeyDown(pushToTalkKey)) BeginListening();
            if (Input.GetKeyUp(pushToTalkKey)) EndListening();
            if (Input.GetKeyDown(KeyCode.F5)) RefreshMicrophoneStatus();
            if (showTestControls && Input.GetKeyDown(KeyCode.F6)) ShowNextTestPhrase();
            if (showTestControls && Input.GetKeyDown(KeyCode.F7)) ResetCaption();
        }

        /// <summary>UI 버튼이나 향후 글래스 입력 버튼에서 호출합니다.</summary>
        public void BeginListening()
        {
            if (!initialized || IsListening) return;

            FindPreferredMicrophone();
            if (requireGlassesMicrophone && !IsGlassesMicrophoneDetected)
            {
                StatusMessage = "글래스 마이크 후보가 없습니다. 연결 후 F5로 다시 확인해 주세요.";
                SetCaption(StatusMessage, CaptionVisualState.Error);
                Debug.LogWarning("[GTM300-STT] 글래스 마이크 필수 모드: 후보 장치를 찾지 못해 인식을 시작하지 않았습니다.");
                return;
            }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                recognizer.Start();
                IsListening = true;
                StatusMessage = IsGlassesMicrophoneDetected
                    ? "글래스 마이크 후보로 듣는 중…"
                    : "Windows 기본 마이크로 듣는 중…";
                SetCaption("듣는 중…", CaptionVisualState.Listening);
                Debug.Log("[GTM300-STT] 받아쓰기 시작");
            }
            catch (Exception e)
            {
                StatusMessage = "음성 인식을 시작하지 못했습니다.";
                Debug.LogError($"[GTM300-STT] 시작 실패: {e.Message}");
            }
#endif
        }

        /// <summary>UI 버튼이나 향후 글래스 입력 버튼에서 호출합니다.</summary>
        public void EndListening()
        {
            if (!IsListening) return;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                if (recognizer.Status == SpeechSystemStatus.Running)
                    recognizer.Stop();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GTM300-STT] 중지 실패: {e.Message}");
            }
#endif
            IsListening = false;
            if (string.IsNullOrEmpty(LastRecognizedText))
            {
                StatusMessage = "인식된 말이 없습니다.";
                SetCaption(waitingCaption, CaptionVisualState.Waiting);
            }
            else
            {
                StatusMessage = "인식 완료";
            }
        }

        private void InitializeRecognizer()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                recognizer = new DictationRecognizer(ConfidenceLevel.Medium);
                recognizer.InitialSilenceTimeoutSeconds = initialSilenceTimeoutSeconds;
                recognizer.AutoSilenceTimeoutSeconds = autoSilenceTimeoutSeconds;
                recognizer.DictationHypothesis += OnHypothesis;
                recognizer.DictationResult += OnResult;
                recognizer.DictationComplete += OnComplete;
                recognizer.DictationError += OnError;

                initialized = true;
                StatusMessage = "준비됨 — Space를 누르고 말씀해 주세요.";
                SetCaption(waitingCaption, CaptionVisualState.Waiting);
                Debug.Log("[GTM300-STT] Windows 받아쓰기 준비 완료 (한국어 음성 기능 필요)");
            }
            catch (Exception e)
            {
                StatusMessage = "Windows 음성 인식을 준비하지 못했습니다.";
                SetCaption(StatusMessage, CaptionVisualState.Error);
                Debug.LogError($"[GTM300-STT] 초기화 실패: {e.Message}");
            }
#else
            StatusMessage = "이 기능은 Windows Standalone에서만 사용할 수 있습니다.";
            Debug.LogWarning("[GTM300-STT] Windows Standalone이 아닌 플랫폼에서는 사용할 수 없습니다.");
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private void OnHypothesis(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            SetCaption(text, CaptionVisualState.Listening);
        }

        private void OnResult(string text, ConfidenceLevel confidence)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            LastRecognizedText = text.Trim();
            StatusMessage = "인식 완료";
            Debug.Log($"[GTM300-STT] 결과 ({confidence}): {LastRecognizedText}");
            OnFinalResult?.Invoke(LastRecognizedText);
            resultRouter?.Publish(LastRecognizedText, GTM300SpeechResultSource.Dictation);
            // 수신기가 키워드를 계산한 뒤 렌더링해야 이전 결과가 잠시 보이거나
            // GTM300RuntimeTuner가 설정한 상태 헤더가 사라지지 않습니다.
            SetCaption(LastRecognizedText, CaptionVisualState.Final);
        }

        private void OnComplete(DictationCompletionCause cause)
        {
            IsListening = false;
            if (cause == DictationCompletionCause.Complete) return;

            StatusMessage = "음성 인식이 종료되었습니다. 다시 눌러 말씀해 주세요.";
            Debug.LogWarning($"[GTM300-STT] 종료 원인: {cause}");
        }

        private void OnError(string error, int hresult)
        {
            IsListening = false;
            // SPERR_SPEECH_PRIVACY_POLICY_NOT_ACCEPTED
            if (hresult == unchecked((int)0x80045509))
            {
                StatusMessage = "Windows 설정에서 온라인 음성 인식을 허용해 주세요.";
            }
            else
            {
                StatusMessage = "음성 인식 오류: " + error;
            }
            SetCaption(StatusMessage, CaptionVisualState.Error);
            Debug.LogError($"[GTM300-STT] 오류: {error} (0x{hresult:X8})");
        }
#endif

        private void ResolveCaption()
        {
            if (captionText != null) return;
            var caption = GameObject.Find("Caption");
            if (caption != null) captionText = caption.GetComponentInChildren<Text>(true);
        }

        private void ResolveRouter()
        {
            if (resultRouter == null) resultRouter = GetComponent<GTM300SpeechResultRouter>();
            if (resultRouter == null) resultRouter = gameObject.AddComponent<GTM300SpeechResultRouter>();
        }

        /// <summary>
        /// Unity가 노출한 입력 장치에서 글래스 마이크 이름을 우선 탐색합니다.
        /// DictationRecognizer는 장치를 직접 지정할 수 없으므로, 감지한 장치를 Windows 기본
        /// 입력으로 선택해 두면 해당 장치로 받아쓰기가 실행됩니다.
        /// </summary>
        public void FindPreferredMicrophone()
        {
            PreferredMicrophoneDevice = "";
            var devices = Microphone.devices;

            foreach (string device in devices)
            {
                if (MatchesPreferredMicrophone(device))
                {
                    PreferredMicrophoneDevice = device;
                    break;
                }
            }

            if (IsGlassesMicrophoneDetected)
            {
                Debug.Log($"[GTM300-STT] 글래스 마이크 후보 감지: \"{PreferredMicrophoneDevice}\". " +
                          "Windows 기본 입력으로 설정하면 받아쓰기에 사용됩니다.");
            }
            else
            {
                Debug.LogWarning("[GTM300-STT] 글래스 마이크 후보를 찾지 못했습니다. 감지된 입력: " +
                                 (devices.Length == 0 ? "없음" : string.Join(", ", devices)));
            }
        }

        /// <summary>연결 상태를 다시 읽습니다. F5 또는 UI 버튼에서 호출할 수 있습니다.</summary>
        public void RefreshMicrophoneStatus()
        {
            FindPreferredMicrophone();
            StatusMessage = IsGlassesMicrophoneDetected
                ? "글래스 마이크 후보를 감지했습니다. Windows 기본 입력 설정을 확인해 주세요."
                : "글래스 마이크 후보를 찾지 못했습니다. 연결 후 다시 확인해 주세요.";
        }

        private bool MatchesPreferredMicrophone(string device)
        {
            if (string.IsNullOrEmpty(device)) return false;
            if (!string.IsNullOrEmpty(preferredMicrophoneName) &&
                string.Equals(device, preferredMicrophoneName, StringComparison.OrdinalIgnoreCase))
                return true;

            foreach (string keyword in preferredMicrophoneKeywords)
            {
                if (!string.IsNullOrEmpty(keyword) &&
                    device.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private void ConfigureCaptionPresentation()
        {
            if (!improveCaptionReadability || captionText == null) return;

            captionText.alignment = TextAnchor.MiddleCenter;
            captionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            captionText.verticalOverflow = VerticalWrapMode.Overflow;
            captionText.supportRichText = true;

            var outline = captionText.GetComponent<Outline>();
            if (outline == null) outline = captionText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);

            var shadow = captionText.GetComponent<Shadow>();
            if (shadow == null) shadow = captionText.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
            shadow.effectDistance = new Vector2(0f, -3f);

            var panel = captionText.transform.parent;
            if (panel == null) return;

            var backdrop = panel.GetComponent<Image>();
            if (useCaptionBackdrop)
            {
                if (backdrop == null) backdrop = panel.gameObject.AddComponent<Image>();
                backdrop.color = captionBackdropColor;
                backdrop.raycastTarget = false;
                backdrop.enabled = true;
            }
            else if (backdrop != null)
            {
                backdrop.enabled = false;
            }
        }

        private enum CaptionVisualState { Waiting, Listening, Final, Error, Test }

        private void SetCaption(string text, CaptionVisualState state)
        {
            displayedText = text;
            if (captionText == null) return;

            captionText.color = CaptionColor(state);
            string header = CaptionHeader(state);
            var tuner = FindObjectOfType<GTM300RuntimeTuner>();
            string body = tuner != null && tuner.IsKeywordCaptionMode
                ? tuner.CaptionDisplayText
                : text;
            captionText.text = $"<size=24>{header}</size>\n{body}";
            ApplyCaptionStateColor(state);
        }

        private void ApplyCaptionStateColor(CaptionVisualState state)
        {
            if (!useCaptionBackdrop || captionText == null || captionText.transform.parent == null) return;

            var backdrop = captionText.transform.parent.GetComponent<Image>();
            if (backdrop == null || !backdrop.enabled) return;

            Color emphasis;
            switch (state)
            {
                case CaptionVisualState.Listening: emphasis = new Color(0.08f, 0.45f, 0.62f, captionBackdropColor.a); break;
                case CaptionVisualState.Error:     emphasis = new Color(0.55f, 0.16f, 0.12f, captionBackdropColor.a); break;
                case CaptionVisualState.Test:      emphasis = new Color(0.27f, 0.16f, 0.52f, captionBackdropColor.a); break;
                case CaptionVisualState.Final:     emphasis = new Color(0.08f, 0.32f, 0.38f, captionBackdropColor.a); break;
                default:                           emphasis = captionBackdropColor; break;
            }

            backdrop.color = Color.Lerp(captionBackdropColor, emphasis, 0.55f);
        }

        private static Color CaptionColor(CaptionVisualState state)
        {
            switch (state)
            {
                case CaptionVisualState.Listening: return new Color(0.45f, 0.95f, 1f);
                case CaptionVisualState.Error: return new Color(1f, 0.55f, 0.42f);
                case CaptionVisualState.Test: return new Color(0.82f, 0.76f, 1f);
                default: return Color.white;
            }
        }

        private static string CaptionHeader(CaptionVisualState state)
        {
            switch (state)
            {
                case CaptionVisualState.Listening: return "● 듣는 중";
                case CaptionVisualState.Final: return "✓ 인식된 말";
                case CaptionVisualState.Error: return "! 음성 인식 오류";
                case CaptionVisualState.Test: return "◆ 테스트 자막";
                default: return "● 음성 자막";
            }
        }

        private void ShowNextTestPhrase()
        {
            int next = Array.IndexOf(TestPhrases, displayedText) + 1;
            if (next >= TestPhrases.Length) next = 0;
            string text = TestPhrases[next];
            LastRecognizedText = text;
            StatusMessage = "테스트 자막 표시 중";
            if (publishTestResults) resultRouter?.Publish(text, GTM300SpeechResultSource.Test);
            // Publish가 키워드 추출까지 끝낸 다음 최신 표시값으로 다시 그립니다.
            SetCaption(text, CaptionVisualState.Test);
        }

        private void ResetCaption()
        {
            LastRecognizedText = "";
            StatusMessage = "준비됨 — Space를 누르고 말씀해 주세요.";
            SetCaption(waitingCaption, CaptionVisualState.Waiting);
        }

        private void OnGUI()
        {
            if (!showDesktopControl) return;

            var previousSkin = GUI.skin;
            EnsureDesktopSkin();
            GUI.skin = desktopSkin;

            var card = new Rect(Screen.width - 326f, 16f, 300f, showTestControls ? 226f : 164f);
            GUI.Box(card, GUIContent.none);
            GUI.Label(new Rect(card.x + 16f, card.y + 12f, card.width - 32f, 24f),
                "음성 입력", GTM300DesktopUi.MakeTitleStyle(18));

            var rect = new Rect(card.x + 16f, card.y + 42f, card.width - 32f, 48f);
            var previous = GUI.backgroundColor;
            GUI.backgroundColor = IsListening ? new Color(0.85f, 0.28f, 0.25f) : new Color(0.16f, 0.62f, 0.93f);
            string label = IsListening ? "■ 듣기 중지" : "● 듣기 시작";
            if (GUI.Button(rect, label))
            {
                if (IsListening) EndListening();
                else BeginListening();
            }
            GUI.backgroundColor = previous;

            GUI.Label(new Rect(card.x + 16f, card.y + 96f, card.width - 32f, 32f), StatusMessage,
                GTM300DesktopUi.MakeMetaStyle(14));
            string micLabel = IsGlassesMicrophoneDetected
                ? "글래스 마이크 후보: " + PreferredMicrophoneDevice + "  ·  F5 재확인"
                : "글래스 마이크 후보 미감지 (Windows 기본 입력 사용)";
            GUI.Label(new Rect(card.x + 16f, card.y + 126f, card.width - 32f, 30f), micLabel,
                GTM300DesktopUi.MakeMetaStyle(13));

            if (showTestControls)
            {
                GUI.Label(new Rect(card.x + 16f, card.y + 158f, card.width - 32f, 22f),
                    "테스트 모드  ·  F6 / F7", GTM300DesktopUi.MakeMetaStyle(13));
                GUI.backgroundColor = new Color(0.38f, 0.28f, 0.70f);
                if (GUI.Button(new Rect(card.x + 16f, card.y + 182f, 128f, 38f), "예시 자막")) ShowNextTestPhrase();
                GUI.backgroundColor = new Color(0.25f, 0.35f, 0.42f);
                if (GUI.Button(new Rect(card.x + 156f, card.y + 182f, 128f, 38f), "자막 초기화")) ResetCaption();
            }
            GUI.backgroundColor = previous;
            GUI.skin = previousSkin;
        }

        private void EnsureDesktopSkin()
        {
            if (desktopSkin != null) return;

            desktopSkin = GTM300DesktopUi.CreateSkin(14, 16, 14);
        }

        private void OnDestroy()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (recognizer == null) return;
            recognizer.DictationHypothesis -= OnHypothesis;
            recognizer.DictationResult -= OnResult;
            recognizer.DictationComplete -= OnComplete;
            recognizer.DictationError -= OnError;
            if (recognizer.Status == SpeechSystemStatus.Running) recognizer.Stop();
            recognizer.Dispose();
            recognizer = null;
#endif
        }
    }
}
