using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class TutorialSceneSetup
{
    [MenuItem("Tools/Desktop Cleanup/Create Tutorial and Completion Scenes")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before setting up the chapter scenes.");
        ConfigureLevel(LevelCompletionFlow.LevelOneScenePath);
        ConfigureLevel("Assets/Scenes/level two.unity");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LevelCompletionFlow.TutorialScenePath) == null)
            CreateTutorial();
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LevelCompletionFlow.TransitionScenePath) == null)
        {
            var transition = OpenDesktopCopy(LevelCompletionFlow.TransitionScenePath);
            SceneManager.SetActiveScene(transition);
            foreach (var root in transition.GetRootGameObjects())
                Object.DestroyImmediate(root);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            Save(transition, LevelCompletionFlow.TransitionScenePath);
            EditorSceneManager.CloseScene(transition, true);
        }
        var paths = new[] { LevelCompletionFlow.TutorialScenePath, LevelCompletionFlow.LevelOneScenePath,
            "Assets/Scenes/level two.unity", LevelCompletionFlow.TransitionScenePath };
        var build = paths.Select(path => new EditorBuildSettingsScene(path, true)).ToList();
        build.AddRange(EditorBuildSettings.scenes.Where(scene => !paths.Contains(scene.path)));
        EditorBuildSettings.scenes = build.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("TUTORIAL_SCENES_READY: Tutorial -> Level 1 -> Level 2 -> Quit, with black confirmation transitions.");
    }

    static void ConfigureLevel(string path)
    {
        var scene = SceneManager.GetSceneByPath(path);
        var opened = !scene.isLoaded;
        if (opened)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        foreach (var tutorial in All<LevelOneTutorial>(scene).ToArray())
            Object.DestroyImmediate(tutorial);
        var hud = All<DesktopGameHud>(scene).Single();
        if (!hud.TryGetComponent<LevelCompletionFlow>(out _))
            hud.gameObject.AddComponent<LevelCompletionFlow>();
        Save(scene, path);
        if (opened)
            EditorSceneManager.CloseScene(scene, true);
    }

    static void CreateTutorial()
    {
        var scene = OpenDesktopCopy(LevelCompletionFlow.TutorialScenePath);
        SceneManager.SetActiveScene(scene);
        foreach (var orders in All<LevelOneOrders>(scene).ToArray())
            Object.DestroyImmediate(orders);
        foreach (var orders in All<LevelTwoDiscoveryOrders>(scene).ToArray())
            Object.DestroyImmediate(orders);
        var content = All<DesktopFileItem>(scene).Cast<Component>()
            .Concat(All<FolderDropTarget>(scene)).Concat(All<RecycleBin>(scene)).ToArray();
        foreach (var item in content)
        {
            if (item == null) continue;
            var prefabRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(item.gameObject);
            if (prefabRoot != null)
                PrefabUtility.UnpackPrefabInstance(prefabRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Object.DestroyImmediate(item.gameObject);
        }
        var hud = All<DesktopGameHud>(scene).Single();
        var settings = new SerializedObject(hud);
        settings.FindProperty("m_Objectives").stringValue = string.Empty;
        settings.FindProperty("m_Subtitle").stringValue = string.Empty;
        settings.FindProperty("m_RemainingTokens").intValue = DesktopGameHud.TokenCapacity;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var floor = All<AdaptivePlaneBoundary>(scene).Single().GetComponent<Renderer>().bounds.max.y;
        var root = new GameObject("Tutorial");
        SceneManager.MoveGameObjectToScene(root, scene);
        var file = Instantiate("Word File", root.transform).GetComponent<DesktopFileItem>();
        file.transform.position = new Vector3(0f, floor + 0.65f, -2.2f);
        file.gameObject.name = "file.docx";
        var fileSettings = new SerializedObject(file);
        fileSettings.FindProperty("m_FileName").stringValue = "file";
        fileSettings.FindProperty("m_CorrectFolder").objectReferenceValue = null;
        fileSettings.FindProperty("m_StoredFolder").objectReferenceValue = null;
        fileSettings.ApplyModifiedPropertiesWithoutUndo();
        file.gameObject.SetActive(false);
        var room = Instantiate("Folder", root.transform).GetComponent<FolderDropTarget>();
        RenameFolder(room, "Practice");
        room.transform.position = new Vector3(1.5f, floor + 0.45f, 0f);
        var contents = new GameObject("Contents");
        contents.transform.SetParent(room.transform, false);
        var destination = Instantiate("Folder", contents.transform).GetComponent<FolderDropTarget>();
        RenameFolder(destination, "Documents");
        destination.gameObject.SetActive(false);
        var workspace = room.gameObject.AddComponent<FolderWorkspace>();
        var workspaceSettings = new SerializedObject(workspace);
        workspaceSettings.FindProperty("m_Contents").objectReferenceValue = contents;
        workspaceSettings.ApplyModifiedPropertiesWithoutUndo();
        contents.SetActive(false);
        room.gameObject.SetActive(false);
        var tutorial = root.AddComponent<LevelOneTutorial>();
        var tutorialSettings = new SerializedObject(tutorial);
        tutorialSettings.FindProperty("m_Hud").objectReferenceValue = hud;
        tutorialSettings.FindProperty("m_PracticeRoom").objectReferenceValue = room;
        tutorialSettings.FindProperty("m_PracticeDestination").objectReferenceValue = destination;
        tutorialSettings.FindProperty("m_PracticeFile").objectReferenceValue = file;
        tutorialSettings.ApplyModifiedPropertiesWithoutUndo();
        foreach (var instance in new[] { file.gameObject, room.gameObject, destination.gameObject })
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        }
        Save(scene, LevelCompletionFlow.TutorialScenePath);
        EditorSceneManager.CloseScene(scene, true);
    }

    static GameObject Instantiate(string name, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{name}.prefab");
        if (prefab == null)
            throw new MissingReferenceException($"Missing tutorial prefab: {name}.");
        return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
    }

    static void RenameFolder(FolderDropTarget folder, string name)
    {
        folder.gameObject.name = name;
        var settings = new SerializedObject(folder);
        settings.FindProperty("m_FolderName").stringValue = name;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    static Scene OpenDesktopCopy(string path)
    {
        var source = SceneManager.GetSceneByPath(LevelCompletionFlow.LevelOneScenePath);
        var opened = !source.isLoaded;
        if (opened)
            source = EditorSceneManager.OpenScene(LevelCompletionFlow.LevelOneScenePath, OpenSceneMode.Additive);
        if (!EditorSceneManager.SaveScene(source, path, true))
            throw new InvalidOperationException("Could not copy the desktop environment into " + path);
        if (opened)
            EditorSceneManager.CloseScene(source, true);
        return EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
    }

    static IEnumerable<T> All<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

    static void Save(Scene scene, string path)
    {
        if (!EditorSceneManager.SaveScene(scene, path))
            throw new InvalidOperationException("Could not save chapter scene: " + path);
    }
}
