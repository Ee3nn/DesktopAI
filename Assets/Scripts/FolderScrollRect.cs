using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public sealed class FolderScrollRect : ScrollRect
{
    bool m_TrackedDragging;
    Vector2 m_PointerStart;
    Vector2 m_ContentStart;
    XRUIInputModule m_InputModule;
    IUIInteractor m_Interactor;
    TrackedDeviceEventData m_Pointer;

    public override void OnInitializePotentialDrag(PointerEventData eventData)
    {
        base.OnInitializePotentialDrag(eventData);
        if (eventData is not TrackedDeviceEventData tracked || tracked.interactor == null)
            return;
        m_InputModule = eventData.currentInputModule as XRUIInputModule;
        m_Interactor = tracked.interactor;
        m_Pointer = new TrackedDeviceEventData(EventSystem.current)
        {
            pointerId = eventData.pointerId,
            rayPoints = tracked.rayPoints
        };
        OnBeginDrag(m_Pointer);
    }

    public override void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData is not TrackedDeviceEventData)
        {
            base.OnBeginDrag(eventData);
            return;
        }
        if (m_TrackedDragging || !IsActive() || content == null ||
            !DesktopWindow.TryGetPointerPosition(viewport, eventData, out m_PointerStart))
            return;
        StopMovement();
        m_ContentStart = content.anchoredPosition;
        m_TrackedDragging = true;
    }

    public override void OnDrag(PointerEventData eventData)
    {
        if (eventData is not TrackedDeviceEventData)
        {
            base.OnDrag(eventData);
            return;
        }
        if (!m_TrackedDragging || !DesktopWindow.TryGetPointerPosition(viewport, eventData, out var pointer))
            return;
        var position = m_ContentStart;
        position.y = Mathf.Clamp(position.y + pointer.y - m_PointerStart.y,
            0f, Mathf.Max(0f, content.rect.height - viewport.rect.height));
        SetContentAnchoredPosition(position);
    }

    public override void OnEndDrag(PointerEventData eventData)
    {
        ClearTrackedDrag();
        base.OnEndDrag(eventData);
    }

    protected override void LateUpdate()
    {
        base.LateUpdate();
        if (!m_TrackedDragging || m_InputModule == null || m_Interactor == null)
            return;
        if (!m_InputModule.GetTrackedDeviceModel(m_Interactor, out var model) || !model.select)
        {
            OnEndDrag(m_Pointer);
            return;
        }
        m_Pointer.rayPoints = model.raycastPoints;
        OnDrag(m_Pointer);
    }

    protected override void OnDisable()
    {
        ClearTrackedDrag();
        base.OnDisable();
    }

    void ClearTrackedDrag()
    {
        m_TrackedDragging = false;
        m_InputModule = null;
        m_Interactor = null;
        m_Pointer = null;
    }
}
