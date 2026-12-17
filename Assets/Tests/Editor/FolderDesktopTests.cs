using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed class FolderDesktopTests
{
    static readonly Type ControllerType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    static readonly Type IconType = Type.GetType("FolderDesktopIcon, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);

    GameObject m_Root;

    [SetUp]
    public void SetUp()
    {
        DesktopTestAccess.Invoke(ControllerType, "ResetTutorial", null);
        m_Root = new GameObject("Folder Desktop Test");
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(m_Root);
        if (EventSystem.current != null && EventSystem.current.name == "XR UI EventSystem")
            UnityEngine.Object.DestroyImmediate(EventSystem.current.gameObject);
    }

    [Test]
    public void OpensOnPointingHandAndListsStoredFiles()
    {
        var leftHand = Child("Left Hand").transform;
        leftHand.position = new Vector3(-1f, 0f, 0f);
        var rightHand = Child("Right Hand").transform;
        rightHand.position = new Vector3(1f, 0f, 0f);
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 0f, -3f);
        var folderObject = Child("Folder");
        var fileObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fileObject.name = "Report";
        fileObject.transform.SetParent(folderObject.transform);
        fileObject.AddComponent(FileType);
        var folder = folderObject.AddComponent(FolderType);
        var controller = m_Root.AddComponent(ControllerType);
        var storedFiles = FolderType.GetProperty("storedFiles").GetValue(folder);
        Assert.That(((System.Collections.ICollection)storedFiles).Count, Is.EqualTo(1));

        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, leftHand, rightHand, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);

        Assert.That((bool)ControllerType.GetProperty("isOpenOnLeft").GetValue(controller), Is.True);
        Assert.That((bool)ControllerType.GetProperty("isOpenOnRight").GetValue(controller), Is.False);
        Assert.That(ControllerType.GetProperty("openFolder").GetValue(controller), Is.SameAs(folder));
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        Assert.That(canvas.GetComponent<Canvas>().enabled, Is.True);
        Assert.That(canvas.Find("Header/Title").gameObject.activeSelf, Is.True);
        Assert.That(canvas.Find("Header/Title").GetComponent<Text>().text, Is.EqualTo("Folder"));
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType, true).Length, Is.EqualTo(1));
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType, true)[0]
            .GetComponent<Image>().raycastTarget, Is.True);
        var surface = canvas.Find("Desktop").GetComponent<Image>();
        Assert.That(surface.color.a, Is.Zero);
        Assert.That(surface.raycastTarget, Is.True);
        Assert.That(canvas.Find("Drag Hint").GetComponent<Text>().text, Does.Contain("Drag outside"));
        DesktopTestAccess.Invoke(ControllerType, "ShowDragHint", controller, true, true);
        Assert.That(surface.GetComponentsInChildren<Graphic>(), Has.Length.EqualTo(1),
            "Dragging must not bring the outer window border back.");
        Assert.That(canvas.Find("Header/Title").GetComponent<Text>().color, Is.EqualTo(Color.white));
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType, true)[0]
            .GetComponent<Image>().color.a, Is.EqualTo(0.3f));
        var expectedPosition = camera.transform.position +
            camera.transform.forward * 1.05f -
            camera.transform.up * 0.04f;
        Assert.That(Vector3.Distance(canvas.position, expectedPosition), Is.LessThan(0.001f));

        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, false);
        Assert.That((bool)ControllerType.GetProperty("isOpenOnLeft").GetValue(controller), Is.True);
        Assert.That((bool)ControllerType.GetProperty("isOpenOnRight").GetValue(controller), Is.False);

        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        Assert.That(canvas.GetComponent<Canvas>().enabled, Is.False);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, false);
        Assert.That((bool)ControllerType.GetProperty("isOpenOnRight").GetValue(controller), Is.True);
    }

    [Test]
    public void FolderWindowRemainsOpenUntilExplicitlyClosed()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = Vector3.zero;
        var folderObject = Child("Folder");
        folderObject.transform.position = Vector3.forward * 5f;
        var folder = folderObject.AddComponent(FolderType);
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);

        DesktopTestAccess.Invoke(ControllerType, "LateUpdate", controller);

        Assert.That((bool)ControllerType.GetProperty("isOpen").GetValue(controller), Is.True);
        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        Assert.That((bool)ControllerType.GetProperty("isOpen").GetValue(controller), Is.False);
    }

    [Test]
    public void LeafFolderUses2DUiEvenWithWorkspaceComponent()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = Vector3.back * 2f;
        var folder = Child("Leaf").AddComponent(FolderType);
        var contents = Child("Contents");
        contents.transform.SetParent(folder.transform);
        var file = Child("Stored File").AddComponent(FileType);
        file.transform.SetParent(contents.transform);
        contents.SetActive(false);
        var workspaceType = Type.GetType("FolderWorkspace, Assembly-CSharp", true);
        var workspace = folder.gameObject.AddComponent(workspaceType);
        var settings = new UnityEditor.SerializedObject(workspace);
        settings.FindProperty("m_Contents").objectReferenceValue = contents;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);

        Assert.That((bool)ControllerType.GetProperty("isOpen").GetValue(controller), Is.True);
        Assert.That(contents.activeSelf, Is.False);
        Assert.That(m_Root.transform.Find("Folder Desktop Canvas/Workspace")
            .GetComponentsInChildren(IconType).Length, Is.EqualTo(1));
        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        Assert.That(m_Root.transform.Find("Folder Desktop Canvas").gameObject.activeSelf, Is.False,
            "Closed desktops must not leave invisible raycast targets.");
    }

    [Test]
    public void NestedFolderClassificationSurvivesMovingContentsToAnotherScene()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = Vector3.back * 2f;
        var outer = Child("Outer").AddComponent(FolderType);
        var outerContents = Child("Outer Contents");
        outerContents.transform.SetParent(outer.transform);
        var inner = Child("Inner").AddComponent(FolderType);
        inner.transform.SetParent(outerContents.transform);
        var innerContents = Child("Inner Contents");
        innerContents.transform.SetParent(inner.transform);
        var leaf = Child("Leaf").AddComponent(FolderType);
        leaf.transform.SetParent(innerContents.transform);
        var file = Child("File").AddComponent(FileType);
        file.transform.SetParent(leaf.transform);
        file.gameObject.SetActive(false);
        innerContents.SetActive(false);
        outerContents.SetActive(false);
        Assert.That((bool)FolderType.GetProperty("hasSubfolders").GetValue(outer), Is.True);
        Assert.That((bool)FolderType.GetProperty("hasSubfolders").GetValue(inner), Is.True);
        Assert.That((bool)FolderType.GetProperty("hasSubfolders").GetValue(leaf), Is.False);
        var workspaceType = Type.GetType("FolderWorkspace, Assembly-CSharp", true);
        var workspace = outer.gameObject.AddComponent(workspaceType);
        var children = (System.Collections.ICollection)DesktopTestAccess.Invoke(workspaceType, "GetSubfolders", workspace);
        Assert.That(children.Count, Is.EqualTo(1));
        inner.transform.SetParent(m_Root.transform, true);
        Assert.That((bool)FolderType.GetProperty("hasSubfolders").GetValue(outer), Is.True,
            "The parent remains enterable after its child is moved into an interior scene.");
    }

    [Test]
    public void OuterFolderDoesNotCountFilesInsideNestedFolder()
    {
        var outerObject = Child("Outer");
        var outer = outerObject.AddComponent(FolderType);
        var innerObject = new GameObject("Inner");
        innerObject.transform.SetParent(outerObject.transform);
        var inner = innerObject.AddComponent(FolderType);
        var fileObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fileObject.transform.SetParent(innerObject.transform);
        fileObject.AddComponent(FileType);

        var outerFiles = (System.Collections.ICollection)FolderType
            .GetProperty("storedFiles").GetValue(outer);
        var innerFiles = (System.Collections.ICollection)FolderType
            .GetProperty("storedFiles").GetValue(inner);

        Assert.That(outerFiles.Count, Is.Zero);
        Assert.That(innerFiles.Count, Is.EqualTo(1));
    }

    [Test]
    public void ConsecutiveOpensShowEveryOwnedFileIncludingInactiveFilesOutsideFolderHierarchy()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 0f, -3f);
        var folderObject = Child("Folder");
        var folder = folderObject.AddComponent(FolderType);
        var controller = m_Root.AddComponent(ControllerType);

        for (var index = 0; index < 4; index++)
        {
            var fileObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fileObject.name = $"File {index}";
            fileObject.transform.SetParent(m_Root.transform);
            var file = fileObject.AddComponent(FileType);
            DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, folder);
            if (index % 2 == 0)
                fileObject.SetActive(false);
        }

        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        Assert.That(canvas.Find("Drag Hint").gameObject.activeSelf, Is.True);
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType, true).Length, Is.EqualTo(4));

        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        Assert.That(canvas.Find("Drag Hint").gameObject.activeSelf, Is.False);
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType, true).Length, Is.EqualTo(4));
    }

    [Test]
    public void InactiveHierarchyFilesFollowTheirNearestFolderWhenReparented()
    {
        var outerObject = Child("Outer");
        var outer = outerObject.AddComponent(FolderType);
        var innerObject = Child("Inner");
        innerObject.transform.SetParent(outerObject.transform);
        var inner = innerObject.AddComponent(FolderType);
        var fileObject = Child("Inactive Report");
        fileObject.SetActive(false);
        fileObject.transform.SetParent(innerObject.transform);
        var file = fileObject.AddComponent(FileType);

        Assert.That(StoredFiles(inner), Is.EqualTo(new[] { file }));
        Assert.That(StoredFiles(outer), Is.Empty);

        fileObject.transform.SetParent(outerObject.transform);

        Assert.That(StoredFiles(inner), Is.Empty);
        Assert.That(StoredFiles(outer), Is.EqualTo(new[] { file }));
    }

    [Test]
    public void ExplicitOwnershipSurvivesDeactivationReenableAndRepeatedReads()
    {
        var folder = Child("Folder").AddComponent(FolderType);
        var file = Child("Report").AddComponent(FileType);
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, folder);
        var version = FolderType.GetProperty("contentsVersion").GetValue(folder);

        file.gameObject.SetActive(false);
        for (var index = 0; index < 3; index++)
        {
            Assert.That(StoredFiles(folder), Is.EqualTo(new[] { file }));
            Assert.That(FolderType.GetProperty("contentsVersion").GetValue(folder), Is.EqualTo(version));
        }

        // Contents must not depend on Awake running again for inactive files.
        DesktopTestAccess.Invoke(FolderType, "OnEnable", folder);
        Assert.That(StoredFiles(folder), Is.EqualTo(new[] { file }));

        var folderState = new UnityEditor.SerializedObject(folder);
        var fileState = new UnityEditor.SerializedObject(file);
        Assert.That(folderState.FindProperty("m_StoredFiles").GetArrayElementAtIndex(0).objectReferenceValue,
            Is.EqualTo(file));
        Assert.That(fileState.FindProperty("m_StoredFolder").objectReferenceValue, Is.EqualTo(folder));
    }

    [Test]
    public void OpenDesktopRefreshesAfterOwnershipTransferAndFileDestruction()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 0f, -3f);
        var outer = Child("Outer").AddComponent(FolderType);
        var innerObject = Child("Inner");
        var inner = innerObject.AddComponent(FolderType);
        var fileObject = Child("Report");
        fileObject.transform.SetParent(innerObject.transform);
        var file = fileObject.AddComponent(FileType);
        var settings = new UnityEditor.SerializedObject(file);
        settings.FindProperty("m_FileName").stringValue = "Quarterly report";
        settings.FindProperty("m_FileType").stringValue = ".pdf";
        settings.ApplyModifiedPropertiesWithoutUndo();
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, inner);
        fileObject.SetActive(false);

        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, inner, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        var title = canvas.Find("Header/Title").GetComponent<Text>();
        Assert.That(title.gameObject.activeSelf, Is.True);
        var icon = canvas.Find("Workspace").GetComponentsInChildren(IconType)[0];
        Assert.That(icon.transform.Find("Name").GetComponent<Text>().text, Is.EqualTo("Quarterly report.pdf"));

        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, outer);
        DesktopTestAccess.Invoke(ControllerType, "LateUpdate", controller);
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType), Is.Empty);
        Assert.That(StoredFiles(inner), Is.Empty);
        Assert.That(StoredFiles(outer), Is.EqualTo(new[] { file }));
        Assert.That(canvas.Find("Workspace/Empty"), Is.Null);

        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, outer, false);
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType).Length, Is.EqualTo(1));
        UnityEngine.Object.DestroyImmediate(fileObject);
        DesktopTestAccess.Invoke(ControllerType, "LateUpdate", controller);
        Assert.That(title.gameObject.activeSelf, Is.True);
        Assert.That(canvas.Find("Workspace").GetComponentsInChildren(IconType).Length, Is.Zero);
    }

    static System.Collections.IEnumerable StoredFiles(Component folder)
    {
        return (System.Collections.IEnumerable)FolderType.GetProperty("storedFiles").GetValue(folder);
    }

    [Test]
    public void CrowdedFolderScrollsToEveryFileWithoutPagesOrOffscreenRaycastTargets()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.transform.position = Vector3.back * 3f;
        var folder = Child("Folder").AddComponent(FolderType);
        for (var i = 0; i < 13; i++)
        {
            var file = Child("Report " + i).AddComponent(FileType);
            DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, folder);
            file.gameObject.SetActive(false);
        }
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        Canvas.ForceUpdateCanvases();
        var viewport = (RectTransform)canvas.Find("Workspace");
        var scroll = viewport.GetComponent<ScrollRect>();
        var content = scroll.content;
        var mask = viewport.GetComponent<RectMask2D>();
        var icons = content.GetComponentsInChildren(IconType);
        Assert.That(icons.Length, Is.EqualTo(13));
        Assert.That(canvas.Find("Page"), Is.Null);
        Assert.That(canvas.Find("Previous Page"), Is.Null);
        Assert.That(canvas.Find("Next Page"), Is.Null);
        Assert.That(canvas.GetComponentsInChildren<Scrollbar>(), Is.Empty);
        Assert.That(content.rect.height, Is.GreaterThan(viewport.rect.height));
        var first = (RectTransform)icons[0].transform;
        var last = (RectTransform)icons[12].transform;
        var firstScreen = RectTransformUtility.WorldToScreenPoint(camera, first.TransformPoint(first.rect.center));
        var lastScreen = RectTransformUtility.WorldToScreenPoint(camera, last.TransformPoint(last.rect.center));
        Assert.That(mask.IsRaycastLocationValid(firstScreen, camera), Is.True);
        Assert.That(mask.IsRaycastLocationValid(lastScreen, camera), Is.False);
        var eventSystem = EventSystem.current;
        var pointer = new PointerEventData(eventSystem) { scrollDelta = new Vector2(0f, -100f) };
        ExecuteEvents.ExecuteHierarchy(icons[0].gameObject, pointer, ExecuteEvents.scrollHandler);
        Canvas.ForceUpdateCanvases();
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0f).Within(0.001f));
        lastScreen = RectTransformUtility.WorldToScreenPoint(camera, last.TransformPoint(last.rect.center));
        Assert.That(mask.IsRaycastLocationValid(lastScreen, camera), Is.True);
        foreach (var icon in icons)
        {
            var rect = (RectTransform)icon.transform;
            Assert.That(-rect.anchoredPosition.y + rect.rect.height, Is.LessThanOrEqualTo(content.rect.height));
            Assert.That(rect.anchoredPosition.x + rect.rect.width, Is.LessThanOrEqualTo(content.rect.width));
        }
        canvas.Find("Header/Maximize").GetComponent<Button>().onClick.Invoke();
        Canvas.ForceUpdateCanvases();
        DesktopTestAccess.Invoke(ControllerType, "LateUpdate", controller);
        Assert.That(scroll.verticalNormalizedPosition, Is.InRange(-0.0001f, 1.0001f));
        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void TutorialIsSharedAcrossFoldersAndControllersAndResetsForANewLaunch()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        var first = Child("First Folder").AddComponent(FolderType);
        var second = Child("Second Folder").AddComponent(FolderType);
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, first, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        Assert.That(canvas.Find("Drag Hint").gameObject.activeSelf, Is.True);
        var firstHeight = ((RectTransform)canvas.Find("Workspace")).rect.height;
        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, second, true);
        DesktopTestAccess.Invoke(ControllerType, "ShowDragHint", controller, true, true);
        Assert.That(canvas.Find("Drag Hint").gameObject.activeSelf, Is.False);
        Assert.That(((RectTransform)canvas.Find("Workspace")).rect.height, Is.GreaterThan(firstHeight));
        Assert.That(canvas.GetComponentsInChildren<Text>(),
            Is.EqualTo(new[] { canvas.Find("Header/Title").GetComponent<Text>() }),
            "Empty folders show only the folder name and window controls after the tutorial.");
        var otherController = Child("Other Desktop").AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", otherController, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", otherController, first, false);
        Assert.That(otherController.transform.Find("Folder Desktop Canvas/Drag Hint").gameObject.activeSelf, Is.False);
        DesktopTestAccess.Invoke(ControllerType, "Close", otherController);
        DesktopTestAccess.Invoke(ControllerType, "ResetTutorial", null);
        DesktopTestAccess.Invoke(ControllerType, "Open", otherController, first, false);
        Assert.That(otherController.transform.Find("Folder Desktop Canvas/Drag Hint").gameObject.activeSelf, Is.True);
    }

    [TestCase(" Mathematics ", "Mathematics")]
    [TestCase("", "Named Folder")]
    public void FolderNameRemainsVisibleAndUpdatesWhenOpeningAnotherFolder(string folderName, string expectedTitle)
    {
        var camera = Child("Camera").AddComponent<Camera>();
        var first = Child("First Folder").AddComponent(FolderType);
        var second = Child("Named Folder").AddComponent(FolderType);
        var settings = new UnityEditor.SerializedObject(second);
        settings.FindProperty("m_FolderName").stringValue = folderName;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, first, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        var header = canvas.Find("Header");
        var title = header.Find("Title").GetComponent<Text>();
        Assert.That(title.gameObject.activeInHierarchy, Is.True);
        Assert.That(title.text, Is.EqualTo("Folder"));

        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, second, false);
        Canvas.ForceUpdateCanvases();
        Assert.That(title.gameObject.activeInHierarchy, Is.True);
        Assert.That(title.text, Is.EqualTo(expectedTitle));
        Assert.That(canvas.Find("Drag Hint").gameObject.activeSelf, Is.False);
        var titleBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(header, title.transform);
        var controlsBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(header, header.Find("Controls"));
        Assert.That(titleBounds.max.x, Is.LessThan(controlsBounds.min.x));
    }

    [Test]
    public void FolderWindowControlsShareOneBackgroundAndHaveNoGaps()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        var folder = Child("Folder").AddComponent(FolderType);
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        var header = canvas.Find("Header");
        Assert.That(canvas.GetComponentsInChildren<Button>().Length, Is.EqualTo(3));
        Assert.That(header.Find("Controls").GetComponent<Image>().color.a, Is.GreaterThan(0f));
        Assert.That(header.GetComponent<Image>().color.a, Is.Zero);
        var names = new[] { "Minimize", "Maximize", "Close" };
        for (var i = 0; i < names.Length; i++)
        {
            var rect = (RectTransform)header.Find(names[i]);
            Assert.That(rect.GetComponent<Button>().colors.normalColor.a, Is.Zero);
            Assert.That(rect.GetComponent<Image>().sprite, Is.Null);
            if (i > 0)
            {
                var previous = (RectTransform)header.Find(names[i - 1]);
                Assert.That(rect.anchoredPosition.x - previous.anchoredPosition.x,
                    Is.EqualTo(previous.rect.width).Within(0.001f));
            }
        }
    }

    [Test]
    public void IconBorderShowsTranslucentHoverAndStrongBluePressWithoutSticking()
    {
        var eventSystem = Child("Events").AddComponent<EventSystem>();
        var workspace = Rect("Workspace", m_Root.transform, new Vector2(300f, 200f));
        var icon = Rect("Icon", workspace, new Vector2(100f, 80f));
        icon.gameObject.AddComponent<Image>();
        var handler = icon.gameObject.AddComponent(IconType);
        DesktopTestAccess.Invoke(IconType, "Initialize", handler, workspace, null, null);
        var pointer = new PointerEventData(eventSystem);
        ((IPointerEnterHandler)handler).OnPointerEnter(pointer);
        var edge = icon.Find("Frame 0").GetComponent<Image>();
        Assert.That(edge.color.a, Is.EqualTo(0.4f).Within(0.001f));
        Assert.That(edge.raycastTarget, Is.False);
        Assert.That(icon.GetComponent<Outline>(), Is.Null);
        ((IPointerDownHandler)handler).OnPointerDown(pointer);
        Assert.That(edge.color.a, Is.GreaterThan(0.9f));
        Assert.That(edge.color.b, Is.GreaterThan(edge.color.r));
        Assert.That(edge.rectTransform.rect.height, Is.EqualTo(4f));
        Assert.That(icon.GetComponent<Image>().color.a, Is.EqualTo(0.65f));
        ((IPointerUpHandler)handler).OnPointerUp(pointer);
        Assert.That(edge.color.a, Is.EqualTo(0.4f).Within(0.001f));
        ((IPointerExitHandler)handler).OnPointerExit(pointer);
        Assert.That(edge.color.a, Is.Zero);
        Assert.That(icon.GetComponent<Image>().color.a, Is.EqualTo(0.3f));
        ((IPointerEnterHandler)handler).OnPointerEnter(pointer);
        icon.gameObject.SetActive(false);
        DesktopTestAccess.Invoke(IconType, "OnDisable", handler);
        icon.gameObject.SetActive(true);
        Assert.That(edge.color.a, Is.Zero);
    }

    [Test]
    public void GlassFolderRendersModelArtworkAndKeepsNamesBelowIcons()
    {
        var camera = Child("Camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.transform.position = Vector3.back * 3f;
        camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.35f, 0.43f, 0.5f);
        var folder = Child("Folder").AddComponent(FolderType);
        var folderSettings = new UnityEditor.SerializedObject(folder);
        folderSettings.FindProperty("m_FolderName").stringValue = "Documents";
        folderSettings.ApplyModifiedPropertiesWithoutUndo();
        var names = new[] { "ShakespeareLiteratureEssay", "MathematicsCore2019", "QuarterlyBudget",
            "PreCalculusNotes", "ProjectReference", "ExpenseReport" };
        var types = new[] { "docx", "pdf", "xlsx" };
        for (var i = 0; i < names.Length; i++)
        {
            var file = Child(names[i]).AddComponent(FileType);
            var settings = new UnityEditor.SerializedObject(file);
            settings.FindProperty("m_FileName").stringValue = names[i];
            settings.FindProperty("m_FileType").stringValue = types[i % 3];
            settings.ApplyModifiedPropertiesWithoutUndo();
            DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, folder);
            file.gameObject.SetActive(false);
        }
        var controller = m_Root.AddComponent(ControllerType);
        DesktopTestAccess.Invoke(ControllerType, "SetAnchors", controller, null, null, camera);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        DesktopTestAccess.Invoke(ControllerType, "Close", controller);
        DesktopTestAccess.Invoke(ControllerType, "Open", controller, folder, true);
        var canvas = m_Root.transform.Find("Folder Desktop Canvas");
        Assert.That(canvas.Find("Drag Hint").gameObject.activeSelf, Is.False);
        foreach (var child in canvas.GetComponentsInChildren<Transform>())
            child.gameObject.layer = 30;
        Canvas.ForceUpdateCanvases();
        Assert.That(canvas.Find("Desktop").GetComponent<Image>().color.a, Is.Zero);
        var icons = canvas.Find("Workspace").GetComponentsInChildren(IconType);
        Assert.That(icons.Length, Is.EqualTo(6));
        foreach (var icon in icons)
        {
            Assert.That(icon.GetComponent<Image>().raycastTarget, Is.True);
            var label = icon.transform.Find("Name").GetComponent<Text>();
            var artwork = icon.transform.Find("File/Artwork").GetComponent<Image>();
            Assert.That(label.color, Is.EqualTo(Color.white));
            Assert.That(artwork.sprite, Is.Not.Null);
            Assert.That(artwork.raycastTarget, Is.False);
            Assert.That(label.preferredHeight, Is.LessThanOrEqualTo(label.rectTransform.rect.height),
                "The filename must not be clipped by the larger artwork.");
            var labelCorners = new Vector3[4];
            var artworkCorners = new Vector3[4];
            label.rectTransform.GetWorldCorners(labelCorners);
            artwork.rectTransform.GetWorldCorners(artworkCorners);
            Assert.That(icon.transform.InverseTransformPoint(labelCorners[1]).y,
                Is.LessThan(icon.transform.InverseTransformPoint(artworkCorners[0]).y));
        }
        var target = new RenderTexture(1440, 1000, 24);
        var image = new Texture2D(1440, 1000, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        camera.targetTexture = target;
        try
        {
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            var white = 0;
            var blue = 0;
            var red = 0;
            foreach (var pixel in image.GetPixels())
            {
                if (Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b)) > 0.7f) white++;
                if (pixel.b > pixel.r + 0.3f && pixel.b > pixel.g + 0.15f) blue++;
                if (pixel.r > pixel.g + 0.3f && pixel.r > pixel.b + 0.15f) red++;
            }
            Assert.That(white, Is.GreaterThan(2000), "White labels and document pages must render.");
            Assert.That(blue, Is.GreaterThan(300), "Word artwork must render.");
            Assert.That(red, Is.GreaterThan(300), "PDF artwork must render.");
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }

    [Test]
    public void DraggedIconsStayInsideDesktopWorkspace()
    {
        var eventSystem = Child("Event System").AddComponent<EventSystem>();
        var canvas = Child("Canvas").AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var workspace = Rect("Workspace", canvas.transform, new Vector2(300f, 200f));
        var icon = Rect("Icon", workspace, new Vector2(100f, 80f));
        var drag = icon.gameObject.AddComponent(IconType);
        DesktopTestAccess.Invoke(IconType, "Initialize", drag, workspace, null, null);
        var pointer = new PointerEventData(eventSystem) { position = new Vector2(10f, 10f) };

        ((IBeginDragHandler)drag).OnBeginDrag(pointer);
        Assert.That(workspace.Find("Drag Origin " + drag.GetInstanceID()), Is.Not.Null);
        pointer.position = new Vector2(1000f, 1000f);
        ((IDragHandler)drag).OnDrag(pointer);
        ((IEndDragHandler)drag).OnEndDrag(pointer);
        Assert.That(workspace.Find("Drag Origin " + drag.GetInstanceID()), Is.Null);

        Assert.That(icon.anchoredPosition.x, Is.InRange(0f, 200f));
        Assert.That(icon.anchoredPosition.y, Is.InRange(-120f, 0f));
    }

    [Test]
    public void DirectRaycastFindsFolderWhenXriHasNoCachedHit()
    {
        var folderObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        folderObject.transform.SetParent(m_Root.transform);
        folderObject.transform.position = Vector3.forward * 2f;
        var folder = folderObject.AddComponent(FolderType);
        var rayObject = Child("Left Ray Interactor");
        var ray = rayObject.AddComponent<XRRayInteractor>();
        ray.maxRaycastDistance = 10f;
        ray.raycastMask = Physics.DefaultRaycastLayers;
        Physics.SyncTransforms();

        var result = DesktopTestAccess.Invoke(
            ControllerType,
            "FindPointedFolder",
            null,
            ray,
            (IXRRayProvider)ray);

        Assert.That(result, Is.SameAs(folder));
    }

    [Test]
    public void DisabledRayCannotOpenFolder()
    {
        var folderObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        folderObject.transform.SetParent(m_Root.transform);
        folderObject.transform.position = Vector3.forward * 2f;
        folderObject.AddComponent(FolderType);
        var ray = Child("Left Ray Interactor").AddComponent<XRRayInteractor>();
        ray.maxRaycastDistance = 10f;
        ray.enabled = false;
        Physics.SyncTransforms();

        Assert.That(DesktopTestAccess.Invoke(ControllerType, "FindPointedFolder", null,
            ray, (IXRRayProvider)ray), Is.Null);
    }

    [Test]
    public void HandsNearFarInteractorIsRecognizedAsPointingRay()
    {
        var rayObject = Child("Left Near-Far Interactor");
        rayObject.SetActive(false);
        var ray = rayObject.AddComponent<NearFarInteractor>();
        ray.handedness = InteractorHandedness.Left;

        Assert.That(ray, Is.InstanceOf<IXRRayProvider>());
        Assert.That((bool)DesktopTestAccess.Invoke(
            ControllerType, "IsRayForHand", null, ray, true), Is.True);
        Assert.That((bool)DesktopTestAccess.Invoke(
            ControllerType, "IsRayForHand", null, ray, false), Is.False);
    }

    GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(m_Root.transform, false);
        return child;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = size;
        return rect;
    }
}
