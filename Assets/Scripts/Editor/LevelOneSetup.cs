using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class LevelOneSetup
{
    public const string ScenePath = "Assets/Scenes/level one.unity";
    const string SourcePath = "Assets/Scenes/MainFunctions.unity";

    [MenuItem("Tools/Desktop Cleanup/Create Level One")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before creating level one.");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            throw new InvalidOperationException("Level one already exists. Open it to edit; it will not be overwritten.");

        var source = SceneManager.GetSceneByPath(SourcePath);
        if (!source.isLoaded)
            source = EditorSceneManager.OpenScene(SourcePath, OpenSceneMode.Additive);
        if (!EditorSceneManager.SaveScene(source, ScenePath, true))
            throw new InvalidOperationException("Could not copy the current scene to level one.");

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var ground = Find<AdaptivePlaneBoundary>(scene);
        var hud = Find<DesktopGameHud>(scene);
        var camera = Find<Camera>(scene);
        if (ground == null || hud == null || camera == null)
            throw new MissingReferenceException("Source scene needs its ground boundary, HUD and player camera.");
        var bounds = ground.GetComponent<Renderer>().bounds;
        if (bounds.size.x < 10f || bounds.size.z < 10f)
            throw new InvalidOperationException("Level one requires a ground area of at least 10 by 10 meters.");

        foreach (var file in All<DesktopFileItem>(scene))
            if (file != null)
                Object.DestroyImmediate(file.gameObject);
        foreach (var folder in All<FolderDropTarget>(scene))
            if (folder != null)
                Object.DestroyImmediate(folder.gameObject);

        var root = new GameObject("Level One");
        SceneManager.MoveGameObjectToScene(root, scene);
        var floor = bounds.max.y;
        Vector3 Position(float x, float z, float height = 0.45f) =>
            new(bounds.center.x + x, floor + height, bounds.center.z + z);

        var coursework = Instantiate("Shared Coursework", root.transform);
        var files = coursework.GetComponentsInChildren<DesktopFileItem>(true);
        DesktopFileItem File(string name) => files.Single(file => file.name == name);
        var computer = Instantiate("Shared Computer Drive", ground.transform);
        computer.name = "This Computer";
        computer.transform.position = new Vector3(bounds.min.x + 1f, floor + 0.45f, bounds.max.z - 1f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(computer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(computer.transform);
        if (Find<RecycleBin>(scene) == null)
        {
            var bin = Instantiate("Trash Bin", ground.transform);
            bin.transform.position = new Vector3(bounds.max.x - 1f, floor, bounds.max.z - 1f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(bin.transform);
        }

        camera.transform.root.position = Position(0f, -4f, 0f);
        camera.transform.root.rotation = Quaternion.identity;
        PrefabUtility.RecordPrefabInstancePropertyModifications(camera.transform.root);
        var orders = root.AddComponent<LevelOneOrders>();
        var settings = new SerializedObject(orders);
        settings.FindProperty("m_Hud").objectReferenceValue = hud;
        settings.FindProperty("m_GreetingSubtitle").stringValue = "Hi Agent, Could you help me organize my computer?";
        var list = settings.FindProperty("m_Orders");
        list.arraySize = 3;
        SetOrder(list.GetArrayElementAtIndex(0),
            "Move ShakespeareLitEssay.docx into Schoolwork / English.",
            "Move all the literature essays into the English folder.", File("ShakespeareLitEssay.docx"));
        SetOrder(list.GetArrayElementAtIndex(1),
            "Within Math, move the files into Documents, PDFs and PPTs. Enter Schoolwork / Math to begin.",
            "Within the math folder, move all the files into their corresponding file type folders.",
            File("Pre-Cal Notes.docx"), File("MathematicsCore2019.pdf"), File("3rdMTPresentation.pptx"));
        SetOrder(list.GetArrayElementAtIndex(2),
            "Delete both desktop screenshots by dropping them into the Trash Bin.",
            "Delete both desktop screenshots by dropping them into the Trash Bin.",
            File("Screenshot 2026-12-1 221603.png"), File("Screenshot 2026-12-4 083435.png"));
        list.GetArrayElementAtIndex(2).FindPropertyRelative("recycle").boolValue = true;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var hudSettings = new SerializedObject(hud);
        var subtitleMaterial = AssetDatabase.LoadAssetAtPath<Material>(
            "Assets/Samples/XR Interaction Toolkit/3.0.11/Starter Assets/Materials/UI-NoZTest.mat");
        if (subtitleMaterial == null)
            throw new MissingReferenceException("The subtitle overlay material is missing.");
        hudSettings.FindProperty("m_DialogueSubtitleMaterial").objectReferenceValue = subtitleMaterial;
        hudSettings.FindProperty("m_Objectives").stringValue =
            list.GetArrayElementAtIndex(0).FindPropertyRelative("instruction").stringValue;
        hudSettings.ApplyModifiedPropertiesWithoutUndo();

        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save level one.");
        var buildScenes = new List<EditorBuildSettingsScene>();
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LevelCompletionFlow.TutorialScenePath) != null)
            buildScenes.Add(new EditorBuildSettingsScene(LevelCompletionFlow.TutorialScenePath, true));
        buildScenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        foreach (var entry in EditorBuildSettings.scenes)
        {
            if (entry.path == ScenePath || entry.path == LevelCompletionFlow.TutorialScenePath)
                continue;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.path) != null)
                buildScenes.Add(entry);
            else
                Debug.LogWarning($"Omitting missing build scene: {entry.path}");
        }
        EditorBuildSettings.scenes = buildScenes.ToArray();
        AssetDatabase.SaveAssets();
        EditorSceneManager.CloseScene(scene, true);
        Debug.Log($"LEVEL_ONE_CREATED: {ScenePath}; shared computer, 3 sequential orders. Original scene left open.");
    }

    static GameObject Instantiate(string name, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{name}.prefab");
        if (prefab == null)
            throw new MissingReferenceException($"Missing shared prefab: {name}.");
        return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
    }

    static void SetOrder(SerializedProperty order, string instruction, string subtitle,
        params DesktopFileItem[] files)
    {
        order.FindPropertyRelative("instruction").stringValue = instruction;
        order.FindPropertyRelative("subtitle").stringValue = subtitle;
        var list = order.FindPropertyRelative("files");
        list.arraySize = files.Length;
        for (var index = 0; index < files.Length; index++)
            list.GetArrayElementAtIndex(index).objectReferenceValue = files[index];
    }

    static T Find<T>(Scene scene) where T : Component
    {
        foreach (var item in All<T>(scene))
            return item;
        return null;
    }

    static IEnumerable<T> All<T>(Scene scene) where T : Component
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var item in root.GetComponentsInChildren<T>(true))
                yield return item;
    }
}
