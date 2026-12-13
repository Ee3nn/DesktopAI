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
