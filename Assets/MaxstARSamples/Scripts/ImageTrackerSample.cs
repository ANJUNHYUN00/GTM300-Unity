/*==============================================================================
Copyright 2017 Maxst, Inc. All Rights Reserved.
==============================================================================*/

using UnityEngine;
using System.Collections.Generic;
using System.Collections;

using maxstAR;
using Assets.MaxstAR.Script.Panacea;

public class ImageTrackerSample : ARBehaviour
{
    public Camera arCamera;
    public GameObject canvasTrackable;

    private Dictionary<string, ImageTrackableBehaviour> imageTrackablesMap = new Dictionary<string, ImageTrackableBehaviour>();
    private CameraBackgroundBehaviour cameraBackgroundBehaviour = null;
    private bool isStarted = false;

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

        imageTrackablesMap.Clear();
        ImageTrackableBehaviour[] imageTrackables = FindObjectsOfType<ImageTrackableBehaviour>();
        foreach (var trackable in imageTrackables)
        {
            imageTrackablesMap.Add(trackable.TrackableName, trackable);
            Debug.Log("Trackable add: " + trackable.TrackableName);
        }

        TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_IMAGE);
        StartCoroutine(AddTrackerData());

        PanaceaDevice.GetInstance().StartCamera(this);

        if (ConfigurationScriptableObject.GetInstance().WearableType == WearableCalibration.WearableType.OpticalSeeThrough)
        {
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
                    if (!Display.displays[1].active) {
                        Display.displays[1].Activate();
                    }

                    arCamera.targetDisplay = 1;
                }
            }
        }

        isStarted = true;
    }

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
                    yield return StartCoroutine(MaxstARUtil.ExtractAssets(trackable.Value.TrackerDataFileName, fileList));
                    TrackerManager.GetInstance().AddTrackerData(fileList[0], false);
                }
                else
                {
                    TrackerManager.GetInstance().AddTrackerData(Application.streamingAssetsPath + "/" + trackable.Value.TrackerDataFileName);
                }
            }
        }

        TrackerManager.GetInstance().LoadTrackerData();
    }

    private void DisableAllTrackables()
    {
        foreach (var trackable in imageTrackablesMap)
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

        for (int i = 0; i < trackingResult.GetCount(); i++)
        {
            Trackable trackable = trackingResult.GetTrackable(i);
            Matrix4x4 pose = trackable.GetPose();
            imageTrackablesMap[trackable.GetName()].OnTrackSuccess(trackable.GetId(), trackable.GetName(), pose);

            if (canvasTrackable)
            {
                canvasTrackable.SetActive(true);
                canvasTrackable.transform.position = MatrixUtils.PositionFromMatrix(pose);
                canvasTrackable.transform.rotation = MatrixUtils.QuaternionFromMatrix(pose);
            }
        }
    }

    public void SetNormalMode()
    {
        TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.NORMAL_TRACKING);
    }

    public void SetExtendedMode()
    {
        TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.EXTEND_TRACKING);
    }

    public void SetMultiMode()
    {
        TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.MULTI_TRACKING);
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
            TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_IMAGE);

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
        imageTrackablesMap.Clear();
        TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.NORMAL_TRACKING);
        TrackerManager.GetInstance().StopTracker();
        TrackerManager.GetInstance().DestroyTracker();

        PanaceaDevice.GetInstance().StopCamera();
    }

    private void DisableAllTrackablesExceptCanvas()
    {
        foreach (var trackable in imageTrackablesMap)
        {
            trackable.Value.OnTrackFail();
        }
    }
}
