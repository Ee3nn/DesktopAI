using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class LevelOneOrders : MonoBehaviour
{
    [Serializable]
    public sealed class Order
    {
        [TextArea(2, 4)] public string instruction;
        [TextArea(2, 4)] public string subtitle;
        public DesktopFileItem[] files;
        public bool recycle;

        public bool IsSatisfied(DesktopFileItem file) => file != null &&
            (recycle ? file.isRecycled : file.isStored && file.storedFolder == file.correctFolder);
    }

    enum DialogueState { None, WaitingToStart, AwaitingDismissal }

    [SerializeField] DesktopGameHud m_Hud;
    [SerializeField] LevelTwoDiscoveryOrders m_NextChapter;
    [SerializeField] Order[] m_Orders;
    public const string DefaultGreetingSubtitle = "Hi Agent, Could you help me organize my computer?";
    [SerializeField, TextArea(1, 3)]
    string m_GreetingSubtitle;
    bool m_GreetingActive;
    [SerializeField, Min(0f)]
    [Tooltip("Seconds after the player's first horizontal movement before the first dialogue appears. Later orders do not repeat this delay.")]
    float m_FirstOrderDelay = 2f;
    [SerializeField, Min(1f)]
    [Tooltip("Minimum time before an order can advance. Orders with dialogue also wait for subtitle dismissal.")]
    float m_MinimumOrderDisplayTime = 3f;
    int m_CurrentOrder;
    float m_ShownAt;
    bool m_Ready;
    int m_DisplayedCompleted = -1;
    DialogueState m_DialogueState;
    FirstOrderDelay m_OpeningDelay;
    Transform m_PlayerHead;
    Vector3 m_InitialHeadPosition;
    public const float TimeLimitSeconds = 120f;
    const float TimerMovementThreshold = 0.02f;
    float m_TimerStartedAt;
    bool m_TimerStarted;
    bool m_Failed;
    bool m_Retrying;
    bool m_Continuing;
    string m_LevelScenePath;
    readonly List<DesktopGameHud.Objective> m_ObjectiveEntries = new();
    readonly HashSet<DesktopFileItem> m_ObservedFiles = new();
    int m_RevealedOrders;

    public int currentOrderIndex => m_CurrentOrder;
    public bool isComplete => m_Orders != null && m_CurrentOrder >= m_Orders.Length;
    public bool hasStarted => m_TimerStarted;
    public bool hasFailed => m_Failed;
    public float secondsRemaining { get; private set; } = TimeLimitSeconds;

    void Start()
    {
        if (m_Hud == null || m_Orders == null || m_Orders.Length == 0)
        {
            Debug.LogError("Level orders require a HUD and at least one order.", this);
            enabled = false;
            return;
        }
        foreach (var order in m_Orders)
        {
            if (order == null || string.IsNullOrWhiteSpace(order.instruction) ||
                order.files == null || order.files.Length == 0)
            {
                Debug.LogError("Each level order requires an instruction and files.", this);
                enabled = false;
                return;
            }
            foreach (var file in order.files)
                if (file == null || (!order.recycle && file.correctFolder == null))
                {
                    Debug.LogError("Each order requires a file and each sorting order needs a destination folder.", this);
                    enabled = false;
                    return;
                }
        }
        var camera = Camera.main;
        if (camera == null)
        {
            Debug.LogError("Level one requires a MainCamera to start its timer on player movement.", this);
            enabled = false;
            return;
        }
        m_PlayerHead = camera.transform;
        m_InitialHeadPosition = m_PlayerHead.position;
        m_LevelScenePath = gameObject.scene.path;
        m_Hud.SetTokens(DesktopGameHud.TokenCapacity);
        RefreshObjectives();
        m_Ready = true;
        m_Hud.dialogueDismissed += OnDialogueDismissed;
        foreach (var order in m_Orders)
            foreach (var file in order.files)
                if (m_ObservedFiles.Add(file))
                    file.storageStarted += OnFileStorageStarted;
        m_GreetingActive = !string.IsNullOrWhiteSpace(m_GreetingSubtitle);
        BeginOrder();
    }

    void Update()
    {
        if (!m_Ready || isComplete || m_Failed)
            return;

        UpdateCountdown();
        if (m_Failed || !enabled) return;
        UpdateDialogue();
        if (!enabled)
            return;

        RefreshObjectives();
        var files = m_Orders[m_CurrentOrder].files;
        var completed = 0;
        foreach (var file in files)
            if (m_Orders[m_CurrentOrder].IsSatisfied(file))
                completed++;

        if (completed != m_DisplayedCompleted)
            RefreshDisplay(completed);
        if (completed != files.Length || Time.time - m_ShownAt < m_MinimumOrderDisplayTime ||
            m_DialogueState != DialogueState.None)
            return;

        m_CurrentOrder++;
        BeginOrder();
    }

    void UpdateCountdown()
    {
        if (m_PlayerHead == null)
        {
            Debug.LogError("The player camera was lost while running the level timer.", this);
            enabled = false;
            return;
        }
        if (!m_TimerStarted)
        {
            var movement = m_PlayerHead.position - m_InitialHeadPosition;
            movement.y = 0f;
            if (movement.sqrMagnitude < TimerMovementThreshold * TimerMovementThreshold) return;
            m_TimerStarted = true;
            m_TimerStartedAt = Time.unscaledTime;
        }
        secondsRemaining = Mathf.Max(0f, TimeLimitSeconds - (Time.unscaledTime - m_TimerStartedAt));
        m_Hud.SetTokens(Mathf.CeilToInt(DesktopGameHud.TokenCapacity * secondsRemaining / TimeLimitSeconds));
        if (secondsRemaining > 0f) return;
        m_Failed = true;
        m_DialogueState = DialogueState.None;
        m_Hud.SetDialogueSubtitle(string.Empty);
        m_Hud.ShowRetryMessage("Time's up! Complete all Level One tasks within two minutes.", RetryLevel);
    }

    public void RetryLevel()
    {
        if (!m_Failed || m_Retrying) return;
        if (string.IsNullOrEmpty(m_LevelScenePath) || !Application.CanStreamedLevelBeLoaded(m_LevelScenePath))
        {
            Debug.LogError("Cannot retry: the level scene must be saved and included in the build.", this);
            return;
        }
        m_Retrying = true;
        SceneManager.LoadSceneAsync(m_LevelScenePath, LoadSceneMode.Single);
    }

    void RefreshObjectives()
    {
        m_ObjectiveEntries.Clear();
        for (var i = 0; i < m_RevealedOrders; i++)
        {
            var completed = true;
            foreach (var file in m_Orders[i].files)
                if (!m_Orders[i].IsSatisfied(file))
                    completed = false;
            m_ObjectiveEntries.Add(new DesktopGameHud.Objective(m_Orders[i].instruction, completed,
                completed ? string.Empty : Directions(m_Orders[i])));
        }
        m_Hud.SetObjectiveEntries(m_ObjectiveEntries);
    }

    string Directions(Order order)
    {
        var navigator = m_Hud.GetComponent<FolderSceneNavigator>();
        var text = new StringBuilder();
        foreach (var file in order.files)
        {
            if (order.IsSatisfied(file))
                continue;
            if (text.Length > 0) text.Append('\n');
            var name = file.fileName + "." + file.fileType;
            var destination = order.recycle ? "Desktop/Trash Bin" :
                FolderSceneNavigator.FolderPath(file.correctFolder, navigator);
            if (file.isBeingStored && file.storedFolder == file.correctFolder && !order.recycle)
                text.Append("Finishing: ").Append(name).Append(" -> ").Append(destination);
            else
            {
                text.Append("Go to: ").Append(file.isGrabbed ? destination :
                    FolderSceneNavigator.FileLocation(file, navigator)).Append('\n');
                text.Append("Do: ").Append(file.isRecycled ? "Restore and move " : "Drop ")
                    .Append(name).Append(" into ").Append(destination).Append('.');
            }
        }
        return text.ToString();
    }

    void OnFileStorageStarted(DesktopFileItem changedFile)
    {
        if (!m_Ready || m_Failed || isComplete)
            return;
        foreach (var order in m_Orders)
            foreach (var file in order.files)
                if (!order.IsSatisfied(file) && !(file.isBeingStored && !order.recycle &&
                    !file.isRecycled && file.storedFolder == file.correctFolder))
                    return;
        CompleteLevel();
    }

    void CompleteLevel()
    {
        if (m_NextChapter == null)
            throw new MissingReferenceException("Level One needs the shared computer's Level Two order controller.");
        m_CurrentOrder = m_Orders.Length;
        m_RevealedOrders = m_Orders.Length;
        m_DialogueState = DialogueState.None;
        RefreshDisplay(0);
        RefreshObjectives();
        LevelCompletionFlow.For(m_Hud).Begin(LevelCompletionFlow.Chapter.LevelOne, this);
    }

    void BeginOrder()
    {
        m_ShownAt = Time.time;
        RefreshDisplay(0);
        if (isComplete)
        {
            CompleteLevel();
            return;
        }
        if (!m_GreetingActive && string.IsNullOrWhiteSpace(m_Orders[m_CurrentOrder].subtitle))
        {
            RevealCurrentObjective();
            return;
        }

        if (m_CurrentOrder == 0)
        {
            var camera = Camera.main;
            if (camera == null)
            {
                Debug.LogError("The first order requires a MainCamera to detect player movement.", this);
                enabled = false;
                return;
            }
            m_PlayerHead = camera.transform;
            m_InitialHeadPosition = m_PlayerHead.position;
            m_OpeningDelay = new FirstOrderDelay(m_InitialHeadPosition, m_FirstOrderDelay);
            m_DialogueState = DialogueState.WaitingToStart;
            return;
        }
        PresentDialogue();
    }

    internal IEnumerator ContinueToLevelTwo()
    {
        if (m_Continuing)
            yield break;
        m_Continuing = true;
        var navigator = m_Hud.GetComponent<FolderSceneNavigator>();
        yield return navigator.ReturnToDesktop();
        if (navigator.currentPath != "Desktop")
        {
            m_Continuing = false;
            yield break;
        }
        // Keep the live computer, including retained rooms, file positions and recycled files.
        m_Hud.ClearActionMessage();
        m_Hud.SetTokens(DesktopGameHud.TokenCapacity);
        m_Hud.SetObjectives(string.Empty);
        m_NextChapter.enabled = true;
        enabled = false;
    }

    void PresentDialogue()
    {
        m_Hud.SetDialogueSubtitle(m_GreetingActive ? m_GreetingSubtitle : m_Orders[m_CurrentOrder].subtitle);
        m_Hud.AllowDialogueDismissal();
        m_DialogueState = DialogueState.AwaitingDismissal;
    }

    void UpdateDialogue()
    {
        if (m_DialogueState != DialogueState.WaitingToStart)
            return;
        if (m_PlayerHead == null)
        {
            Debug.LogError("The player camera was lost while waiting for movement.", this);
            enabled = false;
            return;
        }
        if (!m_OpeningDelay.HasElapsed(m_PlayerHead.position))
            return;
        PresentDialogue();
    }

    void OnDialogueDismissed()
    {
        if (m_DialogueState != DialogueState.AwaitingDismissal)
            return;
        m_DialogueState = DialogueState.None;
        if (!m_GreetingActive)
        {
            RevealCurrentObjective();
            return;
        }
        m_GreetingActive = false;
        m_ShownAt = Time.time;
        if (!string.IsNullOrWhiteSpace(m_Orders[m_CurrentOrder].subtitle))
            PresentDialogue();
        else
            RevealCurrentObjective();
    }

    void RevealCurrentObjective()
    {
        m_RevealedOrders = Mathf.Max(m_RevealedOrders, m_CurrentOrder + 1);
        RefreshObjectives();
    }

    void OnDisable()
    {
        if (m_Hud != null)
            m_Hud.dialogueDismissed -= OnDialogueDismissed;
        if (m_DialogueState != DialogueState.None && m_Hud != null)
            m_Hud.SetDialogueSubtitle(string.Empty);
        m_DialogueState = DialogueState.None;
        foreach (var file in m_ObservedFiles)
            if (file != null)
                file.storageStarted -= OnFileStorageStarted;
        m_ObservedFiles.Clear();
    }

    void RefreshDisplay(int completed)
    {
        m_DisplayedCompleted = completed;
        m_Hud.SetObjectives(isComplete
            ? "Level one complete.\n\nAll of the student's files are organized."
            : $"Order {m_CurrentOrder + 1} / {m_Orders.Length}\n\n{m_Orders[m_CurrentOrder].instruction}\n\n{completed} / {m_Orders[m_CurrentOrder].files.Length} files {(m_Orders[m_CurrentOrder].recycle ? "recycled" : "sorted")}");
    }
}
