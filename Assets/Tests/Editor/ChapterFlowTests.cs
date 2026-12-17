using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Unity.XR.CoreUtils;
using Object = UnityEngine.Object;

public sealed class ChapterFlowTests
{
    static readonly Type TutorialType = RuntimeType("LevelOneTutorial");
    static readonly Type OrdersType = RuntimeType("LevelOneOrders");
    static readonly Type DiscoveryType = RuntimeType("LevelTwoDiscoveryOrders");
    static readonly Type FileType = RuntimeType("DesktopFileItem");
    static readonly Type FolderType = RuntimeType("FolderDropTarget");
    static readonly Type HudType = RuntimeType("DesktopGameHud");
    static readonly Type ControllerType = RuntimeType("FolderDesktopController");
    static readonly Type NavigatorType = RuntimeType("FolderSceneNavigator");
    static readonly Type FlowType = RuntimeType("LevelCompletionFlow");
    Keyboard m_Keyboard;
    Mouse m_Mouse;
    XRSimulatedController m_Hand;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (m_Keyboard != null && m_Keyboard.added) InputSystem.RemoveDevice(m_Keyboard);
        if (m_Mouse != null && m_Mouse.added) InputSystem.RemoveDevice(m_Mouse);
        if (m_Hand != null && m_Hand.added) InputSystem.RemoveDevice(m_Hand);
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    void AddDevices()
    {
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        m_Mouse = InputSystem.AddDevice<Mouse>();
    }

    [UnityTest]
    public IEnumerator TutorialGuidesThePlayerThroughTheWallDisplayAndConfirmsBeforeLevelOne()
    {
        yield return new EnterPlayMode();
        AddDevices();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/tutorial.unity", LoadSceneMode.Single);
        yield return null;
        yield return PlayTutorial();
    }

    IEnumerator PlayTutorial()
    {
        var tutorial = Find(TutorialType);
        var hud = Find(HudType);
        var controller = Find(ControllerType);
        var navigator = hud.GetComponent(NavigatorType);
        var note = Find(FileType, "file.docx");
        var practice = Find(FolderType, "Practice");
        var documents = Find(FolderType, "Documents");
        Assert.That(All(OrdersType), Is.Empty);
        Assert.That(All(DiscoveryType), Is.Empty);
        Assert.That(All(FileType).Count(), Is.EqualTo(1));
        Assert.That(All(FolderType).Count(), Is.EqualTo(2));
        Assert.That(All(FileType).Concat(All(FolderType)).Any(item => item.gameObject.activeInHierarchy), Is.False);
        Assert.That(Step(tutorial), Is.EqualTo("MoveAndTurn"));
        var origin = Camera.main.GetComponentInParent<XROrigin>();
        origin.transform.position += Vector3.right * 0.5f;
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("MoveAndTurn"), "Walking alone must not skip turning practice.");
        origin.RotateAroundCameraUsingOriginUp(35f);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("CheckDisplay"));
        var panel = (RectTransform)Find(RuntimeType("DesktopWallStatus")).transform.Find("Boundary West/Wall Status Canvas");
        Assert.That(Get<Transform>(tutorial, "currentGuidedTarget"), Is.SameAs(panel));
        Assert.That(WallText(), Does.Contain("Next: pick up file.docx"));
        var completed = (RectTransform)panel.Find("Objectives/Completed Tutorial Order");
        var bottom = panel.InverseTransformPoint(completed.TransformPoint(completed.rect.min));
        Assert.That(bottom.y, Is.GreaterThan(((RectTransform)panel.Find("Path Divider")).anchoredPosition.y),
            "The fading instruction must not overlap the current path.");
        var caption = Camera.main.transform.Find("Dialogue Subtitles Canvas");
        var opacity = caption.GetComponent<CanvasGroup>();
        var instruction = caption.Find("Dialogue").GetComponent<Text>();
        Assert.That(opacity.blocksRaycasts, Is.False);
        yield return new WaitForSecondsRealtime(1.9f);
        Assert.That(instruction.text, Does.Contain("Turn"));
        Assert.That(completed.gameObject.activeSelf, Is.True);
        Assert.That(opacity.alpha, Is.EqualTo(1f));
        Assert.That(note.gameObject.activeInHierarchy, Is.False, "Waiting without looking must not advance.");
        var faded = false;
        var until = Time.unscaledTime + 2f;
        while (!instruction.text.Contains("wall display") && Time.unscaledTime < until)
        {
            faded |= opacity.alpha > 0f && opacity.alpha < 1f;
            yield return null;
        }
        Assert.That(faded, Is.True);
        Assert.That(instruction.text, Does.Contain("wall display"));
        Assert.That(completed.gameObject.activeSelf, Is.False);
        origin.MatchOriginUpCameraForward(Vector3.up,
            Vector3.ProjectOnPlane(panel.position - Camera.main.transform.position, Vector3.up).normalized);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("CheckDisplay"), "A passing glance must not skip the wall objective.");
        until = Time.unscaledTime + 4f;
        while (Step(tutorial) == "CheckDisplay" && Time.unscaledTime < until)
            yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("GrabAndDrop"));
        Assert.That(note.gameObject.activeInHierarchy, Is.True);
        Assert.That(DistanceFromPlayer(note), Is.InRange(2.7f, 4f));
        var towardFile = Vector3.ProjectOnPlane(note.transform.position - Camera.main.transform.position, Vector3.up);
        Assert.That(Vector3.Dot(note.transform.forward, towardFile.normalized), Is.GreaterThan(0.95f),
            "The practice file should show its face, not its thin side, after turning toward the monitor.");
        Assert.That(practice.gameObject.activeInHierarchy, Is.False);
        yield return null;
        Assert.That(Camera.main.transform.Find("Tutorial Guide Canvas"), Is.Null);
        var waypoint = hud.transform.Find("Action Waypoint");
        var command = waypoint.Find("Callout/Action").GetComponent<Text>();
        Assert.That(waypoint.GetComponent<Canvas>().enabled, Is.True);
        Assert.That(command.text, Does.Contain("GRIP"));
        Assert.That(waypoint.Find("Pointer").gameObject.activeSelf, Is.False);
        var frame = (RectTransform)note.transform.Find("Interaction Border");
        var color = frame.Find("Edge 0").GetComponent<Image>().color;
        Assert.That(color.r, Is.GreaterThan(color.g));
        Assert.That(color.g, Is.GreaterThan(color.b));
        Assert.That(waypoint.Find("Leader").GetComponent<Image>().color, Is.EqualTo(color));
        var contact = frame.InverseTransformPoint(waypoint.Find("Leader").position);
        Assert.That(Mathf.Abs(contact.x), Is.EqualTo(frame.rect.width * 0.5f).Within(0.002f));
        Assert.That(contact.y, Is.EqualTo(frame.rect.yMax).Within(0.002f));

        var manager = Object.FindFirstObjectByType<XRInteractionManager>();
        var grab = note.GetComponent<XRGrabInteractable>();
        var hand = new GameObject("Practice hand").AddComponent<XRDirectInteractor>();
        hand.interactionManager = manager;
        manager.SelectEnter((IXRSelectInteractor)hand, grab);
        manager.CancelInteractableSelection((IXRSelectInteractable)grab);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("GrabAndDrop"), "Cancellation is not a successful drop.");
        manager.SelectEnter((IXRSelectInteractor)hand, grab);
        manager.SelectExit((IXRSelectInteractor)hand, grab);
        yield return null;
        Object.Destroy(hand.gameObject);
        Assert.That(Step(tutorial), Is.EqualTo("EnterFolder"));
        Assert.That(practice.gameObject.activeInHierarchy, Is.True);
        Assert.That(DistanceFromPlayer(practice), Is.InRange(2.7f, 4.5f));
        Assert.That(WallText(), Does.Contain("Grab & Drop"), "Keep the completed order visible during the handoff.");
        Assert.That(documents.gameObject.activeInHierarchy, Is.False);
        Call(controller, "Open", practice, true);
        yield return Navigation(navigator);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("DropIntoFolder"));
        Assert.That(note.gameObject.scene, Is.EqualTo(SceneManager.GetActiveScene()));
        Assert.That(documents.gameObject.activeInHierarchy, Is.True);
        Assert.That(DistanceFromPlayer(note), Is.GreaterThan(2.7f));
        Assert.That(DistanceFromPlayer(documents), Is.GreaterThan(2.7f));
        var pad = Find(RuntimeType("FolderExitPad"));
        Assert.That(pad.gameObject.activeInHierarchy, Is.False, "The exit pad is introduced only after extraction.");
        yield return Store(note, documents);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("ExtractFile"));
        Call(controller, "Open", documents, true);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("ExtractFile"), "Opening the window is not extraction.");
        Assert.That(command.text, Does.Contain("DRAG"));
        var icon = Find(RuntimeType("FolderDesktopIcon"));
        Assert.That(icon.transform.Find("Frame 0").GetComponent<Image>().color, Is.EqualTo(color));
        var ray = CreateRay();
        Assert.That((bool)Call(controller, "TryExtractFile", note, ray,
            documents.transform.position + Vector3.back * 2f + Vector3.up * 0.5f), Is.True);
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("UseExitPad"));
        ray.EndManualInteraction();
        yield return null;
        Assert.That(Step(tutorial), Is.EqualTo("UseExitPad"), "Releasing the extracted file must not regress the tutorial.");
        Assert.That(pad.gameObject.activeInHierarchy, Is.True);
        Assert.That(command.text, Does.Contain("EXIT PAD"));
        Assert.That(Get<int>(hud, "tokens"), Is.EqualTo(10000));
        origin.MoveCameraToWorldLocation(new Vector3(pad.transform.position.x,
            Camera.main.transform.position.y, pad.transform.position.z));
        Physics.SyncTransforms();
        yield return null;
        yield return null;
        var destination = navigator.transform.Find("Return Destinations/Return 0").GetComponent<Button>();
        destination.onClick.Invoke();
        Assert.That(Locked, Is.True, "The final return selection must lock movement synchronously.");
        Assert.That(Step(tutorial), Is.EqualTo("Completed"));
        var flow = hud.GetComponent(FlowType);
        yield return Completion(flow);
        Assert.That(All(OrdersType), Is.Empty, "Level 1 must not load before confirmation.");
        Assert.That(Confirmation().GetComponentInChildren<Text>().text, Is.EqualTo("Proceed to Level 1"));
        AssertBlackBackground();
        yield return VerifyMovementLocked();
        yield return ClickUi(ray, (RectTransform)Confirmation().transform);
        var deadline = Time.unscaledTime + 10f;
        while (SceneManager.GetActiveScene().path != "Assets/Scenes/level one.unity" && Time.unscaledTime < deadline)
            yield return null;
        yield return null;
        Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo("Assets/Scenes/level one.unity"));
        Assert.That(All(TutorialType), Is.Empty);
        Assert.That(Locked, Is.False);
        Assert.That(All(FileType).Count(), Is.EqualTo(12));
        Assert.That(All(FolderType).Count(), Is.EqualTo(37));
        Assert.That(Get<bool>(Find(OrdersType), "hasStarted"), Is.False);
        var reveal = Camera.main.transform.Find("Scene Fade").GetComponent<Image>();
        Assert.That(reveal.color.a, Is.GreaterThan(0f), "Level One should start behind the fade.");
        yield return new WaitForSecondsRealtime(0.8f);
        Assert.That(reveal.color.a, Is.Zero);
    }

    static float DistanceFromPlayer(Component item) =>
        Vector3.ProjectOnPlane(item.transform.position - Camera.main.transform.position, Vector3.up).magnitude;

    [UnityTest]
    public IEnumerator LastFileLocksImmediatelyFinishesAnimationAndPreservesTheSharedComputer()
    {
        yield return new EnterPlayMode();
        AddDevices();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        yield return PlayLevelOne();
    }

    IEnumerator PlayLevelOne()
    {
        var scene = SceneManager.GetActiveScene();
        var hud = Find(HudType);
        var orders = Find(OrdersType);
        var controller = Find(ControllerType);
        var navigator = hud.GetComponent(NavigatorType);
        var files = All(FileType).ToArray();
        var bin = Find(RuntimeType("RecycleBin"));
        foreach (var file in files.Where(file => file.name.StartsWith("Screenshot")))
            Assert.That((bool)Call(bin, "Recycle", file), Is.True);
        var origin = Camera.main.GetComponentInParent<XROrigin>();
        origin.transform.position += Vector3.right * 0.2f;
        yield return DismissDialogue("Hi Agent, Could you help me organize my computer?");
        yield return DismissDialogue("Move all the literature essays into the English folder.");
        Assert.That(WallText(), Does.Contain("Go to: Desktop/Schoolwork"));
        Assert.That(WallText(), Does.Contain("Drop ShakespeareLitEssay.docx into Desktop/Schoolwork/English"));
        var desktopHeadPosition = Camera.main.transform.position;
        yield return EnterPath(controller, navigator, "Schoolwork");
        var essay = Find(FileType, "ShakespeareLitEssay.docx");
        yield return Store(essay, (Component)FileType.GetProperty("correctFolder").GetValue(essay));
        yield return DismissDialogue("Within the math folder, move all the files into their corresponding file type folders.");
        Assert.That(WallText(), Does.Contain("Desktop/Schoolwork/Math/Documents"));
        Call(controller, "Open", Find(FolderType, "Math"), true);
        yield return Navigation(navigator);
        yield return null;
        Assert.That(WallText(), Does.Contain("Go to: Desktop/Schoolwork/Math"));
        Assert.That(WallText(), Does.Contain("Desktop/Schoolwork/Math/Documents"),
            "Paths must retain their ancestors after the folders move into separate runtime scenes.");
        foreach (var name in new[] { "Pre-Cal Notes.docx", "MathematicsCore2019.pdf" })
        {
            var file = Find(FileType, name);
            yield return Store(file, (Component)FileType.GetProperty("correctFolder").GetValue(file));
        }
        var last = Find(FileType, "3rdMTPresentation.pptx");
        var target = (Component)FileType.GetProperty("correctFolder").GetValue(last);
        OrdersType.GetField("m_TimerStartedAt", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(orders, Time.unscaledTime - 119.99f);
        var tokens = Get<int>(hud, "tokens");
        var frozenPosition = origin.transform.position;
        Object.FindFirstObjectByType<XRBodyTransformer>().QueueTransformation(
            new XROriginMovement { motion = Vector3.right * 2f, forceUnconstrained = true });
        BeginStorage(last, target);
        var flow = hud.GetComponent(FlowType);
        Assert.That(Locked, Is.True, "Do not wait for the suction animation, reading delay or another dialogue.");
        Assert.That(Get<bool>(orders, "isComplete"), Is.True);
        Assert.That(Get<bool>(orders, "hasFailed"), Is.False);
        Assert.That(Get<bool>(last, "isStored"), Is.False);
        Assert.That(Get<bool>(flow, "isShowing"), Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1f));
        yield return null;
        Assert.That(Vector3.Distance(origin.transform.position, frozenPosition), Is.LessThan(0.005f));
        Assert.That(last.gameObject.activeSelf, Is.True);
        Assert.That(Get<bool>(flow, "isShowing"), Is.False);
        yield return Completion(flow);
        Assert.That(Get<bool>(last, "isStored"), Is.True);
        Assert.That(Get<int>(hud, "tokens"), Is.EqualTo(tokens));
        Assert.That(Get<bool>(orders, "hasFailed"), Is.False);
        var next = (Behaviour)hud.GetComponent(DiscoveryType);
        Assert.That(next.enabled, Is.False);
        var button = Confirmation();
        Assert.That(button.GetComponentInChildren<Text>().text, Is.EqualTo("Proceed to Level 2"));
        button.onClick.Invoke();
        button.onClick.Invoke();
        Assert.That(button.interactable, Is.False);
        Assert.That(button.transform.localScale.x, Is.LessThan(1f), "The press must render before loading starts.");
        yield return null;
        Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo("Assets/Scenes/transition.unity"));
        var deadline = Time.unscaledTime + 10f;
        while ((Locked || !next.enabled) && Time.unscaledTime < deadline)
            yield return null;
        yield return null;
        Assert.That(Locked, Is.False);
        Assert.That(next.enabled, Is.True);
        Assert.That(((Behaviour)orders).enabled, Is.False);
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(Get<string>(navigator, "currentPath"), Is.EqualTo("Desktop"));
        Assert.That(Vector3.ProjectOnPlane(Camera.main.transform.position - desktopHeadPosition, Vector3.up).magnitude,
            Is.LessThan(0.005f), "Buffered movement must not displace the player when the next chapter unlocks.");
        foreach (var file in files.Where(file => FileType.GetProperty("correctFolder").GetValue(file) != null))
        {
            Assert.That(Get<bool>(file, "isStored"), Is.True);
            Assert.That(FileType.GetProperty("storedFolder").GetValue(file),
                Is.SameAs(FileType.GetProperty("correctFolder").GetValue(file)));
        }
        Assert.That(Get<int>(bin, "recycledCount"), Is.EqualTo(2));
        Assert.That(Object.FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None).Any(provider => provider.enabled), Is.True);
        Call(controller, "OpenBin", bin, true);
        var ray = CreateRay();
        var screenshot = files.First(file => file.name.StartsWith("Screenshot"));
        Assert.That((bool)Call(controller, "TryExtractFile", screenshot, ray,
            bin.transform.position + Vector3.left * 1.4f + Vector3.up * 0.8f), Is.True);
        ray.EndManualInteraction();
        Assert.That(screenshot.gameObject.activeInHierarchy, Is.True);
    }

    [UnityTest]
    public IEnumerator LevelTwoDisplaysExactPathsAndProceedsToLevelThreeWithLiveTraces()
    {
        yield return new EnterPlayMode();
        AddDevices();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return null;
        yield return PlayLevelTwo();
    }

    IEnumerator PlayLevelTwo()
    {
        var hud = Find(HudType);
        var orders = Find(DiscoveryType);
        var controller = Find(ControllerType);
        var navigator = hud.GetComponent(NavigatorType);
        var bin = Find(RuntimeType("RecycleBin"));
        Camera.main.GetComponentInParent<XROrigin>().transform.position += Vector3.right * 0.2f;
        yield return DismissDialogue("Mom: She rushed to empty her screen when I walked past. Pull Screenshot 2026-12-1 221603.png out of the Trash Bin and leave it on the Desktop so I can check the timestamp.");
        Assert.That(WallText(), Does.Contain("Desktop/Trash Bin"));
        Assert.That(WallText(), Does.Contain("Screenshot 2026-12-1 221603.png"));
        var ray = CreateRay();
        Call(controller, "OpenBin", bin, true);
        var shot = Find(FileType, "Screenshot 2026-12-1 221603.png");
        Assert.That((bool)Call(controller, "TryExtractFile", shot, ray,
            bin.transform.position + Vector3.left * 1.4f + Vector3.up * 0.8f), Is.True);
        ray.EndManualInteraction();
        yield return null;

        yield return DismissDialogue("Dad: I knew that laptop fan wasn't running for homework. Bring Minecraft's launcher.exe out to the Desktop so I can see what she stayed up playing.");
        Assert.That(WallText(), Does.Contain("This Computer/D:/Microsoft Games/Minecraft"));
        Assert.That(WallText(), Does.Contain("launcher.exe"));
        yield return EnterPath(controller, navigator, "This Computer", "D:", "Microsoft Games", "Minecraft");
        var game = Find(FileType, "launcher.exe");
        ray.StartManualInteraction((IXRSelectInteractable)game.GetComponent<XRGrabInteractable>());
        yield return (IEnumerator)Call(navigator, "ReturnToDesktop");
        ray.EndManualInteraction();
        yield return null;

        yield return DismissDialogue("Mom: Hold on, I hear her coming upstairs—quick, bring Jason.txt from her November 25th WeChat chat history onto the Desktop so we can read it later!");
        Assert.That(WallText(), Does.Contain("This Computer/C:/Program Files/Wechat/userdata/chat-history/November/25th"));
        Assert.That(WallText(), Does.Contain("Jason.txt"));
        yield return EnterPath(controller, navigator, "This Computer", "C:", "Program Files", "Wechat",
            "userdata", "chat-history", "November", "25th");
        var jason = Find(FileType, "Jason.txt");
        Assert.That((bool)Call(controller, "TryExtractFile", jason, ray,
            Camera.main.transform.position + Camera.main.transform.forward * 1.2f), Is.True);
        yield return (IEnumerator)Call(navigator, "ReturnToDesktop");
        ray.EndManualInteraction();
        yield return null;
        yield return null;

        Assert.That(Get<bool>(orders, "isComplete"), Is.True);
        Assert.That(Locked, Is.True);
        yield return Completion(hud.GetComponent(FlowType));
        Assert.That(Confirmation().GetComponentInChildren<Text>().text, Is.EqualTo("Proceed to Level 3"));
        Assert.That(Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Any(text => text.text == "You completed Level 2."), Is.True);
        yield return VerifyMovementLocked();

        var levelThree = (Behaviour)hud.GetComponent(RuntimeType("LevelThreeConflictOrders"));
        Assert.That(levelThree.enabled, Is.False);
        Confirmation().onClick.Invoke();
        var deadline = Time.unscaledTime + 10f;
        while ((Locked || !levelThree.enabled) && Time.unscaledTime < deadline)
            yield return null;
        yield return null;
        Assert.That(Locked, Is.False);
        Assert.That(levelThree.enabled, Is.True);
        Assert.That(((Behaviour)orders).enabled, Is.False);
        Assert.That(Get<string>(navigator, "currentPath"), Is.EqualTo("Desktop"));
        foreach (var clue in new[] { "Screenshot 2026-12-1 221603.png", "launcher.exe", "Jason.txt" })
            Assert.That(Find(FileType, clue).gameObject.activeInHierarchy, Is.True, clue);
    }

    XRRayInteractor CreateRay()
    {
        foreach (var interactor in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            interactor.enabled = false;
        var ray = new GameObject("Chapter flow controller").AddComponent<XRRayInteractor>();
        ray.transform.SetParent(Camera.main.GetComponentInParent<XROrigin>().transform, false);
        ray.handedness = InteractorHandedness.Left;
        ray.maxRaycastDistance = 10f;
        if (m_Hand == null)
        {
            m_Hand = InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(m_Hand, UnityEngine.InputSystem.CommonUsages.LeftHand);
        }
        ray.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.InputAction;
        ray.uiPressInput.inputActionPerformed.AddBinding("<XRController>{LeftHand}/triggerPressed");
        ray.uiPressInput.inputActionValue.AddBinding("<XRController>{LeftHand}/trigger");
        ray.uiPressInput.EnableDirectActionIfModeUsed();
        return ray;
    }

    IEnumerator Trigger()
    {
        var state = new XRSimulatedControllerState { deviceRotation = Quaternion.identity, trigger = 1f };
        InputSystem.QueueStateEvent(m_Hand, state.WithButton(ControllerButton.TriggerButton));
        yield return null;
        yield return null;
        state.trigger = 0f;
        InputSystem.QueueStateEvent(m_Hand, state.WithButton(ControllerButton.TriggerButton, false));
        yield return null;
        yield return null;
    }

    IEnumerator ClickUi(XRRayInteractor ray, RectTransform target)
    {
        ray.transform.SetPositionAndRotation(target.TransformPoint(target.rect.center) - target.forward * 0.35f, target.rotation);
        yield return null;
        yield return null;
        Assert.That(ray.TryGetCurrentUIRaycastResult(out var hit), Is.True, target.name);
        Assert.That(hit.gameObject.transform == target || hit.gameObject.transform.IsChildOf(target), Is.True, target.name);
        yield return Trigger();
    }

    IEnumerator VerifyMovementLocked()
    {
        Assert.That(Object.FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None).All(provider => !provider.enabled), Is.True);
        var camera = Camera.main;
        var before = camera.transform.position;
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.W));
        yield return new WaitForSecondsRealtime(0.2f);
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
        Assert.That(Vector3.Distance(camera.transform.position, before), Is.LessThan(0.005f),
            "Simulator walking must also be locked while waiting for confirmation.");
        Assert.That(camera.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>().enabled, Is.True);
    }

    static IEnumerator EnterPath(Component controller, Component navigator, params string[] names)
    {
        Component parent = null;
        foreach (var name in names)
        {
            var folder = All(FolderType).Single(folder => Get<string>(folder, "folderName") == name &&
                (Component)Call(navigator, "ContainingRoom", folder.transform) == parent);
            Call(controller, "Open", folder, true);
            yield return Navigation(navigator);
            yield return null;
            parent = folder;
        }
    }

    static IEnumerator Navigation(Component navigator)
    {
        var deadline = Time.unscaledTime + 8f;
        while (Get<bool>(navigator, "isTransitioning") && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Get<bool>(navigator, "isTransitioning"), Is.False);
    }

    static void BeginStorage(Component file, Component folder)
    {
        var point = (Vector3)FolderType.GetProperty("suctionPoint").GetValue(folder);
        file.transform.position = point + new Vector3(0f, 0.3f, -0.5f);
        Physics.SyncTransforms();
        Assert.That((bool)DesktopTestAccess.Invoke(FolderType, "TryStoreNearest", null, file), Is.True);
    }

    static IEnumerator Store(Component file, Component folder)
    {
        BeginStorage(file, folder);
        var deadline = Time.unscaledTime + 5f;
        while (!Get<bool>(file, "isStored") && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Get<bool>(file, "isStored"), Is.True);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.SameAs(folder));
    }

    static IEnumerator DismissDialogue(string expected)
    {
        var deadline = Time.unscaledTime + 12f;
        Button button = null;
        while (Time.unscaledTime < deadline)
        {
            var caption = Camera.main.transform.Find("Dialogue Subtitles Canvas");
            if (caption != null && caption.gameObject.activeInHierarchy &&
                caption.Find("Dialogue").GetComponent<Text>().text == expected)
            {
                button = caption.GetComponent<Button>();
                if (button.interactable) break;
            }
            yield return null;
        }
        Assert.That(button, Is.Not.Null, expected);
        Assert.That(button.interactable, Is.True);
        button.onClick.Invoke();
        yield return null;
        yield return null;
    }

    static IEnumerator Completion(Component flow)
    {
        var deadline = Time.unscaledTime + 15f;
        while (!Get<bool>(flow, "isShowing") && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Get<bool>(flow, "isShowing"), Is.True);
        Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo("Assets/Scenes/transition.unity"));
        Assert.That(Camera.main.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
        Assert.That(Camera.main.backgroundColor, Is.EqualTo(Color.black));
    }

    static void AssertBlackBackground()
    {
        var camera = Camera.main;
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var target = new RenderTexture(256, 144, 24);
        var pixels = new Texture2D(256, 144, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 256, 144), 0, 0);
            pixels.Apply();
            foreach (var point in new[] { new Vector2Int(2, 2), new Vector2Int(253, 2), new Vector2Int(2, 141), new Vector2Int(253, 141) })
                Assert.That(pixels.GetPixel(point.x, point.y).maxColorComponent, Is.LessThan(0.02f));
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(pixels);
        }
    }

    static Button Confirmation() => GameObject.Find("Completion Canvas/Confirm").GetComponent<Button>();
    static string Step(Component tutorial) => TutorialType.GetProperty("currentStep").GetValue(tutorial).ToString();
    static bool Locked => (bool)FlowType.GetProperty("gameplayLocked").GetValue(null);
    static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static Component[] All(Type type) => Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None).Cast<Component>().ToArray();
    static Component Find(Type type, string name = null) => All(type).First(item => name == null || item.name == name);
    static T Get<T>(Component item, string property) => (T)item.GetType().GetProperty(property).GetValue(item);
    static object Call(Component item, string method, params object[] arguments) =>
        DesktopTestAccess.Invoke(item.GetType(), method, item, arguments);
    static string WallText() => string.Join("\n", Object.FindObjectsByType(RuntimeType("DesktopWallStatus"), FindObjectsSortMode.None)
        .Cast<Component>().SelectMany(status => status.transform.Find("Boundary West/Wall Status Canvas/Objectives")
            .GetComponentsInChildren<Text>()).Select(text => text.text));
}
