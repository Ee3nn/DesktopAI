using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;

[DisallowMultipleComponent]
public sealed class LevelCompletionFlow : MonoBehaviour
{
    public enum Chapter { Tutorial, LevelOne, LevelTwo, LevelThree }

    public const string TutorialScenePath = "Assets/Scenes/tutorial.unity";
    public const string LevelOneScenePath = "Assets/Scenes/level one.unity";
    public const string TransitionScenePath = "Assets/Scenes/transition.unity";

    readonly List<Behaviour> m_Locomotion = new();
    readonly List<XRGrabInteractable> m_Grabs = new();
    readonly List<InputAction> m_DisabledActions = new();
    readonly List<GameObject> m_HiddenRoots = new();
    readonly List<GameObject> m_HiddenCanvases = new();
    readonly List<(Rigidbody body, bool kinematic, Vector3 velocity, Vector3 angularVelocity)> m_Bodies = new();
    readonly List<(XRDeviceSimulator simulator, Vector3 keyboard, Vector3 mouse, float body)> m_Simulators = new();
    Camera m_Camera;
    DesktopGameHud m_Hud;
    FolderSceneNavigator m_Navigator;
    LevelOneOrders m_LevelOne;
    LevelTwoDiscoveryOrders m_LevelTwo;
    string m_EndingTitle;
    string m_EndingBody;
    Chapter m_Chapter;
    Scene m_PreviousScene;
    Scene m_TransitionScene;
    Canvas m_Canvas;
    Button m_Confirm;
    DesktopSceneFade m_Fade;
    CameraClearFlags m_ClearFlags;
    Color m_Background;
    bool m_PostProcessing;
    bool m_Busy;
    bool m_Proceeding;

    public static bool gameplayLocked { get; private set; }
    public bool isShowing => m_Confirm != null && m_Confirm.isActiveAndEnabled && m_Confirm.interactable;
    public Chapter completedChapter => m_Chapter;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetLock() => gameplayLocked = false;

    internal static LevelCompletionFlow For(DesktopGameHud hud)
    {
        if (!hud.TryGetComponent<LevelCompletionFlow>(out var flow))
            flow = hud.gameObject.AddComponent<LevelCompletionFlow>();
        return flow;
    }

    internal void Begin(Chapter chapter, LevelOneOrders levelOne = null,
        LevelTwoDiscoveryOrders levelTwo = null,
        string endingTitle = null, string endingBody = null)
    {
        if (m_Busy)
            return;
        m_Camera = Camera.main;
        if (m_Camera == null || m_Camera.GetComponentInParent<XROrigin>() == null ||
            !TryGetComponent(out m_Hud))
            throw new MissingReferenceException("Chapter completion requires the game HUD and an XR player camera.");
        if (!Application.CanStreamedLevelBeLoaded(TransitionScenePath) ||
            (chapter == Chapter.Tutorial && !Application.CanStreamedLevelBeLoaded(LevelOneScenePath)))
            throw new System.InvalidOperationException("Tutorial, level one and transition scenes must be included in Build Settings.");
        if (chapter == Chapter.LevelOne && levelOne == null)
            throw new MissingReferenceException("Level One completion requires its order controller.");
        if (chapter == Chapter.LevelTwo && levelTwo == null)
            throw new MissingReferenceException("Level Two completion requires its order controller.");

        m_Chapter = chapter;
        m_LevelOne = levelOne;
        m_LevelTwo = levelTwo;
        m_EndingTitle = endingTitle;
        m_EndingBody = endingBody;
        m_Navigator = m_Hud.GetComponent<FolderSceneNavigator>();
        m_Busy = true;
        m_ClearFlags = m_Camera.clearFlags;
        m_Background = m_Camera.backgroundColor;
        if (m_Camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData))
            m_PostProcessing = cameraData.renderPostProcessing;
        LockGameplay();
        m_Hud.SetDialogueSubtitle(string.Empty);
        StartCoroutine(FinishAction());
    }

    void LockGameplay()
    {
        gameplayLocked = true;
        foreach (var provider in FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None))
            DisableLocomotion(provider);
        foreach (var transformer in FindObjectsByType<XRBodyTransformer>(FindObjectsSortMode.None))
            DisableLocomotion(transformer);
        foreach (var simulator in FindObjectsByType<XRDeviceSimulator>(FindObjectsSortMode.None))
        {
            m_Simulators.Add((simulator,
                new Vector3(simulator.keyboardXTranslateSpeed, simulator.keyboardYTranslateSpeed, simulator.keyboardZTranslateSpeed),
                new Vector3(simulator.mouseXTranslateSensitivity, simulator.mouseYTranslateSensitivity, simulator.mouseScrollTranslateSensitivity),
                simulator.keyboardBodyTranslateMultiplier));
            simulator.keyboardXTranslateSpeed = simulator.keyboardYTranslateSpeed = simulator.keyboardZTranslateSpeed = 0f;
            simulator.mouseXTranslateSensitivity = simulator.mouseYTranslateSensitivity = simulator.mouseScrollTranslateSensitivity = 0f;
            simulator.keyboardBodyTranslateMultiplier = 0f;
            var reset = simulator.resetAction != null ? simulator.resetAction.action : null;
            if (reset != null && reset.enabled && !m_DisabledActions.Contains(reset))
            {
                m_DisabledActions.Add(reset);
                reset.Disable();
            }
        }
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsSortMode.None))
        {
            // The last suction animation owns its body and must be allowed to finish.
            if (file.isBeingStored)
                continue;
            var grab = file.GetComponent<XRGrabInteractable>();
            if (grab.enabled)
            {
                m_Grabs.Add(grab);
                grab.enabled = false;
            }
            if (file.TryGetComponent<Rigidbody>(out var body))
            {
                m_Bodies.Add((body, body.isKinematic,
                    body.isKinematic ? Vector3.zero : body.linearVelocity,
                    body.isKinematic ? Vector3.zero : body.angularVelocity));
                body.isKinematic = true;
            }
        }
    }

    void DisableLocomotion(Behaviour behaviour)
    {
        if (!behaviour.enabled)
            return;
        m_Locomotion.Add(behaviour);
        behaviour.enabled = false;
    }

    IEnumerator FinishAction()
    {
        // Do not pause Time.timeScale: file storage, click feedback and navigation still need to finish.
        yield return null;
        var deadline = Time.unscaledTime + 20f;
        while (HasPendingAction())
        {
            if (Time.unscaledTime >= deadline)
            {
                Debug.LogError("Chapter completion timed out waiting for the final action.", this);
                m_Hud.ShowActionMessage("Unable to continue",
                    "The final action has not finished. Retry after its animation completes.", "Retry",
                    () => { m_Hud.ClearActionMessage(); StartCoroutine(FinishAction()); });
                yield break;
            }
            yield return null;
        }
        m_PreviousScene = SceneManager.GetActiveScene();
        m_Fade = DesktopSceneFade.For(m_Camera);
        yield return m_Fade.Cover();
        var load = SceneManager.LoadSceneAsync(TransitionScenePath, LoadSceneMode.Additive);
        if (load == null)
            throw new System.InvalidOperationException("Could not load the completion transition scene.");
        yield return load;
        m_TransitionScene = SceneManager.GetSceneByPath(TransitionScenePath);
        HideWorld();
        SceneManager.SetActiveScene(m_TransitionScene);
        m_Camera.clearFlags = CameraClearFlags.SolidColor;
        m_Camera.backgroundColor = Color.black;
        if (m_Camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData))
            cameraData.renderPostProcessing = false;
        BuildConfirmation();
        yield return m_Fade.Reveal();
        m_Confirm.interactable = true;
    }

    bool HasPendingAction()
    {
        if (m_Navigator != null && m_Navigator.isTransitioning)
            return true;
        foreach (var file in FindObjectsByType<DesktopFileItem>(FindObjectsSortMode.None))
            if (file.isBeingStored && !file.isStored && !file.isRecycled)
                return true;
        foreach (var outline in FindObjectsByType<DesktopInteractionOutline>(FindObjectsSortMode.None))
            if (outline.isPlayingClickFeedback)
                return true;
        return false;
    }

    void HideWorld()
    {
        m_Hud.ClearActionMessage();
        m_Hud.GetComponent<FolderDesktopController>().Close();
        m_Navigator?.CloseReturnPicker();
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.gameObject.activeSelf || canvas.transform == m_Fade.transform)
                continue;
            m_HiddenCanvases.Add(canvas.gameObject);
            canvas.gameObject.SetActive(false);
        }
        for (var index = 0; index < SceneManager.sceneCount; index++)
        {
            var scene = SceneManager.GetSceneAt(index);
            if (scene == m_TransitionScene || !scene.isLoaded)
                continue;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.activeSelf || root == transform.root.gameObject || root == m_Camera.transform.root.gameObject ||
                    root.GetComponentInChildren<EventSystem>(true) != null ||
                    root.GetComponentInChildren<XRInteractionManager>(true) != null ||
                    root.GetComponentInChildren<InputActionManager>(true) != null ||
                    root.GetComponentInChildren<XRDeviceSimulator>(true) != null)
                    continue;
                m_HiddenRoots.Add(root);
                root.SetActive(false);
            }
        }
    }

    void BuildConfirmation()
    {
        var isFinalEnding = m_Chapter == Chapter.LevelThree;
        var obj = new GameObject("Completion Canvas", typeof(RectTransform), typeof(Canvas),
            typeof(TrackedDeviceGraphicRaycaster));
        SceneManager.MoveGameObjectToScene(obj, m_TransitionScene);
        var rect = (RectTransform)obj.transform;
        rect.sizeDelta = isFinalEnding ? new Vector2(1100f, 640f) : new Vector2(1100f, 500f);
        rect.localScale = Vector3.one * 0.0013f;
        var forward = Vector3.ProjectOnPlane(m_Camera.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.ProjectOnPlane(m_Camera.transform.up, Vector3.up);
        forward.Normalize();
        rect.SetPositionAndRotation(m_Camera.transform.position + forward * 1.7f, Quaternion.LookRotation(forward));
        m_Canvas = obj.GetComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        m_Canvas.worldCamera = m_Camera;
        m_Canvas.sortingOrder = 300;
        var raycaster = obj.GetComponent<TrackedDeviceGraphicRaycaster>();
        raycaster.checkFor3DOcclusion = raycaster.checkFor2DOcclusion = false;
        var title = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(rect, "Congratulations",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(1060f, 86f)),
            60, Color.white, TextAnchor.MiddleCenter);
        title.text = isFinalEnding && !string.IsNullOrWhiteSpace(m_EndingTitle)
            ? m_EndingTitle
            : "Congratulations!";
        DesktopUiStyle.Hairline(rect, "Title Accent", new Vector2(0.5f, 1f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -158f), new Vector2(460f, 2f), DesktopUiStyle.HoloCyan);
        var message = DesktopUiStyle.LightLabel(DesktopUiStyle.Rect(rect, "Completed Chapter", Vector2.one * 0.5f,
            Vector2.one * 0.5f, new Vector2(0f, isFinalEnding ? 8f : 18f),
            isFinalEnding ? new Vector2(1020f, 280f) : new Vector2(1060f, 100f)),
            isFinalEnding ? 34 : 36, Color.white, TextAnchor.MiddleCenter);
        message.horizontalOverflow = HorizontalWrapMode.Wrap;
        message.verticalOverflow = VerticalWrapMode.Overflow;
        message.text = isFinalEnding
            ? (!string.IsNullOrWhiteSpace(m_EndingBody) ? m_EndingBody : LevelThreeConflictOrders.DefaultEndingBody)
            : "You completed " + (m_Chapter == Chapter.Tutorial ? "the tutorial." :
                m_Chapter == Chapter.LevelOne ? "Level 1." : "Level 2.");
        var buttonRect = DesktopUiStyle.Rect(rect, "Confirm", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(650f, 88f));
        var background = DesktopUiStyle.Card(buttonRect, Color.white);
        DesktopUiStyle.RoundedBorder(buttonRect, DesktopUiStyle.Accent);
        DesktopUiStyle.CornerBrackets(buttonRect, DesktopUiStyle.HoloCyan, 16f, 2f);
        background.raycastTarget = true;
        m_Confirm = buttonRect.gameObject.AddComponent<Button>();
        DesktopUiStyle.ConfigureButton(m_Confirm, background, true);
        var colors = m_Confirm.colors;
        colors.normalColor = colors.selectedColor = colors.disabledColor = DesktopUiStyle.HoloGlass;
        colors.highlightedColor = new Color(0.02f, 0.32f, 0.43f, 0.9f);
        colors.pressedColor = new Color(0.04f, 0.60f, 0.70f, 1f);
        colors.fadeDuration = 0.045f;
        m_Confirm.colors = colors;
        m_Confirm.interactable = false;
        m_Confirm.onClick.AddListener(Confirm);
        var label = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(buttonRect, "Label", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, buttonRect.sizeDelta), 34, Color.white, TextAnchor.MiddleCenter);
        label.text = m_Chapter == Chapter.Tutorial ? "Proceed to Level 1" :
            m_Chapter == Chapter.LevelOne ? "Proceed to Level 2" :
            m_Chapter == Chapter.LevelTwo ? "Proceed to Level 3" : "Quit game";
    }

    void Confirm()
    {
        if (!isShowing || m_Proceeding)
            return;
        m_Proceeding = true;
        var colors = m_Confirm.colors;
        colors.disabledColor = colors.pressedColor;
        m_Confirm.colors = colors;
        m_Confirm.interactable = false;
        StartCoroutine(Proceed());
    }

    IEnumerator Proceed()
    {
        for (var elapsed = 0f; elapsed < 0.19f; elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            m_Confirm.transform.localScale = Vector3.one * Mathf.SmoothStep(0.935f, 1f, elapsed / 0.19f);
            yield return null;
        }
        m_Confirm.transform.localScale = Vector3.one;
        yield return m_Fade.Cover();
        if (m_Chapter == Chapter.LevelThree)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            yield break;
        }
        if (m_Chapter == Chapter.Tutorial)
        {
            var load = SceneManager.LoadSceneAsync(LevelOneScenePath, LoadSceneMode.Single);
            load.completed += _ => DesktopSceneFade.RevealLoadedScene();
            yield break;
        }
        m_Canvas.gameObject.SetActive(false);
        RestoreWorld();
        if (m_Chapter == Chapter.LevelOne)
        {
            yield return m_LevelOne.ContinueToLevelTwo();
            if (m_Navigator.currentPath != "Desktop" || m_LevelOne.enabled)
                throw new System.InvalidOperationException("Could not resume the shared computer for Level Two.");
        }
        else if (m_Chapter == Chapter.LevelTwo)
        {
            yield return m_LevelTwo.ContinueToLevelThree();
            if (m_Navigator.currentPath != "Desktop" || m_LevelTwo.enabled)
                throw new System.InvalidOperationException("Could not resume the shared computer for Level Three.");
        }
        yield return SceneManager.UnloadSceneAsync(m_TransitionScene);
        yield return m_Fade.Reveal();
        RestoreInput();
        m_Busy = false;
        m_Proceeding = false;
        m_Canvas = null;
    }

    void RestoreWorld()
    {
        if (m_PreviousScene.IsValid() && m_PreviousScene.isLoaded)
            SceneManager.SetActiveScene(m_PreviousScene);
        foreach (var root in m_HiddenRoots)
            if (root != null)
                root.SetActive(true);
        m_HiddenRoots.Clear();
        foreach (var canvas in m_HiddenCanvases)
            if (canvas != null)
                canvas.SetActive(true);
        m_HiddenCanvases.Clear();
        if (m_Camera != null)
        {
            m_Camera.clearFlags = m_ClearFlags;
            m_Camera.backgroundColor = m_Background;
            if (m_Camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData))
                cameraData.renderPostProcessing = m_PostProcessing;
        }
    }

    void RestoreInput()
    {
        foreach (var state in m_Bodies)
        {
            if (state.body == null) continue;
            state.body.isKinematic = state.kinematic;
            if (!state.kinematic)
            {
                state.body.linearVelocity = state.velocity;
                state.body.angularVelocity = state.angularVelocity;
            }
        }
        m_Bodies.Clear();
        foreach (var grab in m_Grabs)
            if (grab != null)
                grab.enabled = true;
        m_Grabs.Clear();
        foreach (var behaviour in m_Locomotion)
            if (behaviour != null)
            {
                if (behaviour is XRBodyTransformer transformer)
                    transformer.beforeApplyTransformations += DiscardBufferedMovement;
                behaviour.enabled = true;
            }
        m_Locomotion.Clear();
        foreach (var state in m_Simulators)
        {
            if (state.simulator == null) continue;
            state.simulator.keyboardXTranslateSpeed = state.keyboard.x;
            state.simulator.keyboardYTranslateSpeed = state.keyboard.y;
            state.simulator.keyboardZTranslateSpeed = state.keyboard.z;
            state.simulator.mouseXTranslateSensitivity = state.mouse.x;
            state.simulator.mouseYTranslateSensitivity = state.mouse.y;
            state.simulator.mouseScrollTranslateSensitivity = state.mouse.z;
            state.simulator.keyboardBodyTranslateMultiplier = state.body;
        }
        m_Simulators.Clear();
        foreach (var action in m_DisabledActions)
            action.Enable();
        m_DisabledActions.Clear();
        gameplayLocked = false;
    }

    static void DiscardBufferedMovement(XRBodyTransformer transformer)
    {
        transformer.beforeApplyTransformations -= DiscardBufferedMovement;
        var origin = transformer.xrOrigin.Origin.transform;
        var position = origin.position;
        var rotation = origin.rotation;
        // XRI retains queued movement while disabled. Drain it without moving the resumed player.
        transformer.QueueTransformation(new DelegateXRBodyTransformation(body =>
        {
            body.originTransform.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();
        }), int.MaxValue);
    }

    void OnDestroy()
    {
        if (!m_Busy)
            return;
        // Avoid re-enabling XR components during teardown: enabling an XRGrabInteractable after
        // XRInteractionManager is destroyed spawns a new XRInteractionManager in OnDestroy.
        foreach (var action in m_DisabledActions)
            action.Enable();
        m_DisabledActions.Clear();
        gameplayLocked = false;
    }
}
