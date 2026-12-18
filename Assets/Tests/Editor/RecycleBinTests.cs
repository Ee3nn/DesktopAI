using System;
using System.Collections;
using System.Reflection;
using Lattice;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

public sealed class RecycleBinTests
{
    static readonly Type BinType = Type.GetType("RecycleBin, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type ControllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    static readonly Type IconType = Type.GetType("FolderDesktopIcon, Assembly-CSharp", true);
    Component m_Bin;
    Component m_Controller;
    XRInteractionManager m_Manager;
    GameObject m_Root;
    Keyboard m_Keyboard;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Bin = (Component)Object.FindFirstObjectByType(BinType);
        m_Controller = (Component)Object.FindFirstObjectByType(ControllerType);
        Assert.That(m_Bin, Is.Not.Null);
        Assert.That(m_Controller, Is.Not.Null);
        m_Root = new GameObject("Recycle tests");
        m_Manager = Object.FindFirstObjectByType<XRInteractionManager>();
        if (m_Manager == null)
            m_Manager = m_Root.AddComponent<XRInteractionManager>();
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (m_Keyboard != null && m_Keyboard.added)
            InputSystem.RemoveDevice(m_Keyboard);
        Object.Destroy(m_Root);
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator TriggerClickOpensTrashWindowAndDraggingOutRestoresFile()
    {
        var file = File("Notes");
        var folder = (Component)Object.FindFirstObjectByType(FolderType);
        FileType.GetField("m_CorrectFolder", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(file.component, folder);
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file.component, folder);
        var scale = file.transform.lossyScale;
        var body = file.GetComponent<Rigidbody>();
        body.linearVelocity = Vector3.one * 2f;
        body.angularVelocity = Vector3.up;
        var extra = new GameObject("Disabled collider");
        extra.transform.SetParent(file.transform, false);
        extra.AddComponent<BoxCollider>().enabled = false;
        var count = ((System.Collections.ICollection)FolderType.GetProperty("storedFiles").GetValue(folder)).Count;
        Assert.That(Recycle(file), Is.True);
        Assert.That(Recycle(file), Is.False);
        yield return WaitForIntake(file);
        Assert.That((bool)FileType.GetProperty("isRecycled").GetValue(file.component), Is.True);
        Assert.That((bool)FileType.GetProperty("isStored").GetValue(file.component), Is.False);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file.component), Is.Null);
        Assert.That(FileType.GetProperty("correctFolder").GetValue(file.component), Is.SameAs(folder));
        Assert.That(((System.Collections.ICollection)FolderType.GetProperty("storedFiles").GetValue(folder)).Count,
            Is.EqualTo(count - 1));
        Assert.That(Count, Is.EqualTo(1));
        Assert.That(file.transform.parent, Is.SameAs(m_Bin.transform));
        Assert.That(m_Bin.transform.Find("Recycle Bin Controls"), Is.Null,
            "The old Undo button panel must be replaced by the floating window.");
        Assert.That(m_Bin.transform.Find("Projected Label/Label Card/Name").GetComponent<Text>().text,
            Does.Contain("Trash Bin"));

        // Point a controller ray at the Trash Bin and press Trigger to open its floating window.
        foreach (var interactor in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            interactor.enabled = false;
        var rayObj = new GameObject("Left Bin Ray");
        rayObj.transform.SetParent(m_Root.transform, false);
        var binCenter = m_Bin.transform.position + Vector3.up * 0.4f;
        rayObj.transform.SetPositionAndRotation(binCenter + Vector3.back * 1.5f, Quaternion.LookRotation(Vector3.forward, Vector3.up));
        var ray = rayObj.AddComponent<XRRayInteractor>();
        ray.interactionManager = m_Manager;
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
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
        InputSystem.Update();
        yield return null;

        Assert.That(ControllerType.GetProperty("openBin").GetValue(m_Controller), Is.SameAs(m_Bin));
        var window = m_Controller.transform.Find("Folder Desktop Canvas");
        Assert.That(window.GetComponent<Canvas>().enabled, Is.True);
        Assert.That(window.Find("Header/Title").GetComponent<Text>().text, Is.EqualTo("Trash Bin"));
        Assert.That(window.Find("Workspace").GetComponentsInChildren(IconType).Length, Is.EqualTo(1));

        // Dragging the file out of the floating Trash Bin window restores it into the player's hand.
        var restorePos = m_Bin.transform.position + Vector3.left * 1.4f + Vector3.up * 0.8f;
        Assert.That((bool)DesktopTestAccess.Invoke(ControllerType, "TryExtractFile", m_Controller, file.component, ray, restorePos), Is.True);
        Assert.That(file.isGrabbed, Is.True);
        ray.EndManualInteraction();
        yield return null;

        Assert.That(Count, Is.Zero);
        Assert.That(window.Find("Workspace").GetComponentsInChildren(IconType).Length, Is.Zero);
        Assert.That(file.gameObject.activeSelf, Is.True);
        Assert.That((bool)FileType.GetProperty("isRecycled").GetValue(file.component), Is.False);
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(file.GetComponent<XRGrabInteractable>().enabled, Is.True);
        Assert.That(file.GetComponent<Collider>().enabled, Is.True);
        Assert.That(extra.GetComponent<Collider>().enabled, Is.False);
        Assert.That(body.isKinematic, Is.False);
        Assert.That(body.useGravity, Is.False);
        Assert.That(Vector3.Distance(file.transform.lossyScale, scale), Is.LessThan(0.001f));
        Assert.That((bool)DesktopTestAccess.Invoke(BinType, "ContainsDropPoint", m_Bin, file.transform.position), Is.False);
        Assert.That(FileType.GetProperty("correctFolder").GetValue(file.component), Is.SameAs(folder));
        Assert.That(Recycle(file), Is.False, "Restoring provides a suction/recycling grace period.");
    }

    [UnityTest]
    public IEnumerator HeldOutsideCanceledAndDisabledDropsAreNotRecycled()
    {
        var file = File("Held");
        var handObject = new GameObject("Hand");
        handObject.transform.SetParent(m_Root.transform);
        handObject.transform.position = file.transform.position;
        handObject.AddComponent<SphereCollider>().isTrigger = true;
        handObject.AddComponent<Rigidbody>().isKinematic = true;
        var hand = handObject.AddComponent<XRDirectInteractor>();
        hand.interactionManager = m_Manager;
        var grab = file.GetComponent<XRGrabInteractable>();
        m_Manager.SelectEnter((IXRSelectInteractor)hand, grab);
        Assert.That(file.isGrabbed, Is.True);
        DesktopTestAccess.Invoke(FileType, "FixedUpdate", file.component);
        var modifier = file.GetComponent<LatticeModifier>();
        Assert.That(modifier.enabled, Is.True);
        Assert.That(modifier.Lattices[0].Lattice.transform.parent, Is.SameAs(m_Bin.transform));
        Assert.That(file.isGrabbed && !file.isBeingStored, Is.True);
        Assert.That(Recycle(file), Is.False, "A held file must never disappear.");
        m_Manager.SelectExit((IXRSelectInteractor)hand, grab);
        Assert.That(file.isBeingStored && file.gameObject.activeSelf, Is.True);
        Assert.That(file.GetComponent<Collider>().enabled, Is.False);
        yield return WaitForIntake(file);
        Assert.That(modifier.enabled, Is.False);
        Assert.That(RestoreViaWindow(file), Is.True);

        var outside = File("Outside");
        foreach (var point in new[] { new Vector3(0.5f, 0.9f, 0f), new Vector3(0f, 1.45f, -0.4f),
            Vector3.up * 0.73f, Vector3.down * 0.1f, Vector3.up * 2.5f })
        {
            outside.transform.position = m_Bin.transform.TransformPoint(point);
            Assert.That(Recycle(outside), Is.False, point.ToString());
            Assert.That(outside.GetComponent<LatticeModifier>(), Is.Null);
        }
        outside.transform.position = m_Bin.transform.TransformPoint(new Vector3(0f, 0.9f, 0f));
        DesktopTestAccess.Invoke(FileType, "OnSelectExited", outside.component, new SelectExitEventArgs { isCanceled = true });
        Assert.That(outside.gameObject.activeSelf, Is.True);
        m_Bin.gameObject.SetActive(false);
        Assert.That(Recycle(outside), Is.False);
        m_Bin.gameObject.SetActive(true);
        Assert.That(Recycle(outside), Is.True);
        yield return null;
    }

    [UnityTest]
    public IEnumerator OverheadIntakeCentersAndDeformsTheFileButCannotRecaptureARestoredFile()
    {
        var file = File("Overhead");
        var start = new Vector3(0.21f, 1.6f, -0.16f);
        file.transform.position = m_Bin.transform.TransformPoint(start);
        var scale = file.transform.lossyScale;
        Assert.That(Recycle(file), Is.True);
        Assert.That(Count, Is.EqualTo(1));
        Assert.That(file.GetComponent<Rigidbody>().isKinematic, Is.True);
        yield return new WaitForSecondsRealtime(0.18f);
        Assert.That(file.transform.localPosition.y, Is.LessThan(start.y));
        Assert.That(Mathf.Abs(file.transform.localPosition.x), Is.LessThan(start.x));
        Assert.That(file.transform.lossyScale.x, Is.LessThan(scale.x));
        Assert.That(file.GetComponent<LatticeModifier>().enabled, Is.True);
        Assert.That(RestoreViaWindow(file), Is.True);
        yield return new WaitForSecondsRealtime(0.6f);
        Assert.That(file.gameObject.activeSelf, Is.True);
        Assert.That(file.GetComponent<LatticeModifier>().enabled, Is.False);
        Assert.That(Vector3.Distance(file.transform.lossyScale, scale), Is.LessThan(0.001f));
        Assert.That(Count, Is.Zero);
    }

    [UnityTest]
    public IEnumerator AnyRecycledFileCanBeChosenAndDraggedOutIndependently()
    {
        var first = File("First");
        DesktopTestAccess.Invoke(FileType, "FixedUpdate", first.component);
        Assert.That(first.isBeingStored, Is.True);
        var second = File("Second");
        Assert.That(Recycle(second), Is.True);
        yield return WaitForIntake(second);
        Assert.That(Count, Is.EqualTo(2));
        // Dragging the first file out (out of LIFO order) leaves the second recycled.
        Assert.That(RestoreViaWindow(first), Is.True);
        Assert.That(first.gameObject.activeSelf, Is.True);
        Assert.That(second.gameObject.activeSelf, Is.False);
        Assert.That(Count, Is.EqualTo(1));
        Assert.That(RestoreViaWindow(second), Is.True);
        Assert.That(second.gameObject.activeSelf, Is.True);
        Assert.That(Count, Is.Zero);
        yield return null;
    }

    [UnityTest]
    public IEnumerator RecyclingSurvivesNavigationAndRestoresAfterReturning()
    {
        var file = File("Persist");
        Assert.That(Recycle(file), Is.True);
        var navigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
        var navigator = (Component)Object.FindFirstObjectByType(navigatorType);
        yield return DesktopTestAccess.EnterSchoolwork(navigator);
        Assert.That(m_Bin.gameObject.activeInHierarchy, Is.False);
        Assert.That(file.transform.parent, Is.SameAs(m_Bin.transform), "Room collection must not detach recycled files.");
        DesktopTestAccess.Invoke(navigatorType, "Exit", navigator);
        yield return WaitForNavigation(navigatorType, navigator);
        Assert.That(m_Bin.gameObject.activeInHierarchy, Is.True);
        Assert.That(Count, Is.EqualTo(1));
        Assert.That(file.gameObject.activeSelf, Is.False);
        Assert.That(RestoreViaWindow(file), Is.True);
        Assert.That(file.gameObject.scene, Is.EqualTo(m_Bin.gameObject.scene));
        Assert.That(file.gameObject.activeInHierarchy, Is.True);
    }

    static IEnumerator WaitForIntake(DesktopTestFile file)
    {
        var deadline = Time.unscaledTime + 2f;
        while (file.gameObject.activeSelf && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False, "The file must finish entering the bin.");
    }

    bool RestoreViaWindow(DesktopTestFile file)
    {
        DesktopTestAccess.Invoke(ControllerType, "OpenBin", m_Controller, m_Bin, true);
        var handObj = new GameObject("Restore Hand");
        handObj.transform.SetParent(m_Root.transform, false);
        var hand = handObj.AddComponent<XRRayInteractor>();
        hand.interactionManager = m_Manager;
        var pos = m_Bin.transform.position + Vector3.left * 1.4f + Vector3.up * 0.8f;
        var ok = (bool)DesktopTestAccess.Invoke(ControllerType, "TryExtractFile", m_Controller, file.component, hand, pos);
        if (ok) hand.EndManualInteraction();
        Object.Destroy(handObj);
        return ok;
    }

    static IEnumerator WaitForNavigation(Type type, Component navigator)
    {
        var deadline = Time.unscaledTime + 5f;
        do { yield return null; }
        while ((bool)type.GetProperty("isTransitioning").GetValue(navigator) && Time.unscaledTime < deadline);
        Assert.That((bool)type.GetProperty("isTransitioning").GetValue(navigator), Is.False);
    }

    DesktopTestFile File(string name = "Test File")
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        obj.transform.SetParent(m_Root.transform, false);
        obj.transform.localScale = new Vector3(0.2f, 0.25f, 0.15f);
        obj.transform.position = m_Bin.transform.TransformPoint(new Vector3(0f, 0.9f, 0f));
        obj.AddComponent<Rigidbody>().useGravity = false;
        var grab = obj.AddComponent<XRGrabInteractable>();
        grab.interactionManager = m_Manager;
        grab.throwOnDetach = false;
        return new DesktopTestFile(obj);
    }

    int Count => (int)BinType.GetProperty("recycledCount").GetValue(m_Bin);
    static bool Recycle(DesktopTestFile file) => (bool)DesktopTestAccess.Invoke(BinType, "TryRecycleNearest", null, file.component);
}
