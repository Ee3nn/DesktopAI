using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class ExitSignGraphic : MaskableGraphic
{
    public static readonly Vector2 Size = new(320f, 420f);

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var white = new Color(0.91f, 1f, 0.94f, 0.97f);
        var green = new Color(0.01f, 0.53f, 0.31f);
        var offset = Size * 0.5f;

        void Quad(Color tint, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var i = mesh.currentVertCount;
            mesh.AddVert(a - offset, tint, Vector2.zero);
            mesh.AddVert(b - offset, tint, Vector2.zero);
            mesh.AddVert(c - offset, tint, Vector2.zero);
            mesh.AddVert(d - offset, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }

        void Disc(Vector2 center, float radius)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(center - offset, green, Vector2.zero);
            for (var i = 0; i <= 24; i++)
            {
                var angle = i * Mathf.PI / 12f;
                mesh.AddVert(center - offset + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius,
                    green, Vector2.zero);
                if (i > 0)
                    mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        // Left arrow and doorway above the EXIT lettering.
        Quad(white, new(14, 259), new(58, 306), new(91, 306), new(47, 259));
        Quad(white, new(14, 259), new(47, 259), new(91, 212), new(58, 212));
        Quad(white, new(40, 245), new(40, 273), new(99, 273), new(99, 245));
        Quad(white, new(116, 138), new(116, 386), new(273, 386), new(273, 138));

        // Running silhouette cut through the light of the doorway.
        Disc(new(174, 352), 18f);
        Quad(green, new(116, 273), new(116, 293), new(148, 293), new(151, 273));
        Quad(green, new(134, 286), new(170, 331), new(193, 325), new(151, 273));
        Quad(green, new(170, 331), new(209, 331), new(231, 271), new(190, 264));
        Quad(green, new(195, 331), new(241, 331), new(234, 312), new(196, 312));
        Quad(green, new(219, 322), new(241, 331), new(262, 289), new(245, 280));
        Disc(new(253.5f, 284.5f), 9.5f);
        Quad(green, new(138, 168), new(191, 272), new(223, 265), new(165, 168));
        Quad(green, new(190, 266), new(231, 271), new(234, 208), new(212, 188));
        Quad(green, new(212, 188), new(218, 212), new(277, 212), new(298, 188));

        var scan = new Color(0.58f, 1f, 0.78f, 0.095f);
        for (var y = 4; y < Size.y; y += 8)
            Quad(scan, new(0, y), new(0, y + 1), new(Size.x, y + 1), new(Size.x, y));
    }
}
