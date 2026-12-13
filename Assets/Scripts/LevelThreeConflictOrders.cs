using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(DesktopGameHud), typeof(FolderDesktopController))]
public sealed class LevelThreeConflictOrders : MonoBehaviour
{
    public const float TimeLimitSeconds = 255f;
    public const int DefaultOverrideTokenCost = 300;
    public const string LevelThreeScenePath = "Assets/Scenes/level three.unity";
    public const string DefaultEndingTitle = "Congratulations!";
    public const string DefaultEndingBody = "You completed Level 3.\n\n[Future ending text will be displayed here.]";

    public enum Speaker
    {
        Daughter = 0,
        Dad = 1,
        Mom = 2
    }

    [Serializable]
    public sealed class Option
    {
        public Speaker speaker;
        [TextArea(2, 4)] public string objective;
        [TextArea(2, 4)] public string reactionDialogue;
        public DesktopFileItem target;
        public DesktopOrderDestinationKind destinationKind = DesktopOrderDestinationKind.Desktop;
        public FolderDropTarget destination;
    }

    [Serializable]
    public sealed class Phase
    {
        [TextArea(2, 4)] public string[] introDialogue;
        public Option[] options;
        [Min(0)] public int overrideTokenCost;
    }

    [SerializeField, TextArea(2, 4)] string[] m_OpeningDialogue;
    [SerializeField] Phase[] m_Phases;
    [SerializeField, Min(0f)] float m_FirstOrderDelay = 2f;
    [SerializeField] bool m_PrepareStandaloneState;

    [Header("Ending Screen (Future Text)")]
    [SerializeField] string m_EndingTitle = DefaultEndingTitle;
    [SerializeField, TextArea(3, 8)] string m_EndingBody = DefaultEndingBody;

    Transform m_PlayerHead;
    FirstOrderDelay m_OpeningDelay;
    DesktopGameHud m_Hud;
    FolderDesktopController m_Desktop;
    FolderSceneNavigator m_Navigator;
    DesktopTokenBudget m_Budget;
    readonly Queue<string> m_DialogueQueue = new();
    readonly List<string> m_CompletedSummaries = new();
    readonly List<DesktopGameHud.Objective> m_Entries = new();
    readonly HashSet<DesktopFileItem> m_ObservedFiles = new();
    int m_PhaseIndex;
    bool m_PhaseRevealed;
    bool m_WaitingForDismissal;
    bool m_Ready;
    bool m_Failed;
    bool m_Retrying;
    string m_ScenePath;

    public int currentPhaseIndex => m_PhaseIndex;
    public bool isComplete => m_Phases != null && m_PhaseIndex >= m_Phases.Length;
    public bool hasStarted => m_Budget != null && m_Budget.hasStarted;
    public bool hasFailed => m_Failed;
    public float secondsRemaining => m_Budget != null ? m_Budget.secondsRemaining : TimeLimitSeconds;
    public int totalOverrideTokensSpent => m_Budget != null ? m_Budget.extraTokensSpent : 0;
    public int daughterChoices { get; private set; }
    public int dadChoices { get; private set; }
    public int momChoices { get; private set; }
    public string endingTitle => string.IsNullOrWhiteSpace(m_EndingTitle) ? DefaultEndingTitle : m_EndingTitle;
    public string endingBody => string.IsNullOrWhiteSpace(m_EndingBody) ? DefaultEndingBody : m_EndingBody;

    void Start()
    {
        m_Hud = GetComponent<DesktopGameHud>();
        m_Desktop = GetComponent<FolderDesktopController>();
        m_Navigator = GetComponent<FolderSceneNavigator>();
        m_ScenePath = gameObject.scene.path;

        if (!ValidatePhases())
        {
            enabled = false;
            return;
        }
        var camera = Camera.main;
        if (camera == null)
        {
            Debug.LogError("Level Three requires a MainCamera to detect player movement.", this);
            enabled = false;
            return;
        }

        if (m_PrepareStandaloneState)
            PrepareStandaloneComputerState(camera.transform.position);

        m_PlayerHead = camera.transform;
        m_OpeningDelay = new FirstOrderDelay(m_PlayerHead.position, m_FirstOrderDelay);
        m_Budget = new DesktopTokenBudget(TimeLimitSeconds, m_PlayerHead.position);
        m_Hud.SetTokens(DesktopGameHud.TokenCapacity);
        m_Hud.dialogueDismissed += OnDismissed;
        foreach (var phase in m_Phases)
            foreach (var option in phase.options)
                if (m_ObservedFiles.Add(option.target))
                    option.target.storageStarted += OnFileStorageStarted;
        m_Hud.SetObjectiveEntries(m_Entries);
    }

    bool ValidatePhases()
    {
        if (m_Phases == null || m_Phases.Length == 0)
        {
            Debug.LogError("Level Three requires at least one conflict phase.", this);
            return false;
        }
        foreach (var phase in m_Phases)
        {
            if (phase == null || phase.options == null || phase.options.Length == 0)
            {
                Debug.LogError("Each Level Three phase requires at least one order option.", this);
                return false;
            }
            foreach (var option in phase.options)
            {
                if (option == null || option.target == null || string.IsNullOrWhiteSpace(option.objective) ||
                    (option.destinationKind == DesktopOrderDestinationKind.Folder && option.destination == null))
                {
                    Debug.LogError("Each Level Three option requires an objective, target file and valid destination.", this);
                    return false;
                }
            }
        }
        return true;
    }

    void PrepareStandaloneComputerState(Vector3 cameraPosition)
    {
        var bin = FindFirstObjectByType<RecycleBin>();
        var ground = FindFirstObjectByType<AdaptivePlaneBoundary>();
        var bounds = ground != null && ground.TryGetComponent<Renderer>(out var renderer)
            ? renderer.bounds
            : new Bounds(Vector3.zero, new Vector3(12f, 0f, 12f));

        var desktopScene = gameObject.scene;
        var desktopObstacles = new List<Vector3>();
        foreach (var folder in FindObjectsByType<FolderDropTarget>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (folder.gameObject.scene == desktopScene && FolderDropTarget.FindContainingFolder(folder.transform) == null)
                desktopObstacles.Add(folder.transform.position);
        if (bin != null)
            desktopObstacles.Add(bin.transform.position);

        var looseClues = new List<DesktopFileItem>();
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (file == null)
                continue;
            if (file.correctFolder != null)
                DesktopOrderRules.StoreSilently(file, file.correctFolder);
            else if (file.name == "Screenshot 2026-12-4 083435.png" && bin != null && !file.isRecycled && file.gameObject.activeInHierarchy)
                bin.Recycle(file);
            else if (file.name == "Screenshot 2026-12-1 221603.png" ||
                     file.name == "launcher.exe" ||
                     file.name == "Jason.txt")
                looseClues.Add(file);
        }

        looseClues.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var placed = new List<Vector3>();
        for (var i = 0; i < looseClues.Count; i++)
        {
            var point = DesktopFileLayout.Position(bounds, i, desktopObstacles, placed, cameraPosition);
            DesktopOrderRules.PlaceLooseOnDesktop(looseClues[i], bin, desktopScene, point);
            placed.Add(point);
        }
    }

    void Update()
    {
        if (isComplete || m_Failed || m_Budget == null)
            return;
        if (m_PlayerHead == null)
        {
            Debug.LogError("The player camera was lost while running Level Three.", this);
            enabled = false;
            return;
        }
        if (m_Navigator == null)
            m_Navigator = GetComponent<FolderSceneNavigator>();

        var paused = m_OpeningDelay != null || m_WaitingForDismissal ||
            (m_Navigator != null && m_Navigator.isTransitioning);
        var depleted = m_Budget.Tick(m_PlayerHead.position, Time.unscaledDeltaTime, paused);
        m_Hud.SetTokens(m_Budget.tokensRemaining);
        if (depleted)
        {
            FailLevel();
            return;
        }

        if (m_OpeningDelay != null)
        {
            if (!m_OpeningDelay.HasElapsed(m_PlayerHead.position))
                return;
            m_OpeningDelay = null;
            EnqueueDialogue(m_OpeningDialogue);
            EnqueueDialogue(m_Phases[0].introDialogue);
            PresentNextDialogueOrReveal();
            return;
        }

        RefreshObjectives();
        if (!m_Ready)
            return;

        var phase = m_Phases[m_PhaseIndex];
        for (var i = 0; i < phase.options.Length; i++)
        {
            var option = phase.options[i];
            if (DesktopOrderRules.IsSatisfied(option.target, option.destinationKind, option.destination, m_Navigator))
            {
                ResolvePhase(option);
                return;
            }
        }
    }

    void OnFileStorageStarted(DesktopFileItem changedFile)
    {
        if (!m_Ready || m_Failed || isComplete)
            return;
        if (m_PhaseIndex != m_Phases.Length - 1)
            return;
        var phase = m_Phases[m_PhaseIndex];
        for (var i = 0; i < phase.options.Length; i++)
        {
            var option = phase.options[i];
            if (option.target == changedFile &&
                DesktopOrderRules.IsSatisfiedOrStarting(option.target, option.destinationKind, option.destination, m_Navigator))
            {
                RecordChoice(option);
                CompleteLevel();
                return;
            }
        }
    }

    void ResolvePhase(Option chosen)
    {
        m_Ready = false;
        RecordChoice(chosen);

        if (++m_PhaseIndex >= m_Phases.Length)
        {
            CompleteLevel();
            return;
        }

        m_PhaseRevealed = false;
        m_Desktop.Close();
        var nextPhase = m_Phases[m_PhaseIndex];
        if (nextPhase.overrideTokenCost > 0)
        {
            m_Budget.SpendTokens(nextPhase.overrideTokenCost);
            m_Hud.SetTokens(m_Budget.tokensRemaining);
            if (m_Budget.isDepleted)
            {
                FailLevel();
                return;
            }
        }

        RefreshObjectives();
        if (!string.IsNullOrWhiteSpace(chosen.reactionDialogue))
            m_DialogueQueue.Enqueue(chosen.reactionDialogue);
        EnqueueDialogue(nextPhase.introDialogue);
        PresentNextDialogueOrReveal();
    }

    void RecordChoice(Option chosen)
    {
        m_CompletedSummaries.Add(chosen.objective);
        switch (chosen.speaker)
        {
            case Speaker.Daughter: daughterChoices++; break;
            case Speaker.Dad: dadChoices++; break;
            case Speaker.Mom: momChoices++; break;
        }
    }

    void EnqueueDialogue(string[] lines)
    {
        if (lines == null)
            return;
        foreach (var line in lines)
            if (!string.IsNullOrWhiteSpace(line))
                m_DialogueQueue.Enqueue(line);
    }

    void PresentNextDialogueOrReveal()
    {
        if (m_DialogueQueue.Count > 0)
        {
            m_Ready = false;
            m_WaitingForDismissal = true;
            m_Hud.SetDialogueSubtitle(m_DialogueQueue.Dequeue());
            m_Hud.AllowDialogueDismissal();
            return;
        }
        m_WaitingForDismissal = false;
        m_PhaseRevealed = true;
        m_Ready = true;
        RefreshObjectives();
    }

    void OnDismissed()
    {
        if (!m_WaitingForDismissal || m_Failed || isComplete)
            return;
        m_WaitingForDismissal = false;
        PresentNextDialogueOrReveal();
    }

    void CompleteLevel()
    {
        m_Ready = false;
        m_WaitingForDismissal = false;
        m_DialogueQueue.Clear();
        m_PhaseIndex = m_Phases.Length;
        m_PhaseRevealed = false;
        RefreshObjectives();
        LevelCompletionFlow.For(m_Hud).Begin(LevelCompletionFlow.Chapter.LevelThree,
            endingTitle: endingTitle, endingBody: endingBody);
    }

    void FailLevel()
    {
        m_Failed = true;
        m_Ready = false;
        m_WaitingForDismissal = false;
        m_DialogueQueue.Clear();
        m_Hud.SetDialogueSubtitle(string.Empty);
        m_Hud.ShowRetryMessage(
            "Out of tokens! The conflicting family orders overloaded the Agent.", RetryLevel);
    }

    public void RetryLevel()
    {
        if (!m_Failed || m_Retrying)
            return;
        var sceneToLoad = Application.CanStreamedLevelBeLoaded(LevelThreeScenePath)
            ? LevelThreeScenePath
            : m_ScenePath;
        if (string.IsNullOrEmpty(sceneToLoad) || !Application.CanStreamedLevelBeLoaded(sceneToLoad))
        {
            Debug.LogError("Cannot retry Level Three: the level scene must be saved and included in Build Settings.", this);
            return;
        }
        m_Retrying = true;
        SceneManager.LoadSceneAsync(sceneToLoad, LoadSceneMode.Single);
    }

    void RefreshObjectives()
    {
        m_Entries.Clear();
        for (var i = 0; i < m_CompletedSummaries.Count; i++)
            m_Entries.Add(new DesktopGameHud.Objective(m_CompletedSummaries[i], true));

        if (!isComplete && m_PhaseRevealed)
        {
            var phase = m_Phases[m_PhaseIndex];
            for (var i = 0; i < phase.options.Length; i++)
            {
                var option = phase.options[i];
                m_Entries.Add(new DesktopGameHud.Objective(
                    option.objective,
                    false,
                    DesktopOrderRules.Directions(option.target, option.destinationKind, option.destination, m_Navigator)));
            }
        }
        m_Hud.SetObjectiveEntries(m_Entries);
    }

    void OnDisable()
    {
        if (m_Hud != null)
            m_Hud.dialogueDismissed -= OnDismissed;
        if (m_WaitingForDismissal && m_Hud != null)
            m_Hud.SetDialogueSubtitle(string.Empty);
        m_WaitingForDismissal = false;
        m_DialogueQueue.Clear();
        foreach (var file in m_ObservedFiles)
            if (file != null)
                file.storageStarted -= OnFileStorageStarted;
        m_ObservedFiles.Clear();
    }
}
