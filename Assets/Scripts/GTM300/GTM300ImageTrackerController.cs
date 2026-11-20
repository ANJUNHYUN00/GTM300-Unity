// -----------------------------------------------------------------------------
//  GTM300ImageTrackerController.cs
//  GTM300 AR SDK 개발가이드 v0.3 "3.1 Image Tracker" 구현
//
//  ※ 실제 SDK(GTM300_MAXSTARSDK_Unity_6.2.1_240717)의
//     MaxstARSamples/Scripts/ImageTrackerSample.cs 를 기준으로 검증된 코드입니다.
//     - 네임스페이스는 maxstAR (소문자 m)
//     - PanaceaDevice 는 Assets.MaxstAR.Script.Panacea 네임스페이스
//     - WearableType 열거형은 None / OpticalSeeThrough
//
//  SDK 임포트 전에는 컴파일되지 않도록 MAXST_AR 심볼로 가드되어 있습니다.
//  (GTM300 > 1. Player 설정 적용 메뉴가 SDK 감지 후 심볼을 자동 추가합니다)
// -----------------------------------------------------------------------------
#if MAXST_AR
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using maxstAR;
using Assets.MaxstAR.Script.Panacea;

namespace Panacea.GTM300
{
    public class GTM300ImageTrackerController : ARBehaviour
    {
        public enum TrackingMode { Normal, Extended, Multi }

        [Header("References")]
        [Tooltip("ARCamera 프리팹의 Camera 컴포넌트")]
        public Camera arCamera;
        [Tooltip("Optical See-Through 전용. 추적 성공한 타깃 위로 이동할 월드 캔버스의 부모입니다. " +
                 "Video See-Through 에서는 자동으로 제거됩니다.")]
        public GameObject canvasTrackable;

        [Header("Tracking")]
        public TrackingMode trackingMode = TrackingMode.Normal;
        [Tooltip("Tracking 시 칼만 필터로 떨림을 보정합니다.")]
        public bool jitterReduction = false;

        [Header("Glasses")]
        [Tooltip("Optical See-Through 에서 양안 구성 직후 적용할 눈 모드. 두 명으로 보이면 LeftOnly.")]
        public GTM300EyeMode eyeMode = GTM300EyeMode.LeftOnly;
        [Tooltip("이름에 이 문자열이 들어간 카메라를 글래스 카메라로 골라 씁니다. " +
                 "못 찾으면 Configuration.CameraType 인덱스를 그대로 씁니다.")]
        public string glassCameraName = "USB Camera";

        private readonly Dictionary<string, ImageTrackableBehaviour> imageTrackablesMap =
            new Dictionary<string, ImageTrackableBehaviour>();

        private CameraBackgroundBehaviour cameraBackgroundBehaviour;
        private bool isStarted;

        // ---------------------------------------------------------------------
        void Awake()
        {
            Init();   // ARBehaviour

            AndroidRuntimePermissions.Permission[] result =
                AndroidRuntimePermissions.RequestPermissions(
                    "android.permission.WRITE_EXTERNAL_STORAGE", "android.permission.CAMERA");

            if (result[0] != AndroidRuntimePermissions.Permission.Granted ||
                result[1] != AndroidRuntimePermissions.Permission.Granted)
            {
                Debug.LogWarning("[GTM300] 카메라/저장소 권한이 모두 허용되지 않았습니다.");
            }

            cameraBackgroundBehaviour = FindObjectOfType<CameraBackgroundBehaviour>();
            if (cameraBackgroundBehaviour == null)
            {
                Debug.LogError("[GTM300] CameraBackgroundBehaviour 를 찾을 수 없습니다. " +
                               "씬에 ARCamera 프리팹이 있는지 확인하세요.");
                return;
            }

            ActivateSecondDisplay();
        }

        void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            imageTrackablesMap.Clear();
            foreach (var trackable in FindObjectsOfType<ImageTrackableBehaviour>())
            {
                if (imageTrackablesMap.ContainsKey(trackable.TrackableName))
                {
                    Debug.LogWarning($"[GTM300] TrackableName 중복: {trackable.TrackableName}");
                    continue;
                }
                imageTrackablesMap.Add(trackable.TrackableName, trackable);
            }

            if (imageTrackablesMap.Count == 0)
            {
                Debug.LogWarning("[GTM300] 씬에 ImageTrackable 이 없습니다. " +
                                 "ImageTrackable 프리팹을 배치하고 *.2dmap 을 연결하세요.");
            }

            TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_IMAGE);
            StartCoroutine(AddTrackerData());

            SelectGlassCamera();
            PanaceaDevice.GetInstance().StartCamera(this);

            ApplyTrackingOption();
            ConfigureSeeThroughMode();

            isStarted = true;
        }

        // ---------------------------------------------------------------------
        //  See-Through 모드별 설정 (가이드 3.1.1 / 3.1.2)
        // ---------------------------------------------------------------------
        private void ConfigureSeeThroughMode()
        {
            bool optical = ConfigurationScriptableObject.GetInstance().WearableType
                           == WearableCalibration.WearableType.OpticalSeeThrough;

            if (optical)
            {
                // 카메라 배경을 끄고 양안 캘리브레이션 적용
                if (cameraBackgroundBehaviour != null)
                {
                    cameraBackgroundBehaviour.gameObject.SetActive(false);
                }

                if (Camera.main != null)
                {
                    PanaceaDevice.GetInstance().SetWearableEye(Camera.main.transform);
                    GTM300EyeLayout.Apply(eyeMode);
                }
            }
            else
            {
                // Video See-Through 에서는 월드 캔버스를 사용하지 않습니다.
                if (canvasTrackable != null)
                {
                    Destroy(canvasTrackable);
                    canvasTrackable = null;
                }

                if (arCamera != null && (Application.isEditor || Display.displays.Length > 1))
                {
                    arCamera.targetDisplay = 1;
                }
            }
        }

        /// <summary>
        /// 빌드된 Windows 앱은 Configuration.CameraType 을 장치 인덱스로 씁니다 (CameraDevice.Start).
        /// USB 연결 순서가 바뀌면 노트북 웹캠이 잡히므로, 이름으로 글래스 카메라 인덱스를 찾아 넣습니다.
        /// 에디터에서는 Configuration 애셋이 바뀌지 않도록 건드리지 않습니다.
        /// </summary>
        private void SelectGlassCamera()
        {
            if (Application.isEditor || string.IsNullOrEmpty(glassCameraName)) return;

            var devices = WebCamTexture.devices;
            for (int i = 0; i < devices.Length; i++)
            {
                if (!devices[i].name.Contains(glassCameraName)) continue;

                AbstractConfigurationScriptableObject.GetInstance().CameraType = (CameraDevice.CameraType)i;
                Debug.Log($"[GTM300] 글래스 카메라 선택: [{i}] \"{devices[i].name}\"");
                return;
            }

            Debug.LogWarning($"[GTM300] \"{glassCameraName}\" 카메라를 찾지 못했습니다. " +
                             $"Configuration.CameraType 인덱스 그대로 사용 (장치 {devices.Length}개)");
        }

        private static void ActivateSecondDisplay()
        {
            if (Application.isEditor) return;
            if (Display.displays.Length > 1 && !Display.displays[1].active)
            {
                Display.displays[1].Activate();
            }
        }

        // ---------------------------------------------------------------------
        //  2) 타깃 이미지 설정 (가이드 3.1.1-2)
        // ---------------------------------------------------------------------
        private IEnumerator AddTrackerData()
        {
            yield return new WaitForEndOfFrame();

            foreach (var trackable in imageTrackablesMap)
            {
                if (trackable.Value.TrackerDataFileName.Length == 0)
                {
                    continue;
                }

                if (trackable.Value.StorageType == StorageType.AbsolutePath)
                {
                    TrackerManager.GetInstance().AddTrackerData(trackable.Value.TrackerDataFileName);
                }
                else if (trackable.Value.StorageType == StorageType.StreamingAssets)
                {
                    if (Application.platform == RuntimePlatform.Android)
                    {
                        List<string> fileList = new List<string>();
                        yield return StartCoroutine(
                            MaxstARUtil.ExtractAssets(trackable.Value.TrackerDataFileName, fileList));
                        TrackerManager.GetInstance().AddTrackerData(fileList[0], false);
                    }
                    else
                    {
                        TrackerManager.GetInstance().AddTrackerData(
                            Application.streamingAssetsPath + "/" + trackable.Value.TrackerDataFileName);
                    }
                }
            }

            // ※ AddTrackerData() 후 LoadTrackerData() 를 반드시 호출해야 합니다.
            TrackerManager.GetInstance().LoadTrackerData();
        }

        /// <summary>
        /// 4) 타깃 이미지 즉석 학습 — Target Manager 학습 없이 jpg/png 를 바로 타깃으로 사용.
        /// imageWidthMeter 는 반드시 실물 가로 길이(m). 이미지는 320px 이상, 가로 640px 권장.
        /// </summary>
        public void AddInstantTarget(string imagePath, float imageWidthMeter, bool isAssetPath = true)
        {
            string json = "{\"image\":\"add_image\",\"image_path\":\"" + imagePath +
                          "\",\"image_width\":" + imageWidthMeter.ToString("0.###") + "}";
            TrackerManager.GetInstance().AddTrackerData(json, isAssetPath);
            TrackerManager.GetInstance().LoadTrackerData();
        }

        // ---------------------------------------------------------------------
        //  7) Tracking 모드 (가이드 3.1.1-7)
        // ---------------------------------------------------------------------
        public void ApplyTrackingOption()
        {
            switch (trackingMode)
            {
                case TrackingMode.Extended:
                    TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.EXTEND_TRACKING);
                    break;
                case TrackingMode.Multi:
                    TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.MULTI_TRACKING);
                    break;
                default:
                    TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.NORMAL_TRACKING);
                    break;
            }

            TrackerManager.GetInstance().SetTrackingOption(jitterReduction
                ? TrackerManager.TrackingOption.JITTER_REDUCTION_ACTIVATION
                : TrackerManager.TrackingOption.JITTER_REDUCTION_DEACTIVATION);
        }

        public void SetNormalMode()   { trackingMode = TrackingMode.Normal;   ApplyTrackingOption(); }
        public void SetExtendedMode() { trackingMode = TrackingMode.Extended; ApplyTrackingOption(); }
        public void SetMultiMode()    { trackingMode = TrackingMode.Multi;    ApplyTrackingOption(); }

        // ---------------------------------------------------------------------
        //  6) Tracking 정보 이용 (가이드 3.1.1-6)
        // ---------------------------------------------------------------------
        private void DisableAllTrackables()
        {
            foreach (var trackable in imageTrackablesMap)
            {
                trackable.Value.OnTrackFail();
            }

            if (canvasTrackable != null)
            {
                canvasTrackable.SetActive(false);
            }
        }

        void Update()
        {
            DisableAllTrackables();

            TrackingState state = TrackerManager.GetInstance().UpdateTrackingState();
            if (state == null)
            {
                return;
            }

            if (cameraBackgroundBehaviour != null)
            {
                cameraBackgroundBehaviour.UpdateCameraBackgroundImage(state);
            }

            TrackingResult trackingResult = state.GetTrackingResult();

            for (int i = 0; i < trackingResult.GetCount(); i++)
            {
                Trackable trackable = trackingResult.GetTrackable(i);
                string name = trackable.GetName();

                // 샘플과 달리 키 존재 여부를 먼저 확인합니다 (KeyNotFoundException 방지)
                if (!imageTrackablesMap.ContainsKey(name))
                {
                    continue;
                }

                Matrix4x4 pose = trackable.GetPose();
                imageTrackablesMap[name].OnTrackSuccess(trackable.GetId(), name, pose);

                if (canvasTrackable != null)
                {
                    canvasTrackable.SetActive(true);
                    canvasTrackable.transform.position = MatrixUtils.PositionFromMatrix(pose);
                    canvasTrackable.transform.rotation = MatrixUtils.QuaternionFromMatrix(pose);
                }
            }
        }

        // ---------------------------------------------------------------------
        //  5) Tracker 시작 / 종료 (가이드 3.1.1-5)
        // ---------------------------------------------------------------------
        void OnApplicationPause(bool pause)
        {
            if (!isStarted)
            {
                return;
            }

            if (pause)
            {
                TrackerManager.GetInstance().StopTracker();
                PanaceaDevice.GetInstance().StopCamera();
            }
            else
            {
                PanaceaDevice.GetInstance().StartCamera(this);
                TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_IMAGE);
            }
        }

        void OnDestroy()
        {
            imageTrackablesMap.Clear();
            TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.NORMAL_TRACKING);
            TrackerManager.GetInstance().StopTracker();
            TrackerManager.GetInstance().DestroyTracker();
            PanaceaDevice.GetInstance().StopCamera();
        }
    }
}
#endif
