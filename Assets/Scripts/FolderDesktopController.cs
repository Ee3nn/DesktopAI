using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Interaction.Toolkit;

public sealed class FolderDesktopController : MonoBehaviour
{
    public const string LeftOpenBinding = "<XRController>{LeftHand}/triggerPressed";
    public const string RightOpenBinding = "<XRController>{RightHand}/triggerPressed";

    static readonly Vector2 DesktopSize = new(900f, 600f);
    const string DragTutorial = "Hold trigger on a file. Drag outside to grab it.\nDrag empty space to scroll.";
    const string RestoreTutorial = "Hold trigger on a file. Drag outside to restore it.\nDrag empty space to scroll.";
    static bool s_HasShownTutorial;

    readonly Dictionary<DesktopFileItem, Vector2> m_IconPositions = new();
    Canvas m_Canvas;
    RectTransform m_Workspace;
    RectTransform m_Viewport;
    ScrollRect m_Scroll;
    Vector2 m_ViewportSize;
    float m_ContentHeight;
    bool m_ShowTutorial;
    FolderDropTarget m_OpenFolder;
    RecycleBin m_OpenBin;
    Camera m_PlayerCamera;
    bool m_OpenOnLeft;
    int m_DisplayedContentsVersion = -1;
    InputAction m_LeftOpenAction;
    InputAction m_RightOpenAction;
    FolderSceneNavigator m_Navigator;
    DesktopWindow m_Window;
    Text m_DragHint;
    readonly Dictionary<XRBaseInteractor, bool> m_ExtractingHands = new();
    readonly List<IXRInteractor> m_PointingInteractors = new();
    XRInteractionManager m_InteractionManager;

    public bool isOpen => m_OpenFolder != null || m_OpenBin != null;
    public bool isOpenOnLeft => isOpen && m_OpenOnLeft;
    public bool isOpenOnRight => isOpen && !m_OpenOnLeft;
    public FolderDropTarget openFolder => m_OpenFolder;
    public RecycleBin openBin => m_OpenBin;
    public event System.Action<FolderDropTarget, DesktopFileItem> fileInspected;
    public event System.Action<FolderDropTarget, DesktopFileItem> fileExtracted;

    internal void InspectFile(DesktopFileItem file)
    {
        if (!LevelCompletionFlow.gameplayLocked && m_OpenFolder != null && m_Canvas.isActiveAndEnabled &&
            file != null && file.isStored && file.storedFolder == m_OpenFolder)
            fileInspected?.Invoke(m_OpenFolder, file);
    }

    internal void SetOpenWindowVisible(bool visible)
    {
        if (isOpen)
            m_Window.SetVisible(visible);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetTutorial() => s_HasShownTutorial = false;

    void OnEnable()
    {
        if (Application.isPlaying)
            EnableInput();
    }

    void OnDisable()
    {
        ReleaseExtractedFiles(true);
        ReleaseExtractedFiles(false);
        DisableInput();
        Close();
    }

    void LateUpdate()
    {
        UpdatePointerFeedback();
        if (!isOpen)
            return;

        if (m_PlayerCamera == null)
        {
            Close();
            return;
        }

        var version = m_OpenFolder != null ? m_OpenFolder.contentsVersion : m_OpenBin.contentsVersion;
        if (m_DisplayedContentsVersion != version)
            RebuildIcons();
        UpdateWorkspaceSize();
    }

    public void SetAnchors(Transform leftHand, Transform rightHand, Camera playerCamera)
    {
        m_PlayerCamera = playerCamera;
        if (Application.isPlaying && playerCamera != null &&
            playerCamera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() != null)
        {
            if (m_Navigator == null && !TryGetComponent(out m_Navigator))
                m_Navigator = gameObject.AddComponent<FolderSceneNavigator>();
            m_Navigator.Initialize(playerCamera, this);
        }
    }

    public void Open(FolderDropTarget folder, bool onLeftHand)
    {
        if (LevelCompletionFlow.gameplayLocked || folder == null || !folder.gameObject.activeInHierarchy ||
            (m_Navigator != null && m_Navigator.isTransitioning))
            return;
        if (m_Navigator != null && m_Navigator.isChoosingReturn)
        {
            // A world-folder click replaces the picker and any leaf window it was hiding.
            Close();
            m_Navigator.CloseReturnPicker();
        }
        else if (m_OpenFolder == folder)
            return;
        else if (isOpen)
            Close();

        if (folder.hasSubfolders || folder.isDesktopShortcut)
        {
            Close();
            if (m_Navigator == null)
            {
                Debug.LogError("Folder scene navigation requires the player XR camera to be assigned.", this);
                return;
            }
            if (folder.isDesktopShortcut)
                StartCoroutine(m_Navigator.ReturnToDesktop());
            else
                m_Navigator.Enter(folder);
            return;
        }

        EnsureDesktop();
        m_OpenFolder = folder;
        m_OpenBin = null;
        m_Window.title.text = string.IsNullOrWhiteSpace(folder.folderName) ? folder.name : folder.folderName.Trim();
        m_ShowTutorial = !s_HasShownTutorial;
        if (m_PlayerCamera != null)
            s_HasShownTutorial = true;
        m_DragHint.gameObject.SetActive(m_ShowTutorial);
        m_DragHint.text = DragTutorial;
        DesktopWindow.Stretch(m_Viewport, new Vector2(24f, m_ShowTutorial ? 112f : 16f), new Vector2(24f, 88f));
        m_OpenOnLeft = onLeftHand;
        m_DisplayedContentsVersion = -1;
        m_Canvas.gameObject.SetActive(true);
        m_Canvas.enabled = true;
        Canvas.ForceUpdateCanvases();
        RebuildIcons();
        m_Scroll.StopMovement();
        m_Scroll.verticalNormalizedPosition = 1f;
        UpdatePlacement();
    }

    public void OpenBin(RecycleBin bin, bool onLeftHand)
    {
        if (LevelCompletionFlow.gameplayLocked || bin == null || !bin.gameObject.activeInHierarchy ||
            (m_Navigator != null && m_Navigator.isTransitioning))
            return;
        if (m_Navigator != null && m_Navigator.isChoosingReturn)
        {
            Close();
            m_Navigator.CloseReturnPicker();
        }
        else if (m_OpenBin == bin)
            return;
        else if (isOpen)
            Close();

        EnsureDesktop();
        m_OpenFolder = null;
        m_OpenBin = bin;
        m_Window.title.text = "Trash Bin";
        m_ShowTutorial = true;
        m_DragHint.gameObject.SetActive(true);
        m_DragHint.text = RestoreTutorial;
        m_DragHint.color = Color.white;
        DesktopWindow.Stretch(m_Viewport, new Vector2(24f, 112f), new Vector2(24f, 88f));
        m_OpenOnLeft = onLeftHand;
        m_DisplayedContentsVersion = -1;
        m_Canvas.gameObject.SetActive(true);
        m_Canvas.enabled = true;
        Canvas.ForceUpdateCanvases();
        RebuildIcons();
        m_Scroll.StopMovement();
        m_Scroll.verticalNormalizedPosition = 1f;
        UpdatePlacement();
    }

    public void Close()
    {
        m_OpenFolder = null;
        m_OpenBin = null;
        m_DisplayedContentsVersion = -1;
        if (m_Canvas != null)
        {
            m_Canvas.enabled = false;
            m_Canvas.gameObject.SetActive(false);
        }
    }

    void EnableInput()
    {
        if (m_LeftOpenAction != null || m_RightOpenAction != null)
            return;

        m_LeftOpenAction = CreateOpenAction("Open Left Folder", LeftOpenBinding);
        m_RightOpenAction = CreateOpenAction("Open Right Folder", RightOpenBinding);
        m_LeftOpenAction.performed += OnLeftOpenPerformed;
        m_RightOpenAction.performed += OnRightOpenPerformed;
        m_LeftOpenAction.canceled += OnLeftReleased;
        m_RightOpenAction.canceled += OnRightReleased;
        m_LeftOpenAction.Enable();
        m_RightOpenAction.Enable();
    }

    static InputAction CreateOpenAction(string name, string binding)
    {
        return new InputAction(name, InputActionType.Button, binding);
    }

    void DisableInput()
    {
        if (m_LeftOpenAction != null)
        {
            m_LeftOpenAction.performed -= OnLeftOpenPerformed;
            m_LeftOpenAction.canceled -= OnLeftReleased;
            m_LeftOpenAction.Dispose();
            m_LeftOpenAction = null;
        }
        if (m_RightOpenAction != null)
        {
            m_RightOpenAction.performed -= OnRightOpenPerformed;
            m_RightOpenAction.canceled -= OnRightReleased;
            m_RightOpenAction.Dispose();
            m_RightOpenAction = null;
        }
    }

    void OnLeftOpenPerformed(InputAction.CallbackContext context)
    {
        TryOpenPointedFolder(true);
    }

    void OnRightOpenPerformed(InputAction.CallbackContext context)
    {
        TryOpenPointedFolder(false);
    }

    void OnLeftReleased(InputAction.CallbackContext context) => ReleaseExtractedFiles(true);
    void OnRightReleased(InputAction.CallbackContext context) => ReleaseExtractedFiles(false);

    public bool TryExtractFile(DesktopFileItem file, XRBaseInteractor hand, Vector3 position)
    {
        if (LevelCompletionFlow.gameplayLocked)
            return false;
        var sourceFolder = m_OpenFolder;
        var fromFolder = m_OpenFolder != null && file != null && file.storedFolder == m_OpenFolder && file.isStored;
        var fromBin = m_OpenBin != null && file != null && file.isRecycled && m_OpenBin.Contains(file);
        if (!fromFolder && !fromBin)
        {
            Debug.LogWarning("Only a finished stored or recycled file in the open window can be dragged out.", this);
            return false;
        }
        if (hand != null && !hand.hasSelection && !hand.isPerformingManualInteraction)
            m_ExtractingHands.Remove(hand);
        if (hand == null || !hand.isActiveAndEnabled || hand.interactionManager == null ||
            hand.hasSelection || m_ExtractingHands.ContainsKey(hand))
        {
            Debug.LogWarning("Drag the file out with a free controller ray.", this);
            return false;
        }
        var grab = file.GetComponent<XRGrabInteractable>();
        var scene = fromFolder ? m_OpenFolder.gameObject.scene : m_OpenBin.gameObject.scene;
        if (fromFolder)
            file.RevealStoredFile(position);
        else if (!m_OpenBin.ExtractRecycled(file, position))
            return false;
        if (file.gameObject.scene != scene)
            SceneManager.MoveGameObjectToScene(file.gameObject, scene);
        grab.retainTransformParent = false;
        // Selection can reset a ray's attach point to the hand or a stale physics hit.
        // Use the file's own attach pose, then anchor the ray at the extraction point.
        var matchPosition = grab.matchAttachPosition;
        var matchRotation = grab.matchAttachRotation;
        try
        {
            grab.matchAttachPosition = false;
            grab.matchAttachRotation = false;
            hand.StartManualInteraction((IXRSelectInteractable)grab);
        }
        finally
        {
            grab.matchAttachPosition = matchPosition;
            grab.matchAttachRotation = matchRotation;
        }
        if (!grab.isSelected)
        {
            Debug.LogError("Could not transfer the file into the controller grab.", file);
            if (fromFolder)
            {
                file.transform.SetParent(m_OpenFolder.transform, true);
                file.gameObject.SetActive(false);
            }
            else
                m_OpenBin.Recycle(file);
            return false;
        }
        var fileAttach = grab.GetAttachTransform(hand);
        if (hand is NearFarInteractor nearFar)
            nearFar.interactionAttachController.MoveTo(fileAttach.position);
        else
            hand.GetAttachTransform(grab).position = fileAttach.position;
        hand.GetAttachTransform(grab).rotation = fileAttach.rotation;
        grab.SetTargetPose(new Pose(position, file.transform.rotation));
        m_IconPositions.Remove(file);
        m_ExtractingHands.Add(hand, IsRayForHand(hand, true));
        fileExtracted?.Invoke(sourceFolder, file);
        return true;
    }

    void ReleaseExtractedFiles(bool left)
    {
        var released = new List<XRBaseInteractor>();
        foreach (var pair in m_ExtractingHands)
        {
            if (pair.Value != left)
                continue;
            if (pair.Key != null && pair.Key.isPerformingManualInteraction)
                pair.Key.EndManualInteraction();
            released.Add(pair.Key);
        }
        foreach (var hand in released)
            m_ExtractingHands.Remove(hand);
    }

    void TryOpenPointedFolder(bool leftHand)
    {
        if (LevelCompletionFlow.gameplayLocked || (m_Navigator != null && m_Navigator.isTransitioning))
            return;

        var interactors = FindObjectsByType<XRBaseInteractor>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
        foreach (var interactor in interactors)
        {
            if (!interactor.isActiveAndEnabled ||
                interactor is not IXRRayProvider rayProvider ||
                !IsRayForHand(interactor, leftHand))
                continue;
            if (!TryResolveWorldPointer(interactor, rayProvider, out var target))
                return;
            var folder = target != null ? target.GetComponentInParent<FolderDropTarget>() : null;
            if (folder != null)
            {
                folder.GetComponent<DesktopInteractionOutline>()?.ShowClick();
                Open(folder, leftHand);
                return;
            }
            var bin = target != null ? target.GetComponentInParent<RecycleBin>() : null;
            if (bin != null)
            {
                bin.GetComponent<DesktopInteractionOutline>()?.ShowClick();
                OpenBin(bin, leftHand);
                return;
            }
            var exitPad = target != null ? target.GetComponentInParent<FolderExitPad>() : null;
            if (exitPad != null && m_Navigator != null)
            {
                exitPad.GetComponent<DesktopInteractionOutline>()?.ShowClick();
                m_Navigator.ChooseReturn();
                return;
            }
            var file = target != null ? target.GetComponentInParent<DesktopFileItem>() : null;
            var room = m_Navigator != null ? m_Navigator.currentRoomFolder : null;
            if (file != null && room != null && !isOpen && !m_Navigator.isChoosingReturn && !file.isBeingStored &&
                !file.isGrabbed && file.gameObject.scene == SceneManager.GetActiveScene())
            {
                file.GetComponent<DesktopInteractionOutline>()?.ShowClick();
                fileInspected?.Invoke(room, file);
                return;
            }
        }
    }

    void UpdatePointerFeedback()
    {
        if (!Application.isPlaying || LevelCompletionFlow.gameplayLocked)
            return;
        if (m_InteractionManager == null)
            m_InteractionManager = FindFirstObjectByType<XRInteractionManager>();
        if (m_InteractionManager == null)
            return;
        m_InteractionManager.GetRegisteredInteractors(m_PointingInteractors);
        foreach (var registered in m_PointingInteractors)
        {
            if (registered is not XRBaseInteractor interactor || !interactor.isActiveAndEnabled ||
                interactor is not IXRRayProvider ray || interactor.hasSelection)
                continue;
            if (!TryResolveWorldPointer(interactor, ray, out var target) || target == null)
                continue;
            var outline = target.GetComponentInParent<DesktopInteractionOutline>();
            if (outline != null)
            {
                var pressed = IsRayForHand(interactor, true) ? m_LeftOpenAction?.IsPressed() == true :
                    IsRayForHand(interactor, false) && m_RightOpenAction?.IsPressed() == true;
                outline.ShowPointer(pressed);
            }
        }
    }

    internal bool IsPointingAt(Transform uiRoot)
    {
        if (uiRoot == null || !uiRoot.gameObject.activeInHierarchy)
            return false;
        if (m_InteractionManager == null)
            m_InteractionManager = FindFirstObjectByType<XRInteractionManager>();
        if (m_InteractionManager == null)
            return false;
        m_InteractionManager.GetRegisteredInteractors(m_PointingInteractors);
        foreach (var registered in m_PointingInteractors)
        {
            if (registered is not XRBaseInteractor interactor || !interactor.isActiveAndEnabled)
                continue;
            if (TryGetCurrentUIRaycast(interactor, out var hit) && hit.gameObject != null &&
                hit.gameObject.transform.IsChildOf(uiRoot))
                return true;
        }
        return false;
    }

    static bool TryResolveWorldPointer(XRBaseInteractor interactor, IXRRayProvider ray, out Transform target)
    {
        if (TryGetCurrentUIRaycast(interactor, out var hit) && hit.gameObject != null && hit.gameObject.activeInHierarchy)
        {
            var label = hit.gameObject.GetComponentInParent<BlockWorldLabel>();
            target = label != null && (label.TryGetComponent<FolderDropTarget>(out _) ||
                label.TryGetComponent<RecycleBin>(out _)) ? label.transform : null;
            return target != null; // Other UI owns this trigger, not the world behind it.
        }
        target = FindPointedTransform(interactor, ray);
        return true;
    }

    static bool TryGetCurrentUIRaycast(XRBaseInteractor interactor, out RaycastResult result)
    {
        if (interactor is XRRayInteractor controllerRay)
            return controllerRay.TryGetCurrentUIRaycastResult(out result);
        if (interactor is NearFarInteractor nearFarRay)
            return nearFarRay.TryGetCurrentUIRaycastResult(out result);

        result = default;
        return false;
    }

    static FolderDropTarget FindPointedFolder(
        XRBaseInteractor interactor,
        IXRRayProvider rayProvider)
    {
        var target = FindPointedTransform(interactor, rayProvider);
        return target != null ? target.GetComponentInParent<FolderDropTarget>() : null;
    }

    static Transform FindPointedTransform(
        XRBaseInteractor interactor,
        IXRRayProvider rayProvider)
    {
        if (!interactor.isActiveAndEnabled)
            return null;

        if (interactor is XRRayInteractor controllerRay &&
            controllerRay.TryGetCurrent3DRaycastHit(out var currentHit))
            return currentHit.collider.transform;

        var nearFar = interactor as NearFarInteractor;
        // XRI keeps rayEndTransform from the last interactable even when the beam now hits a plain folder collider.
        if (nearFar != null && nearFar.TryGetCurveEndPoint(out _) is EndPointType.ValidCastHit or EndPointType.EmptyCastHit &&
            rayProvider.rayEndTransform != null)
            return rayProvider.rayEndTransform;

        var origin = nearFar != null ? nearFar.curveOrigin : rayProvider.GetOrCreateRayOrigin();
        var direction = rayProvider.rayEndPoint - origin.position;
        var distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            direction = origin.forward;
            distance = interactor is XRRayInteractor fallbackControllerRay
                ? fallbackControllerRay.maxRaycastDistance
                : 10f;
        }
        else
        {
            direction /= distance;
            distance += 0.05f;
        }

        LayerMask layerMask = Physics.DefaultRaycastLayers;
        if (interactor is XRRayInteractor maskedControllerRay)
            layerMask = maskedControllerRay.raycastMask;
        return Physics.Raycast(
            origin.position,
            direction,
            out var fallbackHit,
            distance,
            layerMask,
            QueryTriggerInteraction.Ignore)
            ? fallbackHit.collider.transform
            : null;
    }

    public static bool IsRayForHand(XRBaseInteractor ray, bool leftHand)
    {
        if (ray == null)
            return false;

        if (ray.handedness == InteractorHandedness.Left)
            return leftHand;
        if (ray.handedness == InteractorHandedness.Right)
            return !leftHand;

        var current = ray.transform;
        while (current != null)
        {
            if (current.name.Contains("Left"))
                return leftHand;
            if (current.name.Contains("Right"))
                return !leftHand;
            current = current.parent;
        }
        return false;
    }

    void EnsureDesktop()
    {
        if (m_Canvas != null)
            return;

        EnsureEventSystem();
        var root = new GameObject("Folder Desktop Canvas", typeof(RectTransform), typeof(Canvas),
            typeof(TrackedDeviceGraphicRaycaster));
        root.transform.SetParent(transform, false);
        m_Canvas = root.GetComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        m_Canvas.sortingOrder = 120;
        var rootRect = (RectTransform)root.transform;
        rootRect.sizeDelta = DesktopSize;
        rootRect.localScale = Vector3.one * 0.00125f;

        m_Window = DesktopWindow.ConfigureStatus(m_Canvas, "Folder", Close);

        m_Viewport = DesktopUiStyle.Rect(rootRect, "Workspace", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
        m_Viewport.gameObject.AddComponent<RectMask2D>();
        var scrollSurface = m_Viewport.gameObject.AddComponent<Image>();
        scrollSurface.color = Color.clear;
        scrollSurface.raycastTarget = true;
        m_Workspace = DesktopUiStyle.Rect(m_Viewport, "Content", new Vector2(0f, 1f),
            new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
        m_Workspace.anchorMax = Vector2.one;
        m_Scroll = m_Viewport.gameObject.AddComponent<FolderScrollRect>();
        m_Scroll.viewport = m_Viewport;
        m_Scroll.content = m_Workspace;
        m_Scroll.horizontal = false;
        m_Scroll.vertical = true;
        m_Scroll.movementType = ScrollRect.MovementType.Clamped;
        m_Scroll.inertia = false;
        m_Scroll.scrollSensitivity = 48f;
        m_DragHint = DesktopWindow.Label(DesktopUiStyle.Rect(rootRect, "Drag Hint",
            Vector2.zero, Vector2.zero, new Vector2(24f, 16f), new Vector2(852f, 80f)),
            24, TextAnchor.MiddleCenter);
        m_DragHint.font = DesktopUiStyle.TelemetryFont;
        DesktopUiStyle.TextShadow(m_DragHint.rectTransform);
        m_DragHint.text = DragTutorial;
        m_DragHint.color = Color.white;
        m_Canvas.enabled = false;
    }

    void RebuildIcons()
    {
        if (!isOpen || m_Workspace == null)
            return;

        for (var index = m_Workspace.childCount - 1; index >= 0; index--)
        {
            var child = m_Workspace.GetChild(index);
            if (child.name.StartsWith("File Icon"))
            {
                child.gameObject.SetActive(false);
                // Rect looks up icons by name. Do not reuse an icon awaiting deferred destruction.
                child.SetParent(null, false);
                if (Application.isPlaying)
                    Destroy(child.gameObject);
                else
                    DestroyImmediate(child.gameObject);
            }
        }

        var files = m_OpenFolder != null
            ? m_OpenFolder.GetStoredFilesSnapshot(out var contentsVersion)
            : m_OpenBin.GetRecycledFilesSnapshot(out contentsVersion);
        m_ContentHeight = Mathf.CeilToInt(files.Length / 3f) * 192f + 12f;
        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            if (file == null)
                continue;

            var icon = CreateIcon(file, index);
            if (m_IconPositions.TryGetValue(file, out var savedPosition))
            {
                icon.anchoredPosition = savedPosition;
                m_ContentHeight = Mathf.Max(m_ContentHeight, -savedPosition.y + icon.rect.height + 12f);
            }
        }
        m_ViewportSize = Vector2.zero;
        UpdateWorkspaceSize();
        m_DisplayedContentsVersion = contentsVersion;
    }

    void UpdateWorkspaceSize()
    {
        if (m_Viewport == null || m_ViewportSize == m_Viewport.rect.size)
            return;
        var scrollPosition = Mathf.Clamp01(m_Scroll.verticalNormalizedPosition);
        m_ViewportSize = m_Viewport.rect.size;
        m_Workspace.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            Mathf.Max(m_ViewportSize.y, m_ContentHeight));
        foreach (var icon in m_Workspace.GetComponentsInChildren<FolderDesktopIcon>())
        {
            if (icon.isDragging) continue;
            var rect = (RectTransform)icon.transform;
            var position = rect.anchoredPosition;
            position.x = Mathf.Clamp(position.x, 0f, Mathf.Max(0f, m_ViewportSize.x - rect.rect.width));
            rect.anchoredPosition = position;
        }
        m_Scroll.verticalNormalizedPosition = scrollPosition;
    }

    RectTransform CreateIcon(DesktopFileItem file, int index)
    {
        var icon = DesktopUiStyle.Rect(m_Workspace, $"File Icon {file.GetInstanceID()}",
            new Vector2(0f, 1f), new Vector2(0f, 1f), GridPosition(index), new Vector2(250f, 180f));
        var iconImage = DesktopUiStyle.Card(icon, DesktopUiStyle.StatusTile);
        DesktopUiStyle.RoundedBorder(icon, DesktopUiStyle.HoloHairline);
        DesktopUiStyle.Frame(icon, Color.clear, 2f);
        iconImage.raycastTarget = true;
        var fileShape = DesktopUiStyle.Rect(icon, "File", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(88f, 84f));
        DesktopUiStyle.FileGlyphForFile(fileShape, file.fileType, file.fileName);
        var label = DesktopWindow.Label(DesktopUiStyle.Rect(icon, "Name", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(240f, 76f)),
            22, TextAnchor.MiddleCenter);
        label.color = Color.white;
        label.font = DesktopUiStyle.DisplayFont;
        DesktopUiStyle.TextShadow(label.rectTransform);
        var extension = string.IsNullOrWhiteSpace(file.fileType) ? string.Empty : $".{file.fileType.Trim().TrimStart('.')}";
        label.text = $"{file.fileName}{extension}";
        var drag = icon.gameObject.AddComponent<FolderDesktopIcon>();
        drag.Initialize(m_Workspace, file, SaveIconPosition);
        return icon;
    }

    static Vector2 GridPosition(int index)
    {
        const float horizontal = 274f;
        const float vertical = 192f;
        return new Vector2(16f + index % 3 * horizontal, -12f - index / 3 * vertical);
    }

    public void ShowDragHint(bool dragging, bool nearEdge = false)
    {
        if (m_DragHint == null)
            return;
        if (m_ShowTutorial)
        {
            if (m_OpenBin != null)
                m_DragHint.text = dragging
                    ? nearEdge ? "Keep dragging past the border to restore the file" : "Drag outside any edge to restore this file"
                    : RestoreTutorial;
            else
                m_DragHint.text = dragging
                    ? nearEdge ? "Keep dragging past the border to grab the file" : "Drag outside any edge to take this file out"
                    : DragTutorial;
        }
        m_DragHint.color = dragging ? DesktopUiStyle.Accent : Color.white;
        DesktopUiStyle.RoundedBorder((RectTransform)m_Canvas.transform.Find("Desktop"),
            dragging ? DesktopUiStyle.Accent : DesktopUiStyle.StatusBorder);
    }

    void SaveIconPosition(DesktopFileItem file, Vector2 position)
    {
        if (file != null)
            m_IconPositions[file] = position;
    }

    void UpdatePlacement()
    {
        if (m_Canvas == null || m_PlayerCamera == null)
        {
            if (m_Canvas != null)
                m_Canvas.enabled = false;
            return;
        }

        var cameraTransform = m_PlayerCamera.transform;
        var targetPosition = cameraTransform.position +
            cameraTransform.forward * 1.05f -
            cameraTransform.up * 0.04f;
        var directionFromPlayer = targetPosition - cameraTransform.position;
        if (directionFromPlayer.sqrMagnitude <= 0.0001f)
            return;

        m_Window.PlaceAt(targetPosition, m_PlayerCamera);
        m_Canvas.enabled = true;
    }

    static void EnsureEventSystem()
    {
        if (EventSystem.current != null)
            return;

        new GameObject("XR UI EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
    }
}
