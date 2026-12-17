using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Text))]
public sealed class DesktopTextGlow : BaseMeshEffect
{
    static readonly Vector2[] OuterRing = BuildRing(12, 0f);
    static readonly Vector2[] MidRing = BuildRing(8, Mathf.PI / 12f);
    static readonly Vector2[] InnerRing = BuildRing(4, Mathf.PI / 4f);
    static readonly Vector2[] FallbackOuter = BuildRing(8, 0f);
    static readonly Vector2[] FallbackInner = BuildRing(6, Mathf.PI / 6f);

    static readonly List<UIVertex> SourceVertices = new(512);
    static readonly UIVertex[] QuadBuffer = new UIVertex[4];

    static readonly Color DefaultWhiteGlow = new(0.32f, 0.90f, 1f, 1f);

    [SerializeField, Range(0f, 2f)] float m_Intensity = 1f;
    [SerializeField, Range(0.25f, 2.5f)] float m_RadiusScale = 1f;
    [SerializeField] bool m_UseCustomColor;
    [SerializeField] Color m_CustomColor = new(0.26f, 0.86f, 1f, 1f);

    Text m_Text;

    public float intensity => m_Intensity;
    public float radiusScale => m_RadiusScale;

    public void Configure(float intensity = 1f, float radiusScale = 1f, Color? customColor = null)
    {
        m_Intensity = Mathf.Clamp(intensity, 0f, 2f);
        m_RadiusScale = Mathf.Clamp(radiusScale, 0.25f, 2.5f);
        m_UseCustomColor = customColor.HasValue;
        if (customColor.HasValue)
            m_CustomColor = customColor.Value;
        if (graphic != null)
            graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || m_Intensity <= 0.001f)
            return;

        var vertCount = vh.currentVertCount;
        if (vertCount < 4 || (vertCount & 3) != 0)
            return;

        if (m_Text == null)
            m_Text = GetComponent<Text>();
        if (m_Text == null)
            return;

        SourceVertices.Clear();
        if (SourceVertices.Capacity < vertCount)
            SourceVertices.Capacity = vertCount;
        for (var i = 0; i < vertCount; i++)
        {
            UIVertex v = default;
            vh.PopulateUIVertex(ref v, i);
            SourceVertices.Add(v);
        }

        // Skip dark ink text so dark-on-light elements never receive a bright halo.
        var sampleColor = (Color)SourceVertices[0].color;
        var samplePeak = Mathf.Max(sampleColor.r, Mathf.Max(sampleColor.g, sampleColor.b));
        if (samplePeak < 0.35f || sampleColor.a < 0.01f)
            return;

        var quadCount = vertCount / 4;
        var effectiveFontSize = m_Text.resizeTextForBestFit &&
            m_Text.cachedTextGenerator != null &&
            m_Text.cachedTextGenerator.fontSizeUsedForBestFit > 0
            ? m_Text.cachedTextGenerator.fontSizeUsedForBestFit
            : m_Text.fontSize;
        var baseRadius = Mathf.Clamp(effectiveFontSize * 0.175f, 2.2f, 9.5f) * m_RadiusScale;

        vh.Clear();

        // One soft ring is enough for small body copy and frequently changing readouts.
        if (m_Intensity <= 0.09f && quadCount <= 1600)
        {
            EmitRing(vh, MidRing, baseRadius * 0.72f, 0.35f * m_Intensity, 0.1f);
        }
        else if (quadCount <= 550)
        {
            EmitRing(vh, OuterRing, baseRadius * 1.00f, 0.095f * m_Intensity, 0.00f);
            EmitRing(vh, MidRing, baseRadius * 0.54f, 0.180f * m_Intensity, 0.28f);
            EmitRing(vh, InnerRing, baseRadius * 0.22f, 0.340f * m_Intensity, 0.58f);
        }
        else if (quadCount <= 1000)
        {
            EmitRing(vh, FallbackOuter, baseRadius * 0.88f, 0.130f * m_Intensity, 0.10f);
            EmitRing(vh, FallbackInner, baseRadius * 0.38f, 0.245f * m_Intensity, 0.38f);
        }
        else if (quadCount <= 2200)
        {
            EmitRing(vh, InnerRing, baseRadius * 0.45f, 0.270f * m_Intensity, 0.30f);
        }

        // Render original razor-sharp foreground glyphs last on top of the luminous halo.
        for (var q = 0; q < vertCount; q += 4)
        {
            QuadBuffer[0] = SourceVertices[q];
            QuadBuffer[1] = SourceVertices[q + 1];
            QuadBuffer[2] = SourceVertices[q + 2];
            QuadBuffer[3] = SourceVertices[q + 3];
            vh.AddUIVertexQuad(QuadBuffer);
        }
    }

    void EmitRing(VertexHelper vh, Vector2[] directions, float radius, float alphaScale, float coreWhiten)
    {
        var vertCount = SourceVertices.Count;
        var dirCount = directions.Length;

        for (var d = 0; d < dirCount; d++)
        {
            var dx = directions[d].x * radius;
            var dy = directions[d].y * radius;

            for (var q = 0; q < vertCount; q += 4)
            {
                var src0 = SourceVertices[q];
                if (src0.color.a == 0)
                    continue;

                var glowColor = ResolveGlowColor(src0.color, alphaScale, coreWhiten);
                for (var c = 0; c < 4; c++)
                {
                    var v = SourceVertices[q + c];
                    v.position.x += dx;
                    v.position.y += dy;
                    v.color = glowColor;
                    QuadBuffer[c] = v;
                }
                vh.AddUIVertexQuad(QuadBuffer);
            }
        }
    }

    Color32 ResolveGlowColor(Color32 source, float alphaScale, float coreWhiten)
    {
        var srcAlpha = source.a / 255f;
        Color hue;
        if (m_UseCustomColor)
        {
            hue = m_CustomColor;
        }
        else
        {
            var r = source.r / 255f;
            var g = source.g / 255f;
            var b = source.b / 255f;
            var peak = Mathf.Max(r, Mathf.Max(g, b));
            var min = Mathf.Min(r, Mathf.Min(g, b));
            if (peak < 0.001f)
            {
                hue = DefaultWhiteGlow;
            }
            else
            {
                var sat = (peak - min) / peak;
                var boosted = new Color(r / peak, g / peak, b / peak, 1f);
                // White and near-white glyphs radiate ice-cyan light; tinted glyphs radiate their own hue.
                hue = sat < 0.22f
                    ? Color.Lerp(DefaultWhiteGlow, boosted, sat / 0.22f)
                    : boosted;
            }
        }

        if (coreWhiten > 0f)
            hue = Color.Lerp(hue, Color.white, coreWhiten);

        hue.a = Mathf.Clamp01(srcAlpha * alphaScale);
        return hue;
    }

    static Vector2[] BuildRing(int count, float phaseRadians)
    {
        var dirs = new Vector2[count];
        var step = Mathf.PI * 2f / count;
        for (var i = 0; i < count; i++)
        {
            var angle = phaseRadians + i * step;
            dirs[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return dirs;
    }
}
