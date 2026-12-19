using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class LevelOneTests
{
    static readonly Type OrdersType = Type.GetType("LevelOneOrders, Assembly-CSharp", true);
    static readonly Type TutorialType = Type.GetType("LevelOneTutorial, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type WorkspaceType = Type.GetType("FolderWorkspace, Assembly-CSharp", true);
    GameObject m_Root;

    [TearDown]
    public void TearDown()
    {
        if (m_Root != null)
            Object.DestroyImmediate(m_Root);
    }

    [Test]
    public void OrdersAdvanceOneAtATimeAndOnlyCountCompletedCorrectStorage()
    {
        m_Root = new GameObject("Order Tests");
        var camera = Child("Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        var hudObject = Child("HUD");
        hudObject.SetActive(false);
        var hud = hudObject.AddComponent(HudType);
        var target = Child("Destination").AddComponent(FolderType);
        var wrong = Child("Wrong Folder").AddComponent(FolderType);
        var orders = m_Root.AddComponent(OrdersType);
        var files = new Component[3];
        var settings = new SerializedObject(orders);
        settings.FindProperty("m_Hud").objectReferenceValue = hud;
        settings.FindProperty("m_MinimumOrderDisplayTime").floatValue = 0f;
        var list = settings.FindProperty("m_Orders");
        list.arraySize = 3;
        for (var index = 0; index < 3; index++)
        {
            files[index] = Child($"File {index}").AddComponent(FileType);
            var fileSettings = new SerializedObject(files[index]);
            fileSettings.FindProperty("m_CorrectFolder").objectReferenceValue = target;
            fileSettings.ApplyModifiedPropertiesWithoutUndo();
            var order = list.GetArrayElementAtIndex(index);
            order.FindPropertyRelative("instruction").stringValue = $"Order {index + 1}";
            order.FindPropertyRelative("files").arraySize = 1;
            order.FindPropertyRelative("files").GetArrayElementAtIndex(0).objectReferenceValue = files[index];
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        DesktopTestAccess.Invoke(OrdersType, "Start", orders);
        Assert.That(m_Root.transform.Find("Current Order"), Is.Null);
        Assert.That(ObjectiveText(orders), Does.Contain("Order 1"));
        Store(files[0], wrong, true);
        DesktopTestAccess.Invoke(OrdersType, "Update", orders);
        Assert.That(Index(orders), Is.Zero);
        Store(files[0], target, false);
        DesktopTestAccess.Invoke(OrdersType, "Update", orders);
        Assert.That(Index(orders), Is.Zero, "Intermediate orders still wait for completed storage.");
        Store(files[1], target, true);
        Store(files[0], target, true);
        DesktopTestAccess.Invoke(OrdersType, "Update", orders);
        Assert.That(Index(orders), Is.EqualTo(1));
        settings.Update();
        settings.FindProperty("m_MinimumOrderDisplayTime").floatValue = 3f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        DesktopTestAccess.Invoke(OrdersType, "Update", orders);
        Assert.That(Index(orders), Is.EqualTo(1), "An intermediate pre-sorted order retains its reading time.");
        settings.Update();
        settings.FindProperty("m_MinimumOrderDisplayTime").floatValue = 0f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        DesktopTestAccess.Invoke(OrdersType, "Update", orders);
        Assert.That(Index(orders), Is.EqualTo(2));
        Assert.That(ObjectiveText(orders), Does.Contain("Order 3"));
        Assert.That((bool)OrdersType.GetProperty("isComplete").GetValue(orders), Is.False);
    }

    [Test]
    public void OpeningWorkspaceRevealsPhysicalContentsWithoutResettingThem()
    {
        m_Root = new GameObject("Workspace Test");
        var folder = Child("Math").AddComponent(FolderType);
        var contents = Child("Contents");
        contents.transform.SetParent(folder.transform);
        var file = new GameObject("Notes");
        file.transform.SetParent(contents.transform);
        var fileItem = file.AddComponent(FileType);
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", fileItem, folder);
        file.SetActive(false);
        var subfolder = new GameObject("Documents");
        subfolder.transform.SetParent(contents.transform);
        subfolder.AddComponent(FolderType);
        contents.SetActive(false);
        var workspace = folder.gameObject.AddComponent(WorkspaceType);
        var settings = new SerializedObject(workspace);
        settings.FindProperty("m_Contents").objectReferenceValue = contents;
        settings.ApplyModifiedPropertiesWithoutUndo();
        DesktopTestAccess.Invoke(WorkspaceType, "Reveal", workspace);
        Assert.That(file.activeInHierarchy, Is.True);
        file.transform.SetParent(m_Root.transform, true);
        file.transform.localPosition = Vector3.right * 2f;
        DesktopTestAccess.Invoke(WorkspaceType, "Reveal", workspace);
        Assert.That(file.transform.localPosition, Is.EqualTo(Vector3.right * 2f));
    }

    [Test]
    public void SavedSceneContainsOrdersAndInteractionFeaturesButNoEmbeddedTutorial()
    {
        const string path = "Assets/Scenes/level one.unity";
        var scene = SceneManager.GetSceneByPath(path);
        var opened = !scene.isLoaded;
        if (opened)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var files = Components(scene, FileType);
            var folders = Components(scene, FolderType);
            Assert.That(files.Count, Is.EqualTo(12));
            Assert.That(folders.Count, Is.EqualTo(37));
            Assert.That(Components(scene, HudType).Count, Is.EqualTo(1));
            Assert.That(Components(scene, TutorialType), Is.Empty);
            Assert.That(Components(scene, typeof(UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning.SnapTurnProvider)).Count,
                Is.GreaterThanOrEqualTo(1));
            var orders = Components(scene, OrdersType);
            Assert.That(orders.Count, Is.EqualTo(1));
            var settings = new SerializedObject(orders[0]);
            Assert.That(settings.FindProperty("m_FirstOrderDelay").floatValue, Is.EqualTo(2f));
            Assert.That(settings.FindProperty("m_GreetingSubtitle").stringValue,
                Is.EqualTo("Hi Agent, Could you help me organize my computer?"));
            Assert.That(settings.FindProperty("m_NextChapter").objectReferenceValue, Is.Not.Null);
            var hudSettings = new SerializedObject(Components(scene, HudType)[0]);
            var material = hudSettings.FindProperty("m_DialogueSubtitleMaterial").objectReferenceValue as Material;
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("UI/NoZTest"));
            var list = settings.FindProperty("m_Orders");
            Assert.That(list.arraySize, Is.EqualTo(3));
            Assert.That(list.GetArrayElementAtIndex(0).FindPropertyRelative("files").arraySize, Is.EqualTo(1));
            Assert.That(list.GetArrayElementAtIndex(1).FindPropertyRelative("files").arraySize, Is.EqualTo(3));
            Assert.That(list.GetArrayElementAtIndex(2).FindPropertyRelative("files").arraySize, Is.EqualTo(2));
            var subtitles = new[]
            {
                "First, put my Shakespeare essay in the English folder.",
                "Now sort the files in Math by type.",
                "Oh, and delete both screenshots on my desktop."
            };
            var bank = Resources.Load<ScriptableObject>("Desktop Audio");
            Assert.That(bank, Is.Not.Null);
            for (var index = 0; index < list.arraySize; index++)
            {
                var line = list.GetArrayElementAtIndex(index).FindPropertyRelative("subtitle").stringValue;
                Assert.That(line, Is.EqualTo(subtitles[index]));
                var voice = (AudioClip)DesktopTestAccess.Invoke(bank.GetType(), "VoiceFor", bank, line);
                Assert.That(voice, Is.Not.Null, line);
                Assert.That(voice.name, Is.EqualTo($"L1_Order{index + 1}_Daughter"));
            }
            var destinations = new Dictionary<string, string>
            {
                { "ShakespeareLitEssay.docx", "English" }, { "Pre-Cal Notes.docx", "Documents" },
                { "MathematicsCore2019.pdf", "PDFs" }, { "3rdMTPresentation.pptx", "PPTs" }
            };
            foreach (var file in files)
            {
                var fileSettings = new SerializedObject(file);
                var destination = (Component)fileSettings.FindProperty("m_CorrectFolder").objectReferenceValue;
                if (file.name.EndsWith(".png"))
                    Assert.That(destination, Is.Null);
                else if (file.name.EndsWith(".exe") || file.name.EndsWith(".txt"))
                    Assert.That(fileSettings.FindProperty("m_StoredFolder").objectReferenceValue, Is.Not.Null);
                else
                {
                    Assert.That(destination, Is.Not.Null);
                    Assert.That(destination.name, Is.EqualTo(destinations[file.name]));
                    Assert.That(file.GetComponent<Rigidbody>().collisionDetectionMode,
                        Is.EqualTo(CollisionDetectionMode.ContinuousDynamic));
                }
            }
            foreach (var folder in folders)
            {
                Assert.That(folder.transform.Find(folder.name == "This Computer" ? "Screen" : "Folder Visual"), Is.Not.Null);
                var origin = (Vector3)FolderType.GetProperty("suctionPoint").GetValue(folder);
                var aim = (Quaternion)FolderType.GetProperty("suctionRotation").GetValue(folder);
                bool InRange(Vector3 offset) => (bool)DesktopTestAccess.Invoke(FolderType,
                    "ContainsInSuctionVolume", folder, origin + aim * offset);
                Assert.That(InRange(Vector3.forward * 0.8f), Is.True, folder.name);
                Assert.That(InRange(Vector3.forward), Is.False, folder.name);
                Assert.That(InRange(new Vector3(0.5f, 0f, 0.8f)), Is.False, folder.name);
            }
            foreach (var workspace in Components(scene, WorkspaceType))
            {
                var contents = (GameObject)new SerializedObject(workspace).FindProperty("m_Contents").objectReferenceValue;
                Assert.That(contents.activeSelf, Is.False);
                Assert.That(contents.transform.parent, Is.EqualTo(workspace.transform));
            }
            Assert.That(EditorBuildSettings.scenes[0].path, Is.EqualTo("Assets/Scenes/tutorial.unity"));
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(m_Root.transform, false);
        return child;
    }

    static void Store(Component file, Component folder, bool finished)
    {
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, folder);
        file.gameObject.SetActive(!finished);
    }

    static int Index(Component orders) => (int)OrdersType.GetProperty("currentOrderIndex").GetValue(orders);

    static string ObjectiveText(Component orders)
    {
        var hud = new SerializedObject(orders).FindProperty("m_Hud").objectReferenceValue;
        return (string)HudType.GetProperty("objectives").GetValue(hud);
    }

    static List<Component> Components(Scene scene, Type type)
    {
        var result = new List<Component>();
        foreach (var root in scene.GetRootGameObjects())
            result.AddRange(root.GetComponentsInChildren(type, true));
        return result;
    }
}
