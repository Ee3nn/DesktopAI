using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class FileFoldTests
{
    const string Folder = "Assets/Prefabs/File Icons/";

    [TestCase("Word", "Page")]
    [TestCase("Excel", "pCube1")]
    [TestCase("PDF", "Page")]
    [TestCase("PPT", "Page")]
    [TestCase("Picture", "Page")]
    [TestCase("Text", "Page")]
    public void EveryPageHasACutCornerAndVisibleFrontAndBackFolds(string name, string pageName)
    {
        var preview = new PreviewRenderUtility();
        var asyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        try
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + " File Icon.prefab");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(source, preview.camera.scene);
            var page = root.transform.Find(pageName).GetComponent<MeshFilter>();
            var bounds = page.GetComponent<Renderer>().bounds;
            Vector3 Point(float x, float y, float z) => new(
                bounds.min.x + (x + 0.9f) / 2f * bounds.size.x,
                bounds.min.y + (y + 1.35f) / 2.7f * bounds.size.y,
                bounds.center.z + z * bounds.size.z / 0.1f);
            foreach (var part in new[] { pageName, "Fold", "Fold Back", "Fold Edge", "Fold Edge Back" })
            {
                var filter = root.transform.Find(part).GetComponent<MeshFilter>();
                Assert.That(filter.sharedMesh, Is.Not.Null);
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var world = filter.transform.TransformPoint(vertex);
                    var x = (world.x - bounds.min.x) / bounds.size.x * 2f - 0.9f;
                    var y = (world.y - bounds.min.y) / bounds.size.y * 2.7f - 1.35f;
                    Assert.That(x + y, Is.LessThanOrEqualTo(1.952f), part + " must not fill the cut corner.");
                }
            }
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = bounds.extents.y * 1.15f;
            preview.camera.aspect = 1f;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 100f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            var background = new Color(0.08f, 0.1f, 0.12f);
            preview.camera.backgroundColor = background;
            preview.ambientColor = Color.gray;
            preview.lights[0].intensity = preview.lights[1].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.identity;
            preview.lights[1].transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            for (var side = 0; side < 2; side++)
            {
                preview.camera.transform.position = bounds.center + (side == 0 ? Vector3.back : Vector3.forward) * 8f;
                preview.camera.transform.LookAt(bounds.center);
                preview.BeginStaticPreview(new Rect(0, 0, 800, 800));
                preview.Render(true);
                var image = preview.EndStaticPreview();
                try
                {
                    Color Pixel(Vector3 point)
                    {
                        var screen = preview.camera.WorldToViewportPoint(point);
                        return image.GetPixelBilinear(screen.x, screen.y);
                    }
                    var direction = side == 0 ? -1f : 1f;
                    var fold = Pixel(Point(0.78f, 1.01f, direction * 0.085f));
                    var crease = Pixel(Point(0.61f, 1.04f, direction * 0.07f));
                    var cutout = Pixel(Point(0.99f, 1.22f, 0f));
                    Assert.That(fold.grayscale, Is.GreaterThan(crease.grayscale + 0.12f),
                        name + " must have a contrasting visible fold crease on side " + side);
                    Assert.That(fold.grayscale, Is.GreaterThan(cutout.grayscale + 0.3f),
                        name + " must have an actual cut-out silhouette, not a triangle on a square page.");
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

    [Test]
    public void WordThumbnailKeepsItsBlueBadgeAndFoldAfterBatchGeneration()
    {
        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            image.LoadImage(File.ReadAllBytes("Assets/Resources/Desktop File Icons/Word.png"));
            var blue = 0;
            foreach (var pixel in image.GetPixels())
                if (pixel.a > 0.9f && pixel.b > pixel.r + 0.25f) blue++;
            Assert.That(blue, Is.GreaterThan(image.width * image.height / 12),
                "The first thumbnail must render its real material colors, not the pipeline initialization material.");
            var fold = image.GetPixelBilinear(0.82f, 0.9f);
            var crease = image.GetPixelBilinear(0.77f, 0.9f);
            Assert.That(fold.a, Is.GreaterThan(0.9f));
            Assert.That(fold.grayscale, Is.GreaterThan(crease.grayscale + 0.1f));
        }
        finally { Object.DestroyImmediate(image); }
    }

    [Test]
    public void AddingFoldsAgainLeavesAllExistingArtAndMayaSourceUntouched()
    {
        var before = new Dictionary<string, byte[]>();
        foreach (var path in Directory.GetFiles(Folder))
            before.Add(path, File.ReadAllBytes(path));
        const string maya = "Assets/Assets/excel-file-icon.fbx";
        before.Add(maya, File.ReadAllBytes(maya));
        DesktopTestAccess.Invoke(Type.GetType("FileIconArtSetup, Assembly-CSharp-Editor", true),
            "EnsureFoldedEdges", null);
        foreach (var pair in before)
            Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value), pair.Key);
        Assert.That(Directory.GetFiles(Folder).Length, Is.EqualTo(before.Count - 1),
            "Repeated upgrades must not add duplicate fold assets.");
    }

    [Test]
    public void ExcelPageOverridePreservesTheOriginalMayaModelAndBadge()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Excel File Icon.prefab");
        var original = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Assets/excel-file-icon.fbx");
        Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Variant));
        Assert.That(prefab.transform.Find("pCube1").GetComponent<MeshFilter>().sharedMesh,
            Is.Not.SameAs(original.transform.Find("pCube1").GetComponent<MeshFilter>().sharedMesh));
        Assert.That(prefab.transform.Find("pCube2").GetComponent<MeshFilter>().sharedMesh,
            Is.SameAs(original.transform.Find("pCube2").GetComponent<MeshFilter>().sharedMesh));
        Assert.That(original.transform.Find("Fold"), Is.Null);
    }
}
