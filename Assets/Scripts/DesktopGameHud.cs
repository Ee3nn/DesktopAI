using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using System;
using System.Collections.Generic;

[ExecuteAlways]
public sealed class DesktopGameHud : MonoBehaviour
{
    public readonly struct Objective
    {
        public readonly string text;
        public readonly bool completed;
        public readonly string directions;
        internal readonly Transform waypoint;
        public Objective(string text, bool completed) : this(text, completed, string.Empty) { }
        public Objective(string text, bool completed, string directions) : this(text, completed, directions, null) { }
        internal Objective(string text, bool completed, string directions, Transform waypoint)
        {
            this.text = text;
            this.completed = completed;
            this.directions = directions;
            this.waypoint = waypoint;
        }
    }

    const string DialogueCanvasName = "Dialogue Subtitles Canvas";
    const string MessageCanvasName = "Game HUD Canvas";
    const int DialogueSortingOrder = 500;
    const int DialogueOverlayRenderQueue = (int)RenderQueue.Overlay + 50;
    const float DialogueDistance = 0.7f;
    const float DialogueViewportY = 0.3f;
    const float DialogueRotationSmoothTime = 0.20f;
    const float DialoguePositionSmoothTime = 0.08f;
    internal const float CaptionHold = 2.25f;
    const float CaptionFade = 0.55f;
    public const int TokenCapacity = 10000;
    [SerializeField, Range(0, TokenCapacity)]
    [Tooltip("Tokens remaining from the 10,000-token budget, shared by all folder rooms.")]
    int m_RemainingTokens = TokenCapacity;
    [SerializeField, HideInInspector] int m_MaxHealth = 100;
    [SerializeField, HideInInspector] int m_Health = 100;
    [SerializeField, HideInInspector] string m_Objectives = "Organize the desktop.";
    [SerializeField, TextArea(1, 4)] string m_Subtitle;
    [SerializeField]
    [Tooltip("Depth-independent UI material so scene geometry cannot obscure dialogue.")]
    Material m_DialogueSubtitleMaterial;

    Canvas m_DialogueCanvas;
    CanvasGroup m_DialogueGroup;
    float m_FadeAt = float.PositiveInfinity;
    SubtitleGazeFollow m_DialogueFollow;
    Material m_DialogueOverlayMaterial;
    Text m_DialogueText;
    Text m_DialogueHint;
    Button m_DialogueButton;
    string m_DialogueSubtitle;
    bool m_DismissalAllowed;
    DesktopWindow m_MessageWindow;
    Text m_MessageText;
    string m_DisplayedMessage;
    bool m_MessageRequested;
    FolderDesktopController m_FolderDesktop;
    DesktopVisorHud m_Visor;
    readonly List<Objective> m_ObjectiveEntries = new();
    Action m_MessageAction;
    string m_ActionLabel = "Retry";

    public event System.Action dialogueDismissed;
    public int tokens => m_RemainingTokens;
    public int health => m_Health;
    public int maxHealth => m_MaxHealth;
    public string objectives => m_Objectives;
    public IReadOnlyList<Objective> objectiveEntries => m_ObjectiveEntries;
    public bool usesObjectiveEntries { get; private set; }
    public int objectiveVersion { get; private set; }
    public DesktopVisorHud visor => m_Visor;
    internal bool hasActionMessage => m_MessageAction != null;
    internal bool hasDialogue => !string.IsNullOrWhiteSpace(m_DialogueSubtitle);
    internal bool isTutorial { get; private set; }
    internal bool hasTutorialWaypoint => isTutorial && m_ObjectiveEntries.Count > 0 && m_ObjectiveEntries[0].waypoint != null;

    void OnEnable()
    {
        // The HUD stays in the chapter scene even when a folder becomes the active scene.
        isTutorial = gameObject.scene.path == LevelCompletionFlow.TutorialScenePath;
        if (!TryGetComponent(out m_FolderDesktop))
            m_FolderDesktop = gameObject.AddComponent<FolderDesktopController>();
        m_FolderDesktop.enabled = true;
        if (!TryGetComponent(out m_Visor))
            m_Visor = gameObject.AddComponent<DesktopVisorHud>();
        m_Visor.Bind(this);
        m_Visor.enabled = true;
        RemoveRetiredPanels();
        EnsureHud();
    }

    void OnDisable()
    {
        if (m_FolderDesktop != null)
            m_FolderDesktop.enabled = false;
        if (m_Visor != null)
            m_Visor.enabled = false;
        if (m_DialogueFollow != null)
            m_DialogueFollow.ResetFollow();
        if (m_DialogueCanvas != null)
            m_DialogueCanvas.gameObject.SetActive(false);
        if (m_MessageWindow != null)
            m_MessageWindow.SetVisible(false);
    }

    void OnDestroy()
    {
        ReleaseDialogueOverlayMaterial();
    }

    void Update()
    {
        if (m_DialogueCanvas == null || m_MessageWindow == null)
            EnsureHud();
        if (m_DialogueGroup != null && Time.unscaledTime >= m_FadeAt)
        {
            m_DialogueGroup.alpha = CaptionOpacity(m_FadeAt);
            if (m_DialogueGroup.alpha <= 0f)
            {
                if (m_DismissalAllowed)
                    DismissDialogue();
                else
                    SetDialogueSubtitle(string.Empty);
            }
        }
        if (m_MessageText != null && m_DisplayedMessage != m_Subtitle)
        {
            m_DisplayedMessage = m_Subtitle;
            m_MessageText.text = m_Subtitle;
        }
    }

    void LateUpdate()
    {
        var camera = Camera.main;
        if (camera == null)
            return;
        m_FolderDesktop.SetAnchors(null, null, camera);
        var dialogueVisible = m_DialogueCanvas != null && m_DialogueCanvas.gameObject.activeSelf;
        if (dialogueVisible)
            UpdateDialoguePlacement(camera);
        if (m_Visor != null)
            m_Visor.Refresh(camera, dialogueVisible);
        if (m_MessageWindow != null)
        {
            var visible = (m_MessageRequested || m_MessageAction != null) && !string.IsNullOrWhiteSpace(m_Subtitle);
            if (visible && !m_MessageWindow.gameObject.activeSelf)
                m_MessageWindow.PlaceAt(camera.transform.position + camera.transform.forward * 1.25f, camera);
            m_MessageWindow.SetVisible(visible);
        }
    }

    public void SetTokens(int amount)
    {
        m_RemainingTokens = Mathf.Clamp(amount, 0, TokenCapacity);
    }

    public void AddTokens(int amount) =>
        SetTokens((int)System.Math.Clamp((long)m_RemainingTokens + amount, 0L, (long)TokenCapacity));
    public void SetHealth(int amount) => m_Health = Mathf.Clamp(amount, 0, m_MaxHealth);
    public void SetMaxHealth(int amount, bool restoreHealth = false)
    {
        m_MaxHealth = Mathf.Max(1, amount);
        m_Health = restoreHealth ? m_MaxHealth : Mathf.Min(m_Health, m_MaxHealth);
    }
    public void SetObjectives(string objectives) => m_Objectives = objectives;

    public void SetObjectiveEntries(IReadOnlyList<Objective> entries)
    {
        var changed = !usesObjectiveEntries || entries.Count != m_ObjectiveEntries.Count;
        for (var i = 0; !changed && i < entries.Count; i++)
            changed = entries[i].text != m_ObjectiveEntries[i].text ||
                entries[i].completed != m_ObjectiveEntries[i].completed ||
                entries[i].directions != m_ObjectiveEntries[i].directions ||
                entries[i].waypoint != m_ObjectiveEntries[i].waypoint;
        if (!changed) return;
        usesObjectiveEntries = true;
        m_ObjectiveEntries.Clear();
        for (var i = 0; i < entries.Count; i++) m_ObjectiveEntries.Add(entries[i]);
        objectiveVersion++;
    }

    public void ShowRetryMessage(string message, Action retry) =>
        ShowActionMessage("Time's up", message, "Retry", retry);

    internal void ShowActionMessage(string title, string message, string label, Action action)
    {
        m_MessageAction = action ?? throw new ArgumentNullException(nameof(action));
        m_ActionLabel = label;
        SetSubtitle(message);
        EnsureHud();
        m_MessageWindow.title.text = title;
        m_FolderDesktop.Close();
    }

    internal void ClearActionMessage()
    {
        m_MessageAction = null;
        SetSubtitle(string.Empty);
        EnsureHud();
    }

    public void SetSubtitle(string subtitle)
    {
        m_Subtitle = subtitle;
        m_MessageRequested = !string.IsNullOrWhiteSpace(subtitle);
    }

    public void SetDialogueSubtitle(string subtitle) => SetCaption(subtitle, DialogueViewportY);

    internal void SetTutorialCaption(string subtitle) => SetCaption(subtitle, 0.16f);

    void SetCaption(string subtitle, float viewportY)
    {
        m_DialogueSubtitle = subtitle;
        m_DismissalAllowed = false;
        m_FadeAt = float.PositiveInfinity;
        if (m_DialogueCanvas == null)
            EnsureHud();
        if (m_DialogueFollow != null)
            m_DialogueFollow.Configure(DialogueDistance, viewportY, DialogueRotationSmoothTime, DialoguePositionSmoothTime);
        RefreshDialogue();
    }

    public void AllowDialogueDismissal()
    {
        if (!hasDialogue || m_DismissalAllowed)
            return;
        m_DismissalAllowed = true;
        m_FadeAt = Time.unscaledTime + SpeechSeconds(m_DialogueSubtitle) + CaptionHold;
        RefreshDialogue();
    }

    internal void FinishTutorialCaption()
    {
        if (hasDialogue && float.IsPositiveInfinity(m_FadeAt))
            m_FadeAt = Time.unscaledTime + CaptionHold;
    }

    internal static float CaptionOpacity(float fadeAt) =>
        Mathf.SmoothStep(1f, 0f, (Time.unscaledTime - fadeAt) / CaptionFade);

    static float SpeechSeconds(string line)
    {
        // About 150 words per minute. Speaker labels are silent; dates and extensions take time to say.
        var colon = line.IndexOf(':');
        var start = colon >= 0 && colon < 12 && line.IndexOf(' ', 0, colon) < 0 ? colon + 1 : 0;
        var inWord = false;
        var seconds = 0f;
        for (var i = start; i < line.Length; i++)
        {
            var c = line[i];
            if (char.IsLetterOrDigit(c))
            {
                if (!inWord)
                    seconds += 0.4f;
                inWord = true;
            }
            else if (c != '\'' && c != '\u2019')
            {
                inWord = false;
                if (c is ',' or ';' or ':' or '\u2014')
                    seconds += 0.15f;
                else if (c is '.' or '!' or '?' && i + 1 < line.Length && char.IsWhiteSpace(line[i + 1]))
                    seconds += 0.3f;
            }
        }
        return Mathf.Max(1.2f, seconds);
    }

    void DismissDialogue()
    {
        if (!m_DismissalAllowed || !m_DialogueCanvas.gameObject.activeSelf)
            return;
        SetDialogueSubtitle(string.Empty);
        dialogueDismissed?.Invoke();
    }

    void RefreshDialogue()
    {
        if (m_DialogueCanvas == null)
            return;
        var camera = m_DialogueCanvas.worldCamera != null ? m_DialogueCanvas.worldCamera : Camera.main;
        if (camera != null)
            m_DialogueCanvas.worldCamera = camera;

        var wasVisible = m_DialogueCanvas.gameObject.activeSelf;
        var visible = hasDialogue;
        var overlayMaterial = visible ? ResolveDialogueOverlayMaterial() : m_DialogueOverlayMaterial;
        if (visible && overlayMaterial == null)
        {
            Debug.LogError("Dialogue subtitles require a depth-independent UI material on the HUD.", this);
            visible = false;
        }
        m_DialogueText.text = m_DialogueSubtitle;
        m_DialogueGroup.alpha = 1f;
        m_DialogueGroup.blocksRaycasts = m_DismissalAllowed;
        m_DialogueButton.interactable = m_DismissalAllowed;
        m_DialogueHint.text = m_DismissalAllowed
            ? "Point here and press the trigger to skip" : string.Empty;
        if (overlayMaterial != null)
        {
            foreach (var graphic in m_DialogueCanvas.GetComponentsInChildren<Graphic>(true))
                graphic.material = overlayMaterial;
        }
        if (visible)
        {
            if (camera != null && m_DialogueFollow != null &&
                (!wasVisible || !m_DialogueFollow.isInitialized || !Application.isPlaying))
            {
                m_DialogueFollow.SnapToTarget(camera);
            }
        }
        else if (m_DialogueFollow != null)
        {
            m_DialogueFollow.ResetFollow();
        }
        m_DialogueCanvas.enabled = visible;
        m_DialogueCanvas.gameObject.SetActive(visible);
        if (m_Visor != null && camera != null)
            m_Visor.Refresh(camera, visible);
    }

    void UpdateDialoguePlacement(Camera camera)
    {
        if (m_DialogueFollow == null && m_DialogueCanvas != null &&
            !m_DialogueCanvas.TryGetComponent(out m_DialogueFollow))
        {
            m_DialogueFollow = m_DialogueCanvas.gameObject.AddComponent<SubtitleGazeFollow>();
            m_DialogueFollow.Configure(DialogueDistance, DialogueViewportY,
                DialogueRotationSmoothTime, DialoguePositionSmoothTime);
        }
        if (m_DialogueFollow != null)
            m_DialogueFollow.Follow(camera, Time.unscaledDeltaTime);
    }

    Material ResolveDialogueOverlayMaterial()
    {
        var sourceShader = m_DialogueSubtitleMaterial != null
            ? m_DialogueSubtitleMaterial.shader
            : Shader.Find("UI/NoZTest");
        if (sourceShader == null)
            return null;
        if (m_DialogueOverlayMaterial == null || m_DialogueOverlayMaterial.shader != sourceShader)
        {
            ReleaseDialogueOverlayMaterial();
            m_DialogueOverlayMaterial = m_DialogueSubtitleMaterial != null
                ? new Material(m_DialogueSubtitleMaterial)
                : new Material(sourceShader);
            m_DialogueOverlayMaterial.name = "Dialogue Subtitle Overlay";
            m_DialogueOverlayMaterial.hideFlags = HideFlags.HideAndDontSave;
        }
        // Render in the Overlay queue with ZTest Off so subtitles always draw over opaque geometry,
        // transparent 3D objects, and other world-space UI canvases.
        m_DialogueOverlayMaterial.renderQueue = DialogueOverlayRenderQueue;
        return m_DialogueOverlayMaterial;
    }

    void ReleaseDialogueOverlayMaterial()
    {
        if (m_DialogueOverlayMaterial == null)
            return;
        if (Application.isPlaying)
            Destroy(m_DialogueOverlayMaterial);
        else
            DestroyImmediate(m_DialogueOverlayMaterial);
        m_DialogueOverlayMaterial = null;
    }

    void EnsureHud()
    {
        var camera = Camera.main;
        if (camera == null)
            return;
        var message = EnsureCanvas(MessageCanvasName, transform, new Vector2(1000f, 300f), camera);
        foreach (var name in new[] { "Objectives", "Tokens", "Background", "Paper", "Header Tab",
            "Grab Hint", "Window Dot 0", "Window Dot 1", "Window Dot 2" })
        {
            var child = message.transform.Find(name);
            if (child != null)
                child.gameObject.SetActive(false);
        }
        m_MessageWindow = DesktopWindow.ConfigureStatus(message, "Message", () => m_MessageRequested = false);
        m_MessageWindow.PlaceAt(camera.transform.position + camera.transform.forward * 1.25f, camera);
        m_MessageText = DesktopWindow.Label(DesktopUiStyle.Rect(message.transform, "Subtitles",
            Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, Vector2.zero), 30);
        m_MessageText.color = Color.white;
        DesktopWindow.Stretch(m_MessageText.rectTransform, new Vector2(28f, 24f), new Vector2(28f, 100f));
        var retryRect = DesktopUiStyle.Rect(message.transform, "Retry", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(300f, 64f));
        var retryImage = DesktopUiStyle.Card(retryRect, DesktopUiStyle.StatusTileActive);
        DesktopUiStyle.RoundedBorder(retryRect, DesktopUiStyle.StatusBorder);
        retryImage.raycastTarget = true;
        if (!retryRect.TryGetComponent<Button>(out var actionButton))
            actionButton = retryRect.gameObject.AddComponent<Button>();
        DesktopUiStyle.ConfigureButton(actionButton, retryImage, true);
        actionButton.onClick.RemoveListener(InvokeMessageAction);
        actionButton.onClick.AddListener(InvokeMessageAction);
        var retryLabel = DesktopWindow.Label(DesktopUiStyle.Rect(retryRect, "Label", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, retryRect.sizeDelta), 30, TextAnchor.MiddleCenter);
        retryLabel.font = DesktopUiStyle.DisplayFont;
        retryLabel.text = m_ActionLabel;
        retryLabel.color = Color.white;
        retryRect.gameObject.SetActive(m_MessageAction != null);
        if (m_MessageAction != null)
            DesktopWindow.Stretch(m_MessageText.rectTransform, new Vector2(28f, 100f), new Vector2(28f, 100f));
        m_MessageWindow.SetVisible(m_MessageRequested && !string.IsNullOrWhiteSpace(m_Subtitle));

        m_DialogueCanvas = EnsureCanvas(DialogueCanvasName, camera.transform, new Vector2(1100f, 230f), camera);
        if (!m_DialogueCanvas.TryGetComponent(out m_DialogueGroup))
            m_DialogueGroup = m_DialogueCanvas.gameObject.AddComponent<CanvasGroup>();
        m_DialogueText = DesktopUiStyle.Readout(m_DialogueCanvas, "Dialogue", 36);
        m_DialogueCanvas.sortingOrder = DialogueSortingOrder;
        if (!m_DialogueCanvas.TryGetComponent(out m_DialogueFollow))
            m_DialogueFollow = m_DialogueCanvas.gameObject.AddComponent<SubtitleGazeFollow>();
        m_DialogueFollow.Configure(DialogueDistance, DialogueViewportY,
            DialogueRotationSmoothTime, DialoguePositionSmoothTime);

        m_DialogueText.font = DesktopUiStyle.HeadingFont;
        m_DialogueText.fontSize = 36;
        m_DialogueText.resizeTextForBestFit = true;
        m_DialogueText.resizeTextMinSize = 24;
        m_DialogueText.resizeTextMaxSize = 36;
        m_DialogueText.lineSpacing = 1.04f;
        m_DialogueText.alignment = TextAnchor.MiddleCenter;
        m_DialogueText.color = DesktopUiStyle.AlyxSubtitle;
        DesktopUiStyle.ApplySubtitleShadow(m_DialogueText.rectTransform, 2.2f, 0.90f);
        DesktopWindow.Stretch(m_DialogueText.rectTransform, new Vector2(28f, 52f), new Vector2(28f, 14f));

        foreach (var legacyName in new[] { "Hint Divider", "Continue Footer" })
        {
            var legacy = m_DialogueCanvas.transform.Find(legacyName);
            if (legacy != null)
                legacy.gameObject.SetActive(false);
        }

        m_DialogueHint = DesktopWindow.Label(DesktopUiStyle.Rect(m_DialogueCanvas.transform, "Continue Hint",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(1020f, 38f)),
            24, TextAnchor.MiddleCenter);
        m_DialogueHint.font = DesktopUiStyle.TelemetryFont;
        m_DialogueHint.resizeTextForBestFit = false;
        m_DialogueHint.color = Color.white;
        DesktopUiStyle.ApplySubtitleShadow(m_DialogueHint.rectTransform, 1.5f, 0.82f);

        if (!m_DialogueCanvas.TryGetComponent(out m_DialogueButton))
            m_DialogueButton = m_DialogueCanvas.gameObject.AddComponent<Button>();
        m_DialogueButton.targetGraphic = m_DialogueHint;
        m_DialogueButton.navigation = new Navigation { mode = Navigation.Mode.None };
        var buttonColors = ColorBlock.defaultColorBlock;
        buttonColors.normalColor = DesktopUiStyle.AlyxSubtitleHint;
        buttonColors.highlightedColor = DesktopUiStyle.AlyxSubtitle;
        buttonColors.pressedColor = Color.white;
        buttonColors.selectedColor = DesktopUiStyle.AlyxSubtitleHint;
        buttonColors.disabledColor = DesktopUiStyle.AlyxSubtitleHintDim;
        buttonColors.fadeDuration = 0.08f;
        m_DialogueButton.colors = buttonColors;
        m_DialogueButton.onClick.RemoveAllListeners();
        m_DialogueButton.onClick.AddListener(DismissDialogue);

        if (!m_DialogueCanvas.TryGetComponent<TrackedDeviceGraphicRaycaster>(out var raycaster))
            raycaster = m_DialogueCanvas.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        raycaster.enabled = true;
        raycaster.checkFor3DOcclusion = false;
        raycaster.checkFor2DOcclusion = false;
        RefreshDialogue();
    }

    void InvokeMessageAction() => m_MessageAction?.Invoke();

    Canvas EnsureCanvas(string name, Transform parent, Vector2 size, Camera camera)
    {
        var existing = transform.Find(name) ?? camera.transform.Find(name);
        var obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Canvas));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
        if (!obj.TryGetComponent<DesktopWindow>(out var window) || !window.isMaximized)
            rect.sizeDelta = size;
        rect.localScale = Vector3.one * 0.001f;
        var canvas = obj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        return canvas;
    }

    void RemoveRetiredPanels()
    {
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (canvas.gameObject.scene != gameObject.scene ||
                (canvas.name != "Objectives HUD Canvas" && canvas.name != "Tokens HUD Canvas" &&
                 canvas.name != "Token Counter Canvas" && canvas.name != "Current Folder Path"))
                continue;
            canvas.gameObject.SetActive(false);
            if (Application.isPlaying)
                Destroy(canvas.gameObject);
            else
                DestroyImmediate(canvas.gameObject);
        }
    }
}
