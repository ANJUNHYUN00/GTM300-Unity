// 오프라인 한국어 자막. 확정 발화에만 PT 키워드와 수어를 연결합니다.
using System;
using System.Collections.Generic;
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
        [TextArea] public string waitingCaption = "말씀해 주세요";
        private GTM300GlassHud hud;
        private string previousFinal = "";
        private int nextDemo, nextPhrase;

        [Header("Push To Talk")]
        [Tooltip("이 키를 누르고 있는 동안만 듣습니다.")]
        public KeyCode pushToTalkKey = KeyCode.Space;
        [Range(3f, 20f)] public float initialSilenceTimeoutSeconds = 8f;
        [Range(2f, 12f)] public float autoSilenceTimeoutSeconds = 4f;
        public bool showDesktopControl = false;

        [Header("Recognition Backend")]
        [Tooltip("Windows 기본 받아쓰기 대신 프로젝트 내부의 오프라인 Whisper를 사용합니다.")]
        public bool useOfflineWhisper = true;
        [Tooltip("비우면 같은 컨트롤러 오브젝트에서 자동으로 찾습니다.")]
        public GTM300OfflineWhisperStt offlineWhisper;

        [Header("Preferred Glasses Microphone")]
        [Tooltip("Windows에 표시되는 글래스 마이크 이름입니다. 정확한 이름을 알면 여기에 입력하세요.")]
        public string preferredMicrophoneName = "";
        [Tooltip("정확한 이름이 없을 때 글래스 마이크 후보를 찾는 키워드입니다.")]
        public string[] preferredMicrophoneKeywords = { "GTM", "PANACEA", "USB Audio", "USB PnP" };
        [Tooltip("켜면 글래스 마이크 후보가 감지되지 않을 때 음성 인식을 시작하지 않습니다. Windows 기본 입력도 글래스 마이크로 설정해야 합니다.")]
        public bool requireGlassesMicrophone = false;

        [Header("Test Mode")]
        [Tooltip("마이크 없이도 자막 배치와 다음 단계 연결을 확인할 수 있습니다.")]
        public bool showTestControls = false;
        public bool publishTestResults = true;

        [Header("Result Pipeline")]
        [Tooltip("비우면 같은 컨트롤러 오브젝트에서 자동으로 찾습니다.")]
        public GTM300SpeechResultRouter resultRouter;

        public bool IsListening { get; private set; }
        public string LastRecognizedText { get; private set; } = "";
        public string StatusMessage { get; private set; } = "준비 중";
        public string PreferredMicrophoneDevice { get; private set; } = "";
        public string[] InputDevices { get; private set; } = Array.Empty<string>();
        public bool IsRecognizerReady => initialized || IsOfflineWhisperReady;
        public bool IsGlassesMicrophoneDetected => !string.IsNullOrEmpty(PreferredMicrophoneDevice);

        /// <summary>최종 인식 문장이 나왔을 때 호출됩니다. 이후 응답/TTS 단계의 연결점입니다.</summary>
        public event Action<string> OnFinalResult;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private DictationRecognizer recognizer;
#endif
        private bool initialized;
        private bool runtimeInitialized;
        private string displayedText = "";
        private GUISkin desktopSkin;
        private GTM300KoreanKeywordExtractor keywordExtractor;
        public static IReadOnlyList<string> DefaultTestPhrases => GTM300PtLexicon.Phrases;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AttachToPhotoAvatarScene()
        {
            // 현재 주력 씬에만 자동으로 붙입니다. 다른 데모 씬에는 영향을 주지 않습니다.
            var caption = GameObject.Find("Caption");
            if (caption == null) return;

            var host = GameObject.Find("GTM300Controller");
            if (host == null) host = new GameObject("GTM300VoiceCaptionController");
            var offline = host.GetComponent<GTM300OfflineWhisperStt>();
            if (offline == null) offline = host.AddComponent<GTM300OfflineWhisperStt>();

            var existing = host.GetComponent<GTM300KoreanSpeechCaption>();
            if (existing != null)
            {
                if (existing.captionText == null)
                    existing.captionText = caption.GetComponentInChildren<Text>(true);
                existing.offlineWhisper = offline;
                offline.speechCaption = existing;
                existing.InitializeRuntime();
                return;
            }

            var component = host.AddComponent<GTM300KoreanSpeechCaption>();
            component.captionText = caption.GetComponentInChildren<Text>(true);
            component.offlineWhisper = offline;
            offline.speechCaption = component;
        }

        private void Awake() => InitializeRuntime();

        /// <summary>
        /// 씬 자동 부착과 런타임 조정 패널 양쪽에서 호출할 수 있는 초기화 진입점입니다.
        /// 한 번만 실행되므로 중복 호출해도 안전합니다.
        /// </summary>
        public void InitializeRuntime()
        {
            if (runtimeInitialized) return;
            runtimeInitialized = true;

            ResolveCaption();
            ResolveRouter();
            // A saved speech controller can wake before the runtime microphone
            // installer. Bind the player to the same engine that supplies text.
            ResolveOfflineWhisper();
            if (captionText != null)
            {
                hud = gameObject.AddComponent<GTM300GlassHud>();
                // A saved caption-only layout can start with an inactive avatar.
                var avatar = GetComponent<GTM300RuntimeTuner>()?.avatarObject as RectTransform;
                if (avatar == null) avatar = GameObject.Find("PhotoAvatar")?.GetComponent<RectTransform>();
                hud.Build(captionText, avatar, offlineWhisper);
            }
            FindPreferredMicrophone();

            if (useOfflineWhisper)
            {
                StatusMessage = IsOfflineWhisperReady
                    ? offlineWhisper.StatusMessage
                    : "오프라인 Whisper 준비 파일을 찾지 못했습니다.";
                SetCaption(IsOfflineWhisperReady ? "말씀해 주세요" : StatusMessage, IsOfflineWhisperReady ? CaptionVisualState.Waiting : CaptionVisualState.Error);
                Debug.Log("[GTM300-STT] " + StatusMessage);
                return;
            }

            InitializeRecognizer();
        }

        private void Update()
        {
            if (!useOfflineWhisper || offlineWhisper == null || !offlineWhisper.automaticListening)
            {
                if (Input.GetKeyDown(pushToTalkKey)) BeginListening();
                if (Input.GetKeyUp(pushToTalkKey)) EndListening();
            }
            if (Input.GetKeyDown(KeyCode.F5)) RefreshMicrophoneStatus();
            if (Input.GetKeyDown(KeyCode.F6))
                ShowNextTestPhrase(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            if (Input.GetKeyDown(KeyCode.F7)) ResetCaption();
        }

        /// <summary>UI 버튼이나 향후 글래스 입력 버튼에서 호출합니다.</summary>
        public void BeginListening()
        {
            if (IsListening) return;

            ResolveOfflineWhisper();
            if (useOfflineWhisper)
            {
                if (!IsOfflineWhisperReady)
                {
                    ReportOfflineError("오프라인 Whisper 준비 파일을 찾지 못했습니다.");
                    return;
                }

                IsListening = offlineWhisper.BeginCapture();
                return;
            }

            if (!initialized) return;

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

            if (useOfflineWhisper && IsOfflineWhisperReady)
            {
                IsListening = false;
                offlineWhisper.EndCapture();
                return;
            }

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
            PublishRecognizedText(text, "Windows 받아쓰기", confidence.ToString());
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
            if (captionText == null)
            {
                var caption = GameObject.Find("Caption");
                if (caption != null) captionText = caption.GetComponentInChildren<Text>(true);
            }
        }

        private void ResolveRouter()
        {
            if (resultRouter == null) resultRouter = GetComponent<GTM300SpeechResultRouter>();
            if (resultRouter == null) resultRouter = gameObject.AddComponent<GTM300SpeechResultRouter>();

            // 문장마다 최대 3개 키워드를 자동 추출해 표시 모드/향후 아바타 동작에서 사용합니다.
            keywordExtractor = GetComponent<GTM300KoreanKeywordExtractor>();
            if (keywordExtractor == null) keywordExtractor = gameObject.AddComponent<GTM300KoreanKeywordExtractor>();
            keywordExtractor.OnKeywordsExtracted -= OnKeywordsExtracted;
            keywordExtractor.OnKeywordsExtracted += OnKeywordsExtracted;
        }

        private void OnKeywordsExtracted(GTM300KeywordResult result) => hud?.Keywords(result);

        private void ResolveOfflineWhisper()
        {
            if (offlineWhisper == null)
                offlineWhisper = GetComponent<GTM300OfflineWhisperStt>();

            // 기존 씬에는 이 컴포넌트가 저장되어 있지 않을 수 있습니다.
            // 노트북 기본 마이크 테스트에서는 실행 시 자동으로 보완합니다.
            if (offlineWhisper == null && useOfflineWhisper)
                offlineWhisper = gameObject.AddComponent<GTM300OfflineWhisperStt>();

            if (offlineWhisper != null && offlineWhisper.speechCaption == null)
                offlineWhisper.speechCaption = this;
        }

        private bool IsOfflineWhisperReady => offlineWhisper != null && offlineWhisper.IsReady;

        /// <summary>로컬 Whisper가 녹음 중일 때 자막에 상태를 표시합니다.</summary>
        public void ReportOfflineListening(string message)
        {
            StatusMessage = message;
            IsListening = true;
            RestoreFinal();
        }

        public void ReportOfflineTranscribing(string message)
        {
            StatusMessage = message;
            if (string.IsNullOrEmpty(LastRecognizedText) && displayedText == "말씀해 주세요")
                SetCaption("인식 중…", CaptionVisualState.Listening);
        }

        public void ReportOfflinePartial(string text)
        {
            if (string.IsNullOrWhiteSpace(GTM300TextUtil.Caption(text))) return;
            StatusMessage = "말하는 중…";
            hud?.Display(text.Trim(), LastRecognizedText, true, false);
            var player = hud?.Player;
            if (player != null && player.CanPreload) player.Preload(keywordExtractor?.FirstCandidate(text));
        }

        public void RestoreFinal()
        {
            hud?.Player?.CancelPreload();
            if (string.IsNullOrEmpty(LastRecognizedText)) SetCaption("말씀해 주세요", CaptionVisualState.Waiting);
            else SetCaption(LastRecognizedText, CaptionVisualState.Final);
        }

        /// <summary>로컬 Whisper 인식 결과를 기존 자막 흐름으로 전달합니다.</summary>
        public void PublishOfflineResult(string text) =>
            PublishRecognizedText(text, "오프라인 Whisper", "local", offlineWhisper != null && offlineWhisper.IsContinuousMode);

        /// <summary>로컬 Whisper 실행 오류를 자막과 Console에 표시합니다.</summary>
        public void ReportOfflineError(string message)
        {
            hud?.Player?.CancelPreload();
            IsListening = offlineWhisper != null && offlineWhisper.IsRecording;
            StatusMessage = message;
            SetCaption(message, CaptionVisualState.Error);
            Debug.LogError("[GTM300-WHISPER] " + message);
        }

        private void PublishRecognizedText(string text, string engine, string detail, bool appendToRecentLines = false)
        {
            if (string.IsNullOrWhiteSpace(GTM300TextUtil.Caption(text))) return;

            previousFinal = appendToRecentLines ? LastRecognizedText : "";
            LastRecognizedText = text.Trim();
            StatusMessage = "인식 완료";
            Debug.Log($"[GTM300-STT] {engine}/{detail}");
            OnFinalResult?.Invoke(LastRecognizedText);
            resultRouter?.Publish(LastRecognizedText, GTM300SpeechResultSource.Dictation);
            SetCaption(LastRecognizedText, CaptionVisualState.Final);
        }

        /// <summary>
        /// Unity가 노출한 입력 장치에서 글래스 마이크 이름을 우선 탐색합니다.
        /// DictationRecognizer는 장치를 직접 지정할 수 없으므로, 감지한 장치를 Windows 기본
        /// 입력으로 선택해 두면 해당 장치로 받아쓰기가 실행됩니다.
        /// </summary>
        public void FindPreferredMicrophone()
        {
            var devices = InputDevices = Microphone.devices;
            PreferredMicrophoneDevice = GTM300DeviceSelection.ChooseMicrophone(
                devices, preferredMicrophoneName, preferredMicrophoneKeywords);

            if (IsGlassesMicrophoneDetected)
            {
                Debug.Log("[GTM300-STT] 마이크 후보 감지 " + PreferredMicrophoneDevice);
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
            StatusMessage = InputDevices.Length == 0 ? "입력 장치가 없습니다."
                : IsListening ? "입력 목록을 갱신했습니다. 마이크를 중지한 후 변경할 수 있습니다."
                : "입력 장치 " + InputDevices.Length + "개를 찾았습니다.";
        }

        private enum CaptionVisualState { Waiting, Listening, Final, Error, Test }

        private void SetCaption(string text, CaptionVisualState state)
        {
            displayedText = text;
            if (hud != null)
                hud.Display(text, state == CaptionVisualState.Final ? previousFinal : "",
                    state == CaptionVisualState.Waiting || state == CaptionVisualState.Listening,
                    state == CaptionVisualState.Error, state == CaptionVisualState.Waiting);
            else if (captionText != null) captionText.text = GTM300TextUtil.Caption(text);
        }

        internal void ShowNextTestPhrase(bool all = false)
        {
            if (all)
            {
                ShowExample(nextPhrase + 1);
                nextPhrase = (nextPhrase + 1) % GTM300PtLexicon.Phrases.Length;
                return;
            }
            var order = GTM300PtLexicon.DemoOrder;
            ShowExample(order[nextDemo++ % order.Length]);
        }

        public void ShowExample(int number)
        {
            if (number < 1 || number > GTM300PtLexicon.Phrases.Length) return;
            offlineWhisper?.DiscardPending();
            string text = GTM300PtLexicon.Phrases[number-1];
            LastRecognizedText = text;
            previousFinal = "";
            StatusMessage = $"PT 예시 {number}";
            if (publishTestResults) resultRouter?.Publish(text, GTM300SpeechResultSource.Test);
            SetCaption(text, CaptionVisualState.Test);
        }

        public void ResetCaption()
        {
            hud?.DismissWelcome();
            offlineWhisper?.DiscardPending();
            LastRecognizedText = previousFinal = "";
            hud?.Keywords(null);
            StatusMessage = "준비됨";
            SetCaption(useOfflineWhisper ? "말씀해 주세요" : waitingCaption, CaptionVisualState.Waiting);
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
                ? "글래스 마이크 후보  " + PreferredMicrophoneDevice + "    F5 재확인"
                : "글래스 마이크 후보 미감지 (Windows 기본 입력 사용)";
            GUI.Label(new Rect(card.x + 16f, card.y + 126f, card.width - 32f, 30f), micLabel,
                GTM300DesktopUi.MakeMetaStyle(13));

            if (showTestControls)
            {
                GUI.Label(new Rect(card.x + 16f, card.y + 158f, card.width - 32f, 22f),
                    "테스트 모드    F6 / F7", GTM300DesktopUi.MakeMetaStyle(13));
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
            if (keywordExtractor != null)
                keywordExtractor.OnKeywordsExtracted -= OnKeywordsExtracted;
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
