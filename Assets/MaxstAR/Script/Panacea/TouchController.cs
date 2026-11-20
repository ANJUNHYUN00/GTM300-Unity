using maxstAR;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class TouchController : MonoBehaviour
{
    public Canvas TargetCanvas;
    public Canvas OpticalTargetCanvas;

    // Video See Through
    public Sprite CursorSourceImage;
    public Color CursorColor = Color.white;
    public Vector2 CursorSize = new Vector2(501, 768) * 0.05f;
    public float tapThreshold = 50.0f; // Travel Distance Threshold
    public float tapTimeThreshold = 0.5f; // Time Threshold (seconds)
    public Sprite TouchpadSourceImage;
    public Color TouchpadBackgroundColor = Color.black;

    private GameObject cursorObject;
    private RectTransform cursorRectTransform;

    private Vector2 touchStartPos;
    private float touchStartTime;

    // Optical See through
    public Selectable currentSelected;

    private Canvas touchpadCanvas;

    private void Awake()
    {

        if (ConfigurationScriptableObject.GetInstance().WearableType != WearableCalibration.WearableType.OpticalSeeThrough)
        {
            if (CursorSourceImage == null)
            {
                Texture2D pointTexture = Resources.Load<Texture2D>("MaxstAR/Contents/Images/pointer");

                if (pointTexture != null)
                {
                    CursorSourceImage = Sprite.Create(pointTexture, new Rect(0.0f, 0.0f, pointTexture.width, pointTexture.height), new Vector2(0.5f, 0.5f), 100.0f);
                    CursorSourceImage.name = "pointer";
                }
            }

            if (TouchpadSourceImage == null)
            {
                Texture2D tocupadTexture = Resources.Load<Texture2D>("MaxstAR/Contents/Images/touchpad");

                if (tocupadTexture != null)
                {
                    TouchpadSourceImage = Sprite.Create(tocupadTexture, new Rect(0.0f, 0.0f, tocupadTexture.width, tocupadTexture.height), new Vector2(0.5f, 0.5f), 100.0f);
                    TouchpadSourceImage.name = "touchpad";
                }
            }
        }
        else
        {
            TargetCanvas = OpticalTargetCanvas;
        }
    }

    void Start()
    {
        // touchpad
        GameObject touchpadCameraObject = new GameObject("TouchpadCamera");
        Camera touchpadCamera = touchpadCameraObject.AddComponent<Camera>();
        touchpadCamera.targetDisplay = 0;
        touchpadCamera.clearFlags = CameraClearFlags.SolidColor;
        touchpadCamera.backgroundColor = Color.black;

        GameObject touchpadCanvasObject = new GameObject("TouchpadCanvas");
        touchpadCanvas = touchpadCanvasObject.AddComponent<Canvas>();
        touchpadCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        touchpadCanvas.targetDisplay = 0;
        touchpadCanvasObject.AddComponent<GraphicRaycaster>();

        // backgroundColor
        GameObject backgroundPanelObject = new GameObject("BackgroundPanel");
        Image backgroundPanelImage = backgroundPanelObject.AddComponent<Image>();
        backgroundPanelImage.color = Color.black;

        RectTransform backgroundPanelRectTransform = backgroundPanelObject.GetComponent<RectTransform>();
        backgroundPanelRectTransform.SetParent(touchpadCanvas.transform, false);

        backgroundPanelRectTransform.anchorMin = Vector2.zero;
        backgroundPanelRectTransform.anchorMax = Vector2.one;
        backgroundPanelRectTransform.offsetMin = Vector2.zero;
        backgroundPanelRectTransform.offsetMax = Vector3.zero;

        // panel
        GameObject panelObject = new GameObject("Panel");
        Image panelImage = panelObject.AddComponent<Image>();
        if (TouchpadSourceImage != null)
        {
            panelImage.sprite = TouchpadSourceImage;
        }
        else
        {
            panelImage.color = Color.black;
        }

        panelImage.preserveAspect = true;

        RectTransform panelRectTransform = panelObject.GetComponent<RectTransform>();
        panelRectTransform.SetParent(touchpadCanvas.transform, false);
        panelRectTransform.anchorMin = new Vector2(0, 0);
        panelRectTransform.anchorMax = new Vector2(1, 1);
        panelRectTransform.offsetMin = new Vector2(0, 0);
        panelRectTransform.offsetMax = new Vector2(0, 0);
        panelRectTransform.localScale = new Vector3(0.5f, 0.5f, 0.5f);

        if (ConfigurationScriptableObject.GetInstance().WearableType == WearableCalibration.WearableType.OpticalSeeThrough)
        {
            GameObject prefab = Resources.Load<GameObject>("MaxstAR/Contents/Prefabs/DirectionButton");

            // Create buttons with different actions, sizes, and positions
            CreateButton(prefab, "Left", new Vector2(-120, 0), new Vector2(100, 100), "MaxstAR/Contents/Images/left", OnLeftButtonClick);
            CreateButton(prefab, "Right", new Vector2(120, 0), new Vector2(100, 100), "MaxstAR/Contents/Images/right", OnRightButtonClick);
            CreateButton(prefab, "Up", new Vector2(0, 120), new Vector2(100, 100), "MaxstAR/Contents/Images/up", OnUpButtonClick);
            CreateButton(prefab, "Down", new Vector2(0, -120), new Vector2(100, 100), "MaxstAR/Contents/Images/down", OnDownButtonClick);
            CreateButton(prefab, "Enter", Vector2.zero, new Vector2(100, 100), "MaxstAR/Contents/Images/enter", OnEnterButtonClick);

            if (currentSelected == null)
            {
                currentSelected = getFirstSelectableOrNull();
            }

            if (currentSelected != null)
            {
                currentSelected.Select();
            }
        }
        else
        {
            if (TargetCanvas != null)
            {
                TargetCanvas.targetDisplay = 1;

                cursorObject = new GameObject("Cursor");

                Image cursorImage = cursorObject.AddComponent<Image>();
                cursorImage.sprite = CursorSourceImage;
                cursorImage.color = CursorColor;

                cursorRectTransform = cursorImage.GetComponent<RectTransform>();
                cursorRectTransform.SetParent(TargetCanvas.transform);
                cursorRectTransform.localRotation = Quaternion.identity;

                cursorRectTransform.localPosition = Vector3.zero;
                cursorRectTransform.sizeDelta = CursorSize;
                cursorRectTransform.localScale = Vector3.one;
                cursorRectTransform.anchoredPosition = Vector2.zero;
            }
        }
    }
    void Update()
    {
        if (ConfigurationScriptableObject.GetInstance().WearableType != WearableCalibration.WearableType.OpticalSeeThrough)
        {
            if (Input.GetMouseButton(0))
            {
                float screenWidth = Camera.main.pixelWidth;
                float screenHeight = Camera.main.pixelHeight;
                float mouseX = Input.GetAxis("Mouse X");
                float mouseY = Input.GetAxis("Mouse Y");

                Vector2 deltaPosition = new Vector2(mouseX, mouseY);

                //float canvasScale = 0.0008f;
                float canvasScale = 50f;
                if (Application.platform == RuntimePlatform.Android)
                {
                    canvasScale = 20f;
                }

                Vector3 subDeltaPosition = deltaPosition * canvasScale;
                cursorRectTransform.Translate(subDeltaPosition);

                Vector3 cursorPosition = cursorRectTransform.position;

                float cursorWidth = CursorSize.x;
                float cursorHeight = CursorSize.y;
                cursorPosition.x = Mathf.Clamp(cursorPosition.x, cursorWidth, screenWidth + cursorWidth);
                cursorPosition.y = Mathf.Clamp(cursorPosition.y, -cursorHeight, screenHeight - cursorHeight);
                cursorRectTransform.transform.position = cursorPosition;
            }

            if (Input.GetMouseButtonUp(0))
            {
                GameObject uiComponent = GetUIComponent();
                if (uiComponent == null)
                {
                    return;
                }

                EventSystem eventSystem = EventSystem.current;
                PointerEventData pointerData = new PointerEventData(eventSystem)
                {
                    position = cursorRectTransform.position
                };

                ExecuteEvents.Execute(uiComponent, pointerData, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(uiComponent, pointerData, ExecuteEvents.pointerClickHandler);
                ExecuteEvents.Execute(uiComponent, pointerData, ExecuteEvents.pointerUpHandler);
            }
        }
    }

    void OnTouchBegan(Touch touch)
    {
        touchStartPos = touch.position;
        touchStartTime = Time.time;
    }

    void OnTouchMoved(Touch touch)
    {
        float screenWidth = Camera.main.pixelWidth;
        float screenHeight = Camera.main.pixelHeight;

        //float canvasScale = 0.0008f;
        float canvasScale = 1f;
        Vector3 deltaPosition = touch.deltaPosition * canvasScale;
        cursorRectTransform.Translate(deltaPosition);

        Vector3 cursorPosition = cursorRectTransform.position;

        float cursorWidth = CursorSize.x;
        float cursorHeight = CursorSize.y;
        cursorPosition.x = Mathf.Clamp(cursorPosition.x, cursorWidth, screenWidth + cursorWidth);
        cursorPosition.y = Mathf.Clamp(cursorPosition.y, -cursorHeight, screenHeight - cursorHeight);
        cursorRectTransform.transform.position = cursorPosition;
    }

    void OnTouchStationary(Touch touch)
    {
    }

    void OnTouchEnded(Touch touch)
    {
        float touchDuration = Time.time - touchStartTime;
        float touchDistance = Vector2.Distance(touchStartPos, touch.position);

        if (touchDuration >= tapTimeThreshold || touchDistance >= tapThreshold)
        {
            // It's considered a move.
            // Debug.Log("Move detected. Start position: " + touchStartPos + ", End position: " + touch.position + ", Distance: " + touchDistance);
            return;
        }

        Debug.Log("Tap detected at position: " + touch.position);
        Debug.Log("cursorPosition: " + cursorRectTransform.position);

        GameObject uiComponent = GetUIComponent();
        if (uiComponent == null)
        {
            return;
        }

        Debug.Log($"The cursor is over \"{uiComponent.name}\".");

        EventSystem eventSystem = EventSystem.current;
        PointerEventData pointerData = new PointerEventData(eventSystem)
        {
            position = cursorRectTransform.position
        };

        ExecuteEvents.Execute(uiComponent, pointerData, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(uiComponent, pointerData, ExecuteEvents.pointerClickHandler);
        ExecuteEvents.Execute(uiComponent, pointerData, ExecuteEvents.pointerUpHandler);
    }

    void OnTouchCanceled(Touch touch)
    {
    }

    private GameObject GetUIComponent()
    {
        for (int i = TargetCanvas.transform.childCount - 2; i >= 0; i--)
        {
            Transform child = TargetCanvas.transform.GetChild(i);

            GameObject component = GetUIComponentRrecursive(child);
            if (component != null)
            {
                return component;
            }
        }

        return null;
    }

    private GameObject GetUIComponentRrecursive(Transform componentTransform)
    {
        if (componentTransform.gameObject.GetComponent<Button>() != null)
        {
            RectTransform uiRect = componentTransform.GetComponent<RectTransform>();

            Vector3[] corners = new Vector3[4];
            cursorRectTransform.GetWorldCorners(corners);

            Vector3 leftTop = corners[1];
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(null, leftTop);

            if (RectTransformUtility.RectangleContainsScreenPoint(uiRect, screenPoint, null))
            {
                return componentTransform.gameObject;
            }
        }

        for (int i = 0; i < componentTransform.childCount; i++)
        {
            Transform childTransform = componentTransform.GetChild(i);

            if (GetUIComponentRrecursive(childTransform))
            {
                return childTransform.gameObject;
            }
        }

        return null;
    }

    // Optical See Through
    void CreateButton(GameObject prefab, string buttonText, Vector2 position, Vector2 size, string imagePath, UnityAction buttonAction)
    {
        GameObject buttonObject = Instantiate(prefab, touchpadCanvas.transform);
        buttonObject.name = buttonText;
        Button button = buttonObject.GetComponent<Button>();

        // RectTransform
        float scale = 2f;

        var rectTransform = button.GetComponent<RectTransform>();
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.anchoredPosition = position * scale;
        rectTransform.sizeDelta = size * scale;

        Text text = button.GetComponentInChildren<Text>();

        // Image
        Image image = button.GetComponent<Image>();
        Texture2D texture = Resources.Load<Texture2D>(imagePath);
        if (texture != null)
        {
            Sprite sourceImage = Sprite.Create(texture, new Rect(0.0f, 0.0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100.0f);
            sourceImage.name = buttonText;
            image.sprite = sourceImage;

            text.text = "";
        }
        else
        {
            text.text = buttonText;
        }

        // navigation
        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;

        button.onClick.AddListener(buttonAction);
    }

    private Selectable getFirstSelectableOrNull()
    {
        Selectable[] selectablesInController = touchpadCanvas.gameObject.GetComponentsInChildren<Selectable>();
        Selectable[] allSelectables = Selectable.allSelectablesArray;
        Selectable[] selectables = allSelectables.Except(selectablesInController).ToArray();

        return (Selectable.allSelectableCount > 0) ? selectables.First() : null;
    }

    private void OnLeftButtonClick()
    {
        Debug.Log("OnLeftClick");

        if (currentSelected != null)
        {
            Selectable selectable = currentSelected.FindSelectableOnLeft();
            if (selectable != null)
            {
                currentSelected = selectable;
            }
        }
        else
        {
            currentSelected = getFirstSelectableOrNull();
        }

        if (currentSelected != null)
        {
            currentSelected.Select();
        }
    }

    private void OnRightButtonClick()
    {
        Debug.Log("OnRightClick");

        if (currentSelected != null)
        {
            Selectable selectable = currentSelected.FindSelectableOnRight();
            if (selectable != null)
            {
                currentSelected = selectable;
            }
        }
        else
        {
            currentSelected = getFirstSelectableOrNull();
        }

        if (currentSelected != null)
        {
            currentSelected.Select();
        }
    }

    private void OnUpButtonClick()
    {
        Debug.Log("OnUpClick");

        if (currentSelected != null)
        {
            Selectable selectable = currentSelected.FindSelectableOnUp();
            if (selectable != null)
            {
                currentSelected = selectable;
            }
        }
        else
        {
            currentSelected = getFirstSelectableOrNull();
        }

        if (currentSelected != null)
        {
            currentSelected.Select();
        }
    }

    private void OnDownButtonClick()
    {
        Debug.Log("OnDownClick");

        if (currentSelected != null)
        {
            Selectable selectable = currentSelected.FindSelectableOnDown();
            if (selectable != null)
            {
                currentSelected = selectable;
            }
        }
        else
        {
            currentSelected = getFirstSelectableOrNull();
        }

        if (currentSelected != null)
        {
            currentSelected.Select();
        }
    }

    private void OnEnterButtonClick()
    {
        Debug.Log("OnEnterClick");
        if (currentSelected == null)
        {
            currentSelected = getFirstSelectableOrNull();
        }

        EventSystem.current.SetSelectedGameObject(currentSelected.gameObject);

        GameObject selectedObject = EventSystem.current.currentSelectedGameObject;
        if (selectedObject != null)
        {
            ExecuteEvents.Execute(selectedObject, new PointerEventData(EventSystem.current), ExecuteEvents.submitHandler);
        }
    }

    private void SimulateTouch(Vector2 screenPosition)
    {
        EventSystem eventSystem = EventSystem.current;

        PointerEventData pointerData = new PointerEventData(eventSystem)
        {
            position = screenPosition
        };

        List<RaycastResult> raycastResults = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointerData, raycastResults);

        if (raycastResults.Count > 0)
        {
            foreach (RaycastResult result in raycastResults)
            {
                ExecuteEvents.Execute(result.gameObject, pointerData, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(result.gameObject, pointerData, ExecuteEvents.pointerClickHandler);
                ExecuteEvents.Execute(result.gameObject, pointerData, ExecuteEvents.pointerUpHandler);
            }
        }

        Debug.Log("cursorPosition: " + cursorRectTransform.position);
    }
}
