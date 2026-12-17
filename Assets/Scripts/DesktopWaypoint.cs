using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Place the cue after the moving nameplates and exit pad have faced the player.
[DefaultExecutionOrder(120)]
public sealed class DesktopWaypoint : MonoBehaviour
{
    const float ResolveInterval = 0.18f;
    const float AngularScale = 0.00086f;
    const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

    DesktopGameHud m_Hud;
    FolderSceneNavigator m_Navigator;
    FolderDesktopController m_Desktop;
    Canvas m_Canvas;
    RectTransform m_Plate;
    RectTransform m_Pointer;
    RectTransform m_Leader;
    RectTransform m_Tip;
    RectTransform m_Anchor;
    DesktopInteractionOutline m_Outline;
    FolderDesktopIcon m_Icon;
    float m_Side = 1f;
    readonly Vector3[] m_PlateCorners = new Vector3[4];
    Text m_Action;
    int m_Version = -1;
    Component m_OpenLocation;
    float m_NextResolveTime;

    public Transform target { get; private set; }

    internal static DesktopWaypoint Create(DesktopGameHud hud)
    {
        var obj = new GameObject("Action Waypoint", typeof(RectTransform), typeof(Canvas))
        {
            hideFlags = HideFlags.DontSave
        };
        obj.transform.SetParent(hud.transform, false);
        var guide = obj.AddComponent<DesktopWaypoint>();
        guide.m_Hud = hud;
        guide.m_Desktop = hud.GetComponent<FolderDesktopController>();
        guide.Build();
        return guide;
    }

    void Build()
    {
        m_Canvas = GetComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        m_Canvas.sortingOrder = 170;
        m_Canvas.enabled = false;
        var center = Vector2.one * 0.5f;
        var color = m_Hud.isTutorial ? DesktopUiStyle.GuideAmber : DesktopUiStyle.Accent;
        if (m_Hud.isTutorial)
            BuildTutorialCallout(center);

        m_Pointer = DesktopUiStyle.Rect(transform, "Pointer", center, center, Vector2.zero, Vector2.zero);
        for (var row = 0; row < 2; row++)
        for (var side = -1; side <= 1; side += 2)
        {
            var arm = DesktopUiStyle.Hairline(m_Pointer, $"Chevron {row} {side}", center, center,
                new Vector2(side * 10f, row * 14f), new Vector2(28f, 6f), color);
            arm.rectTransform.localRotation = Quaternion.Euler(0f, 0f, side * 36f);
        }
        DesktopUiStyle.ApplyHudOverlay(m_Canvas);
    }

    void BuildTutorialCallout(Vector2 center)
    {
        var bottom = new Vector2(0.5f, 0f);
        m_Plate = DesktopUiStyle.Rect(transform, "Callout", center, bottom, new Vector2(0f, 106f),
            new Vector2(400f, 60f));
        var amber = DesktopUiStyle.GuideAmber;
        m_Leader = DesktopUiStyle.Hairline(transform, "Leader", center, bottom, Vector2.zero,
            new Vector2(2.2f, 62f), amber).rectTransform;
        m_Tip = DesktopUiStyle.Hairline(transform, "Contact", center, center, Vector2.zero,
            new Vector2(9f, 9f), amber).rectTransform;
        m_Tip.localRotation = Quaternion.Euler(0f, 0f, 45f);
        m_Action = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(m_Plate, "Action", center, center,
            Vector2.zero, Vector2.zero), 34, amber, TextAnchor.MiddleCenter);
        DesktopWindow.Stretch(m_Action.rectTransform, new Vector2(18f, 0f), new Vector2(14f, 0f));
        m_Action.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    void OnDisable() => Hide();

    void Hide()
    {
        if (m_Icon != null)
            m_Icon.SetTutorialHighlight(false);
        m_Icon = null;
        target = null;
        m_NextResolveTime = 0f;
        if (m_Canvas != null)
            m_Canvas.enabled = false;
    }

    void LateUpdate()
    {
        if (m_Navigator == null)
            m_Navigator = m_Hud.GetComponent<FolderSceneNavigator>();
        var camera = Camera.main;
        if (camera == null || (m_Navigator != null && (m_Navigator.isTransitioning || m_Navigator.isChoosingReturn)))
        {
            Hide();
            return;
        }

        Component openLocation = m_Desktop.openFolder != null ? m_Desktop.openFolder : m_Desktop.openBin;
        if (m_Version != m_Hud.objectiveVersion || m_OpenLocation != openLocation || Time.unscaledTime >= m_NextResolveTime)
        {
            m_Version = m_Hud.objectiveVersion;
            m_OpenLocation = openLocation;
            m_NextResolveTime = Time.unscaledTime + ResolveInterval;
            var (next, action) = m_Hud.isTutorial
                ? ResolveTutorial()
                : (ResolveLocation(camera.transform.position), string.Empty);
            if (next != target)
            {
                if (m_Icon != null)
                    m_Icon.SetTutorialHighlight(false);
                target = next;
                m_Icon = m_Hud.isTutorial && target != null ? target.GetComponent<FolderDesktopIcon>() : null;
                if (m_Icon != null)
                    m_Icon.SetTutorialHighlight(true);
                m_Outline = m_Hud.isTutorial && target != null ? target.GetComponent<DesktopInteractionOutline>() : null;
                m_Anchor = target == null ? null : target as RectTransform ??
                    target.Find("Exit Visual/Exit Label") as RectTransform ??
                    target.Find("Projected Label/Label Card") as RectTransform;
            }
            if (m_Hud.isTutorial && next != null && m_Action.text != action)
            {
                m_Action.text = action;
                m_Plate.sizeDelta = new Vector2(m_Action.preferredWidth + 44f, 60f);
            }
        }

        m_Canvas.enabled = target != null && target.gameObject.activeInHierarchy;
        if (!m_Canvas.enabled)
            return;
        m_Canvas.worldCamera = camera;
        var frame = m_Outline != null ? m_Outline.highlightedFrame : null;
        var anchor = frame != null ? frame : m_Anchor;
        var side = 0f;
        if (m_Hud.isTutorial && anchor != null && (target is not RectTransform || m_Icon != null))
        {
            // Leave a dead zone so small head movements don't flip the text across a centered object.
            var x = camera.WorldToViewportPoint(anchor.TransformPoint(anchor.rect.center)).x;
            if (x < 0.42f) m_Side = 1f;
            if (x > 0.58f) m_Side = -1f;
            side = m_Side;
        }
        var point = anchor != null
            ? anchor.TransformPoint(new Vector3(anchor.rect.center.x + side * anchor.rect.width * 0.5f,
                m_Icon != null ? anchor.rect.center.y : anchor.rect.yMax, 0f))
            : target.position + Vector3.up * 0.4f;
        Place(camera, point, side);
    }

    void Place(Camera camera, Vector3 anchor, float side)
    {
        var view = camera.WorldToViewportPoint(anchor);
        var visible = view.z > camera.nearClipPlane && view.x > 0.04f && view.x < 0.96f &&
            view.y > 0.04f && view.y < 0.94f;
        if (visible)
        {
            var direction = anchor - camera.transform.position;
            var rotation = side != 0f ? camera.transform.rotation :
                target is RectTransform ? target.rotation : Quaternion.LookRotation(direction, camera.transform.up);
            transform.SetPositionAndRotation(anchor, rotation);
            transform.localScale = Vector3.one * (Mathf.Clamp(direction.magnitude, 0.45f, 12f) * AngularScale);
            m_Pointer.anchoredPosition = Vector2.up * (17f + 3f * Mathf.Sin(Time.unscaledTime * 4f));
        }
        else
        {
            var local = camera.transform.InverseTransformPoint(anchor);
            var turn = local.z <= 0f ? new Vector2(Mathf.Sign(local.x), 0f) : new Vector2(local.x, local.y);
            var edge = turn / Mathf.Max(Mathf.Max(Mathf.Abs(turn.x), Mathf.Abs(turn.y)), 0.001f);
            var point = camera.ViewportToWorldPoint(new Vector3(0.5f + edge.x * 0.4f, 0.5f + edge.y * 0.35f, 1.4f));
            transform.SetPositionAndRotation(point, camera.transform.rotation *
                Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.down, turn)));
            transform.localScale = Vector3.one * (1.4f * AngularScale);
            m_Pointer.anchoredPosition = Vector2.zero;
        }

        if (!m_Hud.isTutorial)
            return;

        m_Pointer.gameObject.SetActive(!visible);
        m_Tip.gameObject.SetActive(visible);
        if (visible)
        {
            var end = side != 0f ? new Vector2(side * 48f, m_Icon != null ? 0f : 48f) : Vector2.up * 36f;
            m_Plate.anchoredPosition = end + new Vector2(side * (m_Plate.sizeDelta.x * 0.5f - 14f),
                m_Icon != null ? -m_Plate.sizeDelta.y * 0.5f : 0f);
            m_Leader.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.up, end));
            m_Leader.sizeDelta = new Vector2(2.2f, end.magnitude);
        }
        var showAction = visible && PlateFits(camera);
        m_Plate.gameObject.SetActive(showAction);
        m_Leader.gameObject.SetActive(showAction);
    }

    bool PlateFits(Camera camera)
    {
        m_Plate.GetWorldCorners(m_PlateCorners);
        foreach (var corner in m_PlateCorners)
        {
            var point = camera.WorldToViewportPoint(corner);
            if (point.z <= camera.nearClipPlane || point.x < 0.02f || point.x > 0.98f ||
                point.y < 0.02f || point.y > 0.98f)
                return false;
        }
        return true;
    }

    Transform ResolveLocation(Vector3 playerPosition)
    {
        var entries = m_Hud.objectiveEntries;
        if (entries.Count == 0)
            return null;
        var held = DesktopFileItem.FindNearestGrabbed(playerPosition);
        if (held != null && !entries.Any(entry => !entry.completed &&
            !string.IsNullOrEmpty(entry.directions) && Mentions(entry.directions, held)))
            held = null;
        var room = m_Navigator != null ? m_Navigator.currentRoomPath : "Desktop";
        var scene = SceneManager.GetActiveScene();
        Transform location = null;
        var hasRoute = false;
        foreach (var entry in entries)
        {
            if (entry.completed || string.IsNullOrWhiteSpace(entry.directions))
                continue;
            var path = NavigationPath(entry.directions, held);
            if (string.IsNullOrEmpty(path))
                continue;

            // Conflicting orders may share a route, but the arrow must not choose a side.
            var next = NextLocation(scene, room, path);
            if (hasRoute && location != next)
                return null;
            location = next;
            hasRoute = true;
        }
        return m_OpenLocation != null && m_OpenLocation.transform == location ? null : location;
    }

    static Transform NextLocation(Scene scene, string room, string path)
    {
        if (string.Equals(path, room, IgnoreCase))
            return null;
        if (path.StartsWith(room + "/", IgnoreCase))
            path = path.Substring(room.Length + 1);
        else if (room != "Desktop")
            return FindInRoom<FolderExitPad>(scene);

        // This Computer is reached from Desktop but has its own rooted path.
        var slash = path.IndexOf('/');
        var next = slash < 0 ? path : path.Substring(0, slash);
        return string.Equals(next, "Trash Bin", IgnoreCase)
            ? FindInRoom<RecycleBin>(scene)
            : FindInRoom<FolderDropTarget>(scene, folder => string.Equals(folder.folderName, next, IgnoreCase));
    }

    static string NavigationPath(string directions, DesktopFileItem held)
    {
        // For multi-file orders, use the action only to select the held file's route.
        string destination = null;
        foreach (var line in directions.Split('\n'))
        {
            if (line.StartsWith("Go to:", IgnoreCase))
            {
                destination = line.Substring(6).Trim();
                if (held == null && destination.Length > 0)
                    return destination;
            }
            else if (held != null && destination != null && line.StartsWith("Do:", IgnoreCase) && Mentions(line, held))
                return destination;
        }
        return null;
    }

    (Transform, string) ResolveTutorial()
    {
        if (!m_Hud.hasTutorialWaypoint)
            return default;
        var entry = m_Hud.objectiveEntries[0];
        if (entry.completed || string.IsNullOrWhiteSpace(entry.directions))
            return default;
        if (m_OpenLocation != null)
        {
            foreach (var icon in m_Desktop.GetComponentsInChildren<FolderDesktopIcon>())
                if (icon.file != null && Mentions(entry.directions, icon.file))
                    return icon.isDragging ? default : (icon.transform, "HOLD TRIGGER AND DRAG OUT");
        }

        var focus = entry.waypoint;
        if (!focus.gameObject.activeInHierarchy || focus.gameObject.scene != SceneManager.GetActiveScene())
            return default;
        if (focus is RectTransform)
            return (focus, "CHECK THE WALL DISPLAY");
        if (focus.TryGetComponent<DesktopFileItem>(out var item))
            return (focus, item.isGrabbed ? "RELEASE GRIP TO DROP" : "HOLD GRIP TO GRAB");
        if (focus.TryGetComponent<FolderExitPad>(out _))
            return (focus, "STEP ON THE EXIT PAD");
        var carrying = DesktopFileItem.ActiveGrabbedCount() > 0;
        if (focus.TryGetComponent<FolderDropTarget>(out var folder))
        {
            if (carrying)
                return (focus, "DROP FILE IN FOLDER");
            return (focus, folder.hasSubfolders ? "PRESS TRIGGER TO ENTER" : "PRESS TRIGGER TO OPEN");
        }
        return (focus, carrying ? "DROP FILE TO RECYCLE" : "PRESS TRIGGER TO OPEN");
    }

    static bool Mentions(string action, DesktopFileItem file) =>
        action.IndexOf(file.fileName + "." + file.fileType, IgnoreCase) >= 0;

    static Transform FindInRoom<T>(Scene scene, Predicate<T> match = null) where T : Component
    {
        foreach (var item in FindObjectsByType<T>(FindObjectsSortMode.None))
            if (item.gameObject.scene == scene && (match == null || match(item)))
                return item.transform;
        return null;
    }
}
