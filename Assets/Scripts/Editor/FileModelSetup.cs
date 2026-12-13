using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class FileModelSetup
{
    const string BasePrefabPath = "Assets/Prefabs/File.prefab";
    const string MinecraftPrefabPath = "Assets/Prefabs/Minecraft Launcher File.prefab";
    const string WeChatPrefabPath = "Assets/Prefabs/WeChat File.prefab";
    const string UninstallPrefabPath = "Assets/Prefabs/Uninstall File.prefab";
    const string SharedDrivePrefabPath = "Assets/Prefabs/Shared Computer Drive.prefab";
    const string IconFolder = "Assets/Prefabs/File Icons/";
    const float LocalHeight = 1.3f;
    const float BlockLocalHeight = 1.05f;
    const float TileLocalHeight = 1.08f;
    const float BinLocalHeight = 1.14f;

    public static string PrefabPath(string fileType)
    {
        return (fileType ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant() switch
        {
            "doc" or "docx" => "Assets/Prefabs/Word File.prefab",
            "pdf" => "Assets/Prefabs/PDF File.prefab",
            "ppt" or "pptx" => "Assets/Prefabs/PPT File.prefab",
            "png" or "jpg" or "jpeg" or "bmp" or "gif" or "webp" => "Assets/Prefabs/Picture File.prefab",
            "txt" => "Assets/Prefabs/Text File.prefab",
            _ => BasePrefabPath
        };
    }

    public static string PrefabPathForFile(string fileType, string fileName)
    {
        var type = (fileType ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
        var name = (fileName ?? string.Empty).Trim().ToLowerInvariant();
        if (type == "exe")
        {
            if (name == "launcher" || name == "launcher.exe" || name.Contains("minecraft"))
                return MinecraftPrefabPath;
            if (name == "wechat" || name == "wechat.exe" || name.Contains("wechat"))
                return WeChatPrefabPath;
            if (name == "uninst" || name == "uninst.exe" || name.Contains("uninst"))
                return UninstallPrefabPath;
        }
        return PrefabPath(fileType);
    }

    [MenuItem("Tools/Desktop Cleanup/Apply File Icon Models")]
    public static void ApplyModels() => ApplyModels(true);

    [MenuItem("Tools/Desktop Cleanup/Add Missing File Icon Folds")]
    public static void ApplyFoldedEdges() => ApplyModels(false);

    static void ApplyModels(bool rebuildArt)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before applying file models.");
        for (var i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save your scene changes before applying file models.");

        if (rebuildArt) FileIconArtSetup.Generate();
        else FileIconArtSetup.EnsureFoldedEdges();
        CreatePrefab("Word", "docx");
        CreatePrefab("PDF", "pdf");
        CreatePrefab("PPT", "pptx");
        CreatePrefab("Picture", "png");
        CreatePrefab("Text", "txt");
        CreatePrefab("Minecraft Launcher", "exe", MinecraftPrefabPath, BlockLocalHeight);
        CreatePrefab("WeChat", "exe", WeChatPrefabPath, TileLocalHeight);
        CreatePrefab("Uninstall", "exe", UninstallPrefabPath, BinLocalHeight);
        AssetDatabase.SaveAssets();
        FileIconThumbnailSetup.Generate();
        var activeScene = SceneManager.GetActiveScene();
        var count = ApplyToPrefabAsset(SharedDrivePrefabPath);
        try
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = SceneManager.GetSceneByPath(path);
                var alreadyOpen = scene.isLoaded;
                if (!alreadyOpen)
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var changed = false;
                    foreach (var root in scene.GetRootGameObjects())
                        foreach (var file in root.GetComponentsInChildren<DesktopFileItem>(true))
                            if (ApplyToFile(file, true))
                            {
                                changed = true;
                                count++;
                            }
                    if (changed)
                    {
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene))
                            throw new InvalidOperationException("Could not save updated file models in " + path);
                    }
                }
                finally
                {
                    if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally
        {
            if (activeScene.IsValid() && activeScene.isLoaded) SceneManager.SetActiveScene(activeScene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Applied playable file icon models to {count} files, including inactive folder contents.");
    }

    static int ApplyToPrefabAsset(string prefabAssetPath)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabAssetPath) == null)
            return 0;
        var root = PrefabUtility.LoadPrefabContents(prefabAssetPath);
        var updated = 0;
        try
        {
            foreach (var file in root.GetComponentsInChildren<DesktopFileItem>(true))
                if (ApplyToFile(file, false))
                    updated++;
            if (updated > 0)
                PrefabUtility.SaveAsPrefabAsset(root, prefabAssetPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        return updated;
    }

    static bool ApplyToFile(DesktopFileItem file, bool recordUndo)
    {
        var prefabPath = PrefabPathForFile(file.fileType, file.fileName);
        if (prefabPath == BasePrefabPath)
            return false;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
            throw new MissingReferenceException("Missing playable file prefab at " + prefabPath);
        var mesh = file.GetComponent<MeshFilter>();
        var renderer = file.GetComponent<MeshRenderer>();
        var collider = file.GetComponent<BoxCollider>();
        if (mesh == null || renderer == null || collider == null)
            throw new InvalidOperationException($"{file.name} requires its existing root mesh, renderer and box collider.");
        var targetMesh = prefab.GetComponent<MeshFilter>().sharedMesh;
        var targetMaterials = prefab.GetComponent<MeshRenderer>().sharedMaterials;
        var targetCollider = prefab.GetComponent<BoxCollider>();
        if (mesh.sharedMesh == targetMesh &&
            MaterialsEqual(renderer.sharedMaterials, targetMaterials) &&
            collider.center == targetCollider.center &&
            collider.size == targetCollider.size)
            return false;
        if (recordUndo)
            Undo.RecordObjects(new Object[] { mesh, renderer, collider }, "Apply file icon model");
        mesh.sharedMesh = targetMesh;
        renderer.sharedMaterials = targetMaterials;
        collider.center = targetCollider.center;
        collider.size = targetCollider.size;
        PrefabUtility.RecordPrefabInstancePropertyModifications(mesh);
        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        return true;
    }

    static bool MaterialsEqual(Material[] a, Material[] b)
    {
        if (a == null || b == null || a.Length != b.Length)
            return false;
        for (var i = 0; i < a.Length; i++)
            if (a[i] != b[i])
                return false;
        return true;
    }

    static void CreatePrefab(string name, string fileType, string outputPath = null, float localHeight = LocalHeight)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(IconFolder + name + " File Icon.prefab");
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
        if (source == null || basePrefab == null)
            throw new MissingReferenceException("The file interaction prefab and " + name + " icon are required.");
        var mesh = Combine(source, localHeight, out var materials);
        mesh.name = name + " Playable File";
        var meshPath = IconFolder + mesh.name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing == null)
            AssetDatabase.CreateAsset(mesh, meshPath);
        else
        {
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            mesh = existing;
            EditorUtility.SetDirty(mesh);
        }

        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, scene);
            root.name = name + " File";
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            root.GetComponent<MeshRenderer>().sharedMaterials = materials;
            var collider = root.GetComponent<BoxCollider>();
            collider.center = mesh.bounds.center;
            var size = mesh.bounds.size;
            size.z = Mathf.Max(size.z, 0.2f);
            collider.size = size;
            var file = new SerializedObject(root.GetComponent<DesktopFileItem>());
            file.FindProperty("m_FileType").stringValue = fileType;
            file.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, outputPath ?? PrefabPath(fileType));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static Mesh Combine(GameObject source, float localHeight, out Material[] materials)
    {
        var groups = new Dictionary<Material, List<CombineInstance>>();
        var bounds = default(Bounds);
        var found = false;
        foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled)
                continue;
            var mesh = filter.sharedMesh;
            var matrix = source.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var slots = renderer.sharedMaterials;
            if (mesh == null || slots.Length != mesh.subMeshCount)
                throw new InvalidOperationException("Icon parts require a mesh and one material per submesh.");
            foreach (var vertex in mesh.vertices)
            {
                var point = matrix.MultiplyPoint3x4(vertex);
                if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                else bounds.Encapsulate(point);
            }
            for (var i = 0; i < mesh.subMeshCount; i++)
            {
                if (slots[i] == null) throw new MissingReferenceException("A file icon material is missing.");
                if (!groups.TryGetValue(slots[i], out var instances))
                    groups.Add(slots[i], instances = new List<CombineInstance>());
                instances.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = matrix });
            }
        }
        if (!found || bounds.size.y <= 0f)
            throw new InvalidOperationException("The file icon has no usable geometry.");
        // Keep one root mesh so the existing suction lattice deforms the whole icon.
        var normalization = Matrix4x4.Scale(Vector3.one * (localHeight / bounds.size.y)) *
            Matrix4x4.Translate(-bounds.center);
        var parts = new List<Mesh>();
        var combined = new List<CombineInstance>();
        var materialList = new List<Material>();
        try
        {
            foreach (var group in groups)
            {
                var part = new Mesh();
                parts.Add(part);
                part.CombineMeshes(group.Value.ToArray(), true, true);
                combined.Add(new CombineInstance { mesh = part, transform = normalization });
                materialList.Add(group.Key);
            }
            var result = new Mesh();
            result.CombineMeshes(combined.ToArray(), false, true);
            result.RecalculateBounds();
            materials = materialList.ToArray();
            return result;
        }
        finally
        {
            foreach (var part in parts) Object.DestroyImmediate(part);
        }
    }
}
