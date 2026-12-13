using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(DesktopGameHud), typeof(FolderDesktopController))]
public sealed class LevelTwoDiscoveryOrders : MonoBehaviour
{
    public const float TimeLimitSeconds = 180f;
    public const string LevelTwoScenePath = "Assets/Scenes/level two.unity";

    [Serializable]
    public sealed class Order
    {
        [TextArea(2, 4)] public string dialogue;
        [TextArea(2, 4)] public string objective;
        public DesktopFileItem target;
        public DesktopOrderDestinationKind destinationKind = DesktopOrderDestinationKind.Desktop;
        public FolderDropTarget destination;
    }

    [SerializeField] LevelThreeConflictOrders m_NextChapter;
    [SerializeField] Order[] m_Orders;
    [SerializeField, Min(0f)] float m_FirstOrderDelay = 2f;
    [SerializeField] bool m_PrepareStandaloneState;

    Transform m_PlayerHead;
    FirstOrderDelay m_OpeningDelay;
    DesktopGameHud m_Hud;
    FolderDesktopController m_Desktop;
    FolderSceneNavigator m_Navigator;
    DesktopTokenBudget m_Budget;
    readonly List<DesktopGameHud.Objective> m_Entries = new();
    readonly HashSet<DesktopFileItem> m_ObservedFiles = new();
    int m_Index;
    int m_RevealedOrders;
    bool m_WaitingForDismissal;
    bool m_Ready;
    bool m_Failed;
    bool m_Retrying;
    bool m_Continuing;
    string m_ScenePath;

    public int currentOrderIndex => m_Index;
    public bool isComplete => m_Orders != null && m_Index >= m_Orders.Length;
    public bool hasStarted => m_Budget != null && m_Budget.hasStarted;
    public bool hasFailed => m_Failed;
    public float secondsRemaining => m_Budget != null ? m_Budget.secondsRemaining : TimeLimitSeconds;

    void Start()
    {
        m_Hud = GetComponent<DesktopGameHud>();
        m_Desktop = GetComponent<FolderDesktopController>();
        m_Navigator = GetComponent<FolderSceneNavigator>();
        m_ScenePath = gameObject.scene.path;

        if (m_Orders == null || m_Orders.Length == 0 ||
            Array.Exists(m_Orders, o => o == null || o.target == null ||
                (o.destinationKind == DesktopOrderDestinationKind.Folder && o.destination == null) ||
                string.IsNullOrWhiteSpace(o.dialogue) || string.IsNullOrWhiteSpace(o.objective)))
        {
            Debug.LogError("Level Two orders require dialogue, an objective, a file and a valid destination.", this);
            enabled = false;
            return;
        }
        var camera = Camera.main;
        if (camera == null)
        {
            Debug.LogError("Level Two requires a MainCamera to detect player movement.", this);
            enabled = false;
            return;
        }

        if (m_PrepareStandaloneState)
            PrepareStandaloneComputerState();

        m_PlayerHead = camera.transform;
        m_OpeningDelay = new FirstOrderDelay(m_PlayerHead.position, m_FirstOrderDelay);
        m_Budget = new DesktopTokenBudget(TimeLimitSeconds, m_PlayerHead.position);
        m_Hud.SetTokens(DesktopGameHud.TokenCapacity);
        m_Hud.dialogueDismissed += OnDismissed;
        foreach (var order in m_Orders)
            if (m_ObservedFiles.Add(order.target))
                order.target.storageStarted += OnFileStorageStarted;
        m_Hud.SetObjectiveEntries(m_Entries);
    }

    void PrepareStandaloneComputerState()
    {
        var bin = FindFirstObjectByType<RecycleBin>();
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (file == null)
                continue;
            if (file.correctFolder != null)
                DesktopOrderRules.StoreSilently(file, file.correctFolder);
            else if (file.fileType == "png" && bin != null && !file.isRecycled && file.gameObject.activeInHierarchy)
                bin.Recycle(file);
        }
    }

    void PresentOrder()
    {
        m_Ready = false;
        m_WaitingForDismissal = true;
        var order = m_Orders[m_Index];
        m_Hud.SetDialogueSubtitle(order.dialogue);
        m_Hud.AllowDialogueDismissal();
    }

    void Update()
    {
        if (isComplete || m_Failed || m_Budget == null)
            return;
        if (m_PlayerHead == null)
        {
            Debug.LogError("The player camera was lost while running Level Two.", this);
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
            PresentOrder();
            return;
        }

        RefreshObjectives();
        if (!m_Ready)
            return;

        var order = m_Orders[m_Index];
        if (!DesktopOrderRules.IsSatisfied(order.target, order.destinationKind, order.destination, m_Navigator))
            return;

        AdvanceOrder();
    }

    void OnFileStorageStarted(DesktopFileItem changedFile)
    {
        if (!m_Ready || m_Failed || isComplete)
            return;
        var order = m_Orders[m_Index];
        if (order.target != changedFile)
            return;
        if (m_Index == m_Orders.Length - 1 &&
            DesktopOrderRules.IsSatisfiedOrStarting(order.target, order.destinationKind, order.destination, m_Navigator))
            CompleteLevel();
    }

    void OnDismissed()
    {
        if (!m_WaitingForDismissal || m_Failed || isComplete)
            return;
        m_WaitingForDismissal = false;
        m_Ready = true;
        m_RevealedOrders = Mathf.Max(m_RevealedOrders, m_Index + 1);
        RefreshObjectives();
    }

    void AdvanceOrder()
    {
        m_Ready = false;
        if (++m_Index < m_Orders.Length)
        {
            RefreshObjectives();
            m_Desktop.Close();
            PresentOrder();
        }
        else
            CompleteLevel();
    }

    void CompleteLevel()
    {
        m_Ready = false;
        m_WaitingForDismissal = false;
        m_Index = m_Orders.Length;
        m_RevealedOrders = m_Orders.Length;
        RefreshObjectives();
        LevelCompletionFlow.For(m_Hud).Begin(LevelCompletionFlow.Chapter.LevelTwo, levelTwo: this);
    }

    void FailLevel()
    {
        m_Failed = true;
        m_Ready = false;
        m_WaitingForDismissal = false;
        m_Hud.SetDialogueSubtitle(string.Empty);
        m_Hud.ShowRetryMessage("Time's up! Complete all Level Two tasks before your tokens run out.", RetryLevel);
    }

    public void RetryLevel()
    {
        if (!m_Failed || m_Retrying)
            return;
        var sceneToLoad = Application.CanStreamedLevelBeLoaded(LevelTwoScenePath)
            ? LevelTwoScenePath
            : m_ScenePath;
        if (string.IsNullOrEmpty(sceneToLoad) || !Application.CanStreamedLevelBeLoaded(sceneToLoad))
        {
            Debug.LogError("Cannot retry Level Two: the level scene must be saved and included in Build Settings.", this);
            return;
        }
        m_Retrying = true;
        SceneManager.LoadSceneAsync(sceneToLoad, LoadSceneMode.Single);
    }

    internal IEnumerator ContinueToLevelThree()
    {
        if (m_Continuing)
            yield break;
        if (m_NextChapter == null)
            throw new MissingReferenceException("Level Two needs the shared computer's Level Three conflict controller.");
        m_Continuing = true;
        if (m_Navigator == null)
            m_Navigator = GetComponent<FolderSceneNavigator>();
        yield return m_Navigator.ReturnToDesktop();
        if (m_Navigator.currentPath != "Desktop")
        {
            m_Continuing = false;
            yield break;
        }
        // Keep the live disturbed computer so the daughter immediately sees the snooping traces.
        m_Hud.ClearActionMessage();
        m_Hud.SetTokens(DesktopGameHud.TokenCapacity);
        m_Hud.SetObjectives(string.Empty);
        m_NextChapter.enabled = true;
        enabled = false;
    }

    void RefreshObjectives()
    {
        m_Entries.Clear();
        for (var i = 0; i < m_RevealedOrders; i++)
        {
            var completed = i < m_Index;
            var order = m_Orders[i];
            m_Entries.Add(new DesktopGameHud.Objective(order.objective, completed,
                completed ? string.Empty :
                    DesktopOrderRules.Directions(order.target, order.destinationKind, order.destination, m_Navigator)));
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
        foreach (var file in m_ObservedFiles)
            if (file != null)
                file.storageStarted -= OnFileStorageStarted;
        m_ObservedFiles.Clear();
    }
}
