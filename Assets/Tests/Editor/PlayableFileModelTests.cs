using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

public sealed class PlayableFileModelTests
{
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);

    [TestCase("Word", "docx")]
    [TestCase("PDF", "pdf")]
    [TestCase("PPT", "pptx")]
    [TestCase("Picture", "png")]
    public void PlayablePrefabsKeepInteractionsAndFitTheNewModel(string name, string extension)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + name + " File.prefab");
        var original = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/File.prefab");
        Assert.That(prefab, Is.Not.Null);
        Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Variant));
        var mesh = prefab.GetComponent<MeshFilter>().sharedMesh;
        var collider = prefab.GetComponent<BoxCollider>();
        Assert.That(mesh.isReadable, Is.True, "Suction deformation must be able to access the full icon mesh.");
        Assert.That(mesh.bounds.center.sqrMagnitude, Is.LessThan(0.000001f));
        Assert.That(mesh.bounds.size.y * prefab.transform.localScale.y, Is.InRange(0.48f, 0.52f));
        Assert.That(mesh.bounds.size.x * prefab.transform.localScale.x, Is.InRange(0.35f, 0.5f));
        Assert.That(mesh.bounds.size.z * prefab.transform.localScale.z, Is.LessThan(0.1f));
        Assert.That(collider.center, Is.EqualTo(mesh.bounds.center));
        Assert.That(collider.size.x, Is.EqualTo(mesh.bounds.size.x).Within(0.0001f));
        Assert.That(collider.size.y, Is.EqualTo(mesh.bounds.size.y).Within(0.0001f));
        Assert.That(collider.size.z, Is.GreaterThanOrEqualTo(mesh.bounds.size.z));
        Assert.That(collider.size.z * prefab.transform.localScale.z, Is.InRange(0.07f, 0.09f));
        Assert.That(prefab.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(1),
            "The root suction lattice must control all geometry, not leave child letter meshes behind.");
        Assert.That(mesh.subMeshCount, Is.GreaterThanOrEqualTo(5));
        Assert.That(prefab.GetComponent<MeshRenderer>().sharedMaterials.Length, Is.EqualTo(mesh.subMeshCount));
        var grab = prefab.GetComponent<XRGrabInteractable>();
        var originalGrab = original.GetComponent<XRGrabInteractable>();
        Assert.That(grab.movementType, Is.EqualTo(originalGrab.movementType));
        Assert.That(grab.useDynamicAttach, Is.EqualTo(originalGrab.useDynamicAttach));
        Assert.That(grab.throwOnDetach, Is.EqualTo(originalGrab.throwOnDetach));
        Assert.That(prefab.GetComponent<Rigidbody>().mass, Is.EqualTo(original.GetComponent<Rigidbody>().mass));
        Assert.That(FileType.GetProperty("fileType").GetValue(prefab.GetComponent(FileType)), Is.EqualTo(extension));
        Assert.That(original.GetComponent<BoxCollider>().size, Is.EqualTo(Vector3.one),
            "Other file formats must keep their original block geometry.");
    }

    [TestCase("doc", "Word File.prefab")]
    [TestCase(" .DOCX ", "Word File.prefab")]
    [TestCase("PDF", "PDF File.prefab")]
    [TestCase("png", "Picture File.prefab")]
    [TestCase("JPEG", "Picture File.prefab")]
    [TestCase(".jpg", "Picture File.prefab")]
    [TestCase("pptx", "PPT File.prefab")]
    [TestCase("PPT", "PPT File.prefab")]
    [TestCase("txt", "Text File.prefab")]
    [TestCase(".TXT", "Text File.prefab")]
    public void SceneAuthoringUsesTheRightPlayablePrefab(string type, string filename)
    {
        var setup = Type.GetType("FileModelSetup, Assembly-CSharp-Editor", true);
        Assert.That(setup.GetMethod("PrefabPath").Invoke(null, new object[] { type }),
            Is.EqualTo("Assets/Prefabs/" + filename));
    }

    [Test]
    public void CustomExecutableAndTextPlayableModelsApplyOnlyToMatchingSharedDriveFiles()
    {
        var setup = Type.GetType("FileModelSetup, Assembly-CSharp-Editor", true);
        var byFile = setup.GetMethod("PrefabPathForFile");
        Assert.That(byFile.Invoke(null, new object[] { "exe", "launcher" }),
            Is.EqualTo("Assets/Prefabs/Minecraft Launcher File.prefab"));
        Assert.That(byFile.Invoke(null, new object[] { "exe", "wechat" }),
            Is.EqualTo("Assets/Prefabs/WeChat File.prefab"));
        Assert.That(byFile.Invoke(null, new object[] { "exe", "uninst" }),
            Is.EqualTo("Assets/Prefabs/Uninstall File.prefab"));
        Assert.That(byFile.Invoke(null, new object[] { "exe", "other" }),
            Is.EqualTo("Assets/Prefabs/File.prefab"));
        Assert.That(byFile.Invoke(null, new object[] { "txt", "Jason" }),
            Is.EqualTo("Assets/Prefabs/Text File.prefab"));

        var textPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Text File.prefab");
        var minecraftPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Minecraft Launcher File.prefab");
        var wechatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/WeChat File.prefab");
        var uninstallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Uninstall File.prefab");
        foreach (var prefab in new[] { textPrefab, minecraftPrefab, wechatPrefab, uninstallPrefab })
        {
            Assert.That(prefab, Is.Not.Null);
            Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Variant));
        }

        var textMesh = textPrefab.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(textMesh.isReadable, Is.True);
        Assert.That(textMesh.subMeshCount, Is.EqualTo(4));
        Assert.That(textMesh.bounds.size.y * textPrefab.transform.localScale.y, Is.InRange(0.48f, 0.52f));

        var mcMesh = minecraftPrefab.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(mcMesh.isReadable, Is.True);
        Assert.That(mcMesh.subMeshCount, Is.EqualTo(3));
        Assert.That(mcMesh.bounds.size.x * minecraftPrefab.transform.localScale.x, Is.InRange(0.38f, 0.42f));
        Assert.That(mcMesh.bounds.size.y * minecraftPrefab.transform.localScale.y, Is.InRange(0.38f, 0.42f));
        Assert.That(mcMesh.bounds.size.z * minecraftPrefab.transform.localScale.z, Is.InRange(0.38f, 0.42f));

        var wechatMesh = wechatPrefab.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(wechatMesh.isReadable, Is.True);
        Assert.That(wechatMesh.subMeshCount, Is.EqualTo(3));
        Assert.That(wechatMesh.bounds.size.x * wechatPrefab.transform.localScale.x, Is.InRange(0.39f, 0.44f));
        Assert.That(wechatMesh.bounds.size.y * wechatPrefab.transform.localScale.y, Is.InRange(0.39f, 0.44f));

        var uninstallMesh = uninstallPrefab.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(uninstallMesh.isReadable, Is.True);
        Assert.That(uninstallMesh.subMeshCount, Is.EqualTo(3));
        Assert.That(uninstallMesh.bounds.size.y * uninstallPrefab.transform.localScale.y, Is.InRange(0.41f, 0.46f));
        Assert.That(uninstallMesh.bounds.size.x * uninstallPrefab.transform.localScale.x, Is.InRange(0.36f, 0.43f));
        Assert.That(uninstallMesh.bounds.size.z * uninstallPrefab.transform.localScale.z, Is.InRange(0.36f, 0.43f));

        var drive = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Shared Computer Drive.prefab");
        Assert.That(drive, Is.Not.Null);
        var txtCount = 0;
        var launcherFound = false;
        var wechatFound = false;
        var uninstFound = false;
        foreach (Component file in drive.GetComponentsInChildren(FileType, true))
        {
            var mesh = file.GetComponent<MeshFilter>().sharedMesh;
            if (file.name is "Mom.txt" or "Dad.txt" or "Jason.txt")
            {
                Assert.That(mesh, Is.SameAs(textMesh), file.name + " must use the Text 3D icon.");
                txtCount++;
            }
            else if (file.name == "launcher.exe")
            {
                Assert.That(mesh, Is.SameAs(mcMesh), "launcher.exe must use the Minecraft grass-block 3D icon.");
                launcherFound = true;
            }
            else if (file.name == "wechat.exe")
            {
                Assert.That(mesh, Is.SameAs(wechatMesh), "wechat.exe must use the WeChat 3D icon.");
                wechatFound = true;
            }
            else if (file.name == "uninst.exe")
            {
                Assert.That(mesh, Is.SameAs(uninstallMesh), "uninst.exe must use the Uninstall 3D icon.");
                uninstFound = true;
            }
        }
        Assert.That(txtCount, Is.EqualTo(3));
        Assert.That(launcherFound, Is.True);
        Assert.That(wechatFound, Is.True);
        Assert.That(uninstFound, Is.True);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (Application.isPlaying) yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator SavedFilesKeepModelsAndOwnershipWhenMathRoomIsOpened()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        var count = 0;
        Component notes = null;
        Component textbook = null;
        Component math = null;
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Component file in root.GetComponentsInChildren(FileType, true))
            {
                var extension = (string)FileType.GetProperty("fileType").GetValue(file);
                var name = extension switch { "docx" => "Word", "pdf" => "PDF", "pptx" => "PPT", "png" => "Picture", _ => null };
                if (name == null) continue;
                var expected = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Prefabs/File Icons/" +
                    name + " Playable File.asset");
                Assert.That(file.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(expected), file.name);
                Assert.That(expected.bounds.size.y * file.transform.lossyScale.y, Is.InRange(0.48f, 0.52f));
                if (extension != "png") Assert.That(FileType.GetProperty("correctFolder").GetValue(file), Is.Not.Null);
                count++;
                if (file.name == "Pre-Cal Notes.docx") notes = file;
                if (file.name == "MathematicsCore2019.pdf") textbook = file;
            }
            foreach (Component folder in root.GetComponentsInChildren(FolderType, true))
                if (folder.name == "Math") math = folder;
        }
        Assert.That(count, Is.EqualTo(6), "Include inactive authored subfolder contents.");
        Assert.That(notes, Is.Not.Null);
        Assert.That(textbook, Is.Not.Null);
        Assert.That(math, Is.Not.Null);
        var navigator = (Component)Object.FindFirstObjectByType(NavigatorType);
        yield return DesktopTestAccess.EnterSchoolwork(navigator);
        DesktopTestAccess.Invoke(NavigatorType, "Enter", navigator, math);
        yield return null;
        var deadline = Time.unscaledTime + 10f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(NavigatorType.GetProperty("currentPath").GetValue(navigator), Is.EqualTo("Desktop/Schoolwork/Math"));
        foreach (var file in new[] { notes, textbook })
        {
            Assert.That(file.gameObject.activeInHierarchy, Is.True);
            Assert.That(file.GetComponent<MeshFilter>().sharedMesh.subMeshCount, Is.GreaterThanOrEqualTo(5));
            Assert.That(file.GetComponent<BoxCollider>().size.y, Is.EqualTo(1.3f).Within(0.001f));
            Assert.That(file.GetComponent<XRGrabInteractable>().enabled, Is.True);
            Assert.That(FileType.GetProperty("storedFolder").GetValue(file), Is.SameAs(math));
        }
    }
}
