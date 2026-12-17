using System;
using System.Collections;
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

public sealed class DesktopFeedbackTests
{
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type OutlineType = Type.GetType("DesktopInteractionOutline, Assembly-CSharp", true);
    static readonly Type ControllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    Camera m_Camera;
    Keyboard m_Keyboard;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        var scene = SceneManager.CreateScene("Desktop Feedback Test");
        SceneManager.SetActiveScene(scene);
        for (var index = SceneManager.sceneCount - 1; index >= 0; index--)
        {
            var old = SceneManager.GetSceneAt(index);
            if (old != scene) yield return SceneManager.UnloadSceneAsync(old);
        }
        m_Camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
        m_Camera.tag = "MainCamera";
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (m_Keyboard != null) InputSystem.RemoveDevice(m_Keyboard);
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator FolderAndFileLabelsKeepFixedSizeAndNormalWeightAtEveryDistance()
    {
        var folder = Cube("Folder", Vector3.forward * 2f, FolderType);
        var file = Cube("File", new Vector3(3f, 0f, 2f), FileType);
        file.GetComponent<Rigidbody>().isKinematic = true;
        yield return null;
        var label = folder.transform.Find("Projected Label");
        var fileLabel = file.transform.Find("Projected Label");
        foreach (var root in new[] { label, fileLabel })
        {
            var card = root.Find("Label Card").GetComponent<Image>();
            Assert.That(card.color.maxColorComponent, Is.LessThan(0.1f));
            Assert.That(card.color.a, Is.InRange(0.4f, 0.8f));
            Assert.That(card.GetComponentsInChildren<Image>(), Has.Length.EqualTo(1), "No blue frame or index.");
        }
        var baseScale = label.lossyScale.x;
        var fileScale = fileLabel.lossyScale.x;
        Assert.That(label.Find("Label Card/Name").GetComponent<Text>().fontSize, Is.EqualTo(34));
        Assert.That(fileLabel.Find("Label Card/Name").GetComponent<Text>().fontSize, Is.EqualTo(34));
        Assert.That(label.Find("Label Card/Name").GetComponent<Text>().fontStyle, Is.EqualTo(FontStyle.Normal));
        foreach (var distance in new[] { 4f, 8f, 12f, 24f })
        {
            folder.transform.position = Vector3.forward * distance;
            file.transform.position = new Vector3(3f, 0f, distance);
            yield return null;
            Assert.That(label.lossyScale.x, Is.EqualTo(baseScale).Within(0.00001f));
            Assert.That(fileLabel.lossyScale.x, Is.EqualTo(fileScale).Within(0.00001f));
            Assert.That(label.position.y, Is.GreaterThan(folder.GetComponent<Renderer>().bounds.max.y));
        }
        folder.transform.localScale = new Vector3(2f, 0.5f, 3f);
        folder.transform.position = Vector3.forward * 8f;
        yield return null;
        Assert.That(label.lossyScale.x, Is.EqualTo(baseScale).Within(0.00001f));
        Assert.That(label.lossyScale.y, Is.EqualTo(label.lossyScale.x).Within(0.00001f));
    }

    [UnityTest]
    public IEnumerator ControllerRayHoverAndTriggerShowFolderBorderAndClearWhenLeaving()
    {
        new GameObject("Manager", typeof(XRInteractionManager));
        var folder = Cube("Folder", Vector3.forward * 3f, FolderType);
        var controller = new GameObject("Desktop").AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, m_Camera);
        var hand = new GameObject("Left Ray").AddComponent<XRRayInteractor>();
        hand.handedness = InteractorHandedness.Left;
        var action = (InputAction)ControllerType.GetField("m_LeftOpenAction",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(controller);
        m_Keyboard = InputSystem.AddDevice<Keyboard>();
        action.Disable();
        action.ApplyBindingOverride("<Keyboard>/space");
        action.Enable();
        Physics.SyncTransforms();
        yield return null;
        yield return null;
        var frame = folder.transform.Find("Interaction Border");
        Assert.That(frame, Is.Not.Null, "Folders without XRI interactables must still respond to a pointing ray.");
        Assert.That(frame.GetComponent<Canvas>().enabled, Is.True);
        var edge = frame.Find("Edge 0").GetComponent<Image>();
        Assert.That(edge.color.a, Is.EqualTo(0.4f).Within(0.001f));
        var hoverWidth = edge.rectTransform.rect.height;
        foreach (var image in frame.GetComponentsInChildren<Image>())
            Assert.That(image.raycastTarget, Is.False);
        Assert.That(frame.GetComponentsInChildren<Collider>(), Is.Empty);
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.Space));
        InputSystem.Update();
        yield return null;
        Assert.That(edge.color.b, Is.GreaterThan(edge.color.r));
        Assert.That(edge.color.a, Is.GreaterThan(0.9f));
        Assert.That(edge.rectTransform.rect.height, Is.GreaterThan(hoverWidth));
        InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
        InputSystem.Update();
        hand.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        yield return new WaitForSecondsRealtime(0.3f);
        Assert.That(frame.GetComponent<Canvas>().enabled, Is.False);
    }

    [UnityTest]
    public IEnumerator BordersEncloseObjectsWithoutFillingOrInterceptingThem()
    {
        var left = Cube("Hover folder", new Vector3(-2f, 0f, 7f), FolderType);
        var right = Cube("Selected folder", new Vector3(2f, 0f, 7f), FolderType);
        var leftSettings = new UnityEditor.SerializedObject(left);
        leftSettings.FindProperty("m_FolderName").stringValue = "English Homework";
        leftSettings.ApplyModifiedPropertiesWithoutUndo();
        var rightSettings = new UnityEditor.SerializedObject(right);
        rightSettings.FindProperty("m_FolderName").stringValue = "Math";
        rightSettings.ApplyModifiedPropertiesWithoutUndo();
        yield return null;
        foreach (var target in new[] { left, right })
        {
            var outline = target.GetComponent(OutlineType);
            DesktopTestAccess.Invoke(OutlineType, "ShowPointer", outline, target == right);
            DesktopTestAccess.Invoke(OutlineType, "LateUpdate", outline);
            var frame = (RectTransform)target.transform.Find("Interaction Border");
            var corners = new Vector3[4];
            frame.GetWorldCorners(corners);
            var min = m_Camera.WorldToViewportPoint(corners[0]);
            var max = m_Camera.WorldToViewportPoint(corners[2]);
            var bounds = target.GetComponent<Renderer>().bounds;
            for (var i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var point = m_Camera.WorldToViewportPoint(corner);
                Assert.That(point.x, Is.InRange(min.x, max.x));
                Assert.That(point.y, Is.InRange(min.y, max.y));
            }
            Assert.That(frame.GetComponent<Image>(), Is.Null, "Only the border is drawn, with a transparent interior.");
            Assert.That(frame.GetComponentsInChildren<Image>().Length, Is.EqualTo(4));
        }
    }

    [UnityTest]
    public IEnumerator FileSelectionKeepsBorderBlueUntilReleasedAndDisableClearsIt()
    {
        var manager = new GameObject("Manager").AddComponent<XRInteractionManager>();
        manager.enabled = false;
        var file = Cube("File", Vector3.forward * 3f, FileType);
        var grab = file.GetComponent<XRGrabInteractable>();
        file.GetComponent<Rigidbody>().isKinematic = true;
        var hand = new GameObject("Left Hand").AddComponent<XRDirectInteractor>();
        hand.interactionManager = manager;
        hand.transform.position = file.transform.position;
        manager.HoverEnter((IXRHoverInteractor)hand, grab);
        yield return null;
        var frame = file.transform.Find("Interaction Border");
        Assert.That(frame.GetComponent<Canvas>().enabled, Is.True);
        Assert.That(frame.Find("Edge 0").GetComponent<Image>().color.a, Is.EqualTo(0.4f).Within(0.001f));
        manager.SelectEnter((IXRSelectInteractor)hand, grab);
        manager.HoverExit((IXRHoverInteractor)hand, grab);
        yield return null;
        Assert.That(frame.Find("Edge 0").GetComponent<Image>().color.a, Is.GreaterThan(0.9f));
        manager.SelectExit((IXRSelectInteractor)hand, grab);
        yield return null;
        Assert.That(frame.GetComponent<Canvas>().enabled, Is.False);
        DesktopTestAccess.Invoke(OutlineType, "ShowClick", file.GetComponent(OutlineType));
        yield return null;
        Assert.That(frame.GetComponent<Canvas>().enabled, Is.True);
        file.gameObject.SetActive(false);
        file.gameObject.SetActive(true);
        yield return null;
        Assert.That(frame.GetComponent<Canvas>().enabled, Is.False);
    }

    static Component Cube(string name, Vector3 position, Type type)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        obj.transform.position = position;
        return obj.AddComponent(type);
    }
}
