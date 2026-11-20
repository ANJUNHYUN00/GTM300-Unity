/*==============================================================================
Copyright 2017 Maxst, Inc. All Rights Reserved.
==============================================================================*/

using UnityEngine;
using System.Collections;
using UnityEngine.UI;
using maxstAR;
using Unity.VisualScripting;

public class HomeSceneManager : MonoBehaviour
{
    public RectTransform backgroundTransform;
    public RectTransform topTransform;
    public RectTransform titleTransform;
    public RectTransform scrollTransform;

    public GameObject secondCanvasObject;

    private void Start()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;

        Rect safeArea = Screen.safeArea;
        float screenHeight = backgroundTransform.rect.height;
        float realSafeAreaHeight = safeArea.y / (safeArea.height / screenHeight);

        topTransform.sizeDelta = new Vector2(0, realSafeAreaHeight + topTransform.sizeDelta.y);
        titleTransform.offsetMax = new Vector2(0, -realSafeAreaHeight);
        scrollTransform.offsetMax = new Vector2(0, scrollTransform.offsetMax.y - realSafeAreaHeight);

        BackKeyHandler backKeyHandler = BackKeyHandler.Instance;

        if(!Application.isEditor && Display.displays.Length > 1 && !Display.displays[1].active) {
            if(!Display.displays[1].active) {
                Display.displays[1].Activate();
            } 
        }
    }

    public void OnImageTargetClick(bool isOptical)
    {
        if(isOptical) {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.OpticalSeeThrough;
        } else {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.None;
        }
        SceneStackManager.Instance.LoadScene("Home", "ImageTracker");
    }

    public void OnMarkerImageClick(bool isOptical)
    {
        if(isOptical) {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.OpticalSeeThrough;
        } else {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.None;
        }
        SceneStackManager.Instance.LoadScene("Home", "MarkerTracker");
    }

    public void OnObjectTargetClick(bool isOptical)
    {
        if(isOptical) {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.OpticalSeeThrough;
        } else {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.None;
        }
        SceneStackManager.Instance.LoadScene("Home", "ObjectTracker");
    }
    public void OnQRTrackerClick(bool isOptical)
    {
        if(isOptical) {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.OpticalSeeThrough;
        } else {
            ConfigurationScriptableObject.GetInstance().WearableType = WearableCalibration.WearableType.None;
        }
        SceneStackManager.Instance.LoadScene("Home", "QrCodeTracker");
    }
}
