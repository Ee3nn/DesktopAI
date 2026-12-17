using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

[ExecuteAlways]
[RequireComponent(typeof(AdaptivePlaneBoundary))]
public sealed class DesktopWallStatus : MonoBehaviour
{
    const float Width = 1600f;
    // The projection sits in front of the rack. Keep the text and moving arrow clear of its side rails.
    const float Margin = 128f;
    const float ArrowGutter = 72f;
    const float ObjectiveWidth = Width - 2f * Margin - ArrowGutter;
    const float PathWidth = Width - 2f * Margin - 132f;
    Canvas m_Canvas;
    RectTransform m_Panel;
    Text m_Path;
    RectTransform m_PathDivider;
    DesktopGameHud m_Hud;
    FolderSceneNavigator m_Navigator;
    MeshFilter m_Floor;
    float m_EyeHeight = -1f;
    string m_DisplayedPath;
    bool m_ReportedMissingHud;
    RectTransform m_Objectives;
    Text m_CompletedOrder;
    float m_OrderFadeAt;
    readonly List<(Text label, Image index)> m_ObjectiveLabels = new();
    readonly List<RectTransform> m_StageArrows = new();
    int m_ActiveArrows;
    int m_DisplayedObjectiveVersion = -1;
    string m_DisplayedObjectives;

    internal RectTransform display => m_Panel;

    internal void ShowCompletedOrder(string prompt)
    {
        if (m_CompletedOrder == null)
        {
            var rect = DesktopUiStyle.Rect(m_Objectives, "Completed Tutorial Order", Vector2.up, Vector2.up,
                Vector2.zero, new Vector2(ObjectiveWidth, 0f));
            m_CompletedOrder = DesktopWindow.Label(rect, 26, TextAnchor.UpperLeft);
            m_CompletedOrder.material = m_Path.material;
        }
        m_CompletedOrder.text = "DONE   /   " + prompt;
        m_CompletedOrder.gameObject.SetActive(true);
        m_CompletedOrder.rectTransform.sizeDelta = new Vector2(ObjectiveWidth, m_CompletedOrder.preferredHeight + 6f);
        m_OrderFadeAt = Time.unscaledTime + DesktopGameHud.CaptionHold;
    }

    void OnEnable()
    {
        m_Floor = GetComponent<MeshFilter>();
        EnsureDisplay();
    }

    void LateUpdate()
    {
        if (m_Canvas == null)
            EnsureDisplay();
        if (m_Canvas == null || m_Floor.sharedMesh == null)
            return;
        if (m_Hud == null)
            m_Hud = FindFirstObjectByType<DesktopGameHud>();
        if (m_Hud == null)
        {
            m_Canvas.enabled = false;
            if (Application.isPlaying && !m_ReportedMissingHud)
            {
                Debug.LogWarning("Wall status requires a DesktopGameHud for its objectives.", this);
                m_ReportedMissingHud = true;
            }
            return;
        }
        if (m_Navigator == null)
            m_Navigator = m_Hud.GetComponent<FolderSceneNavigator>();
        var path = m_Navigator != null ? m_Navigator.currentPath : "Desktop";
        if (m_DisplayedPath != path)
        {
            m_DisplayedPath = path;
            m_Path.text = DesktopUiStyle.FormatPath(path);
            RefreshObjectives();
        }
        if (m_DisplayedObjectiveVersion != m_Hud.objectiveVersion || m_DisplayedObjectives != m_Hud.objectives)
            RefreshObjectives();
        if (m_CompletedOrder != null && m_CompletedOrder.gameObject.activeSelf)
        {
            var color = DesktopUiStyle.HoloDim;
            color.a = 0.62f * DesktopGameHud.CaptionOpacity(m_OrderFadeAt);
            m_CompletedOrder.color = color;
            if (color.a <= 0f)
                m_CompletedOrder.gameObject.SetActive(false);
        }
        var arrowX = -24f + 11f * Mathf.Sin(Time.unscaledTime * 5f);
        for (var i = 0; i < m_ActiveArrows; i++)
        {
            var arrow = m_StageArrows[i];
            arrow.anchoredPosition = new Vector2(arrowX, arrow.anchoredPosition.y);
        }
        var camera = Camera.main;
        m_Canvas.worldCamera = camera;
        PositionDisplay(camera);
        m_Canvas.enabled = true;
        m_Canvas.gameObject.SetActive(true);
    }

    void RefreshObjectives()
    {
        m_DisplayedObjectiveVersion = m_Hud.objectiveVersion;
        m_DisplayedObjectives = m_Hud.objectives;
        var entries = m_Hud.objectiveEntries;
        var count = m_Hud.usesObjectiveEntries ? entries.Count :
            (string.IsNullOrWhiteSpace(m_Hud.objectives) ? 0 : 1);
        m_Panel.Find("Objectives Title").gameObject.SetActive(count > 0);
        m_ActiveArrows = 0;
        var height = 0f;
        for (var i = 0; i < count; i++)
        {
            if (i == m_ObjectiveLabels.Count)
            {
                var rect = DesktopUiStyle.Rect(m_Objectives, "Objective " + i, new Vector2(0f, 1f),
                    new Vector2(0f, 1f), Vector2.zero, new Vector2(ObjectiveWidth, 80f));
                var label = DesktopWindow.Label(rect, 32);
                var index = DesktopUiStyle.Hairline(m_Objectives, "Index " + i, new Vector2(0f, 1f),
                    new Vector2(0f, 1f), Vector2.zero, new Vector2(5f, 30f),
                    m_Hud.isTutorial ? DesktopUiStyle.GuideAmber : DesktopUiStyle.Accent);
                var strike = DesktopUiStyle.Rect(rect, "Strike", new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f), Vector2.zero, new Vector2(rect.sizeDelta.x, 3f));
                DesktopUiStyle.Card(strike, new Color(0.78f, 0.91f, 1f, 0.65f));
                m_ObjectiveLabels.Add((label, index));
            }
            var (text, marker) = m_ObjectiveLabels[i];
            var completed = entries.Count > 0 && entries[i].completed;
            var directions = entries.Count > 0 && !completed ? entries[i].directions : null;
            text.gameObject.SetActive(true);
            text.fontSize = completed ? 26 : m_Hud.hasTutorialWaypoint ? 40 : 32;
            text.text = entries.Count > 0 ? entries[i].text : m_Hud.objectives;
            if (!string.IsNullOrWhiteSpace(directions))
                text.text += "\n" + directions;
            text.color = completed ? new Color(0.77f, 0.90f, 1f, 0.44f) : Color.white;
            var rowHeight = Mathf.Max(40f, text.preferredHeight + 6f);
            text.rectTransform.sizeDelta = new Vector2(ObjectiveWidth, rowHeight);
            text.rectTransform.anchoredPosition = new Vector2(0f, -height);
            if (!m_Hud.isTutorial && !string.IsNullOrWhiteSpace(directions))
                PlaceStageArrows(text, directions);
            marker.rectTransform.anchoredPosition = new Vector2(-17f, -height - 7f);
            marker.gameObject.SetActive(!completed);
            var line = (RectTransform)text.transform.Find("Strike");
            line.gameObject.SetActive(completed);
            if (completed)
                line.sizeDelta = new Vector2(Mathf.Min(text.preferredWidth, text.rectTransform.rect.width), 3f);
            height += rowHeight + 12f;
        }
        for (var i = m_ActiveArrows; i < m_StageArrows.Count; i++)
            m_StageArrows[i].gameObject.SetActive(false);
        for (var i = count; i < m_ObjectiveLabels.Count; i++)
        {
            m_ObjectiveLabels[i].label.gameObject.SetActive(false);
            m_ObjectiveLabels[i].index.gameObject.SetActive(false);
        }
        if (m_CompletedOrder != null && m_CompletedOrder.gameObject.activeSelf)
        {
            height += 8f;
            m_CompletedOrder.rectTransform.anchoredPosition = Vector2.down * height;
            height += m_CompletedOrder.rectTransform.rect.height;
        }
        var pathHeight = Mathf.Max(44f, m_Path.preferredHeight + 8f);
        m_Path.rectTransform.sizeDelta = new Vector2(PathWidth, pathHeight);
        m_PathDivider.anchoredPosition = new Vector2(Margin, pathHeight + 28f);
        m_Panel.sizeDelta = new Vector2(Width, Mathf.Max(464f, height + pathHeight + 136f));
        DesktopUiStyle.ApplyHudOverlay(m_Canvas);
    }

    void PlaceStageArrows(Text label, string directions)
    {
        // Use rendered line positions: both long objectives and nested paths can wrap.
        var layout = label.cachedTextGenerator;
        layout.Populate(label.text, label.GetGenerationSettings(label.rectTransform.rect.size));
        var start = label.text.Length - directions.Length;
        foreach (var step in DesktopOrderRules.Steps(directions))
        {
            var arrived = string.Equals(m_DisplayedPath, step.path, System.StringComparison.OrdinalIgnoreCase);
            if (arrived && step.action == null)
                continue;
            var index = start + (arrived ? step.actionStart : step.travelStart);
            foreach (var line in layout.lines)
            {
                if (line.startCharIdx != index)
                    continue;
                if (m_ActiveArrows == m_StageArrows.Count)
                    m_StageArrows.Add(CreateStageArrow(m_ActiveArrows));
                var arrow = m_StageArrows[m_ActiveArrows++];
                var y = (line.topY - line.height * 0.5f) / label.pixelsPerUnit;
                arrow.anchoredPosition = label.rectTransform.anchoredPosition + Vector2.up * y;
                arrow.gameObject.SetActive(true);
                break;
            }
        }
    }

    RectTransform CreateStageArrow(int index)
    {
        var tip = new Vector2(1f, 0.5f);
        var arrow = DesktopUiStyle.Rect(m_Objectives, "Stage Arrow " + index, Vector2.up, tip,
            Vector2.zero, new Vector2(38f, 32f));
        DesktopUiStyle.Hairline(arrow, "Shaft", tip, tip, Vector2.left * 3f, new Vector2(35f, 6f), DesktopUiStyle.Accent);
        for (var side = -1; side <= 1; side += 2)
        {
            var arm = DesktopUiStyle.Hairline(arrow, "Head " + side, tip, tip, Vector2.left * 2f,
                new Vector2(20f, 6f), DesktopUiStyle.Accent);
            arm.rectTransform.localRotation = Quaternion.Euler(0f, 0f, side * 42f);
        }
        return arrow;
    }

    void PositionDisplay(Camera camera)
    {
        var bounds = m_Floor.sharedMesh.bounds;
        var floorTop = transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
        if (m_EyeHeight < 0f && camera != null)
            m_EyeHeight = Mathf.Max(1.7f, Vector3.Dot(camera.transform.position - floorTop, transform.up));
        var scale = transform.lossyScale;
        var position = transform.TransformPoint(new Vector3(bounds.min.x, bounds.max.y, bounds.center.z)) +
            transform.right * 0.05f + transform.up * (Mathf.Max(1.7f, m_EyeHeight) + 0.35f);
        m_Panel.SetPositionAndRotation(position, Quaternion.LookRotation(-transform.right, transform.up));
        // Long order lists must stay below the USB bank, even in a small folder room.
        var displayScale = Mathf.Min(0.0032f, 1.92f / m_Panel.rect.height);
        displayScale = Mathf.Min(displayScale, Mathf.Max(0.1f, bounds.size.z * Mathf.Abs(scale.z) - 0.6f) / Width);
        m_Panel.localScale = Vector3.one;
        var inherited = m_Panel.lossyScale;
        m_Panel.localScale = new Vector3(
            displayScale / Mathf.Max(Mathf.Abs(inherited.x), 0.0001f),
            displayScale / Mathf.Max(Mathf.Abs(inherited.y), 0.0001f),
            displayScale / Mathf.Max(Mathf.Abs(inherited.z), 0.0001f));
    }

    void EnsureDisplay()
    {
        if (m_Canvas != null)
            return;
        var wall = transform.Find("Boundary West");
        if (wall == null)
            return;
        m_Panel = DesktopUiStyle.Rect(wall, "Wall Status Canvas", Vector2.one * 0.5f,
            new Vector2(0.5f, 0f), Vector2.zero, new Vector2(Width, 320f));
        m_Panel.gameObject.hideFlags = HideFlags.DontSave;
        if (!m_Panel.TryGetComponent(out m_Canvas))
            m_Canvas = m_Panel.gameObject.AddComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        m_Canvas.enabled = false;
        m_Canvas.sortingOrder = 150;
        m_PathDivider = DesktopUiStyle.Hairline(m_Panel, "Path Divider", Vector2.zero, Vector2.zero,
            Vector2.zero, new Vector2(Width - 2f * Margin, 2f), DesktopUiStyle.HoloHairline).rectTransform;
        var location = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Path Label",
            Vector2.zero, Vector2.zero, new Vector2(Margin, 16f), new Vector2(110f, 44f)),
            28, DesktopUiStyle.HoloCyan, TextAnchor.LowerLeft);
        location.text = "PATH";
        m_Path = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Current Path",
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-Margin, 16f),
            new Vector2(PathWidth, 44f)), 36, Color.white, TextAnchor.LowerRight);
        var objectivesTitle = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Objectives Title",
            Vector2.up, Vector2.up, new Vector2(Margin, -14f), new Vector2(560f, 56f)), 36, DesktopUiStyle.HoloCyan);
        objectivesTitle.text = "OBJECTIVES";
        m_Objectives = DesktopUiStyle.Rect(m_Panel, "Objectives", Vector2.up, Vector2.up,
            new Vector2(Margin + ArrowGutter, -88f), new Vector2(ObjectiveWidth, 0f));
        DesktopUiStyle.ApplyHudOverlay(m_Canvas);
        m_DisplayedPath = null;
        m_DisplayedObjectiveVersion = -1;
    }

    void OnDisable()
    {
        if (m_Canvas == null)
            return;
        m_Canvas.gameObject.SetActive(false);
        m_Canvas.transform.SetParent(null, false);
        if (Application.isPlaying)
            Destroy(m_Canvas.gameObject);
        else
            DestroyImmediate(m_Canvas.gameObject);
        m_Canvas = null;
        m_ObjectiveLabels.Clear();
        m_StageArrows.Clear();
        m_ActiveArrows = 0;
    }
}
