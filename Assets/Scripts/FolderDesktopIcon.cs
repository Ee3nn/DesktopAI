using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

public sealed class FolderDesktopIcon : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    RectTransform m_Rect;
    RectTransform m_Workspace;
    DesktopFileItem m_File;
    Action<DesktopFileItem, Vector2> m_PositionChanged;
    Vector2 m_PointerOffset;
    bool m_Extracted;
    bool m_Dragging;
    XRUIInputModule m_InputModule;
    IUIInteractor m_DragInteractor;
    TrackedDeviceEventData m_TrackedDrag;
    RectTransform m_Ghost;
    FolderDesktopController m_Controller;
    bool m_Hovered;
    bool m_Pressed;
    bool m_TutorialHighlight;
    Vector2 m_PressPosition;
    bool m_MovedSincePress;

    public bool isDragging => m_Dragging;
    internal DesktopFileItem file => m_File;

    public void Initialize(RectTransform workspace, DesktopFileItem file,
        Action<DesktopFileItem, Vector2> positionChanged)
    {
        m_Rect = (RectTransform)transform;
        m_Workspace = workspace;
        m_File = file;
        m_PositionChanged = positionChanged;
        m_Controller = GetComponentInParent<FolderDesktopController>();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (m_Dragging)
            return;
        if (!DesktopWindow.TryGetPointerPosition(m_Workspace, eventData, out var pointerPosition))
            return;

        m_PointerOffset = m_Rect.anchoredPosition - pointerPosition;
        if (!m_Pressed) m_PressPosition = pointerPosition;
        m_Dragging = true;
        m_Extracted = false;
        m_Workspace.GetComponentInParent<ScrollRect>()?.StopMovement();
        SetDragClipping(true);
        m_Ghost = DesktopUiStyle.Rect(m_Workspace, "Drag Origin " + GetInstanceID(),
            m_Rect.anchorMin, m_Rect.pivot, m_Rect.anchoredPosition, m_Rect.sizeDelta);
        DesktopUiStyle.Card(m_Ghost, DesktopUiStyle.StatusTile);
        DesktopUiStyle.Frame(m_Ghost, DesktopUiStyle.HoverBorder, 1f);
        UpdateHighlight();
        m_Controller?.ShowDragHint(true);
        m_Rect.SetAsLastSibling();
    }

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        if (eventData is not TrackedDeviceEventData tracked || tracked.interactor == null)
            return;
        m_InputModule = eventData.currentInputModule as XRUIInputModule;
        m_DragInteractor = tracked.interactor;
        m_TrackedDrag = new TrackedDeviceEventData(EventSystem.current)
        {
            pointerId = eventData.pointerId,
            rayPoints = tracked.rayPoints
        };
        OnBeginDrag(m_TrackedDrag);
    }

    void LateUpdate()
    {
        if (!m_Dragging || m_Extracted || m_InputModule == null || m_DragInteractor == null)
            return;
        if (!m_InputModule.GetTrackedDeviceModel(m_DragInteractor, out var model) || !model.select)
        {
            OnEndDrag(m_TrackedDrag);
            return;
        }
        // XRI stops sending drag callbacks when no UI is hit; continue using the live held ray.
        m_TrackedDrag.rayPoints = model.raycastPoints;
        OnDrag(m_TrackedDrag);
    }

    void OnDisable()
    {
        ClearDragVisuals();
        m_Dragging = false;
        m_Hovered = false;
        m_Pressed = false;
        UpdateHighlight();
        m_DragInteractor = null;
        m_InputModule = null;
        m_TrackedDrag = null;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        m_Hovered = true;
        UpdateHighlight();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        m_Hovered = false;
        UpdateHighlight();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        DesktopWindow.TryGetPointerPosition(m_Workspace, eventData, out m_PressPosition);
        m_MovedSincePress = false;
        m_Extracted = false;
        m_Pressed = true;
        UpdateHighlight();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        m_Pressed = false;
        UpdateHighlight();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && !m_MovedSincePress && !m_Extracted)
            m_Controller?.InspectFile(m_File);
    }

    internal void SetTutorialHighlight(bool highlighted)
    {
        m_TutorialHighlight = highlighted;
        UpdateHighlight();
    }

    void UpdateHighlight()
    {
        if (TryGetComponent<Image>(out var image))
        {
            var active = m_Dragging || m_Pressed;
            image.color = active ? DesktopUiStyle.StatusTileActive : DesktopUiStyle.StatusTile;
            DesktopUiStyle.Frame(image.rectTransform,
                m_TutorialHighlight ? DesktopUiStyle.GuideAmber :
                    active ? DesktopUiStyle.ActiveBorder : m_Hovered ? DesktopUiStyle.HoverBorder : Color.clear,
                active || m_TutorialHighlight ? 4f : 2f);
        }
    }

    void ClearDragVisuals()
    {
        SetDragClipping(false);
        m_Controller?.ShowDragHint(false);
        if (m_Ghost == null)
            return;
        m_Ghost.gameObject.SetActive(false);
        if (Application.isPlaying)
            Destroy(m_Ghost.gameObject);
        else
            DestroyImmediate(m_Ghost.gameObject);
        m_Ghost = null;
    }

    void SetDragClipping(bool dragging)
    {
        // Keep a dragged icon visible while it crosses the scroll viewport and window edge.
        foreach (var graphic in GetComponentsInChildren<MaskableGraphic>(true))
            graphic.maskable = !dragging;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!m_Dragging || m_Extracted || !DesktopWindow.TryGetPointerPosition(m_Workspace, eventData, out var pointerPosition))
            return;

        // Tracked rays start a potential drag on press, even for an ordinary click.
        if ((pointerPosition - m_PressPosition).sqrMagnitude > 12f * 12f)
            m_MovedSincePress = true;
        var window = GetComponentInParent<DesktopWindow>();
        var worldPointer = m_Workspace.TransformPoint(pointerPosition);
        var localPointer = window != null ? window.transform.InverseTransformPoint(worldPointer) : Vector3.zero;
        if (window != null)
        {
            var bounds = ((RectTransform)window.transform).rect;
            m_Controller?.ShowDragHint(true, localPointer.x < bounds.xMin + 60f || localPointer.x > bounds.xMax - 60f ||
                localPointer.y < bounds.yMin + 60f || localPointer.y > bounds.yMax - 60f);
        }
        if (window != null && !((RectTransform)window.transform).rect.Contains(window.transform.InverseTransformPoint(worldPointer)))
        {
            var module = eventData.currentInputModule as XRUIInputModule;
            var hand = (eventData as TrackedDeviceEventData)?.interactor as XRBaseInteractor
                ?? module?.GetInteractor(eventData.pointerId) as XRBaseInteractor;
            var controller = GetComponentInParent<FolderDesktopController>();
            if (controller != null)
                m_Extracted = controller.TryExtractFile(m_File, hand, worldPointer);
            if (m_Extracted)
            {
                gameObject.SetActive(false);
                return;
            }
        }
        m_Rect.anchoredPosition = pointerPosition + m_PointerOffset;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!m_Dragging)
            return;
        m_Dragging = false;
        ClearDragVisuals();
        UpdateHighlight();
        m_DragInteractor = null;
        m_InputModule = null;
        m_TrackedDrag = null;
        if (!m_Extracted)
        {
            var position = m_Rect.anchoredPosition;
            m_Rect.anchoredPosition = new Vector2(
                Mathf.Clamp(position.x, 0f, Mathf.Max(0f, m_Workspace.rect.width - m_Rect.rect.width)),
                Mathf.Clamp(position.y, Mathf.Min(0f, -m_Workspace.rect.height + m_Rect.rect.height), 0f));
            m_PositionChanged?.Invoke(m_File, m_Rect.anchoredPosition);
        }
    }

}
