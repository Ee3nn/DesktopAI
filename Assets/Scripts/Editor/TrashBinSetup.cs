using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class TrashBinSetup
{
    public const string PrefabPath = "Assets/Prefabs/Trash Bin.prefab";
    const string ArtFolder = "Assets/Prefabs/Trash Bin Art";
    const string ScenePath = "Assets/Scenes/level one.unity";

    [MenuItem("Tools/Desktop Cleanup/Build and Place Trash Bin")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before building the trash bin.");
        for (var i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save your scene changes before adding the trash bin.");
        BuildPrefab();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        var alreadyOpen = scene.isLoaded;
        if (!alreadyOpen) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                    if (PrefabUtility.GetCorrespondingObjectFromSource(transform.gameObject) ==
                        AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath))
                        return;
            AdaptivePlaneBoundary ground = null;
            Camera camera = null;
            var obstacles = new List<Vector3>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (ground == null) ground = root.GetComponentInChildren<AdaptivePlaneBoundary>();
                if (camera == null) camera = root.GetComponentInChildren<Camera>();
                foreach (var file in root.GetComponentsInChildren<DesktopFileItem>())
                    obstacles.Add(file.transform.position);
                foreach (var folder in root.GetComponentsInChildren<FolderDropTarget>())
                    obstacles.Add(folder.transform.position);
            }
            if (ground == null || camera == null)
                throw new MissingReferenceException("Level One requires its desktop floor and player camera.");
            var bounds = ground.GetComponent<Renderer>().bounds;
            var position = default(Vector3);
            var found = false;
            // Keep the bin beside the workspace, clear of the starting player and sorting objects.
            for (var z = bounds.min.z + 1.15f; z <= bounds.max.z - 1f; z += 1f)
            {
                var candidate = new Vector3(bounds.max.x - 0.9f, bounds.max.y + 0.02f, z);
                if (HorizontalDistance(candidate, camera.transform.position) < 1.5f) continue;
                var clear = true;
                foreach (var obstacle in obstacles)
                    if (HorizontalDistance(candidate, obstacle) < 1.3f) { clear = false; break; }
                if (!clear) continue;
                position = candidate;
                found = true;
                break;
            }
            if (!found) throw new InvalidOperationException("No clear space beside the desktop for the trash bin.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(instance, "Place trash bin");
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 20f, 0f));
            instance.transform.SetParent(ground.transform, true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save the trash bin in Level One.");
            Debug.Log("TRASH_BIN_APPLIED: reusable hollow trash bin placed beside the Level One desktop.");
        }
        finally
        {
            if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true);
        }
    }

    static float HorizontalDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    static void BuildPrefab()
    {
        if (!AssetDatabase.IsValidFolder(ArtFolder))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Trash Bin Art");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Trash Bin", typeof(RecycleBin));
            SceneManager.MoveGameObjectToScene(root, scene);
            var body = Material("Soft Silver", new Color(0.65f, 0.69f, 0.72f), 0.12f, 0.3f);
            var rim = Material("Pale Rim", new Color(0.83f, 0.87f, 0.89f), 0.18f, 0.38f);
            var interior = Material("Interior", new Color(0.31f, 0.36f, 0.4f), 0.05f, 0.22f);
            var baseMaterial = Material("Base", new Color(0.48f, 0.53f, 0.57f), 0.12f, 0.3f);
            var blue = Material("Recycle Blue", new Color(0.025f, 0.49f, 0.88f), 0f, 0.28f);
            var blueLight = Material("Recycle Light", new Color(0.04f, 0.63f, 0.97f), 0f, 0.28f);
            var blueDark = Material("Recycle Dark", new Color(0.02f, 0.36f, 0.72f), 0f, 0.28f);
            MakeTransparent(body, 0.25f);
            MakeTransparent(rim, 0.45f);
            MakeTransparent(interior, 0.18f);
            MakeTransparent(baseMaterial, 0.35f);
            Part(root, "Tapered Shell", Loft(new[]
            {
                new Vector2(0.255f, 0.07f), new Vector2(0.335f, 0.76f),
                new Vector2(0.305f, 0.76f), new Vector2(0.222f, 0.09f)
            }, true), new[] { body, rim, interior, baseMaterial }, true);
            Part(root, "Rolled Rim", Loft(new[]
            {
                new Vector2(0.333f, 0.742f), new Vector2(0.355f, 0.755f),
                new Vector2(0.363f, 0.785f), new Vector2(0.352f, 0.805f),
                new Vector2(0.308f, 0.805f), new Vector2(0.297f, 0.788f),
                new Vector2(0.302f, 0.759f)
            }), new[] { rim }, true);
            Part(root, "Base Bevel", Loft(new[]
            {
                new Vector2(0.237f, 0f), new Vector2(0.254f, 0.018f),
                new Vector2(0.255f, 0.07f), new Vector2(0.222f, 0.09f),
                new Vector2(0.215f, 0.018f)
            }), new[] { baseMaterial }, true);
            var bottom = FileIconArtSetup.Extrude(FileIconArtSetup.Rounded(-0.239f, -0.239f,
                0.478f, 0.478f, 0.045f), -0.09f, -0.018f);
            var vertices = bottom.vertices;
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = new Vector3(vertices[i].x, -vertices[i].z, vertices[i].y);
            bottom.vertices = vertices;
            bottom.RecalculateNormals();
            bottom.RecalculateBounds();
            Part(root, "Interior Floor", bottom, new[] { interior }, true);
            var colors = new[] { blueLight, blue, blueDark };
            for (var i = 0; i < 3; i++)
            {
                var arrow = Arrow(i * -120f);
                var front = Part(root, "Recycle Arrow " + (i + 1), arrow, new[] { colors[i] }, false);
                var back = new GameObject(front.name + " Back", typeof(MeshFilter), typeof(MeshRenderer));
                back.transform.SetParent(root.transform, false);
                back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                back.GetComponent<MeshFilter>().sharedMesh = front.GetComponent<MeshFilter>().sharedMesh;
                back.GetComponent<MeshRenderer>().sharedMaterial = colors[i];
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static Material Material(string name, Color color, float metallic, float smoothness)
    {
        var path = ArtFolder + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("Trash bin art requires URP Lit.");
        var material = new Material(shader) { name = name, color = color };
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void MakeTransparent(Material material, float opacity)
    {
        var color = material.color;
        color.a = opacity;
        material.color = color;
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        material.SetShaderPassEnabled("ShadowCaster", false);
        material.SetShaderPassEnabled("DepthOnly", false);
        EditorUtility.SetDirty(material);
    }

    static GameObject Part(GameObject root, string name, Mesh mesh, Material[] materials, bool collision)
    {
        mesh.name = "Trash Bin " + name;
        var path = ArtFolder + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null) AssetDatabase.CreateAsset(mesh, path);
        else
        {
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            mesh = existing;
            EditorUtility.SetDirty(mesh);
        }
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(root.transform, false);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        part.GetComponent<MeshRenderer>().sharedMaterials = materials;
        if (collision) part.AddComponent<MeshCollider>().sharedMesh = mesh;
        return part;
    }

    static Mesh Loft(Vector2[] profile, bool separateSurfaces = false)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>[separateSurfaces ? profile.Length : 1];
        for (var i = 0; i < triangles.Length; i++) triangles[i] = new List<int>();
        for (var level = 0; level < profile.Length; level++)
        {
            var a = profile[level];
            var b = profile[(level + 1) % profile.Length];
            var lower = FileIconArtSetup.Rounded(-a.x, -a.x, a.x * 2f, a.x * 2f, a.x * 0.19f);
            var upper = FileIconArtSetup.Rounded(-b.x, -b.x, b.x * 2f, b.x * 2f, b.x * 0.19f);
            var start = vertices.Count;
            for (var i = 0; i < lower.Count; i++)
            {
                vertices.Add(new Vector3(lower[i].x, a.y, lower[i].y));
                vertices.Add(new Vector3(upper[i].x, b.y, upper[i].y));
            }
            var indices = triangles.Length == 1 ? triangles[0] : triangles[level];
            for (var i = 0; i < lower.Count; i++)
            {
                var current = start + i * 2;
                var next = start + (i + 1) % lower.Count * 2;
                indices.AddRange(new[] { current, current + 1, next + 1, current, next + 1, next });
            }
        }
        var mesh = new Mesh { subMeshCount = triangles.Length };
        mesh.SetVertices(vertices);
        for (var i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh Arrow(float angle)
    {
        var start = new Vector2(-0.065f, 0.077f);
        var corner = new Vector2(0f, 0.19f);
        var tip = new Vector2(0.08f, 0.0514f);
        var first = (corner - start).normalized;
        var second = (tip - corner).normalized;
        var n1 = new Vector2(-first.y, first.x);
        var n2 = new Vector2(-second.y, second.x);
        var miter = (n1 + n2).normalized;
        var joint = miter * (0.027f / Vector2.Dot(miter, n1));
        var neck = tip - second * 0.06f;
        var points = new[]
        {
            start + n1 * 0.027f, corner + joint, neck + n2 * 0.027f,
            neck + n2 * 0.052f, tip, neck - n2 * 0.052f,
            neck - n2 * 0.027f, corner - joint, start - n1 * 0.027f
        };
        var rotation = Quaternion.Euler(0f, 0f, angle);
        for (var i = 0; i < points.Length; i++) points[i] = rotation * points[i];
        var mesh = FileIconArtSetup.Extrude(points, -0.012f, 0f);
        var vertices = mesh.vertices;
        for (var i = 0; i < vertices.Length; i++)
        {
            var p = vertices[i];
            p.y += 0.425f;
            p.z += -0.255f - (p.y - 0.07f) * (0.08f / 0.69f) - 0.004f;
            vertices[i] = p;
        }
        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
