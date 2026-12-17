using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

[ExecuteAlways]
[RequireComponent(typeof(AdaptivePlaneBoundary))]
public sealed class DesktopWallStatus : MonoBehaviour
{
    const float Width = 1600f;
    Canvas m_Canvas;
    RectTransform m_Panel;
    Text m_Percentage;
    Text m_TokenCount;
    Text m_Path;
    Text m_NavigationStatus;
    Image m_Fill;
    Image m_BudgetBar;
    RectTransform m_PathDivider;
    DesktopGameHud m_Hud;
    FolderSceneNavigator m_Navigator;
    MeshFilter m_Floor;
    float m_EyeHeight = -1f;
    int m_DisplayedTokens = -1;
    string m_DisplayedPath;
    bool m_ReportedMissingHud;
    RectTransform m_Objectives;
    Text m_CompletedOrder;
    float m_OrderFadeAt;
    readonly List<(Text label, Image index)> m_ObjectiveLabels = new();
    int m_DisplayedObjectiveVersion = -1;
    string m_DisplayedObjectives;

    internal RectTransform display => m_Panel;

    internal void ShowCompletedOrder(string prompt)
    {
        if (m_CompletedOrder == null)
        {
            var rect = DesktopUiStyle.Rect(m_Objectives, "Completed Tutorial Order", Vector2.up, Vector2.up,
                Vector2.zero, new Vector2(Width - 388f, 0f));
            m_CompletedOrder = DesktopWindow.Label(rect, 26, TextAnchor.UpperLeft);
            m_CompletedOrder.material = m_TokenCount.material;
        }
        m_CompletedOrder.text = "DONE   /   " + prompt;
        m_CompletedOrder.gameObject.SetActive(true);
        m_CompletedOrder.rectTransform.sizeDelta = new Vector2(Width - 388f, m_CompletedOrder.preferredHeight + 6f);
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
                Debug.LogWarning("Wall status requires a DesktopGameHud for its token budget.", this);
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
        if (m_DisplayedTokens != m_Hud.tokens)
        {
            m_DisplayedTokens = m_Hud.tokens;
            m_Fill.fillAmount = Mathf.Clamp01(m_Hud.tokens / (float)DesktopGameHud.TokenCapacity);
            m_BudgetBar.fillAmount = m_Fill.fillAmount;
            m_Percentage.text = Mathf.RoundToInt(m_Fill.fillAmount * 100f) + "%";
            m_TokenCount.text = $"{m_Hud.tokens:N0}  /  {DesktopGameHud.TokenCapacity:N0}";
            m_TokenCount.color = DesktopUiStyle.TokenBarColor(m_Fill.fillAmount);
            m_BudgetBar.color = m_TokenCount.color;
        }
        m_NavigationStatus.text = m_Navigator != null ? m_Navigator.navigationMessage : string.Empty;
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
        m_BudgetBar.transform.parent.gameObject.SetActive(count == 0);
        m_TokenCount.rectTransform.sizeDelta = count > 0 ? new Vector2(590f, 68f) : new Vector2(Width - 388f, 300f);
        m_TokenCount.fontSize = count > 0 ? 40 : 112;
        m_TokenCount.alignment = count > 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
        var height = 0f;
        for (var i = 0; i < count; i++)
        {
            if (i == m_ObjectiveLabels.Count)
            {
                var rect = DesktopUiStyle.Rect(m_Objectives, "Objective " + i, new Vector2(0f, 1f),
                    new Vector2(0f, 1f), Vector2.zero, new Vector2(Width - 388f, 80f));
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
            text.gameObject.SetActive(true);
            text.fontSize = completed ? 26 : m_Hud.hasTutorialWaypoint ? 40 : 32;
            text.text = entries.Count > 0 ? entries[i].text : m_Hud.objectives;
            if (entries.Count > 0 && !completed && !string.IsNullOrWhiteSpace(entries[i].directions))
                text.text += "\n" + entries[i].directions;
            text.color = completed ? new Color(0.77f, 0.90f, 1f, 0.44f) : Color.white;
            var rowHeight = Mathf.Max(40f, text.preferredHeight + 6f);
            text.rectTransform.sizeDelta = new Vector2(Width - 388f, rowHeight);
            text.rectTransform.anchoredPosition = new Vector2(0f, -height);
            marker.rectTransform.anchoredPosition = new Vector2(-17f, -height - 7f);
            marker.gameObject.SetActive(!completed);
            var line = (RectTransform)text.transform.Find("Strike");
            line.gameObject.SetActive(completed);
            if (completed)
                line.sizeDelta = new Vector2(Mathf.Min(text.preferredWidth, text.rectTransform.rect.width), 3f);
            height += rowHeight + 12f;
        }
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
        m_Path.rectTransform.sizeDelta = new Vector2(Width - 520f, pathHeight);
        m_PathDivider.anchoredPosition = new Vector2(360f, pathHeight + 28f);
        m_Panel.sizeDelta = new Vector2(Width, Mathf.Max(464f, height + pathHeight + 136f));
        DesktopUiStyle.ApplyHudOverlay(m_Canvas);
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
        var background = DesktopUiStyle.Rect(m_Panel, "Background", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        DesktopWindow.Stretch(background, Vector2.zero, Vector2.zero);
        var columnDivider = DesktopUiStyle.Hairline(background, "Column Divider", new Vector2(0f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(336f, 0f), new Vector2(1.8f, 0f), DesktopUiStyle.HoloHairline).rectTransform;
        columnDivider.anchorMin = new Vector2(0f, 0f);
        columnDivider.anchorMax = new Vector2(0f, 1f);
        columnDivider.offsetMin = new Vector2(335f, 22f);
        columnDivider.offsetMax = new Vector2(337f, -22f);
        var title = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Tokens Left",
            new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(168f, -26f), new Vector2(290f, 56f)),
            32, DesktopUiStyle.HoloCyan, TextAnchor.MiddleCenter);
        title.text = "TOKENS LEFT";
        var ring = DesktopUiStyle.Rect(m_Panel, "Token Ring", new Vector2(0f, 0.5f),
            Vector2.one * 0.5f, new Vector2(168f, 0f), new Vector2(244f, 244f));
        DesktopUiStyle.Ring(ring, new Color(0.52f, 0.90f, 1f, 0.16f));
        m_Fill = DesktopUiStyle.Ring(DesktopUiStyle.Rect(ring, "Fill", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, ring.sizeDelta), new Color(0.32f, 0.90f, 0.96f, 0.85f));
        m_Fill.type = Image.Type.Filled;
        m_Fill.fillMethod = Image.FillMethod.Radial360;
        m_Fill.fillOrigin = (int)Image.Origin360.Top;
        m_Fill.fillClockwise = true;
        m_Percentage = DesktopWindow.Label(DesktopUiStyle.Rect(ring, "Percentage", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, new Vector2(180f, 82f)), 58, TextAnchor.MiddleCenter);
        m_Percentage.font = DesktopUiStyle.DisplayFont;
        m_Percentage.color = new Color(1f, 1f, 1f, 0.96f);
        m_TokenCount = DesktopUiStyle.TelemetryLabel(DesktopUiStyle.Rect(m_Panel, "Token Count",
            Vector2.one, Vector2.one, new Vector2(-28f, -8f), Vector2.zero), 36,
            DesktopUiStyle.HoloCyan, TextAnchor.MiddleRight);
        var track = DesktopUiStyle.Rect(m_Panel, "Budget Track", Vector2.up, Vector2.up,
            new Vector2(452f, -260f), new Vector2(1028f, 18f));
        m_BudgetBar = DesktopUiStyle.TokenBar(track, 20);
        m_PathDivider = DesktopUiStyle.Hairline(m_Panel, "Path Divider", Vector2.zero, Vector2.zero,
            Vector2.zero, new Vector2(Width - 388f, 2f), DesktopUiStyle.HoloHairline).rectTransform;
        var location = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Path Label",
            Vector2.zero, Vector2.zero, new Vector2(360f, 16f), new Vector2(110f, 44f)),
            28, DesktopUiStyle.HoloCyan, TextAnchor.LowerLeft);
        location.text = "PATH";
        m_Path = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Current Path",
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 16f),
            new Vector2(Width - 520f, 44f)), 36, Color.white, TextAnchor.LowerRight);
        var objectivesTitle = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Panel, "Objectives Title",
            Vector2.up, Vector2.up, new Vector2(360f, -14f), new Vector2(560f, 56f)), 36, DesktopUiStyle.HoloCyan);
        objectivesTitle.text = "OBJECTIVES";
        m_Objectives = DesktopUiStyle.Rect(m_Panel, "Objectives", new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(360f, -88f), new Vector2(1212f, 0f));
        m_NavigationStatus = DesktopWindow.Label(DesktopUiStyle.Rect(m_Panel, "Navigation Status",
            Vector2.zero, Vector2.zero, new Vector2(24f, 12f), new Vector2(300f, 60f)), 24);
        m_NavigationStatus.font = DesktopUiStyle.TelemetryFont;
        m_NavigationStatus.color = DesktopUiStyle.HoloDim;
        DesktopUiStyle.ApplyHudOverlay(m_Canvas);
        m_DisplayedTokens = -1;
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
    }
}
