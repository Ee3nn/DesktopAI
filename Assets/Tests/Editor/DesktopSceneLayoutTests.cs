using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class DesktopSceneLayoutTests
{
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type BoundaryType = Type.GetType("AdaptivePlaneBoundary, Assembly-CSharp", true);

    [Test]
    public void FolderLayoutsUseTheWholeAddressAndRepeatRegardlessOfVisitOrder()
    {
        var layout = Type.GetType("DesktopFileLayout, Assembly-CSharp", true);
        var floor = new Bounds(Vector3.zero, new Vector3(14f, 0f, 14f));
        var spawn = new Vector3(0f, 0f, -3f);
        var exit = new Vector3(-5.8f, 0.03f, 3.844f);
        Vector3[] Plan(string level, string path) => (Vector3[])DesktopTestAccess.Invoke(layout,
            "FolderPositions", null, $"Assets/Scenes/level {level}.unity", path, floor, spawn, exit, 5);

        const string programs = "This Computer/C:/Program Files";
        var first = Plan("one", programs);
        Assert.That(Plan("one", "This Computer/D:/Program Files"), Is.Not.EquivalentTo(first),
            "Same leaf and child count, different parent.");
        Assert.That(Plan("two", programs), Is.Not.EquivalentTo(first),
            "Different desktops must vary the actual positions, not just permute their labels.");
        Assert.That(Plan("one", programs), Is.EqualTo(first));

        foreach (var level in new[] { "one", "two", "three" })
        foreach (var path in new[] { "This Computer/C:/User", programs })
        {
            var points = Plan(level, path);
            for (var i = 0; i < points.Length; i++)
            {
                var point = points[i];
                Assert.That(point.x, Is.InRange(floor.min.x + 1.49f, floor.max.x - 1.49f));
                Assert.That(point.z, Is.InRange(spawn.z + 2.99f, floor.max.z - 1.49f));
                Assert.That(Distance(point, exit), Is.GreaterThanOrEqualTo(2.24f));
                var direction = Vector3.ProjectOnPlane(point - spawn, Vector3.up);
                Assert.That(Vector3.Angle(Vector3.forward, direction), Is.LessThan(40f));
                for (var j = 0; j < i; j++)
                {
                    Assert.That(Distance(point, points[j]), Is.GreaterThanOrEqualTo(2.5f), level + ": " + path);
                    var other = Vector3.ProjectOnPlane(points[j] - spawn, Vector3.up);
                    Assert.That(Vector3.Angle(direction, other), Is.GreaterThan(5f), "Keep icons in separate sightlines.");
                }
            }
        }
    }

    [TestCase("Assets/Scenes/level one.unity")]
    [TestCase("Assets/Scenes/level two.unity")]
    [TestCase("Assets/Scenes/level three.unity")]
    public void SharedComputerHasExactlyTheRequestedPathsAndKinds(string path)
    {
        var scene = SceneManager.GetSceneByPath(path);
        var opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            const string computer = "Desktop/This Computer";
            const string c = computer + "/C:";
            const string d = computer + "/D:";
            const string wechat = c + "/Program Files/Wechat";
            const string history = wechat + "/userdata/chat-history";
            const string minecraft = d + "/Microsoft Games/Minecraft";
            var expected = new List<string>();
            void Children(string parent, params string[] children)
            {
                foreach (var child in children)
                    expected.Add(parent + "/" + child + (child.Contains(".") ? " file" : " folder"));
            }
            Children("Desktop", "This Computer", "Schoolwork", "Screenshot 2026-12-1 221603.png", "Screenshot 2026-12-4 083435.png");
            expected.Add("Desktop/Trash Bin bin");
            Children("Desktop/Schoolwork", "English", "Math", "ShakespeareLitEssay.docx");
            Children("Desktop/Schoolwork/Math", "Documents", "PDFs", "PPTs", "Pre-Cal Notes.docx", "3rdMTPresentation.pptx", "MathematicsCore2019.pdf");
            Children(computer, "C:", "D:");
            Children(c, "User", "Windows", "Program Files");
            Children(c + "/User", "Desktop", "Documents", "Pictures", "Music", "Downloads");
            Children(c + "/Program Files", "Chrome", "Wechat", "Microsoft Office", "Windows Defender", "Windows Powershell");
            Children(wechat, "wechat.exe", "uninst.exe", "userdata");
            Children(wechat + "/userdata", "chat-history", "pictures", "files");
            Children(history, "September", "October", "November");
            Children(history + "/November", "25th");
            Children(history + "/November/25th", "Mom.txt", "Dad.txt", "Jason.txt");
            Children(d, "Program Files", "SteamLibrary", "Microsoft Games");
            Children(d + "/Microsoft Games", "Minecraft");
            Children(minecraft, "launcher.exe", "skins", "playerdata", "mods");

            var actual = new List<string>();
            var binType = Type.GetType("RecycleBin, Assembly-CSharp", true);
            foreach (var root in scene.GetRootGameObjects())
            foreach (var type in new[] { FolderType, FileType, binType })
            foreach (var item in root.GetComponentsInChildren(type, true))
            {
                var name = item.name;
                for (var t = item.transform.parent; t != null; t = t.parent)
                    if (t.GetComponent(FolderType) != null) name = t.name + "/" + name;
                actual.Add("Desktop/" + name + (type == FileType ? " file" : type == binType ? " bin" : " folder"));
                if (type == FolderType)
                {
                    Assert.That(FolderType.GetProperty("folderName").GetValue(item), Is.EqualTo(item.name));
                    Assert.That(FolderType.GetProperty("isDesktopShortcut").GetValue(item), Is.EqualTo(name == "This Computer/C:/User/Desktop"));
                }
            }
            Assert.That(actual, Is.EquivalentTo(expected));
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    [TestCase("Assets/Scenes/level one.unity")]
    [TestCase("Assets/Scenes/level two.unity")]
    [TestCase("Assets/Scenes/level three.unity")]
    public void DesktopFoldersLineUpBetweenComputerAndBinAtTheFarEdge(string path)
    {
        var scene = SceneManager.GetSceneByPath(path);
        var opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var folders = new List<Component>();
            Component ground = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                folders.AddRange(root.GetComponentsInChildren(FolderType));
                if (ground == null) ground = root.GetComponentInChildren(BoundaryType);
            }
            var floor = ground.GetComponent<Renderer>().bounds;
            var computer = ground.transform.Find("This Computer");
            var bin = ground.transform.Find("Trash Bin");
            Assert.That(computer.position.x - floor.min.x, Is.InRange(0.7f, 1.2f));
            Assert.That(floor.max.x - bin.position.x, Is.InRange(0.7f, 1.2f));
            Assert.That(floor.max.z - computer.position.z, Is.InRange(0.7f, 1.2f));
            Assert.That(bin.position.z, Is.EqualTo(computer.position.z).Within(0.05f));
            folders.RemoveAll(folder => folder.transform == computer);
            Assert.That(folders.ConvertAll(folder => folder.name), Is.EquivalentTo(new[] { "Schoolwork" }));
            foreach (var folder in folders)
            {
                Assert.That(folder.transform.position.x, Is.InRange(computer.position.x + 1f, bin.position.x - 1f));
                Assert.That(folder.transform.position.z, Is.EqualTo(computer.position.z).Within(0.05f));
            }
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    [TestCase("Assets/Scenes/level one.unity")]
    [TestCase("Assets/Scenes/level two.unity")]
    [TestCase("Assets/Scenes/level three.unity")]
    [TestCase("Assets/Scenes/MainFunctions.unity")]
    public void SavedFilesHaveThreeMetersOfFolderClearanceAndStayOnTheDesktop(string path)
    {
        var scene = SceneManager.GetSceneByPath(path);
        var alreadyOpen = scene.isLoaded;
        if (!alreadyOpen) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var files = new List<Component>();
            var folders = new List<Component>();
            Component ground = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                files.AddRange(root.GetComponentsInChildren(FileType, true));
                folders.AddRange(root.GetComponentsInChildren(FolderType, true));
                if (ground == null) ground = root.GetComponentInChildren(BoundaryType);
            }
            Assert.That(files, Is.Not.Empty);
            // Room contents are scattered at entry, not positioned on the desktop floor.
            files.RemoveAll(file => file.GetComponentInParent(FolderType) != null ||
                (bool)FileType.GetProperty("isStored").GetValue(file));
            Assert.That(ground, Is.Not.Null);
            var bounds = ground.GetComponent<Renderer>().bounds;
            foreach (var file in files)
            {
                var point = file.transform.position;
                Assert.That(point.x, Is.InRange(bounds.min.x + 0.9f, bounds.max.x - 0.9f), file.name);
                Assert.That(point.z, Is.InRange(bounds.min.z + 0.9f, bounds.max.z - 0.9f), file.name);
                var context = file.GetComponentInParent(FolderType);
                foreach (var folder in folders)
                {
                    var parent = folder.transform.parent == null ? null : folder.transform.parent.GetComponentInParent(FolderType);
                    if (parent != context) continue;
                    Assert.That(Distance(point, folder.transform.position), Is.GreaterThanOrEqualTo(2.999f),
                        file.name + " must start farther away from " + folder.name);
                }
                foreach (var other in files)
                    if (file != other && other.GetComponentInParent(FolderType) == context)
                        Assert.That(Distance(point, other.transform.position), Is.GreaterThanOrEqualTo(1.299f));
            }
        }
        finally { if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true); }
    }

    static float Distance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
