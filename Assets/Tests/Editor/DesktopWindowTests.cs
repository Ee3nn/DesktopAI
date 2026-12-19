using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

public sealed class DesktopWindowTests
{
    static readonly Type WindowType = Type.GetType("DesktopWindow, Assembly-CSharp", true);
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type ControllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    static readonly string[] RetiredPanels = {
        "Objectives HUD Canvas", "Tokens HUD Canvas", "Token Counter Canvas", "Current Folder Path"
    };
    Component m_Hud;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Hud = (Component)Object.FindFirstObjectByType(HudType);
        yield return DesktopTestAccess.EnterSchoolwork(m_Hud.GetComponent(Type.GetType("FolderSceneNavigator, Assembly-CSharp", true)));
    }

    [UnityTearDown]
    public IEnumerator TearDown() { yield return new ExitPlayMode(); }

    [UnityTest]
    public IEnumerator RemovedPanelsStayAbsentInBothScenesAndCannotBeReopenedWithYA()
    {
        foreach (var scene in new[] { "level one", "MainFunctions" })
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/" + scene + ".unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            m_Hud = (Component)Object.FindFirstObjectByType(HudType);
            Assert.That(m_Hud, Is.Not.Null);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Y, Key.A));
                InputSystem.Update();
                DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 128);
                DesktopTestAccess.Invoke(HudType, "SetObjectives", m_Hud, "Data only");
                yield return null;
                AssertNoRetiredPanels();
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }
    }

    [UnityTest]
    public IEnumerator SavedRetiredPanelsUnderCameraAndHudAreRemovedOnEnable()
    {
        ((Behaviour)m_Hud).enabled = false;
        foreach (var name in RetiredPanels)
        {
            var old = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            old.transform.SetParent(name == "Current Folder Path" ? m_Hud.transform : Camera.main.transform, false);
        }
        ((Behaviour)m_Hud).enabled = true;
        yield return null;
        AssertNoRetiredPanels();
    }

    [UnityTest]
    public IEnumerator RemainingWindowsMaximizeWithoutChangingFontOrWorldTextScale()
    {
        OpenWindows();
        yield return null;
        var windows = Object.FindObjectsByType(WindowType, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        Assert.That(windows.Length, Is.EqualTo(2), "Only message and folder windows should have controls.");
        foreach (Component window in windows)
        {
            var rect = (RectTransform)window.transform;
            var size = rect.sizeDelta;
            var scale = rect.lossyScale;
            var fonts = new Dictionary<Text, int>();
            foreach (var text in window.GetComponentsInChildren<Text>())
            {
                Assert.That(text.resizeTextForBestFit, Is.False, text.name);
                fonts.Add(text, text.fontSize);
            }
            Assert.That(window.GetComponent<TrackedDeviceGraphicRaycaster>(), Is.Not.Null);
            foreach (var button in window.GetComponentsInChildren<Button>())
            {
                Assert.That(((RectTransform)button.transform).rect.width, Is.GreaterThanOrEqualTo(64f));
                Assert.That(((RectTransform)button.transform).rect.height, Is.GreaterThanOrEqualTo(64f));
                Assert.That(button.colors.highlightedColor, Is.Not.EqualTo(button.colors.normalColor));
            }
            Click(rect, "Maximize");
            yield return null;
            Assert.That(rect.rect.width, Is.EqualTo(size.x * 1.5f).Within(0.1f));
            Assert.That(rect.rect.height, Is.EqualTo(size.y * 1.5f).Within(0.1f));
            Assert.That(Vector3.Distance(rect.lossyScale, scale), Is.LessThan(0.000001f));
            foreach (var pair in fonts)
                Assert.That(pair.Key.fontSize, Is.EqualTo(pair.Value), pair.Key.name);
            Click(rect, "Maximize");
            Assert.That(rect.sizeDelta, Is.EqualTo(size));
            Click(rect, "Minimize");
            yield return null;
            Assert.That(rect.gameObject.activeSelf, Is.False);
        }
    }

    [UnityTest]
    public IEnumerator AimingAtFolderContentsKeepsLeftStickMovementAndRightStickScrolling()
    {
        var leftController = InputSystem.AddDevice<XRSimulatedController>();
        var rightController = InputSystem.AddDevice<XRSimulatedController>();
        var head = Camera.main.transform.localPosition;
        void QueueSticks(Vector2 value)
        {
            var state = new XRSimulatedControllerState
            {
                isTracked = true,
                trackingState = (int)(UnityEngine.XR.InputTrackingState.Position | UnityEngine.XR.InputTrackingState.Rotation),
                deviceRotation = Quaternion.identity,
                devicePosition = head + new Vector3(-0.16f, -0.22f, 0.3f),
                primary2DAxis = value
            };
            InputSystem.QueueStateEvent(leftController, state);
            state.devicePosition.x += 0.32f;
            InputSystem.QueueStateEvent(rightController, state);
        }

        try
        {
            InputSystem.SetDeviceUsage(leftController, CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(rightController, CommonUsages.RightHand);
            QueueSticks(Vector2.zero);
            yield return null;
            yield return null;
            var rig = Camera.main.GetComponentInParent<XROrigin>();
            var move = rig.GetComponentInChildren<ContinuousMoveProvider>();
            var hands = rig.GetComponentsInChildren<NearFarInteractor>();
            var left = Array.Find(hands, hand => hand.handedness == InteractorHandedness.Left);
            var right = Array.Find(hands, hand => hand.handedness == InteractorHandedness.Right);
            Assert.That(left, Is.Not.Null);
            Assert.That(right, Is.Not.Null);
            OpenWindows();
            var scroll = m_Hud.GetComponentInChildren<ScrollRect>();
            bool Hovering(NearFarInteractor hand) => hand.TryGetCurrentUIRaycastResult(out var hit) &&
                hit.gameObject.GetComponentInParent<ScrollRect>() == scroll;
            var deadline = Time.unscaledTime + 2f;
            while ((!Hovering(left) || !Hovering(right)) && Time.unscaledTime < deadline)
            {
                var center = scroll.viewport.TransformPoint(scroll.viewport.rect.center);
                left.farInteractionCaster.castOrigin.LookAt(center);
                right.farInteractionCaster.castOrigin.LookAt(center);
                yield return null;
            }
            Assert.That(Hovering(left) && Hovering(right), Is.True, "Both rays must hit the scrollable workspace before moving.");

            // The EditMode runner switches back to editor input between frames. Record the actual game actions.
            var walk = move.leftHandMoveInput.inputActionReference.action;
            var leftScroll = left.uiScrollInput.inputActionReference.action;
            var rightScroll = right.uiScrollInput.inputActionReference.action;
            using var trace = new InputActionTrace();
            trace.SubscribeTo(walk);
            trace.SubscribeTo(leftScroll);
            trace.SubscribeTo(rightScroll);
            bool PressedDown(InputAction action) => trace.Any(e => e.action == action &&
                e.phase == InputActionPhase.Performed && e.ReadValue<Vector2>().y < 0f);

            scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, scroll.viewport.rect.height + 600f);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                scroll.verticalNormalizedPosition = 1f;
                var start = rig.Origin.transform.position;
                float DistanceWalked() => Vector3.ProjectOnPlane(rig.Origin.transform.position - start, Vector3.up).magnitude;
                trace.Clear();
                QueueSticks(Vector2.down);
                deadline = Time.unscaledTime + 2f;
                while ((DistanceWalked() < 0.02f || scroll.verticalNormalizedPosition >= 1f) && Time.unscaledTime < deadline)
                    yield return null;
                Assert.That(PressedDown(walk), Is.True, "The left stick must move the rig.");
                Assert.That(PressedDown(leftScroll), Is.False, "Walking must not scroll the window.");
                Assert.That(PressedDown(rightScroll), Is.True, "The right stick must still scroll.");
                Assert.That(DistanceWalked(), Is.GreaterThanOrEqualTo(0.02f));
                Assert.That(scroll.verticalNormalizedPosition, Is.LessThan(1f));
                Assert.That(Hovering(left) && Hovering(right), Is.True);

                QueueSticks(Vector2.zero);
                yield return null;
                yield return null;
                Assert.That(walk.enabled, Is.True,
                    "Releasing the stick while still hovering must not prevent the next move.");
            }
        }
        finally
        {
            InputSystem.RemoveDevice(leftController);
            InputSystem.RemoveDevice(rightController);
        }
    }

    [UnityTest]
    public IEnumerator ClickOpenedWindowsStayAtOpeningPositionAndFacePlayer()
    {
        OpenWindows();
        yield return null;
        yield return null;
        var positions = new Dictionary<Component, Vector3>();
        foreach (Component window in Object.FindObjectsByType(WindowType, FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            positions.Add(window, window.transform.position);
        Assert.That(positions.Count, Is.EqualTo(2));
        var camera = Camera.main;
        foreach (var window in positions.Keys)
        {
            Assert.That(window.transform.IsChildOf(camera.transform.root), Is.False);
            var bg = window.transform.Find("Desktop").GetComponent<Image>();
            Assert.That(bg.color.a, Is.Zero, window.name);
            Assert.That(bg.raycastTarget, Is.True, "The invisible surface must still catch controller input.");
            Assert.That(bg.GetComponentsInChildren<Graphic>(), Has.Length.EqualTo(1), window.name);
            foreach (var text in window.GetComponentsInChildren<Text>())
                Assert.That(text.color.r, Is.GreaterThan(0.9f), text.name);
        }
        camera.transform.root.SetPositionAndRotation(new Vector3(2f, 0f, 1f), Quaternion.Euler(0f, 65f, 0f));
        yield return null;
        yield return null;
        foreach (var pair in positions)
        {
            Assert.That(Vector3.Distance(pair.Key.transform.position, pair.Value), Is.LessThan(0.0001f));
            var direction = (pair.Key.transform.position - camera.transform.position).normalized;
            Assert.That(Vector3.Dot(pair.Key.transform.forward, direction), Is.GreaterThan(0.9999f));
            Click(pair.Key.transform, "Close");
        }
        yield return null;
        OpenWindows();
        yield return null;
        yield return null;
        foreach (var pair in positions)
        {
            Assert.That(pair.Key.gameObject.activeSelf, Is.True);
            Assert.That(Vector3.Distance(pair.Key.transform.position, pair.Value), Is.GreaterThan(0.1f));
        }
    }

    void OpenWindows()
    {
        Component folder = null;
        foreach (Component candidate in Object.FindObjectsByType(FolderType, FindObjectsSortMode.None))
            if (candidate.name == "English") folder = candidate;
        Assert.That(folder, Is.Not.Null);
        DesktopTestAccess.Invoke(ControllerType, "Open", m_Hud.GetComponent(ControllerType), folder, true);
        DesktopTestAccess.Invoke(HudType, "SetSubtitle", m_Hud, "Stationary message.");
    }

    static void AssertNoRetiredPanels()
    {
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Assert.That(RetiredPanels, Has.No.Member(canvas.name));
    }

    static void Click(Transform window, string name) =>
        ExecuteEvents.Execute(window.Find("Header/" + name).gameObject,
            new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
}
