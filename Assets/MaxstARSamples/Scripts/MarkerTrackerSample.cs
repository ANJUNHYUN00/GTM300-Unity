/*==============================================================================
Copyright 2017 Maxst, Inc. All Rights Reserved.
==============================================================================*/

using UnityEngine;
using System.Collections.Generic;

using maxstAR;
using UnityEngine.UI;
using Assets.MaxstAR.Script.Panacea;

public class MarkerTrackerSample : ARBehaviour
{
    public Camera arCamera;
    public GameObject canvasTrackable;

    private Dictionary<int, MarkerTrackerBehaviour> markerTrackableMap = new Dictionary<int, MarkerTrackerBehaviour>();
    private CameraBackgroundBehaviour cameraBackgroundBehaviour = null;
    private Text markerIDText;
    private bool isStarted;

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

        MarkerTrackerBehaviour[] markerTrackables = FindObjectsOfType<MarkerTrackerBehaviour>();

        foreach (var trackable in markerTrackables)
        {
            trackable.SetMarkerTrackerFileName(trackable.MarkerID, trackable.MarkerSize);
            markerTrackableMap.Add(trackable.MarkerID, trackable);
            Debug.Log("Trackable id: " + trackable.MarkerID);
            Debug.Log(trackable.TrackerDataFileName);
        }

        TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_MARKER);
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
        foreach (var trackable in markerTrackableMap)
        {
            if (trackable.Value.TrackerDataFileName.Length == 0)
            {
                continue;
            }

            TrackerManager.GetInstance().AddTrackerData(trackable.Value.TrackerDataFileName);

            if (trackable.Value.MarkerSize > 0)
            {
                string realSizeData = "{\"marker\":\"set_scale\",\"id\":\"" + trackable.Value.MarkerID + "\", \"scale\":" + trackable.Value.MarkerSize + "}";
                TrackerManager.GetInstance().AddTrackerData(realSizeData);
            }
        }

        TrackerManager.GetInstance().LoadTrackerData();
    }

    private void DisableAllTrackables()
    {
        foreach (var trackable in markerTrackableMap)
        {
            trackable.Value.OnTrackFail();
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

        string recognizedID = null;
        for (int i = 0; i < trackingResult.GetCount(); i++)
        {
            Trackable trackable = trackingResult.GetTrackable(i);
            Matrix4x4 pose = trackable.GetPose();
            int markerId = -1;
            if (int.TryParse(trackable.GetName(), out markerId))
            {
                if (markerTrackableMap.ContainsKey(markerId))
                {
                    markerTrackableMap[markerId].OnTrackSuccess(
                        trackable.GetId(), trackable.GetName(), pose);

                    recognizedID += trackable.GetId().ToString() + ", ";

                    if (canvasTrackable)
                    {
                        canvasTrackable.SetActive(true);
                        canvasTrackable.transform.position = MatrixUtils.PositionFromMatrix(pose);
                        canvasTrackable.transform.rotation = MatrixUtils.QuaternionFromMatrix(pose);
                    }
                }
            }
        }

        if (markerIDText != null)
        {
            markerIDText.text = "Marker id : " + recognizedID;
            Debug.Log("Recognized Marker id : " + recognizedID);
        }
    }

    public void OnClickedNormal()
    {
        TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.NORMAL_TRACKING);
    }

    public void OnClickedEnhanced()
    {
        TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.ENHANCED_MODE);
    }

    void OnApplicationPause(bool pause)
    {
        if (!isStarted)
        {
            return;
        }

        if (pause)
        {
            // OnStop

            TrackerManager.GetInstance().StopTracker();
            PanaceaDevice.GetInstance().StopCamera();
        }
        else
        {
            // OnStart

            PanaceaDevice.GetInstance().StartCamera(this);
            TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_MARKER);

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
        markerTrackableMap.Clear();
        TrackerManager.GetInstance().StopTracker();
        TrackerManager.GetInstance().DestroyTracker();

        PanaceaDevice.GetInstance().StopCamera();
    }

}
