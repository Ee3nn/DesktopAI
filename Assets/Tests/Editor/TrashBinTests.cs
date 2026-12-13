using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class TrashBinTests
{
    const string PrefabPath = "Assets/Prefabs/Trash Bin.prefab";

    [Test]
    public void BinIsPersistentEditableThreeDimensionalArtWithRecycling()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.GetComponentsInChildren<MonoBehaviour>().Length, Is.EqualTo(1));
        Assert.That(prefab.GetComponent(Type.GetType("RecycleBin, Assembly-CSharp", true)), Is.Not.Null);
        Assert.That(prefab.GetComponent<Rigidbody>(), Is.Null);
        var renderers = prefab.GetComponentsInChildren<MeshRenderer>();
        Assert.That(renderers.Length, Is.EqualTo(10));
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(EditorUtility.IsPersistent(mesh), Is.True);
            Assert.That(mesh.normals.Length, Is.EqualTo(mesh.vertexCount));
            Assert.That(mesh.subMeshCount, Is.EqualTo(renderer.sharedMaterials.Length));
            foreach (var vertex in mesh.vertices)
                Assert.That(float.IsNaN(vertex.sqrMagnitude) || float.IsInfinity(vertex.sqrMagnitude), Is.False);
            foreach (var material in renderer.sharedMaterials)
            {
                Assert.That(EditorUtility.IsPersistent(material), Is.True);
                Assert.That(material.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
                if (!material.name.StartsWith("Recycle"))
                {
                    Assert.That(material.color.a, Is.InRange(0.15f, 0.45f));
                    Assert.That(material.GetFloat("_Surface"), Is.EqualTo(1f));
                    Assert.That(material.GetFloat("_ZWrite"), Is.Zero);
                    Assert.That(material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), Is.True);
                    Assert.That(material.renderQueue, Is.EqualTo(3000));
                    Assert.That(material.GetShaderPassEnabled("ShadowCaster"), Is.False);
                }
            }
        }
        Assert.That(bounds.min.y, Is.EqualTo(0f).Within(0.001f));
        Assert.That(bounds.size.y, Is.EqualTo(0.805f).Within(0.001f));
        Assert.That(bounds.size.x, Is.EqualTo(0.726f).Within(0.001f));
        Assert.That(prefab.transform.Find("Tapered Shell").GetComponent<MeshFilter>().sharedMesh.bounds.size.y,
            Is.GreaterThan(0.65f));
    }

    [Test]
    public void OpeningIsHollowAndCollidersAllowObjectsToReachTheInteriorFloor()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
            Physics.SyncTransforms();
            var centerRay = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.down);
            foreach (var name in new[] { "Tapered Shell", "Rolled Rim", "Base Bevel" })
            {
                var collider = root.transform.Find(name).GetComponent<MeshCollider>();
                Assert.That(collider.convex, Is.False);
                Assert.That(collider.isTrigger, Is.False);
                Assert.That(collider.Raycast(centerRay, out _, 2f), Is.False,
                    name + " must not seal the opening with an invisible collider.");
            }
            var floor = root.transform.Find("Interior Floor").GetComponent<MeshCollider>();
            Assert.That(floor.Raycast(centerRay, out var hit, 2f), Is.True);
            Assert.That(hit.point.y, Is.EqualTo(0.09f).Within(0.001f));
            var front = root.transform.Find("Tapered Shell").GetComponent<MeshCollider>();
            Assert.That(front.Raycast(new Ray(new Vector3(0f, 0.4f, -1f), Vector3.forward), out _, 2f), Is.True);
            var rim = root.transform.Find("Rolled Rim").GetComponent<MeshCollider>();
            Assert.That(rim.Raycast(new Ray(new Vector3(0.33f, 1.5f, 0f), Vector3.down), out hit, 2f), Is.True);
            Assert.That(hit.point.y, Is.EqualTo(0.805f).Within(0.001f));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void RecycleSymbolHasThreeRaisedArrowsReadableOnBothSides()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        for (var i = 1; i <= 3; i++)
        {
            var front = prefab.transform.Find("Recycle Arrow " + i);
            var back = prefab.transform.Find("Recycle Arrow " + i + " Back");
            Assert.That(front, Is.Not.Null);
            Assert.That(back, Is.Not.Null);
            Assert.That(front.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(back.GetComponent<MeshFilter>().sharedMesh));
            Assert.That(Vector3.Dot(front.forward, back.forward), Is.LessThan(-0.999f));
            foreach (var vertex in front.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                var wallZ = -0.255f - (vertex.y - 0.07f) * (0.08f / 0.69f);
                Assert.That(vertex.z, Is.LessThan(wallZ - 0.003f), "Every arrow must sit in front of the tapered surface.");
            }
        }
    }

    [Test]
    public void RecycleArrowsDoNotOverlapAndCauseFlickering()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        for (var a = 1; a < 3; a++)
            for (var b = a + 1; b <= 3; b++)
            {
                var first = prefab.transform.Find("Recycle Arrow " + a).GetComponent<MeshFilter>().sharedMesh;
                var second = prefab.transform.Find("Recycle Arrow " + b).GetComponent<MeshFilter>().sharedMesh;
                var va = first.vertices;
                var vb = second.vertices;
                var ia = first.triangles;
                var ib = second.triangles;
                for (var i = 0; i < ia.Length; i += 3)
                {
                    if (first.normals[ia[i]].z > -0.9f) continue;
                    for (var j = 0; j < ib.Length; j += 3)
                    {
                        if (second.normals[ib[j]].z > -0.9f) continue;
                        var ta = new Vector2[] { va[ia[i]], va[ia[i + 1]], va[ia[i + 2]] };
                        var tb = new Vector2[] { vb[ib[j]], vb[ib[j + 1]], vb[ib[j + 2]] };
                        Assert.That(Overlaps(ta, tb), Is.False, $"Arrows {a} and {b} must remain separate.");
                    }
                }
            }
    }

    static bool Overlaps(Vector2[] a, Vector2[] b)
    {
        foreach (var polygon in new[] { a, b })
            for (var i = 0; i < 3; i++)
            {
                var edge = polygon[(i + 1) % 3] - polygon[i];
                var axis = new Vector2(-edge.y, edge.x).normalized;
                var minA = float.PositiveInfinity;
                var maxA = float.NegativeInfinity;
                var minB = float.PositiveInfinity;
                var maxB = float.NegativeInfinity;
                for (var vertex = 0; vertex < 3; vertex++)
                {
                    var pa = Vector2.Dot(a[vertex], axis);
                    var pb = Vector2.Dot(b[vertex], axis);
                    minA = Mathf.Min(minA, pa); maxA = Mathf.Max(maxA, pa);
                    minB = Mathf.Min(minB, pb); maxB = Mathf.Max(maxB, pb);
                }
                if (maxA <= minB + 0.000001f || maxB <= minA + 0.000001f) return false;
            }
        return true;
    }

    [Test]
    public void SavedLevelContainsOneBinThatHidesWithTheDesktopFloor()
    {
        var scene = SceneManager.GetSceneByPath("Assets/Scenes/level one.unity");
        var alreadyOpen = scene.isLoaded;
        if (!alreadyOpen) scene = EditorSceneManager.OpenScene("Assets/Scenes/level one.unity", OpenSceneMode.Additive);
        try
        {
            var count = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                {
                    if (transform.name != "Trash Bin") continue;
                    count++;
                    Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(transform.gameObject),
                        Is.SameAs(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)));
                    Assert.That(transform.parent.GetComponent(Type.GetType("AdaptivePlaneBoundary, Assembly-CSharp", true)), Is.Not.Null);
                    var floor = transform.parent.GetComponent<Renderer>().bounds;
                    Assert.That(transform.position.y, Is.EqualTo(floor.max.y + 0.02f).Within(0.001f));
                    Assert.That(transform.lossyScale.x, Is.EqualTo(1f).Within(0.001f));
                    Assert.That(transform.position.x, Is.LessThan(floor.max.x - 0.7f));
                }
            Assert.That(count, Is.EqualTo(1));
        }
        finally { if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true); }
    }

    [Test]
    public void BinRendersWithBlueArrowsAndAnOpenTop()
    {
        var preview = new PreviewRenderUtility();
        var asyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        try
        {
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), preview.camera.scene);
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = 0.59f;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 10f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.13f, 0.18f, 0.23f);
            preview.ambientColor = Color.gray;
            preview.lights[0].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.Euler(25f, -25f, 0f);
            preview.lights[1].intensity = 0.7f;
            preview.lights[1].transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            for (var side = 0; side < 3; side++)
            {
                preview.camera.transform.position = side == 2 ? new Vector3(-1.2f, 1.25f, -2f) :
                    new Vector3(0f, 0.9f, side == 0 ? -2f : 2f);
                preview.camera.transform.LookAt(new Vector3(0f, 0.4f, 0f));
                preview.BeginStaticPreview(new Rect(0, 0, 700, 700));
                preview.Render(true);
                var image = preview.EndStaticPreview();
                try
                {
                    var blue = 0;
                    foreach (var pixel in image.GetPixels())
                        if (pixel.b > pixel.r + 0.25f && pixel.g > pixel.r + 0.1f) blue++;
                    Assert.That(blue, Is.GreaterThan(4500), "Raised blue recycle symbol must be visible from side " + side);
                    if (side == 2)
                        File.WriteAllBytes(Path.Combine(Application.temporaryCachePath, "trash-bin-preview.png"), image.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(image); }
            }
        }
        finally
        {
            preview.Cleanup();
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
        }
    }
}
