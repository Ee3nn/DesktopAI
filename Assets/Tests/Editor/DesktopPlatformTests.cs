using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class DesktopPlatformTests
{
    static readonly Type PlatformType = Type.GetType("DesktopPlatform, Assembly-CSharp", true);
    static readonly Type BoundaryType = Type.GetType("AdaptivePlaneBoundary, Assembly-CSharp", true);

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (Application.isPlaying)
            yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator BothGameplayScenesAndFolderInteriorsUseDesktopPlatform()
    {
        yield return new EnterPlayMode();
        foreach (var sceneName in new[] { "MainFunctions", "level one" })
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/{sceneName}.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var skybox = RenderSettings.skybox;
            var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
            AssertPlatform(ground);
            Assert.That(RenderSettings.skybox, Is.SameAs(skybox));
            if (sceneName != "level one")
                continue;
            var navigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
            var folderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
            var navigator = (Component)Object.FindFirstObjectByType(navigatorType);
            Component math = null;
            foreach (Component folder in Object.FindObjectsByType(folderType, FindObjectsSortMode.None))
                if (folder.name == "Math")
                    math = folder;
            DesktopTestAccess.Invoke(navigatorType, "Enter", navigator, math);
            var deadline = Time.unscaledTime + 10f;
            while ((bool)navigatorType.GetProperty("isTransitioning").GetValue(navigator) && Time.unscaledTime < deadline)
                yield return null;
            yield return null;
            AssertPlatform((Component)Object.FindFirstObjectByType(BoundaryType));
            Assert.That(RenderSettings.skybox, Is.SameAs(skybox));
        }
    }

    [UnityTest]
    public IEnumerator MissingGroundMaterialDoesNotLeakMagentaAroundPlatformEdges()
    {
        yield return new EnterPlayMode();
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.position = Vector3.one * 1000f;
        ground.layer = 31;
        var source = ground.GetComponent<MeshRenderer>();
        source.sharedMaterial = null;
        var camera = new GameObject("Platform Material Regression Camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.cullingMask = 1 << 31;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.nearClipPlane = 0.01f;
        var target = new RenderTexture(384, 256, 24);
        var pixels = new Texture2D(384, 256, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        camera.targetTexture = target;
        try
        {
            camera.transform.position = ground.transform.position + new Vector3(6f, 1f, -7f);
            camera.transform.LookAt(ground.transform.position);
            int MagentaPixels()
            {
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                var count = 0;
                foreach (var color in pixels.GetPixels32())
                    if (color.r > 180 && color.b > 180 && color.g < 70)
                        count++;
                return count;
            }
            Assert.That(MagentaPixels(), Is.GreaterThan(500), "Reproduce the missing-material rendering before adding the platform.");
            var platform = (Behaviour)ground.AddComponent(PlatformType);
            foreach (var offset in new[] { new Vector3(6f, 1f, -7f), new Vector3(-6f, 0.05f, 3f),
                new Vector3(4f, -0.5f, -7f) })
            {
                camera.transform.position = ground.transform.position + offset;
                camera.transform.LookAt(ground.transform.position);
                Assert.That(MagentaPixels(), Is.Zero, $"No error-shader pixels at edge view {offset}.");
            }
            Assert.That(source.sharedMaterial, Is.Null, "Do not replace saved user material references.");
            Assert.That(ground.GetComponent<Collider>().enabled, Is.True);
            platform.enabled = false;
            Assert.That(source.forceRenderingOff, Is.False);
            source.forceRenderingOff = true;
            platform.enabled = true;
            platform.enabled = false;
            Assert.That(source.forceRenderingOff, Is.True, "Restore a pre-existing hidden-renderer state too.");
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            Object.Destroy(camera.gameObject);
            Object.Destroy(ground);
            Object.Destroy(target);
            Object.Destroy(pixels);
        }
    }

    [UnityTest]
    public IEnumerator ResizingAndReenablingPreserveGroundAndDoNotDuplicateVisuals()
    {
        yield return new EnterPlayMode();
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.position = Vector3.one * 100f;
        var originalMesh = ground.GetComponent<MeshFilter>().sharedMesh;
        var collider = ground.GetComponent<Collider>();
        var originalMaterial = ground.GetComponent<Renderer>().sharedMaterial;
        var platform = (Behaviour)ground.AddComponent(PlatformType);
        try
        {
            ground.transform.localScale = new Vector3(2f, 1f, 3f);
            yield return null;
            yield return null;
            Assert.That(ground.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(originalMesh));
            Assert.That(ground.GetComponent<Collider>(), Is.SameAs(collider));
            Assert.That(ground.GetComponent<Renderer>().sharedMaterial, Is.SameAs(originalMaterial),
                "Generated materials must never replace serialized scene material references.");
            Assert.That(ground.GetComponent<Renderer>().forceRenderingOff, Is.True);
            Assert.That(ground.GetComponentsInChildren<Collider>().Length, Is.EqualTo(1));
            var details = ground.transform.Find("Desktop Platform Visuals");
            Assert.That(details.GetComponent<Renderer>().bounds.size.x, Is.EqualTo(20f).Within(0.01f));
            Assert.That(details.GetComponent<Renderer>().bounds.size.z, Is.EqualTo(30f).Within(0.01f));
            Assert.That(details.GetComponent<Renderer>().bounds.min.y, Is.EqualTo(99.75f).Within(0.01f));
            platform.enabled = false;
            yield return null;
            Assert.That(ground.GetComponent<Renderer>().sharedMaterial, Is.SameAs(originalMaterial));
            Assert.That(ground.GetComponent<Renderer>().forceRenderingOff, Is.False);
            platform.enabled = true;
            yield return null;
            Assert.That(ground.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(2));
            Assert.That(ground.GetComponent<Renderer>().forceRenderingOff, Is.True);
        }
        finally
        {
            Object.Destroy(ground);
        }
    }

    static void AssertPlatform(Component ground)
    {
        Assert.That(ground, Is.Not.Null);
        Assert.That(ground.GetComponent(PlatformType), Is.Not.Null);
        Assert.That(ground.GetComponent<Renderer>().forceRenderingOff, Is.True,
            "The original ground may have no material and must not render through the platform.");
        var details = ground.transform.Find("Desktop Platform Visuals");
        Assert.That(details, Is.Not.Null);
        Assert.That(details.GetComponent<Renderer>().sharedMaterials[3].name, Is.EqualTo("Desktop Matte Surface"));
        Assert.That(details.GetComponent<Renderer>().sharedMaterials[3].GetFloat("_Smoothness"), Is.EqualTo(0.12f));
        Assert.That(details.GetComponentsInChildren<Collider>(), Is.Empty);
        Assert.That(details.GetComponent<MeshFilter>().sharedMesh.subMeshCount, Is.EqualTo(4));
        Assert.That(details.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(2), Is.EqualTo(24),
            "Cyan geometry should contain only the four edge strips, not decorative desktop blocks.");
        Assert.That(ground.transform.Find("Boundary West").GetComponent<BoxCollider>().enabled, Is.True);
    }
}
