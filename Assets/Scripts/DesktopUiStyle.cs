using UnityEngine;
using UnityEngine.UI;

public static class DesktopUiStyle
{
    public static readonly Color Ink = new(0.08f, 0.12f, 0.17f, 1f);
    public static readonly Color Paper = new(0.98f, 0.98f, 0.96f, 1f);
    public static readonly Color Header = new(0.08f, 0.20f, 0.29f, 1f);
    public static readonly Color DarkPanel = new(0.025f, 0.068f, 0.108f, 0.98f);
    public static readonly Color Accent = new(0.36f, 0.88f, 1f, 1f);
    public static readonly Color HoloCyan = new(0.56f, 0.93f, 1f, 0.94f);
    public static readonly Color HoloDim = new(0.68f, 0.88f, 0.96f, 0.72f);
    public static readonly Color HoloGlass = new(0.022f, 0.082f, 0.135f, 0.36f);
    public static readonly Color HoloHairline = new(0.48f, 0.90f, 1f, 0.44f);
    public static readonly Color Hover = new(0.77f, 0.92f, 0.96f, 1f);
    public static readonly Color HoverBorder = new(0.58f, 0.92f, 1f, 0.4f);
    public static readonly Color LightPanelHoverBorder = new(0.2f, 0.32f, 0.45f, 0.4f);
    public static readonly Color ActiveBorder = new(0.18f, 0.74f, 1f, 0.95f);
    public static readonly Color Lavender = new(0.73f, 0.65f, 1f, 1f);
    public static readonly Color Mint = new(0.32f, 0.94f, 0.80f, 1f);
    public static readonly Color Gold = new(1f, 0.80f, 0.28f, 1f);
    public static readonly Color Alert = new(1f, 0.36f, 0.36f, 1f);
    public static readonly Color StatusPanel = new(0.025f, 0.082f, 0.132f, 0.45f);
    public static readonly Color StatusBorder = new(0.48f, 0.90f, 1f, 0.50f);
    public static readonly Color StatusTile = new(0.04f, 0.14f, 0.22f, 0.3f);
    public static readonly Color StatusTileActive = new(0.08f, 0.30f, 0.46f, 0.65f);
    public static readonly Color AlyxSubtitle = new(0.961f, 0.910f, 0.494f, 1f);
    public static readonly Color AlyxSubtitleHint = new(0.94f, 0.94f, 0.90f, 0.78f);
    public static readonly Color AlyxSubtitleHintDim = new(0.82f, 0.82f, 0.78f, 0.50f);
    public static readonly Color AlyxSubtitleShadow = new(0.02f, 0.02f, 0.03f, 0.90f);

    static Sprite s_RoundedSprite;
    static Texture2D s_RoundedTexture;
    static Sprite s_RoundedBorderSprite;
    static Texture2D s_RoundedBorderTexture;
    static Sprite s_RingSprite;
    static Texture2D s_RingTexture;
    static Sprite s_DiamondSprite;
    static Texture2D s_DiamondTexture;
    static Sprite s_SolidWhiteSprite;
    static Texture2D s_SolidWhiteTexture;
    static Material s_HudMaterial;
    static Font s_BodyFont;
    static Font s_BodyLightFont;
    static Font s_HeadingFont;
    static Font s_DisplayFont;
    static Font s_TelemetryFont;

    public static Font BodyFont => ResolveFont(ref s_BodyFont, "Fonts/TitilliumWeb-Regular");
    public static Font BodyLightFont => ResolveFont(ref s_BodyLightFont, "Fonts/TitilliumWeb-Light", BodyFont);
    public static Font HeadingFont => ResolveFont(ref s_HeadingFont, "Fonts/TitilliumWeb-SemiBold", BodyFont);
    public static Font DisplayFont => ResolveFont(ref s_DisplayFont, "Fonts/Rajdhani-SemiBold", HeadingFont);
    public static Font TelemetryFont => ResolveFont(ref s_TelemetryFont, "Fonts/Rajdhani-Medium", DisplayFont);

    static Font ResolveFont(ref Font cache, string resourcePath, Font fallback = null)
    {
        if (cache != null)
            return cache;
        cache = Resources.Load<Font>(resourcePath);
        if (cache != null)
            return cache;
        return fallback != null ? fallback : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    public static Color TokenBarColor(float fraction)
    {
        fraction = Mathf.Clamp01(fraction);
        if (fraction > 0.60f)
            return Color.Lerp(Accent, Mint, (fraction - 0.60f) / 0.40f);
        if (fraction > 0.35f)
            return Color.Lerp(Gold, Accent, (fraction - 0.35f) / 0.25f);
        if (fraction > 0.20f)
            return Color.Lerp(Alert, Gold, (fraction - 0.20f) / 0.15f);
        return Alert;
    }

    public static string FormatPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "DESKTOP";
        var parts = path.Split('/');
        var cleaned = new System.Collections.Generic.List<string>(parts.Length);
        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0)
                cleaned.Add(trimmed.ToUpperInvariant());
        }
        return cleaned.Count == 0 ? "DESKTOP" : string.Join("  /  ", cleaned);
    }

    public static Image Hairline(Transform parent, string name, Vector2 anchor, Vector2 pivot,
        Vector2 position, Vector2 size, Color color)
    {
        var rect = Rect(parent, name, anchor, pivot, position, size);
        if (!rect.TryGetComponent<Image>(out var image))
            image = rect.gameObject.AddComponent<Image>();
        image.sprite = null;
        image.type = Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public static void CornerBrackets(RectTransform rect, Color color, float length = 14f, float thickness = 2f)
    {
        for (var i = 0; i < 4; i++)
        {
            var right = (i & 1) != 0;
            var top = (i & 2) == 0;
            var anchor = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
            Hairline(rect, "Bracket H " + i, anchor, anchor, Vector2.zero, new Vector2(length, thickness), color);
            Hairline(rect, "Bracket V " + i, anchor, anchor, Vector2.zero, new Vector2(thickness, length), color);
        }
    }

    public static Image Diamond(RectTransform rect, Color color)
    {
        if (!rect.TryGetComponent<Image>(out var image))
            image = rect.gameObject.AddComponent<Image>();
        image.sprite = DiamondSprite;
        image.type = Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public static DesktopTextGlow TextGlow(RectTransform rect, float intensity = 1f,
        float radiusScale = 1f, Color? customColor = null)
    {
        // Disable dark drop shadows so glowing text projects pure light rather than dark outlines.
        foreach (var effect in rect.GetComponents<Shadow>())
            if (effect is not Outline)
                effect.enabled = false;
        if (!rect.TryGetComponent<DesktopTextGlow>(out var glow))
            glow = rect.gameObject.AddComponent<DesktopTextGlow>();
        glow.enabled = true;
        glow.Configure(intensity, radiusScale, customColor);
        return glow;
    }

    public static void TextShadow(RectTransform rect, float alpha = 0.72f)
    {
        TextGlow(rect, Mathf.Clamp(alpha * 1.45f, 0.85f, 1.35f), 1.05f);
    }

    public static SubtitleTextShadow ApplySubtitleShadow(RectTransform rect, float outlineRadius = 2.1f,
        float shadowAlpha = 0.90f)
    {
        if (rect.TryGetComponent<DesktopTextGlow>(out var glow))
            glow.enabled = false;
        foreach (var effect in rect.GetComponents<Shadow>())
            effect.enabled = false;
        if (!rect.TryGetComponent<SubtitleTextShadow>(out var subtitleShadow))
            subtitleShadow = rect.gameObject.AddComponent<SubtitleTextShadow>();
        subtitleShadow.enabled = true;
        var shadowColor = AlyxSubtitleShadow;
        shadowColor.a = Mathf.Clamp01(shadowAlpha);
        subtitleShadow.Configure(shadowColor, outlineRadius, new Vector2(0f, -2.6f), 1.6f, 0.42f);
        return subtitleShadow;
    }

    public static void ApplyHudOverlay(Canvas canvas)
    {
        if (s_HudMaterial == null)
        {
            var shader = Shader.Find("UI/NoZTest");
            if (shader == null)
                throw new System.InvalidOperationException("Status displays require the UI/NoZTest shader.");
            s_HudMaterial = new Material(shader) { name = "Desktop HUD Overlay", hideFlags = HideFlags.HideAndDontSave };
            RegisterResourceCleanup();
        }
        foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
        {
            graphic.material = s_HudMaterial;
            graphic.raycastTarget = false;
        }
    }

    public static void Border(RectTransform rect, Color color, float width)
    {
        if (!rect.TryGetComponent<Outline>(out var outline))
            outline = rect.gameObject.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(width, -width);
        outline.useGraphicAlpha = true;
    }

    public static Image RoundedBorder(RectTransform rect, Color color)
    {
        var border = Rect(rect, "Panel Border", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        DesktopWindow.Stretch(border, Vector2.zero, Vector2.zero);
        if (!border.TryGetComponent<Image>(out var image))
            image = border.gameObject.AddComponent<Image>();
        image.sprite = RoundedBorderSprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        border.SetAsLastSibling();
        return image;
    }

    public static void Frame(RectTransform rect, Color color, float width)
    {
        for (var i = 0; i < 4; i++)
        {
            var horizontal = i < 2;
            var anchor = i == 0 ? new Vector2(0f, 1f) : i == 3 ? new Vector2(1f, 0f) : Vector2.zero;
            var pivot = i == 0 ? new Vector2(0.5f, 1f) : i == 1 ? new Vector2(0.5f, 0f) :
                i == 2 ? new Vector2(0f, 0.5f) : new Vector2(1f, 0.5f);
            var edge = Rect(rect, "Frame " + i, anchor, pivot, Vector2.zero,
                horizontal ? new Vector2(0f, width) : new Vector2(width, 0f));
            edge.anchorMax = anchor + (horizontal ? Vector2.right : Vector2.up);
            if (!edge.TryGetComponent<Image>(out var image))
                image = edge.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }
    }

    public static void ConfigureButton(Button button, Graphic graphic, bool dark = false, bool close = false)
    {
        button.targetGraphic = graphic;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = ColorBlock.defaultColorBlock;
        colors.highlightedColor = close ? new Color(1f, 0.4f, 0.4f) :
            dark ? new Color(1.7f, 2f, 2.3f) : Hover;
        colors.pressedColor = close ? new Color(0.9f, 0.2f, 0.2f) :
            dark ? new Color(2f, 2.7f, 3f) : Accent;
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
    }

    public static void FolderGlyph(RectTransform parent, Color color)
    {
        Card(Rect(parent, "Tab", new Vector2(0f, 1f), new Vector2(0f, 1f),
            Vector2.zero, new Vector2(parent.rect.width * 0.48f, parent.rect.height * 0.35f)), color);
        Card(Rect(parent, "Body", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            Vector2.zero, new Vector2(parent.rect.width, parent.rect.height * 0.8f)), color);
    }

    public static void FileGlyph(RectTransform parent, string extension) =>
        FileGlyphForFile(parent, extension, null);

    public static void FileGlyphForFile(RectTransform parent, string extension, string fileName)
    {
        var type = (extension ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
        var name = (fileName ?? string.Empty).Trim().ToLowerInvariant();
        string artwork = null;
        if (type == "exe")
        {
            if (name == "launcher" || name == "launcher.exe" || name.Contains("minecraft"))
                artwork = "Minecraft";
            else if (name == "wechat" || name == "wechat.exe" || name.Contains("wechat"))
                artwork = "WeChat";
            else if (name == "uninst" || name == "uninst.exe" || name.Contains("uninst"))
                artwork = "Uninstall";
        }
        artwork ??= type switch
        {
            "doc" or "docx" => "Word",
            "pdf" => "PDF",
            "xls" or "xlsx" => "Excel",
            "ppt" or "pptx" => "PPT",
            "png" or "jpg" or "jpeg" or "bmp" or "gif" or "webp" => "Picture",
            "txt" => "Text",
            _ => null
        };
        if (artwork != null)
        {
            var sprite = Resources.Load<Sprite>("Desktop File Icons/" + artwork);
            if (sprite == null)
                throw new System.InvalidOperationException("Missing " + artwork + " file icon thumbnail. Refresh file icon thumbnails in Tools/Desktop Cleanup.");
            var rect = Rect(parent, "Artwork", Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
            DesktopWindow.Stretch(rect, Vector2.zero, Vector2.zero);
            if (!rect.TryGetComponent<Image>(out var graphic))
                graphic = rect.gameObject.AddComponent<Image>();
            graphic.sprite = sprite;
            graphic.preserveAspect = true;
            graphic.raycastTarget = false;
            return;
        }
        Card(parent, new Color(0.18f, 0.38f, 0.65f));
        for (var i = 0; i < 3; i++)
            Card(Rect(parent, "Mark " + i, Vector2.one * 0.5f, Vector2.one * 0.5f,
                new Vector2(0f, 17f - i * 8f), new Vector2(40f - i * 6f, 3f)), Color.white);
        var label = DesktopWindow.Label(Rect(parent, "Type", new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 3f), new Vector2(parent.rect.width - 4f, 23f)),
            16, TextAnchor.MiddleCenter);
        label.color = Color.white;
        label.fontStyle = FontStyle.Bold;
        label.text = "FILE";
    }

    public static Text Readout(Canvas canvas, string labelName, int fontSize)
    {
        // Migrate previously saved window panels into non-interactive HUD readouts.
        if (canvas.TryGetComponent<DesktopWindow>(out var window))
        {
            window.enabled = false;
            if (Application.isPlaying)
                Object.Destroy(window);
            else
                Object.DestroyImmediate(window);
        }
        var header = canvas.transform.Find("Header");
        if (header != null)
        {
            header.gameObject.SetActive(false);
            if (Application.isPlaying)
                Object.Destroy(header.gameObject);
            else
                Object.DestroyImmediate(header.gameObject);
        }
        foreach (var raycaster in canvas.GetComponents<GraphicRaycaster>())
            raycaster.enabled = false;
        var background = Rect(canvas.transform, "Desktop", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        DesktopWindow.Stretch(background, Vector2.zero, Vector2.zero);
        Card(background, Paper);
        background.SetAsFirstSibling();
        var text = DesktopWindow.Label(Rect(canvas.transform, labelName, Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, Vector2.zero), fontSize);
        DesktopWindow.Stretch(text.rectTransform, new Vector2(16f, 12f), new Vector2(16f, 12f));
        canvas.sortingOrder = 200;
        canvas.enabled = true;
        canvas.gameObject.SetActive(true);
        return text;
    }

    public static Color ReadableInk(Color color)
    {
        var peak = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        return peak > 0.4f
            ? new Color(color.r * 0.4f / peak, color.g * 0.4f / peak, color.b * 0.4f / peak, 1f)
            : new Color(color.r, color.g, color.b, 1f);
    }

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor,
        Vector2 pivot, Vector2 position, Vector2 size)
    {
        var child = parent.Find(name);
        var rect = child != null
            ? (RectTransform)child
            : new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        if (child == null)
            rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition3D = new Vector3(position.x, position.y, 0f);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        rect.sizeDelta = size;
        return rect;
    }

    public static Image Card(RectTransform rect, Color color, bool shadow = false)
    {
        if (!rect.TryGetComponent<Image>(out var image))
            image = rect.gameObject.AddComponent<Image>();
        image.sprite = RoundedSprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        if (shadow)
            DropShadow(rect);
        return image;
    }

    public static void DropShadow(RectTransform rect)
    {
        Shadow dropShadow = null;
        // Outline inherits Shadow; don't overwrite the border when configuring the shadow.
        foreach (var effect in rect.GetComponents<Shadow>())
        {
            if (effect is Outline)
                continue;
            dropShadow = effect;
            break;
        }
        if (dropShadow == null)
            dropShadow = rect.gameObject.AddComponent<Shadow>();
        dropShadow.effectColor = new Color(0.05f, 0.08f, 0.18f, 0.32f);
        dropShadow.effectDistance = new Vector2(0f, -6f);
    }

    public static Text Label(RectTransform rect, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        if (!rect.TryGetComponent<Text>(out var text))
            text = rect.gameObject.AddComponent<Text>();
        text.font = BodyFont;
        text.fontStyle = FontStyle.Normal;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = Mathf.Max(14, size / 2);
        text.resizeTextMaxSize = size;
        text.raycastTarget = false;
        TextGlow(rect, 0.90f, 0.92f);
        return text;
    }

    public static Text DisplayLabel(RectTransform rect, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft, bool glow = true)
    {
        var text = Label(rect, size, color, alignment);
        text.font = DisplayFont;
        text.resizeTextForBestFit = false;
        if (glow)
            TextGlow(rect, 1.25f, 1.15f);
        else if (rect.TryGetComponent<DesktopTextGlow>(out var existing))
            existing.enabled = false;
        return text;
    }

    public static Text TelemetryLabel(RectTransform rect, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft, bool glow = true)
    {
        var text = Label(rect, size, color, alignment);
        text.font = TelemetryFont;
        text.resizeTextForBestFit = false;
        if (glow)
            TextGlow(rect, 1.00f, 0.98f);
        else if (rect.TryGetComponent<DesktopTextGlow>(out var existing))
            existing.enabled = false;
        return text;
    }

    public static Text HeadingLabel(RectTransform rect, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft, bool glow = true)
    {
        var text = Label(rect, size, color, alignment);
        text.font = HeadingFont;
        text.resizeTextForBestFit = false;
        if (glow)
            TextGlow(rect, 1.20f, 1.12f);
        else if (rect.TryGetComponent<DesktopTextGlow>(out var existing))
            existing.enabled = false;
        return text;
    }

    public static Text LightLabel(RectTransform rect, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft, bool glow = true)
    {
        var text = Label(rect, size, color, alignment);
        text.font = BodyLightFont;
        text.resizeTextForBestFit = false;
        if (glow)
            TextGlow(rect, 0.95f, 0.95f);
        else if (rect.TryGetComponent<DesktopTextGlow>(out var existing))
            existing.enabled = false;
        return text;
    }

    public static Sprite SolidWhiteSprite
    {
        get
        {
            if (s_SolidWhiteSprite != null)
                return s_SolidWhiteSprite;
            s_SolidWhiteTexture = new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                name = "Desktop Solid White",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[16];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            s_SolidWhiteTexture.SetPixels(pixels);
            s_SolidWhiteTexture.Apply(false, true);
            s_SolidWhiteSprite = Sprite.Create(s_SolidWhiteTexture, new Rect(0, 0, 4, 4),
                Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
            s_SolidWhiteSprite.hideFlags = HideFlags.HideAndDontSave;
            RegisterResourceCleanup();
            return s_SolidWhiteSprite;
        }
    }

    static Sprite DiamondSprite
    {
        get
        {
            if (s_DiamondSprite != null)
                return s_DiamondSprite;

            const int size = 48;
            const float half = size * 0.5f;
            const float outer = half - 2f;
            const float inner = outer - 5.5f;
            s_DiamondTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Desktop Waypoint Diamond",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var d = Mathf.Abs(x + 0.5f - half) + Mathf.Abs(y + 0.5f - half);
                    var ring = Mathf.Clamp01(outer - d + 0.75f) * Mathf.Clamp01(d - inner + 0.75f);
                    var core = Mathf.Clamp01(4.2f - d + 0.75f) * 0.85f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(ring, core)));
                }
            }
            s_DiamondTexture.SetPixels(pixels);
            s_DiamondTexture.Apply(false, true);
            s_DiamondSprite = Sprite.Create(s_DiamondTexture, new Rect(0, 0, size, size),
                Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
            s_DiamondSprite.hideFlags = HideFlags.HideAndDontSave;
            RegisterResourceCleanup();
            return s_DiamondSprite;
        }
    }

    public static Image Ring(RectTransform rect, Color color)
    {
        if (!rect.TryGetComponent<Image>(out var image))
            image = rect.gameObject.AddComponent<Image>();
        image.sprite = RingSprite;
        image.type = Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    static Sprite RingSprite
    {
        get
        {
            if (s_RingSprite != null)
                return s_RingSprite;

            const int size = 128;
            s_RingTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Desktop Percentage Ring",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var distance = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude;
                    var alpha = Mathf.Clamp01(63f - distance) * Mathf.Clamp01(distance - 48f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            s_RingTexture.SetPixels(pixels);
            s_RingTexture.Apply(false, true);
            s_RingSprite = Sprite.Create(s_RingTexture, new Rect(0, 0, size, size),
                Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
            s_RingSprite.hideFlags = HideFlags.HideAndDontSave;
            RegisterResourceCleanup();
            return s_RingSprite;
        }
    }

    static Sprite RoundedBorderSprite
    {
        get
        {
            if (s_RoundedBorderSprite != null)
                return s_RoundedBorderSprite;

            const int size = 64;
            const float radius = 8f;
            const float thickness = 1.6f;
            s_RoundedBorderTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Desktop Rounded Border",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var cornerDistance = new Vector2(
                        Mathf.Max(Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius), 0f),
                        Mathf.Max(Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius), 0f));
                    var inset = radius - cornerDistance.magnitude;
                    var alpha = Mathf.Clamp01(inset + 0.5f) * Mathf.Clamp01(thickness - inset + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            s_RoundedBorderTexture.SetPixels(pixels);
            s_RoundedBorderTexture.Apply(false, true);
            s_RoundedBorderSprite = Sprite.Create(s_RoundedBorderTexture, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius, radius, radius, radius));
            s_RoundedBorderSprite.hideFlags = HideFlags.HideAndDontSave;
            RegisterResourceCleanup();
            return s_RoundedBorderSprite;
        }
    }

    static Sprite RoundedSprite
    {
        get
        {
            if (s_RoundedSprite != null)
                return s_RoundedSprite;

            const int size = 64;
            const float radius = 8f;
            s_RoundedTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Desktop Rounded Card",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var cornerDistance = new Vector2(
                        Mathf.Max(Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius), 0f),
                        Mathf.Max(Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius), 0f));
                    pixels[y * size + x] = new Color(1f, 1f, 1f,
                        Mathf.Clamp01(radius - cornerDistance.magnitude + 0.5f));
                }
            }
            s_RoundedTexture.SetPixels(pixels);
            s_RoundedTexture.Apply(false, true);
            s_RoundedSprite = Sprite.Create(s_RoundedTexture, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius, radius, radius, radius));
            s_RoundedSprite.hideFlags = HideFlags.HideAndDontSave;
            RegisterResourceCleanup();
            return s_RoundedSprite;
        }
    }

    static void RegisterResourceCleanup()
    {
        Application.quitting -= ReleaseResources;
        Application.quitting += ReleaseResources;
#if UNITY_EDITOR
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ReleaseResources;
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ReleaseResources;
#endif
    }

    static void ReleaseResources()
    {
        if (s_HudMaterial != null)
            Object.DestroyImmediate(s_HudMaterial);
        s_HudMaterial = null;
        if (s_RoundedSprite != null)
            Object.DestroyImmediate(s_RoundedSprite);
        if (s_RoundedTexture != null)
            Object.DestroyImmediate(s_RoundedTexture);
        if (s_RoundedBorderSprite != null)
            Object.DestroyImmediate(s_RoundedBorderSprite);
        if (s_RoundedBorderTexture != null)
            Object.DestroyImmediate(s_RoundedBorderTexture);
        if (s_RingSprite != null)
            Object.DestroyImmediate(s_RingSprite);
        if (s_RingTexture != null)
            Object.DestroyImmediate(s_RingTexture);
        if (s_DiamondSprite != null)
            Object.DestroyImmediate(s_DiamondSprite);
        if (s_DiamondTexture != null)
            Object.DestroyImmediate(s_DiamondTexture);
        if (s_SolidWhiteSprite != null)
            Object.DestroyImmediate(s_SolidWhiteSprite);
        if (s_SolidWhiteTexture != null)
            Object.DestroyImmediate(s_SolidWhiteTexture);
        s_RoundedSprite = null;
        s_RoundedTexture = null;
        s_RoundedBorderSprite = null;
        s_RoundedBorderTexture = null;
        s_RingSprite = null;
        s_RingTexture = null;
        s_DiamondSprite = null;
        s_DiamondTexture = null;
        s_SolidWhiteSprite = null;
        s_SolidWhiteTexture = null;
        s_BodyFont = null;
        s_BodyLightFont = null;
        s_HeadingFont = null;
        s_DisplayFont = null;
        s_TelemetryFont = null;
    }
}
