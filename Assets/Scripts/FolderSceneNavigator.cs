using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed class FolderSceneNavigator : MonoBehaviour
{
    sealed class Room
    {
        public Scene scene;
        public GameObject root;
        public FolderDropTarget folder;
        public Vector3 returnPosition;
        public Vector3 returnHeadPosition;
        public Quaternion returnRotation;
        public Vector3 spawn;
        public int nextContentSlot;
        public Bounds floorBounds;
        public Vector3[] folderPositions;
        public readonly Dictionary<DesktopFileItem, Vector3> fileSlots = new();
    }

    readonly Dictionary<FolderDropTarget, Room> m_Rooms = new();
    readonly List<Room> m_Path = new();
    Camera m_Camera;
    XROrigin m_Origin;
    FolderDesktopController m_Desktop;
    Material m_FloorMaterial;
    Material m_DesktopSkybox;
    Room m_DesktopRoom;
    bool m_Transitioning;
    bool m_ShowExitPads = true;
    DesktopWindow m_ReturnPicker;
    Vector3 m_ReturnOpenOrigin;
    float m_ReturnOpenTime;
    float m_ReturnOutsideGazeTime;
    bool m_RecenteringReturn;

    public bool isTransitioning => m_Transitioning;
    internal event System.Action<int, bool> returnRequested;
    internal FolderDropTarget currentRoomFolder => m_Path.Count == 0 ? null : CurrentRoom.folder;
    internal string currentRoomPath => PathAtDepth(m_Path.Count);
    public bool isChoosingReturn => m_ReturnPicker != null && m_ReturnPicker.gameObject.activeSelf;
    public string currentPath
    {
        get
        {
            var path = currentRoomPath;
            if (m_Desktop != null && m_Desktop.openFolder != null)
                path += "/" + m_Desktop.openFolder.folderName;
            else if (m_Desktop != null && m_Desktop.openBin != null)
                path += "/Trash Bin";
            return path;
        }
    }
    Room CurrentRoom => m_Path.Count == 0 ? m_DesktopRoom : m_Path[m_Path.Count - 1];

    internal FolderDropTarget ContainingRoom(Transform item)
    {
        var parent = FolderDropTarget.FindContainingFolder(item);
        if (parent != null) return parent;
        foreach (var room in m_Rooms.Values)
            if (room.scene == item.gameObject.scene) return room.folder;
        return null;
    }

    internal static string FolderPath(FolderDropTarget folder, FolderSceneNavigator navigator)
    {
        var parts = new List<string>();
        while (folder != null)
        {
            if (folder.isDesktopShortcut)
            {
                parts.Insert(0, "Desktop");
                return string.Join("/", parts);
            }
            parts.Insert(0, folder.folderName);
            if (folder.isPathRoot)
                return string.Join("/", parts);
            folder = navigator != null ? navigator.ContainingRoom(folder.transform) :
                FolderDropTarget.FindContainingFolder(folder.transform);
        }
        parts.Insert(0, "Desktop");
        return string.Join("/", parts);
    }

    internal static string FileLocation(DesktopFileItem file, FolderSceneNavigator navigator)
    {
        if (file.isRecycled) return "Desktop/Trash Bin";
        if (file.isGrabbed) return "your hand";
        var folder = file.storedFolder != null ? file.storedFolder :
            navigator != null ? navigator.ContainingRoom(file.transform) :
            FolderDropTarget.FindContainingFolder(file.transform);
        return FolderPath(folder, navigator);
    }

    internal void SetExitPadsVisible(bool visible)
    {
        m_ShowExitPads = visible;
        foreach (var room in m_Rooms.Values)
            foreach (var pad in room.root.GetComponentsInChildren<FolderExitPad>(true))
                pad.gameObject.SetActive(visible);
    }

    string PathAtDepth(int depth)
    {
        var rooted = depth > 0 && m_Path[0].folder.isPathRoot;
        var path = rooted ? m_Path[0].folder.folderName : "Desktop";
        for (var i = rooted ? 1 : 0; i < depth; i++) path += "/" + m_Path[i].folder.folderName;
        return path;
    }

    public void Initialize(Camera camera, FolderDesktopController desktop)
    {
        if (m_Camera != null)
            return;
        m_Origin = camera.GetComponentInParent<XROrigin>();
        if (m_Origin == null)
        {
            Debug.LogError("Folder navigation requires an XR Origin.", this);
            return;
        }
        m_Camera = camera;
        m_Desktop = desktop;
        ArrangeDesktopFolders(m_Origin.gameObject.scene);
    }

    static string LayoutScene(Scene scene) => string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;

    void ArrangeDesktopFolders(Scene scene)
    {
        if (scene.path == LevelCompletionFlow.TutorialScenePath) return;

        // Only on first initialization: later chapters can inherit this same live desktop.
        var folders = new List<FolderDropTarget>();
        var obstacles = new List<Vector3> { m_Origin.transform.position };
        foreach (var folder in FindObjectsByType<FolderDropTarget>(FindObjectsSortMode.None))
        {
            if (folder.gameObject.scene != scene || FolderDropTarget.FindContainingFolder(folder.transform) != null)
                continue;
            obstacles.Add(folder.transform.position);
            if (!folder.isPathRoot && !folder.isDesktopShortcut && folder.hasSubfolders)
                folders.Add(folder);
        }
        if (folders.Count == 0) return;
        foreach (var bin in FindObjectsByType<RecycleBin>(FindObjectsSortMode.None))
            if (bin.gameObject.scene == scene) obstacles.Add(bin.transform.position);
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsSortMode.None))
            if (file.gameObject.scene == scene) obstacles.Add(file.transform.position);

        foreach (var ground in FindObjectsByType<AdaptivePlaneBoundary>(FindObjectsSortMode.None))
        {
            if (ground.gameObject.scene != scene || !ground.TryGetComponent<Renderer>(out var renderer)) continue;
            folders.Sort((a, b) => string.CompareOrdinal(a.folderName, b.folderName));
            foreach (var folder in folders)
            {
                var authored = folder.transform.position;
                obstacles.Remove(authored);
                folder.transform.position = DesktopFileLayout.DesktopFolderPosition(LayoutScene(scene),
                    FolderPath(folder, this), renderer.bounds, authored, obstacles);
                obstacles.Add(folder.transform.position);
            }
            break;
        }
    }

    public void Enter(FolderDropTarget folder)
    {
        if (LevelCompletionFlow.gameplayLocked || m_Transitioning)
            return;
        if (m_Camera == null || folder == null || !folder.hasSubfolders || !folder.gameObject.activeInHierarchy)
        {
            Debug.LogWarning("Cannot enter this folder: it must be active, contain subfolders and have an XR player.", this);
            return;
        }
        EnsureDesktopRoom();
        if (folder.gameObject.scene != CurrentRoom.scene)
        {
            Debug.LogWarning("Only a folder in the current scene can be entered.", folder);
            return;
        }
        StartCoroutine(Navigate(folder));
    }

    public void Exit()
    {
        if (!LevelCompletionFlow.gameplayLocked && !m_Transitioning && m_Path.Count > 0)
            StartCoroutine(Navigate(null, m_Path.Count - 1));
    }

    internal IEnumerator ReturnToDesktop()
    {
        while (m_Transitioning) yield return null;
        m_Desktop.Close();
        CloseReturnPicker();
        if (m_Path.Count > 0) yield return Navigate(null, 0);
    }

    public void ChooseReturn()
    {
        if (LevelCompletionFlow.gameplayLocked || m_Transitioning || m_Path.Count == 0) return;
        if (isChoosingReturn)
        {
            PositionReturnPickerImmediate();
            return;
        }
        var nearest = m_Desktop.openFolder != null ? m_Path.Count : m_Path.Count - 1;
        m_Desktop.SetOpenWindowVisible(false);
        const float rowHeight = 74f;
        const float rowStep = 84f;
        const float windowWidth = 1020f;
        var obj = new GameObject("Return Destinations", typeof(RectTransform), typeof(Canvas));
        obj.transform.SetParent(transform, false);
        var rect = (RectTransform)obj.transform;
        rect.sizeDelta = new Vector2(windowWidth, 146f + rowStep * (nearest + 1));
        rect.localScale = Vector3.one * 0.00115f;
        var canvas = obj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 140;
        m_ReturnPicker = DesktopWindow.ConfigureStatus(canvas, "Return to", CloseReturnPicker);
        var picker = m_ReturnPicker;
        var hint = DesktopUiStyle.TelemetryLabel(DesktopUiStyle.Rect(rect, "Hint", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(windowWidth - 60f, 36f)),
            22, DesktopUiStyle.HoloDim);
        hint.text = "POINT AT A LOCATION AND PRESS THE TRIGGER";
        for (int i = nearest; i >= 0; i--)
        {
            int depth = i;
            var isDesktop = depth == 0;
            var isRoomClose = depth == m_Path.Count;
            var stepsUp = m_Path.Count - depth;
            var row = DesktopUiStyle.Rect(rect, "Return " + depth, new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -124f - (nearest - i) * rowStep),
                new Vector2(windowWidth - 52f, rowHeight));
            var baseColor = isDesktop ? DesktopUiStyle.StatusTileActive : DesktopUiStyle.StatusTile;
            var image = DesktopUiStyle.Card(row, baseColor);
            DesktopUiStyle.RoundedBorder(row, isDesktop ? DesktopUiStyle.Accent : DesktopUiStyle.StatusBorder);
            image.raycastTarget = true;
            var button = row.gameObject.AddComponent<Button>();
            DesktopUiStyle.ConfigureButton(button, image, true);

            var badgeRect = DesktopUiStyle.Rect(row, "Badge", new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(104f, 40f));
            var badgeBg = DesktopUiStyle.Card(badgeRect, isDesktop
                ? new Color(0.20f, 0.72f, 0.86f, 0.42f)
                : stepsUp == 1
                    ? new Color(0.28f, 0.62f, 0.48f, 0.40f)
                    : new Color(0.16f, 0.25f, 0.36f, 0.55f));
            badgeBg.raycastTarget = false;
            var badgeText = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(badgeRect, "Badge Label", Vector2.one * 0.5f,
                Vector2.one * 0.5f, Vector2.zero, badgeRect.sizeDelta - new Vector2(8f, 4f)),
                19, Color.white, TextAnchor.MiddleCenter);
            badgeText.text = isDesktop ? "HOME" : isRoomClose ? "ROOM" : stepsUp == 1 ? "PARENT" : $"UP {stepsUp}";

            var label = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(row, "Path", new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f), new Vector2(138f, 0f), new Vector2(row.sizeDelta.x - 156f, rowHeight - 10f)),
                28, Color.white, TextAnchor.MiddleLeft);
            label.text = PathAtDepth(i);

            button.onClick.AddListener(() =>
            {
                if (LevelCompletionFlow.gameplayLocked || m_ReturnPicker != picker || !isChoosingReturn || m_Transitioning) return;
                if (depth == m_Path.Count)
                {
                    m_Desktop.Close();
                    CloseReturnPicker();
                }
                else StartCoroutine(Navigate(null, depth));
            });
        }
        PositionReturnPickerImmediate();
    }

    void PositionReturnPickerImmediate()
    {
        if (m_ReturnPicker == null || m_Camera == null)
            return;
        m_ReturnOpenOrigin = Vector3.ProjectOnPlane(m_Camera.transform.position, Vector3.up);
        m_ReturnOpenTime = Time.unscaledTime;
        m_ReturnOutsideGazeTime = 0f;
        m_RecenteringReturn = false;
        m_ReturnPicker.PlaceAt(ComputeReturnPickerPosition(out _), m_Camera);
    }

    Vector3 ComputeReturnPickerPosition(out Vector3 lookDirection)
    {
        // Place the menu horizontally in the player's gaze direction at eye level so looking down at the pad never puts it underfoot.
        lookDirection = Vector3.ProjectOnPlane(m_Camera.transform.forward, Vector3.up);
        if (lookDirection.sqrMagnitude < 0.001f)
            lookDirection = Vector3.ProjectOnPlane(m_Camera.transform.up, Vector3.up);
        if (lookDirection.sqrMagnitude < 0.001f)
            lookDirection = Vector3.forward;
        lookDirection.Normalize();
        var position = m_Camera.transform.position + lookDirection * 1.15f - Vector3.up * 0.04f;
        if (m_Path.Count > 0)
        {
            var bounds = CurrentRoom.floorBounds;
            const float margin = 0.65f;
            if (bounds.size.x > margin * 2f && bounds.size.z > margin * 2f)
            {
                position.x = Mathf.Clamp(position.x, bounds.min.x + margin, bounds.max.x - margin);
                position.z = Mathf.Clamp(position.z, bounds.min.z + margin, bounds.max.z - margin);
            }
        }
        return position;
    }

    void LateUpdate()
    {
        if (!isChoosingReturn || m_Transitioning || m_Camera == null)
            return;
        var flatHead = Vector3.ProjectOnPlane(m_Camera.transform.position, Vector3.up);
        var movedFromOpen = Vector3.Distance(flatHead, m_ReturnOpenOrigin);
        if (movedFromOpen > 3.5f && Time.unscaledTime - m_ReturnOpenTime > 0.6f)
        {
            CloseReturnPicker();
            return;
        }
        if (movedFromOpen > 2.2f || (m_Desktop != null && m_Desktop.IsPointingAt(m_ReturnPicker.transform)))
        {
            m_ReturnOutsideGazeTime = 0f;
            m_RecenteringReturn = false;
            return;
        }
        var targetPosition = ComputeReturnPickerPosition(out var lookDirection);
        var toWindow = Vector3.ProjectOnPlane(m_ReturnPicker.transform.position - m_Camera.transform.position, Vector3.up);
        var angle = toWindow.sqrMagnitude > 0.0001f ? Vector3.Angle(lookDirection, toWindow.normalized) : 180f;
        if (!m_RecenteringReturn)
        {
            if (angle > 42f)
            {
                m_ReturnOutsideGazeTime += Time.unscaledDeltaTime;
                if (m_ReturnOutsideGazeTime >= 0.22f)
                    m_RecenteringReturn = true;
            }
            else
            {
                m_ReturnOutsideGazeTime = 0f;
            }
            return;
        }

        var next = Vector3.Lerp(m_ReturnPicker.transform.position, targetPosition,
            1f - Mathf.Exp(-7f * Time.unscaledDeltaTime));
        m_ReturnPicker.PlaceAt(next, m_Camera);
        if (Vector3.Distance(next, targetPosition) < 0.04f && angle < 8f)
        {
            m_ReturnPicker.PlaceAt(targetPosition, m_Camera);
            m_RecenteringReturn = false;
            m_ReturnOutsideGazeTime = 0f;
        }
    }

    internal void CloseReturnPicker()
    {
        m_RecenteringReturn = false;
        m_ReturnOutsideGazeTime = 0f;
        if (m_ReturnPicker == null) return;
        var obj = m_ReturnPicker.gameObject;
        m_ReturnPicker = null;
        obj.SetActive(false);
        Destroy(obj);
        m_Desktop.SetOpenWindowVisible(true);
    }

    public bool ExportFile(DesktopFileItem file)
    {
        if (LevelCompletionFlow.gameplayLocked || m_Transitioning || m_Path.Count == 0 || file == null || !file.isActiveAndEnabled ||
            file.isGrabbed || file.isBeingStored || file.gameObject.scene != CurrentRoom.scene)
            return false;
        var folder = CurrentRoom.folder;
        var parent = m_Path.Count == 1 ? m_DesktopRoom : m_Path[m_Path.Count - 2];
        file.AssignStoredFolder(parent.folder);
        file.GetComponent<XRGrabInteractable>().retainTransformParent = false;
        MoveToScene(file.gameObject, parent.scene, parent.root.transform);
        file.transform.position = folder.transform.position + new Vector3(1.3f, 0.7f, 0f);
        var body = file.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.position = file.transform.position;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        file.SuspendSuction();
        return true;
    }

    IEnumerator Navigate(FolderDropTarget destination, int returnDepth = -1)
    {
        m_Transitioning = true;
        if (destination == null)
            returnRequested?.Invoke(returnDepth, isChoosingReturn);
        m_Desktop.Close();
        CloseReturnPicker();
        var fade = DesktopSceneFade.For(m_Camera);
        var deadline = Time.unscaledTime + 15f;
        while (true)
        {
            if (!HasPendingStorage())
            {
                if (fade.covered)
                    break;
                yield return fade.Cover();
                // A file released during the fade may just have started its suction animation.
                continue;
            }
            if (Time.unscaledTime >= deadline)
            {
                Debug.LogError("Folder transition timed out waiting for file storage. Finish the animation and try again.", this);
                yield return fade.Reveal();
                m_Transitioning = false;
                yield break;
            }
            yield return null;
        }
        var previous = CurrentRoom;
        if (previous == m_DesktopRoom)
            m_DesktopSkybox = RenderSettings.skybox;
        var held = new List<DesktopFileItem>();
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsSortMode.None))
            if (file.gameObject.scene == previous.scene && file.isGrabbed)
                held.Add(file);
        var oldPosition = m_Origin.transform.position;
        var oldRotation = m_Origin.transform.rotation;
        previous.returnPosition = oldPosition;
        previous.returnHeadPosition = m_Camera.transform.position;
        previous.returnRotation = oldRotation;

        Room next;
        if (destination != null)
        {
            if (!m_Rooms.TryGetValue(destination, out next))
            {
                next = CreateRoom(destination);
                m_Rooms.Add(destination, next);
            }
            RevealRoomFiles(next);
            m_Path.Add(next);
        }
        else
        {
            m_Path.RemoveRange(returnDepth, m_Path.Count - returnDepth);
            next = CurrentRoom;
        }

        foreach (var file in held)
        {
            file.GetComponent<XRGrabInteractable>().retainTransformParent = false;
            file.AssignStoredFolder(null);
            MoveToScene(file.gameObject, next.scene, null);
        }
        CollectLooseFiles(previous);
        previous.root.SetActive(false);
        next.root.SetActive(true);
        SceneManager.SetActiveScene(next.scene);
        // RenderSettings belong to the active scene, including runtime-created folder scenes.
        if (next != m_DesktopRoom)
            RenderSettings.skybox = m_DesktopSkybox;

        var character = m_Origin.GetComponent<CharacterController>();
        var characterEnabled = character != null && character.enabled;
        if (characterEnabled)
            character.enabled = false;
        if (destination == null)
        {
            m_Origin.transform.SetPositionAndRotation(next.returnPosition, next.returnRotation);
            // Room-scale walking (including simulator WASD) can change the head offset without moving the rig.
            m_Origin.transform.position += Vector3.ProjectOnPlane(next.returnHeadPosition - m_Camera.transform.position, Vector3.up);
        }
        else
        {
            m_Origin.MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
            var height = m_Camera.transform.position.y - m_Origin.transform.position.y;
            m_Origin.MoveCameraToWorldLocation(next.spawn + Vector3.up * height);
        }
        var rotationChange = m_Origin.transform.rotation * Quaternion.Inverse(oldRotation);
        foreach (var file in held)
        {
            file.transform.SetPositionAndRotation(
                m_Origin.transform.position + rotationChange * (file.transform.position - oldPosition),
                rotationChange * file.transform.rotation);
            file.GetComponent<XRGrabInteractable>().SetTargetPose(
                new Pose(file.transform.position, file.transform.rotation));
            var body = file.GetComponent<Rigidbody>();
            body.position = file.transform.position;
            body.rotation = file.transform.rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        Physics.SyncTransforms();
        if (characterEnabled)
            character.enabled = true;
        // Let the new room settle behind the cover. Chapter changes own their own reveal.
        yield return null;
        if (!LevelCompletionFlow.gameplayLocked)
            yield return fade.Reveal();
        m_Transitioning = false;
    }

    bool HasPendingStorage()
    {
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsSortMode.None))
            if (file.gameObject.scene == CurrentRoom.scene && file.isBeingStored && !file.isStored)
                return true;
        return false;
    }

    void EnsureDesktopRoom()
    {
        if (m_DesktopRoom != null)
            return;
        var scene = m_Origin.gameObject.scene;
        var root = new GameObject("Desktop World");
        SceneManager.MoveGameObjectToScene(root, scene);
        m_DesktopRoom = new Room { scene = scene, root = root };
        foreach (var folder in FindObjectsByType<FolderDropTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (folder.gameObject.scene == scene && FolderDropTarget.FindContainingFolder(folder.transform) == null)
                folder.transform.SetParent(root.transform, true);
        foreach (var ground in FindObjectsByType<AdaptivePlaneBoundary>(FindObjectsSortMode.None))
            if (ground.gameObject.scene == scene)
                ground.transform.SetParent(root.transform, true);
        CollectLooseFiles(m_DesktopRoom);
    }

    static void CollectLooseFiles(Room room)
    {
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (file.gameObject.scene == room.scene && !file.isGrabbed && !file.isRecycled &&
                FolderDropTarget.FindContainingFolder(file.transform) == null)
                file.transform.SetParent(room.root.transform, true);
    }

    Room CreateRoom(FolderDropTarget folder)
    {
        if (!folder.TryGetComponent<FolderWorkspace>(out var workspace))
            workspace = folder.gameObject.AddComponent<FolderWorkspace>();
        var subfolders = workspace.GetSubfolders();
        var files = folder.GetStoredFilesSnapshot(out _);
        workspace.Reveal();
        var scene = SceneManager.CreateScene($"Folder - {folder.folderName} ({folder.GetInstanceID()})");
        var root = new GameObject("Folder Interior");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.SetActive(false);
        var room = new Room { scene = scene, root = root, folder = folder, spawn = new Vector3(0f, 0f, -3f) };
        var rows = Mathf.Max(Mathf.CeilToInt(subfolders.Count / 3f), Mathf.CeilToInt(files.Length / 3f));
        var size = Mathf.Max(12f, rows * 3f + 8f);
        room.floorBounds = new Bounds(Vector3.zero, new Vector3(size, 0f, size));
        room.folderPositions = DesktopFileLayout.FolderPositions(LayoutScene(m_DesktopRoom.scene),
            FolderPath(folder, this), room.floorBounds, room.spawn, ExitPosition(room), subfolders.Count);
        room.nextContentSlot = subfolders.Count;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Folder Ground";
        MoveToScene(floor, scene, root.transform);
        floor.transform.localScale = Vector3.one * (size / 10f);
        EnsureMaterials();
        floor.GetComponent<Renderer>().sharedMaterial = m_FloorMaterial;
        floor.AddComponent<AdaptivePlaneBoundary>();
        for (var index = 0; index < subfolders.Count; index++)
        {
            var child = subfolders[index];
            MoveToScene(child.gameObject, scene, root.transform);
            child.transform.position = room.folderPositions[index];
            child.gameObject.SetActive(true);
        }
        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            file.AssignStoredFolder(folder);
            var position = FilePosition(room, file);
            if (file.isStored)
                file.RevealStoredFile(position);
            MoveToScene(file.gameObject, scene, root.transform);
            file.transform.position = position;
            file.GetComponent<XRGrabInteractable>().retainTransformParent = false;
            file.gameObject.SetActive(true);
        }
        var pad = new GameObject("Exit Folder - Return to Parent", typeof(BoxCollider));
        MoveToScene(pad, scene, root.transform);
        pad.transform.SetPositionAndRotation(ExitPosition(room), Quaternion.identity);
        pad.transform.localScale = new Vector3(1.15f, 0.06f, 1.15f);
        pad.AddComponent<FolderExitPad>().Initialize(this, m_Camera.transform);
        pad.AddComponent<DesktopInteractionOutline>();
        pad.SetActive(m_ShowExitPads);
        return room;
    }

    void RevealRoomFiles(Room room)
    {
        var files = room.folder.GetStoredFilesSnapshot(out _);
        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            if (file.gameObject.scene == room.scene)
                continue;
            var position = FilePosition(room, file);
            if (file.isStored)
                file.RevealStoredFile(position);
            MoveToScene(file.gameObject, room.scene, room.root.transform);
            file.transform.position = position;
            file.gameObject.SetActive(true);
        }
    }

    static Vector3 ExitPosition(Room room)
    {
        // Keep the sign near the left edge of the entry view and the step surface clear of the wall.
        var x = room.floorBounds.min.x + 1.2f;
        var z = Mathf.Min(room.floorBounds.max.z - 1.2f, room.spawn.z + (room.spawn.x - x) * 1.18f);
        return new Vector3(x, room.floorBounds.max.y + 0.03f, z);
    }

    static Vector3 FilePosition(Room room, DesktopFileItem file)
    {
        if (!room.fileSlots.TryGetValue(file, out var position))
        {
            var occupied = new List<Vector3>(room.fileSlots.Values)
            {
                ExitPosition(room)
            };
            position = DesktopFileLayout.Position(room.floorBounds, room.nextContentSlot++,
                room.folderPositions, occupied, room.spawn);
            room.fileSlots.Add(file, position);
        }
        return position;
    }

    static void MoveToScene(GameObject obj, Scene scene, Transform parent)
    {
        obj.transform.SetParent(null, true);
        if (obj.scene != scene)
            SceneManager.MoveGameObjectToScene(obj, scene);
        obj.transform.SetParent(parent, true);
    }

    void EnsureMaterials()
    {
        if (m_FloorMaterial != null)
            return;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            throw new System.InvalidOperationException("Folder interiors require the project's URP Lit shader.");
        m_FloorMaterial = new Material(shader) { name = "Folder Interior Floor", color = new Color(0.18f, 0.23f, 0.3f) };
    }

    void OnDestroy()
    {
        foreach (var room in m_Rooms.Values)
            if (room.scene.IsValid() && room.scene.isLoaded)
                SceneManager.UnloadSceneAsync(room.scene);
        if (m_FloorMaterial != null)
            Destroy(m_FloorMaterial);
    }
}
