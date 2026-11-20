/*==============================================================================
Copyright 2017 Maxst, Inc. All Rights Reserved.
==============================================================================*/

using UnityEngine;
using System.Collections.Generic;
using System.Text;

using maxstAR;
using UnityEngine.UI;
using Assets.MaxstAR.Script.Panacea;

public class QrCodeTrackerSample : ARBehaviour
{
    public Camera arCamera;
    public GameObject canvasTrackable;
    public Text QRCodeValue;

    private CameraBackgroundBehaviour cameraBackgroundBehaviour = null;
    private string defaultSearchingWords = "[DEFUALT]";
    private Dictionary<string, List<QrCodeTrackableBehaviour>> QrCodeTrackablesMap = new Dictionary<string, List<QrCodeTrackableBehaviour>>();

    private bool isStarted;
    private bool isActive = true;

    void Awake()
    {
		Init();

        AndroidRuntimePermissions.Permission[] result = AndroidRuntimePermissions.RequestPermissions("android.permission.WRITE_EXTERNAL_STORAGE", "android.permission.CAMERA");
        if (result[0] == AndroidRuntimePermissions.Permission.Granted && result[1] == AndroidRuntimePermissions.Permission.Granted)
        {
            Debug.Log("We have all the permissions!");
        }
        else
        {
            Debug.Log("Some permission(s) are not granted...");
        }

        cameraBackgroundBehaviour = FindObjectOfType<CameraBackgroundBehaviour>();
        if (cameraBackgroundBehaviour == null)
        {
            Debug.LogError("Can't find CameraBackgroundBehaviour.");
            return;
        }

        if (!Application.isEditor && Display.displays.Length > 1 && !Display.displays[1].active)
        {
            if (!Display.displays[1].active)
            {
                Display.displays[1].Activate();
            }
        }
    }

	void Start()
	{
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;

        QrCodeTrackablesMap.Clear();
        QrCodeTrackableBehaviour[] QrCodeTrackables = FindObjectsOfType<QrCodeTrackableBehaviour>();

        if (QrCodeTrackables.Length > 0)
        {
            if (QrCodeTrackables[0].QrCodeSearchingWords.Length < 1)
            {
                List<QrCodeTrackableBehaviour> qrCodeList = new List<QrCodeTrackableBehaviour>();

                qrCodeList.Add(QrCodeTrackables[0]);
                QrCodeTrackablesMap.Add(defaultSearchingWords, qrCodeList);
            }
        }

        foreach (var trackable in QrCodeTrackables)
        {
            string key = trackable.QrCodeSearchingWords;

            if (key.Length < 1) key = defaultSearchingWords;

            if (QrCodeTrackablesMap.ContainsKey(key))
            {
                bool isNew = true;

                foreach (var QrCodeTrackableList in QrCodeTrackablesMap[key])
                {
                    if (trackable.name.Equals(QrCodeTrackableList.name))
                    {
                        isNew = false;
                        break;
                    }
                }

                if (isNew) QrCodeTrackablesMap[defaultSearchingWords].Add(trackable);
            }
            else
            {
                List<QrCodeTrackableBehaviour> qrCodeList = new List<QrCodeTrackableBehaviour>();

                qrCodeList.Add(trackable);
                QrCodeTrackablesMap.Add(key, qrCodeList);
            }

            Debug.Log("Trackable add: " + trackable.TrackableName);
        }

        TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_QR_TRACKER);
        AddTrackerData();

        PanaceaDevice.GetInstance().StartCamera(this);

        if (ConfigurationScriptableObject.GetInstance().WearableType == WearableCalibration.WearableType.OpticalSeeThrough)
        {
            // Optical See through...
            CameraBackgroundBehaviour cameraBackground = FindObjectOfType<CameraBackgroundBehaviour>();
            cameraBackground.gameObject.SetActive(false);

            PanaceaDevice.GetInstance().SetWearableEye(Camera.main.transform);
        }
        else
        {
            Destroy(canvasTrackable);
            if (arCamera != null && Application.isEditor)
            {
                arCamera.targetDisplay = 1;
            }
            else
            {
                if (arCamera != null && Display.displays.Length > 1)
                {
                    if (!Display.displays[1].active)
                    {
                        Display.displays[1].Activate();
                    }

                    arCamera.targetDisplay = 1;
                }
            }
        }

        isStarted = true;
    }

	private void AddTrackerData()
    {
        QrCodeTrackableBehaviour[] QrCodeTrackables = FindObjectsOfType<QrCodeTrackableBehaviour>();
        if (QrCodeTrackables.Length > 0)
        {
            foreach (var trackable in QrCodeTrackables)
            {
                if (trackable.QrCodeRealSize > 0)
                {
                    string realSizeData = "{\"qrcode\":\"set_scale\",\"content\":\"" + trackable.QrCodeSearchingWords + "\", \"scale\":" + trackable.QrCodeRealSize + "}";
                    // string realSizeData = "{\"qrcode\":\"set_scale\",\"content\":\"mission\", \"scale\":" + trackable.QrCodeRealSize + "}";
                    Debug.Log(realSizeData);
                    TrackerManager.GetInstance().AddTrackerData(realSizeData);
                }
            }
        }
        TrackerManager.GetInstance().LoadTrackerData();
    }

	private void DisableAllTrackables()
    {
        foreach (var key in QrCodeTrackablesMap.Keys)
        {
            foreach (var trackable in QrCodeTrackablesMap[key])
            {
                trackable.OnTrackFail();
            }
		}

        if (canvasTrackable)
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

        cameraBackgroundBehaviour.UpdateCameraBackgroundImage(state);

        TrackingResult trackingResult = state.GetTrackingResult();

        for (int i = 0; i < trackingResult.GetCount(); i++)
		{
			Trackable trackable = trackingResult.GetTrackable(i);
            //Debug.Log("Trackable add: " + trackable.GetName());

            bool isNotFound = true;

            foreach (var key in QrCodeTrackablesMap.Keys)
            {
                if (key.Length < 1) continue;

                if (trackable.GetName().Contains(key))
                {
                    foreach (var qrCodeTrackable in QrCodeTrackablesMap[key])
                    {
                        qrCodeTrackable.OnTrackSuccess("", trackable.GetName(), trackable.GetPose());
                        if (QRCodeValue != null)
                        {
                            QRCodeValue.text = trackable.GetName();
                        }

                        foreach (Transform child in qrCodeTrackable.transform)
                        {
                            if (child.GetComponent<Canvas>() == null)
                            {
                                child.gameObject.SetActive(isActive);
                            }
                        }
                    }

                    isNotFound = false;
                    break;
                }
            }

            if (isNotFound && QrCodeTrackablesMap.ContainsKey(defaultSearchingWords))
            {
                foreach (var qrCodeTrackable in QrCodeTrackablesMap[defaultSearchingWords])
                {
                    Matrix4x4 pose = trackable.GetPose();

                    qrCodeTrackable.OnTrackSuccess(
                        "", trackable.GetName(), pose);
                    if (QRCodeValue != null)
                    {
                        QRCodeValue.text = trackable.GetName();
                    }

                    if (canvasTrackable)
                    {
                        canvasTrackable.SetActive(true);
                        canvasTrackable.transform.position = MatrixUtils.PositionFromMatrix(pose);
                        canvasTrackable.transform.rotation = MatrixUtils.QuaternionFromMatrix(pose);
                    }
                }
            }
		}
    }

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
            TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_QR_TRACKER);

            // if (ConfigurationScriptableObject.GetInstance().WearableType == WearableCalibration.WearableType.OpticalSeeThrough)
            // {
            //     // Optical See through...
            // }
            // else
            // {
            //     // Video See through...

            //     if (arCamera != null && Display.displays.Length > 1)
            //     {
            //         arCamera.targetDisplay = 1;
            //     }
            // }
        }
    }

	void OnDestroy()
    {
        QrCodeTrackablesMap.Clear();
		TrackerManager.GetInstance().StopTracker();
		TrackerManager.GetInstance().DestroyTracker();

        PanaceaDevice.GetInstance().StopCamera();
    }

    public void OnShowButtonClick()
    {
        isActive = true;
    }

    public void OnHideButtonClick()
    {
        isActive = false;
    }
}