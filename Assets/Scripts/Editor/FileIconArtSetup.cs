using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class FileIconArtSetup
{
    const string Folder = "Assets/Prefabs/File Icons/";

    [MenuItem("Tools/Desktop Cleanup/Build Presentation PDF and Picture Art")]
    public static void Generate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before rebuilding file art.");
        foreach (var name in new[] { "PPT", "PDF", "Picture", "Text" })
            Generate(name);
        GenerateMinecraftLauncher();
        GenerateWeChat();
        GenerateUninstall();
        EnsureFoldedEdges();
        AssetDatabase.SaveAssets();
    }

    public static void EnsureFoldedEdges()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before updating file art.");
        AddMissingFold("Word", "Page");
        AddMissingFold("Excel", "pCube1");
        AssetDatabase.SaveAssets();
    }

    static void AddMissingFold(string name, string pageName)
    {
        var path = Folder + name + " File Icon.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        GameObject pageParts = null;
        try
        {
            if (root.transform.Find("Fold") != null)
                return;
            var page = root.transform.Find(pageName)?.GetComponent<MeshFilter>();
            if (page == null || page.sharedMesh == null)
                throw new MissingReferenceException(name + " requires its original page mesh.");
            var bounds = new Bounds(page.transform.TransformPoint(page.sharedMesh.vertices[0]), Vector3.zero);
            foreach (var vertex in page.sharedMesh.vertices)
                bounds.Encapsulate(page.transform.TransformPoint(vertex));
            if (bounds.size.x <= 0f || bounds.size.y <= 0f || bounds.size.z <= 0f)
                throw new InvalidOperationException(name + " has an invalid page size.");

            pageParts = new GameObject(root.name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pageParts, root.scene);
            FoldedPage(pageParts, page.GetComponent<MeshRenderer>().sharedMaterial,
                Material(name + " Edge", new Color(0.48f, 0.5f, 0.52f)));
            // Fit the shared page to the existing artwork, including the Maya variant's rotated, tiny local coordinates.
            var fit = Matrix4x4.TRS(bounds.center, Quaternion.identity,
                new Vector3(bounds.size.x / 2f, bounds.size.y / 2.7f, bounds.size.z / 0.1f)) *
                Matrix4x4.Translate(new Vector3(-0.1f, 0f, 0f));
            foreach (var filter in pageParts.GetComponentsInChildren<MeshFilter>())
            {
                var isPage = filter.name == "Page";
                var matrix = (isPage ? page.transform.worldToLocalMatrix : root.transform.worldToLocalMatrix) * fit;
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                for (var i = 0; i < vertices.Length; i++)
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                if (isPage)
                {
                    page.sharedMesh = mesh;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(page);
                }
                else
                {
                    filter.transform.SetParent(root.transform, false);
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            if (pageParts != null) Object.DestroyImmediate(pageParts);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void FoldedPage(GameObject root, Material white, Material edge, Material foldMaterial = null)
    {
        Part(root, "Page Edge", Extrude(Page(0.025f), -0.035f, 0.035f), edge);
        Part(root, "Page", Extrude(Page(0f), -0.05f, 0.05f), white);
        Face(root, "Fold Edge", Extrude(new[] { new Vector2(0.6f, 1.35f), new Vector2(0.6f, 0.85f),
            new Vector2(1.1f, 0.85f) }, -0.07f, -0.051f), edge, false);
        Face(root, "Fold", Extrude(new[] { new Vector2(0.63f, 1.28f), new Vector2(0.63f, 0.88f),
            new Vector2(1.03f, 0.88f) }, -0.085f, -0.071f), foldMaterial ?? white, false);
    }

    static void Generate(string name)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject(name + " File Icon");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            if (name == "Text")
            {
                var paper = Material("Text Paper White", new Color(0.99f, 0.99f, 0.99f));
                var border = Material("Text Edge", new Color(0.58f, 0.61f, 0.65f));
                var fold = Material("Text Fold", new Color(0.90f, 0.92f, 0.94f));
                var line = Material("Text Line", new Color(0.63f, 0.66f, 0.70f));
                FoldedPage(root, paper, border, fold);
                var lines = new List<Mesh>();
                const int lineCount = 14;
                const float topY = 1.05f;
                const float stepY = 0.165f;
                const float lineHeight = 0.044f;
                for (var i = 0; i < lineCount; i++)
                {
                    var y = topY - i * stepY;
                    var width = i < 3 ? 1.10f : 1.52f;
                    lines.Add(RectBar(-0.66f, y, width, lineHeight, -0.074f, -0.052f));
                }
                // Mirror along Z so the shortened top lines stay clear of the cut fold corner on both sides.
                Face(root, "Text Lines", Merge(lines.ToArray()), line, false);
                PrefabUtility.SaveAsPrefabAsset(root, Folder + name + " File Icon.prefab");
                return;
            }
            var white = Material("Paper White", new Color(0.98f, 0.98f, 0.97f));
            var edge = Material(name + " Edge", new Color(0.48f, 0.5f, 0.52f));
            FoldedPage(root, white, edge);
            if (name == "Picture")
            {
                var blue = Material("Picture Blue", new Color(0.05f, 0.55f, 1f));
                var sky = Material("Picture Sky", new Color(0.38f, 0.83f, 1f));
                var mountain = Material("Picture Mountain", new Color(0.02f, 0.39f, 0.92f));
                Face(root, "Picture Frame", Box(-0.67f, -0.98f, 1.54f, 1.91f, 0.12f, -0.09f), white);
                Face(root, "Sky", Box(-0.61f, -0.92f, 1.42f, 1.79f, 0.1f, -0.12f), sky);
                Face(root, "Sun", Extrude(Circle(new Vector2(-0.27f, 0.48f), 0.16f), -0.15f, -0.125f), white);
                Face(root, "Distant Mountain", Extrude(new[] { new Vector2(-0.6f, -0.85f),
                    new Vector2(-0.6f, -0.32f), new Vector2(-0.08f, 0.24f), new Vector2(0.8f, -0.85f) },
                    -0.15f, -0.125f), blue);
                Face(root, "Near Mountain", Extrude(new[] { new Vector2(-0.6f, -0.86f),
                    new Vector2(0.31f, 0.02f), new Vector2(0.8f, -0.32f), new Vector2(0.8f, -0.86f) },
                    -0.18f, -0.155f), mountain);
            }
            else
            {
                var main = Material(name + " Main", name == "PPT" ? new Color(1f, 0.39f, 0.06f) : new Color(0.94f, 0.13f, 0.22f));
                var dark = Material(name + " Dark", name == "PPT" ? new Color(0.82f, 0.26f, 0.03f) : new Color(0.79f, 0.06f, 0.13f));
                var light = Material(name + " Light", name == "PPT" ? new Color(1f, 0.57f, 0.25f) : new Color(1f, 0.29f, 0.38f));
                var detail = Material(name + " Detail", name == "PPT" ? new Color(1f, 0.86f, 0.76f) : new Color(0.99f, 0.88f, 0.9f));
                Face(root, "Badge", Box(-1.3f, -0.7f, 1.55f, 1.55f, 0.2f, -0.13f), main);
                Face(root, "Badge Side", Box(-0.1f, -0.7f, 0.35f, 1.55f, 0.16f, -0.155f), light);
                Face(root, "Badge Bottom", Box(-1.3f, -0.7f, 1.55f, 0.35f, 0.16f, -0.18f), dark);
                Mesh letter;
                if (name == "PPT")
                {
                    var source = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "P Letter.asset");
                    if (source == null) throw new MissingReferenceException("The existing extruded P mesh is required.");
                    letter = Object.Instantiate(source);
                    var bounds = letter.bounds;
                    var vertices = letter.vertices;
                    for (var i = 0; i < vertices.Length; i++)
                        vertices[i] = new Vector3(
                            -0.95f + (vertices[i].x - bounds.min.x) / bounds.size.x * 0.65f,
                            -0.15f + (vertices[i].y - bounds.min.y) / bounds.size.y * 0.83f,
                            -0.23f + (vertices[i].z - bounds.min.z) / bounds.size.z * 0.025f);
                    letter.vertices = vertices;
                    letter.RecalculateBounds();
                    letter.RecalculateNormals();
                }
                else
                {
                    letter = Merge(
                        Box(-0.79f, -0.12f, 0.13f, 0.79f, 0.01f, -0.23f),
                        PdfUpperBowl(),
                        Loop(new Vector2(-0.85f, 0.07f), new Vector2(0.22f, 0.19f), 0.12f, -0.23f));
                }
                Face(root, "Letter P", letter, white);
                Face(root, "Document Block", Box(0.38f, -0.42f, 0.46f, 0.46f, 0.08f, -0.09f), detail);
                Face(root, "Text Line 1", Box(0.35f, -0.72f, 0.49f, 0.13f, 0.06f, -0.09f), detail);
                Face(root, "Bottom Text Line", Box(-0.64f, -1.03f, 1.48f, 0.13f, 0.06f, -0.09f), detail);
            }
            PrefabUtility.SaveAsPrefabAsset(root, Folder + name + " File Icon.prefab");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static Mesh RectBar(float x, float y, float width, float height, float front, float back) =>
        Extrude(new[]
        {
            new Vector2(x, y),
            new Vector2(x + width, y),
            new Vector2(x + width, y + height),
            new Vector2(x, y + height)
        }, front, back);

    static void GenerateMinecraftLauncher()
    {
        var topTex = SavePixelTexture("Minecraft Grass Top", BuildMinecraftGrassTopPixels());
        var sideTex = SavePixelTexture("Minecraft Grass Side", BuildMinecraftGrassSidePixels());
        var bottomTex = SavePixelTexture("Minecraft Dirt Bottom", BuildMinecraftDirtBottomPixels());

        var topMat = TexturedMaterial("Minecraft Grass Top", topTex, 0.08f);
        var sideMat = TexturedMaterial("Minecraft Grass Side", sideTex, 0.08f);
        var bottomMat = TexturedMaterial("Minecraft Dirt Bottom", bottomTex, 0.08f);

        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Minecraft Launcher File Icon");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var cube = CreateSubdividedBlockMesh(1f, 4);
            var meshPath = Folder + "Minecraft Launcher File Icon Grass Block.asset";
            cube.name = "Minecraft Launcher File Icon Grass Block";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing == null)
                AssetDatabase.CreateAsset(cube, meshPath);
            else
            {
                EditorUtility.CopySerialized(cube, existing);
                Object.DestroyImmediate(cube);
                cube = existing;
                EditorUtility.SetDirty(cube);
            }
            var block = new GameObject("Grass Block", typeof(MeshFilter), typeof(MeshRenderer));
            block.transform.SetParent(root.transform, false);
            block.GetComponent<MeshFilter>().sharedMesh = cube;
            block.GetComponent<MeshRenderer>().sharedMaterials = new[] { topMat, sideMat, bottomMat };
            PrefabUtility.SaveAsPrefabAsset(root, Folder + "Minecraft Launcher File Icon.prefab");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static Mesh CreateSubdividedBlockMesh(float half, int divisions)
    {
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var topTris = new List<int>();
        var sideTris = new List<int>();
        var bottomTris = new List<int>();

        void AddFace(Vector3 normal, Vector3 right, Vector3 up, List<int> triangles)
        {
            var start = vertices.Count;
            var stride = divisions + 1;
            for (var iy = 0; iy <= divisions; iy++)
            {
                var v = iy / (float)divisions;
                for (var ix = 0; ix <= divisions; ix++)
                {
                    var u = ix / (float)divisions;
                    var point = normal * half + right * ((u * 2f - 1f) * half) + up * ((v * 2f - 1f) * half);
                    vertices.Add(point);
                    normals.Add(normal);
                    uvs.Add(new Vector2(u, v));
                }
            }
            for (var iy = 0; iy < divisions; iy++)
            {
                for (var ix = 0; ix < divisions; ix++)
                {
                    var bl = start + iy * stride + ix;
                    var br = bl + 1;
                    var tl = bl + stride;
                    var tr = tl + 1;
                    triangles.Add(bl); triangles.Add(tl); triangles.Add(tr);
                    triangles.Add(bl); triangles.Add(tr); triangles.Add(br);
                }
            }
        }

        AddFace(Vector3.up, Vector3.right, Vector3.forward, topTris);
        AddFace(Vector3.back, Vector3.right, Vector3.up, sideTris);
        AddFace(Vector3.forward, Vector3.left, Vector3.up, sideTris);
        AddFace(Vector3.right, Vector3.forward, Vector3.up, sideTris);
        AddFace(Vector3.left, Vector3.back, Vector3.up, sideTris);
        AddFace(Vector3.down, Vector3.right, Vector3.back, bottomTris);

        var mesh = new Mesh { subMeshCount = 3 };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(topTris, 0);
        mesh.SetTriangles(sideTris, 1);
        mesh.SetTriangles(bottomTris, 2);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Texture2D SavePixelTexture(string name, Color32[] pixels)
    {
        var path = Folder + name + ".png";
        var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        try
        {
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }
        finally { Object.DestroyImmediate(texture); }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.sRGBTexture = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material TexturedMaterial(string name, Texture2D texture, float smoothness)
    {
        var path = Folder + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit is required for file art.");
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", Color.white);
        material.SetTexture("_BaseMap", texture);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Color32 MinecraftColor(char code) => code switch
    {
        '0' => new Color32(128, 210, 82, 255),
        '1' => new Color32(107, 192, 62, 255),
        '2' => new Color32(90, 171, 50, 255),
        '3' => new Color32(72, 146, 39, 255),
        '4' => new Color32(58, 121, 30, 255),
        'a' => new Color32(171, 125, 86, 255),
        'b' => new Color32(145, 102, 66, 255),
        'c' => new Color32(121, 82, 52, 255),
        'd' => new Color32(94, 61, 35, 255),
        'e' => new Color32(68, 42, 22, 255),
        's' => new Color32(162, 162, 162, 255),
        't' => new Color32(128, 128, 128, 255),
        _ => new Color32(145, 102, 66, 255)
    };

    static Color32[] PixelsFromRows(string[] rowsTopToBottom)
    {
        var pixels = new Color32[16 * 16];
        for (var row = 0; row < 16; row++)
        {
            var line = rowsTopToBottom[row];
            var y = 15 - row;
            for (var x = 0; x < 16; x++)
                pixels[y * 16 + x] = MinecraftColor(line[x]);
        }
        return pixels;
    }

    static Color32[] BuildMinecraftGrassTopPixels() => PixelsFromRows(new[]
    {
        "1201213210212012",
        "2012301201321201",
        "0120122123012132",
        "1312013012120310",
        "2103121230213021",
        "0212202101321213",
        "1031013212012021",
        "2120231021130102",
        "1201312103201231",
        "3022101321023102",
        "0130212012310213",
        "2101320130121320",
        "1320103201203101",
        "0213021023120232",
        "2012130120312010",
        "1230212312021321"
    });

    static Color32[] BuildMinecraftDirtBottomPixels() => PixelsFromRows(new[]
    {
        "bcabdbcbacbdabcb",
        "cabdbcabscbabdca",
        "abcbdacbabdbcbab",
        "dbabctbacbdabcbd",
        "cbdacbabcbdabacb",
        "bacbdbcsabcbdacb",
        "abcbdabcbdacbabd",
        "cdbabcbdabcbtdab",
        "bacbdabscbdabcbc",
        "dbcbdacbabcbdbac",
        "cabdbacbdabcbabd",
        "abscbdabcbdabctb",
        "bdcbabcbdacbabcb",
        "cabdbacbtdabcbda",
        "abcbdacbabscbdab",
        "dbacbabcdbabcbdc"
    });

    static Color32[] BuildMinecraftGrassSidePixels()
    {
        var pixels = BuildMinecraftDirtBottomPixels();
        int[] overhang = { 4, 3, 2, 4, 5, 3, 4, 3, 2, 4, 3, 5, 4, 2, 3, 4 };
        string[] grassPalette =
        {
            "1021120121021120",
            "2112201212102212",
            "2321322132312321",
            "3233233223233233",
            "4344344344344344"
        };
        for (var x = 0; x < 16; x++)
        {
            var depth = overhang[x];
            for (var d = 0; d < depth; d++)
            {
                var y = 15 - d;
                var code = d == depth - 1 ? (grassPalette[Mathf.Min(4, d + 1)][x]) : grassPalette[d][x];
                pixels[y * 16 + x] = MinecraftColor(code);
            }
            var shadowY = 15 - depth;
            if (shadowY >= 0)
                pixels[shadowY * 16 + x] = MinecraftColor('e');
        }
        return pixels;
    }

    static void GenerateWeChat()
    {
        var green = Material("WeChat Green", new Color(0.01f, 0.85f, 0.34f));
        green.SetColor("_BaseColor", new Color(0.01f, 0.85f, 0.34f));
        green.SetFloat("_Smoothness", 0.22f);
        EditorUtility.SetDirty(green);
        var rim = Material("WeChat Rim", new Color(0.01f, 0.72f, 0.27f));
        rim.SetColor("_BaseColor", new Color(0.01f, 0.72f, 0.27f));
        rim.SetFloat("_Smoothness", 0.25f);
        EditorUtility.SetDirty(rim);
        var white = Material("WeChat White", new Color(0.99f, 0.99f, 0.99f));
        white.SetColor("_BaseColor", new Color(0.99f, 0.99f, 0.99f));
        white.SetFloat("_Smoothness", 0.18f);
        EditorUtility.SetDirty(white);

        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("WeChat File Icon");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);

            Part(root, "Tile Rim", Extrude(Rounded(-1.10f, -1.10f, 2.20f, 2.20f, 0.50f, 12), -0.11f, 0.11f), rim);
            Part(root, "Tile Face", Extrude(Rounded(-1.06f, -1.06f, 2.12f, 2.12f, 0.47f, 12), -0.14f, 0.14f), green);

            var backBubble = SpeechBubble(new Vector2(-0.20f, 0.20f), 0.64f, 0.52f, 224f, 244f, new Vector2(-0.600f, -0.365f));
            var backEyes = Merge(
                Extrude(Circle(new Vector2(-0.41f, 0.33f), 0.080f), -0.198f, -0.175f),
                Extrude(Circle(new Vector2(0.01f, 0.33f), 0.080f), -0.198f, -0.175f));
            var frontHalo = SpeechBubble(new Vector2(0.30f, -0.23f), 0.575f, 0.475f, 296f, 316f, new Vector2(0.690f, -0.735f));
            var frontBubble = SpeechBubble(new Vector2(0.30f, -0.23f), 0.52f, 0.42f, 296f, 316f, new Vector2(0.645f, -0.685f));
            var frontEyes = Merge(
                Extrude(Circle(new Vector2(0.13f, -0.14f), 0.066f), -0.250f, -0.228f),
                Extrude(Circle(new Vector2(0.47f, -0.14f), 0.066f), -0.250f, -0.228f));

            SymmetricFace(root, "Back Bubble", Extrude(backBubble, -0.185f, -0.135f), white);
            SymmetricFace(root, "Back Eyes", backEyes, green);
            SymmetricFace(root, "Front Bubble Gap", Extrude(frontHalo, -0.196f, -0.135f), green);
            SymmetricFace(root, "Front Bubble", Extrude(frontBubble, -0.238f, -0.185f), white);
            SymmetricFace(root, "Front Eyes", frontEyes, green);

            PrefabUtility.SaveAsPrefabAsset(root, Folder + "WeChat File Icon.prefab");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static List<Vector2> SpeechBubble(Vector2 center, float rx, float ry,
        float tailStartDeg, float tailEndDeg, Vector2 tailTip)
    {
        const int steps = 48;
        var points = new List<Vector2>(steps + 3);
        var tailAdded = false;
        for (var i = 0; i < steps; i++)
        {
            var deg = i * (360f / steps);
            if (deg > tailStartDeg && deg < tailEndDeg)
            {
                if (!tailAdded)
                {
                    points.Add(EllipsePoint(center, rx, ry, tailStartDeg));
                    points.Add(tailTip);
                    points.Add(EllipsePoint(center, rx, ry, tailEndDeg));
                    tailAdded = true;
                }
                continue;
            }
            points.Add(EllipsePoint(center, rx, ry, deg));
        }
        return points;
    }

    static Vector2 EllipsePoint(Vector2 center, float rx, float ry, float degrees)
    {
        var rad = degrees * Mathf.Deg2Rad;
        return center + new Vector2(Mathf.Cos(rad) * rx, Mathf.Sin(rad) * ry);
    }

    static void SymmetricFace(GameObject root, string name, Mesh mesh, Material material)
    {
        var part = Part(root, name, mesh, material);
        var back = new GameObject(name + " Back", typeof(MeshFilter), typeof(MeshRenderer));
        back.transform.SetParent(root.transform, false);
        back.GetComponent<MeshFilter>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
        back.GetComponent<MeshRenderer>().sharedMaterial = material;
        back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
    }

    static void GenerateUninstall()
    {
        var bodyMat = Material("Uninstall Bin White", new Color(0.99f, 0.99f, 1.0f));
        bodyMat.SetColor("_BaseColor", new Color(0.99f, 0.99f, 1.0f));
        bodyMat.SetFloat("_Smoothness", 0.26f);
        EditorUtility.SetDirty(bodyMat);
        var interiorMat = Material("Uninstall Bin Interior", new Color(0.84f, 0.86f, 0.89f));
        interiorMat.SetColor("_BaseColor", new Color(0.84f, 0.86f, 0.89f));
        interiorMat.SetFloat("_Smoothness", 0.14f);
        EditorUtility.SetDirty(interiorMat);
        var greenMat = Material("Uninstall Recycle Green", new Color(0.45f, 0.82f, 0.28f));
        greenMat.SetColor("_BaseColor", new Color(0.45f, 0.82f, 0.28f));
        greenMat.SetFloat("_Smoothness", 0.20f);
        EditorUtility.SetDirty(greenMat);

        const float bottomY = -1.01f;
        const float topY = 0.96f;
        const float bottomRadius = 0.62f;
        const float topRadius = 0.93f;

        var outerProfile = new List<Vector2>
        {
            new(0f, -1.05f),
            new(0.58f, -1.05f),
            new(bottomRadius, bottomY)
        };
        const int wallRings = 6;
        for (var i = 1; i <= wallRings; i++)
        {
            var t = i / (float)wallRings;
            outerProfile.Add(new Vector2(Mathf.Lerp(bottomRadius, topRadius, t), Mathf.Lerp(bottomY, topY, t)));
        }
        outerProfile.Add(new Vector2(0.95f, 1.00f));
        outerProfile.Add(new Vector2(0.94f, 1.035f));
        outerProfile.Add(new Vector2(0.90f, 1.05f));
        outerProfile.Add(new Vector2(0.855f, 1.03f));
        outerProfile.Add(new Vector2(0.845f, 0.97f));

        var interiorProfile = new[]
        {
            new Vector2(0.845f, 0.97f),
            new Vector2(0.81f, 0.72f),
            new Vector2(0.76f, 0.40f),
            new Vector2(0.69f, 0.05f),
            new Vector2(0.55f, -0.84f),
            new Vector2(0f, -0.84f)
        };

        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Uninstall File Icon");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);

            Part(root, "Bin Body", LatheMesh(outerProfile, 36), bodyMat);
            Part(root, "Bin Interior", LatheMesh(interiorProfile, 36), interiorMat);
            var recycleMesh = BuildCurvedRecycleSymbol(-0.01f, bottomY, topY, bottomRadius, topRadius);
            SymmetricFace(root, "Recycle Symbol", recycleMesh, greenMat);

            PrefabUtility.SaveAsPrefabAsset(root, Folder + "Uninstall File Icon.prefab");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static Mesh LatheMesh(IReadOnlyList<Vector2> profile, int radialSegments)
    {
        var segNormals = new Vector2[profile.Count - 1];
        for (var i = 0; i < segNormals.Length; i++)
        {
            var delta = profile[i + 1] - profile[i];
            // (dy, -dr) matches the outward normal direction of T_p x T_a in radial/vertical space.
            segNormals[i] = new Vector2(delta.y, -delta.x).normalized;
        }

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();
        for (var i = 0; i < profile.Count - 1; i++)
        {
            var p0 = profile[i];
            var p1 = profile[i + 1];
            var n0 = segNormals[i];
            if (i > 0 && Vector2.Dot(segNormals[i - 1], segNormals[i]) > 0.65f)
                n0 = (segNormals[i - 1] + segNormals[i]).normalized;
            var n1 = segNormals[i];
            if (i < segNormals.Length - 1 && Vector2.Dot(segNormals[i], segNormals[i + 1]) > 0.65f)
                n1 = (segNormals[i] + segNormals[i + 1]).normalized;

            var start = vertices.Count;
            for (var s = 0; s <= radialSegments; s++)
            {
                var angle = (s % radialSegments) * (Mathf.PI * 2f / radialSegments);
                var sin = Mathf.Sin(angle);
                var cos = Mathf.Cos(angle);
                vertices.Add(new Vector3(p0.x * sin, p0.y, -p0.x * cos));
                normals.Add(p0.x <= 0.0001f ? new Vector3(0f, Mathf.Sign(n0.y), 0f)
                    : new Vector3(n0.x * sin, n0.y, -n0.x * cos).normalized);
                vertices.Add(new Vector3(p1.x * sin, p1.y, -p1.x * cos));
                normals.Add(p1.x <= 0.0001f ? new Vector3(0f, Mathf.Sign(n1.y), 0f)
                    : new Vector3(n1.x * sin, n1.y, -n1.x * cos).normalized);
            }
            for (var s = 0; s < radialSegments; s++)
            {
                var i00 = start + s * 2;
                var i10 = i00 + 1;
                var i01 = i00 + 2;
                var i11 = i00 + 3;
                if (p0.x > 0.0001f)
                {
                    triangles.Add(i00); triangles.Add(i10); triangles.Add(i01);
                }
                if (p1.x > 0.0001f)
                {
                    triangles.Add(i10); triangles.Add(i11); triangles.Add(i01);
                }
            }
        }
        var mesh = new Mesh();
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh BuildCurvedRecycleSymbol(float centerY, float bottomY, float topY,
        float bottomRadius, float topRadius)
    {
        const float rMid = 0.38f;
        const float halfWidth = 0.066f;
        const float wingHalfWidth = 0.118f;
        const float dBack = -0.008f;
        const float dFront = 0.028f;

        var c0 = new Vector2(0f, rMid);
        var c1 = new Vector2(rMid * 0.8660254f, -rMid * 0.5f);
        var c2 = new Vector2(-rMid * 0.8660254f, -rMid * 0.5f);

        // Canonical ribbon centerline wrapping the top corner clockwise toward the right edge.
        var pTail = Vector2.Lerp(c2, c0, 0.67f);
        var pCornerIn = Vector2.Lerp(c2, c0, 0.82f);
        var pCornerOut = Vector2.Lerp(c0, c1, 0.18f);
        var pNeck = Vector2.Lerp(c0, c1, 0.31f);
        var pTip = Vector2.Lerp(c0, c1, 0.53f);

        var spine = new List<Vector2> { pTail, Vector2.Lerp(pTail, pCornerIn, 0.5f) };
        const int arcSteps = 6;
        for (var i = 0; i <= arcSteps; i++)
        {
            var t = i / (float)arcSteps;
            var omt = 1f - t;
            spine.Add(omt * omt * pCornerIn + 2f * omt * t * c0 + t * t * pCornerOut);
        }
        spine.Add(Vector2.Lerp(pCornerOut, pNeck, 0.5f));
        spine.Add(pNeck);

        var ribbonLeft = new Vector2[spine.Count];
        var ribbonRight = new Vector2[spine.Count];
        for (var i = 0; i < spine.Count; i++)
        {
            var dir = i == 0 ? (spine[1] - spine[0]).normalized :
                i == spine.Count - 1 ? (spine[i] - spine[i - 1]).normalized :
                ((spine[i] - spine[i - 1]).normalized + (spine[i + 1] - spine[i]).normalized).normalized;
            var outward = new Vector2(-dir.y, dir.x);
            ribbonLeft[i] = spine[i] + outward * halfWidth;
            ribbonRight[i] = spine[i] - outward * halfWidth;
        }

        var outDir = (pTip - pNeck).normalized;
        var outNormal = new Vector2(-outDir.y, outDir.x);

        Vector3 Map(Vector2 uv, float relief)
        {
            var y = centerY + uv.y;
            var r = Mathf.Lerp(bottomRadius, topRadius, Mathf.Clamp01((y - bottomY) / (topY - bottomY)));
            var theta = uv.x / r;
            var rad = r + relief;
            return new Vector3(rad * Mathf.Sin(theta), y, -rad * Mathf.Cos(theta));
        }

        Vector2 Rotate(Vector2 p, float deg)
        {
            var rad = deg * Mathf.Deg2Rad;
            var c = Mathf.Cos(rad);
            var s = Mathf.Sin(rad);
            return new Vector2(p.x * c - p.y * s, p.x * s + p.y * c);
        }

        var pieces = new List<Mesh>();
        for (var arrow = 0; arrow < 3; arrow++)
        {
            var rot = -120f * arrow;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            void AddQuadPrism(Vector2 a, Vector2 b, Vector2 c, Vector2 d,
                bool capAB, bool capBC, bool capCD, bool capDA)
            {
                var fa = Map(a, dFront); var fb = Map(b, dFront); var fc = Map(c, dFront); var fd = Map(d, dFront);
                var ba = Map(a, dBack); var bb = Map(b, dBack); var bc = Map(c, dBack); var bd = Map(d, dBack);
                void Tri(Vector3 p, Vector3 q, Vector3 r)
                {
                    if (Vector3.Cross(q - p, r - p).sqrMagnitude < 1e-10f)
                        return;
                    var idx = vertices.Count;
                    vertices.Add(p); vertices.Add(q); vertices.Add(r);
                    triangles.Add(idx); triangles.Add(idx + 1); triangles.Add(idx + 2);
                }
                void FaceQuad(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
                {
                    Tri(p, q, r);
                    Tri(p, r, s);
                }
                // Front (-Z outward) and back (+Z inward) faces.
                FaceQuad(fa, fd, fc, fb);
                FaceQuad(ba, bb, bc, bd);
                if (capAB) FaceQuad(fa, fb, bb, ba);
                if (capBC) FaceQuad(fb, fc, bc, bb);
                if (capCD) FaceQuad(fc, fd, bd, bc);
                if (capDA) FaceQuad(fd, fa, ba, bd);
            }

            for (var i = 0; i < spine.Count - 1; i++)
            {
                var l0 = Rotate(ribbonLeft[i], rot);
                var r0 = Rotate(ribbonRight[i], rot);
                var l1 = Rotate(ribbonLeft[i + 1], rot);
                var r1 = Rotate(ribbonRight[i + 1], rot);
                var m0 = (l0 + r0) * 0.5f;
                var m1 = (l1 + r1) * 0.5f;
                var isFirst = i == 0;
                var isLast = i == spine.Count - 2;
                AddQuadPrism(l0, m0, m1, l1, isFirst, false, isLast, true);
                AddQuadPrism(m0, r0, r1, m1, isFirst, true, isLast, false);
            }

            const int headRows = 4;
            var wingL = pNeck + outNormal * wingHalfWidth;
            var wingR = pNeck - outNormal * wingHalfWidth;
            for (var row = 0; row < headRows; row++)
            {
                var t0 = row / (float)headRows;
                var t1 = (row + 1) / (float)headRows;
                var hl0 = Rotate(Vector2.Lerp(wingL, pTip, t0), rot);
                var hr0 = Rotate(Vector2.Lerp(wingR, pTip, t0), rot);
                var hl1 = Rotate(Vector2.Lerp(wingL, pTip, t1), rot);
                var hr1 = Rotate(Vector2.Lerp(wingR, pTip, t1), rot);
                var hm0 = (hl0 + hr0) * 0.5f;
                var hm1 = (hl1 + hr1) * 0.5f;
                var isBase = row == 0;
                var isTip = row == headRows - 1;
                AddQuadPrism(hl0, hm0, hm1, hl1, isBase, false, isTip, true);
                AddQuadPrism(hm0, hr0, hr1, hm1, isBase, true, isTip, false);
            }

            var arrowMesh = new Mesh();
            arrowMesh.SetVertices(vertices);
            arrowMesh.SetTriangles(triangles, 0);
            arrowMesh.RecalculateNormals();
            arrowMesh.RecalculateBounds();
            pieces.Add(arrowMesh);
        }
        return Merge(pieces.ToArray());
    }

    static Material Material(string name, Color color)
    {
        var path = Folder + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit is required for file art.");
        material = new Material(shader) { name = name, color = color };
        material.SetFloat("_Smoothness", 0.25f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static GameObject Part(GameObject root, string name, Mesh mesh, Material material)
    {
        var path = Folder + root.name + " " + name + ".asset";
        mesh.name = root.name + " " + name;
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
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
        return part;
    }

    static void Face(GameObject root, string name, Mesh mesh, Material material, bool readableBack = true)
    {
        var part = Part(root, name, mesh, material);
        var savedMesh = part.GetComponent<MeshFilter>().sharedMesh;
        if (!readableBack)
        {
            var backMesh = Object.Instantiate(savedMesh);
            var vertices = backMesh.vertices;
            for (var i = 0; i < vertices.Length; i++) vertices[i].z = -vertices[i].z;
            var triangles = backMesh.triangles;
            for (var i = 0; i < triangles.Length; i += 3)
                (triangles[i], triangles[i + 2]) = (triangles[i + 2], triangles[i]);
            backMesh.vertices = vertices;
            backMesh.triangles = triangles;
            backMesh.RecalculateNormals();
            backMesh.RecalculateBounds();
            Part(root, name + " Back", backMesh, material);
            return;
        }
        var back = new GameObject(name + " Back", typeof(MeshFilter), typeof(MeshRenderer));
        back.transform.SetParent(root.transform, false);
        back.GetComponent<MeshFilter>().sharedMesh = savedMesh;
        back.GetComponent<MeshRenderer>().sharedMaterial = material;
        back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        back.transform.localPosition = Vector3.right * (savedMesh.bounds.center.x * 2f);
    }

    static List<Vector2> Page(float margin)
    {
        var outline = Rounded(-0.9f - margin, -1.35f - margin, 2f + margin * 2f, 2.7f + margin * 2f, 0.16f);
        var clipped = new List<Vector2>();
        var limit = 1.95f + margin;
        for (var i = 0; i < outline.Count; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Count];
            var da = a.x + a.y - limit;
            var db = b.x + b.y - limit;
            if (da <= 0f) clipped.Add(a);
            if ((da < 0f && db > 0f) || (da > 0f && db < 0f))
                clipped.Add(Vector2.Lerp(a, b, da / (da - db)));
        }
        return clipped;
    }

    internal static List<Vector2> Rounded(float x, float y, float width, float height, float radius, int stepsPerCorner = 6)
    {
        var points = new List<Vector2>();
        var centers = new[] { new Vector2(x + width - radius, y + radius),
            new Vector2(x + width - radius, y + height - radius),
            new Vector2(x + radius, y + height - radius), new Vector2(x + radius, y + radius) };
        var stepAngle = 90f / stepsPerCorner;
        for (var corner = 0; corner < 4; corner++)
            for (var step = 0; step <= stepsPerCorner; step++)
            {
                var angle = (-90f + corner * 90f + step * stepAngle) * Mathf.Deg2Rad;
                points.Add(centers[corner] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        return points;
    }

    static List<Vector2> Circle(Vector2 center, float radius)
    {
        var points = new List<Vector2>();
        for (var i = 0; i < 32; i++)
        {
            var angle = i * Mathf.PI / 16f;
            points.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
        }
        return points;
    }

    static Mesh Box(float x, float y, float width, float height, float radius, float front) =>
        Extrude(Rounded(x, y, width, height, radius), front, front + 0.02f);

    static Mesh Loop(Vector2 center, Vector2 radius, float stroke, float front)
    {
        var pieces = new Mesh[32];
        for (var i = 0; i < pieces.Length; i++)
        {
            var a = i * Mathf.PI / 16f;
            var b = (i + 1) * Mathf.PI / 16f;
            var va = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var vb = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
            pieces[i] = Extrude(new[] { center + va * radius, center + vb * radius,
                center + vb * (radius - Vector2.one * stroke), center + va * (radius - Vector2.one * stroke) },
                front, front + 0.02f);
        }
        return Merge(pieces);
    }

    static Mesh PdfUpperBowl()
    {
        var points = new List<Vector2> { new(-0.79f, 0.24f), new(-0.56f, 0.24f) };
        for (var i = 1; i <= 16; i++)
        {
            var angle = (-90f + i * 180f / 16f) * Mathf.Deg2Rad;
            points.Add(new Vector2(-0.56f + Mathf.Cos(angle) * 0.26f, 0.455f + Mathf.Sin(angle) * 0.215f));
        }
        points.Add(new Vector2(-0.79f, 0.67f));
        points.Add(new Vector2(-0.66f, 0.55f));
        points.Add(new Vector2(-0.56f, 0.55f));
        for (var i = 1; i <= 16; i++)
        {
            var angle = (90f - i * 180f / 16f) * Mathf.Deg2Rad;
            points.Add(new Vector2(-0.56f + Mathf.Cos(angle) * 0.14f, 0.455f + Mathf.Sin(angle) * 0.095f));
        }
        points.Add(new Vector2(-0.66f, 0.36f));
        return Extrude(points, -0.23f, -0.21f);
    }

    static Mesh Merge(params Mesh[] pieces)
    {
        var instances = new CombineInstance[pieces.Length];
        for (var i = 0; i < pieces.Length; i++)
            instances[i] = new CombineInstance { mesh = pieces[i], transform = Matrix4x4.identity };
        var result = new Mesh();
        result.CombineMeshes(instances, true, true);
        foreach (var mesh in pieces) Object.DestroyImmediate(mesh);
        return result;
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    internal static Mesh Extrude(IReadOnlyList<Vector2> polygon, float front, float back)
    {
        var points = new List<Vector2>(polygon);
        var area = 0f;
        for (var i = 0; i < points.Count; i++) area += Cross(points[i], points[(i + 1) % points.Count]);
        if (area < 0f) points.Reverse();
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            indices.Add(vertices.Count); indices.Add(vertices.Count + 1); indices.Add(vertices.Count + 2);
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
        }
        Vector3 Point(Vector2 p, float z) => new(p.x, p.y, z);
        var remaining = new List<int>();
        for (var i = 0; i < points.Count; i++)
        {
            remaining.Add(i);
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            Triangle(Point(a, front), Point(b, front), Point(b, back));
            Triangle(Point(a, front), Point(b, back), Point(a, back));
        }
        while (remaining.Count > 2)
        {
            var found = false;
            for (var i = 0; i < remaining.Count; i++)
            {
                var ia = remaining[(i + remaining.Count - 1) % remaining.Count];
                var ib = remaining[i];
                var ic = remaining[(i + 1) % remaining.Count];
                var a = points[ia]; var b = points[ib]; var c = points[ic];
                if (Cross(b - a, c - b) <= 0.0000001f) continue;
                var contains = false;
                foreach (var index in remaining)
                {
                    if (index == ia || index == ib || index == ic) continue;
                    var p = points[index];
                    if (Cross(b - a, p - a) > 0.0000001f && Cross(c - b, p - b) > 0.0000001f &&
                        Cross(a - c, p - c) > 0.0000001f) { contains = true; break; }
                }
                if (contains) continue;
                Triangle(Point(c, front), Point(b, front), Point(a, front));
                Triangle(Point(a, back), Point(b, back), Point(c, back));
                remaining.RemoveAt(i);
                found = true;
                break;
            }
            if (!found) throw new InvalidOperationException("Cannot triangulate file icon outline.");
        }
        var mesh = new Mesh();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
