using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class DesktopVisorHud : MonoBehaviour
{
    public const string VisorCanvasName = "Agent Visor HUD Canvas";

    const float VisorDistance = 0.92f;
    const float VisorScale = 0.00064f;
    const float CanvasWidth = 1360f;
    const float CanvasHeight = 900f;
    const float CompassWidth = 960f;
    const float CompassSpanDegrees = 150f;
    const float TokenBarWidth = 432f;
    const float BottomNormalY = 0f;
    const float BottomDialogueY = -194f;
    const float BottomWindowY = -268f;
    const float TargetResolveInterval = 0.18f;

    static readonly string[] CompassLabels = { "N", "30", "60", "E", "120", "150", "S", "210", "240", "W", "300", "330" };

    DesktopGameHud m_Hud;
    FolderSceneNavigator m_Navigator;
    FolderDesktopController m_Desktop;
    Canvas m_Canvas;
    RectTransform m_Root;
    RectTransform m_TopBar;
    RectTransform m_BottomBar;

    Text[] m_CompassTexts = new Text[12];
    Image[] m_CompassTicks = new Image[24];
    RectTransform m_WaypointPip;
    Image m_WaypointPipDiamond;
    Text m_WaypointPipDistance;
    Text m_WaypointLeftChevron;
    Text m_WaypointRightChevron;

    Text m_CurrentPathText;

    Text m_TokenPercentText;
    Text m_TokenCountText;
    Text m_TokenStatusText;
    Image m_TokenDot;
    Image m_TokenFill;
    RectTransform m_TokenTip;

    Image m_WaypointHeaderDiamond;
    Text m_WaypointHeaderText;
    Text m_WaypointMetaText;
    Text m_WaypointPathText;
    Text m_WaypointActionText;

    int m_DisplayedTokens = -1;
    string m_DisplayedRawPath;
    int m_DisplayedObjectiveVersion = -1;
    string m_DisplayedObjectives;
    string m_ResolvedTargetPath = string.Empty;
    string m_ResolvedAction = string.Empty;
    int m_ExtraOrderCount;
    bool m_AllCompleted;
    bool m_NeedsExitPad;
    Transform m_ResolvedTarget;
    float m_NextResolveTime;
    float m_CurrentBottomY = BottomNormalY;

    public Canvas canvas => m_Canvas;
    public string displayedCurrentPath => m_CurrentPathText != null ? m_CurrentPathText.text : string.Empty;
    public string displayedWaypointPath => m_WaypointPathText != null ? m_WaypointPathText.text : string.Empty;
    public string displayedWaypointAction => m_WaypointActionText != null ? m_WaypointActionText.text : string.Empty;
    public float tokenBarFill => m_TokenFill != null ? m_TokenFill.fillAmount : 0f;
    public string displayedTokenPercent => m_TokenPercentText != null ? m_TokenPercentText.text : string.Empty;
    public Transform resolvedWaypointTarget => m_ResolvedTarget;
    public bool hasWaypointTarget => m_ResolvedTarget != null && m_ResolvedTarget.gameObject.activeInHierarchy;

    internal void Bind(DesktopGameHud hud)
    {
        m_Hud = hud;
        m_Navigator = hud != null ? hud.GetComponent<FolderSceneNavigator>() : null;
        m_Desktop = hud != null ? hud.GetComponent<FolderDesktopController>() : null;
    }

    void OnEnable()
    {
        if (m_Hud == null)
            m_Hud = GetComponent<DesktopGameHud>();
        if (m_Hud != null)
            Bind(m_Hud);
        EnsureCanvas(Camera.main);
    }

    void OnDisable()
    {
        DestroyCanvas();
    }

    void OnDestroy()
    {
        DestroyCanvas();
    }

    internal void Refresh(Camera camera, bool dialogueVisible)
    {
        if (camera == null || m_Hud == null)
            return;
        if (ShouldHideForTransition())
        {
            if (m_Canvas != null)
            {
                m_Canvas.enabled = false;
                m_Canvas.gameObject.SetActive(false);
            }
            return;
        }

        EnsureCanvas(camera);
        if (m_Canvas == null)
            return;

        if (m_Navigator == null)
            m_Navigator = m_Hud.GetComponent<FolderSceneNavigator>();
        if (m_Desktop == null)
            m_Desktop = m_Hud.GetComponent<FolderDesktopController>();

        PositionVisor(camera, dialogueVisible);
        UpdateTokens();
        UpdateCurrentPath();
        UpdateWaypointData();
        UpdateCompass(camera);

        m_Canvas.enabled = true;
        m_Canvas.gameObject.SetActive(true);
    }

    bool ShouldHideForTransition()
    {
        if (!LevelCompletionFlow.gameplayLocked)
            return false;
        if (TryGetComponent<LevelCompletionFlow>(out var flow) && flow.isShowing)
            return true;
        return false;
    }

    void PositionVisor(Camera camera, bool dialogueVisible)
    {
        if (m_Canvas.transform.parent != camera.transform)
            m_Canvas.transform.SetParent(camera.transform, false);
        m_Canvas.worldCamera = camera;
        m_Root.localPosition = new Vector3(0f, 0f, VisorDistance);
        m_Root.localRotation = Quaternion.identity;
        m_Root.localScale = Vector3.one * VisorScale;

        var windowOpen = m_Desktop != null && m_Desktop.isOpen;
        var duckBottom = dialogueVisible || windowOpen;
        var targetBottomY = windowOpen ? BottomWindowY : dialogueVisible ? BottomDialogueY : BottomNormalY;
        if (!Application.isPlaying || (duckBottom && m_CurrentBottomY > targetBottomY + 1f))
            m_CurrentBottomY = targetBottomY;
        else
            m_CurrentBottomY = Mathf.Lerp(m_CurrentBottomY, targetBottomY,
                1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        if (Mathf.Abs(m_CurrentBottomY - targetBottomY) < 0.5f)
            m_CurrentBottomY = targetBottomY;
        m_BottomBar.anchoredPosition = new Vector2(0f, m_CurrentBottomY);
    }

    void UpdateTokens()
    {
        var tokens = m_Hud.tokens;
        if (m_DisplayedTokens == tokens)
            return;
        m_DisplayedTokens = tokens;

        var fraction = Mathf.Clamp01(tokens / (float)DesktopGameHud.TokenCapacity);
        var percent = Mathf.RoundToInt(fraction * 100f);
        var barColor = DesktopUiStyle.TokenBarColor(fraction);

        m_TokenFill.fillAmount = fraction;
        m_TokenFill.color = barColor;
        m_TokenDot.color = barColor;
        m_TokenPercentText.text = percent + "%";
        m_TokenPercentText.color = fraction <= 0.25f
            ? DesktopUiStyle.Alert
            : fraction <= 0.5f
                ? DesktopUiStyle.Gold
                : Color.white;
        m_TokenCountText.text = $"{tokens:N0}  /  {DesktopGameHud.TokenCapacity:N0}";
        m_TokenStatusText.text = fraction <= 0.25f
            ? "CRITICAL"
            : fraction <= 0.5f
                ? "CAUTION"
                : "NOMINAL";
        m_TokenStatusText.color = barColor;

        var tipVisible = fraction > 0.01f;
        m_TokenTip.gameObject.SetActive(tipVisible);
        if (tipVisible)
            m_TokenTip.anchoredPosition = new Vector2(TokenBarWidth * fraction, 0f);
    }

    void UpdateCurrentPath()
    {
        var rawPath = m_Navigator != null ? m_Navigator.currentPath : "Desktop";
        if (m_DisplayedRawPath == rawPath)
            return;
        m_DisplayedRawPath = rawPath;
        m_CurrentPathText.text = DesktopUiStyle.FormatPath(rawPath);
        m_NextResolveTime = 0f;
    }

    void UpdateWaypointData()
    {
        var versionChanged = m_DisplayedObjectiveVersion != m_Hud.objectiveVersion ||
            m_DisplayedObjectives != m_Hud.objectives;
        var dueForResolve = !Application.isPlaying || Time.unscaledTime >= m_NextResolveTime;
        if (!versionChanged && !dueForResolve)
            return;

        m_DisplayedObjectiveVersion = m_Hud.objectiveVersion;
        m_DisplayedObjectives = m_Hud.objectives;
        m_NextResolveTime = Time.unscaledTime + TargetResolveInterval;

        ExtractActiveObjective(out m_ResolvedTargetPath, out m_ResolvedAction,
            out m_ExtraOrderCount, out m_AllCompleted);
        ResolveTargetTransform();
        ApplyWaypointText();
    }

    void ExtractActiveObjective(out string targetPath, out string action, out int extraOrders, out bool allDone)
    {
        targetPath = string.Empty;
        action = string.Empty;
        extraOrders = 0;
        allDone = false;

        if (m_Hud.usesObjectiveEntries)
        {
            var entries = m_Hud.objectiveEntries;
            if (entries.Count == 0)
                return;

            var incompleteIndices = new List<int>();
            for (var i = 0; i < entries.Count; i++)
                if (!entries[i].completed)
                    incompleteIndices.Add(i);

            if (incompleteIndices.Count == 0)
            {
                allDone = true;
                return;
            }

            extraOrders = incompleteIndices.Count - 1;
            var chosenIndex = incompleteIndices[0];
            if (incompleteIndices.Count > 1 && Application.isPlaying)
            {
                var grabbedName = FindGrabbedFileName();
                if (!string.IsNullOrEmpty(grabbedName))
                {
                    foreach (var index in incompleteIndices)
                    {
                        var candidate = entries[index];
                        if ((!string.IsNullOrEmpty(candidate.directions) &&
                                candidate.directions.IndexOf(grabbedName, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (!string.IsNullOrEmpty(candidate.text) &&
                                candidate.text.IndexOf(grabbedName, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            chosenIndex = index;
                            break;
                        }
                    }
                }
            }

            var entry = entries[chosenIndex];
            ParseDirections(entry.text, entry.directions, out targetPath, out action);
            return;
        }

        if (!string.IsNullOrWhiteSpace(m_Hud.objectives))
        {
            targetPath = "Desktop";
            action = m_Hud.objectives.Trim();
        }
    }

    static void ParseDirections(string objectiveText, string directions, out string targetPath, out string action)
    {
        targetPath = string.Empty;
        action = string.Empty;

        if (!string.IsNullOrWhiteSpace(directions))
        {
            var lines = directions.Split('\n');
            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.Length == 0)
                    continue;
                if (line.StartsWith("Go to:", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(targetPath))
                        targetPath = line.Substring(6).Trim();
                }
                else if (line.StartsWith("Do:", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(action))
                        action = line.Substring(3).Trim();
                }
                else if (line.StartsWith("Finishing:", StringComparison.OrdinalIgnoreCase))
                {
                    var arrow = line.IndexOf("->", StringComparison.Ordinal);
                    if (arrow >= 0 && string.IsNullOrEmpty(targetPath))
                        targetPath = line.Substring(arrow + 2).Trim();
                    if (string.IsNullOrEmpty(action))
                        action = line;
                }
                else if (string.IsNullOrEmpty(action))
                {
                    action = line;
                }
            }
        }

        if (string.IsNullOrEmpty(targetPath))
            targetPath = string.IsNullOrWhiteSpace(objectiveText) ? string.Empty : objectiveText.Trim();
        if (string.IsNullOrEmpty(action))
            action = string.IsNullOrWhiteSpace(objectiveText) ? string.Empty : objectiveText.Trim();
    }

    void ResolveTargetTransform()
    {
        m_ResolvedTarget = null;
        m_NeedsExitPad = false;
        if (!Application.isPlaying)
            return;

        // Tutorial already tracks the exact 3D step target via TutorialWaypointArrow.
        var tutorialArrow = FindFirstObjectByType<TutorialWaypointArrow>(FindObjectsInactive.Exclude);
        if (tutorialArrow != null && tutorialArrow.currentTarget != null &&
            tutorialArrow.currentTarget.gameObject.activeInHierarchy)
        {
            m_ResolvedTarget = tutorialArrow.currentTarget;
            m_NeedsExitPad = m_ResolvedTarget.GetComponentInParent<FolderExitPad>() != null;
            return;
        }

        if (string.IsNullOrWhiteSpace(m_ResolvedTargetPath) || m_AllCompleted)
            return;

        var roomPath = ResolveRoomPath();
        var targetPath = NormalizePath(m_ResolvedTargetPath);
        if (string.IsNullOrEmpty(targetPath) ||
            string.Equals(targetPath, "your hand", StringComparison.OrdinalIgnoreCase))
            return;

        var activeScene = SceneManager.GetActiveScene();
        if (!string.Equals(targetPath, roomPath, StringComparison.OrdinalIgnoreCase))
        {
            var prefix = roomPath + "/";
            if (targetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var remainder = targetPath.Substring(prefix.Length);
                var slash = remainder.IndexOf('/');
                var nextSegment = slash >= 0 ? remainder.Substring(0, slash) : remainder;
                m_ResolvedTarget = FindRoomLandmark(activeScene, nextSegment);
                return;
            }

            if (m_Navigator != null && m_Navigator.currentRoomFolder != null)
            {
                var exitPad = FindInScene<FolderExitPad>(activeScene);
                if (exitPad != null)
                {
                    m_ResolvedTarget = exitPad.transform;
                    m_NeedsExitPad = true;
                    return;
                }
            }
        }

        // Player is already in the target room; lock onto the specific file, Trash Bin, or folder named in the action.
        if (!string.IsNullOrWhiteSpace(m_ResolvedAction))
        {
            var file = FindMentionedFile(activeScene, m_ResolvedAction);
            if (file != null)
            {
                m_ResolvedTarget = file.transform;
                return;
            }
            if (m_ResolvedAction.IndexOf("Trash Bin", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var bin = FindInScene<RecycleBin>(activeScene);
                if (bin != null)
                {
                    m_ResolvedTarget = bin.transform;
                    return;
                }
            }
            var folder = FindMentionedFolder(activeScene, m_ResolvedAction);
            if (folder != null)
                m_ResolvedTarget = folder.transform;
        }
    }

    string ResolveRoomPath()
    {
        var path = m_Navigator != null ? m_Navigator.currentPath : "Desktop";
        if (m_Desktop != null && m_Desktop.openFolder != null)
        {
            var suffix = "/" + m_Desktop.openFolder.folderName;
            if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                path = path.Substring(0, path.Length - suffix.Length);
        }
        return NormalizePath(path);
    }

    static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "Desktop";
        var parts = path.Split('/');
        var cleaned = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0)
                cleaned.Add(trimmed);
        }
        return cleaned.Count == 0 ? "Desktop" : string.Join("/", cleaned);
    }

    static string FindGrabbedFileName()
    {
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (file.isGrabbed)
                return file.fileName + "." + file.fileType;
        return null;
    }

    static Transform FindRoomLandmark(Scene scene, string segment)
    {
        if (string.Equals(segment, "Trash Bin", StringComparison.OrdinalIgnoreCase))
        {
            var bin = FindInScene<RecycleBin>(scene);
            return bin != null ? bin.transform : null;
        }
        foreach (var folder in FindObjectsByType<FolderDropTarget>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (folder.gameObject.scene != scene)
                continue;
            if (string.Equals(folder.folderName, segment, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(folder.name, segment, StringComparison.OrdinalIgnoreCase))
                return folder.transform;
        }
        return null;
    }

    static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (var candidate in FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == scene)
                return candidate;
        return null;
    }

    static DesktopFileItem FindMentionedFile(Scene scene, string action)
    {
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (file.gameObject.scene != scene || file.isGrabbed || file.isStored || file.isRecycled)
                continue;
            var fullName = file.fileName + "." + file.fileType;
            if (action.IndexOf(fullName, StringComparison.OrdinalIgnoreCase) >= 0)
                return file;
        }
        return null;
    }

    static FolderDropTarget FindMentionedFolder(Scene scene, string action)
    {
        FolderDropTarget best = null;
        var bestLength = 0;
        foreach (var folder in FindObjectsByType<FolderDropTarget>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (folder.gameObject.scene != scene || string.IsNullOrWhiteSpace(folder.folderName))
                continue;
            if (folder.folderName.Length > bestLength &&
                action.IndexOf(folder.folderName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                best = folder;
                bestLength = folder.folderName.Length;
            }
        }
        return best;
    }

    void ApplyWaypointText()
    {
        if (m_AllCompleted)
        {
            m_WaypointHeaderText.text = "DIRECTIVE COMPLETE";
            m_WaypointHeaderDiamond.color = DesktopUiStyle.Mint;
            m_WaypointPathText.text = "ALL OBJECTIVES FINISHED";
            m_WaypointActionText.text = "Standing by for chapter transition.";
            return;
        }

        if (string.IsNullOrWhiteSpace(m_ResolvedTargetPath) && string.IsNullOrWhiteSpace(m_ResolvedAction))
        {
            m_WaypointHeaderText.text = "NEXT WAYPOINT";
            m_WaypointHeaderDiamond.color = DesktopUiStyle.HoloDim;
            m_WaypointPathText.text = "AWAITING DIRECTIVE";
            m_WaypointActionText.text = "Listen for incoming instructions.";
            return;
        }

        m_WaypointHeaderText.text = m_NeedsExitPad ? "EXIT PAD  >  NEXT WAYPOINT" : "NEXT WAYPOINT";
        m_WaypointHeaderDiamond.color = m_NeedsExitPad ? DesktopUiStyle.Gold : DesktopUiStyle.Accent;
        m_WaypointPathText.text = m_ResolvedTargetPath.IndexOf('/') >= 0 ||
            string.Equals(m_ResolvedTargetPath, "Desktop", StringComparison.OrdinalIgnoreCase)
            ? DesktopUiStyle.FormatPath(m_ResolvedTargetPath)
            : m_ResolvedTargetPath.ToUpperInvariant();
        m_WaypointActionText.text = string.IsNullOrWhiteSpace(m_ResolvedAction)
            ? "Follow the compass waypoint marker."
            : m_ResolvedAction;
    }

    void UpdateCompass(Camera camera)
    {
        var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        var headYaw = Mathf.Repeat(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 360f);
        var pixelsPerDegree = CompassWidth / CompassSpanDegrees;
        var halfSpan = CompassSpanDegrees * 0.5f;

        for (var i = 0; i < 12; i++)
        {
            var bearing = i * 30f;
            var delta = Mathf.DeltaAngle(headYaw, bearing);
            var label = m_CompassTexts[i];
            var visible = Mathf.Abs(delta) <= halfSpan;
            label.gameObject.SetActive(visible);
            if (!visible)
                continue;
            var fade = Mathf.Clamp01((halfSpan - Mathf.Abs(delta)) / 18f);
            var isCardinal = i % 3 == 0;
            label.rectTransform.anchoredPosition = new Vector2(delta * pixelsPerDegree, 30f);
            label.color = isCardinal
                ? new Color(1f, 1f, 1f, 0.96f * fade)
                : new Color(DesktopUiStyle.HoloDim.r, DesktopUiStyle.HoloDim.g, DesktopUiStyle.HoloDim.b, 0.80f * fade);
        }

        for (var i = 0; i < 24; i++)
        {
            var bearing = i * 15f;
            var delta = Mathf.DeltaAngle(headYaw, bearing);
            var tick = m_CompassTicks[i];
            var visible = Mathf.Abs(delta) <= halfSpan;
            tick.gameObject.SetActive(visible);
            if (!visible)
                continue;
            var fade = Mathf.Clamp01((halfSpan - Mathf.Abs(delta)) / 14f);
            var major = i % 2 == 0;
            tick.rectTransform.anchoredPosition = new Vector2(delta * pixelsPerDegree, major ? 19f : 19f);
            tick.color = new Color(DesktopUiStyle.HoloCyan.r, DesktopUiStyle.HoloCyan.g, DesktopUiStyle.HoloCyan.b,
                (major ? 0.68f : 0.34f) * fade);
        }

        var hasTarget = m_ResolvedTarget != null && m_ResolvedTarget.gameObject.activeInHierarchy;
        m_WaypointPip.gameObject.SetActive(hasTarget);
        if (!hasTarget)
        {
            m_WaypointLeftChevron.gameObject.SetActive(false);
            m_WaypointRightChevron.gameObject.SetActive(false);
            m_WaypointMetaText.text = m_ExtraOrderCount > 0 ? $"+{m_ExtraOrderCount} ORDERS" : string.Empty;
            return;
        }

        var toTarget = Vector3.ProjectOnPlane(m_ResolvedTarget.position - camera.transform.position, Vector3.up);
        var distance = toTarget.magnitude;
        var targetYaw = toTarget.sqrMagnitude > 0.0001f
            ? Mathf.Repeat(Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg, 360f)
            : headYaw;
        var targetDelta = Mathf.DeltaAngle(headYaw, targetYaw);
        var maxAngle = halfSpan - 5f;
        var clampedDelta = Mathf.Clamp(targetDelta, -maxAngle, maxAngle);
        var pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 4.5f);
        var pipColor = m_NeedsExitPad ? DesktopUiStyle.Gold : DesktopUiStyle.Accent;

        m_WaypointPip.anchoredPosition = new Vector2(clampedDelta * pixelsPerDegree, 0f);
        m_WaypointPipDiamond.color = new Color(pipColor.r, pipColor.g, pipColor.b, pulse);
        var distanceLabel = distance < 10f ? $"{distance:0.0}M" : $"{Mathf.RoundToInt(distance)}M";
        m_WaypointPipDistance.text = distanceLabel;
        m_WaypointPipDistance.color = pipColor;

        var offLeft = targetDelta < -maxAngle;
        var offRight = targetDelta > maxAngle;
        m_WaypointLeftChevron.gameObject.SetActive(offLeft);
        m_WaypointRightChevron.gameObject.SetActive(offRight);
        m_WaypointLeftChevron.color = m_WaypointRightChevron.color = pipColor;

        m_WaypointMetaText.text = m_ExtraOrderCount > 0
            ? $"{distanceLabel}  |  +{m_ExtraOrderCount} ORDERS"
            : distanceLabel;
        m_WaypointMetaText.color = pipColor;
    }

    bool HasValidCanvas()
    {
        if (m_Canvas == null || m_Root == null || m_TopBar == null || m_BottomBar == null)
            return false;
        if (m_CompassTexts == null || m_CompassTexts.Length != 12 || m_CompassTicks == null || m_CompassTicks.Length != 24)
            return false;
        for (var i = 0; i < 12; i++)
            if (m_CompassTexts[i] == null)
                return false;
        for (var i = 0; i < 24; i++)
            if (m_CompassTicks[i] == null)
                return false;
        return m_WaypointPip != null && m_CurrentPathText != null &&
            m_TokenPercentText != null && m_TokenFill != null && m_WaypointPathText != null;
    }

    void EnsureCanvas(Camera camera)
    {
        if (HasValidCanvas() || camera == null)
            return;

        if (m_CompassTexts == null || m_CompassTexts.Length != 12)
            m_CompassTexts = new Text[12];
        if (m_CompassTicks == null || m_CompassTicks.Length != 24)
            m_CompassTicks = new Image[24];

        var existing = camera.transform.Find(VisorCanvasName);
        var obj = existing != null
            ? existing.gameObject
            : new GameObject(VisorCanvasName, typeof(RectTransform), typeof(Canvas));
        obj.hideFlags = HideFlags.DontSave;
        obj.transform.SetParent(camera.transform, false);

        m_Root = (RectTransform)obj.transform;
        m_Root.anchorMin = m_Root.anchorMax = m_Root.pivot = Vector2.one * 0.5f;
        m_Root.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
        m_Root.localPosition = new Vector3(0f, 0f, VisorDistance);
        m_Root.localRotation = Quaternion.identity;
        m_Root.localScale = Vector3.one * VisorScale;

        m_Canvas = obj.GetComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        m_Canvas.worldCamera = camera;
        m_Canvas.sortingOrder = 190;

        BuildTopStrip();
        BuildBottomStrip();
        DesktopUiStyle.ApplyHudOverlay(m_Canvas);

        m_DisplayedTokens = -1;
        m_DisplayedRawPath = null;
        m_DisplayedObjectiveVersion = -1;
    }

    void BuildTopStrip()
    {
        m_TopBar = DesktopUiStyle.Rect(m_Root, "Top Bar", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(1080f, 152f));

        // Frameless AR compass tape modeled on the WayRay visor strip.
        var compass = DesktopUiStyle.Rect(m_TopBar, "Compass", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(CompassWidth + 72f, 78f));

        // Primary cyan hairline and subtle flanking end ticks.
        DesktopUiStyle.Hairline(compass, "Compass Line", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, 18f), new Vector2(CompassWidth, 2f), DesktopUiStyle.HoloHairline);
        DesktopUiStyle.Hairline(compass, "Left Cap", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0.5f), new Vector2(-CompassWidth * 0.5f, 18f), new Vector2(2.4f, 14f), DesktopUiStyle.HoloCyan);
        DesktopUiStyle.Hairline(compass, "Right Cap", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0.5f), new Vector2(CompassWidth * 0.5f, 18f), new Vector2(2.4f, 14f), DesktopUiStyle.HoloCyan);
        DesktopUiStyle.Hairline(compass, "Center Reticle", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 1f), new Vector2(0f, 18f), new Vector2(2.6f, 12f), DesktopUiStyle.Accent);

        for (var i = 0; i < 24; i++)
        {
            var major = i % 2 == 0;
            m_CompassTicks[i] = DesktopUiStyle.Hairline(compass, "Tick " + i, new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 19f),
                new Vector2(major ? 2f : 1.2f, major ? 10f : 5.5f), DesktopUiStyle.HoloCyan);
        }

        for (var i = 0; i < 12; i++)
        {
            var isCardinal = i % 3 == 0;
            var rect = DesktopUiStyle.Rect(compass, "Bearing " + CompassLabels[i],
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(72f, 38f));
            var text = isCardinal
                ? DesktopUiStyle.DisplayLabel(rect, 28, Color.white, TextAnchor.MiddleCenter)
                : DesktopUiStyle.TelemetryLabel(rect, 20, DesktopUiStyle.HoloDim, TextAnchor.MiddleCenter);
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = CompassLabels[i];
            m_CompassTexts[i] = text;
        }

        // Sliding 3D waypoint diamond marker on the compass rail.
        m_WaypointPip = DesktopUiStyle.Rect(compass, "Waypoint Pip", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, 18f), new Vector2(100f, 56f));
        m_WaypointPipDiamond = DesktopUiStyle.Diamond(
            DesktopUiStyle.Rect(m_WaypointPip, "Diamond", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(24f, 24f)),
            DesktopUiStyle.Accent);
        m_WaypointPipDistance = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(m_WaypointPip, "Distance", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -21f), new Vector2(108f, 26f)),
            18, DesktopUiStyle.Accent, TextAnchor.MiddleCenter);
        m_WaypointPipDistance.verticalOverflow = VerticalWrapMode.Overflow;
        m_WaypointPip.gameObject.SetActive(false);

        m_WaypointLeftChevron = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(compass, "Left Chevron", new Vector2(0.5f, 0f),
                new Vector2(1f, 0.5f), new Vector2(-CompassWidth * 0.5f - 10f, 18f), new Vector2(30f, 30f)),
            24, DesktopUiStyle.Accent, TextAnchor.MiddleRight);
        m_WaypointLeftChevron.verticalOverflow = VerticalWrapMode.Overflow;
        m_WaypointLeftChevron.text = "<";
        m_WaypointLeftChevron.gameObject.SetActive(false);

        m_WaypointRightChevron = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(compass, "Right Chevron", new Vector2(0.5f, 0f),
                new Vector2(0f, 0.5f), new Vector2(CompassWidth * 0.5f + 10f, 18f), new Vector2(30f, 30f)),
            24, DesktopUiStyle.Accent, TextAnchor.MiddleLeft);
        m_WaypointRightChevron.verticalOverflow = VerticalWrapMode.Overflow;
        m_WaypointRightChevron.text = ">";
        m_WaypointRightChevron.gameObject.SetActive(false);

        // Current position/path holographic strip cleanly spaced below the compass rail.
        var pathRow = DesktopUiStyle.Rect(m_TopBar, "Current Path Bar", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(740f, 44f));
        DesktopUiStyle.Card(pathRow, DesktopUiStyle.HoloGlass);
        DesktopUiStyle.Hairline(pathRow, "Top Accent", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), Vector2.zero, new Vector2(740f, 1.5f), DesktopUiStyle.HoloHairline);
        DesktopUiStyle.Hairline(pathRow, "Bottom Accent", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), Vector2.zero, new Vector2(740f, 1.5f), DesktopUiStyle.HoloHairline);
        DesktopUiStyle.Hairline(pathRow, "Left Bar", new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3.5f, 44f), DesktopUiStyle.HoloCyan);

        var pathTag = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(pathRow, "Tag", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(18f, 0f), new Vector2(186f, 36f)),
            20, DesktopUiStyle.HoloCyan, TextAnchor.MiddleLeft);
        pathTag.verticalOverflow = VerticalWrapMode.Overflow;
        pathTag.text = "CURRENT PATH //";

        m_CurrentPathText = DesktopUiStyle.HeadingLabel(
            DesktopUiStyle.Rect(pathRow, "Value", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(198f, 0f), new Vector2(522f, 38f)),
            22, Color.white, TextAnchor.MiddleLeft);
        m_CurrentPathText.resizeTextForBestFit = true;
        m_CurrentPathText.resizeTextMinSize = 15;
        m_CurrentPathText.resizeTextMaxSize = 22;
        m_CurrentPathText.verticalOverflow = VerticalWrapMode.Overflow;
        m_CurrentPathText.text = "DESKTOP";
    }

    void BuildBottomStrip()
    {
        m_BottomBar = DesktopUiStyle.Rect(m_Root, "Bottom Bar", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, BottomNormalY), new Vector2(1260f, 148f));

        BuildTokensPanel(m_BottomBar);
        BuildWaypointPanel(m_BottomBar);
    }

    void BuildTokensPanel(RectTransform parent)
    {
        var panel = DesktopUiStyle.Rect(parent, "Tokens Panel", new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(480f, 146f));
        DesktopUiStyle.Card(panel, DesktopUiStyle.HoloGlass);
        DesktopUiStyle.RoundedBorder(panel, DesktopUiStyle.StatusBorder);
        DesktopUiStyle.CornerBrackets(panel, DesktopUiStyle.HoloCyan, 16f, 2.2f);

        m_TokenDot = DesktopUiStyle.Diamond(
            DesktopUiStyle.Rect(panel, "Status Dot", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -22f), new Vector2(18f, 18f)),
            DesktopUiStyle.Mint);

        var title = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(panel, "Title", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(50f, -13f), new Vector2(180f, 34f)),
            21, DesktopUiStyle.HoloCyan, TextAnchor.MiddleLeft);
        title.verticalOverflow = VerticalWrapMode.Overflow;
        title.text = "TOKENS";

        m_TokenPercentText = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(panel, "Percentage", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -4f), new Vector2(190f, 56f)),
            38, Color.white, TextAnchor.MiddleRight);
        m_TokenPercentText.verticalOverflow = VerticalWrapMode.Overflow;
        m_TokenPercentText.text = "100%";

        // Horizontal color-graded percentage bar with 10%/25% telemetry notches and leading flare.
        var track = DesktopUiStyle.Rect(panel, "Bar Track", new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(TokenBarWidth, 20f));
        var trackBg = DesktopUiStyle.Hairline(track, "Track Surface", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, track.sizeDelta, new Color(0.02f, 0.06f, 0.11f, 0.74f));
        trackBg.raycastTarget = false;
        DesktopUiStyle.Frame(track, DesktopUiStyle.HoloHairline, 1.5f);

        var fillRect = DesktopUiStyle.Rect(track, "Bar Fill", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, new Vector2(TokenBarWidth, 18f));
        if (!fillRect.TryGetComponent(out m_TokenFill))
            m_TokenFill = fillRect.gameObject.AddComponent<Image>();
        m_TokenFill.sprite = DesktopUiStyle.SolidWhiteSprite;
        m_TokenFill.type = Image.Type.Filled;
        m_TokenFill.fillMethod = Image.FillMethod.Horizontal;
        m_TokenFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        m_TokenFill.fillAmount = 1f;
        m_TokenFill.color = DesktopUiStyle.Mint;
        m_TokenFill.raycastTarget = false;

        for (var i = 1; i < 10; i++)
        {
            var major = i == 5;
            DesktopUiStyle.Hairline(track, "Notch " + i, new Vector2(i * 0.1f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(major ? 2f : 1.4f, 20f),
                new Color(0.01f, 0.06f, 0.11f, major ? 0.78f : 0.50f));
        }

        m_TokenTip = DesktopUiStyle.Hairline(track, "Bar Tip", new Vector2(0f, 0.5f),
            new Vector2(0.5f, 0.5f), new Vector2(TokenBarWidth, 0f), new Vector2(3.5f, 24f),
            Color.white).rectTransform;

        m_TokenCountText = DesktopUiStyle.TelemetryLabel(
            DesktopUiStyle.Rect(panel, "Count", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 12f), new Vector2(240f, 28f)),
            19, DesktopUiStyle.HoloDim, TextAnchor.MiddleLeft);
        m_TokenCountText.verticalOverflow = VerticalWrapMode.Overflow;
        m_TokenCountText.text = "10,000  /  10,000";

        m_TokenStatusText = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(panel, "Status", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 12f), new Vector2(150f, 28f)),
            19, DesktopUiStyle.Mint, TextAnchor.MiddleRight);
        m_TokenStatusText.verticalOverflow = VerticalWrapMode.Overflow;
        m_TokenStatusText.text = "NOMINAL";
    }

    void BuildWaypointPanel(RectTransform parent)
    {
        var panel = DesktopUiStyle.Rect(parent, "Waypoint Panel", new Vector2(1f, 0.5f),
            new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(700f, 146f));
        DesktopUiStyle.Card(panel, DesktopUiStyle.HoloGlass);
        DesktopUiStyle.RoundedBorder(panel, DesktopUiStyle.StatusBorder);
        DesktopUiStyle.CornerBrackets(panel, DesktopUiStyle.HoloCyan, 16f, 2.2f);

        m_WaypointHeaderDiamond = DesktopUiStyle.Diamond(
            DesktopUiStyle.Rect(panel, "Header Diamond", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(22f, -15f), new Vector2(20f, 20f)),
            DesktopUiStyle.Accent);

        m_WaypointHeaderText = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(panel, "Header", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(50f, -10f), new Vector2(380f, 30f)),
            20, DesktopUiStyle.HoloCyan, TextAnchor.MiddleLeft);
        m_WaypointHeaderText.verticalOverflow = VerticalWrapMode.Overflow;
        m_WaypointHeaderText.text = "NEXT WAYPOINT";

        m_WaypointMetaText = DesktopUiStyle.DisplayLabel(
            DesktopUiStyle.Rect(panel, "Meta", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -10f), new Vector2(240f, 30f)),
            20, DesktopUiStyle.Accent, TextAnchor.MiddleRight);
        m_WaypointMetaText.verticalOverflow = VerticalWrapMode.Overflow;
        m_WaypointMetaText.text = string.Empty;

        DesktopUiStyle.Hairline(panel, "Divider", new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -45f), new Vector2(652f, 1.5f), DesktopUiStyle.HoloHairline);

        m_WaypointPathText = DesktopUiStyle.HeadingLabel(
            DesktopUiStyle.Rect(panel, "Waypoint Path", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -52f), new Vector2(652f, 38f)),
            25, Color.white, TextAnchor.MiddleLeft);
        m_WaypointPathText.resizeTextForBestFit = true;
        m_WaypointPathText.resizeTextMinSize = 16;
        m_WaypointPathText.resizeTextMaxSize = 25;
        m_WaypointPathText.verticalOverflow = VerticalWrapMode.Overflow;
        m_WaypointPathText.text = "AWAITING DIRECTIVE";

        m_WaypointActionText = DesktopUiStyle.LightLabel(
            DesktopUiStyle.Rect(panel, "Waypoint Action", new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 12f), new Vector2(652f, 40f)),
            20, new Color(0.90f, 0.97f, 1f, 0.94f), TextAnchor.MiddleLeft);
        m_WaypointActionText.resizeTextForBestFit = true;
        m_WaypointActionText.resizeTextMinSize = 15;
        m_WaypointActionText.resizeTextMaxSize = 20;
        m_WaypointActionText.text = "Listen for incoming instructions.";
    }

    void DestroyCanvas()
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
    }
}
