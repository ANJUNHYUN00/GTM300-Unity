// -----------------------------------------------------------------------------
//  GTM300RuntimeTuner.cs
//  글래스를 쓴 채 노트북 화면의 큰 버튼 패널로 레이아웃을 실시간 조정합니다.
//  아바타와 자막은 각각 좌우·상하·크기를 5단계로만 조절합니다.
//  저장하면 다음 실행부터 그 값으로 시작합니다.
// -----------------------------------------------------------------------------
using System.IO;
using UnityEngine;

namespace Panacea.GTM300
{
    public class GTM300RuntimeTuner : MonoBehaviour
    {
        public enum ComponentMode { AvatarOnly = 0, AvatarAndCaption = 1, CaptionOnly = 2 }
        public enum CaptionMode   { FullSentence = 0, Keywords = 1 }
        public enum AdjustTarget  { Avatar = 0, Caption = 1 }

        [Header("References")]
        public Transform avatarObject;
        public Transform captionObject;
        public UnityEngine.UI.Text captionText;

        [Header("Caption Content")]
        [TextArea] public string fullSentence = "안녕하세요, 무엇을 도와드릴까요?";
        [TextArea] public string keywords     = "인사, 무엇, 도움";
        [Tooltip("핵심 단어 모드일 때 글자 크기 배율")]
        public float keywordFontScale = 1.35f;

        [Header("Defaults")]
        public Vector3 defaultAvatarPosition  = new Vector3(0f, 0.12f, 1.6f);
        public Vector3 defaultCaptionPosition = new Vector3(0f, -0.62f, 1.6f);
        public float   defaultAvatarScale     = 1.08f;
        public float   defaultCaptionScale    = 1f;
        public GTM300EyeMode defaultEyeMode       = GTM300EyeMode.LeftOnly;
        public ComponentMode defaultComponentMode = ComponentMode.AvatarAndCaption;
        public CaptionMode   defaultCaptionMode   = CaptionMode.FullSentence;

        [Header("5-Step Adjustment")]
        [Tooltip("기존 저장값과의 호환을 위한 값입니다. 실제 배치는 글래스 눈 카메라의 화면 좌표를 사용합니다.")]
        public float horizontalStep = 0.40f;
        [Tooltip("기존 저장값과의 호환을 위한 값입니다. 실제 배치는 글래스 눈 카메라의 화면 좌표를 사용합니다.")]
        public float verticalStep = 0.10f;
        [Tooltip("기존 저장값과의 호환을 위한 값입니다. 실제 배치는 글래스 눈 카메라의 화면 좌표를 사용합니다.")]
        public float captionBelowAvatarDistance = 0.42f;
        [Header("Glasses Viewport Layout")]
        [Tooltip("안경 화면 가장자리에서 띄울 안전 여백(0~0.5)입니다.")]
        [Range(0f, 0.45f)] public float viewportHorizontalPadding = 0.10f;
        [Range(0f, 1f)] public float avatarViewportCenterY = 0.66f;
        [Range(0.01f, 0.20f)] public float avatarViewportStep = 0.10f;
        [Range(0.02f, 0.60f)] public float captionViewportGap = 0.42f;
        [Range(0.01f, 0.10f)] public float captionViewportGapStep = 0.03f;
        [Tooltip("크기 1단계의 배율 변화량입니다. 가운데는 기본 크기입니다.")]
        public float scaleStep = 0.15f;

        [Header("Panel")]
        public bool showPanel = false;
        // 저시력 사용자도 1080p 화면에서 편하게 읽고 누를 수 있는 크기입니다.
        public Rect windowRect = new Rect(24, 24, 1000, 960);

        // ── 상태 ──
        private Vector3 avatarPos,  captionPos;
        private float   avatarScale = 1f, captionScale = 1f;
        // 0=가장 작음/왼쪽/아래, 2=기본(가운데), 4=가장 큼/오른쪽/위.
        private int avatarHorizontalLevel, avatarVerticalLevel, avatarSizeLevel;
        internal bool AvatarOnLeft => avatarHorizontalLevel < 2;
        private int captionHorizontalLevel = 2, captionVerticalLevel = 2, captionSizeLevel = 2;
        private GTM300EyeMode eyeMode;
        private ComponentMode componentMode;
        private CaptionMode   captionMode;
        private AdjustTarget  adjustTarget = AdjustTarget.Avatar;
        private bool eyeApplied;
        private bool viewportLayoutAppliedAfterEyeCreation;

        private Vector3 avatarBaseScale  = Vector3.one;
        private Vector3 captionBaseScale = Vector3.one;
        private int     baseFontSize = 44;
        private string  message = "";

        private GUISkin skin;
        private Vector2 panelScroll;
        private int lastWidth, lastHeight;
        private bool showDevices;
        private GTM300ImuSceneController output;
        private GTM300PtFieldCheck fieldCheck;
        private GTM300SignVideoPlayer.Tempo signTempo;
        private const int WindowId = 30071;

        public static string SavePath => Path.Combine(Application.persistentDataPath, "gtm300_layout.json");

        /// <summary>저장 파일 구조. 에디터 확장에서도 읽습니다.</summary>
        [System.Serializable]
        public class SavedLayout
        {
            public int version;
            public float ax, ay, az, aScale;
            public float cx, cy, cz, cScale;
            public int eyeMode, componentMode, captionMode;
            public int signTempo;
            public int avatarHorizontalLevel, avatarVerticalLevel, avatarSizeLevel;
            public int captionHorizontalLevel, captionVerticalLevel, captionSizeLevel;
        }

        // =====================================================================
        private void Start()
        {
            output = GetComponent<GTM300ImuSceneController>();
            if (avatarObject  != null) avatarBaseScale  = avatarObject.localScale;
            if (captionObject != null) captionBaseScale = captionObject.localScale;
            if (captionText   != null) baseFontSize     = captionText.fontSize;

            avatarPos     = defaultAvatarPosition;
            captionPos    = defaultCaptionPosition;
            avatarScale   = defaultAvatarScale;
            captionScale  = defaultCaptionScale;
            eyeMode       = defaultEyeMode;
            componentMode = defaultComponentMode;
            captionMode   = defaultCaptionMode;

            ResetLevels();

            Load();
            Apply();
            EnsureVoicePipeline();
            SetSignTempo(signTempo);
            fieldCheck = gameObject.AddComponent<GTM300PtFieldCheck>();

            Debug.Log($"[GTM300-TUNER] 시작. 저장 위치: {SavePath}");
            LogState("초기값");
        }

        /// <summary>
        /// 사진 아바타 씬의 기존 컨트롤러에서도 음성 기능이 빠지지 않도록 보장합니다.
        /// GTM300RuntimeTuner는 데모 씬에 저장되어 있으므로 자동 부착 실패의 안전망입니다.
        /// </summary>
        private void EnsureVoicePipeline()
        {
            var offline = GetComponent<GTM300OfflineWhisperStt>();
            if (offline == null) offline = gameObject.AddComponent<GTM300OfflineWhisperStt>();

            var speech = GetComponent<GTM300KoreanSpeechCaption>();
            if (speech == null) speech = gameObject.AddComponent<GTM300KoreanSpeechCaption>();
            if (speech.captionText == null) speech.captionText = captionText;
            speech.offlineWhisper = offline;
            offline.speechCaption = speech;
            speech.enabled = true;
            speech.InitializeRuntime();
        }

        // =====================================================================
        //  키보드
        // =====================================================================
        private void Update()
        {
            if (!eyeApplied && Time.frameCount % 30 == 0) ApplyEyeMode();   // 눈 카메라는 SetWearableEye 이후에 생깁니다

            // IMU 컨트롤러가 EyeLeft/EyeRight를 Start()에서 만들 수 있으므로,
            // 생성 직후 실제 글래스 투영 기준으로 반드시 한 번 다시 배치합니다.
            if ((!viewportLayoutAppliedAfterEyeCreation && (HasActiveEyeCamera() || Time.frameCount > 15)) ||
                lastWidth != Screen.width || lastHeight != Screen.height)
            {
                Apply();
                viewportLayoutAppliedAfterEyeCreation = true;
            }

            bool changed = false;

            if (Input.GetKeyDown(KeyCode.Tab)) SwitchTarget();
            if (Input.GetKeyDown(KeyCode.M))
            {
                componentMode = (ComponentMode)(((int)componentMode + 1) % 3);
                changed = true;
            }
            if (Input.GetKeyDown(KeyCode.K))
            {
                captionMode = captionMode == CaptionMode.FullSentence
                    ? CaptionMode.Keywords
                    : CaptionMode.FullSentence;
                changed = true;
            }

            bool av = adjustTarget == AdjustTarget.Avatar;

            if (Input.GetKeyDown(KeyCode.LeftArrow))  { ChangeHorizontal(av, -1); changed = true; }
            if (Input.GetKeyDown(KeyCode.RightArrow)) { ChangeHorizontal(av,  1); changed = true; }
            if (Input.GetKeyDown(KeyCode.DownArrow))  { ChangeVertical(av, -1); changed = true; }
            if (Input.GetKeyDown(KeyCode.UpArrow))    { ChangeVertical(av,  1); changed = true; }
            if (Input.GetKeyDown(KeyCode.LeftBracket))  { ChangeSize(av, -1); changed = true; }
            if (Input.GetKeyDown(KeyCode.RightBracket)) { ChangeSize(av,  1); changed = true; }

            if (Input.GetKeyDown(KeyCode.R)) ResetToDefault();
            if (Input.GetKeyDown(KeyCode.S)) Save();
            if (Input.GetKeyDown(KeyCode.H))
            {
                fieldCheck.Close();
                showPanel = !showPanel;
                if (showPanel) GetComponent<GTM300KoreanSpeechCaption>()?.FindPreferredMicrophone();
            }

            if (changed) { Apply(); LogState("변경"); }
        }

        private void SwitchTarget()
        {
            adjustTarget = adjustTarget == AdjustTarget.Avatar ? AdjustTarget.Caption : AdjustTarget.Avatar;
            message = $"조정 대상 → {TargetName(adjustTarget)}";
        }

        private void ChangeHorizontal(bool avatar, int delta)
        {
            if (avatar) avatarHorizontalLevel = ClampLevel(avatarHorizontalLevel + delta);
            else        captionHorizontalLevel = ClampLevel(captionHorizontalLevel + delta);
        }

        private void ChangeVertical(bool avatar, int delta)
        {
            if (avatar) avatarVerticalLevel = ClampLevel(avatarVerticalLevel + delta);
            else        captionVerticalLevel = ClampLevel(captionVerticalLevel + delta);
        }

        private void ChangeSize(bool avatar, int delta)
        {
            if (avatar) avatarSizeLevel = ClampLevel(avatarSizeLevel + delta);
            else        captionSizeLevel = ClampLevel(captionSizeLevel + delta);
        }

        private void ResetLevels()
        {
            avatarHorizontalLevel = avatarVerticalLevel = 0;
            avatarSizeLevel = 1;
            captionHorizontalLevel = captionVerticalLevel = captionSizeLevel = 2;
        }

        private void SyncValuesFromLevels()
        {
            var layoutCamera = FindGlassesLayoutCamera();
            if (layoutCamera != null && avatarObject != null && captionObject != null)
            {
                // Size the two world-space canvases against the calibrated projection.
                float height = Vector3.Distance(layoutCamera.ViewportToWorldPoint(new Vector3(.5f, 1, defaultAvatarPosition.z)),
                                                layoutCamera.ViewportToWorldPoint(new Vector3(.5f, 0, defaultAvatarPosition.z)));
                float width = Vector3.Distance(layoutCamera.ViewportToWorldPoint(new Vector3(0, .5f, defaultAvatarPosition.z)),
                                               layoutCamera.ViewportToWorldPoint(new Vector3(1, .5f, defaultAvatarPosition.z)));
                float av = Mathf.Min(height*.724f * (1+(avatarSizeLevel-2)*.105f), width*.98f);
                float cap = Mathf.Min(height*1.02f * (1+(captionSizeLevel-2)*.12f), width*.94f);
                captionBaseScale = Vector3.one * (cap/1180f);
                float capEdge = Mathf.Min(.5f, cap*.5f/width + .04f);
                float cx = Mathf.Lerp(capEdge, 1-capEdge, captionHorizontalLevel/4f);
                float ch = cap * 310 / 1180 / height;
                float cy = Mathf.Clamp(.21f + (captionVerticalLevel-2)*captionViewportGapStep, .06f+ch/2, .4f);
                // Resting fingertips extend down to 6% of the source image.
                // Keep those pixels above the caption throughout a handoff.
                float bottom = componentMode == ComponentMode.AvatarOnly ? .04f : cy + ch/2 + .018f;
                av = Mathf.Min(av, height * (.963f - bottom) / .83f);
                avatarBaseScale = Vector3.one * (av/864f);
                float avEdge = Mathf.Min(.5f, Mathf.Max(viewportHorizontalPadding, av*.50f/width));
                float x = Mathf.Lerp(avEdge, 1-avEdge, avatarHorizontalLevel/4f);
                float y = Mathf.Clamp(avatarViewportCenterY-.006f + (avatarVerticalLevel-2)*avatarViewportStep*.5f,
                                      bottom+av/height*.44f, .963f-av/height*.39f);
                avatarPos = LocalPointAtViewport(avatarObject.parent,layoutCamera,x,y,defaultAvatarPosition.z);
                captionPos = LocalPointAtViewport(captionObject.parent,layoutCamera,cx,cy,defaultAvatarPosition.z);
                avatarScale = captionScale = 1;
                return;
            }
            else
            {
                // 안경 눈 카메라가 아직 생성되기 전 한 프레임에만 쓰는 안전한 임시값입니다.
                avatarPos = new Vector3(
                    defaultAvatarPosition.x + (avatarHorizontalLevel - 2) * horizontalStep,
                    defaultAvatarPosition.y + (avatarVerticalLevel - 2) * verticalStep,
                    defaultAvatarPosition.z);
                float captionGap = captionBelowAvatarDistance + (captionVerticalLevel - 2) * verticalStep;
                captionPos = new Vector3(avatarPos.x, avatarPos.y - Mathf.Max(0.12f, captionGap), avatarPos.z);
            }
            avatarScale = Mathf.Max(0.1f, defaultAvatarScale + (avatarSizeLevel - 2) * scaleStep);
            captionScale = Mathf.Max(0.1f, defaultCaptionScale + (captionSizeLevel - 2) * scaleStep);
        }

        internal static Camera FindGlassesLayoutCamera()
        {
            var leftEye = GameObject.Find("EyeLeft");
            if (leftEye != null)
            {
                var camera = leftEye.GetComponent<Camera>();
                if (camera != null && camera.enabled) return camera;
            }
            var rightEye = GameObject.Find("EyeRight");
            if (rightEye != null)
            {
                var camera = rightEye.GetComponent<Camera>();
                if (camera != null && camera.enabled) return camera;
            }
            return Camera.main ?? GameObject.Find("ARCamera")?.GetComponent<Camera>();
        }

        private static bool HasActiveEyeCamera()
        {
            var eye = GameObject.Find("EyeLeft") ?? GameObject.Find("EyeRight");
            return eye != null && eye.GetComponent<Camera>() != null;
        }

        private static Vector3 LocalPointAtViewport(Transform parent, Camera camera,
                                                    float x, float y, float depth)
        {
            Vector3 worldPoint = camera.ViewportToWorldPoint(new Vector3(x, y, depth));
            return parent != null ? parent.InverseTransformPoint(worldPoint) : worldPoint;
        }

        private static int ClampLevel(int value) => Mathf.Clamp(value, 0, 4);

        // The lens centre is offset from the desktop camera. Matching only
        // vertical FOV clips the bottom of the caption on the PC. Enclose the
        // calibrated view at HUD depth without tilting the operator's display
        // or changing either eye matrix.
        private static void FitDesktop(Camera desktop, Camera eye, float depth)
        {
            desktop.ResetProjectionMatrix();
            float height = Vector3.Distance(eye.ViewportToWorldPoint(new Vector3(.5f,1,depth)),
                                            eye.ViewportToWorldPoint(new Vector3(.5f,0,depth)));
            desktop.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(height/(2*depth));
            Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                var corner = eye.ViewportToWorldPoint(new Vector3(i%2, i/2, depth));
                Vector2 p = desktop.WorldToViewportPoint(corner);
                low = Vector2.Min(low, p);
                high = Vector2.Max(high, p);
            }
            Vector2 size = high-low;
            float scale = .99f / Mathf.Max(1, size.x, size.y);
            Vector2 offset = (Vector2.one-low-high)*scale;
            var adjust = Matrix4x4.identity;
            adjust.m00 = adjust.m11 = scale;
            adjust.m03 = offset.x;
            adjust.m13 = offset.y;
            desktop.projectionMatrix = adjust * desktop.projectionMatrix;
        }

        // The two calibrated projections have different offsets and a slight tilt.
        // Fit the union of their projected corners, not just the canvas centre.
        // Run on layout changes only, so head tracking never triggers a reflow.
        private static void FitToEyes(Transform target, Camera eye, Rect area, RectTransform caption = null)
        {
            if (eye == null || !(target is RectTransform canvas)) return;
            const float inset = .03f;
            var other = GTM300EyeLayout.OtherActiveEye(eye);
            for (int iteration = 0; iteration < 6; ++iteration)
            {
                Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
                float lift = float.NegativeInfinity;
                void Include(Camera view, Vector3 world, bool bottom)
                {
                    Vector2 point = view.WorldToViewportPoint(world);
                    low = Vector2.Min(low, point);
                    high = Vector2.Max(high, point);
                    if (!bottom || caption == null) return;
                    // The caption has already been moved inside both lenses.
                    // Measure its top edge at the same projected x as the hands.
                    var r = caption.rect;
                    Vector2 a = view.WorldToViewportPoint(caption.TransformPoint(new Vector3(r.xMin, r.yMax)));
                    Vector2 b = view.WorldToViewportPoint(caption.TransformPoint(new Vector3(r.xMax, r.yMax)));
                    if (b.x <= a.x) return;
                    float edge = Mathf.LerpUnclamped(a.y, b.y, (point.x-a.x)/(b.x-a.x));
                    lift = Mathf.Max(lift, edge + .012f - point.y);
                }
                for (int i = 0; i < 4; ++i)
                {
                    Vector2 uv = new Vector2(i < 2 ? area.xMin : area.xMax, i % 2 == 0 ? area.yMin : area.yMax);
                    Vector3 world = canvas.TransformPoint(Rect.NormalizedToPoint(canvas.rect, uv));
                    Include(eye, world, i % 2 == 0);
                    if (other != null) Include(other, world, i % 2 == 0);
                }
                Vector2 extent = high-low;
                float largest = Mathf.Max(extent.x, extent.y);
                if (largest > 1-2*inset)
                {
                    canvas.localScale *= (1-2*inset-.005f)/largest;
                    continue;
                }
                float minY = Mathf.Max(lift, inset-low.y), maxY = 1-inset-high.y;
                if (minY > maxY)
                {
                    // Move first when possible. Shrink only when the available
                    // headroom cannot clear both wrists in the current layout.
                    canvas.localScale *= Mathf.Max(.5f, 1-(minY-maxY+.004f)/extent.y);
                    continue;
                }
                Vector2 delta = new Vector2(Mathf.Clamp(0, inset-low.x, 1-inset-high.x),
                                            Mathf.Clamp(0, minY, maxY));
                if (delta.sqrMagnitude < .0000001f) return;
                ShiftViewport(canvas, eye, delta);
            }
        }

        // The visible signing area includes the lowered and fully extended hands.
        private static readonly Rect SigningArea = Rect.MinMaxRect(.06f, .06f, .84f, .89f);

        private static Rect ProjectedArea(RectTransform canvas, Rect region, Camera eye)
        {
            var other = GTM300EyeLayout.OtherActiveEye(eye);
            Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
            void Include(Vector2 p)
            {
                low = Vector2.Min(low, p);
                high = Vector2.Max(high, p);
            }
            for (int i = 0; i < 4; i++)
            {
                var uv = new Vector2(i < 2 ? region.xMin : region.xMax, i % 2 == 0 ? region.yMin : region.yMax);
                var world = canvas.TransformPoint(Rect.NormalizedToPoint(canvas.rect, uv));
                Include(eye.WorldToViewportPoint(world));
                if (other != null) Include(other.WorldToViewportPoint(world));
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private static void ShiftViewport(Transform target, Camera eye, Vector2 delta)
        {
            var centre = eye.WorldToViewportPoint(target.position);
            target.position += eye.ViewportToWorldPoint(centre + (Vector3)delta) - eye.ViewportToWorldPoint(centre);
        }

        // Keep the lower-left pose beside the caption. If either lens is too
        // narrow, use the existing vertical clearance instead of covering text.
        private bool TryLowerLeft(Camera eye, RectTransform caption)
        {
            if (eye == null || avatarHorizontalLevel != 0 || avatarVerticalLevel > 1 ||
                !(avatarObject is RectTransform avatar) || (caption != null && captionHorizontalLevel < 2))
                return false;

            var hands = ProjectedArea(avatar, SigningArea, eye);
            var panel = new Rect(0, 0, 1, 1);
            var label = caption != null ? ProjectedArea(caption, panel, eye) : default;
            const float gap = .018f;
            // A 16:10 PC preview can have less width than the glasses. Keep
            // the font size and reserve a little extra space for lens tilt.
            float room = 1 - .075f - label.width - gap;
            if (room < hands.width)
            {
                if (room < hands.width * .82f) return false;
                avatar.localScale *= room / hands.width;
                hands = ProjectedArea(avatar, SigningArea, eye);
            }
            float left = Mathf.Clamp(1 - .035f - label.width - gap - hands.width, .032f, .045f);
            float bottom = .072f + avatarVerticalLevel * avatarViewportStep;
            ShiftViewport(avatar, eye, new Vector2(left - hands.xMin, bottom - hands.yMin));
            FitToEyes(avatar, eye, SigningArea);
            if (caption == null) return true;

            hands = ProjectedArea(avatar, SigningArea, eye);
            float shift = Mathf.Max(0, hands.xMax + gap - label.xMin);
            ShiftViewport(caption, eye, new Vector2(shift, 0));
            FitToEyes(caption, eye, panel);
            if (ProjectedArea(caption, panel, eye).xMin - hands.xMax >= .012f) return true;
            avatar.localPosition = avatarPos;
            avatar.localScale = avatarBaseScale * avatarScale;
            caption.localPosition = captionPos;
            return false;
        }

        // =====================================================================
        //  반영
        // =====================================================================
        private void Apply()
        {
            lastWidth = Screen.width;
            lastHeight = Screen.height;
            ApplyEyeMode();
            SyncValuesFromLevels();
            var desktop = Camera.main ?? GameObject.Find("ARCamera")?.GetComponent<Camera>();
            var eye = FindGlassesLayoutCamera();
            if (desktop != null && eye != null && eye != desktop)
                FitDesktop(desktop, eye, defaultAvatarPosition.z);

            if (captionObject != null)
            {
                captionObject.localPosition = captionPos;
                captionObject.localScale    = captionBaseScale * captionScale;
                FitToEyes(captionObject, eye, new Rect(0,0,1,1));
                captionPos = captionObject.localPosition;
                var canvas = captionObject.GetComponent<Canvas>();
                if (canvas != null) canvas.worldCamera = eye;
            }

            if (avatarObject != null)
            {
                avatarObject.localPosition = avatarPos;
                avatarObject.localScale = avatarBaseScale * avatarScale;
                var below = componentMode == ComponentMode.AvatarAndCaption ? captionObject as RectTransform : null;
                if (!TryLowerLeft(eye, below))
                    FitToEyes(avatarObject, eye, SigningArea, below);
                if (below != null) captionPos = below.localPosition;
                avatarPos = avatarObject.localPosition;
                var photo = avatarObject.GetComponent<GTM300PhotoAvatar>();
                if (photo != null) photo.SetHome(avatarPos);
            }

            ApplyCaptionContent();
            ApplyComponentMode();
        }

        private void ApplyCaptionContent()
        {
            var hud = GetComponent<GTM300GlassHud>();
            if (hud != null) { hud.SetMode(IsKeywordCaptionMode); return; }
            if (captionText == null) return;
            captionText.text = CaptionDisplayText;
            captionText.fontSize = captionMode == CaptionMode.Keywords
                ? Mathf.RoundToInt(baseFontSize * keywordFontScale)
                : baseFontSize;
            var font = GTM300TextUtil.GetFont();
            if (font != null) captionText.font = font;
            captionText.enabled = true;
        }

        /// <summary>음성 자막 모듈도 키워드 모드일 때 이 문구를 유지하도록 사용합니다.</summary>
        public bool IsKeywordCaptionMode => captionMode == CaptionMode.Keywords;
        public string CaptionDisplayText => GTM300TextUtil.Caption(IsKeywordCaptionMode ? keywords : fullSentence);

        /// <summary>STT 키워드 추출 결과를 보관하고, 키워드 표시 중이면 즉시 자막을 갱신합니다.</summary>
        public void SetExtractedKeywords(string extractedKeywords, string fallbackSourceText)
        {
            string next = string.IsNullOrWhiteSpace(extractedKeywords) ? fallbackSourceText : extractedKeywords;
            keywords = next?.Trim() ?? "";
            if (IsKeywordCaptionMode) ApplyCaptionContent();
        }

        private void ApplyComponentMode()
        {
            bool showAvatar  = componentMode != ComponentMode.CaptionOnly;
            bool showCaption = componentMode != ComponentMode.AvatarOnly;
            if (avatarObject  != null) avatarObject.gameObject.SetActive(showAvatar);
            if (captionObject != null) captionObject.gameObject.SetActive(showCaption);
        }

        /// <summary>
        /// 눈 모드는 GTM300EyeLayout 이 담당합니다.
        /// (Camera.allCameras 는 꺼진 카메라를 빼고 돌려주므로 직접 찾으면 안 됩니다)
        /// </summary>
        private void ApplyEyeMode() { eyeApplied = GTM300EyeLayout.Apply(eyeMode); }

        internal void TestLayout(GTM300EyeMode eyes, int horizontal, int vertical, int size, bool opposite)
        {
            if (!GTM300PtSmoke.Requested) return;
            eyeMode = eyes;
            avatarHorizontalLevel = horizontal;
            avatarVerticalLevel = vertical;
            captionHorizontalLevel = opposite ? 4-horizontal : horizontal;
            captionVerticalLevel = opposite ? 4-vertical : vertical;
            avatarSizeLevel = captionSizeLevel = size;
            Apply();
        }

        internal void PreviewDevices()
        {
            if (GTM300PtSmoke.Requested) showPanel = showDevices = true;
        }

        // =====================================================================
        //  저장 / 불러오기
        // =====================================================================
        internal SavedLayout CurrentLayout()
        {
            return new SavedLayout
            {
                version = 4,
                ax = avatarPos.x,  ay = avatarPos.y,  az = avatarPos.z,  aScale = avatarScale,
                cx = captionPos.x, cy = captionPos.y, cz = captionPos.z, cScale = captionScale,
                eyeMode = (int)eyeMode, componentMode = (int)componentMode, captionMode = (int)captionMode,
                signTempo = (int)signTempo,
                avatarHorizontalLevel = avatarHorizontalLevel,
                avatarVerticalLevel = avatarVerticalLevel,
                avatarSizeLevel = avatarSizeLevel,
                captionHorizontalLevel = captionHorizontalLevel,
                captionVerticalLevel = captionVerticalLevel,
                captionSizeLevel = captionSizeLevel,
            };
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(SavePath, JsonUtility.ToJson(CurrentLayout(), true));
                message = "저장 완료";
                Debug.Log($"[GTM300-TUNER] 저장 완료 → {SavePath}");
            }
            catch (System.Exception e)
            {
                message = "저장 실패";
                Debug.LogError($"[GTM300-TUNER] 저장 실패: {e.Message}");
            }
        }

        /// <summary>저장된 값을 불러와 즉시 반영합니다.</summary>
        public void LoadSaved()
        {
            Load();
            Apply();
            message = "저장값 불러옴";
            LogState("저장값 불러옴");
        }

        /// <summary>기본값으로 되돌리고 즉시 반영합니다.</summary>
        public void ResetToDefault()
        {
            SetSignTempo(GTM300SignVideoPlayer.Tempo.Adaptive);
            avatarPos    = defaultAvatarPosition;
            captionPos   = defaultCaptionPosition;
            avatarScale  = defaultAvatarScale;
            captionScale = defaultCaptionScale;
            eyeMode       = defaultEyeMode;
            componentMode = defaultComponentMode;
            captionMode   = defaultCaptionMode;
            eyeApplied = false;

            ResetLevels();

            Apply();
            message = "기본값으로 되돌림";
            LogState("기본값으로 되돌림");
        }

        /// <summary>저장 파일을 읽어 반환합니다. 없으면 null. (에디터에서도 호출 가능)</summary>
        public static SavedLayout ReadSaved()
        {
            try
            {
                if (!File.Exists(SavePath)) return null;
                return JsonUtility.FromJson<SavedLayout>(File.ReadAllText(SavePath));
            }
            catch { return null; }
        }

        private void Load() => RestoreLayout(ReadSaved());

        internal void RestoreLayout(SavedLayout s)
        {
            if (s == null) { Debug.Log("[GTM300-TUNER] 저장된 값 없음 → 기본값 사용"); return; }

            // 1~2 버전은 왼쪽 하단을 원점으로 사용했습니다.
            // 새 안경 화면 좌표 방식에선 의미가 달라 자동 적용하지 않습니다.
            if (s.version < 4)
            {
                Debug.Log("[GTM300-TUNER] 이전 저장 형식이므로 기본 배치를 사용합니다.");
                return;
            }

            eyeMode       = (GTM300EyeMode)Mathf.Clamp(s.eyeMode, 0, 2);
            componentMode = (ComponentMode)Mathf.Clamp(s.componentMode, 0, 2);
            captionMode   = (CaptionMode)Mathf.Clamp(s.captionMode, 0, 1);
            // Layouts written before tempo controls omit this field (zero = adaptive).
            SetSignTempo(s.signTempo >= 0 && s.signTempo <= (int)GTM300SignVideoPlayer.Tempo.Slow
                ? (GTM300SignVideoPlayer.Tempo)s.signTempo : GTM300SignVideoPlayer.Tempo.Adaptive);
            eyeApplied = false;

            if (s.version >= 2)
            {
                avatarHorizontalLevel = ClampLevel(s.avatarHorizontalLevel);
                avatarVerticalLevel = ClampLevel(s.avatarVerticalLevel);
                avatarSizeLevel = ClampLevel(s.avatarSizeLevel);
                captionHorizontalLevel = ClampLevel(s.captionHorizontalLevel);
                captionVerticalLevel = ClampLevel(s.captionVerticalLevel);
                captionSizeLevel = ClampLevel(s.captionSizeLevel);
            }
            else
            {
                // 이전 슬라이더 저장값도 가장 가까운 5단계로 한 번만 변환합니다.
                avatarHorizontalLevel = LevelFrom(s.ax, defaultAvatarPosition.x, horizontalStep);
                avatarVerticalLevel = LevelFrom(s.ay, defaultAvatarPosition.y, verticalStep);
                avatarSizeLevel = LevelFrom(s.aScale, defaultAvatarScale, scaleStep);
                captionHorizontalLevel = LevelFrom(s.cx, defaultCaptionPosition.x, horizontalStep);
                captionVerticalLevel = LevelFrom(s.cy, defaultCaptionPosition.y, verticalStep);
                captionSizeLevel = LevelFrom(s.cScale, defaultCaptionScale, scaleStep);
            }
        }

        private static int LevelFrom(float value, float centre, float step)
        {
            if (step <= 0f) return 2;
            return ClampLevel(Mathf.RoundToInt((value - centre) / step) + 2);
        }

        // =====================================================================
        //  화면 패널
        // =====================================================================
        private void OnGUI()
        {
            if (!showPanel) return;

            EnsureSkin();
            GUI.skin = skin;
            windowRect.width = Mathf.Clamp(Screen.width - 24, 1, 1000);
            windowRect.height = Mathf.Clamp(Screen.height - 24, 1, 960);
            windowRect.x = Mathf.Clamp(windowRect.x, 0, Screen.width-windowRect.width);
            windowRect.y = Mathf.Clamp(windowRect.y, 0, Screen.height-windowRect.height);
            windowRect = GUILayout.Window(WindowId, windowRect, DrawWindow, "아바타와 자막 설정",
                GUILayout.Width(windowRect.width), GUILayout.Height(windowRect.height));
            GUI.skin = null;
        }

        /// <summary>
        /// Unity 내장 GUI 폰트에는 한글 글리프가 없습니다.
        /// OS 폰트를 넣어주지 않으면 패널 글자가 전부 네모로 나옵니다.
        /// </summary>
        private void EnsureSkin()
        {
            if (skin != null) return;

            skin = GTM300DesktopUi.CreateSkin(24, 23, 24);
            skin.window.fontSize = 30;
            skin.label.normal.textColor = new Color(0.90f, 0.90f, 0.90f);
            skin.window.padding = new RectOffset(28, 28, 54, 28);
        }

        internal void SetSignTempo(GTM300SignVideoPlayer.Tempo tempo)
        {
            signTempo = tempo;
            var player = GetComponent<GTM300GlassHud>()?.Player;
            if (player != null) player.Pace = tempo;
        }

        private void DrawWindow(int id)
        {
            bool changed = false;
            panelScroll = GUILayout.BeginScrollView(panelScroll, false, true);

            var speech = GetComponent<GTM300KoreanSpeechCaption>();
            if (speech != null)
            {
                bool listening = speech.IsListening;
                GUILayout.BeginHorizontal();
                var previousVoiceColor = GUI.backgroundColor;
                GUI.backgroundColor = listening
                    ? new Color(0.85f, 0.28f, 0.25f)
                    : new Color(0.16f, 0.62f, 0.93f);
                if (GUILayout.Button(listening ? "마이크 중지" : "마이크 시작", GUILayout.Height(58)))
                {
                    if (listening) speech.EndListening();
                    else speech.BeginListening();
                }
                GUI.backgroundColor = previousVoiceColor;
                if (GUILayout.Button(showDevices ? "장치 설정 닫기" : "화면과 마이크 선택", GUILayout.Height(58)))
                {
                    showDevices = !showDevices;
                    if (showDevices) speech.FindPreferredMicrophone();
                }
                GUILayout.EndHorizontal();
                if (speech.offlineWhisper != null && speech.offlineWhisper.IsRecording)
                    InputMeter(speech.offlineWhisper);
                GUILayout.Label(speech.StatusMessage, new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true });
                if (showDevices) changed |= DevicePanel(speech);
                if (GUILayout.Button("10문장 현장 점검 열기    F9", GUILayout.Height(54)))
                    fieldCheck.Open();
                if (speech.useOfflineWhisper && speech.offlineWhisper != null)
                {
                    var engine = speech.offlineWhisper;
                    GUILayout.Space(10);
                    GUILayout.Label("음성 인식 어휘", SectionStyle());
                    var wasEnabled = GUI.enabled;
                    GUI.enabled = wasEnabled && engine.CanChangeVocabulary;
                    GUILayout.BeginHorizontal();
                    if (ChoiceButton(!engine.StudyVocabulary, "일반 PT", 54)) engine.StudyVocabulary = false;
                    if (ChoiceButton(engine.StudyVocabulary, "지정 10문장", 54)) engine.StudyVocabulary = true;
                    GUILayout.EndHorizontal();
                    GUI.enabled = wasEnabled;
                    GUILayout.Label(!engine.CanChangeVocabulary ? "음성 처리가 끝나면 바꿀 수 있어요." :
                        engine.StudyVocabulary ? "바벨 용어를 우선합니다. 발 동작을 설명할 때는 일반 PT를 선택하세요." :
                        "시연할 때는 지정 10문장을 선택하세요.",
                        new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true });
                }
                GUILayout.Space(14);
            }

            GUILayout.Label("수어 재생 속도", SectionStyle());
            GUILayout.BeginHorizontal();
            if (ChoiceButton(signTempo == GTM300SignVideoPlayer.Tempo.Adaptive, "자동 조절", 54))
                SetSignTempo(GTM300SignVideoPlayer.Tempo.Adaptive);
            if (ChoiceButton(signTempo == GTM300SignVideoPlayer.Tempo.Steady, "일정하게", 54))
                SetSignTempo(GTM300SignVideoPlayer.Tempo.Steady);
            if (ChoiceButton(signTempo == GTM300SignVideoPlayer.Tempo.Slow, "천천히", 54))
                SetSignTempo(GTM300SignVideoPlayer.Tempo.Slow);
            GUILayout.EndHorizontal();
            GUILayout.Label(signTempo == GTM300SignVideoPlayer.Tempo.Adaptive
                ? "다음 동작부터 말하는 속도에 맞춥니다."
                : "다음 동작부터 선택한 속도를 유지합니다. 연속 발화에서는 수어가 늦어질 수 있어요.",
                new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true });
            GUILayout.Space(14);
            GUILayout.Label("무엇을 표시할까요?", SectionStyle());
            GUILayout.BeginHorizontal();
            if (ChoiceButton(componentMode == ComponentMode.AvatarAndCaption, "아바타 + 자막", 58))
            {
                componentMode = ComponentMode.AvatarAndCaption;
                message = "아바타와 자막을 함께 표시";
                changed = true;
            }
            if (ChoiceButton(componentMode == ComponentMode.AvatarOnly, "아바타만", 58))
            {
                componentMode = ComponentMode.AvatarOnly;
                message = "아바타만 표시";
                changed = true;
            }
            if (ChoiceButton(componentMode == ComponentMode.CaptionOnly, "자막만", 58))
            {
                componentMode = ComponentMode.CaptionOnly;
                message = "자막만 표시";
                changed = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(14);

            GUILayout.Label("자막 내용", SectionStyle());
            GUILayout.BeginHorizontal();
            if (ChoiceButton(captionMode == CaptionMode.FullSentence, "전체 문장", 58))
            {
                captionMode = CaptionMode.FullSentence;
                message = "전체 문장 자막";
                changed = true;
            }
            if (ChoiceButton(captionMode == CaptionMode.Keywords, "핵심 키워드", 58))
            {
                captionMode = CaptionMode.Keywords;
                message = "핵심 키워드 자막";
                changed = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(18);

            GUILayout.Label("어떤 요소를 조정할까요?", SectionStyle());
            GUILayout.BeginHorizontal();
            if (ChoiceButton(adjustTarget == AdjustTarget.Avatar, "아바타", 64))
            {
                adjustTarget = AdjustTarget.Avatar;
                message = "아바타 조정 중";
            }
            if (ChoiceButton(adjustTarget == AdjustTarget.Caption, "자막", 64))
            {
                adjustTarget = AdjustTarget.Caption;
                message = "자막 조정 중";
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(18);

            bool av = adjustTarget == AdjustTarget.Avatar;
            int horizontal = av ? avatarHorizontalLevel : captionHorizontalLevel;
            int vertical = av ? avatarVerticalLevel : captionVerticalLevel;
            int size = av ? avatarSizeLevel : captionSizeLevel;

            changed |= FiveStepRow("좌우 위치", new[] { "왼쪽 끝", "왼쪽", "가운데", "오른쪽", "오른쪽 끝" }, ref horizontal);
            GUILayout.Space(14);
            changed |= FiveStepRow(
                "상하 위치",
                new[] { "아래", "조금 아래", "가운데", "조금 위", "위" },
                ref vertical);
            GUILayout.Space(14);
            changed |= FiveStepRow("크기", new[] { "작게", "조금 작게", "기본", "조금 크게", "크게" }, ref size);

            if (av)
            {
                avatarHorizontalLevel = horizontal;
                avatarVerticalLevel = vertical;
                avatarSizeLevel = size;
            }
            else
            {
                captionHorizontalLevel = horizontal;
                captionVerticalLevel = vertical;
                captionSizeLevel = size;
            }

            GUILayout.Space(24);

            // ── 저장 ──
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("저장", GUILayout.Height(58)))            Save();
            if (GUILayout.Button("저장값 불러오기", GUILayout.Height(58))) LoadSaved();
            if (GUILayout.Button("가운데 / 기본값", GUILayout.Height(58))) ResetToDefault();
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(message)) GUILayout.Label(message);

            GUILayout.Space(16);
            var small = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
            small.normal.textColor = new Color(0.62f, 0.62f, 0.62f);
            GUILayout.Label("아바타와 자막의 위치와 크기는 각각 5단계로 조정할 수 있습니다.", small);
            GUILayout.Label("Tab 대상 전환    M 표시 모드    K 자막 내용    ←→↑↓ 이동    [ / ] 크기    S 저장    R 기본값    H 닫기", small);

            GUILayout.EndScrollView();
            if (changed) { Apply(); LogState("패널"); }

            GUI.DragWindow(new Rect(0, 0, windowRect.width, 28));
        }

        private static void InputMeter(GTM300OfflineWhisperStt engine)
        {
            string mode = !engine.adaptToRoom ? "고정 감도" : engine.RoomLevelReady ? "자동 감도" : "주변 소리 확인 중";
            GUILayout.Label(engine.ActiveMicrophone + "    " + mode);
            var bar = GUILayoutUtility.GetRect(1, 10, GUILayout.ExpandWidth(true));
            Color before = GUI.color;
            GUI.color = new Color(.15f,.22f,.32f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            float threshold = Mathf.Max(.0001f, engine.DetectionThreshold);
            GUI.color = engine.InputLevel >= threshold ? new Color(.35f,1f,.82f) : new Color(.50f,.64f,.75f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width*Mathf.Clamp01(engine.InputLevel/(threshold*4)), bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(bar.x+bar.width*.25f, bar.y, 2, bar.height), Texture2D.whiteTexture);
            GUI.color = before;
        }

        private bool DevicePanel(GTM300KoreanSpeechCaption speech)
        {
            bool changed = false;
            if (output != null)
            {
                GUILayout.Label(output.OutputDisplay == 0 ? "출력 화면    PC" : "출력 화면    " + output.OutputDisplay, SectionStyle());
                if (output.OutputDisplay == 0 && Display.displays.Length > 1)
                {
                    GUILayout.Label("글라스를 연결한 화면을 선택하세요. 다른 화면으로 변경하려면 앱을 다시 시작하세요.");
                    for (int i = 1; i < Display.displays.Length; i++)
                    {
                        var display = Display.displays[i];
                        string name = i < output.DisplayNames.Length ? output.DisplayNames[i] : "";
                        if (!GUILayout.Button($"화면 {i}    {name}    {display.systemWidth} × {display.systemHeight}", GUILayout.Height(48))) continue;
                        changed = output.ConnectDisplay(i);
                        message = changed ? "글라스 출력 시작" : "글라스 출력을 시작할 수 없습니다.";
                    }
                }
                else if (output.OutputDisplay == 0)
                    GUILayout.Label("보조 화면이 없습니다. Windows에서 화면을 확장한 후 다시 실행하세요.");
                else
                {
                    GUILayout.BeginHorizontal();
                    if (ChoiceButton(eyeMode == GTM300EyeMode.LeftOnly, "왼쪽 눈", 48)) { eyeMode = GTM300EyeMode.LeftOnly; changed = true; }
                    if (ChoiceButton(eyeMode == GTM300EyeMode.RightOnly, "오른쪽 눈", 48)) { eyeMode = GTM300EyeMode.RightOnly; changed = true; }
                    if (ChoiceButton(eyeMode == GTM300EyeMode.Stereo, "양안 SBS", 48)) { eyeMode = GTM300EyeMode.Stereo; changed = true; }
                    GUILayout.EndHorizontal();
                }
            }
            var engine = speech.offlineWhisper;
            if (engine == null || !speech.useOfflineWhisper) return changed;
            GUILayout.Label("마이크 입력", SectionStyle());
            if (GUILayout.Button("입력 장치 다시 찾기    F5", GUILayout.Height(46))) speech.RefreshMicrophoneStatus();
            if (engine.IsRecording) GUILayout.Label("입력 변경은 마이크를 중지한 후 가능합니다. 흰 선을 넘으면 음성으로 감지합니다.");
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && !engine.IsRecording;
            GUILayout.BeginHorizontal();
            if (ChoiceButton(engine.adaptToRoom, "주변 소리에 맞춰 감지", 46)) engine.adaptToRoom = true;
            if (ChoiceButton(!engine.adaptToRoom, "고정 감도", 46)) engine.adaptToRoom = false;
            GUILayout.EndHorizontal();
            string auto = string.IsNullOrEmpty(speech.PreferredMicrophoneDevice)
                ? speech.requireGlassesMicrophone ? "글라스 입력 연결 필요" : "Windows 기본 입력"
                : speech.PreferredMicrophoneDevice;
            if (ChoiceButton(string.IsNullOrEmpty(engine.microphoneDevice), "자동    " + auto, 46)) engine.microphoneDevice = "";
            foreach (string device in speech.InputDevices)
                if (ChoiceButton(engine.microphoneDevice == device, device, 46)) engine.microphoneDevice = device;
            GUI.enabled = wasEnabled;
            return changed;
        }

        private static GUIStyle SectionStyle()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
            style.normal.textColor = new Color(0.68f, 0.88f, 1.00f);
            return style;
        }

        private static bool ChoiceButton(bool selected, string label, float height)
        {
            var previous = GUI.backgroundColor;
            GUI.backgroundColor = selected ? new Color(0.16f, 0.62f, 0.93f) : new Color(0.18f, 0.25f, 0.34f);
            bool clicked = GUILayout.Button(label, GUILayout.Height(height), GUILayout.ExpandWidth(true));
            GUI.backgroundColor = previous;
            return clicked && !selected;
        }

        private static bool FiveStepRow(string label, string[] labels, ref int level)
        {
            int before = level;
            GUILayout.Label(label + "   " + (level + 1) + " / 5", SectionStyle());
            GUILayout.BeginHorizontal();
            for (int i = 0; i < 5; i++)
            {
                var previous = GUI.backgroundColor;
                GUI.backgroundColor = i == level
                    ? (i == 2 ? new Color(0.25f, 0.72f, 0.63f) : new Color(0.16f, 0.62f, 0.93f))
                    : new Color(0.18f, 0.25f, 0.34f);
                if (GUILayout.Button((i + 1) + "\n" + labels[i], GUILayout.Height(80), GUILayout.ExpandWidth(true)))
                    level = i;
                GUI.backgroundColor = previous;
            }
            GUILayout.EndHorizontal();
            return before != level;
        }

        // =====================================================================
        private static string TargetName(AdjustTarget t) => t == AdjustTarget.Avatar ? "아바타" : "자막";

        private static string ComponentName(ComponentMode m)
        {
            switch (m)
            {
                case ComponentMode.AvatarOnly:  return "아바타만";
                case ComponentMode.CaptionOnly: return "자막만";
                default:                        return "아바타+자막";
            }
        }

        private static string CaptionName(CaptionMode m) => m == CaptionMode.Keywords ? "핵심 단어" : "모든 문장";

        private void LogState(string tag)
        {
            Debug.Log($"[GTM300-TUNER] {tag}  구성={ComponentName(componentMode)}  자막={CaptionName(captionMode)}  " +
                      $"눈={eyeMode}  대상={TargetName(adjustTarget)}  " +
                      $"아바타=({avatarPos.x:F2},{avatarPos.y:F2},{avatarPos.z:F2})x{avatarScale:F2}  " +
                      $"자막=({captionPos.x:F2},{captionPos.y:F2},{captionPos.z:F2})x{captionScale:F2}");
        }
    }
}
