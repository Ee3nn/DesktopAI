using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Text))]
public sealed class SubtitleTextShadow : BaseMeshEffect
{
    static readonly List<UIVertex> s_Source = new();
    static readonly List<UIVertex> s_Output = new();

    static readonly Vector2[] s_OutlineDirections8 =
    {
        new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f),
        new(0.7071f, 0.7071f), new(-0.7071f, 0.7071f), new(0.7071f, -0.7071f), new(-0.7071f, -0.7071f)
    };

    static readonly Vector2[] s_OutlineDirections4 =
    {
        new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f)
    };

    static readonly Vector2[] s_DropDirections6 =
    {
        new(0f, 0f),
        new(1f, 0f), new(-1f, 0f), new(0f, -1f),
        new(0.7071f, -0.7071f), new(-0.7071f, -0.7071f)
    };

    [SerializeField] Color m_ShadowColor = new(0.02f, 0.02f, 0.03f, 0.90f);
    [SerializeField] float m_OutlineRadius = 2.1f;
    [SerializeField] Vector2 m_DropOffset = new(0f, -2.6f);
    [SerializeField] float m_DropSpread = 1.6f;
    [SerializeField] float m_DropAlphaScale = 0.42f;

    public Color shadowColor => m_ShadowColor;
    public float outlineRadius => m_OutlineRadius;

    public void Configure(Color color, float outlineRadius, Vector2 dropOffset, float dropSpread = 1.6f, float dropAlphaScale = 0.42f)
    {
        m_ShadowColor = color;
        m_OutlineRadius = Mathf.Max(0f, outlineRadius);
        m_DropOffset = dropOffset;
        m_DropSpread = Mathf.Max(0f, dropSpread);
        m_DropAlphaScale = Mathf.Clamp01(dropAlphaScale);
        if (graphic != null)
            graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0)
            return;

        s_Source.Clear();
        vh.GetUIVertexStream(s_Source);
        if (s_Source.Count == 0)
            return;

        var scale = 1f;
        if (graphic is Text text)
        {
            var effectiveSize = text.resizeTextForBestFit && text.cachedTextGenerator.fontSizeUsedForBestFit > 0
                ? text.cachedTextGenerator.fontSizeUsedForBestFit
                : text.fontSize;
            if (effectiveSize > 0)
                scale = Mathf.Clamp(effectiveSize / 34f, 0.55f, 1.4f);
        }

        var quadCount = s_Source.Count / 6;
        s_Output.Clear();

        if (quadCount > 1600)
        {
            AppendOffsetPass(m_DropOffset * scale, m_ShadowColor.a);
        }
        else if (quadCount > 700)
        {
            AppendOffsetPass(m_DropOffset * scale, m_ShadowColor.a * m_DropAlphaScale);
            var radius = m_OutlineRadius * scale;
            for (var i = 0; i < s_OutlineDirections4.Length; i++)
                AppendOffsetPass(s_OutlineDirections4[i] * radius, m_ShadowColor.a * 0.85f);
        }
        else
        {
            var dropBase = m_DropOffset * scale;
            var spread = m_DropSpread * scale;
            var dropAlpha = m_ShadowColor.a * m_DropAlphaScale;
            for (var i = 0; i < s_DropDirections6.Length; i++)
                AppendOffsetPass(dropBase + s_DropDirections6[i] * spread, i == 0 ? dropAlpha * 1.15f : dropAlpha * 0.65f);

            var radius = m_OutlineRadius * scale;
            var outlineAlpha = m_ShadowColor.a * 0.82f;
            for (var i = 0; i < s_OutlineDirections8.Length; i++)
                AppendOffsetPass(s_OutlineDirections8[i] * radius, outlineAlpha);
        }

        s_Output.AddRange(s_Source);
        vh.Clear();
        vh.AddUIVertexTriangleStream(s_Output);
    }

    void AppendOffsetPass(Vector2 offset, float alpha)
    {
        if (alpha <= 0.001f)
            return;

        for (var i = 0; i < s_Source.Count; i++)
        {
            var vertex = s_Source[i];
            vertex.position.x += offset.x;
            vertex.position.y += offset.y;
            var c = m_ShadowColor;
            c.a = Mathf.Clamp01(alpha) * (vertex.color.a / 255f);
            vertex.color = c;
            s_Output.Add(vertex);
        }
    }
}
