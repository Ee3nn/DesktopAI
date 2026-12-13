using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class DesktopPlatform : MonoBehaviour
{
    [SerializeField, Min(0.5f)] float m_GridSpacing = 1f;
    [SerializeField, Min(0.01f)] float m_PlatformDepth = 0.25f;
    Material[] m_Materials;
    Texture2D m_Gradient;
    GameObject m_Details;
    Mesh m_Mesh;
    Vector3 m_LastScale;
    Bounds m_LastBounds;
    bool m_RebuildRequested;
    MeshRenderer m_SourceRenderer;
    bool m_SourceWasForcedOff;

    void OnEnable() => Rebuild();
    void OnValidate() => m_RebuildRequested = true;

    void Update()
    {
        var filter = GetComponent<MeshFilter>();
        if (filter.sharedMesh != null && (m_Details == null || m_RebuildRequested ||
            m_LastScale != transform.lossyScale || m_LastBounds != filter.sharedMesh.bounds))
            Rebuild();
    }

    void OnDisable() => Release();

    void Rebuild()
    {
        Release();
        var source = GetComponent<MeshFilter>().sharedMesh;
        if (source == null)
            return;
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (lit == null || unlit == null)
        {
            Debug.LogError("Desktop platforms require URP Lit and Unlit shaders.", this);
            enabled = false;
            return;
        }
        m_Materials = new[]
        {
            Material(lit, "Desktop Matte Surface", Color.white),
            Material(lit, "Desktop Grid", new Color(0.25f, 0.34f, 0.43f)),
            Material(lit, "Desktop Edge and Taskbar", new Color(0.08f, 0.13f, 0.19f)),
            Material(unlit, "Desktop Cyan Trim", new Color(0.22f, 0.75f, 0.9f))
        };
        m_Gradient = new Texture2D(64, 64, TextureFormat.RGB24, true)
        {
            name = "Desktop Blue Grey Gradient", hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
        };
        var pixels = new Color[64 * 64];
        for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
                pixels[y * 64 + x] = Color.Lerp(new Color(0.19f, 0.27f, 0.36f),
                    new Color(0.29f, 0.38f, 0.47f), y / 63f);
        m_Gradient.SetPixels(pixels);
        m_Gradient.Apply(true, false);
        m_Materials[0].SetTexture("_BaseMap", m_Gradient);

        m_LastScale = transform.lossyScale;
        m_LastBounds = source.bounds;
        var sx = Mathf.Max(Mathf.Abs(m_LastScale.x), 0.0001f);
        var sy = Mathf.Max(Mathf.Abs(m_LastScale.y), 0.0001f);
        var sz = Mathf.Max(Mathf.Abs(m_LastScale.z), 0.0001f);
        var b = m_LastBounds;
        var top = b.max.y;
        var yTop = top + 0.013f / sy;
        var vertices = new List<Vector3>();
        var triangles = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        void Quad(int material, Vector3 a, Vector3 c, Vector3 d, Vector3 e)
        {
            var i = vertices.Count;
            vertices.AddRange(new[] { a, c, d, e });
            triangles[material].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        void Flat(int material, float x0, float z0, float x1, float z1, float height)
        {
            Quad(material, new Vector3(x0, height, z0), new Vector3(x0, height, z1),
                new Vector3(x1, height, z1), new Vector3(x1, height, z0));
        }
        // Overlay the floor without serializing generated materials onto the authored renderer.
        Flat(3, b.min.x, b.min.z, b.max.x, b.max.z, top + 0.01f / sy);
        var spacing = Mathf.Max(0.5f, m_GridSpacing, b.size.x * sx / 256f, b.size.z * sz / 256f);
        for (var x = b.min.x + spacing / sx; x < b.max.x; x += spacing / sx)
            Flat(0, x - 0.006f / sx, b.min.z, x + 0.006f / sx, b.max.z, yTop);
        for (var z = b.min.z + spacing / sz; z < b.max.z; z += spacing / sz)
            Flat(0, b.min.x, z - 0.006f / sz, b.max.x, z + 0.006f / sz, yTop);

        var bottom = top - Mathf.Max(0.01f, m_PlatformDepth) / sy;
        Quad(1, new Vector3(b.min.x, bottom, b.min.z), new Vector3(b.min.x, top, b.min.z),
            new Vector3(b.max.x, top, b.min.z), new Vector3(b.max.x, bottom, b.min.z));
        Quad(1, new Vector3(b.max.x, bottom, b.max.z), new Vector3(b.max.x, top, b.max.z),
            new Vector3(b.min.x, top, b.max.z), new Vector3(b.min.x, bottom, b.max.z));
        Quad(1, new Vector3(b.min.x, bottom, b.max.z), new Vector3(b.min.x, top, b.max.z),
            new Vector3(b.min.x, top, b.min.z), new Vector3(b.min.x, bottom, b.min.z));
        Quad(1, new Vector3(b.max.x, bottom, b.min.z), new Vector3(b.max.x, top, b.min.z),
            new Vector3(b.max.x, top, b.max.z), new Vector3(b.max.x, bottom, b.max.z));
        Flat(1, b.min.x, b.min.z, b.max.x, b.max.z, bottom);

        var rimX = Mathf.Min(0.05f / sx, b.extents.x);
        var rimZ = Mathf.Min(0.05f / sz, b.extents.z);
        var rimY = top + 0.016f / sy;
        Flat(2, b.min.x, b.min.z, b.min.x + rimX, b.max.z, rimY);
        Flat(2, b.max.x - rimX, b.min.z, b.max.x, b.max.z, rimY);
        Flat(2, b.min.x, b.min.z, b.max.x, b.min.z + rimZ, rimY);
        Flat(2, b.min.x, b.max.z - rimZ, b.max.x, b.max.z, rimY);

        var halfBar = Mathf.Min(2f / sx, b.extents.x * 0.65f);
        var barBack = b.min.z + Mathf.Min(0.18f / sz, b.size.z * 0.05f);
        var barFront = barBack + Mathf.Min(0.45f / sz, b.size.z * 0.1f);
        Flat(1, b.center.x - halfBar, barBack, b.center.x + halfBar, barFront, rimY);
        m_Mesh = new Mesh { name = "Desktop Platform Details", hideFlags = HideFlags.HideAndDontSave };
        m_Mesh.SetVertices(vertices);
        var uvs = new List<Vector2>(vertices.Count);
        foreach (var vertex in vertices)
            uvs.Add(new Vector2(Mathf.InverseLerp(b.min.x, b.max.x, vertex.x),
                Mathf.InverseLerp(b.min.z, b.max.z, vertex.z)));
        m_Mesh.SetUVs(0, uvs);
        m_Mesh.subMeshCount = 4;
        for (var i = 0; i < 4; i++)
            m_Mesh.SetTriangles(triangles[i], i);
        m_Mesh.RecalculateNormals();
        m_Mesh.RecalculateBounds();
        m_Details = new GameObject("Desktop Platform Visuals", typeof(MeshFilter), typeof(MeshRenderer))
        {
            hideFlags = HideFlags.DontSave, layer = gameObject.layer
        };
        m_Details.transform.SetParent(transform, false);
        m_Details.GetComponent<MeshFilter>().sharedMesh = m_Mesh;
        var renderer = m_Details.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { m_Materials[1], m_Materials[2], m_Materials[3], m_Materials[0] };
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        // The generated platform replaces the visible ground, not its mesh or collider.
        // Drawing both exposes the original missing material at edges and from below.
        m_SourceRenderer = GetComponent<MeshRenderer>();
        m_SourceWasForcedOff = m_SourceRenderer.forceRenderingOff;
        m_SourceRenderer.forceRenderingOff = true;
        m_RebuildRequested = false;
    }

    static Material Material(Shader shader, string name, Color color)
    {
        var material = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
        material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.12f);
        return material;
    }

    void Release()
    {
        if (m_SourceRenderer != null)
            m_SourceRenderer.forceRenderingOff = m_SourceWasForcedOff;
        m_SourceRenderer = null;
        if (m_Details != null)
            m_Details.SetActive(false);
        Dispose(m_Details);
        Dispose(m_Mesh);
        Dispose(m_Gradient);
        if (m_Materials != null)
            foreach (var material in m_Materials)
                Dispose(material);
        m_Details = null;
        m_Materials = null;
        m_Mesh = null;
        m_Gradient = null;
    }

    static void Dispose(Object obj)
    {
        if (obj == null)
            return;
        if (Application.isPlaying)
            Destroy(obj);
        else
            DestroyImmediate(obj);
    }
}
