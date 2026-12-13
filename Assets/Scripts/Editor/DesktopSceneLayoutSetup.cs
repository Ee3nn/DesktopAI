using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DesktopSceneLayoutSetup
{
    [MenuItem("Tools/Desktop Cleanup/Scatter Files Away From Folders")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before changing scene layouts.");
        for (var i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save your scene changes before scattering files.");
        var active = SceneManager.GetActiveScene();
        try
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = SceneManager.GetSceneByPath(path);
                var alreadyOpen = scene.isLoaded;
                if (!alreadyOpen) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    Scatter(scene);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException("Could not save scattered files in " + path);
                }
                finally { if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true); }
            }
        }
        finally { if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active); }
        Debug.Log("Scattered files in every saved desktop scene; folder interiors use the same clearance rules.");
    }

    public static void Scatter(Scene scene)
    {
        var files = new List<DesktopFileItem>();
        var folders = new List<FolderDropTarget>();
        AdaptivePlaneBoundary ground = null;
        Camera camera = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            files.AddRange(root.GetComponentsInChildren<DesktopFileItem>(true));
            folders.AddRange(root.GetComponentsInChildren<FolderDropTarget>(true));
            if (ground == null) ground = root.GetComponentInChildren<AdaptivePlaneBoundary>();
            if (camera == null) camera = root.GetComponentInChildren<Camera>();
            foreach (var orders in root.GetComponentsInChildren<LevelOneOrders>(true))
            {
                var settings = new SerializedObject(orders);
                var list = settings.FindProperty("m_Orders");
                for (var i = 0; i < list.arraySize; i++)
                {
                    var instruction = list.GetArrayElementAtIndex(i).FindPropertyRelative("instruction");
                    instruction.stringValue = instruction.stringValue.Replace("Use the red pad to return.", "Step onto the red pad to return.")
                        .Replace("Step onto the red pad to return.", "Step onto the red pad and choose a return path.");
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        if (files.Count == 0) return;
        if (ground == null || camera == null)
            throw new InvalidOperationException(scene.path + " needs a desktop floor and player camera.");
        var bounds = ground.GetComponent<Renderer>().bounds;
        files.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var placed = new Dictionary<Transform, List<Vector3>>();
        foreach (var file in files)
        {
            var container = file.GetComponentInParent<FolderDropTarget>();
            var key = container != null ? container.transform : ground.transform;
            if (!placed.TryGetValue(key, out var positions))
                placed.Add(key, positions = new List<Vector3>());
            var destinations = new List<Vector3>();
            foreach (var folder in folders)
            {
                var parent = folder.transform.parent != null
                    ? folder.transform.parent.GetComponentInParent<FolderDropTarget>() : null;
                if (parent == container) destinations.Add(folder.transform.position);
            }
            var point = DesktopFileLayout.Position(bounds, positions.Count, destinations, positions, camera.transform.position);
            Undo.RecordObject(file.transform, "Scatter desktop file");
            file.transform.position = point;
            PrefabUtility.RecordPrefabInstancePropertyModifications(file.transform);
            positions.Add(point);
        }
    }
}
