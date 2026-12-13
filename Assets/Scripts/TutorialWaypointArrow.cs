using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class TutorialWaypointArrow : MonoBehaviour
{
    const float FloorOffset = 0.035f;
    const float StartMargin = 0.75f;
    const float EndMargin = 0.75f;
    const float ChevronSpacing = 0.85f;
    const float FlowSpeed = 1.15f;
    const int MaxChevrons = 16;

    Transform m_Target;
    Mesh m_ArrowMesh;
    Mesh m_ChevronMesh;
    Mesh m_RingMesh;
    Material m_PrimaryMaterial;
    Material m_RingMaterial;
    Transform m_LeadArrow;
    Transform m_TargetRing;
    readonly List<Transform> m_Chevrons = new();
    bool m_Visible;

    public bool isVisible => m_Visible;
    public Transform currentTarget => m_Target;

    public void SetTarget(Transform target)
    {
        m_Target = target;
        if (target == null)
        {
            Hide();
            return;
        }
        EnsureVisuals();
        UpdateGeometry();
    }

    public void Hide()
    {
        m_Target = null;
        SetVisualsActive(false);
    }

    void LateUpdate()
    {
        if (m_Target == null || !m_Target.gameObject.activeInHierarchy)
        {
            SetVisualsActive(false);
            return;
        }
        EnsureVisuals();
        UpdateGeometry();
    }

    void UpdateGeometry()
    {
        var camera = Camera.main;
        if (camera == null || m_Target == null || !m_Target.gameObject.activeInHierarchy)
        {
            SetVisualsActive(false);
            return;
        }

        var floorY = ResolveFloorY();
        var playerFlat = new Vector3(camera.transform.position.x, floorY, camera.transform.position.z);
        var targetFlat = new Vector3(m_Target.position.x, floorY, m_Target.position.z);
        var delta = targetFlat - playerFlat;
        var distance = delta.magnitude;

        var pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.5f);
        var glow = Color.Lerp(DesktopUiStyle.Gold, new Color(1f, 0.95f, 0.6f, 1f), pulse);
        SetMaterialColor(m_PrimaryMaterial, glow);
        SetMaterialColor(m_RingMaterial, Color.Lerp(DesktopUiStyle.Accent, glow, 0.65f));

        m_TargetRing.gameObject.SetActive(true);
        m_TargetRing.position = new Vector3(targetFlat.x, floorY + FloorOffset * 0.85f, targetFlat.z);
        var ringScale = Mathf.Lerp(0.92f, 1.12f, pulse);
        m_TargetRing.localScale = new Vector3(ringScale, 1f, ringScale);

        if (distance < 0.35f)
        {
            m_LeadArrow.gameObject.SetActive(false);
            for (var i = 0; i < m_Chevrons.Count; i++)
                m_Chevrons[i].gameObject.SetActive(false);
            m_Visible = true;
            return;
        }

        var direction = delta / distance;
        var rotation = Quaternion.LookRotation(direction, Vector3.up);
        var leadDistance = Mathf.Min(StartMargin, distance * 0.45f);
        m_LeadArrow.gameObject.SetActive(true);
        m_LeadArrow.SetPositionAndRotation(
            playerFlat + direction * leadDistance + Vector3.up * FloorOffset,
            rotation);
        var arrowPulse = Mathf.Lerp(0.94f, 1.08f, pulse);
        m_LeadArrow.localScale = new Vector3(arrowPulse, 1f, arrowPulse);

        var trailStart = leadDistance + 0.65f;
        var trailEnd = distance - EndMargin;
        var trailLength = trailEnd - trailStart;
        var activeChevrons = 0;
        if (trailLength > 0.25f)
        {
            var offset = Mathf.Repeat(Time.unscaledTime * FlowSpeed, ChevronSpacing);
            for (var d = trailStart + offset; d <= trailEnd && activeChevrons < MaxChevrons; d += ChevronSpacing)
            {
                var chevron = m_Chevrons[activeChevrons++];
                chevron.gameObject.SetActive(true);
                chevron.SetPositionAndRotation(
                    playerFlat + direction * d + Vector3.up * FloorOffset,
                    rotation);
                var edgeFade = Mathf.Clamp01(Mathf.Min(d - trailStart, trailEnd - d) / 0.45f);
                var scale = Mathf.Lerp(0.65f, 1f, edgeFade);
                chevron.localScale = new Vector3(scale, 1f, scale);
            }
        }
        for (var i = activeChevrons; i < m_Chevrons.Count; i++)
            m_Chevrons[i].gameObject.SetActive(false);

        m_Visible = true;
    }

    static float ResolveFloorY()
    {
        var floor = FindFirstObjectByType<AdaptivePlaneBoundary>(FindObjectsInactive.Exclude);
        if (floor != null && floor.TryGetComponent<Renderer>(out var renderer))
            return renderer.bounds.max.y;
        return 0f;
    }

    void EnsureVisuals()
    {
        if (m_LeadArrow != null)
            return;

        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        m_PrimaryMaterial = new Material(shader) { name = "Tutorial Waypoint Arrow", hideFlags = HideFlags.HideAndDontSave };
        m_RingMaterial = new Material(shader) { name = "Tutorial Waypoint Ring", hideFlags = HideFlags.HideAndDontSave };
        SetMaterialColor(m_PrimaryMaterial, DesktopUiStyle.Gold);
        SetMaterialColor(m_RingMaterial, DesktopUiStyle.Accent);

        m_ArrowMesh = BuildArrowMesh();
        m_ChevronMesh = BuildChevronMesh();
        m_RingMesh = BuildRingMesh();

        m_LeadArrow = CreateMeshPart("Lead Waypoint Arrow", m_ArrowMesh, m_PrimaryMaterial);
        m_TargetRing = CreateMeshPart("Target Floor Ring", m_RingMesh, m_RingMaterial);
        for (var i = 0; i < MaxChevrons; i++)
            m_Chevrons.Add(CreateMeshPart("Path Chevron " + i, m_ChevronMesh, m_PrimaryMaterial));
        SetVisualsActive(false);
    }

    Transform CreateMeshPart(string partName, Mesh mesh, Material material)
    {
        var obj = new GameObject(partName);
        obj.transform.SetParent(transform, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return obj.transform;
    }

    void SetVisualsActive(bool active)
    {
        m_Visible = active;
        if (m_LeadArrow != null)
            m_LeadArrow.gameObject.SetActive(active);
        if (m_TargetRing != null)
            m_TargetRing.gameObject.SetActive(active);
        for (var i = 0; i < m_Chevrons.Count; i++)
            if (m_Chevrons[i] != null)
                m_Chevrons[i].gameObject.SetActive(active);
    }

    static void SetMaterialColor(Material material, Color color)
    {
        if (material == null)
            return;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
    }

    static Mesh BuildArrowMesh()
    {
        // Flat directional arrow pointing along +Z.
        var mesh = new Mesh { name = "Tutorial Arrow Mesh", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[]
        {
            new Vector3(-0.09f, 0f, -0.32f),
            new Vector3(0.09f, 0f, -0.32f),
            new Vector3(-0.09f, 0f, 0.04f),
            new Vector3(0.09f, 0f, 0.04f),
            new Vector3(-0.26f, 0f, 0.04f),
            new Vector3(0.26f, 0f, 0.04f),
            new Vector3(0f, 0f, 0.42f)
        };
        mesh.triangles = new[]
        {
            0, 2, 1,
            1, 2, 3,
            4, 6, 5
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh BuildChevronMesh()
    {
        // Wide chevron pointing along +Z.
        var mesh = new Mesh { name = "Tutorial Chevron Mesh", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[]
        {
            new Vector3(-0.24f, 0f, -0.14f),
            new Vector3(-0.14f, 0f, -0.18f),
            new Vector3(0f, 0f, 0.14f),
            new Vector3(0f, 0f, 0.02f),
            new Vector3(0.24f, 0f, -0.14f),
            new Vector3(0.14f, 0f, -0.18f)
        };
        mesh.triangles = new[]
        {
            0, 2, 1,
            1, 2, 3,
            3, 2, 5,
            5, 2, 4
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh BuildRingMesh()
    {
        const int segments = 32;
        const float innerRadius = 0.52f;
        const float outerRadius = 0.62f;
        var vertices = new Vector3[segments * 2];
        var triangles = new int[segments * 6];
        for (var i = 0; i < segments; i++)
        {
            var angle = i * Mathf.PI * 2f / segments;
            var cos = Mathf.Cos(angle);
            var sin = Mathf.Sin(angle);
            vertices[i * 2] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
            vertices[i * 2 + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
            var next = (i + 1) % segments;
            var t = i * 6;
            triangles[t] = i * 2;
            triangles[t + 1] = next * 2 + 1;
            triangles[t + 2] = i * 2 + 1;
            triangles[t + 3] = i * 2;
            triangles[t + 4] = next * 2;
            triangles[t + 5] = next * 2 + 1;
        }
        var mesh = new Mesh { name = "Tutorial Floor Ring Mesh", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void OnDisable() => SetVisualsActive(false);

    void OnDestroy()
    {
        if (m_ArrowMesh != null) Destroy(m_ArrowMesh);
        if (m_ChevronMesh != null) Destroy(m_ChevronMesh);
        if (m_RingMesh != null) Destroy(m_RingMesh);
        if (m_PrimaryMaterial != null) Destroy(m_PrimaryMaterial);
        if (m_RingMaterial != null) Destroy(m_RingMaterial);
    }
}
