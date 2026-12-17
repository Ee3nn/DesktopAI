using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed class LevelOneTutorial : MonoBehaviour
{
    public enum Step
    {
        Inactive,
        MoveAndTurn,
        CheckDisplay,
        GrabAndDrop,
        EnterFolder,
        DropIntoFolder,
        ExtractFile,
        UseExitPad,
        Completed
    }

    [SerializeField] DesktopGameHud m_Hud;
    [SerializeField] FolderDropTarget m_PracticeRoom;
    [SerializeField] FolderDropTarget m_PracticeDestination;
    [SerializeField] DesktopFileItem m_PracticeFile;
    DesktopFileItem m_Note;
    Camera m_PlayerCamera;
    DesktopWallStatus m_Wall;
    float m_LookTime;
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
    DesktopInteractionOutline m_HighlightedOutline;
    Component m_HighlightedTarget;
    string m_CurrentPrompt = string.Empty;

    public Step currentStep => m_Step;
    public bool isActive => m_Step != Step.Inactive && m_Step != Step.Completed;
    public bool isComplete => m_Step == Step.Completed;
    public Transform currentGuidedTarget { get; private set; }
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
        m_Wall = FindFirstObjectByType<DesktopWallStatus>();
        if (m_Wall == null)
            throw new MissingReferenceException("The tutorial needs the desktop's wall display.");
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
        m_Hud.SetTutorialCaption("Move with the left stick. Turn with the right stick.");
        m_Hud.SetObjectives(string.Empty);
        SetStep(Step.MoveAndTurn);
    }

    void Update()
    {
        if (!isActive)
            return;
        UpdateGuidance();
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
        if (m_Step == Step.EnterFolder && m_Navigator.currentRoomFolder == m_PracticeRoom)
        {
            m_Wall = FindFirstObjectByType<DesktopWallStatus>();
            m_PracticeDestination.transform.position = new Vector3(1.45f, 0.45f, 1.1f);
            BringPracticeFile();
            SetStep(Step.DropIntoFolder);
        }
        if (m_Navigator.isTransitioning) return;
        if (m_Step == Step.MoveAndTurn)
        {
            var moved = m_HasMoved;
            var turned = m_HasTurned;
            m_HasMoved |= Vector3.ProjectOnPlane(m_PlayerCamera.transform.position - m_InitialPosition, Vector3.up).magnitude >= 0.35f;
            var forward = Vector3.ProjectOnPlane(m_PlayerCamera.transform.forward, Vector3.up);
            m_HasTurned |= forward.sqrMagnitude > 0.01f && Vector3.Angle(m_InitialForward, forward) >= 25f;
            if (m_HasMoved && m_HasTurned)
            {
                m_Hud.FinishTutorialCaption();
                SetStep(Step.CheckDisplay);
            }
            else if (moved != m_HasMoved || turned != m_HasTurned)
                m_Hud.SetTutorialCaption(m_HasMoved ? "Turn with the right stick." : "Move with the left stick.");
        }
        if (m_Step == Step.CheckDisplay)
        {
            if (!m_Hud.hasDialogue)
                m_Hud.SetTutorialCaption("Look at the wall display. It shows your next objective.");
            var panel = m_Wall.display;
            var toDisplay = panel.TransformPoint(panel.rect.center) - m_PlayerCamera.transform.position;
            m_LookTime = Vector3.Angle(m_PlayerCamera.transform.forward, toDisplay) < 18f
                ? m_LookTime + Mathf.Min(Time.unscaledDeltaTime, 0.1f) : 0f;
            if (m_LookTime >= 1.25f)
            {
                m_Hud.FinishTutorialCaption();
                SetStep(Step.GrabAndDrop);
            }
        }
        if (m_Step == Step.DropIntoFolder && m_HasFiled && m_Note.isStored &&
            m_Note.storedFolder == m_PracticeDestination)
            SetStep(Step.ExtractFile);
        switch (m_Step)
        {
            case Step.MoveAndTurn:
                GuideTo(null, false, "TUTORIAL (1/7) - Move & Turn",
                    "Use Left Thumbstick to move and Right Thumbstick to turn.\n" +
                    $"Move: {(m_HasMoved ? "done" : "try moving")}   Turn: {(m_HasTurned ? "done" : "try turning")}");
                break;
            case Step.CheckDisplay:
                GuideTo(m_Wall.display, false, "TUTORIAL (2/7) - Check the Wall Display",
                    "Check this display for your objectives and remaining tokens.\nNext: pick up file.docx and drop it onto the desktop.");
                break;
            case Step.GrabAndDrop:
                GuideTo(m_Note, true, "TUTORIAL (3/7) - Grab & Drop",
                    "Point at file.docx and hold Grip to grab it.\nRelease Grip to drop it onto the desktop.");
                break;
            case Step.EnterFolder:
                GuideToLocation(m_PracticeRoom, "TUTORIAL (4/7) - Enter a Folder",
                    "Point at Practice and press Trigger to enter.\nCarry file.docx with you, or find it waiting inside.");
                break;
            case Step.DropIntoFolder:
                GuideTo(m_Note.isGrabbed || m_Note.isBeingStored ? m_PracticeDestination : m_Note, true,
                    "TUTORIAL (5/7) - File into a Folder",
                    "In Desktop/Practice, grab file.docx with Grip.\nRelease it close to Documents to drop it inside.");
                break;
            case Step.ExtractFile:
                GuideTo(m_PracticeDestination, !m_Desktop.isOpen, "TUTORIAL (6/7) - Take a File Out",
                    "Trigger-click Documents to open its window.\nHold Trigger on file.docx and drag it outside the window.");
                break;
            case Step.UseExitPad:
                GuideBackToDesktop("TUTORIAL (7/7) - Return to the Previous Location");
                break;
        }
    }

    void SetStep(Step step)
    {
        if (m_CurrentPrompt.Length > 0)
            m_Wall.ShowCompletedOrder(m_CurrentPrompt);
        m_Step = step;
        if (step == Step.GrabAndDrop)
        {
            PlacePracticeFile(PracticePosition(-10f, 3.2f, 0.65f));
            m_Note.gameObject.SetActive(true);
        }
        else if (step == Step.EnterFolder)
        {
            var position = PracticePosition(26f, 3.8f, 0.45f);
            if (Vector3.Distance(position, m_Note.transform.position) < 2f)
                position = PracticePosition(-32f, 3.8f, 0.45f);
            m_PracticeRoom.transform.position = position;
            m_PracticeRoom.gameObject.SetActive(true);
        }
        else if (step == Step.UseExitPad)
            m_Navigator.SetExitPadsVisible(true);
    }

    Vector3 PracticePosition(float yaw, float distance, float height)
    {
        var floor = m_Wall.GetComponent<Renderer>().bounds;
        var head = m_PlayerCamera.transform;
        var origin = head.position;
        origin.y = floor.max.y + height;
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;
        var point = origin + Quaternion.AngleAxis(yaw, Vector3.up) * forward * distance;
        point.x = Mathf.Clamp(point.x, floor.min.x + 1f, floor.max.x - 1f);
        point.z = Mathf.Clamp(point.z, floor.min.z + 1f, floor.max.z - 1f);
        if (Vector3.Distance(origin, point) < 2.75f)
            point = origin + Quaternion.AngleAxis(yaw, Vector3.up) *
                Vector3.ProjectOnPlane(floor.center - origin, Vector3.up).normalized * distance;
        return point;
    }

    void PlacePracticeFile(Vector3 position)
    {
        var away = Vector3.ProjectOnPlane(position - m_PlayerCamera.transform.position, Vector3.up);
        var rotation = Quaternion.LookRotation(away);
        m_Note.transform.SetPositionAndRotation(position, rotation);
        var body = m_Note.GetComponent<Rigidbody>();
        body.position = position;
        body.rotation = rotation;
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
        var position = new Vector3(-1.15f, 0.65f, 0.15f);
        if (m_Note.isStored)
            m_Note.RevealStoredFile(position);
        m_Note.AssignStoredFolder(null);
        m_Note.transform.SetParent(null, true);
        SceneManager.MoveGameObjectToScene(m_Note.gameObject, scene);
        PlacePracticeFile(position);
        var body = m_Note.GetComponent<Rigidbody>();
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
            GuideTo(folder, true, title, $"Move to {folder.folderName} and press Trigger to enter.");
            return;
        }
        GuideBackToDesktop(title);
    }

    void GuideBackToDesktop(string title)
    {
        if (m_Navigator != null && m_Navigator.isChoosingReturn)
        {
            GuideTo(null, false, title, "Point at Desktop in the Return menu and press Trigger to go back.");
            return;
        }
        var pad = FindFirstObjectByType<FolderExitPad>(FindObjectsInactive.Exclude);
        GuideTo(pad, false, title,
            "Step onto the Exit Pad (or point and press Trigger), then choose Desktop.");
    }

    void GuideTo(Component target, bool highlight, string title, string body)
    {
        var focus = target != null && target.gameObject.activeInHierarchy ? target.transform : null;
        var prompt = title + "\n" + body;
        if (m_CurrentPrompt != prompt || currentGuidedTarget != focus)
        {
            currentGuidedTarget = focus;
            m_CurrentPrompt = prompt;
            m_Hud.SetObjectiveEntries(new[] { new DesktopGameHud.Objective(title, false, body, focus) });
        }
        if (focus != null && highlight)
            SetHighlight(target);
        else
            ClearHighlight();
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

    void HideAllGuidance()
    {
        m_CurrentPrompt = string.Empty;
        currentGuidedTarget = null;
        ClearHighlight();
        if (m_Hud != null && isActive)
        {
            m_Hud.SetDialogueSubtitle(string.Empty);
            m_Hud.SetObjectiveEntries(System.Array.Empty<DesktopGameHud.Objective>());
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
