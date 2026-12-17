using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.UI;

public sealed class FolderExitPad : MonoBehaviour
{
    static readonly Color IdleGlow = new(0.12f, 0.89f, 0.51f);
    static readonly Color ActiveGlow = new(0.53f, 1f, 0.76f);

    FolderSceneNavigator m_Navigator;
    XROrigin m_Origin;
    bool m_WasInside;
    Material m_BaseMaterial;
    Material m_RimMaterial;
    Material m_HaloMaterial;
    Material m_UpperHaloMaterial;
    Transform m_Halo;
    Transform m_UpperHalo;
    Transform m_Label;
    RectTransform m_Sweep;
    readonly List<Mesh> m_Meshes = new();

    public void Initialize(FolderSceneNavigator navigator, Transform head)
    {
        m_Navigator = navigator;
        m_Origin = head.GetComponentInParent<XROrigin>();
        if (m_Origin == null)
        {
            Debug.LogError("Exit pads require the player's XR Origin to detect floor-level steps.", this);
            enabled = false;
            return;
        }
        BuildVisuals();
    }

    void OnEnable()
    {
        // Returning to a saved pose on a plate is not a new step.
        m_WasInside = true;
    }

    void Update()
    {
        var inside = false;
        if (m_Origin != null && m_Origin.Camera != null)
        {
            // Simulator walking and room-scale tracking can move the camera without moving the rig capsule.
            var trackedPosition = m_Origin.CameraInOriginSpacePos;
            trackedPosition.y = 0f;
            var feet = m_Origin.Origin.transform.TransformPoint(trackedPosition);
            var local = transform.InverseTransformPoint(feet);
            var surface = GetComponent<BoxCollider>().bounds;
            inside = Mathf.Abs(local.x) <= 0.5f && Mathf.Abs(local.z) <= 0.5f &&
                feet.y >= surface.min.y - 0.2f && feet.y <= surface.max.y + 0.2f;
            if (inside && !m_WasInside)
                Exit();
            m_WasInside = inside;
        }
        UpdateVisuals(inside);
    }

    void FixedUpdate()
    {
        if (m_Navigator == null || !TryGetComponent<BoxCollider>(out var surface))
            return;
        var bounds = surface.bounds;
        var center = new Vector3(bounds.center.x, bounds.max.y + 0.3f, bounds.center.z);
        foreach (var collider in Physics.OverlapBox(center,
            new Vector3(bounds.extents.x, 0.35f, bounds.extents.z), Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            var file = collider.GetComponentInParent<DesktopFileItem>();
            if (file != null)
                m_Navigator.ExportFile(file);
        }
    }

    void Exit()
    {
        if (m_Navigator == null)
        {
            Debug.LogError("Exit pad has no folder navigator.", this);
            return;
        }
        m_Navigator.ChooseReturn();
    }

    void BuildVisuals()
    {
        if (transform.Find("Exit Visual") != null)
            return;
        if (TryGetComponent<MeshRenderer>(out var rootRenderer))
            rootRenderer.enabled = false;

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (lit == null || unlit == null)
            throw new System.InvalidOperationException("The exit projector requires the URP Lit and Unlit shaders.");

        m_BaseMaterial = new Material(lit) { name = "Exit Pad Base", color = new Color(0.09f, 0.14f, 0.21f, 1f) };
        m_BaseMaterial.SetFloat("_Metallic", 0.45f);
        m_BaseMaterial.SetFloat("_Smoothness", 0.65f);
        m_RimMaterial = new Material(unlit) { name = "Exit Pad Rim", color = IdleGlow };
        m_HaloMaterial = CreateTransparentUnlit("Exit Pad Halo", new Color(IdleGlow.r, IdleGlow.g, IdleGlow.b, 0.55f));
        m_UpperHaloMaterial = CreateTransparentUnlit("Exit Pad Halo Upper", new Color(IdleGlow.r, IdleGlow.g, IdleGlow.b, 0.45f));

        // Counter the non-uniform collider scale so procedural art builds in true metres.
        var visual = new GameObject("Exit Visual").transform;
        visual.SetParent(transform, false);
        var s = transform.localScale;
        visual.localScale = new Vector3(
            1f / Mathf.Max(Mathf.Abs(s.x), 0.0001f),
            1f / Mathf.Max(Mathf.Abs(s.y), 0.0001f),
            1f / Mathf.Max(Mathf.Abs(s.z), 0.0001f));

        AddPart(visual, "Pad Base", CreateBeveledDisc(28, 0.57f, 0.53f, -0.03f, 0.025f), m_BaseMaterial);
        AddPart(visual, "Pad Rim", CreateFlatRing(36, 0.49f, 0.525f, 0.028f), m_RimMaterial);

        m_Halo = AddPart(visual, "Pad Halo", CreateFlatRing(36, 0.47f, 0.51f, 0f), m_HaloMaterial);
        m_Halo.localPosition = new Vector3(0f, 0.05f, 0f);
        m_UpperHalo = AddPart(visual, "Pad Halo Upper", CreateFlatRing(36, 0.47f, 0.505f, 0f), m_UpperHaloMaterial);
        m_UpperHalo.localPosition = new Vector3(0f, 0.24f, 0f);

        BuildLabel(visual);
    }

    void BuildLabel(Transform parent)
    {
        var labelObj = new GameObject("Exit Label", typeof(RectTransform), typeof(Canvas),
            typeof(TrackedDeviceGraphicRaycaster));
        labelObj.transform.SetParent(parent, false);
        labelObj.transform.localPosition = new Vector3(0f, 1.18f, 0f);
        labelObj.transform.localScale = Vector3.one * 0.0026f;
        var rect = (RectTransform)labelObj.transform;
        rect.sizeDelta = ExitSignGraphic.Size;
        var canvas = labelObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 60;
        var bg = labelObj.AddComponent<Image>();
        bg.color = new Color(0.035f, 0.70f, 0.35f, 0.67f);
        bg.raycastTarget = true;
        var button = labelObj.AddComponent<Button>();
        DesktopUiStyle.ConfigureButton(button, bg, true);
        button.onClick.AddListener(Exit);
        var center = Vector2.one * 0.5f;
        var icon = DesktopUiStyle.Rect(rect, "Running Exit", center, center, Vector2.zero, rect.sizeDelta);
        icon.gameObject.AddComponent<ExitSignGraphic>().raycastTarget = false;
        var title = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(rect, "Text", center, center,
            new Vector2(0f, -137f), new Vector2(300f, 140f)), 112, Color.white, TextAnchor.MiddleCenter);
        title.text = "EXIT";
        title.verticalOverflow = VerticalWrapMode.Overflow;
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        DesktopUiStyle.TextGlow(title.rectTransform, 0.12f, 1f, IdleGlow);
        m_Sweep = DesktopUiStyle.Hairline(rect, "Scan", center, center, Vector2.zero,
            new Vector2(rect.sizeDelta.x, 3f), new Color(0.65f, 1f, 0.83f, 0.24f)).rectTransform;
        m_Label = labelObj.transform;
    }

    void UpdateVisuals(bool inside)
    {
        if (m_RimMaterial == null)
            return;
        var phase = (Time.unscaledTime * 0.55f) % 1f;
        var upperPhase = (phase + 0.5f) % 1f;
        var pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.5f);
        var targetAccent = (m_Navigator != null && m_Navigator.isChoosingReturn) || inside ? ActiveGlow : IdleGlow;
        m_RimMaterial.color = Color.Lerp(targetAccent * 0.85f, Color.Lerp(targetAccent, Color.white, 0.22f), pulse);
        UpdateHalo(m_Halo, m_HaloMaterial, phase, targetAccent);
        UpdateHalo(m_UpperHalo, m_UpperHaloMaterial, upperPhase, targetAccent);
        if (m_Label != null && Camera.main != null)
        {
            m_Label.gameObject.SetActive(m_Navigator == null || !m_Navigator.isChoosingReturn);
            var bob = Mathf.Sin(Time.unscaledTime * 2.2f) * 0.014f;
            m_Label.localPosition = new Vector3(0f, 1.18f + bob, 0f);
            m_Sweep.anchoredPosition = Vector2.up * ((phase - 0.5f) * (ExitSignGraphic.Size.y - 3f));
            var direction = Vector3.ProjectOnPlane(m_Label.position - Camera.main.transform.position, Vector3.up);
            if (direction.sqrMagnitude > 0.0001f)
                m_Label.rotation = Quaternion.LookRotation(direction, Vector3.up);
            var labelCanvas = m_Label.GetComponent<Canvas>();
            if (labelCanvas != null && labelCanvas.worldCamera != Camera.main)
                labelCanvas.worldCamera = Camera.main;
        }
    }

    static void UpdateHalo(Transform halo, Material material, float phase, Color accent)
    {
        if (halo == null || material == null)
            return;
        halo.localPosition = new Vector3(0f, Mathf.Lerp(0.04f, 0.65f, phase), 0f);
        var scale = Mathf.Lerp(1f, 0.74f, phase);
        halo.localScale = new Vector3(scale, 1f, scale);
        var fade = Mathf.Sin(phase * Mathf.PI);
        material.color = new Color(accent.r, accent.g, accent.b, fade * 0.32f);
    }

    Transform AddPart(Transform parent, string name, Mesh mesh, Material material)
    {
        m_Meshes.Add(mesh);
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        return part.transform;
    }

    static Material CreateTransparentUnlit(string name, Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name, color = color };
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }

    static Mesh CreateBeveledDisc(int segments, float bottomRadius, float topRadius, float bottomY, float topY)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        // Top cap center
        vertices.Add(new Vector3(0f, topY, 0f));
        for (var i = 0; i < segments; i++)
        {
            var angle = i * Mathf.PI * 2f / segments;
            var c = Mathf.Cos(angle);
            var s = Mathf.Sin(angle);
            vertices.Add(new Vector3(c * topRadius, topY, s * topRadius));
        }
        for (var i = 0; i < segments; i++)
        {
            var curr = 1 + i;
            var next = 1 + (i + 1) % segments;
            triangles.AddRange(new[] { 0, next, curr });
        }
        // Beveled side wall
        var sideStart = vertices.Count;
        for (var i = 0; i < segments; i++)
        {
            var angle = i * Mathf.PI * 2f / segments;
            var c = Mathf.Cos(angle);
            var s = Mathf.Sin(angle);
            vertices.Add(new Vector3(c * bottomRadius, bottomY, s * bottomRadius));
            vertices.Add(new Vector3(c * topRadius, topY, s * topRadius));
        }
        for (var i = 0; i < segments; i++)
        {
            var a = sideStart + i * 2;
            var b = sideStart + ((i + 1) % segments) * 2;
            triangles.AddRange(new[] { a, b + 1, b, a, a + 1, b + 1 });
        }
        var mesh = new Mesh { name = "Exit Pad Base" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh CreateFlatRing(int segments, float innerRadius, float outerRadius, float y)
    {
        var vertices = new Vector3[segments * 2];
        var triangles = new int[segments * 6];
        for (var i = 0; i < segments; i++)
        {
            var angle = i * Mathf.PI * 2f / segments;
            var c = Mathf.Cos(angle);
            var s = Mathf.Sin(angle);
            vertices[i * 2] = new Vector3(c * innerRadius, y, s * innerRadius);
            vertices[i * 2 + 1] = new Vector3(c * outerRadius, y, s * outerRadius);
            var next = (i + 1) % segments;
            var t = i * 6;
            triangles[t] = i * 2;
            triangles[t + 1] = next * 2 + 1;
            triangles[t + 2] = i * 2 + 1;
            triangles[t + 3] = i * 2;
            triangles[t + 4] = next * 2;
            triangles[t + 5] = next * 2 + 1;
        }
        var mesh = new Mesh { name = "Exit Pad Ring" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void OnDestroy()
    {
        foreach (var mesh in m_Meshes)
            if (mesh != null) Destroy(mesh);
        m_Meshes.Clear();
        if (m_BaseMaterial != null) Destroy(m_BaseMaterial);
        if (m_RimMaterial != null) Destroy(m_RimMaterial);
        if (m_HaloMaterial != null) Destroy(m_HaloMaterial);
        if (m_UpperHaloMaterial != null) Destroy(m_UpperHaloMaterial);
    }
}
