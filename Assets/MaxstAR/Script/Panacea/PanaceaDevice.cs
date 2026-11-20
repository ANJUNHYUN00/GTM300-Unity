using maxstAR;
using UnityEngine;
using System.Threading.Tasks;
using System;
using System.Collections;

namespace Assets.MaxstAR.Script.Panacea
{
    public class PanaceaDevice : PanaceaInternal
    {
        public enum EyeType
        {
            /// <summary>
            /// Left HMD eye
            /// </summary>
            EYE_LEFT = 0,

            /// <summary>
            /// Right HMD eye
            /// </summary>
            EYE_RIGHT = 1,

            /// <summary>
            /// Number of eyes
            /// </summary>
            EYE_NUM = 2,
        };

        private static PanaceaDevice instance;

        /// <summary>
        /// Get active calibration profile name
        /// </summary>
        public string activeProfile { get; set; }

        private GameObject eyeLeft = null;
        private GameObject eyeRight = null;
        private bool cameraStartDone = false;

        private byte[] copyImuData = new byte[100];
        private MonoBehaviour monoBehaviour = null;

        private Coroutine imuCorutine = null;


        public static PanaceaDevice GetInstance()
        {
            if (instance == null)
            {
                instance = new PanaceaDevice();

                if (Application.platform == RuntimePlatform.Android && !Application.isEditor)
                {
                    AndroidJavaClass javaUnityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    AndroidJavaObject currentActivity = javaUnityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                    currentActivity.Dispose();
                    javaUnityPlayer.Dispose();
                }
            }
            return instance;
        }


        public void StartCamera(MonoBehaviour monoBehaviour)
        {
            this.monoBehaviour = monoBehaviour;
            if (!cameraStartDone)
            {
                ResultCode result;
                if (Application.isEditor)
                {
                    result = CameraDevice.GetInstance().Start();
                }
                else
                {
                    if (Application.platform == RuntimePlatform.Android)
                    {
                        StartAndroidCamera();
                        result = ResultCode.Success;
                    }
                    else
                    {
                        result = CameraDevice.GetInstance().Start();
                    }
                    CameraDevice.GetInstance().SetCalibrationDatas(1280, 800, 1090.8101806640625f, 1092.6820068359375f, 604.2937622070312f, 415.653564453125f);
                    if (ConfigurationScriptableObject.GetInstance().WearableType != WearableCalibration.WearableType.OpticalSeeThrough)
                    {
                        CameraDevice.GetInstance().SetPassthroughParameter(1.6f, 0.0f, 0.2f);
                    }
                }

                cameraStartDone = true;
                Debug.Log("Unity StartCamera. result : " + result);
                addTrackerDataAction = NativeAPI.maxst_TrackerManager_addTrackerData;
                Task.Run(async () => await OpenIMUSerialPort());
                imuCorutine = this.monoBehaviour.StartCoroutine(this.updateIMUDataFromGlass());
            }
        }

        public void StopCamera()
        {
            if (cameraStartDone)
            {
                ResultCode result;
                if (Application.isEditor)
                {
                    result = CameraDevice.GetInstance().Stop();
                }
                else
                {
                    if (Application.platform == RuntimePlatform.Android)
                    {
                        StopAndroidCamera();
                        result = ResultCode.Success;
                    }
                    else
                    {
                        result = CameraDevice.GetInstance().Stop();
                    }
                }
                Debug.Log("Unity StopCamera. result : " + result);
                cameraStartDone = false;
                CloseIMUSerialPort();
                if(imuCorutine != null) {
                    this.monoBehaviour.StopCoroutine(imuCorutine);
                }
                
            }
        }


        public float[] GetViewport(EyeType eyeType)
        {
            float[] viewport = new float[4];
            if (Application.platform == RuntimePlatform.IPhonePlayer)
            {
                viewport[0] = 0.0f;
                viewport[1] = 0.0f;
                viewport[2] = 0.5f;
                viewport[3] = 1.0f;
            }
            else
            {
                viewport[0] = 0.5f;
                viewport[1] = 0.0f;
                viewport[2] = 0.5f;
                viewport[3] = 1.0f;
            }
            return viewport;
        }

        public string GetIMUDataAsString()
        {
            // byte[] imu = GetIMUData();
            // Array.Copy(imu, copyImuData, imu.Length);
            if (copyImuData != null)
            {
                string imuAsString = System.Text.Encoding.ASCII.GetString(copyImuData);
                return imuAsString;
            }
            else
            {
                return null;
            }
        }

        IEnumerator updateIMUDataFromGlass() 
        {
            yield return new WaitForFixedUpdate();
            while(true) {
                byte[] imu = GetIMUData();
                if(imu != null) {
                    Array.Clear(copyImuData,0,100);
                    Array.Copy(imu, copyImuData, imu.Length);
                }
                
                yield return new WaitForFixedUpdate();
            }
        }

        /// <summary>
        /// Get calibrated HMD projection matrix.
        /// </summary>
        /// <param name="eyeType">Types of HMD eyes</param>
        /// <returns>Projection matrix array(float type array, size 16).</returns>
        public float[] GetProjectionMatrix(EyeType eyeType)
        {
            //float[] projection = new float[16];
            //NativeAPI.maxst_WearableCalibration_getProjectionMatrix(projection, (int)eyeType);
            //return projection;

            switch (eyeType)
            {
                case EyeType.EYE_LEFT:
                    float[] projectionMatrixEyeLeftPtr = { 2.92191f, -0.189964f, 0.0312842f, 0.0312467f, -0.115385f, -5.27669f, -0.114906f, -0.114768f, -0.032026f, 0.0975853f, 0.994093f, 0.992901f, 0.0967342f, 0.092579f, -0.021933f, 0.0380573f };
                    return projectionMatrixEyeLeftPtr;
                case EyeType.EYE_RIGHT:
                    float[] projectionMatrixEyeRightPtr = { 2.99321f, -0.20307f, 0.0117813f, 0.0117671f, -0.115342f, -5.28484f, 0.00454861f, 0.00454315f, 0.0478715f, 0.112777f, 1.00112f, 0.99992f, -0.0747284f, 0.0900383f, -0.0285519f, 0.0314464f };
                    return projectionMatrixEyeRightPtr;
                default:
                    Debug.Assert(false, "unknown type");
                    return new float[16];
            }
        }

        /// <summary>
        /// Create sterescopic camera
        /// </summary>
        /// <param name="cameraTransform"></param>
        public void SetWearableEye(Transform cameraTransform)
        {
            if (eyeLeft == null)
            {
                eyeLeft = new GameObject("EyeLeft");
                eyeLeft.AddComponent<Camera>();
            }

            if (eyeRight == null)
            {
                eyeRight = new GameObject("EyeRight");
                eyeRight.AddComponent<Camera>();
            }

            eyeLeft.transform.parent = cameraTransform;
            eyeRight.transform.parent = cameraTransform;

            eyeLeft.transform.localPosition = Vector3.zero;
            eyeLeft.transform.localRotation = Quaternion.identity;
            eyeLeft.transform.localScale = Vector3.one;

            eyeRight.transform.localPosition = Vector3.zero;
            eyeRight.transform.localRotation = Quaternion.identity;
            eyeRight.transform.localScale = Vector3.one;

            GameObject sphereLeft = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereLeft.transform.SetParent(eyeLeft.transform);
            sphereLeft.transform.localPosition = new Vector3(0.0f, 0.0f, 0.00f);
            sphereLeft.transform.localRotation = Quaternion.identity;
            sphereLeft.transform.localScale = Vector3.one * 0.04f;
            sphereLeft.SetActive(false);

            GameObject sphereRight = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereRight.transform.SetParent(eyeRight.transform);
            sphereRight.transform.localPosition = Vector3.zero;
            sphereRight.transform.localRotation = Quaternion.identity;
            sphereRight.transform.localScale = Vector3.one * 0.04f;
            sphereRight.SetActive(false);

            Camera mainCamera = cameraTransform.GetComponent<Camera>();
            Camera leftCamera = eyeLeft.GetComponent<Camera>();
            Camera rightCamera = eyeRight.GetComponent<Camera>();

            CameraClearFlags clearFlags = mainCamera.clearFlags;
            Color backgroundColor = mainCamera.backgroundColor;
            float depth = mainCamera.depth + 1;
            float nearClipPlane = mainCamera.nearClipPlane;
            float farClipPlane = mainCamera.farClipPlane;

            float[] projectionMatrixEyeLeftPtr = GetProjectionMatrix(EyeType.EYE_LEFT);
            float[] projectionMatrixEyeRightPtr = GetProjectionMatrix(EyeType.EYE_RIGHT);

            Matrix4x4 projectionEyeLeft = MatrixUtils.ConvertGLProjectionToUnityProjection(projectionMatrixEyeLeftPtr);
            Matrix4x4 projectionEyeRight = MatrixUtils.ConvertGLProjectionToUnityProjection(projectionMatrixEyeRightPtr);

            leftCamera.clearFlags = clearFlags;
            leftCamera.backgroundColor = backgroundColor;
            leftCamera.depth = depth;
            leftCamera.nearClipPlane = nearClipPlane;
            leftCamera.farClipPlane = farClipPlane;
            leftCamera.rect = new Rect(0.0f, 0.0f, 0.5f, 1.0f);
            leftCamera.projectionMatrix = projectionEyeLeft;
            leftCamera.targetDisplay = 1;
            leftCamera.aspect *= 2.0f;

            rightCamera.clearFlags = clearFlags;
            rightCamera.backgroundColor = backgroundColor;
            rightCamera.depth = depth;
            rightCamera.nearClipPlane = nearClipPlane;
            rightCamera.farClipPlane = farClipPlane;
            rightCamera.rect = new Rect(0.5f, 0.0f, 0.5f, 1.0f);
            rightCamera.projectionMatrix = projectionEyeRight;
            rightCamera.targetDisplay = 1;
            rightCamera.aspect *= 2.0f;
        }

    }

}