using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class DesktopHudTests
{
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type StyleType = Type.GetType("DesktopUiStyle, Assembly-CSharp", true);
    static readonly Type FolderDesktopType = Type.GetType("FolderDesktopController, Assembly-CSharp", true);
    GameObject m_Root;

    [SetUp]
    public void SetUp()
    {
        m_Root = new GameObject("HUD Test", typeof(RectTransform));
        m_Root.SetActive(false);
    }

    [TearDown]
    public void TearDown() => UnityEngine.Object.DestroyImmediate(m_Root);

    [Test]
    public void GameplayDataRemainsAvailableWithoutCreatingRemovedUi()
    {
        var hud = m_Root.AddComponent(HudType);
        DesktopTestAccess.Invoke(HudType, "SetMaxHealth", hud, 200, false);
        DesktopTestAccess.Invoke(HudType, "SetHealth", hud, 72);
        DesktopTestAccess.Invoke(HudType, "SetTokens", hud, 128);
        DesktopTestAccess.Invoke(HudType, "AddTokens", hud, 2);
        DesktopTestAccess.Invoke(HudType, "SetObjectives", hud, "Organize files");
        Assert.That(HudType.GetProperty("health").GetValue(hud), Is.EqualTo(72));
        Assert.That(HudType.GetProperty("tokens").GetValue(hud), Is.EqualTo(130));
        Assert.That(HudType.GetProperty("objectives").GetValue(hud), Is.EqualTo("Organize files"));
        Assert.That(m_Root.GetComponentsInChildren<Canvas>(true), Is.Empty);
        Assert.That(HudType.GetField("m_LeftTriggerAction", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
        Assert.That(HudType.GetField("m_RightTriggerAction", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
    }

    [Test]
    public void TokenBudgetStartsFullAndClampsWithoutOverflow()
    {
        var hud = m_Root.AddComponent(HudType);
        Assert.That(HudType.GetProperty("tokens").GetValue(hud), Is.EqualTo(10000));
        DesktopTestAccess.Invoke(HudType, "SetTokens", hud, 5000);
        DesktopTestAccess.Invoke(HudType, "AddTokens", hud, int.MaxValue);
        Assert.That(HudType.GetProperty("tokens").GetValue(hud), Is.EqualTo(10000));
        DesktopTestAccess.Invoke(HudType, "AddTokens", hud, int.MinValue);
        Assert.That(HudType.GetProperty("tokens").GetValue(hud), Is.EqualTo(0));
    }

    [Test]
    public void TriggerBindingsForFolderInteractionAreUnchanged()
    {
        Assert.That(Constant("LeftOpenBinding"), Is.EqualTo("<XRController>{LeftHand}/triggerPressed"));
        Assert.That(Constant("RightOpenBinding"), Is.EqualTo("<XRController>{RightHand}/triggerPressed"));
        using var action = (InputAction)DesktopTestAccess.Invoke(FolderDesktopType,
            "CreateOpenAction", null, "Test Folder Click", Constant("LeftOpenBinding"));
        Assert.That(action.bindings[0].interactions, Is.Null.Or.Empty);
    }

    [TestCase("unknown", "FILE", "Mark 0")]
    public void FileGlyphsHaveReadableTypeLabelsAndDistinctShapes(string extension, string label, string shape)
    {
        var rect = (RectTransform)m_Root.transform;
        rect.sizeDelta = new Vector2(68f, 62f);
        DesktopTestAccess.Invoke(StyleType, "FileGlyph", null, rect, extension);
        var text = rect.Find("Type").GetComponent<Text>();
        Assert.That(text.text, Is.EqualTo(label));
        Assert.That(text.resizeTextForBestFit, Is.False);
        Assert.That(rect.Find(shape), Is.Not.Null);
        foreach (var graphic in m_Root.GetComponentsInChildren<Graphic>(true))
            Assert.That(graphic.raycastTarget, Is.False);
    }

    [TestCase("doc", "Word")]
    [TestCase(" .DOCX ", "Word")]
    [TestCase(".pdf", "PDF")]
    [TestCase("XLS", "Excel")]
    [TestCase("xlsx", "Excel")]
    [TestCase("pptx", "PPT")]
    [TestCase("PPT", "PPT")]
    [TestCase("png", "Picture")]
    [TestCase("jpeg", "Picture")]
    [TestCase(".jpg", "Picture")]
    [TestCase("txt", "Text")]
    [TestCase(".TXT", "Text")]
    public void DocumentGlyphsUseTransparentArtworkFromTheActualModels(string extension, string name)
    {
        var rect = (RectTransform)m_Root.transform;
        rect.sizeDelta = new Vector2(88f, 84f);
        DesktopTestAccess.Invoke(StyleType, "FileGlyph", null, rect, extension);
        var graphic = rect.Find("Artwork").GetComponent<Image>();
        Assert.That(graphic.sprite, Is.SameAs(Resources.Load<Sprite>("Desktop File Icons/" + name)));
        Assert.That(graphic.preserveAspect, Is.True);
        Assert.That(graphic.raycastTarget, Is.False);
        Assert.That(rect.Find("Type"), Is.Null, "Do not draw the old DOC/PDF tile over the model artwork.");
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            texture.LoadImage(System.IO.File.ReadAllBytes(UnityEditor.AssetDatabase.GetAssetPath(graphic.sprite)));
            Assert.That(texture.GetPixel(0, 0).a, Is.LessThan(0.01f));
            Assert.That(texture.GetPixel(texture.width / 2, texture.height / 2).a, Is.GreaterThan(0.99f));
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }

    [TestCase("launcher", "Minecraft")]
    [TestCase("wechat", "WeChat")]
    [TestCase("uninst", "Uninstall")]
    public void CustomExecutableGlyphsUseTransparentArtworkForMatchingFiles(string fileName, string artwork)
    {
        var rect = (RectTransform)m_Root.transform;
        rect.sizeDelta = new Vector2(88f, 84f);
        DesktopTestAccess.Invoke(StyleType, "FileGlyphForFile", null, rect, "exe", fileName);
        var graphic = rect.Find("Artwork").GetComponent<Image>();
        Assert.That(graphic.sprite, Is.SameAs(Resources.Load<Sprite>("Desktop File Icons/" + artwork)));
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            texture.LoadImage(System.IO.File.ReadAllBytes(UnityEditor.AssetDatabase.GetAssetPath(graphic.sprite)));
            Assert.That(texture.GetPixel(0, 0).a, Is.LessThan(0.01f));
            Assert.That(texture.GetPixel(texture.width / 2, texture.height / 2).a, Is.GreaterThan(0.99f));
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }

    [Test]
    public void UnknownExecutableFallsBackToGenericFileGlyph()
    {
        var rect = (RectTransform)m_Root.transform;
        rect.sizeDelta = new Vector2(88f, 84f);
        DesktopTestAccess.Invoke(StyleType, "FileGlyphForFile", null, rect, "exe", "other");
        Assert.That(rect.Find("Artwork"), Is.Null, "Unknown executables must not use a custom app icon.");
    }

    [TestCase("Paper", "Ink")]
    [TestCase("Header", null)]
    [TestCase("DarkPanel", null)]
    public void ThemeTextHasAtLeastFourPointFiveToOneContrast(string background, string foreground)
    {
        var bg = (Color)StyleType.GetField(background).GetValue(null);
        var fg = foreground == null ? Color.white : (Color)StyleType.GetField(foreground).GetValue(null);
        var a = Luminance(bg);
        var b = Luminance(fg);
        Assert.That((Mathf.Max(a, b) + 0.05f) / (Mathf.Min(a, b) + 0.05f), Is.GreaterThanOrEqualTo(4.5f));
    }

    [Test]
    public void BorderAndShadowStaySeparateAcrossRepeatedConfiguration()
    {
        var rect = (RectTransform)m_Root.transform;
        rect.gameObject.AddComponent<Image>();
        for (var i = 0; i < 3; i++)
        {
            DesktopTestAccess.Invoke(StyleType, "Border", null, rect, Color.cyan, 2f);
            DesktopTestAccess.Invoke(StyleType, "DropShadow", null, rect);
        }
        Assert.That(rect.GetComponent<Outline>().effectColor, Is.EqualTo(Color.cyan));
        Assert.That(rect.GetComponents<Shadow>().Length, Is.EqualTo(2));
    }

    [Test]
    public void RoundedBorderIsHollowSlicedAndNonBlocking()
    {
        var rect = (RectTransform)m_Root.transform;
        var border = (Image)DesktopTestAccess.Invoke(StyleType, "RoundedBorder", null, rect,
            (Color)StyleType.GetField("StatusBorder").GetValue(null));
        Assert.That(border.type, Is.EqualTo(Image.Type.Sliced));
        Assert.That(border.raycastTarget, Is.False);
        Assert.That(border.sprite, Is.Not.Null);
        Assert.That(border.color.a, Is.InRange(0.2f, 0.6f));
        Assert.That(rect.GetComponent<Outline>(), Is.Null);
    }

    [Test]
    public void SciFiFontsLoadAndApplyCleanNormalWeightTypography()
    {
        var bodyFont = (Font)StyleType.GetProperty("BodyFont").GetValue(null);
        var displayFont = (Font)StyleType.GetProperty("DisplayFont").GetValue(null);
        var telemetryFont = (Font)StyleType.GetProperty("TelemetryFont").GetValue(null);
        Assert.That(bodyFont, Is.Not.Null);
        Assert.That(displayFont, Is.Not.Null);
        Assert.That(telemetryFont, Is.Not.Null);
        Assert.That(bodyFont.name, Does.Contain("TitilliumWeb"));
        Assert.That(displayFont.name, Does.Contain("Rajdhani"));
        Assert.That(telemetryFont.name, Does.Contain("Rajdhani"));

        var rect = (RectTransform)m_Root.transform;
        var label = (Text)DesktopTestAccess.Invoke(StyleType, "Label", null, rect, 24, Color.white, TextAnchor.MiddleLeft);
        Assert.That(label.font, Is.SameAs(bodyFont));
        Assert.That(label.fontStyle, Is.EqualTo(FontStyle.Normal));

        var formatted = (string)DesktopTestAccess.Invoke(StyleType, "FormatPath", null, "Desktop/Schoolwork/English");
        Assert.That(formatted, Is.EqualTo("DESKTOP  /  SCHOOLWORK  /  ENGLISH"));

        var full = (Color)DesktopTestAccess.Invoke(StyleType, "TokenBarColor", null, 1f);
        var mid = (Color)DesktopTestAccess.Invoke(StyleType, "TokenBarColor", null, 0.35f);
        var low = (Color)DesktopTestAccess.Invoke(StyleType, "TokenBarColor", null, 0.05f);
        Assert.That(full.g, Is.GreaterThan(full.r));
        Assert.That(mid.r, Is.GreaterThan(mid.b));
        Assert.That(low.r, Is.GreaterThan(low.g));
    }

    [Test]
    public void HolographicTextGlowEmitsHaloForBrightTextAndSkipsDarkInk()
    {
        m_Root.SetActive(true);
        var glowType = Type.GetType("DesktopTextGlow, Assembly-CSharp", true);
        var rect = (RectTransform)m_Root.transform;
        var label = (Text)DesktopTestAccess.Invoke(StyleType, "DisplayLabel", null,
            rect, 32, Color.white, TextAnchor.MiddleCenter, true);
        var glow = (BaseMeshEffect)label.GetComponent(glowType);
        Assert.That(glow, Is.Not.Null);
        Assert.That(glow.enabled, Is.True);

        // Bright white text receives a multi-ring ice-cyan holographic glow behind crisp foreground vertices.
        using (var vh = new VertexHelper())
        {
            vh.AddUIVertexQuad(TestQuad(Color.white));
            glow.ModifyMesh(vh);
            Assert.That(vh.currentVertCount, Is.EqualTo(4 * 25));
            UIVertex halo = default;
            UIVertex core = default;
            vh.PopulateUIVertex(ref halo, 0);
            vh.PopulateUIVertex(ref core, vh.currentVertCount - 1);
            Assert.That(halo.color.b, Is.GreaterThan(halo.color.r), "White text should radiate an ice-cyan halo.");
            Assert.That(halo.color.a, Is.InRange(1, 120));
            Assert.That(core.color, Is.EqualTo((Color32)Color.white), "Foreground glyphs must stay razor-sharp white.");
        }

        // Dark ink text skips the bright halo.
        using (var vh = new VertexHelper())
        {
            vh.AddUIVertexQuad(TestQuad((Color)StyleType.GetField("Ink").GetValue(null)));
            glow.ModifyMesh(vh);
            Assert.That(vh.currentVertCount, Is.EqualTo(4));
        }
    }

    static UIVertex[] TestQuad(Color color)
    {
        var c32 = (Color32)color;
        return new[]
        {
            new UIVertex { position = new Vector3(0f, 0f, 0f), color = c32 },
            new UIVertex { position = new Vector3(0f, 10f, 0f), color = c32 },
            new UIVertex { position = new Vector3(10f, 10f, 0f), color = c32 },
            new UIVertex { position = new Vector3(10f, 0f, 0f), color = c32 },
        };
    }

    static float Luminance(Color c) =>
        0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);
    static float Linear(float value) => value <= 0.04045f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
    static string Constant(string name) =>
        (string)FolderDesktopType.GetField(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
}
