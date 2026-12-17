// -----------------------------------------------------------------------------
//  GTM300ImuSceneController.cs
//  카메라를 전혀 사용하지 않는 IMU(3DOF) 전용 테스트 컨트롤러.
//
//  목적: 글래스 디스플레이 + 머리 움직임(IMU) 파이프라인만 단독 검증.
//        TrackerManager / StartCamera 를 호출하지 않으므로 웹캠 권한과 무관합니다.
//
//  동작
//   - Display 1(글래스)을 활성화
//   - Wearable Type 이 OpticalSeeThrough 면 PanaceaDevice.SetWearableEye() 로 양안 구성
//   - CameraBackgroundBehaviour 를 꺼서 카메라 영상 사용을 막음
//   - GTM300ImuReader 가 읽은 자세를 카메라 리그에 적용
//
//  SDK 타입을 직접 참조하지 않고 리플렉션으로 호출하므로 MAXST_AR 심볼과 무관하게
//  항상 컴파일됩니다.
// -----------------------------------------------------------------------------
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Panacea.GTM300
{
    [RequireComponent(typeof(GTM300ImuReader))]
    public class GTM300ImuSceneController : MonoBehaviour
    {
        public enum Mode
        {
            /// <summary>머리를 돌리면 시점이 돌고 오브젝트는 공간에 고정됩니다. (진짜 AR 느낌)</summary>
            RotateCamera,
            /// <summary>시점은 고정, 오브젝트가 머리 방향대로 돕니다. (동작 확인용)</summary>
            RotateObject,
        }

        [Header("References")]
        [Tooltip("ARCamera 의 Transform. 비우면 Camera.main 을 사용합니다.")]
        public Transform cameraRig;
        [Tooltip("RotateObject 모드에서 회전시킬 대상입니다.")]
        public Transform targetObject;

        [Header("Behaviour")]
        public Mode mode = Mode.RotateCamera;
        [Tooltip("0 이면 즉시 반영, 클수록 부드럽지만 지연이 생깁니다.")]
        [Range(0f, 30f)] public float smoothing = 12f;
        [Tooltip("켜면 Pitch/Roll 을 무시하고 좌우(Yaw)만 반영합니다. 드리프트 테스트용.")]
        public bool yawOnly = false;

        [Header("Glasses")]
        [Tooltip("양안 구성 직후 적용할 눈 모드. 두 명으로 보이면 LeftOnly. " +
                 "씬에 GTM300RuntimeTuner 가 있으면 튜너 값이 우선합니다.")]
        public GTM300EyeMode eyeMode = GTM300EyeMode.LeftOnly;

        private GTM300ImuReader reader;
        private Quaternion current = Quaternion.identity;

        // ---------------------------------------------------------------------
        private void Awake()
        {
            ActivateGlassesDisplay();
        }

        private void Start()
        {
            reader = GetComponent<GTM300ImuReader>();

            if (cameraRig == null && Camera.main != null)
            {
                cameraRig = Camera.main.transform;
            }

            DisableCameraBackground();
            // This head-locked scene does not start the RGB tracker. Its inactive camera
            // projection would otherwise replace the desktop camera matrix every frame.
            if (cameraRig != null && GetComponent<GTM300RuntimeTuner>() != null)
            {
                var manager = cameraRig.GetComponent("ARManager") as Behaviour;
                if (manager != null) manager.enabled = false;
                var view = cameraRig.GetComponent<Camera>();
                if (view != null) view.ResetProjectionMatrix();
            }
            SetupWearableEyeIfOptical();

            Debug.Log($"[GTM300-IMU] 시작. mode={mode} rig={(cameraRig != null ? cameraRig.name : "없음")} " +
                      $"displays={Display.displays.Length}");
        }

        // ---------------------------------------------------------------------
        private int glassesDisplay;
        public int OutputDisplay => glassesDisplay;
        public string[] DisplayNames { get; private set; }

        private void ActivateGlassesDisplay()
        {
            DisplayNames = GTM300DeviceSelection.DisplayNames();
            var args = Environment.GetCommandLineArgs();
            int selected = GTM300DeviceSelection.ChooseDisplay(DisplayNames, args);
            if (GTM300PtSmoke.Requested)
            {
                Debug.Log($"[PT-DEVICE] displays={DisplayNames.Length} suggested={selected} externalActivated=False");
                glassesDisplay = Array.IndexOf(args, "-gtmPtEye") >= 0 ? 1 : 0;
                return;
            }
            bool ptScene = GetComponent<GTM300RuntimeTuner>() != null;
            if ((!ptScene || Application.isEditor) && Array.IndexOf(args, "-gtmDisplay") < 0)
                selected = Application.isEditor || DisplayNames.Length > 1 ? 1 : 0;
            glassesDisplay = selected;
            if (!Application.isEditor && glassesDisplay > 0 && !Display.displays[glassesDisplay].active)
                Display.displays[glassesDisplay].Activate();
            Debug.Log("[GTM300-IMU] Output " + glassesDisplay);
        }

        // Unity cannot deactivate an external display in place. Allow a single
        // selection from the PC preview and keep it local to this session.
        public bool ConnectDisplay(int index)
        {
            if (GTM300PtSmoke.Requested || Application.isEditor || glassesDisplay != 0 ||
                index <= 0 || index >= Display.displays.Length || cameraRig == null) return false;
            glassesDisplay = index;
            SetupWearableEyeIfOptical();
            if (!GTM300EyeLayout.HasEyes) { glassesDisplay = 0; return false; }
            var display = Display.displays[index];
            if (!display.active) display.Activate();
            return true;
        }

        /// <summary>카메라 영상을 아예 쓰지 않도록 배경 렌더러를 끕니다.</summary>
        private static void DisableCameraBackground()
        {
            var bg = FindObjectsOfType<MonoBehaviour>()
                .FirstOrDefault(b => b != null && b.GetType().Name == "CameraBackgroundBehaviour");

            if (bg != null)
            {
                bg.gameObject.SetActive(false);
                Debug.Log("[GTM300-IMU] CameraBackgroundBehaviour 비활성화 (카메라 미사용)");
            }
        }

        /// <summary>Optical See-Through 면 좌/우 눈 카메라를 구성합니다.</summary>
        private void SetupWearableEyeIfOptical()
        {
            if (glassesDisplay == 0) return;
            try
            {
                var cfgType = FindType("AbstractConfigurationScriptableObject");
                var devType = FindType("PanaceaDevice");
                if (cfgType == null || devType == null)
                {
                    Debug.LogWarning("[GTM300-IMU] SDK 타입을 찾지 못했습니다. 단안으로 표시됩니다.");
                    return;
                }

                var cfg = cfgType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.Static)
                                 ?.Invoke(null, null);
                var wearable = cfgType.GetField("WearableType")?.GetValue(cfg);
                bool optical = wearable != null && wearable.ToString() == "OpticalSeeThrough";

                Debug.Log($"[GTM300-IMU] WearableType = {wearable}");
                if (!optical || cameraRig == null) return;

                var dev = devType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.Static)
                                 ?.Invoke(null, null);
                devType.GetMethod("SetWearableEye", BindingFlags.Public | BindingFlags.Instance)
                       ?.Invoke(dev, new object[] { cameraRig });
                foreach (var camera in cameraRig.GetComponentsInChildren<Camera>())
                    if (camera.name == "EyeLeft" || camera.name == "EyeRight") camera.targetDisplay = glassesDisplay;

                Debug.Log("[GTM300-IMU] SetWearableEye 완료 (좌/우 눈 구성)");

                if (FindObjectOfType<GTM300RuntimeTuner>() == null) GTM300EyeLayout.Apply(eyeMode);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GTM300-IMU] 양안 구성 실패: {e.Message}");
            }
        }

        private static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var t = asm.GetTypes().FirstOrDefault(x => x.Name == name);
                    if (t != null) return t;
                }
                catch { /* 리플렉션 불가 어셈블리 */ }
            }
            return null;
        }

        // ---------------------------------------------------------------------
        private void Update()
        {
            Quaternion target = yawOnly
                ? Quaternion.Euler(0f, GTM300ImuReader.Yaw, 0f)
                : GTM300ImuReader.Rotation;

            current = smoothing <= 0f
                ? target
                : Quaternion.Slerp(current, target, 1f - Mathf.Exp(-smoothing * Time.deltaTime));

            switch (mode)
            {
                case Mode.RotateCamera:
                    if (cameraRig != null) cameraRig.localRotation = current;
                    break;

                case Mode.RotateObject:
                    if (targetObject != null) targetObject.localRotation = current;
                    break;
            }
        }

        /// <summary>현재 바라보는 방향을 정면(0도)으로 재설정합니다.</summary>
        public void Recenter()
        {
            if (reader != null) reader.ResetYawOrigin();
        }
    }
}
