using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DesktopCleanupSetup
{
    const string ScenePath = "Assets/Scenes/MainVRScene.unity";
    const string FolderPrefabPath = "Assets/Prefabs/Folder.prefab";
    const string BlueFolderPrefabPath = "Assets/Prefabs/Blue Folder.prefab";
    const string RedFilePrefabPath = "Assets/Prefabs/Red File.prefab";

    [InitializeOnLoadMethod]
    static void CreateMissingRedFilePrefab()
    {
        EditorApplication.delayCall += () =>
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(RedFilePrefabPath) != null ||
                EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            var redFile = GameObject.Find("Red Grabbable Cube");
            if (redFile == null || redFile.scene.path != ScenePath)
                return;

            if (redFile.GetComponent<DesktopFileItem>() == null)
                redFile.AddComponent<DesktopFileItem>();

            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                AssetDatabase.CreateFolder("Assets", "Prefabs");

            PrefabUtility.SaveAsPrefabAsset(redFile, RedFilePrefabPath);
            AssetDatabase.SaveAssets();
        };
    }

    [MenuItem("Tools/Desktop Cleanup/Create Red File Prefab")]
    public static void CreateRedFilePrefab()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var redFile = GameObject.Find("Red Grabbable Cube");
        if (redFile == null)
            throw new MissingReferenceException($"Could not find Red Grabbable Cube in {ScenePath}.");

        if (redFile.GetComponent<DesktopFileItem>() == null)
            redFile.AddComponent<DesktopFileItem>();

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");

        if (PrefabUtility.GetPrefabAssetType(redFile) == PrefabAssetType.NotAPrefab)
        {
            PrefabUtility.SaveAsPrefabAssetAndConnect(
                redFile,
                RedFilePrefabPath,
                InteractionMode.AutomatedAction);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Desktop Cleanup/Create Blue Folder")]
    public static void CreateBlueFolder()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var redFile = GameObject.Find("Red Grabbable Cube");
        if (redFile == null)
            throw new MissingReferenceException($"Could not find Red Grabbable Cube in {ScenePath}.");

        if (redFile.GetComponent<DesktopFileItem>() == null)
            redFile.AddComponent<DesktopFileItem>();

        var blueFolder = GameObject.Find("Blue Folder");
        if (blueFolder == null)
        {
            var folderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FolderPrefabPath);
            if (folderPrefab == null)
                throw new MissingReferenceException($"Could not find folder prefab at {FolderPrefabPath}.");

            blueFolder = (GameObject)PrefabUtility.InstantiatePrefab(folderPrefab, scene);
            blueFolder.name = "Blue Folder";
            blueFolder.transform.SetPositionAndRotation(new Vector3(1.75f, 0.5f, 1.88f), Quaternion.identity);
        }

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");

        if (PrefabUtility.GetPrefabAssetType(blueFolder) == PrefabAssetType.NotAPrefab)
        {
            blueFolder = PrefabUtility.SaveAsPrefabAssetAndConnect(
                blueFolder,
                BlueFolderPrefabPath,
                InteractionMode.AutomatedAction);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

}
