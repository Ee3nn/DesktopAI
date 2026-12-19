using System.Collections;
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Lattice;
using DesktopFileItem = DesktopTestFile;
using FolderDropTarget = DesktopTestFolder;
using Object = UnityEngine.Object;

public sealed class DesktopInteractionTests
{
    GameObject m_Root;
    XRInteractionManager m_Manager;
    FolderDropTarget m_Folder;
    Keyboard m_TestKeyboard;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        m_Root = new GameObject("Desktop Interaction Test");
        m_Root.transform.position = new Vector3(10000f, 10000f, 10000f);
        m_Manager = Child("Manager").AddComponent<XRInteractionManager>();
        m_Manager.enabled = false;
        m_Folder = new FolderDropTarget(Child("Folder"));
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (m_TestKeyboard != null)
            InputSystem.RemoveDevice(m_TestKeyboard);
        Object.Destroy(m_Root);
        yield return null;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator StoredFileIconsSurviveRepeatedTriggerOpensAndLiveRebuilds()
    {
        var file = File(Vector3.right * 0.7f);
        Release(Grab(file), file);
        var deadline = Time.time + 4f;
        while (file.gameObject.activeSelf && Time.time < deadline)
            yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False);

        var controllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
        var iconType = Type.GetType("FolderDesktopIcon, Assembly-CSharp", true);
        var controller = Child("Desktop").AddComponent(controllerType);
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.localPosition = Vector3.back * 2f;
        DesktopTestAccess.Invoke(controllerType, "SetAnchors", controller, null, null, camera);
        m_TestKeyboard = InputSystem.AddDevice<Keyboard>();
        var action = (InputAction)controllerType.GetField("m_LeftOpenAction",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
        action.Disable();
        action.ApplyBindingOverride("<Keyboard>/space");
        action.Enable();

        for (var index = 0; index < 4; index++)
        {
            InputSystem.QueueStateEvent(m_TestKeyboard, new KeyboardState(Key.Space));
            InputSystem.Update();
            DesktopTestAccess.Invoke(controllerType, "Open", controller, m_Folder.component, true);
            // Exercise multiple rebuilds before Unity performs deferred destruction.
            DesktopTestAccess.Invoke(controllerType, "Open", controller, m_Folder.component, true);
            yield return null;
            yield return null;
            var canvas = controller.transform.Find("Folder Desktop Canvas");
            Assert.That(canvas.GetComponent<Canvas>().enabled, Is.True);
            Assert.That(canvas.Find("Header/Title").gameObject.activeSelf, Is.True);
            Assert.That(canvas.Find("Header/Title").GetComponent<Text>().text, Is.EqualTo("Folder"));
            Assert.That(canvas.Find("Workspace/Empty"), Is.Null);
            var icons = canvas.Find("Workspace").GetComponentsInChildren(iconType);
            Assert.That(icons.Length, Is.EqualTo(1), $"Open {index + 1} must retain its file icon after end-of-frame destruction.");
            Assert.That(icons[0].transform.Find("Name").GetComponent<Text>().text, Is.EqualTo("New File.Red"));
            Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
            InputSystem.QueueStateEvent(m_TestKeyboard, new KeyboardState());
            InputSystem.Update();
            yield return null;
            Assert.That(canvas.GetComponent<Canvas>().enabled, Is.True, "The window stays open after trigger release.");
            canvas.Find(index % 2 == 0 ? "Header/Close" : "Header/Minimize").GetComponent<Button>().onClick.Invoke();
            Assert.That(canvas.gameObject.activeSelf, Is.False);
            Assert.That((bool)controllerType.GetProperty("isOpen").GetValue(controller), Is.False);
        }
    }

    [UnityTest]
    public IEnumerator ThreeDimensionalFolderRevealsStoredFileWithoutLosingOwnershipUntilGrab()
    {
        var file = File(Vector3.right * 0.7f);
        Release(Grab(file), file);
        var deadline = Time.time + 4f;
        while (file.gameObject.activeSelf && Time.time < deadline)
            yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False);
        var nestedObject = Child("Nested Folder");
        nestedObject.transform.SetParent(m_Folder.transform, true);
        var nested = new FolderDropTarget(nestedObject);
        nestedObject.SetActive(false);
        var workspaceType = Type.GetType("FolderWorkspace, Assembly-CSharp", true);
        var workspace = m_Folder.component.gameObject.AddComponent(workspaceType);
        DesktopTestAccess.Invoke(workspaceType, "Reveal", workspace);
        Assert.That(file.gameObject.activeSelf, Is.True);
        Assert.That(nestedObject.activeSelf, Is.True);
        Assert.That(file.GetComponent<XRGrabInteractable>().enabled, Is.True);
        Assert.That(file.GetComponent<Collider>().enabled, Is.True);
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(file.transform.localScale, Is.EqualTo(Vector3.one));
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        var position = file.transform.position;
        DesktopTestAccess.Invoke(workspaceType, "Reveal", workspace);
        Assert.That(file.transform.position, Is.EqualTo(position));
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        Grab(file);
        Assert.That(m_Folder.storedFileCount, Is.Zero);
    }

    [Test]
    public void HopperAimsAtNearestHeldFileNotNearestLooseFile()
    {
        var near = File(new Vector3(0.8f, 0.2f, 0f));
        var far = File(Vector3.forward * 1.3f);
        File(Vector3.left * 0.1f);
        Grab(near);
        Grab(far);

        FolderDropTarget.TryAttractNearest(near, near.GetComponent<Rigidbody>());

        Assert.That(DesktopFileItem.FindNearestGrabbed(m_Folder.transform.position), Is.SameAs(near.component));
        Assert.That(Vector3.Dot(m_Folder.suctionRotation * Vector3.forward,
            (near.transform.position - m_Folder.transform.position).normalized), Is.GreaterThan(0.999f));
    }

    [Test]
    public void HeldFileAtThroatCannotBeStoredAndCanBePulledOut()
    {
        var file = File(Vector3.forward * 0.05f);
        Grab(file);
        Assert.That(FolderDropTarget.TryAttractNearest(file, file.GetComponent<Rigidbody>()), Is.True);
        Assert.That(file.GetComponent<LatticeModifier>().enabled, Is.True);
        Assert.That(FolderDropTarget.TryStoreNearest(file), Is.False);
        Assert.That(file.TryBeginStorage(), Is.False);
        Assert.That(file.isGrabbed, Is.True);
        Assert.That(file.GetComponent<Collider>().enabled, Is.True);

        file.transform.position = m_Root.transform.position + Vector3.forward * 3f;
        Physics.SyncTransforms();
        Assert.That(FolderDropTarget.TryAttractNearest(file, file.GetComponent<Rigidbody>()), Is.False);
        Assert.That(file.GetComponent<LatticeModifier>().enabled, Is.False);
        Assert.That(file.isGrabbed, Is.True);
        Assert.That(file.transform.localScale, Is.EqualTo(Vector3.one));
    }

    [Test]
    public void LooseFileAtThroatIsNotConsumedWithoutRelease()
    {
        var file = File(Vector3.forward * 0.05f);
        var hand = Grab(file);
        m_Manager.CancelInteractableSelection((IXRSelectInteractable)file.GetComponent<XRGrabInteractable>());
        Assert.That(hand.hasSelection, Is.False);
        FolderDropTarget.TryAttractNearest(file, file.GetComponent<Rigidbody>());
        Assert.That(file.isBeingStored, Is.False);
    }

    [Test]
    public void CancelledGrabDoesNotStoreFile()
    {
        var file = File(Vector3.forward * 0.7f);
        Grab(file);
        m_Manager.CancelInteractableSelection((IXRSelectInteractable)file.GetComponent<XRGrabInteractable>());
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(file.GetComponent<Collider>().enabled, Is.True);
    }

    [Test]
    public void ReleasingOneOfTwoHandsDoesNotStoreFile()
    {
        var file = File(Vector3.forward * 0.7f);
        file.GetComponent<XRGrabInteractable>().selectMode = InteractableSelectMode.Multiple;
        var first = Grab(file);
        var second = Grab(file);
        Release(first, file);
        Assert.That(file.isGrabbed, Is.True);
        Assert.That(file.isBeingStored, Is.False);
        Release(second, file);
        Assert.That(file.isBeingStored, Is.True);
    }

    [Test]
    public void AimedFolderDoesNotPullOrStoreAFileOneMeterAway()
    {
        var file = File(Vector3.right);
        var hand = Grab(file);
        Assert.That(FolderDropTarget.TryAttractNearest(file, file.GetComponent<Rigidbody>()), Is.False);
        Assert.That(file.GetComponent<LatticeModifier>(), Is.Null);
        Release(hand, file);
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(m_Folder.storedFileCount, Is.Zero);
    }

    [Test]
    public void MismatchedTypeStillStoresFile()
    {
        var settings = new UnityEditor.SerializedObject(m_Folder.component);
        settings.FindProperty("m_AcceptedFileType").stringValue = "Blue";
        settings.ApplyModifiedPropertiesWithoutUndo();
        var file = File(Vector3.forward * 0.7f);
        Release(Grab(file), file);
        Assert.That(file.isBeingStored, Is.True);
    }

    [UnityTest]
    public IEnumerator HeldFileRemainsRecoverableBeyondSuctionDuration()
    {
        var file = File(Vector3.forward * 0.05f);
        Grab(file);
        var finishTime = Time.time + 1f;
        while (Time.time < finishTime)
            yield return null;
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(file.isGrabbed, Is.True);
        Assert.That(file.gameObject.activeSelf, Is.True);
        file.transform.position = m_Root.transform.position + Vector3.forward * 3f;
        Physics.SyncTransforms();
        FolderDropTarget.TryAttractNearest(file, file.GetComponent<Rigidbody>());
        Assert.That(file.GetComponent<LatticeModifier>().enabled, Is.False);
    }

    [UnityTest]
    public IEnumerator IntentionalReleaseFinishesStorage()
    {
        var file = File(Vector3.right * 0.7f);
        var hand = Grab(file);
        // Release before the next physics tick to verify the final drop direction is used.
        Release(hand, file);
        Assert.That(file.isBeingStored, Is.True);
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        Assert.That(file.GetComponent<XRGrabInteractable>().enabled, Is.False);
        Assert.That(file.transform.Find("Projected Label").gameObject.activeSelf, Is.False);
        var finishTime = Time.time + 1f;
        while (Time.time < finishTime)
            yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False);
        Assert.That(file.transform.parent, Is.EqualTo(m_Folder.transform));
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        m_Folder.component.gameObject.SetActive(false);
        m_Folder.component.gameObject.SetActive(true);
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1),
            "Re-enabling a folder must retain the inactive file after suction finishes.");
    }

    [UnityTest]
    public IEnumerator RevealedFileLeavesSourceFolderWhenGrabbedAndReleasedElsewhere()
    {
        var file = File(Vector3.forward * 3f);
        file.transform.SetParent(m_Folder.transform, true);
        file.gameObject.SetActive(false);
        file.gameObject.SetActive(true);
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        var hand = Grab(file);
        Assert.That(m_Folder.storedFileCount, Is.Zero);
        Release(hand, file);
        yield return null;
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(m_Folder.storedFileCount, Is.Zero);
        Assert.That(file.transform.parent, Is.Null);
    }

    [UnityTest]
    public IEnumerator WrongDestinationStoresFileUntilPlayerTakesItOut()
    {
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.SetParent(m_Root.transform, false);
        ground.transform.localPosition = new Vector3(0f, -0.25f, 0f);
        ground.transform.localScale = new Vector3(12f, 0.5f, 12f);
        var wrongSettings = new UnityEditor.SerializedObject(m_Folder.component);
        wrongSettings.FindProperty("m_SuctionDuration").floatValue = 0.2f;
        wrongSettings.ApplyModifiedPropertiesWithoutUndo();
        var correct = new FolderDropTarget(Child("Correct Folder"));
        correct.transform.localPosition = Vector3.right * 4f;
        var file = File(new Vector3(0.5f, 0.6f, 0f));
        file.GetComponent<Rigidbody>().useGravity = true;
        var fileSettings = new UnityEditor.SerializedObject(file.component);
        fileSettings.FindProperty("m_CorrectFolder").objectReferenceValue = correct.component;
        fileSettings.ApplyModifiedPropertiesWithoutUndo();
        var originalScale = file.transform.lossyScale;
        Physics.SyncTransforms();

        Release(Grab(file), file);
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        Assert.That(file.isBeingStored, Is.True);
        var deadline = Time.time + 4f;
        while (file.gameObject.activeSelf && Time.time < deadline)
            yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False, "Wrong destinations now keep the file.");
        Assert.That(m_Folder.storedFileCount, Is.EqualTo(1));
        var dropPosition = correct.transform.position + new Vector3(0f, 0.6f, 0.5f);
        DesktopTestAccess.Invoke(file.component.GetType(), "RevealStoredFile", file.component, dropPosition);
        DesktopTestAccess.Invoke(file.component.GetType(), "AssignStoredFolder", file.component, new object[] { null });
        Assert.That(file.isBeingStored, Is.False);
        Assert.That(m_Folder.storedFileCount, Is.Zero);
        Assert.That(file.GetComponent<Collider>().enabled, Is.True);
        Assert.That(file.GetComponent<XRGrabInteractable>().enabled, Is.True);
        Assert.That(file.GetComponent<Rigidbody>().isKinematic, Is.False);
        Assert.That(file.GetComponent<Rigidbody>().useGravity, Is.True);
        Assert.That(file.GetComponent<LatticeModifier>().enabled, Is.False);
        Assert.That(Vector3.Distance(file.transform.lossyScale, originalScale), Is.LessThan(0.001f));

        file.transform.position = dropPosition;
        Physics.SyncTransforms();
        Release(Grab(file), file);
        var storageDeadline = Time.time + 4f;
        while (file.gameObject.activeSelf && Time.time < storageDeadline)
            yield return null;
        Assert.That(correct.storedFileCount, Is.EqualTo(1));
        Assert.That(m_Folder.storedFileCount, Is.Zero);
        Assert.That(file.gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator LabelsOnlyDisplayFileNameAndType()
    {
        var file = File(Vector3.forward * 3f);
        var settings = new UnityEditor.SerializedObject(file.component);
        settings.FindProperty("m_FileName").stringValue = "Quarterly report";
        settings.FindProperty("m_FileType").stringValue = ".pdf";
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return null;

        var card = file.transform.Find("Projected Label/Label Card");
        Assert.That(card.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.WorldSpace));
        Assert.That(card.GetComponent<Image>().sprite, Is.Not.Null);
        var title = card.Find("Name").GetComponent<Text>();
        Assert.That(title.text, Is.EqualTo("Quarterly report.pdf"));
        Assert.That(title.fontStyle, Is.EqualTo(FontStyle.Normal));
        Assert.That(title.resizeTextForBestFit, Is.False);
        Assert.That(title.color, Is.EqualTo(Color.white));
        var badge = card.Find("Type Badge");
        var detail = card.Find("Detail");
        Assert.That(badge == null || !badge.gameObject.activeSelf, Is.True);
        Assert.That(detail == null || !detail.gameObject.activeSelf, Is.True);
        Assert.That(((RectTransform)card).sizeDelta.y, Is.GreaterThanOrEqualTo(100f));
        foreach (var graphic in card.GetComponentsInChildren<Graphic>())
            Assert.That(graphic.raycastTarget, Is.False);
    }

    [UnityTest]
    public IEnumerator FolderLabelOnlyDisplaysItsName()
    {
        yield return null;
        var card = m_Folder.transform.Find("Projected Label/Label Card");
        Assert.That(card.Find("Name").GetComponent<Text>().text, Is.EqualTo("Folder"));
        Assert.That(card.Find("Type Badge"), Is.Null);
        Assert.That(card.Find("Detail"), Is.Null);
    }

    GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(m_Root.transform, false);
        return child;
    }

    DesktopFileItem File(Vector3 offset)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.transform.SetParent(m_Root.transform, false);
        obj.transform.localPosition = offset;
        var body = obj.AddComponent<Rigidbody>();
        body.useGravity = false;
        var grab = obj.AddComponent<XRGrabInteractable>();
        grab.interactionManager = m_Manager;
        grab.throwOnDetach = false;
        return new DesktopFileItem(obj);
    }

    XRDirectInteractor Grab(DesktopFileItem file)
    {
        var obj = Child("Hand");
        obj.transform.position = file.transform.position;
        obj.AddComponent<SphereCollider>().isTrigger = true;
        obj.AddComponent<Rigidbody>().isKinematic = true;
        var hand = obj.AddComponent<XRDirectInteractor>();
        hand.interactionManager = m_Manager;
        m_Manager.SelectEnter((IXRSelectInteractor)hand, file.GetComponent<XRGrabInteractable>());
        return hand;
    }

    void Release(XRDirectInteractor hand, DesktopFileItem file)
    {
        m_Manager.SelectExit((IXRSelectInteractor)hand, file.GetComponent<XRGrabInteractable>());
    }
}
