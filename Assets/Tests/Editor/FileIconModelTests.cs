using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class FileIconModelTests
{
    const string Folder = "Assets/Prefabs/File Icons/";

    [TestCase("Word File Icon", "Letter W", 12)]
    [TestCase("PDF File Icon", "Letter P", 20)]
    [TestCase("PPT File Icon", "Letter P", 20)]
    [TestCase("Picture File Icon", "Sun", 16)]
    [TestCase("Text File Icon", "Text Lines", 8)]
    [TestCase("WeChat File Icon", "Front Bubble", 12)]
    [TestCase("Uninstall File Icon", "Recycle Symbol", 4)]
    public void PrefabsContainPersistentEditableMeshesAndCompatibleMaterials(string name, string letter, int parts)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.transform.childCount, Is.GreaterThanOrEqualTo(parts));
        Assert.That(prefab.transform.Find(letter), Is.Not.Null);
        Assert.That(prefab.GetComponentsInChildren<MonoBehaviour>(true), Is.Empty,
            "The art must not depend on a generator or alter gameplay.");
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            Assert.That(mesh, Is.Not.Null, filter.name);
            Assert.That(EditorUtility.IsPersistent(mesh), Is.True);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            Assert.That(mesh.bounds.size.z, Is.GreaterThan(0.01f), "Every part must be actual 3D geometry.");
            Assert.That(mesh.normals.Length, Is.EqualTo(mesh.vertexCount));
            var materials = filter.GetComponent<Renderer>().sharedMaterials;
            Assert.That(materials.Length, Is.EqualTo(mesh.subMeshCount));
            foreach (var material in materials)
            {
                Assert.That(material, Is.Not.Null);
                Assert.That(EditorUtility.IsPersistent(material), Is.True);
                Assert.That(material.shader.name, Does.StartWith("Universal Render Pipeline/"));
            }
            foreach (var vertex in mesh.vertices)
                Assert.That(float.IsNaN(vertex.sqrMagnitude) || float.IsInfinity(vertex.sqrMagnitude), Is.False);
            foreach (var triangle in mesh.triangles)
                Assert.That(triangle, Is.InRange(0, mesh.vertexCount - 1));
        }
    }

    [TestCase("PPT")]
    [TestCase("PDF")]
    [TestCase("Picture")]
    [TestCase("Text")]
    public void BothSidesOfTheFoldStayInsideTheCutPaperOutline(string name)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + " File Icon.prefab");
        foreach (var part in new[] { "Fold", "Fold Back", "Fold Edge", "Fold Edge Back" })
        {
            var filter = prefab.transform.Find(part).GetComponent<MeshFilter>();
            foreach (var vertex in filter.sharedMesh.vertices)
            {
                var point = filter.transform.localToWorldMatrix.MultiplyPoint3x4(vertex);
                Assert.That(point.x + point.y, Is.LessThanOrEqualTo(1.951f), part);
            }
        }
    }

    [Test]
    public void WordKeepsItsPageDimensionsAndBadgeWhenAddingTheFold()
    {
        var word = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Word File Icon.prefab");
        var pdf = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "PDF File Icon.prefab");
        Assert.That(pdf.transform.Find("Fold"), Is.Not.Null);
        Assert.That(pdf.transform.Find("Fold Back"), Is.Not.Null);
        Assert.That(word.transform.Find("Fold"), Is.Not.Null);
        Assert.That(word.transform.Find("Fold Back"), Is.Not.Null);
        var page = word.transform.Find("Page").GetComponent<MeshFilter>().sharedMesh;
        Assert.That(page.bounds.size.x, Is.EqualTo(2.019f).Within(0.005f));
        Assert.That(page.bounds.size.y, Is.EqualTo(2.71098f).Within(0.005f));
        Assert.That(page.bounds.size.z, Is.LessThan(0.1f));
        Assert.That(word.transform.Find("Badge").GetComponent<MeshFilter>().sharedMesh.subMeshCount, Is.EqualTo(3));
        Assert.That(word.transform.Find("typeMesh2"), Is.Null, "The original S must not remain.");
        Assert.That(pdf.transform.Find("typeMesh2"), Is.Null);
    }

    [Test]
    public void MinecraftLauncherIconUsesPersistentPointFilteredPixelArtCube()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Minecraft Launcher File Icon.prefab");
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.GetComponentsInChildren<MonoBehaviour>(true), Is.Empty);
        var block = prefab.transform.Find("Grass Block");
        Assert.That(block, Is.Not.Null);
        var mesh = block.GetComponent<MeshFilter>().sharedMesh;
        var materials = block.GetComponent<MeshRenderer>().sharedMaterials;
        Assert.That(EditorUtility.IsPersistent(mesh), Is.True);
        Assert.That(mesh.subMeshCount, Is.EqualTo(3));
        Assert.That(mesh.triangles.Length / 3, Is.GreaterThanOrEqualTo(192),
            "Cube faces must be subdivided so suction deformation bends smoothly.");
        Assert.That(mesh.bounds.size.x, Is.EqualTo(2f).Within(0.001f));
        Assert.That(mesh.bounds.size.y, Is.EqualTo(2f).Within(0.001f));
        Assert.That(mesh.bounds.size.z, Is.EqualTo(2f).Within(0.001f));
        Assert.That(materials.Length, Is.EqualTo(3));
        foreach (var material in materials)
        {
            Assert.That(material, Is.Not.Null);
            Assert.That(EditorUtility.IsPersistent(material), Is.True);
            Assert.That(material.shader.name, Does.StartWith("Universal Render Pipeline/"));
            var tex = material.GetTexture("_BaseMap") as Texture2D;
            Assert.That(tex, Is.Not.Null, material.name + " requires a persistent pixel-art texture.");
            Assert.That(EditorUtility.IsPersistent(tex), Is.True);
            Assert.That(tex.width, Is.EqualTo(16));
            Assert.That(tex.height, Is.EqualTo(16));
            Assert.That(tex.filterMode, Is.EqualTo(FilterMode.Point));
        }
    }

    [Test]
    public void WeChatAndUninstallIconsMatchReferenceSilhouetteAndDoubleSidedDetails()
    {
        var wechat = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "WeChat File Icon.prefab");
        Assert.That(wechat, Is.Not.Null);
        var tile = wechat.transform.Find("Tile Face").GetComponent<MeshFilter>().sharedMesh;
        Assert.That(tile.bounds.size.x, Is.EqualTo(tile.bounds.size.y).Within(0.01f));
        var tileColor = wechat.transform.Find("Tile Face").GetComponent<Renderer>().sharedMaterial.color;
        Assert.That(tileColor.g, Is.GreaterThan(tileColor.r + 0.5f));
        foreach (var part in new[] { "Back Bubble", "Back Bubble Back", "Back Eyes", "Front Bubble Gap", "Front Bubble", "Front Bubble Back", "Front Eyes" })
            Assert.That(wechat.transform.Find(part), Is.Not.Null, part);

        var uninstall = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Uninstall File Icon.prefab");
        Assert.That(uninstall, Is.Not.Null);
        var body = uninstall.transform.Find("Bin Body").GetComponent<MeshFilter>().sharedMesh;
        var bodyColor = uninstall.transform.Find("Bin Body").GetComponent<Renderer>().sharedMaterial.color;
        Assert.That(Mathf.Min(bodyColor.r, Mathf.Min(bodyColor.g, bodyColor.b)), Is.GreaterThan(0.9f), "Uninstall bin must be white.");
        var topMaxX = 0f;
        var bottomMaxX = 0f;
        foreach (var v in body.vertices)
        {
            if (v.y > 0.8f) topMaxX = Mathf.Max(topMaxX, Mathf.Abs(v.x));
            if (v.y < -0.9f) bottomMaxX = Mathf.Max(bottomMaxX, Mathf.Abs(v.x));
        }
        Assert.That(topMaxX, Is.GreaterThan(bottomMaxX * 1.35f), "Uninstall bin must taper wider at the top than the base.");
        Assert.That(uninstall.transform.Find("Bin Interior"), Is.Not.Null);
        var recycle = uninstall.transform.Find("Recycle Symbol");
        Assert.That(recycle, Is.Not.Null);
        Assert.That(uninstall.transform.Find("Recycle Symbol Back"), Is.Not.Null);
        var recycleColor = recycle.GetComponent<Renderer>().sharedMaterial.color;
        Assert.That(recycleColor.g, Is.GreaterThan(recycleColor.r + 0.25f));
        Assert.That(recycleColor.g, Is.GreaterThan(recycleColor.b + 0.35f));
    }

    [Test]
    public void PdfReferenceSymbolRetainsItsCompleteLowerLoop()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "PDF File Icon.prefab")
            .transform.Find("Letter P").GetComponent<MeshFilter>().sharedMesh;
        bool At(float x, float y) => Covers(mesh, new Vector2(
            Mathf.InverseLerp(mesh.bounds.min.x, mesh.bounds.max.x, x),
            Mathf.InverseLerp(mesh.bounds.min.y, mesh.bounds.max.y, y)));
        Assert.That(At(-1.02f, 0.07f), Is.True, "The lower loop needs its left stroke.");
        Assert.That(At(-0.85f, -0.07f), Is.True, "The lower loop needs its bottom stroke.");
        Assert.That(At(-0.85f, 0.07f), Is.False, "The lower loop's counter must remain open.");
        var preview = new PreviewRenderUtility();
        try
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "PDF File Icon.prefab"), preview.camera.scene);
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = 1.5f;
            preview.camera.aspect = 1f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.1f, 0.12f, 0.15f);
            preview.camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -8f), Quaternion.identity);
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 100f;
            preview.ambientColor = Color.gray;
            preview.lights[0].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.identity;
            preview.BeginStaticPreview(new Rect(0, 0, 600, 600));
            preview.Render(true);
            var image = preview.EndStaticPreview();
            try
            {
                foreach (var point in new[] { new Vector3(-1.02f, 0.07f, -0.23f), new Vector3(-0.85f, -0.07f, -0.23f) })
                {
                    var screen = preview.camera.WorldToViewportPoint(point);
                    var pixel = image.GetPixelBilinear(screen.x, screen.y);
                    Assert.That(Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b)), Is.GreaterThan(0.55f),
                        "Both lower-loop strokes must actually render in front of the badge.");
                }
            }
            finally { Object.DestroyImmediate(image); }
        }
        finally { preview.Cleanup(); }
    }

    [Test]
    public void PresentationUsesAnExtrudedPWithAnOpenCounterAndNoLowerRightStroke()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "P Letter.asset");
        Assert.That(Covers(mesh, new Vector2(0.17f, 0.15f)), Is.True, "P needs a vertical stem.");
        Assert.That(Covers(mesh, new Vector2(0.55f, 0.95f)), Is.True, "P needs an upper bowl.");
        Assert.That(Covers(mesh, new Vector2(0.55f, 0.735f)), Is.False, "The P's counter must be open.");
        Assert.That(Covers(mesh, new Vector2(0.8f, 0.15f)), Is.False, "The presentation P should not have a lower flourish.");
    }

    [Test]
    public void WordHasFourBlueLinesAndPdfHasASoftSquareAndTwoRedLines()
    {
        var word = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Word File Icon.prefab");
        var pdf = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "PDF File Icon.prefab");
        var blue = word.transform.Find("Badge").GetComponent<Renderer>().sharedMaterials[1].color;
        var red = pdf.transform.Find("Badge").GetComponent<Renderer>().sharedMaterial.color;
        Assert.That(blue.b, Is.GreaterThan(blue.r + 0.4f));
        Assert.That(red.r, Is.GreaterThan(red.b + 0.4f));
        for (var i = 1; i <= 3; i++)
            Assert.That(word.transform.Find("Text Line " + i), Is.Not.Null);
        Assert.That(pdf.transform.Find("Text Line 1"), Is.Not.Null);
        Assert.That(pdf.transform.Find("Text Line 2"), Is.Null);
        var square = pdf.transform.Find("Document Block").GetComponent<MeshFilter>().sharedMesh;
        Assert.That(square.bounds.size.x, Is.EqualTo(square.bounds.size.y).Within(0.001f));
        Assert.That(Covers(square, new Vector2(0.2f, 0.2f)), Is.True,
            "The document block should be a rounded square, not a circle.");
        Assert.That(word.transform.Find("Bottom Text Line"), Is.Not.Null);
        Assert.That(pdf.transform.Find("Bottom Text Line"), Is.Not.Null);
    }

    [Test]
    public void OriginalMayaSourceAndReusableArtPrefabsRemainAvailable()
    {
        foreach (var path in new[] { "Assets/Assets/excel-file-icon.fbx",
            Folder + "Word File Icon.prefab", Folder + "PDF File Icon.prefab",
            Folder + "PPT File Icon.prefab", Folder + "Picture File Icon.prefab" })
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(path), Is.Not.Null, path);
    }

    [TestCase("W Letter", 0.68858f, 0.5883f)]
    [TestCase("P Letter", 0.40282f, 0.531f)]
    public void RevisedLettersAreWiderWithHeavierStrokes(string name, float previousWidth, float previousCoverage)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + name + ".asset");
        Assert.That(mesh.bounds.size.x, Is.GreaterThan(previousWidth * 1.1f));
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var area = 0f;
        for (var i = 0; i < triangles.Length; i += 3)
        {
            var normal = Vector3.Cross(vertices[triangles[i + 1]] - vertices[triangles[i]],
                vertices[triangles[i + 2]] - vertices[triangles[i]]);
            if (normal.z < 0f) area -= normal.z * 0.5f;
        }
        Assert.That(area / (mesh.bounds.size.x * mesh.bounds.size.y), Is.GreaterThan(previousCoverage * 1.03f));
    }

    [Test]
    public void ExcelVariantKeepsTheMayaSourceAndUsesSeparateWiderFrontAndBackLetters()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Excel File Icon.prefab");
        Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Variant));
        Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Assets/excel-file-icon.fbx"), Is.Not.Null);
        foreach (var name in new[] { "typeMesh2", "Letter S Back" })
        {
            var part = prefab.transform.Find(name);
            Assert.That(part, Is.Not.Null);
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(AssetDatabase.GetAssetPath(mesh), Does.StartWith(Folder));
            var bounds = new Bounds(part.TransformPoint(mesh.vertices[0]), Vector3.zero);
            foreach (var vertex in mesh.vertices) bounds.Encapsulate(part.TransformPoint(vertex));
            Assert.That(bounds.size.x, Is.GreaterThan(0.51134f * 1.1f));
            Assert.That(bounds.size.z, Is.EqualTo(0.07f).Within(0.001f));
        }
    }

    [TestCase("Word File Icon", "Letter W")]
    public void LettersAndDocumentMarksHaveSeparateOutwardFacingBacks(string name, string letter)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
        foreach (Transform child in prefab.transform)
        {
            if (child.name == "Page" || child.name == "Page Edge" || child.name.StartsWith("Fold") ||
                child.name == "Badge" || child.name.EndsWith(" Back"))
                continue;
            var back = prefab.transform.Find(child.name + " Back");
            Assert.That(back, Is.Not.Null, child.name);
            Assert.That(back.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(child.GetComponent<MeshFilter>().sharedMesh));
            Assert.That(Vector3.Dot(back.forward, child.forward), Is.LessThan(-0.999f));
            Assert.That(back.localScale, Is.EqualTo(Vector3.one), "Use rotation, not mirrored negative scaling.");
        }
        var frontLetter = prefab.transform.Find(letter).GetComponent<Renderer>();
        var backLetter = prefab.transform.Find(letter + " Back").GetComponent<Renderer>();
        Assert.That(backLetter.bounds.center.z, Is.GreaterThan(frontLetter.bounds.center.z));
        Assert.That(backLetter.bounds.center.x, Is.EqualTo(frontLetter.bounds.center.x).Within(0.001f));
    }

    [TestCase("Word File Icon", "Letter W", "Letter W Back")]
    [TestCase("PDF File Icon", "Letter P", "Letter P Back")]
    [TestCase("PPT File Icon", "Letter P", "Letter P Back")]
    [TestCase("Excel File Icon", "typeMesh2", "Letter S Back")]
    public void FrontAndBackRenderTheSameReadableLetter(string name, string frontName, string backName)
    {
        var preview = new PreviewRenderUtility();
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(prefab, Is.Not.Null);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, preview.camera.scene);
            var bounds = root.GetComponentInChildren<Renderer>().bounds;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = bounds.extents.y * 1.15f;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 100f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.13f, 0.16f, 0.2f);
            preview.lights[0].intensity = preview.lights[1].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.identity;
            preview.lights[1].transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            preview.ambientColor = Color.gray;
            bool[] frontPixels = null;
            for (var side = 0; side < 2; side++)
            {
                var glyph = root.transform.Find(side == 0 ? frontName : backName).GetComponent<Renderer>();
                preview.camera.transform.position = bounds.center + (side == 0 ? Vector3.back : Vector3.forward) * 8f;
                preview.camera.transform.LookAt(bounds.center);
                preview.BeginStaticPreview(new Rect(0, 0, 800, 800));
                preview.Render(true);
                var image = preview.EndStaticPreview();
                try
                {
                    var min = preview.camera.WorldToViewportPoint(glyph.bounds.min);
                    var max = preview.camera.WorldToViewportPoint(glyph.bounds.max);
                    var mask = new bool[64 * 64];
                    var visible = 0;
                    for (var y = 0; y < 64; y++)
                        for (var x = 0; x < 64; x++)
                        {
                            var pixel = image.GetPixelBilinear(
                                Mathf.Lerp(Mathf.Min(min.x, max.x), Mathf.Max(min.x, max.x), (x + 0.5f) / 64f),
                                Mathf.Lerp(min.y, max.y, (y + 0.5f) / 64f));
                            var isWhite = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b)) > 0.55f &&
                                Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b)) -
                                Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b)) < 0.12f;
                            mask[y * 64 + x] = isWhite;
                            if (isWhite) visible++;
                        }
                    Assert.That(visible, Is.GreaterThan(1200), name + " must be visible from side " + side);
                    if (side == 0) frontPixels = mask;
                    else
                    {
                        var matches = 0;
                        for (var i = 0; i < mask.Length; i++)
                            if (frontPixels[i] == mask[i]) matches++;
                        Assert.That(matches / (float)mask.Length, Is.GreaterThan(0.95f),
                            "The rear letter must match the front, not a mirrored silhouette.");
                    }
                }
                finally { Object.DestroyImmediate(image); }
            }
        }
        finally { preview.Cleanup(); }
    }

    static bool Covers(Mesh mesh, Vector2 normalizedPoint)
    {
        var bounds = mesh.bounds;
        var point = new Vector2(Mathf.Lerp(bounds.min.x, bounds.max.x, normalizedPoint.x),
            Mathf.Lerp(bounds.min.y, bounds.max.y, normalizedPoint.y));
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        for (var i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var b = vertices[triangles[i + 1]];
            var c = vertices[triangles[i + 2]];
            if (Mathf.Abs(a.z - bounds.min.z) > 0.0001f ||
                Mathf.Abs(b.z - bounds.min.z) > 0.0001f ||
                Mathf.Abs(c.z - bounds.min.z) > 0.0001f)
                continue;
            var ab = Cross((Vector2)b - (Vector2)a, point - (Vector2)a);
            var bc = Cross((Vector2)c - (Vector2)b, point - (Vector2)b);
            var ca = Cross((Vector2)a - (Vector2)c, point - (Vector2)c);
            if ((ab >= 0f && bc >= 0f && ca >= 0f) || (ab <= 0f && bc <= 0f && ca <= 0f))
                return true;
        }
        return false;
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
}
