/*==============================================================================
Copyright 2017 Maxst, Inc. All Rights Reserved.
==============================================================================*/

using UnityEngine;
using System.Collections.Generic;
using System.Text;
using System.Collections;

using maxstAR;
using Assets.MaxstAR.Script.Panacea;

public class ObjectTrackerSample : ARBehaviour
{
    public Camera arCamera;
    public GameObject canvasTrackable;

    private Dictionary<string, SpaceTrackableBehaviour> spaceTrackablesMap = new Dictionary<string, SpaceTrackableBehaviour>();
	private CameraBackgroundBehaviour cameraBackgroundBehaviour = null;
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

        spaceTrackablesMap.Clear();
        SpaceTrackableBehaviour[] spaceTrackables = FindObjectsOfType<SpaceTrackableBehaviour>();
		foreach (var trackable in spaceTrackables)
		{
			spaceTrackablesMap.Add(trackable.TrackableName, trackable);
			Debug.Log("Trackable add: " + trackable.TrackableName);
		}

        TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_OBJECT);
		StartCoroutine(AddTrackerData());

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

    private IEnumerator AddTrackerData()
    {
        yield return new WaitForEndOfFrame();
        foreach (var trackable in spaceTrackablesMap)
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

            //string realSizeData = "{\"object\":\"set_length\",\"object_name\":\"" + trackable.Value.TrackableName + "\", \"length\":" + trackable.Value.RealSize + "}";
            //TrackerManager.GetInstance().AddTrackerData(realSizeData);
        }


        TrackerManager.GetInstance().LoadTrackerData();
    }

	private void DisableAllTrackables()
	{
		foreach (var trackable in spaceTrackablesMap)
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

        GuideInfo guideInfo = TrackerManager.GetInstance().GetGuideInfo();
        TagAnchor[] anchors = guideInfo.GetTagAnchors();

        for (int i = 0; i < trackingResult.GetCount(); i++)
		{
			Trackable trackable = trackingResult.GetTrackable(i);
            Matrix4x4 pose = trackable.GetPose(arCamera.gameObject);

			if (!spaceTrackablesMap.ContainsKey(trackable.GetName()))
			{
				return;
			}

			if(spaceTrackablesMap.ContainsKey(trackable.GetName()))
            {
                spaceTrackablesMap[trackable.GetName()].OnTrackSuccess(trackable.GetId(), trackable.GetName(), pose);

                if (canvasTrackable)
                {
                    canvasTrackable.SetActive(true);
                    canvasTrackable.transform.position = MatrixUtils.PositionFromMatrix(pose);
                    canvasTrackable.transform.rotation = MatrixUtils.QuaternionFromMatrix(pose);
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
            TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_OBJECT);
            StartCoroutine(AddTrackerData());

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
		spaceTrackablesMap.Clear();
		TrackerManager.GetInstance().StopTracker();
		TrackerManager.GetInstance().DestroyTracker();

        PanaceaDevice.GetInstance().StopCamera();
    }
}
