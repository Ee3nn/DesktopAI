using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

public sealed class FolderSceneNavigationTests
{
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type ControllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
    static readonly Type PadType = Type.GetType("FolderExitPad, Assembly-CSharp", true);
    Component m_Controller;
    Component m_Navigator;
    XROrigin m_Origin;
    Scene m_Desktop;
    Keyboard m_Keyboard;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Desktop = SceneManager.GetActiveScene();
        m_Controller = Find(ControllerType);
        m_Navigator = m_Controller.GetComponent(NavigatorType);
        m_Origin = Object.FindFirstObjectByType<XROrigin>();
        Assert.That(m_Navigator, Is.Not.Null);
        Assert.That(Path, Is.EqualTo("Desktop"));
        var status = (Component)Object.FindFirstObjectByType(Type.GetType("DesktopWallStatus, Assembly-CSharp", true));
        Assert.That(status.transform.Find("Boundary West/Wall Status Canvas/Current Path").GetComponent<Text>().text,
            Is.EqualTo("DESKTOP"));
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (m_Keyboard != null)
            InputSystem.RemoveDevice(m_Keyboard);
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator StandaloneDesktopsVarySchoolworkWithoutCrowdingLandmarksOrLooseFiles()
    {
        var binType = Type.GetType("RecycleBin, Assembly-CSharp", true);
        var previous = new System.Collections.Generic.List<Vector3>();
        foreach (var level in new[] { "one", "two", "three" })
        {
            if (level != "one")
            {
                yield return SceneManager.LoadSceneAsync($"Assets/Scenes/level {level}.unity", LoadSceneMode.Single);
                yield return null;
            }
            var point = Find(FolderType, "Schoolwork").transform.position;
            foreach (var other in previous)
                Assert.That(Vector3.Distance(point, other), Is.GreaterThan(0.5f), level);
            previous.Add(point);
            foreach (var landmark in new[] { Find(FolderType, "This Computer"), Find(binType) })
                Assert.That(Vector3.Distance(point, landmark.transform.position), Is.GreaterThan(4f));
            foreach (Component file in Object.FindObjectsByType(FileType, FindObjectsSortMode.None))
                Assert.That(Vector3.ProjectOnPlane(point - file.transform.position, Vector3.up).magnitude,
                    Is.GreaterThanOrEqualTo(2.999f), file.name);
        }
    }

    [UnityTest]
    public IEnumerator SimulatorCanEnterSchoolworkByItsIconAndNameFromDesktopSpawn()
    {
        yield return DesktopTestAccess.EnableSimulator();
        var folder = Find(FolderType, "Schoolwork");
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.LeftShift));
            InputSystem.Update();
            yield return null;
            yield return null;
            var hand = Array.Find(Object.FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None),
                h => h.handedness == InteractorHandedness.Left);
            Assert.That(hand, Is.Not.Null);
            var ray = hand.farInteractionCaster.castOrigin;
            IEnumerator AimAt(Transform target)
            {
                var until = Time.unscaledTime + 3f;
                float aimError;
                do
                {
                    ray.LookAt(target.position);
                    yield return null;
                    var caster = hand.farInteractionCaster;
                    var origin = caster.effectiveCastOrigin.position;
                    aimError = Vector3.Angle(caster.lastSamplePoint - origin, target.position - origin);
                }
                while (aimError > 0.15f && Time.unscaledTime < until);
                Assert.That(aimError, Is.LessThan(0.2f), "The saved controller ray must be aimed at " + target.name);
            }
            var screenshot = Find(FileType, "Screenshot 2026-12-4 083435.png");
            yield return AimAt(screenshot.transform);
            var endpoint = ((IXRRayProvider)hand).rayEndTransform;
            Assert.That(endpoint != null ? endpoint.GetComponentInParent(FileType) : null, Is.SameAs(screenshot),
                "Start by pointing at a grabbable file, as on the real desktop.");
            foreach (var target in new[] { folder.transform, folder.transform.Find("Projected Label/Label Card") })
            {
                yield return AimAt(target);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                yield return null;
                yield return WaitForNavigation();
                Assert.That(Path, Is.EqualTo("Desktop/Schoolwork"),
                    $"Trigger on {target.name} from {ray.position} toward {target.position} must enter the room.");
                Assert.That(Find(FolderType, "English").gameObject.activeInHierarchy, Is.True);
                yield return (IEnumerator)DesktopTestAccess.Invoke(NavigatorType, "ReturnToDesktop", m_Navigator);
            }
        }
        finally { InputSystem.RemoveDevice(mouse); }
    }

    [UnityTest]
    public IEnumerator RoomChangesOnlyWhileFullyCoveredAndRevealsBeforeUnlockingNavigation()
    {
        Open(Find(FolderType, "Schoolwork"));
        var cover = Camera.main.transform.Find("Scene Fade").GetComponent<Image>();
        Assert.That(cover.raycastTarget, Is.False);
        var darkened = false;
        var revealed = false;
        var switched = false;
        var deadline = Time.unscaledTime + 8f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator) && Time.unscaledTime < deadline)
        {
            var alpha = cover.color.a;
            if (SceneManager.GetActiveScene() == m_Desktop)
                darkened |= alpha > 0f && alpha < 1f;
            else
            {
                if (!switched)
                    Assert.That(alpha, Is.EqualTo(1f));
                switched = true;
                revealed |= alpha > 0f && alpha < 1f;
            }
            yield return null;
        }
        Assert.That(darkened && switched && revealed, Is.True);
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork"));
        Assert.That(cover.GetComponent<Canvas>().enabled, Is.False);
    }

    [UnityTest]
    public IEnumerator RoomFilesStartScatteredAwayFromFoldersAndKeepPlayerChangesOnReentry()
    {
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        var math = Find(FolderType, "Math");
        var english = Find(FolderType, "English");
        var mathPosition = math.transform.position;
        var englishPosition = english.transform.position;
        Assert.That(Mathf.Abs(mathPosition.x - englishPosition.x), Is.GreaterThanOrEqualTo(5f));
        Assert.That(Mathf.Abs(mathPosition.z - englishPosition.z), Is.GreaterThanOrEqualTo(1.5f));
        Assert.That(mathPosition.x * englishPosition.x, Is.Negative, "Use both sides even for two folders.");
        var documents = math.transform.Find("3D Contents/Documents").GetComponent(FolderType);
        var notes = Find(FileType, "Pre-Cal Notes.docx");
        Open(math);
        yield return WaitForNavigation();
        var documentsPosition = documents.transform.position;
        var scene = SceneManager.GetActiveScene();
        var root = documents.transform.parent;
        var ground = root.Find("Folder Ground").GetComponent<Renderer>().bounds;
        Assert.That(ground.size.x, Is.EqualTo(12f).Within(0.01f), "Only contents placement should change.");
        var exitPad = root.Find("Exit Folder - Return to Parent");
        Assert.That(exitPad.localScale, Is.EqualTo(new Vector3(1.15f, 0.06f, 1.15f)));
        Assert.That(exitPad.position.x - ground.min.x, Is.InRange(1f, 1.5f));
        var relative = Camera.main.transform.InverseTransformPoint(exitPad.position);
        Assert.That(Mathf.Atan2(relative.x, relative.z) * Mathf.Rad2Deg, Is.InRange(-45f, -35f),
            "The exit should be near the left edge, not behind the arriving player.");
        var positions = new System.Collections.Generic.List<Vector3>();
        var contentCount = 0;
        foreach (Transform child in root)
        {
            if (child.GetComponent(FolderType) == null && child.GetComponent(FileType) == null)
                continue;
            contentCount++;
            Assert.That(child.position.x, Is.InRange(ground.min.x + 0.9f, ground.max.x - 0.9f), child.name);
            Assert.That(child.position.z, Is.InRange(ground.min.z + 0.9f, ground.max.z - 0.9f), child.name);
            if (child.GetComponent(FileType) != null)
            {
                var exit = root.Find("Exit Folder - Return to Parent").position;
                Assert.That(Vector2.Distance(new Vector2(child.position.x, child.position.z),
                    new Vector2(exit.x, exit.z)), Is.GreaterThanOrEqualTo(1.299f),
                    "The corner exit must remain clear of scattered files.");
                foreach (Transform other in root)
                    if (other.GetComponent(FolderType) != null)
                        Assert.That(Vector2.Distance(new Vector2(child.position.x, child.position.z),
                            new Vector2(other.position.x, other.position.z)), Is.GreaterThanOrEqualTo(3f));
            }
            var point = new Vector3(child.position.x, 0f, child.position.z);
            foreach (var previous in positions)
                Assert.That(Vector3.Distance(point, previous), Is.GreaterThanOrEqualTo(1.29f));
            positions.Add(point);
        }
        Assert.That(contentCount, Is.EqualTo(6), "Math should contain three folders and three loose files.");
        notes.GetComponent<Rigidbody>().isKinematic = true;
        notes.transform.position = new Vector3(-2f, 0.8f, 0f);
        notes.GetComponent<Rigidbody>().position = notes.transform.position;
        var movedPosition = notes.transform.position;
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        Assert.That(math.transform.position, Is.EqualTo(mathPosition));
        Assert.That(english.transform.position, Is.EqualTo(englishPosition));
        Open(math);
        yield return WaitForNavigation();
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
        Assert.That(documents.transform.position, Is.EqualTo(documentsPosition));
        Assert.That(Vector3.Distance(notes.transform.position, movedPosition), Is.LessThan(0.001f),
            "Reentry must not reset files the player has rearranged.");
    }

    [UnityTest]
    public IEnumerator NestedScenesKeepStateAndSteppingOffersParentWithoutAutoReturning()
    {
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        var desktopSkybox = RenderSettings.skybox;
        Assert.That(desktopSkybox, Is.Not.Null, "The saved main scene must have its skybox assigned.");
        var math = Find(FolderType, "Math");
        var documents = math.transform.Find("3D Contents/Documents").GetComponent(FolderType);
        var child = new GameObject("Nested Leaf");
        child.transform.SetParent(documents.transform, false);
        var leaf = child.AddComponent(FolderType);
        var fileObject = new GameObject("Nested File");
        fileObject.transform.SetParent(child.transform, false);
        var file = fileObject.AddComponent(FileType);
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, leaf);
        fileObject.SetActive(false);

        Open(math);
        yield return WaitForNavigation();
        var mathScene = SceneManager.GetActiveScene();
        Assert.That(RenderSettings.skybox, Is.SameAs(desktopSkybox));
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
        Assert.That(mathScene, Is.Not.EqualTo(m_Desktop));
        Assert.That(documents.gameObject.scene, Is.EqualTo(mathScene));
        Assert.That(math.gameObject.activeInHierarchy, Is.False);
        Open(documents);
        yield return WaitForNavigation();
        var nestedScene = SceneManager.GetActiveScene();
        Assert.That(RenderSettings.skybox, Is.SameAs(desktopSkybox));
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math/Documents"));
        Assert.That(nestedScene, Is.Not.EqualTo(mathScene));
        Assert.That(leaf.gameObject.scene, Is.EqualTo(nestedScene));
        var fromSpawn = Vector3.ProjectOnPlane(leaf.transform.position - Camera.main.transform.position, Vector3.up);
        Assert.That(fromSpawn.z, Is.GreaterThan(2.9f));
        Assert.That(Vector3.Angle(Vector3.forward, fromSpawn), Is.LessThan(40f));
        Open(leaf);
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(nestedScene));
        Assert.That((bool)ControllerType.GetProperty("isOpen").GetValue(m_Controller), Is.True);
        Assert.That(m_Controller.transform.Find("Folder Desktop Canvas/Workspace")
            .GetComponentsInChildren(Type.GetType("FolderDesktopIcon, Assembly-CSharp", true)).Length, Is.EqualTo(1));
        DesktopTestAccess.Invoke(ControllerType, "Close", m_Controller);
        var pad = Find(PadType);
        var visual = pad.transform.Find("Exit Visual");
        Assert.That(visual, Is.Not.Null, "The exit pad should render its sculpted multi-part art.");
        Assert.That(visual.Find("Pad Base"), Is.Not.Null);
        var rim = visual.Find("Pad Rim").GetComponent<Renderer>().sharedMaterial.color;
        Assert.That(rim.g, Is.GreaterThan(rim.r));
        var sign = (RectTransform)visual.Find("Exit Label");
        Assert.That(sign.rect.height, Is.GreaterThan(sign.rect.width));
        Assert.That(Vector3.Dot(sign.up, Vector3.up), Is.GreaterThan(0.999f));
        Assert.That(sign.position.y - pad.transform.position.y, Is.GreaterThan(1f));
        Assert.That(sign.Find("Running Exit").GetComponent<Graphic>().raycastTarget, Is.False);
        var lettering = sign.GetComponentInChildren<Text>();
        Assert.That(lettering.text, Is.EqualTo("EXIT"));
        Assert.That(lettering.cachedTextGenerator.characterCountVisible, Is.GreaterThanOrEqualTo(4),
            "The lamp must render its lettering, not truncate the line.");
        Assert.That(sign.GetComponent<Button>().targetGraphic.raycastTarget, Is.True);
        Assert.That(visual.Find("Pad Halo"), Is.Not.Null);
        Assert.That(visual.GetComponentsInChildren<Collider>(true), Is.Empty, "Visual layers must not add extra colliders.");
        Assert.That(pad.transform.localScale.y, Is.LessThan(pad.transform.localScale.x * 0.1f));
        foreach (var interactor in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            interactor.enabled = false;
        var rayObject = new GameObject("Left Exit Ray");
        rayObject.transform.SetParent(m_Origin.transform, true);
        rayObject.transform.SetPositionAndRotation(pad.transform.position + Vector3.up * 2f,
            Quaternion.LookRotation(Vector3.down, Vector3.forward));
        var ray = rayObject.AddComponent<XRRayInteractor>();
        ray.handedness = InteractorHandedness.Left;
        ray.maxRaycastDistance = 5f;
        Physics.SyncTransforms();
        yield return null;
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        var action = (InputAction)ControllerType.GetField("m_LeftOpenAction",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(m_Controller);
        action.Disable();
        action.ApplyBindingOverride("<Keyboard>/space");
        action.Enable();
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.Space));
        InputSystem.Update();
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math/Documents"), "Trigger-clicking the pad must not exit.");
        yield return new WaitForSecondsRealtime(0.8f);
        var head = Camera.main.transform;
        m_Origin.transform.position += new Vector3(pad.transform.position.x - head.position.x, 0f,
            pad.transform.position.z - head.position.z);
        Physics.SyncTransforms();
        yield return null;
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math/Documents"));
        Pick(2, "Desktop/Schoolwork/Math");
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(mathScene));
        Assert.That(RenderSettings.skybox, Is.SameAs(desktopSkybox));
        Assert.That(child.activeInHierarchy, Is.False);
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
        InputSystem.Update();
        Object.Destroy(rayObject);
        Open(documents);
        yield return WaitForNavigation();
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(nestedScene), "Reentry reuses the same room, not duplicate files.");
        Assert.That(RenderSettings.skybox, Is.SameAs(desktopSkybox));
        Assert.That(((System.Collections.ICollection)FolderType.GetProperty("storedFiles").GetValue(leaf)).Count, Is.EqualTo(1));
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork"));
        Assert.That(RenderSettings.skybox, Is.SameAs(desktopSkybox), "Exiting must not change the main scene skybox.");
        Assert.That(math.gameObject.activeInHierarchy, Is.True);
    }

    [UnityTest]
    public IEnumerator CachedFolderUsesUpdatedDesktopSkyboxIncludingNoSkybox()
    {
        var folder = Find(FolderType, "Schoolwork");
        Open(folder);
        yield return WaitForNavigation();
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        RenderSettings.skybox = null;
        Open(folder);
        yield return WaitForNavigation();
        Assert.That(RenderSettings.skybox, Is.Null, "Reused rooms must follow the main scene rather than retain an old skybox.");
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        Assert.That(RenderSettings.skybox, Is.Null);
    }

    [UnityTest]
    public IEnumerator SimulatorWalkingOntoPlateOpensMenuWithoutMovingRig()
    {
        yield return DesktopTestAccess.EnableSimulator();
        var desktopHead = m_Origin.Camera.transform.position;
        Open(Find(FolderType, "Schoolwork"));
        yield return WaitForNavigation();
        var pad = Find(PadType);
        var head = m_Origin.Camera.transform;
        m_Origin.MoveCameraToWorldLocation(new Vector3(pad.transform.position.x + 1.2f,
            head.position.y, pad.transform.position.z));
        yield return new WaitForSecondsRealtime(1.1f);
        var rigStart = m_Origin.transform.position;
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.A));
        InputSystem.Update();
        var deadline = Time.unscaledTime + 4f;
        while (head.position.x > pad.transform.position.x + 0.1f && Time.unscaledTime < deadline)
            yield return null;
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
        InputSystem.Update();
        yield return null;
        Assert.That(Mathf.Abs(head.position.x - pad.transform.position.x), Is.LessThan(0.4f),
            "The simulator's walking input must actually reach the plate.");
        Assert.That(Vector3.Distance(rigStart, m_Origin.transform.position), Is.LessThan(0.1f));
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork"));
        Pick(0, "Desktop");
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop"));
        Assert.That(Vector3.ProjectOnPlane(head.position - desktopHead, Vector3.up).magnitude, Is.LessThan(0.1f),
            "The player, not just the XR Origin, must return to the saved desktop position.");
    }

    [UnityTest]
    public IEnumerator WalkingOntoPadRestoresDesktopPoseAndDoesNotBounce()
    {
        var position = m_Origin.transform.position;
        var rotation = m_Origin.transform.rotation;
        Open(Find(FolderType, "Schoolwork"));
        yield return WaitForNavigation();
        yield return new WaitForSecondsRealtime(0.85f);
        var pad = Find(PadType);
        var headHeight = m_Origin.Camera.transform.position.y - m_Origin.transform.position.y;
        m_Origin.MoveCameraToWorldLocation(new Vector3(pad.transform.position.x, headHeight, pad.transform.position.z));
        var deadline = Time.unscaledTime + 3f;
        while (m_Navigator.transform.Find("Return Destinations") == null && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork"));
        Pick(0, "Desktop");
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop"),
            $"Head relative to exit pad: {pad.transform.InverseTransformPoint(m_Origin.Camera.transform.position)}");
        Assert.That(Vector3.Distance(m_Origin.transform.position, position), Is.LessThan(0.02f));
        Assert.That(Quaternion.Angle(m_Origin.transform.rotation, rotation), Is.LessThan(0.1f));
        yield return new WaitForSecondsRealtime(1f);
        Assert.That(Path, Is.EqualTo("Desktop"));
    }

    [UnityTest]
    public IEnumerator ExitPadWindowSpawnsInGazeDirectionAtEyeLevelWhenLookingDown()
    {
        Open(Find(FolderType, "Schoolwork"));
        yield return WaitForNavigation();
        yield return new WaitForSecondsRealtime(0.85f);
        var pad = Find(PadType);
        var head = m_Origin.Camera.transform;
        var headHeight = head.position.y - m_Origin.transform.position.y;
        // Simulate a player looking sharply downward at the exit pad while facing northeast.
        head.rotation = Quaternion.Euler(75f, 40f, 0f);
        m_Origin.MoveCameraToWorldLocation(new Vector3(pad.transform.position.x, headHeight, pad.transform.position.z));
        var deadline = Time.unscaledTime + 3f;
        Transform picker = null;
        while (picker == null && Time.unscaledTime < deadline)
        {
            picker = m_Navigator.transform.Find("Return Destinations");
            yield return null;
        }
        Assert.That(picker, Is.Not.Null);
        var expectedForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        var toWindow = picker.position - head.position;
        var flatToWindow = Vector3.ProjectOnPlane(toWindow, Vector3.up);
        Assert.That(Mathf.Abs(picker.position.y - head.position.y), Is.LessThan(0.15f),
            "Return window must stay near eye level instead of spawning under the player.");
        Assert.That(flatToWindow.magnitude, Is.EqualTo(1.15f).Within(0.05f));
        Assert.That(Vector3.Dot(flatToWindow.normalized, expectedForward), Is.GreaterThan(0.99f),
            "Return window must spawn in the horizontal direction the player is looking.");
    }

    [UnityTest]
    public IEnumerator TriggerClickingExitPadOpensReturnWindowAndGazeFollowRecentersIt()
    {
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        Open(Find(FolderType, "Math"));
        yield return WaitForNavigation();
        var pad = Find(PadType);
        var ground = pad.transform.parent.Find("Folder Ground").GetComponent<Renderer>().bounds;
        foreach (var interactor in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            interactor.enabled = false;
        var rayObject = new GameObject("Left Pad Trigger Ray");
        rayObject.transform.SetParent(m_Origin.transform, true);
        rayObject.transform.SetPositionAndRotation(pad.transform.position + Vector3.up * 2f,
            Quaternion.LookRotation(Vector3.down, Vector3.forward));
        var ray = rayObject.AddComponent<XRRayInteractor>();
        ray.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        ray.handedness = InteractorHandedness.Left;
        ray.maxRaycastDistance = 5f;
        Physics.SyncTransforms();
        yield return null;
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        var action = (InputAction)ControllerType.GetField("m_LeftOpenAction",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(m_Controller);
        action.Disable();
        action.ApplyBindingOverride("<Keyboard>/space");
        action.Enable();
        try
        {
            InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.Space));
            InputSystem.Update();
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
            InputSystem.Update();

            var picker = m_Navigator.transform.Find("Return Destinations");
            Assert.That(picker, Is.Not.Null, "Trigger-clicking the exit pad should open the Return Destinations menu.");
            Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"), "Opening the menu must not immediately exit.");
            Assert.That(picker.Find("Return 0/Badge/Badge Label").GetComponent<Text>().text, Is.EqualTo("HOME"));
            Assert.That(picker.Find("Return 1/Badge/Badge Label").GetComponent<Text>().text, Is.EqualTo("PARENT"));
            Assert.That(picker.position.x, Is.InRange(ground.min.x + 0.6f, ground.max.x - 0.6f));
            Assert.That(picker.position.z, Is.InRange(ground.min.z + 0.6f, ground.max.z - 0.6f));

            // Turn the player 120 degrees away via XR Origin (like the right thumbstick); the window should glide back into view.
            var head = m_Origin.Camera.transform;
            m_Origin.RotateAroundCameraUsingOriginUp(120f);
            Physics.SyncTransforms();
            var deadline = Time.unscaledTime + 1.8f;
            var expectedForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            var dot = -1f;
            while (Time.unscaledTime < deadline)
            {
                expectedForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                var flat = Vector3.ProjectOnPlane(picker.position - head.position, Vector3.up);
                dot = flat.sqrMagnitude > 0.001f ? Vector3.Dot(flat.normalized, expectedForward) : -1f;
                if (dot > 0.92f)
                    break;
                yield return null;
            }
            Assert.That(dot, Is.GreaterThan(0.92f),
                "Turning away near the pad should gently re-center the Return Destinations window in front of the player.");
            Assert.That(picker.position.x, Is.InRange(ground.min.x + 0.6f, ground.max.x - 0.6f));
            Assert.That(picker.position.z, Is.InRange(ground.min.z + 0.6f, ground.max.z - 0.6f));

            Pick(0, "Desktop");
            yield return WaitForNavigation();
            Assert.That(Path, Is.EqualTo("Desktop"));
        }
        finally
        {
            Object.Destroy(rayObject);
        }
    }

    [UnityTest]
    public IEnumerator HeldFileCanReturnToDesktopWithoutStaleFolderParent()
    {
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        var math = Find(FolderType, "Math");
        Open(math);
        yield return WaitForNavigation();
        var file = Find(FileType, "Pre-Cal Notes.docx");
        var handObject = new GameObject("Return Test Hand");
        handObject.transform.SetParent(m_Origin.transform, true);
        handObject.transform.position = file.transform.position;
        handObject.AddComponent<SphereCollider>().isTrigger = true;
        handObject.AddComponent<Rigidbody>().isKinematic = true;
        var hand = handObject.AddComponent<XRDirectInteractor>();
        var manager = Object.FindFirstObjectByType<XRInteractionManager>();
        hand.interactionManager = manager;
        var grab = file.GetComponent<XRGrabInteractable>();
        manager.SelectEnter((IXRSelectInteractor)hand, grab);
        var relative = m_Origin.transform.InverseTransformPoint(file.transform.position);
        yield return ((IEnumerator)DesktopTestAccess.Invoke(NavigatorType, "ReturnToDesktop", m_Navigator));
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop"));
        Assert.That(grab.isSelected, Is.True);
        Assert.That(file.gameObject.scene, Is.EqualTo(m_Desktop));
        Assert.That(Vector3.Distance(m_Origin.transform.InverseTransformPoint(file.transform.position), relative), Is.LessThan(0.1f));
        manager.CancelInteractableSelection((IXRSelectInteractable)grab);
        Object.Destroy(handObject);
        yield return null;
        Assert.That(file.gameObject.activeInHierarchy, Is.True);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.Null);
        Assert.That(grab.retainTransformParent, Is.False);
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        Open(math);
        yield return WaitForNavigation();
        Assert.That(file.gameObject.activeInHierarchy, Is.False, "A file left on Desktop must not stay visible inside Math.");
        yield return ((IEnumerator)DesktopTestAccess.Invoke(NavigatorType, "ReturnToDesktop", m_Navigator));
        yield return WaitForNavigation();
        Assert.That(file.gameObject.activeInHierarchy, Is.True);
    }

    [UnityTest]
    public IEnumerator EnterWaitsForStorageInsteadOfInterruptingIt()
    {
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        var destination = (Component)FileType.GetProperty("correctFolder").GetValue(file);
        var point = (Vector3)FolderType.GetProperty("suctionPoint").GetValue(destination);
        file.transform.position = point + Vector3.back * 0.5f + Vector3.up * 0.2f;
        Physics.SyncTransforms();
        Assert.That((bool)DesktopTestAccess.Invoke(FolderType, "TryStoreNearest", null, file), Is.True);
        Open(Find(FolderType, "Math"));
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork"));
        Assert.That((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator), Is.True);
        yield return WaitForNavigation();
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
        Assert.That((bool)FileType.GetProperty("isStored").GetValue(file), Is.True);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.EqualTo(destination));
    }

    string Path => (string)NavigatorType.GetProperty("currentPath").GetValue(m_Navigator);

    [UnityTest]
    public IEnumerator ComputerIconsKeepTheirColoursWithoutRoomLight()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return null;
        m_Controller = Find(ControllerType);
        m_Navigator = m_Controller.GetComponent(NavigatorType);
        Open(Find(FolderType, "This Computer"));
        yield return WaitForNavigation();
        var drive = Find(FolderType, "C:");
        var light = Object.FindFirstObjectByType<Light>();
        Assert.That(light, Is.Not.Null);
        var camera = new GameObject("Icon colour test").AddComponent<Camera>();
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.orthographic = true;
        camera.nearClipPlane = 0.02f;
        camera.farClipPlane = 6f;
        camera.cullingMask = 1 << 30;
        camera.allowHDR = false;
        var target = RenderTexture.GetTemporary(192, 192, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var image = new Texture2D(192, 192, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        var previous = RenderTexture.active;
        var intensity = light.intensity;
        try
        {
            for (var depth = 0; depth < 2; depth++)
            {
                if (depth == 1)
                {
                    Open(drive);
                    yield return WaitForNavigation();
                }
                var icon = depth == 0 ? drive : Find(FolderType, "Program Files");
                var faces = icon.transform.Find("Folder Visual").GetComponentsInChildren<MeshRenderer>();
                var bounds = faces[0].bounds;
                foreach (var face in faces)
                {
                    bounds.Encapsulate(face.bounds);
                    face.gameObject.layer = 30;
                }
                camera.orthographicSize = bounds.extents.magnitude * 0.9f;
                for (var side = 0; side < 2; side++)
                {
                    var view = Quaternion.AngleAxis(side * 40f, Vector3.up) *
                        Vector3.ProjectOnPlane(Camera.main.transform.position - bounds.center, Vector3.up).normalized;
                    camera.transform.position = bounds.center + view * 2.5f + Vector3.up * 0.6f;
                    camera.transform.LookAt(bounds.center);
                    light.intensity = intensity;
                    var lit = Capture();
                    light.intensity = 0f;
                    var dark = Capture();
                    var visible = 0;
                    var blue = 0;
                    var green = 0;
                    var changed = 0;
                    for (var i = 0; i < dark.Length; i++)
                    {
                        var p = dark[i];
                        if (Mathf.Max(p.r, p.g, p.b) > 92) visible++;
                        if (p.b > 130 && p.b > p.r + 45 && p.g > p.r + 30) blue++;
                        if (p.g > 155 && p.g > p.b + 45 && p.g > p.r + 45) green++;
                        if (Mathf.Abs(lit[i].r - p.r) + Mathf.Abs(lit[i].g - p.g) + Mathf.Abs(lit[i].b - p.b) > 9) changed++;
                    }
                    Assert.That(visible, Is.GreaterThan(900), icon.name + " must remain visible without direct light.");
                    Assert.That(changed, Is.LessThan(100), "Changing room light should not change the icon.");
                    if (depth == 0)
                    {
                        Assert.That(blue, Is.GreaterThan(100), "Blue tiles should not be nearly black.");
                        Assert.That(green, Is.GreaterThan(10), "The green indicator must remain legible.");
                    }
                }
                foreach (var face in faces) face.gameObject.layer = 0;
                light.intensity = intensity;
            }
        }
        finally
        {
            light.intensity = intensity;
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
            Object.Destroy(camera.gameObject);
        }

        Color32[] Capture()
        {
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 192, 192), 0, 0);
            image.Apply();
            return image.GetPixels32();
        }
    }

    [UnityTest]
    public IEnumerator LeftSimulatorTriggerCanPickReturnPathOrOpenWechatOutsidePicker()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return DesktopTestAccess.EnableSimulator();
        m_Controller = Find(ControllerType);
        m_Navigator = m_Controller.GetComponent(NavigatorType);
        m_Origin = Object.FindFirstObjectByType<XROrigin>();
        foreach (var name in new[] { "This Computer", "C:", "Program Files" })
        {
            Open(Find(FolderType, name));
            yield return WaitForNavigation();
        }
        var wechat = Find(FolderType, "Wechat");
        var hand = Array.Find(Object.FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None),
            h => h.handedness == InteractorHandedness.Left);
        Assert.That(hand, Is.Not.Null);
        var ray = ((IXRRayProvider)hand).GetOrCreateRayOrigin();
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        IEnumerator Trigger()
        {
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            InputSystem.Update();
            yield return null;
            yield return null;
            yield return WaitForNavigation();
        }
        try
        {
            InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.LeftShift));
            InputSystem.Update();
            yield return null;
            yield return null;
            yield return StepOnPad();
            var row = (RectTransform)m_Navigator.transform.Find("Return Destinations/Return 2");
            Assert.That(row, Is.Not.Null);
            for (var i = 0; i < 4; i++)
            {
                m_Origin.transform.position += row.TransformPoint(row.rect.center) - (ray.position + ray.forward * 0.9f);
                Physics.SyncTransforms();
                yield return null;
            }
            Assert.That(hand.TryGetCurrentUIRaycastResult(out var hit) &&
                hit.gameObject.GetComponentInParent<Button>() == row.GetComponent<Button>(), Is.True,
                "The simulated left ray must point at the C: destination.");
            yield return Trigger();
            Assert.That(Path, Is.EqualTo("This Computer/C:"), "The trigger should select the destination in the return menu.");
            Open(Find(FolderType, "Program Files"));
            yield return WaitForNavigation();
            yield return StepOnPad();
            Assert.That(m_Navigator.transform.Find("Return Destinations"), Is.Not.Null);
            m_Origin.transform.position += wechat.GetComponent<BoxCollider>().bounds.center - (ray.position + ray.forward * 2f);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            var target = DesktopTestAccess.Invoke(ControllerType, "FindPointedFolder", null, hand, (IXRRayProvider)hand);
            Assert.That(target, Is.SameAs(wechat), "The left controller must actually be aiming at Wechat.");
            var border = wechat.transform.Find("Interaction Border");
            Assert.That(border != null && border.GetComponent<Canvas>().enabled, Is.True, "Wechat must visibly highlight.");
            yield return Trigger();
            Assert.That(Path, Is.EqualTo("This Computer/C:/Program Files/Wechat"));
            var leaf = Find(FolderType, "userdata");
            Assert.That(leaf.gameObject.activeInHierarchy, Is.True);
            Assert.That(leaf.transform.parent.Find("Folder Ground/Boundary West/Wall Status Canvas/Current Path")
                .GetComponent<Text>().text, Is.EqualTo("THIS COMPUTER  /  C:  /  PROGRAM FILES  /  WECHAT"));
        }
        finally { InputSystem.RemoveDevice(mouse); }
    }

    [UnityTest]
    public IEnumerator LevelTwoDrivePathCanBeBrowsedAndRevisited()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return null;
        m_Controller = Find(ControllerType);
        m_Navigator = m_Controller.GetComponent(NavigatorType);
        m_Origin = Object.FindFirstObjectByType<XROrigin>();
        var computer = Find(FolderType, "This Computer");
        var drive = Find(FolderType, "C:");
        var programs = drive.transform.Find("3D Contents/Program Files").GetComponent(FolderType);
        var sky = RenderSettings.skybox;
        for (var visit = 0; visit < 2; visit++)
        {
            Assert.That(Path, Is.EqualTo("Desktop"));
            Assert.That(drive.gameObject.activeInHierarchy || programs.gameObject.activeInHierarchy, Is.False);
            Open(computer);
            yield return WaitForNavigation();
            Assert.That(Path, Is.EqualTo("This Computer"));
            Assert.That(drive.gameObject.activeInHierarchy, Is.True);
            Assert.That(programs.gameObject.activeInHierarchy, Is.False);
            var head = m_Origin.Camera.transform;
            foreach (var side in new[] { Vector3.back, Vector3.left })
            {
                m_Origin.MoveCameraToWorldLocation(drive.transform.position + side * 2f + Vector3.up);
                yield return null;
                yield return null;
                var direction = Vector3.ProjectOnPlane(head.position - drive.transform.position, Vector3.up).normalized;
                Assert.That(Vector3.Dot(-drive.transform.forward, direction), Is.GreaterThan(0.999f));
                Assert.That(Vector3.Dot(drive.transform.up, Vector3.up), Is.GreaterThan(0.999f));
            }
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(head.position, drive.transform.position - head.position, out var hit, 3f), Is.True);
            Assert.That(hit.collider.GetComponentInParent(FolderType), Is.SameAs(drive), "The drive must be ray-targetable.");
            Open(drive);
            yield return WaitForNavigation();
            Assert.That(Path, Is.EqualTo("This Computer/C:"));
            Assert.That(RenderSettings.skybox, Is.SameAs(sky));
            Assert.That(programs.gameObject.activeInHierarchy, Is.True);
            Assert.That((System.Collections.IEnumerable)FolderType.GetProperty("storedFiles").GetValue(programs), Is.Empty);
            Open(programs);
            yield return WaitForNavigation();
            Assert.That(Path, Is.EqualTo("This Computer/C:/Program Files"));
            Assert.That(Find(FolderType, "Wechat").gameObject.activeInHierarchy, Is.True);
            yield return StepOnPad();
            var menu = m_Navigator.transform.Find("Return Destinations");
            Assert.That(menu.Find("Return 1/Path").GetComponent<Text>().text, Is.EqualTo("This Computer"));
            Assert.That(menu.Find("Return 2/Path").GetComponent<Text>().text, Is.EqualTo("This Computer/C:"));
            Assert.That(menu.Find("Return 3"), Is.Null);
            Pick(0, "Desktop");
            yield return WaitForNavigation();
        }
    }

    IEnumerator StepOnPad()
    {
        var pad = (Component)Object.FindFirstObjectByType(PadType);
        yield return new WaitForSecondsRealtime(0.85f);
        var headHeight = m_Origin.Camera.transform.position.y - m_Origin.transform.position.y;
        m_Origin.MoveCameraToWorldLocation(new Vector3(pad.transform.position.x, headHeight, pad.transform.position.z));
        var deadline = Time.unscaledTime + 3f;
        while (m_Navigator.transform.Find("Return Destinations") == null && Time.unscaledTime < deadline) yield return null;
    }

    [UnityTest]
    public IEnumerator UserDesktopShortcutReturnsToTheSamePlayableDesktop()
    {
        var screenshot = Find(FileType, "Screenshot 2026-12-1 221603.png");
        foreach (var name in new[] { "This Computer", "C:", "User", "Desktop" })
        {
            Open(Find(FolderType, name));
            yield return null;
            yield return WaitForNavigation();
        }
        Assert.That(Path, Is.EqualTo("Desktop"));
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(m_Desktop));
        Assert.That(screenshot.gameObject.activeInHierarchy, Is.True);
        Assert.That(ControllerType.GetProperty("isOpen").GetValue(m_Controller), Is.False);
    }

    void Pick(int depth, string path)
    {
        var row = m_Navigator.transform.Find("Return Destinations/Return " + depth);
        Assert.That(row, Is.Not.Null);
        Assert.That(row.Find("Path").GetComponent<Text>().text, Is.EqualTo(path));
        row.GetComponent<Button>().onClick.Invoke();
    }

    [UnityTest]
    public IEnumerator ParentOrdersRequirePhysicalTracesOnDesktopAtExactPaths()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return null;
        m_Controller = Find(ControllerType);
        m_Navigator = m_Controller.GetComponent(NavigatorType);
        m_Origin = Object.FindFirstObjectByType<XROrigin>();
        var hud = Find(Type.GetType("DesktopGameHud, Assembly-CSharp", true));
        var bin = Find(Type.GetType("RecycleBin, Assembly-CSharp", true));
        var caption = Camera.main.transform.Find("Dialogue Subtitles Canvas").gameObject;
        m_Origin.transform.RotateAround(Camera.main.transform.position, Vector3.up, 30f);
        yield return new WaitForSecondsRealtime(2.3f);
        Assert.That(caption.activeSelf, Is.False, "Time and rotation alone must not start Mom's order.");
        var startPosition = Camera.main.transform.position;
        var pressedAt = Time.unscaledTime;
        m_Origin.MoveCameraToWorldLocation(startPosition + Vector3.forward * 0.25f);
        yield return null;
        Assert.That(Vector3.Distance(Camera.main.transform.position, startPosition), Is.GreaterThanOrEqualTo(0.2f));
        while (Time.unscaledTime - pressedAt < 1.9f)
        {
            Assert.That(caption.activeSelf, Is.False, "The subtitle must not appear early.");
            yield return null;
        }
        var stoppedAt = Time.unscaledTime;
        while (!caption.activeSelf && Time.unscaledTime - stoppedAt < 2f) yield return null;

        var entries = (System.Collections.IList)hud.GetType().GetProperty("objectiveEntries").GetValue(hud);
        var rayObject = new GameObject("Left snooping ray");
        rayObject.transform.SetParent(m_Origin.transform, false);
        var ray = rayObject.AddComponent<XRRayInteractor>();
        ray.interactionManager = Object.FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>();
        ray.handedness = InteractorHandedness.Left;

        // Order 0: Mom asks to restore Screenshot 2026-12-1 221603.png from Trash Bin onto Desktop.
        Assert.That(caption.activeSelf, Is.True);
        Assert.That(caption.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(caption.GetComponentsInChildren<Text>().Length, Is.EqualTo(1), "No saved skip prompt may appear.");
        foreach (var button in caption.GetComponentsInChildren<Button>())
            Assert.That(button.isActiveAndEnabled, Is.False);
        Assert.That(entries.Count, Is.EqualTo(0));
        yield return DesktopTestAccess.ElapseDialogue("Mom:", startsWith: true);
        var visor = (Component)hud.GetType().GetProperty("visor").GetValue(hud);
        Transform Target() => (Transform)visor.GetType().GetProperty("resolvedWaypointTarget").GetValue(visor);
        Assert.That(Target(), Is.SameAs(bin.transform));
        var wall = Find(Type.GetType("DesktopWallStatus, Assembly-CSharp", true)).transform.Find("Boundary West/Wall Status Canvas");
        var arrow = (RectTransform)wall.Find("Objectives/Stage Arrow 0");
        var travelY = arrow.anchoredPosition.y;

        // Decoy: restoring the other screenshot must NOT satisfy Order 0.
        DesktopTestAccess.Invoke(ControllerType, "OpenBin", m_Controller, bin, true);
        yield return null;
        Assert.That(wall.Find("Current Path").GetComponent<Text>().text, Is.EqualTo("DESKTOP  /  TRASH BIN"));
        Assert.That(arrow.anchoredPosition.y, Is.LessThan(travelY - 25f), "The wall should now point to Do:.");
        var targetShot = Find(FileType, "Screenshot 2026-12-1 221603.png");
        Assert.That(Target(), Is.Null, "The player must identify the right screenshot in the Trash Bin.");
        var decoyShot = Find(FileType, "Screenshot 2026-12-4 083435.png");
        Assert.That((bool)DesktopTestAccess.Invoke(ControllerType, "TryExtractFile", m_Controller,
            decoyShot, ray, bin.transform.position + Vector3.left * 1.4f + Vector3.up * 0.8f), Is.True);
        ray.EndManualInteraction();
        yield return null;
        Assert.That(entries[0].GetType().GetField("completed").GetValue(entries[0]), Is.False);
        DesktopTestAccess.Invoke(bin.GetType(), "Recycle", bin, decoyShot);

        // Correct target: restore Screenshot 2026-12-1 221603.png onto Desktop.
        DesktopTestAccess.Invoke(ControllerType, "OpenBin", m_Controller, bin, true);
        Assert.That((bool)DesktopTestAccess.Invoke(ControllerType, "TryExtractFile", m_Controller,
            targetShot, ray, bin.transform.position + Vector3.left * 1.5f + Vector3.up * 0.8f), Is.True);
        ray.EndManualInteraction();
        yield return null;
        yield return null;
        Assert.That(entries[0].GetType().GetField("completed").GetValue(entries[0]), Is.True);

        // Order 1: Dad asks to bring launcher.exe from Minecraft onto Desktop.
        yield return DesktopTestAccess.ElapseDialogue("Dad:", startsWith: true);
        foreach (var name in new[] { "This Computer", "D:", "Microsoft Games", "Minecraft" })
        {
            Open(Find(FolderType, name));
            yield return WaitForNavigation();
        }
        Assert.That(Path, Is.EqualTo("This Computer/D:/Microsoft Games/Minecraft"));
        var launcher = Find(FileType, "launcher.exe");
        yield return null;
        Assert.That(Target(), Is.Null, "Once in the right room the arrow must not pick out the loose file.");
        ray.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)
            launcher.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>());
        yield return null;
        Assert.That(Target(), Is.SameAs(Find(PadType).transform));
        yield return StepOnPad();
        Assert.That(hud.transform.Find("Action Waypoint").GetComponent<Canvas>().enabled, Is.False);
        Pick(0, "Desktop");
        yield return WaitForNavigation();
        yield return null;
        Assert.That(Target(), Is.Null, "Arriving on Desktop must not prompt the player to release the file.");
        ray.EndManualInteraction();
        yield return null;
        yield return null;
        Assert.That(entries[1].GetType().GetField("completed").GetValue(entries[1]), Is.True);

        // Order 2: Mom asks to bring Jason.txt from Wechat/.../November/25th onto Desktop.
        yield return DesktopTestAccess.ElapseDialogue("Mom:", startsWith: true);
        foreach (var name in new[] { "This Computer", "C:", "Program Files", "Wechat", "userdata", "chat-history", "November", "25th" })
        {
            Open(Find(FolderType, name));
            yield return WaitForNavigation();
        }
        Assert.That(Path, Is.EqualTo("This Computer/C:/Program Files/Wechat/userdata/chat-history/November/25th"));
        var jason = Find(FileType, "Jason.txt");
        yield return null;
        Assert.That(Target(), Is.Null, "The chat history window must not point out the requested file icon.");
        Assert.That((bool)DesktopTestAccess.Invoke(ControllerType, "TryExtractFile", m_Controller,
            jason, ray, Camera.main.transform.position + Camera.main.transform.forward * 1.2f), Is.True);
        yield return StepOnPad();
        Pick(0, "Desktop");
        yield return WaitForNavigation();
        ray.EndManualInteraction();
        yield return null;
        yield return null;
        Object.Destroy(rayObject);

        Assert.That(entries.Count, Is.EqualTo(3));
        for (int i = 0; i < 3; i++)
            Assert.That(entries[i].GetType().GetField("completed").GetValue(entries[i]), Is.True);
    }

    void Open(Component folder) => DesktopTestAccess.Invoke(ControllerType, "Open", m_Controller, folder, true);

    IEnumerator WaitForNavigation()
    {
        var deadline = Time.unscaledTime + 8f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator), Is.False);
    }

    static Component Find(Type type, string name = null)
    {
        foreach (var item in Object.FindObjectsByType(type, FindObjectsSortMode.None))
            if (name == null || item.name == name)
                return (Component)item;
        foreach (var item in Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (name == null || item.name == name)
                return (Component)item;
        Assert.Fail($"Missing {type.Name}: {name}");
        return null;
    }
}
