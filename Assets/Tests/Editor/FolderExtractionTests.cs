using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using Object = UnityEngine.Object;

public sealed class FolderExtractionTests
{
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type ControllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
    static readonly Type PadType = Type.GetType("FolderExitPad, Assembly-CSharp", true);
    Component m_Controller;
    Component m_Navigator;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Controller = (Component)Object.FindFirstObjectByType(ControllerType);
        m_Navigator = m_Controller.GetComponent(NavigatorType);
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
    }

    [UnityTearDown]
    public IEnumerator TearDown() { yield return new ExitPlayMode(); }

    [UnityTest]
    public IEnumerator ControllerScrollsCrowdedFolderAndExtractsAFileFromTheLastRow()
    {
        var folder = Find(FolderType, "English");
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        for (var i = 0; i < 12; i++)
        {
            var extra = GameObject.CreatePrimitive(PrimitiveType.Cube).AddComponent(FileType);
            extra.name = "Scroll Test File " + i;
            DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", extra, folder);
            extra.gameObject.SetActive(false);
        }
        yield return Store(file, folder);
        DesktopTestAccess.Invoke(ControllerType, "Open", m_Controller, folder, true);
        yield return null;
        var window = m_Controller.transform.Find("Folder Desktop Canvas");
        var scroll = window.Find("Workspace").GetComponent<ScrollRect>();
        var icon = scroll.content.Find("File Icon " + file.GetInstanceID());
        var rect = (RectTransform)icon;
        var hand = new GameObject("Left Scrolling Controller").AddComponent<XRRayInteractor>();
        hand.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        hand.maxRaycastDistance = 5f;
        hand.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.uiScrollInput.inputSourceMode = XRInputValueReader.InputSourceMode.ManualValue;
        hand.transform.SetPositionAndRotation(window.TransformPoint(new Vector3(126f, -100f, 0f)) - window.forward * 0.5f,
            Quaternion.LookRotation(window.forward, window.up));
        try
        {
            yield return null;
            yield return null;
            Assert.That(hand.TryGetCurrentUIRaycastResult(out var emptyHit), Is.True);
            Assert.That(emptyHit.gameObject, Is.SameAs(scroll.gameObject), "Empty space must accept scrolling gestures.");
            hand.uiPressInput.manualPerformed = true;
            yield return null;
            yield return null;
            hand.transform.position += window.up * 0.2f;
            yield return null;
            yield return null;
            Assert.That(scroll.verticalNormalizedPosition, Is.LessThan(0.95f), "Dragging empty space must scroll, not extract a file.");
            hand.uiPressInput.manualPerformed = false;
            yield return null;
            hand.uiScrollInput.manualValue = new Vector2(0f, -10f);
            var deadline = Time.unscaledTime + 2f;
            while (scroll.verticalNormalizedPosition > 0.001f && Time.unscaledTime < deadline)
                yield return null;
            hand.uiScrollInput.manualValue = Vector2.zero;
            Assert.That(scroll.verticalNormalizedPosition, Is.LessThan(0.001f));
            var point = rect.TransformPoint(rect.rect.center);
            hand.transform.position = point - window.forward * 0.5f;
            yield return null;
            yield return null;
            Assert.That(hand.TryGetCurrentUIRaycastResult(out var hit), Is.True);
            Assert.That(hit.gameObject.transform.IsChildOf(icon) || hit.gameObject.transform == icon, Is.True);
            var scrollPosition = scroll.content.anchoredPosition;
            hand.uiPressInput.manualPerformed = true;
            yield return null;
            yield return null;
            hand.transform.position += window.right * 0.05f;
            yield return null;
            yield return null;
            foreach (var graphic in icon.GetComponentsInChildren<MaskableGraphic>())
                Assert.That(graphic.maskable, Is.False, "The dragged file must stay visible beyond the clipped viewport.");
            Assert.That(scroll.content.anchoredPosition, Is.EqualTo(scrollPosition));
            var outside = window.TransformPoint(new Vector3(500f, 0f, 0f));
            hand.transform.position = outside - window.forward * 0.5f;
            yield return null;
            yield return null;
            Assert.That(file.GetComponent<XRGrabInteractable>().isSelected, Is.True);
            Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.Null);
            Assert.That(Vector3.Distance(file.transform.position, outside), Is.LessThan(0.08f));
        }
        finally
        {
            DesktopTestAccess.Invoke(ControllerType, "ReleaseExtractedFiles", m_Controller, true);
            hand.uiPressInput.manualPerformed = false;
            Object.Destroy(hand.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator LiveControllerDragContinuesAfterRayLeavesAllUi()
    {
        var folder = Find(FolderType, "English");
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        yield return Store(file, folder);
        DesktopTestAccess.Invoke(ControllerType, "Open", m_Controller, folder, true);
        yield return null;
        Canvas.ForceUpdateCanvases();
        var window = m_Controller.transform.Find("Folder Desktop Canvas");
        var iconType = Type.GetType("FolderDesktopIcon, Assembly-CSharp", true);
        var icon = window.GetComponentInChildren(iconType);
        var rect = (RectTransform)icon.transform;
        var point = rect.TransformPoint(rect.rect.center);
        var handObject = new GameObject("Left Live Extraction Controller");
        handObject.transform.position = point - window.forward * 0.5f;
        handObject.transform.rotation = Quaternion.LookRotation(window.forward, window.up);
        var hand = handObject.AddComponent<XRRayInteractor>();
        hand.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        hand.maxRaycastDistance = 5f;
        hand.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        yield return null;
        yield return null;
        Assert.That(hand.TryGetCurrentUIRaycastResult(out var hit), Is.True,
            $"Ray {hand.rayOriginTransform.position} / {hand.rayOriginTransform.forward}, icon {rect.TransformPoint(rect.rect.center)}");
        Assert.That(hit.gameObject.GetComponentInParent(iconType), Is.SameAs(icon));
        hand.uiPressInput.manualPerformed = true;
        yield return null;
        yield return null;
        handObject.transform.position += window.right * 0.05f;
        yield return null;
        yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False);
        handObject.transform.position = window.TransformPoint(new Vector3(500f, 0f, 0f)) - window.forward * 0.5f;
        yield return null;
        yield return null;
        Assert.That(hand.TryGetCurrentUIRaycastResult(out _), Is.False, "The pointer must miss all UI after leaving the window.");
        Assert.That(file.GetComponent<XRGrabInteractable>().isSelected, Is.True,
            "Extraction must work through real XRUIInputModule processing, not just manually dispatched OnDrag calls.");
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.Null);
        DesktopTestAccess.Invoke(ControllerType, "ReleaseExtractedFiles", m_Controller, true);
        hand.uiPressInput.manualPerformed = false;
    }

    [UnityTest]
    public IEnumerator DraggingPastWindowEdgeTransfersRealFileToControllerAndReleaseDropsIt()
    {
        var folder = Find(FolderType, "English");
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        var originalScale = file.transform.lossyScale;
        yield return Store(file, folder);
        DesktopTestAccess.Invoke(ControllerType, "Open", m_Controller, folder, true);
        var window = m_Controller.transform.Find("Folder Desktop Canvas");
        var iconType = Type.GetType("FolderDesktopIcon, Assembly-CSharp", true);
        var icon = window.GetComponentInChildren(iconType);
        var handObject = new GameObject("Left Extraction Controller");
        handObject.transform.position = Camera.main.transform.position + Vector3.left * 0.2f;
        var hand = handObject.AddComponent<XRRayInteractor>();
        hand.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        yield return null;
        yield return null;
        var module = (XRUIInputModule)EventSystem.current.currentInputModule;
        Assert.That(module.GetTrackedDeviceModel(hand, out var model), Is.True);
        var pointer = new TrackedDeviceEventData(EventSystem.current)
        {
            pointerId = model.pointerId,
            button = PointerEventData.InputButton.Left,
            rayPoints = new List<Vector3>()
        };
        var start = icon.transform.position;
        pointer.rayPoints.Add(start - window.forward);
        pointer.rayPoints.Add(start + window.forward);
        ((IBeginDragHandler)icon).OnBeginDrag(pointer);
        ((IDragHandler)icon).OnDrag(pointer);
        Assert.That(file.gameObject.activeSelf, Is.False, "Dragging inside the window should only rearrange the icon.");
        var outside = window.TransformPoint(new Vector3(500f, 0f, 0f));
        pointer.rayPoints[0] = outside - window.forward;
        pointer.rayPoints[1] = outside + window.forward;
        ((IDragHandler)icon).OnDrag(pointer);
        var grab = file.GetComponent<XRGrabInteractable>();
        Assert.That(grab.isSelected, Is.True);
        Assert.That(grab.interactorsSelecting[0], Is.SameAs(hand));
        Assert.That(file.gameObject.activeInHierarchy, Is.True);
        Assert.That(file.GetComponent<Collider>().enabled, Is.True);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.Null);
        Assert.That(Vector3.Distance(file.transform.lossyScale, originalScale), Is.LessThan(0.001f));
        Assert.That(Vector3.Distance(file.transform.position, outside), Is.LessThan(0.02f),
            "The extracted file must appear at the window edge, not at the controller/head.");
        Assert.That(Vector3.Distance(file.GetComponent<Rigidbody>().position, outside), Is.LessThan(0.02f));
        for (var frame = 0; frame < 8; frame++)
        {
            yield return null;
            Assert.That(Vector3.Distance(file.transform.position, outside), Is.LessThan(0.08f),
                $"Extraction frame {frame} must not jump to the head or a stale ray hit.");
        }
        yield return null;
        Assert.That(window.GetComponentsInChildren(iconType), Is.Empty, "The removed icon must not remain in folder contents.");
        handObject.transform.position += Vector3.right;
        yield return null;
        yield return null;
        Assert.That(grab.isSelected, Is.True);
        DesktopTestAccess.Invoke(ControllerType, "ReleaseExtractedFiles", m_Controller, true);
        yield return null;
        Assert.That(grab.isSelected, Is.False);
        Assert.That(hand.isPerformingManualInteraction, Is.False);
        Assert.That(file.GetComponent<Rigidbody>().isKinematic, Is.False);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.Null);
    }

    [UnityTest]
    public IEnumerator NearFarExtractionStartsAtWindowEdgeWithoutHeadFlashAcrossRenderedFrames()
    {
        var folder = Find(FolderType, "English");
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        yield return Store(file, folder);
        DesktopTestAccess.Invoke(ControllerType, "Open", m_Controller, folder, true);
        var window = m_Controller.transform.Find("Folder Desktop Canvas");
        var hand = new GameObject("Left Near Far Extraction").AddComponent<NearFarInteractor>();
        hand.handedness = InteractorHandedness.Left;
        hand.transform.SetPositionAndRotation(Camera.main.transform.position - Camera.main.transform.up * 0.2f,
            Camera.main.transform.rotation);
        hand.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        var grab = file.GetComponent<XRGrabInteractable>();
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = true;
        var body = file.GetComponent<Rigidbody>();
        body.interpolation = RigidbodyInterpolation.Interpolate;
        yield return null;
        yield return null;
        var outside = window.TransformPoint(new Vector3(500f, 0f, 0f));
        Assert.That((bool)DesktopTestAccess.Invoke(ControllerType, "TryExtractFile", m_Controller, file, hand, outside), Is.True);
        Assert.That(grab.matchAttachPosition, Is.True, "Extraction must restore the file's normal grab settings.");
        Assert.That(grab.matchAttachRotation, Is.True);
        Assert.That(Vector3.Distance(body.position, outside), Is.LessThan(0.02f));
        for (var i = 0; i < 12; i++)
        {
            Assert.That(Vector3.Distance(file.transform.position, outside), Is.LessThan(0.08f), $"Frame {i}");
            Assert.That(Vector3.Distance(file.transform.position, Camera.main.transform.position), Is.GreaterThan(0.7f));
            yield return null;
        }
        Assert.That(grab.isSelected, Is.True);
        hand.transform.position += Camera.main.transform.right * 0.2f;
        var movementDeadline = Time.unscaledTime + 0.5f;
        while (Vector3.Distance(file.transform.position, outside) <= 0.02f && Time.unscaledTime < movementDeadline)
            yield return new WaitForFixedUpdate();
        var distanceAfterMovingHand = Vector3.Distance(file.transform.position, outside);
        DesktopTestAccess.Invoke(ControllerType, "ReleaseExtractedFiles", m_Controller, true);
        yield return null;
        Assert.That(distanceAfterMovingHand, Is.GreaterThan(0.02f));
        Assert.That(grab.isSelected, Is.False);
    }

    [UnityTest]
    public IEnumerator PadExportsLooseFilesWithoutMovingPlayerAndKeepsThemAfterReentry()
    {
        var math = Find(FolderType, "Math");
        var file = Find(FileType, "Pre-Cal Notes.docx");
        var desktop = SceneManager.GetActiveScene();
        DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, math);
        yield return WaitForNavigation();
        var room = SceneManager.GetActiveScene();
        var pad = (Component)Object.FindFirstObjectByType(PadType);
        Assert.That(pad.transform.localScale.x, Is.EqualTo(pad.transform.localScale.z));
        Assert.That(pad.transform.localScale.x, Is.EqualTo(1.15f));
        Assert.That(pad.transform.Find("Exit Visual/Return Glyph").GetComponent<MeshFilter>().sharedMesh.name,
            Is.EqualTo("Exit Pad X"));
        // Let the character controller settle on the new room's floor before measuring export.
        yield return new WaitForSeconds(0.5f);
        var playerPosition = Camera.main.transform.position;
        file.transform.position = pad.transform.position + Vector3.up * 0.4f;
        file.GetComponent<Rigidbody>().position = file.transform.position;
        Physics.SyncTransforms();
        var exportDeadline = Time.unscaledTime + 0.5f;
        while (file.gameObject.scene != desktop && Time.unscaledTime < exportDeadline)
            yield return new WaitForFixedUpdate();
        Assert.That(file.gameObject.scene, Is.EqualTo(desktop),
            $"File {file.transform.position}, pad {pad.transform.position}, collider {file.GetComponent<Collider>().enabled}");
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(room));
        Assert.That(Vector3.Distance(Camera.main.transform.position, playerPosition), Is.LessThan(0.01f),
            $"Before export: {playerPosition}, after export: {Camera.main.transform.position}");
        Assert.That(file.gameObject.activeInHierarchy, Is.False);
        Assert.That(((Component)FileType.GetProperty("storedFolder").GetValue(file)).name, Is.EqualTo("Schoolwork"));
        Assert.That((IEnumerable)FolderType.GetProperty("storedFiles").GetValue(math), Has.No.Member(file));
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        Assert.That(file.gameObject.activeInHierarchy, Is.True);
        Assert.That(Vector3.Distance(file.transform.position, math.transform.position), Is.LessThan(2.5f));
        DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, math);
        yield return WaitForNavigation();
        Assert.That(file.gameObject.scene, Is.EqualTo(desktop));
    }

    [UnityTest]
    public IEnumerator FilesStoredInParentFolderAreRestoredOnFirstAndRepeatedEntry()
    {
        var math = Find(FolderType, "Math");
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        var size = file.transform.lossyScale;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            yield return Store(file, math);
            DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, math);
            yield return WaitForNavigation();
            Assert.That(file.gameObject.activeInHierarchy, Is.True);
            Assert.That(file.GetComponent<Collider>().enabled, Is.True);
            Assert.That(Vector3.Distance(file.transform.lossyScale, size), Is.LessThan(0.001f));
            Assert.That((bool)FileType.GetProperty("isBeingStored").GetValue(file), Is.False);
            foreach (Component destination in Object.FindObjectsByType(FolderType, FindObjectsSortMode.None))
                Assert.That(Vector2.Distance(new Vector2(file.transform.position.x, file.transform.position.z),
                    new Vector2(destination.transform.position.x, destination.transform.position.z)),
                    Is.GreaterThanOrEqualTo(3f), "Imported files must keep their clearance from folders.");
            Assert.That((bool)DesktopTestAccess.Invoke(NavigatorType, "ExportFile", m_Navigator, file), Is.True);
            DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
            yield return WaitForNavigation();
        }
    }

    [UnityTest]
    public IEnumerator NestedExitPadIgnoresHeldFileAndExportsToImmediateParentOnRelease()
    {
        var math = Find(FolderType, "Math");
        var documents = math.transform.Find("3D Contents/Documents").GetComponent(FolderType);
        var child = new GameObject("Nested Leaf");
        child.transform.SetParent(documents.transform, false);
        child.AddComponent(FolderType);
        DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, math);
        yield return WaitForNavigation();
        var parentScene = SceneManager.GetActiveScene();
        DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, documents);
        yield return WaitForNavigation();
        var nestedScene = SceneManager.GetActiveScene();
        var pad = (Component)Object.FindFirstObjectByType(PadType);
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.transform.localScale = Vector3.one * 0.2f;
        obj.transform.position = pad.transform.position + Vector3.up * 0.3f;
        var file = obj.AddComponent(FileType);
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, documents);
        var handObject = new GameObject("Right Test Controller");
        handObject.transform.position = file.transform.position;
        var hand = handObject.AddComponent<XRRayInteractor>();
        hand.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        var grab = file.GetComponent<XRGrabInteractable>();
        hand.StartManualInteraction((IXRSelectInteractable)grab);
        yield return new WaitForFixedUpdate();
        Assert.That(file.gameObject.scene, Is.EqualTo(nestedScene), "A held file must not be exported.");
        hand.EndManualInteraction();
        Physics.SyncTransforms();
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        Assert.That(file.gameObject.scene, Is.EqualTo(parentScene));
        Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(nestedScene));
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.SameAs(math));
        Assert.That((IEnumerable)FolderType.GetProperty("storedFiles").GetValue(documents), Has.No.Member(file));
        DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
        yield return WaitForNavigation();
        Assert.That(file.gameObject.activeInHierarchy, Is.True);
        Assert.That(Vector3.Distance(file.transform.position, documents.transform.position), Is.LessThan(2.5f));
    }

    static Component Find(Type type, string name)
    {
        foreach (Component item in Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (item.name == name)
                return item;
        throw new AssertionException("Missing " + name);
    }

    static IEnumerator Store(Component file, Component folder)
    {
        var point = (Vector3)FolderType.GetProperty("suctionPoint").GetValue(folder);
        file.transform.position = point + Vector3.up * 0.2f;
        file.GetComponent<Rigidbody>().position = file.transform.position;
        Physics.SyncTransforms();
        Assert.That((bool)DesktopTestAccess.Invoke(FolderType, "TryStoreNearest", null, file), Is.True);
        var deadline = Time.unscaledTime + 5f;
        while (file.gameObject.activeSelf && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(file.gameObject.activeSelf, Is.False);
        Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.SameAs(folder));
    }

    IEnumerator WaitForNavigation()
    {
        var deadline = Time.unscaledTime + 10f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator), Is.False);
        yield return null;
    }
}
