using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class FileIconThumbnailSetup
{
    const string OutputFolder = "Assets/Resources/Desktop File Icons";

    [MenuItem("Tools/Desktop Cleanup/Refresh File Icon Thumbnails")]
    public static void Generate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before refreshing file icon thumbnails.");
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(OutputFolder))
            AssetDatabase.CreateFolder("Assets/Resources", "Desktop File Icons");
        foreach (var name in new[] { "Word", "PDF", "Excel", "PPT", "Picture", "Text", "WeChat" })
            Generate(name, name, 0f, 0f);
        Generate("Minecraft Launcher", "Minecraft", 26f, -38f);
        Generate("Uninstall", "Uninstall", 10f, 0f);
    }

    static void Generate(string prefabName, string outputName, float pitch, float yaw)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/File Icons/" + prefabName + " File Icon.prefab");
        if (prefab == null)
            throw new MissingReferenceException("The " + prefabName + " file icon model is missing.");
        var preview = new PreviewRenderUtility();
        var previous = RenderTexture.active;
        var asyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        Texture2D image = null;
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, preview.camera.scene);
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                throw new InvalidOperationException("The file icon has no renderers.");
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            const float aspect = 320f / 360f;
            preview.camera.orthographic = true;
            preview.camera.aspect = aspect;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 100f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = Color.clear;
            var angled = Mathf.Abs(pitch) > 0.01f || Mathf.Abs(yaw) > 0.01f;
            if (angled)
            {
                var offset = Quaternion.Euler(pitch, yaw, 0f) * (Vector3.back * 8f);
                preview.camera.transform.position = bounds.center + offset;
                preview.camera.transform.LookAt(bounds.center);
                var right = preview.camera.transform.right;
                var up = preview.camera.transform.up;
                var extentX = Mathf.Abs(right.x) * bounds.extents.x + Mathf.Abs(right.y) * bounds.extents.y +
                    Mathf.Abs(right.z) * bounds.extents.z;
                var extentY = Mathf.Abs(up.x) * bounds.extents.x + Mathf.Abs(up.y) * bounds.extents.y +
                    Mathf.Abs(up.z) * bounds.extents.z;
                preview.camera.orthographicSize = Mathf.Max(extentY, extentX / aspect) * 1.08f;
                preview.lights[0].intensity = 1.35f;
                preview.lights[0].transform.rotation = Quaternion.Euler(46f, -24f, 0f);
                preview.lights[1].intensity = 0.55f;
                preview.lights[1].transform.rotation = Quaternion.Euler(14f, 128f, 0f);
                preview.ambientColor = new Color(0.58f, 0.58f, 0.58f);
            }
            else
            {
                preview.camera.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.x / aspect) * 1.04f;
                preview.camera.transform.position = bounds.center + Vector3.back * 8f;
                preview.camera.transform.LookAt(bounds.center);
                preview.lights[0].intensity = 1.2f;
                preview.lights[0].transform.rotation = Quaternion.identity;
                preview.lights[1].intensity = 0.7f;
                preview.lights[1].transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                preview.ambientColor = Color.gray;
            }
            preview.BeginPreview(new Rect(0, 0, 320, 360), GUIStyle.none);
            var initializingPipeline = UnityEngine.Rendering.RenderPipelineManager.currentPipeline == null;
            preview.Render(true);
            // The first batch-mode camera render initializes URP; capture a frame from the initialized pipeline.
            if (initializingPipeline)
                preview.Render(true);
            if (preview.EndPreview() is not RenderTexture rendered)
                throw new InvalidOperationException("The icon preview did not produce a render texture.");
            RenderTexture.active = rendered;
            image = new Texture2D(rendered.width, rendered.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, rendered.width, rendered.height), 0, 0);
            if (!rendered.sRGB)
            {
                var pixels = image.GetPixels();
                for (var i = 0; i < pixels.Length; i++)
                {
                    var alpha = pixels[i].a;
                    pixels[i] = pixels[i].gamma;
                    pixels[i].a = alpha;
                }
                image.SetPixels(pixels);
            }
            image.Apply();
            if (image.GetPixel(0, 0).a > 0.01f)
                throw new InvalidOperationException("File icon thumbnails must have transparent backgrounds.");
            var path = OutputFolder + "/" + outputName + ".png";
            File.WriteAllBytes(path, image.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 512;
            importer.filterMode = FilterMode.Bilinear;
            importer.SaveAndReimport();
        }
        finally
        {
            RenderTexture.active = previous;
            if (image != null) Object.DestroyImmediate(image);
            preview.Cleanup();
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
        }
    }
}
