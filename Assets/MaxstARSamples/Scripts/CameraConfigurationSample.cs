/*==============================================================================
Copyright 2017 Maxst, Inc. All Rights Reserved.
==============================================================================*/

using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using System.Text;
using UnityEngine.Video;

using maxstAR;
using Assets.MaxstAR.Script.Panacea;

public class CameraConfigurationSample : ARBehaviour
{
	private Dictionary<string, ImageTrackableBehaviour> imageTrackablesMap =
		new Dictionary<string, ImageTrackableBehaviour>();

    private CameraBackgroundBehaviour cameraBackgroundBehaviour = null;

    void Awake()
    {
		Init();

        cameraBackgroundBehaviour = FindObjectOfType<CameraBackgroundBehaviour>();
        if (cameraBackgroundBehaviour == null)
        {
            Debug.LogError("Can't find CameraBackgroundBehaviour.");
            return;
        }
    }

    void Start()
	{
		imageTrackablesMap.Clear();
		ImageTrackableBehaviour[] imageTrackables = FindObjectsOfType<ImageTrackableBehaviour>();
		foreach (var trackable in imageTrackables)
		{
			imageTrackablesMap.Add(trackable.TrackableName, trackable);
			Debug.Log("Trackable add: " + trackable.TrackableName);
		}
        PanaceaDevice.GetInstance().StartCamera(this);
		TrackerManager.GetInstance().StartTracker(TrackerManager.TRACKER_TYPE_IMAGE);
        StartCoroutine(AddTrackerData());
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
	}

	void Update()
	{
		DisableAllTrackables();

		TrackingState state = TrackerManager.GetInstance().UpdateTrackingState();

        if(state == null)
        {
            return;
        }

        TrackingResult trackingResult = state.GetTrackingResult();
		cameraBackgroundBehaviour.UpdateCameraBackgroundImage(state);

		for (int i = 0; i < trackingResult.GetCount(); i++)
		{
			Trackable trackable = trackingResult.GetTrackable(i);
			imageTrackablesMap[trackable.GetName()].OnTrackSuccess(
				trackable.GetId(), trackable.GetName(), trackable.GetPose());
		}
    }

    bool flashOn = false;
	bool horizontalFlip = false;
	bool verticalFlip = false;
	bool focusContinuous = true;
	bool whiteBalanceLock = false;
    bool cameraIsFront = false;

	public void SetFlashLightMode()
	{
		flashOn = !flashOn;
		CameraDevice.GetInstance().SetFlashLightMode(flashOn);
	}

	public void FlipHorizontal()
	{
		horizontalFlip = !horizontalFlip;
		CameraDevice.GetInstance().FlipVideo(CameraDevice.FlipDirection.HORIZONTAL, horizontalFlip);
	}

	public void FlipVertical()
	{
		verticalFlip = !verticalFlip;
		CameraDevice.GetInstance().FlipVideo(CameraDevice.FlipDirection.VERTICAL, verticalFlip);
	}

	public void WhiteBalanceLock()
	{
		whiteBalanceLock = !whiteBalanceLock;
		CameraDevice.GetInstance().SetAutoWhiteBalanceLock(whiteBalanceLock);
	}

	public void SetContinuousFocus()
	{
		focusContinuous = !focusContinuous;
		if (focusContinuous)
		{
			CameraDevice.GetInstance().SetFocusMode(CameraDevice.FocusMode.FOCUS_MODE_CONTINUOUS_AUTO);
		}
		else
		{
			CameraDevice.GetInstance().SetFocusMode(CameraDevice.FocusMode.FOCUS_MODE_AUTO);
		}
	}

    public void ChangeCameraPosition()
    {
        AbstractConfigurationScriptableObject conf = ConfigurationScriptableObject.GetInstance();
        if(conf.CameraType == CameraDevice.CameraType.Face) {
            conf.CameraType = CameraDevice.CameraType.Rear;
            CameraDevice.GetInstance().Stop();
            CameraDevice.GetInstance().Start();
#if PLATFORM_ANDROID
			CameraDevice.GetInstance().FlipVideo(CameraDevice.FlipDirection.VERTICAL, false);
#endif
        } else {
            conf.CameraType = CameraDevice.CameraType.Face;
            CameraDevice.GetInstance().Stop();
            CameraDevice.GetInstance().Start();
#if PLATFORM_ANDROID
			CameraDevice.GetInstance().FlipVideo(CameraDevice.FlipDirection.VERTICAL, true);
#endif
        }

    }

    void OnApplicationPause(bool pause)
	{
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
		CameraDevice.GetInstance().SetFlashLightMode(false);

		imageTrackablesMap.Clear();
		TrackerManager.GetInstance().SetTrackingOption(TrackerManager.TrackingOption.NORMAL_TRACKING);
		TrackerManager.GetInstance().StopTracker();
		TrackerManager.GetInstance().DestroyTracker();
		PanaceaDevice.GetInstance().StopCamera();
	}
}