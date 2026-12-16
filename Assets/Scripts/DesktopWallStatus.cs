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
    DesktopGameHud m_Hud;
    FolderSceneNavigator m_Navigator;
    MeshFilter m_Floor;
    float m_EyeHeight = -1f;
    int m_DisplayedTokens = -1;
    string m_DisplayedPath;
    bool m_ReportedMissingHud;
    RectTransform m_Objectives;
    readonly List<Text> m_ObjectiveLabels = new();
    int m_DisplayedObjectiveVersion = -1;
    string m_DisplayedObjectives;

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
            m_Path.text = "Current Path:" + path;
            RefreshObjectives();
        }
        if (m_DisplayedObjectiveVersion != m_Hud.objectiveVersion || m_DisplayedObjectives != m_Hud.objectives)
            RefreshObjectives();
        if (m_DisplayedTokens != m_Hud.tokens)
        {
            m_DisplayedTokens = m_Hud.tokens;
            m_Fill.fillAmount = Mathf.Clamp01(m_Hud.tokens / (float)DesktopGameHud.TokenCapacity);
            m_Percentage.text = Mathf.RoundToInt(m_Fill.fillAmount * 100f) + "%";
            m_TokenCount.text = $"{m_Hud.tokens:N0}  /  {DesktopGameHud.TokenCapacity:N0}";
            m_TokenCount.color = DesktopUiStyle.TokenBarColor(m_Fill.fillAmount);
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
        // Until an order is issued the budget can use the full screen instead of just the header.
        m_TokenCount.rectTransform.sizeDelta = count > 0 ? new Vector2(590f, 60f) : new Vector2(Width - 388f, 290f);
        m_TokenCount.fontSize = count > 0 ? 36 : 92;
        m_TokenCount.alignment = count > 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
        var height = 0f;
        for (var i = 0; i < count; i++)
        {
            if (i == m_ObjectiveLabels.Count)
            {
                var rect = DesktopUiStyle.Rect(m_Objectives, "Objective " + i, new Vector2(0f, 1f),
                    new Vector2(0f, 1f), Vector2.zero, new Vector2(Width - 388f, 80f));
                var label = DesktopWindow.Label(rect, 32);
                var strike = DesktopUiStyle.Rect(rect, "Strike", new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f), Vector2.zero, new Vector2(rect.sizeDelta.x, 3f));
                DesktopUiStyle.Card(strike, new Color(1f, 1f, 1f, 0.6f));
                m_ObjectiveLabels.Add(label);
            }
            var text = m_ObjectiveLabels[i];
            var completed = entries.Count > 0 && entries[i].completed;
            text.gameObject.SetActive(true);
            text.text = entries.Count > 0 ? entries[i].text : m_Hud.objectives;
            if (entries.Count > 0 && !completed && !string.IsNullOrWhiteSpace(entries[i].directions))
                text.text += "\n" + entries[i].directions;
            text.color = new Color(1f, 1f, 1f, completed ? 0.38f : 0.95f);
            var rowHeight = Mathf.Max(44f, text.preferredHeight + 8f);
            text.rectTransform.sizeDelta = new Vector2(Width - 388f, rowHeight);
            text.rectTransform.anchoredPosition = new Vector2(0f, -height);
            text.transform.Find("Strike").gameObject.SetActive(completed);
            height += rowHeight + 16f;
        }
        for (var i = count; i < m_ObjectiveLabels.Count; i++)
            m_ObjectiveLabels[i].gameObject.SetActive(false);
        var pathHeight = Mathf.Max(44f, m_Path.preferredHeight + 8f);
        m_Path.rectTransform.sizeDelta = new Vector2(Width - 388f, pathHeight);
        m_Panel.sizeDelta = new Vector2(Width, Mathf.Max(380f, height + pathHeight + 108f));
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
        var displayScale = Mathf.Min(0.003f, Mathf.Max(0.1f, bounds.size.z * Mathf.Abs(scale.z) - 0.6f) / Width);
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
        DesktopUiStyle.Card(background, DesktopUiStyle.StatusPanel);
        DesktopUiStyle.RoundedBorder(background, DesktopUiStyle.StatusBorder);
        var bezel = DesktopUiStyle.Rect(background, "Display Bezel", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        DesktopWindow.Stretch(bezel, Vector2.one * -18f, Vector2.one * -18f);
        DesktopUiStyle.Frame(bezel, DesktopUiStyle.HoloHairline, 4f);
        DesktopUiStyle.CornerBrackets(bezel, DesktopUiStyle.HoloCyan, 52f, 7f);
        var columnDivider = DesktopUiStyle.Hairline(background, "Column Divider", new Vector2(0f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(336f, 0f), new Vector2(1.8f, 0f), DesktopUiStyle.HoloHairline).rectTransform;
        columnDivider.anchorMin = new Vector2(0f, 0f);
        columnDivider.anchorMax = new Vector2(0f, 1f);
        columnDivider.offsetMin = new Vector2(335f, 22f);
        columnDivider.offsetMax = new Vector2(337f, -22f);
        var title = DesktopWindow.Label(DesktopUiStyle.Rect(m_Panel, "Tokens Left",
            new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(170f, -16f), new Vector2(290f, 44f)),
            28, TextAnchor.MiddleCenter);
        title.font = DesktopUiStyle.DisplayFont;
        title.text = "TOKENS LEFT";
        title.color = DesktopUiStyle.HoloCyan;
        var ring = DesktopUiStyle.Rect(m_Panel, "Token Ring", new Vector2(0f, 0.5f),
            Vector2.one * 0.5f, new Vector2(170f, -14f), new Vector2(220f, 220f));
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
        DesktopUiStyle.TextGlow(m_Percentage.rectTransform, 0.56f, 1f, Color.white);
        m_TokenCount = DesktopUiStyle.TelemetryLabel(DesktopUiStyle.Rect(m_Panel, "Token Count",
            Vector2.one, Vector2.one, new Vector2(-28f, -8f), Vector2.zero), 36,
            DesktopUiStyle.HoloCyan, TextAnchor.MiddleRight);
        DesktopUiStyle.TextGlow(m_TokenCount.rectTransform, 0.56f);
        m_Path = DesktopWindow.Label(DesktopUiStyle.Rect(m_Panel, "Current Path",
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 16f),
            new Vector2(Width - 388f, 44f)), 32, TextAnchor.LowerRight);
        m_Path.font = DesktopUiStyle.HeadingFont;
        m_Path.color = new Color(1f, 1f, 1f, 0.96f);
        DesktopUiStyle.TextShadow(m_Path.rectTransform);
        var objectivesTitle = DesktopWindow.Label(DesktopUiStyle.Rect(m_Panel, "Objectives Title",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(360f, -16f), new Vector2(1212f, 44f)), 32);
        objectivesTitle.font = DesktopUiStyle.DisplayFont;
        objectivesTitle.text = "OBJECTIVES";
        objectivesTitle.color = DesktopUiStyle.HoloCyan;
        objectivesTitle.fontStyle = FontStyle.Normal;
        m_Objectives = DesktopUiStyle.Rect(m_Panel, "Objectives", new Vector2(0f, 1f),
            new Vector2(0f, 1f), new Vector2(360f, -72f), new Vector2(1212f, 0f));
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
