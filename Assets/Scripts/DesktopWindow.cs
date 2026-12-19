using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

[RequireComponent(typeof(Canvas))]
public sealed class DesktopWindow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public const float TitleHeight = 80f;
    readonly Dictionary<int, ControllerInputActionManager> m_MovementPointers = new();
    RectTransform m_Rect;
    Canvas m_Canvas;
    Vector2 m_NormalSize;
    Action m_Closed;
    Text m_Title;
    bool m_Maximized;
    Vector3 m_WorldPosition;
    bool m_HasWorldPosition;

    public bool isMaximized => m_Maximized;
    public Text title => m_Title;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData is not TrackedDeviceEventData tracked || tracked.interactor is not XRBaseInputInteractor interactor)
            return;

        // XRI sends pointer enter before the controller's UI hover event. Reserve the move
        // stick before Starter Assets can switch it to scrolling, even over a file icon.
        var controller = interactor.GetComponentInParent<ControllerInputActionManager>();
        if (controller == null || !controller.isActiveAndEnabled ||
            !controller.smoothMotionEnabled || !controller.uiScrollingEnabled)
            return;

        m_MovementPointers[eventData.pointerId] = controller;
        controller.uiScrollingEnabled = false;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (m_MovementPointers.Remove(eventData.pointerId, out var controller) && controller != null)
            controller.uiScrollingEnabled = true;
    }

    void OnDisable()
    {
        // Closing a window under a ray can skip pointer exit.
        foreach (var controller in m_MovementPointers.Values)
            if (controller != null)
                controller.uiScrollingEnabled = true;
        m_MovementPointers.Clear();
    }

    public void PlaceAt(Vector3 position, Camera playerCamera)
    {
        m_WorldPosition = position;
        m_HasWorldPosition = true;
        m_Canvas.worldCamera = playerCamera;
        LateUpdate();
    }

    void LateUpdate()
    {
        if (m_Canvas == null || m_Canvas.worldCamera == null || !m_HasWorldPosition)
            return;

        transform.position = m_WorldPosition;
        var direction = m_WorldPosition - m_Canvas.worldCamera.transform.position;
        if (direction.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
    }

    public static DesktopWindow Configure(Canvas canvas, string title, Action closed)
    {
        if (!canvas.TryGetComponent<DesktopWindow>(out var window))
            window = canvas.gameObject.AddComponent<DesktopWindow>();
        window.Initialize(title, closed);
        return window;
    }

    public static DesktopWindow ConfigureStatus(Canvas canvas, string title, Action closed)
    {
        var window = Configure(canvas, title, closed);
        var header = canvas.transform.Find("Header");
        var left = new Vector2(0f, 0.5f);
        DesktopUiStyle.Hairline(header, "Title Index", left, left, new Vector2(22f, 0f),
            new Vector2(5f, 32f), DesktopUiStyle.Accent);
        var divider = DesktopUiStyle.Hairline(header, "Header Divider", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 1.5f), DesktopUiStyle.HoloHairline).rectTransform;
        divider.anchorMin = new Vector2(0f, 0f);
        divider.anchorMax = new Vector2(1f, 0f);
        divider.offsetMin = new Vector2(20f, 0f);
        divider.offsetMax = new Vector2(-20f, 1.5f);
        window.title.gameObject.SetActive(true);
        Stretch(window.title.rectTransform, new Vector2(44f, 0f), new Vector2(236f, 0f));
        window.title.font = DesktopUiStyle.DisplayFont;
        window.title.fontSize = 34;
        window.title.fontStyle = FontStyle.Normal;
        DesktopUiStyle.TextGlow(window.title.rectTransform, 0.11f, 0.82f);
        var controls = DesktopUiStyle.Rect(header, "Controls", Vector2.one, Vector2.one,
            new Vector2(-12f, -8f), new Vector2(204f, 64f));
        DesktopUiStyle.Card(controls, DesktopUiStyle.StatusTile);
        DesktopUiStyle.RoundedBorder(controls, DesktopUiStyle.HoloHairline);
        controls.SetAsFirstSibling();
        foreach (var button in header.GetComponentsInChildren<Button>())
        {
            var image = button.GetComponent<Image>();
            image.sprite = null;
            image.color = Color.white;
            ((RectTransform)button.transform).anchoredPosition = new Vector2(
                button.name == "Close" ? -12f : button.name == "Maximize" ? -80f : -148f, -8f);
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = Color.clear;
            colors.highlightedColor = button.name == "Close"
                ? new Color(1f, 0.25f, 0.25f, 0.35f) : new Color(1f, 1f, 1f, 0.12f);
            colors.pressedColor = new Color(0.3f, 0.83f, 0.94f, 0.3f);
            button.colors = colors;
            foreach (var symbol in button.GetComponentsInChildren<Image>())
                if (symbol != image) symbol.color = Color.white;
        }
        return window;
    }

    void Initialize(string title, Action closed)
    {
        m_Canvas = GetComponent<Canvas>();
        m_Rect = (RectTransform)transform;
        m_Closed = closed;
        if (!m_Maximized)
            m_NormalSize = m_Rect.sizeDelta;
        if (!TryGetComponent<TrackedDeviceGraphicRaycaster>(out _))
            gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        if (Application.isPlaying && EventSystem.current == null)
            new GameObject("XR UI EventSystem", typeof(EventSystem), typeof(XRUIInputModule));

        var paper = DesktopUiStyle.Rect(m_Rect, "Desktop", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        Stretch(paper, Vector2.zero, Vector2.zero);
        DesktopUiStyle.InvisibleSurface(paper);
        paper.SetAsFirstSibling();

        var header = DesktopUiStyle.Rect(m_Rect, "Header", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, TitleHeight));
        header.anchorMin = new Vector2(0f, 1f);
        header.anchorMax = Vector2.one;
        Solid(header, Color.clear);
        var titleRect = DesktopUiStyle.Rect(header, "Title", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        Stretch(titleRect, new Vector2(24f, 0f), new Vector2(256f, 0f));
        m_Title = Label(titleRect, 28);
        m_Title.font = DesktopUiStyle.HeadingFont;
        m_Title.color = Color.white;
        m_Title.fontStyle = FontStyle.Normal;
        m_Title.text = title;
        CreateButton(header, "Minimize", -172f, Close, 0);
        CreateButton(header, "Maximize", -92f, ToggleMaximize, 1);
        CreateButton(header, "Close", -12f, Close, 2);
        header.SetAsLastSibling();
    }

    public void SetVisible(bool visible)
    {
        m_Canvas.enabled = visible;
        gameObject.SetActive(visible);
    }

    public void Close()
    {
        SetVisible(false);
        m_Closed?.Invoke();
    }

    public void ToggleMaximize()
    {
        m_Maximized = !m_Maximized;
        m_Rect.sizeDelta = m_Maximized ? m_NormalSize * 1.5f : m_NormalSize;
    }

    public static void Stretch(RectTransform rect, Vector2 bottomLeft, Vector2 topRight)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = bottomLeft;
        rect.offsetMax = -topRight;
    }

    public static bool TryGetPointerPosition(RectTransform rect, PointerEventData eventData, out Vector2 position)
    {
        position = default;
        if (rect == null)
            return false;
        if (eventData is TrackedDeviceEventData tracked && tracked.rayPoints != null)
        {
            var plane = new Plane(rect.forward, rect.position);
            for (var i = 1; i < tracked.rayPoints.Count; i++)
            {
                var start = tracked.rayPoints[i - 1];
                var direction = tracked.rayPoints[i] - start;
                if (plane.Raycast(new Ray(start, direction), out var distance) && distance <= direction.magnitude)
                {
                    position = rect.InverseTransformPoint(start + direction.normalized * distance);
                    return true;
                }
            }
            return false;
        }
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            rect, eventData.position, eventData.pressEventCamera, out position);
    }

    public static Text Label(RectTransform rect, int fontSize, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var text = DesktopUiStyle.Label(rect, fontSize, DesktopUiStyle.Ink, alignment);
        DesktopUiStyle.TextGlow(rect, 0.08f, 0.88f);
        text.resizeTextForBestFit = false;
        text.fontStyle = FontStyle.Normal;
        return text;
    }

    static Image Solid(RectTransform rect, Color color)
    {
        if (!rect.TryGetComponent<Image>(out var image))
            image = rect.gameObject.AddComponent<Image>();
        image.sprite = null;
        image.type = Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    static void CreateButton(RectTransform header, string name, float x, UnityEngine.Events.UnityAction clicked, int symbol)
    {
        var rect = DesktopUiStyle.Rect(header, name, Vector2.one, Vector2.one,
            new Vector2(x, -8f), new Vector2(68f, 64f));
        var image = DesktopUiStyle.Card(rect, Color.white);
        image.raycastTarget = true;
        if (!rect.TryGetComponent<Button>(out var button))
            button = rect.gameObject.AddComponent<Button>();
        DesktopUiStyle.ConfigureButton(button, image, close: symbol == 2);
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(clicked);
        if (symbol == 0)
            Line(rect, "Line", Vector2.zero, new Vector2(17f, 2f), 0f);
        else if (symbol == 1)
        {
            Line(rect, "Top", new Vector2(0f, 8f), new Vector2(18f, 2f), 0f);
            Line(rect, "Bottom", new Vector2(0f, -8f), new Vector2(18f, 2f), 0f);
            Line(rect, "Left", new Vector2(-8f, 0f), new Vector2(2f, 16f), 0f);
            Line(rect, "Right", new Vector2(8f, 0f), new Vector2(2f, 16f), 0f);
        }
        else
        {
            Line(rect, "Slash", Vector2.zero, new Vector2(22f, 2f), 45f);
            Line(rect, "Backslash", Vector2.zero, new Vector2(22f, 2f), -45f);
        }
    }

    static void Line(RectTransform parent, string name, Vector2 position, Vector2 size, float angle)
    {
        var line = DesktopUiStyle.Rect(parent, name, Vector2.one * 0.5f, Vector2.one * 0.5f, position, size);
        Solid(line, Color.black);
        line.localRotation = Quaternion.Euler(0f, 0f, angle);
    }
}
