using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed class LevelOneTutorial : MonoBehaviour
{
    public enum Step
    {
        Inactive,
        MoveAndTurn,
        GrabAndDrop,
        EnterFolder,
        DropIntoFolder,
        ExtractFile,
        UseExitPad,
        Completed
    }

    const string BannerCanvasName = "Tutorial Guide Canvas";

    [SerializeField] DesktopGameHud m_Hud;
    [SerializeField] FolderDropTarget m_PracticeRoom;
    [SerializeField] FolderDropTarget m_PracticeDestination;
    [SerializeField] DesktopFileItem m_PracticeFile;
    DesktopFileItem m_Note;
    Camera m_PlayerCamera;
    Vector3 m_InitialPosition;
    Vector3 m_InitialForward;
    bool m_HasMoved;
    bool m_HasTurned;
    bool m_HasGrabbed;
    bool m_HasFiled;
    bool m_NavigationBound;

    Step m_Step = Step.Inactive;
    FolderDesktopController m_Desktop;
    FolderSceneNavigator m_Navigator;
    TutorialWaypointArrow m_Waypoint;
    DesktopInteractionOutline m_HighlightedOutline;
    Component m_HighlightedTarget;
    Canvas m_BannerCanvas;
    Text m_BannerTitle;
    Text m_BannerBody;
    string m_CurrentPrompt = string.Empty;

    public Step currentStep => m_Step;
    public bool isActive => m_Step != Step.Inactive && m_Step != Step.Completed;
    public bool isComplete => m_Step == Step.Completed;
    public Transform currentGuidedTarget => m_Waypoint != null ? m_Waypoint.currentTarget : null;
    public Component currentHighlightedTarget => m_HighlightedTarget;
    public string currentPrompt => m_CurrentPrompt;

    void Start() => Begin();

    public void Begin()
    {
        if (m_Step != Step.Inactive)
            return;
        if (m_Hud == null || m_PracticeRoom == null || m_PracticeDestination == null || m_PracticeFile == null)
            throw new MissingReferenceException("The tutorial scene needs its HUD, practice file, room and destination.");
        if (FolderDropTarget.FindContainingFolder(m_PracticeDestination.transform) != m_PracticeRoom ||
            m_PracticeDestination.hasSubfolders)
            throw new System.InvalidOperationException("Documents must be a leaf inside the tutorial's Practice folder.");
        m_PlayerCamera = Camera.main;
        if (m_PlayerCamera == null)
            throw new MissingReferenceException("The tutorial needs the player camera.");
        m_InitialPosition = m_PlayerCamera.transform.position;
        m_InitialForward = Vector3.ProjectOnPlane(m_PlayerCamera.transform.forward, Vector3.up).normalized;
        m_Desktop = m_Hud.GetComponent<FolderDesktopController>();
        m_Desktop.fileExtracted += OnFileExtracted;
        m_Note = m_PracticeFile;
        m_Note.Rename("file");
        m_Note.gameObject.SetActive(false);
        m_PracticeRoom.gameObject.SetActive(false);
        m_PracticeDestination.gameObject.SetActive(false);
        var grab = m_Note.GetComponent<XRGrabInteractable>();
        grab.selectEntered.AddListener(OnFileGrabbed);
        grab.selectExited.AddListener(OnFileDropped);
        m_Note.storageStarted += OnFileFiled;
        m_Hud.SetTokens(DesktopGameHud.TokenCapacity);
        m_Hud.SetDialogueSubtitle(string.Empty);
        m_Hud.SetObjectives(string.Empty);
        SetStep(Step.MoveAndTurn);
    }

    void Update()
    {
        if (!isActive)
            return;
        UpdateGuidance();
    }

    void LateUpdate()
    {
        if (!isActive || m_BannerCanvas == null || !m_BannerCanvas.gameObject.activeSelf)
            return;
        var camera = Camera.main;
        if (camera != null)
            PositionBanner(camera);
    }

    void UpdateGuidance()
    {
        if (m_Navigator == null && !m_Hud.TryGetComponent(out m_Navigator)) return;
        if (!m_NavigationBound)
        {
            m_Navigator.returnRequested += OnReturnRequested;
            m_Navigator.SetExitPadsVisible(false);
            m_NavigationBound = true;
        }
        if (m_Navigator.isTransitioning) return;
        if (m_Step == Step.MoveAndTurn)
        {
            m_HasMoved |= Vector3.ProjectOnPlane(m_PlayerCamera.transform.position - m_InitialPosition, Vector3.up).magnitude >= 0.35f;
            var forward = Vector3.ProjectOnPlane(m_PlayerCamera.transform.forward, Vector3.up);
            m_HasTurned |= forward.sqrMagnitude > 0.01f && Vector3.Angle(m_InitialForward, forward) >= 25f;
            if (m_HasMoved && m_HasTurned)
                SetStep(Step.GrabAndDrop);
        }
        if (m_Step == Step.EnterFolder && m_Navigator.currentRoomFolder == m_PracticeRoom)
        {
            BringPracticeFile();
            SetStep(Step.DropIntoFolder);
        }
        if (m_Step == Step.DropIntoFolder && m_HasFiled && m_Note.isStored &&
            m_Note.storedFolder == m_PracticeDestination)
            SetStep(Step.ExtractFile);
        switch (m_Step)
        {
            case Step.MoveAndTurn:
                GuideTo(null, false, "TUTORIAL (1/6) - Move & Turn",
                    "Use Left Thumbstick to move and Right Thumbstick to turn.\n" +
                    $"Move: {(m_HasMoved ? "done" : "try moving")}   Turn: {(m_HasTurned ? "done" : "try turning")}");
                break;
            case Step.GrabAndDrop:
                GuideTo(m_Note, !m_Note.isGrabbed, "TUTORIAL (2/6) - Grab & Drop",
                    "Point at file.docx and hold Grip to grab it.\nRelease Grip to drop it onto the desktop.");
                break;
            case Step.EnterFolder:
                GuideToLocation(m_PracticeRoom, "TUTORIAL (3/6) - Enter a Folder",
                    "Point at Practice and press Trigger to enter.\nCarry file.docx with you, or find it waiting inside.");
                break;
            case Step.DropIntoFolder:
                GuideTo(m_Note.isGrabbed || m_Note.isBeingStored ? m_PracticeDestination : m_Note, true,
                    "TUTORIAL (4/6) - File into a Folder",
                    "In Desktop/Practice, grab file.docx with Grip.\nRelease it close to Documents to drop it inside.");
                break;
            case Step.ExtractFile:
                GuideTo(m_PracticeDestination, true, "TUTORIAL (5/6) - Take a File Out",
                    "Trigger-click Documents to open its window.\nHold Trigger on file.docx and drag it outside the window.");
                break;
            case Step.UseExitPad:
                GuideBackToDesktop("TUTORIAL (6/6) - Return to the Previous Location");
                break;
        }
    }

    void SetStep(Step step)
    {
        m_Step = step;
        if (step == Step.GrabAndDrop)
            m_Note.gameObject.SetActive(true);
        else if (step == Step.EnterFolder)
            m_PracticeRoom.gameObject.SetActive(true);
        else if (step == Step.UseExitPad)
            m_Navigator.SetExitPadsVisible(true);
    }

    void OnFileGrabbed(SelectEnterEventArgs args)
    {
        if (m_Step == Step.GrabAndDrop)
            m_HasGrabbed = true;
    }

    void OnFileDropped(SelectExitEventArgs args)
    {
        if (m_Step == Step.GrabAndDrop && m_HasGrabbed && !args.isCanceled)
            SetStep(Step.EnterFolder);
    }

    void OnFileFiled(DesktopFileItem file)
    {
        if (m_Step == Step.DropIntoFolder && file.storedFolder == m_PracticeDestination)
            m_HasFiled = true;
    }

    void OnFileExtracted(FolderDropTarget source, DesktopFileItem file)
    {
        if (m_Step == Step.ExtractFile && source == m_PracticeDestination && file == m_Note)
            SetStep(Step.UseExitPad);
    }

    void OnReturnRequested(int depth, bool fromExitPad)
    {
        if (m_Step != Step.UseExitPad || depth != 0 || !fromExitPad)
            return;
        m_Step = Step.Completed;
        HideAllGuidance();
        m_Hud.SetObjectiveEntries(new[] { new DesktopGameHud.Objective("Tutorial complete.", true) });
        LevelCompletionFlow.For(m_Hud).Begin(LevelCompletionFlow.Chapter.Tutorial);
    }

    void BringPracticeFile()
    {
        var scene = SceneManager.GetActiveScene();
        if (m_Note.gameObject.scene == scene)
            return;
        var position = new Vector3(0f, 0.65f, -1.5f);
        if (m_Note.isStored)
            m_Note.RevealStoredFile(position);
        m_Note.AssignStoredFolder(null);
        m_Note.transform.SetParent(null, true);
        SceneManager.MoveGameObjectToScene(m_Note.gameObject, scene);
        m_Note.transform.position = position;
        var body = m_Note.GetComponent<Rigidbody>();
        body.position = position;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        m_Note.gameObject.SetActive(true);
        m_Note.SuspendSuction();
    }

    void GuideToLocation(Component target, string title, string prompt)
    {
        var activeScene = SceneManager.GetActiveScene();
        if (target.gameObject.activeInHierarchy && target.gameObject.scene == activeScene)
        {
            GuideTo(target, true, title, prompt);
            return;
        }
        for (var folder = m_Navigator.ContainingRoom(target.transform); folder != null;
             folder = m_Navigator.ContainingRoom(folder.transform))
        {
            if (!folder.gameObject.activeInHierarchy || folder.gameObject.scene != activeScene) continue;
            GuideTo(folder, true, title, $"Use Left Thumbstick to move and Right Thumbstick to turn.\nFollow the arrow to {folder.folderName} and press Trigger to enter.");
            return;
        }
        GuideBackToDesktop(title);
    }

    void GuideBackToDesktop(string title)
    {
        if (m_Navigator != null && m_Navigator.isChoosingReturn)
        {
            ClearHighlight();
            if (m_Waypoint != null)
                m_Waypoint.Hide();
            ShowBanner(title, "Point at Desktop in the Return menu and press Trigger to go back.");
            return;
        }
        var pad = FindFirstObjectByType<FolderExitPad>(FindObjectsInactive.Exclude);
        GuideTo(pad, true, title,
            "Follow the floor arrow to the X Exit Pad, step onto it (or point and press Trigger), and choose Desktop.");
    }

    void GuideTo(Component target, bool highlight, string title, string body)
    {
        ShowBanner(title, body);
        EnsureWaypoint();
        if (target != null && target.gameObject.activeInHierarchy)
        {
            m_Waypoint.SetTarget(target.transform);
            if (highlight)
                SetHighlight(target);
            else
                ClearHighlight();
        }
        else
        {
            m_Waypoint.Hide();
            ClearHighlight();
        }
    }

    void SetHighlight(Component target)
    {
        if (m_HighlightedTarget == target)
            return;
        ClearHighlight();
        if (target == null)
            return;
        if (!target.TryGetComponent<DesktopInteractionOutline>(out var outline))
            outline = target.gameObject.AddComponent<DesktopInteractionOutline>();
        outline.SetTutorialHighlight(true);
        m_HighlightedOutline = outline;
        m_HighlightedTarget = target;
    }

    void ClearHighlight()
    {
        if (m_HighlightedOutline != null)
            m_HighlightedOutline.SetTutorialHighlight(false);
        m_HighlightedOutline = null;
        m_HighlightedTarget = null;
    }

    void ShowBanner(string title, string body)
    {
        m_CurrentPrompt = title + "\n" + body;
        m_Hud.SetObjectiveEntries(new[] { new DesktopGameHud.Objective(title, false, body) });
        var camera = Camera.main;
        if (camera == null)
            return;
        EnsureBanner(camera);
        m_BannerTitle.text = title;
        m_BannerBody.text = body;
        PositionBanner(camera);
        m_BannerCanvas.enabled = true;
        m_BannerCanvas.gameObject.SetActive(true);
    }

    void EnsureBanner(Camera camera)
    {
        if (m_BannerCanvas != null)
            return;
        var existing = camera.transform.Find(BannerCanvasName);
        var obj = existing != null
            ? existing.gameObject
            : new GameObject(BannerCanvasName, typeof(RectTransform), typeof(Canvas));
        obj.transform.SetParent(camera.transform, false);
        var rect = (RectTransform)obj.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
        rect.sizeDelta = new Vector2(1020f, 168f);
        m_BannerCanvas = obj.GetComponent<Canvas>();
        m_BannerCanvas.renderMode = RenderMode.WorldSpace;
        m_BannerCanvas.worldCamera = camera;
        m_BannerCanvas.sortingOrder = 210;

        var background = DesktopUiStyle.Rect(rect, "Background", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        DesktopWindow.Stretch(background, Vector2.zero, Vector2.zero);
        DesktopUiStyle.Card(background, DesktopUiStyle.StatusPanel);
        foreach (var shadow in background.GetComponents<Shadow>())
            shadow.enabled = false;
        DesktopUiStyle.RoundedBorder(background, DesktopUiStyle.StatusBorder);
        DesktopUiStyle.CornerBrackets(background, DesktopUiStyle.HoloCyan, 16f, 2f);
        DesktopUiStyle.Hairline(rect, "Title Divider", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -54f), new Vector2(960f, 1.5f), DesktopUiStyle.HoloHairline);

        m_BannerTitle = DesktopWindow.Label(DesktopUiStyle.Rect(rect, "Title",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(960f, 40f)),
            28, TextAnchor.MiddleCenter);
        m_BannerTitle.font = DesktopUiStyle.DisplayFont;
        m_BannerTitle.color = DesktopUiStyle.HoloCyan;
        DesktopUiStyle.TextShadow(m_BannerTitle.rectTransform);

        m_BannerBody = DesktopWindow.Label(DesktopUiStyle.Rect(rect, "Body",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(960f, 98f)),
            24, TextAnchor.MiddleCenter);
        m_BannerBody.color = new Color(1f, 1f, 1f, 0.96f);
        DesktopUiStyle.TextShadow(m_BannerBody.rectTransform);

        DesktopUiStyle.ApplyHudOverlay(m_BannerCanvas);
    }

    void PositionBanner(Camera camera)
    {
        const float distance = 0.88f;
        const float verticalOffset = 0.118f;
        m_BannerCanvas.worldCamera = camera;
        m_BannerCanvas.transform.localScale = Vector3.one * 0.00055f;
        // Sit comfortably right below the AR visor top compass strip (~7.6 deg above eye center) with zero overlap on VR headsets.
        m_BannerCanvas.transform.SetPositionAndRotation(
            camera.transform.TransformPoint(new Vector3(0f, verticalOffset, distance)),
            camera.transform.rotation);
    }

    void EnsureWaypoint()
    {
        if (m_Waypoint != null)
            return;
        var obj = new GameObject("Tutorial Waypoint Arrow");
        obj.transform.SetParent(transform, false);
        m_Waypoint = obj.AddComponent<TutorialWaypointArrow>();
    }

    void HideAllGuidance()
    {
        m_CurrentPrompt = string.Empty;
        ClearHighlight();
        if (m_Waypoint != null)
            m_Waypoint.Hide();
        if (m_BannerCanvas != null)
        {
            m_BannerCanvas.enabled = false;
            m_BannerCanvas.gameObject.SetActive(false);
        }
    }

    void OnDisable() => HideAllGuidance();

    void OnDestroy()
    {
        HideAllGuidance();
        if (m_Desktop != null)
            m_Desktop.fileExtracted -= OnFileExtracted;
        if (m_Navigator != null)
            m_Navigator.returnRequested -= OnReturnRequested;
        if (m_Note != null)
        {
            var grab = m_Note.GetComponent<XRGrabInteractable>();
            grab.selectEntered.RemoveListener(OnFileGrabbed);
            grab.selectExited.RemoveListener(OnFileDropped);
            m_Note.storageStarted -= OnFileFiled;
        }
    }
}
