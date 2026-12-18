using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DefaultExecutionOrder(100)]
public sealed class DesktopInteractionOutline : MonoBehaviour
{
    XRBaseInteractable m_Interactable;
    DesktopFileItem m_File;
    FolderDropTarget m_Folder;
    Renderer[] m_Renderers;
    Canvas m_Canvas;
    RectTransform m_Frame;
    readonly Image[] m_Edges = new Image[4];
    int m_HoverFrame = -1;
    int m_PressedFrame = -1;
    float m_ClickUntil;
    bool m_TutorialHighlight;

    public bool isTutorialHighlighted => m_TutorialHighlight;
    internal RectTransform highlightedFrame => m_TutorialHighlight && m_Canvas != null && m_Canvas.enabled ? m_Frame : null;
    internal bool isPlayingClickFeedback => Time.unscaledTime < m_ClickUntil;

    void Awake()
    {
        m_Interactable = GetComponent<XRBaseInteractable>();
        m_File = GetComponent<DesktopFileItem>();
        m_Folder = GetComponent<FolderDropTarget>();
        m_Renderers = GetComponentsInChildren<Renderer>(true);
    }

    public void ShowPointer(bool pressed)
    {
        m_HoverFrame = Time.frameCount;
        if (pressed)
            m_PressedFrame = Time.frameCount;
    }

    public void ShowClick()
    {
        m_ClickUntil = Time.unscaledTime + 0.25f;
        DesktopAudio.current?.Click();
    }

    public void SetTutorialHighlight(bool highlighted)
    {
        m_TutorialHighlight = highlighted;
        if (highlighted && (m_Renderers == null || m_Renderers.Length == 0))
            m_Renderers = GetComponentsInChildren<Renderer>(true);
    }

    void OnDisable()
    {
        if (m_Canvas != null)
            m_Canvas.enabled = false;
        m_HoverFrame = m_PressedFrame = -1;
        m_ClickUntil = 0f;
    }

    void LateUpdate()
    {
        var active = (m_Interactable != null && m_Interactable.isSelected) ||
            m_PressedFrame == Time.frameCount || Time.unscaledTime < m_ClickUntil;
        var hovered = m_HoverFrame == Time.frameCount ||
            (m_Interactable != null && m_Interactable.isHovered);
        var tutorial = m_TutorialHighlight;
        var camera = Camera.main;
        if ((!active && !hovered && !tutorial) || camera == null || (m_File != null && m_File.isBeingStored) ||
            !TryGetBounds(out var bounds))
        {
            if (m_Canvas != null)
                m_Canvas.enabled = false;
            return;
        }

        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        var depth = float.PositiveInfinity;
        for (var i = 0; i < 8; i++)
        {
            var corner = bounds.center + Vector3.Scale(bounds.extents,
                new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            var point = camera.transform.InverseTransformPoint(corner);
            if (point.z <= camera.nearClipPlane + 0.02f)
            {
                if (m_Canvas != null)
                    m_Canvas.enabled = false;
                return;
            }
            depth = Mathf.Min(depth, point.z);
            var projected = new Vector2(point.x, point.y) / point.z;
            min = Vector2.Min(min, projected);
            max = Vector2.Max(max, projected);
        }

        EnsureFrame();
        depth -= 0.01f;
        var pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
        var thickness = depth * (active ? 0.004f : tutorial ? Mathf.Lerp(0.0025f, 0.004f, pulse) : 0.0025f);
        var center = (min + max) * (depth * 0.5f);
        m_Frame.SetPositionAndRotation(camera.transform.TransformPoint(new Vector3(center.x, center.y, depth)),
            camera.transform.rotation);
        // The frame uses metre-sized geometry independently of the object's authored scale.
        m_Frame.localScale = Vector3.one;
        var inherited = m_Frame.lossyScale;
        m_Frame.localScale = new Vector3(1f / Mathf.Max(Mathf.Abs(inherited.x), 0.0001f),
            1f / Mathf.Max(Mathf.Abs(inherited.y), 0.0001f), 1f / Mathf.Max(Mathf.Abs(inherited.z), 0.0001f));
        var size = (max - min) * depth + Vector2.one * (thickness * 3f);
        m_Frame.sizeDelta = size;
        var edgeColor = tutorial ? DesktopUiStyle.GuideAmber :
            active ? DesktopUiStyle.ActiveBorder : DesktopUiStyle.HoverBorder;
        for (var i = 0; i < m_Edges.Length; i++)
        {
            m_Edges[i].color = edgeColor;
            m_Edges[i].rectTransform.sizeDelta = i < 2 ? new Vector2(size.x, thickness) : new Vector2(thickness, size.y);
        }
        m_Canvas.worldCamera = camera;
        m_Canvas.enabled = true;
    }

    bool TryGetBounds(out Bounds bounds)
    {
        bounds = default;
        var found = false;
        foreach (var renderer in m_Renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                (renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer))
                continue;
            var file = renderer.GetComponentInParent<DesktopFileItem>();
            var folder = renderer.GetComponentInParent<FolderDropTarget>();
            if (m_File != null)
            {
                if (file != m_File)
                    continue;
            }
            else if (m_Folder != null)
            {
                if (file != null || folder != m_Folder)
                    continue;
            }
            else if (file != null)
                continue;
            if (!found)
                bounds = renderer.bounds;
            else
                bounds.Encapsulate(renderer.bounds);
            found = true;
        }
        return found;
    }

    void EnsureFrame()
    {
        if (m_Canvas != null)
            return;
        var obj = new GameObject("Interaction Border", typeof(RectTransform), typeof(Canvas));
        obj.transform.SetParent(transform, false);
        m_Frame = (RectTransform)obj.transform;
        m_Canvas = obj.GetComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        var anchors = new[] { new Vector2(0.5f, 1f), new Vector2(0.5f, 0f),
            new Vector2(0f, 0.5f), new Vector2(1f, 0.5f) };
        for (var i = 0; i < m_Edges.Length; i++)
        {
            var rect = DesktopUiStyle.Rect(m_Frame, "Edge " + i, anchors[i], Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
            m_Edges[i] = rect.gameObject.AddComponent<Image>();
            m_Edges[i].raycastTarget = false;
        }
    }
}
