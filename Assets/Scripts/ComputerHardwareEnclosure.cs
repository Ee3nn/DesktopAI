using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Surrounds the desktop and nested folders with a PC case. The north motherboard faces
/// the south GPU, and the west console and I/O racks face the east intake fans and power looms.
/// Player activity drives the temperature display, fan speeds and cable currents.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(AdaptivePlaneBoundary))]
public sealed class ComputerHardwareEnclosure : MonoBehaviour
{
    public const string EnclosureRootName = "Computer Hardware Enclosure";

    // Submesh indices for the single batched static hardware mesh.
    const int SubPcb = 0;
    const int SubChassisDark = 1;
    const int SubHeatsinkBlack = 2;
    const int SubMetalGunmetal = 3;
    const int SubAccentDim = 4;
    const int SubAccentSubtle = 5;
    const int SubCurrentCable = 6;
    const int SubCurrentPatch = 7;
    const int SubInlay = 8;
    const int SubServerLeds = 9;
    const int StaticSubmeshCount = 10;

    const float WallClearance = 1.65f;
    const float SubFloorDepth = 2.4f;
    const float SocketFace = 0.55f;
    const float DisplayConnectorScale = 1.6f;

    // Thermal & PWM fan curve constants.
    const float IdleCpuTempC = 35f;
    const float MaxCpuTempC = 84f;
    const float IdleFanMultiplier = 0.22f;
    const float MaxFanMultiplier = 2.45f;

    static readonly int CurrentPhaseProp = Shader.PropertyToID("_CurrentPhase");
    static readonly int UseExternalPhaseProp = Shader.PropertyToID("_UseExternalPhase");
    static readonly int ActivityProp = Shader.PropertyToID("_Activity");
    static readonly int IntensityProp = Shader.PropertyToID("_Intensity");

    static readonly Color32 Cyan = new(10, 196, 255, 235);
    static readonly Color32 Blue = new(28, 65, 255, 235);
    static readonly Color32 Violet = new(109, 35, 255, 235);
    static readonly Color32 Pink = new(255, 32, 112, 235);

    sealed class SocketProfile
    {
        public readonly float tongueWidth;
        public readonly int contacts;
        public readonly Vector2[] outline;

        public SocketProfile(float tongueWidth, int contacts, params Vector2[] outline)
        {
            this.tongueWidth = tongueWidth;
            this.contacts = contacts;
            this.outline = outline;
        }
    }

    static readonly SocketProfile UsbA = new(0.68f, 4,
        new(-0.42f, 0.21f), new(0.42f, 0.21f), new(0.42f, -0.21f), new(-0.42f, -0.21f));
    static readonly SocketProfile UsbC = new(0.44f, 12,
        new(-0.21f, 0.16f), new(0.21f, 0.16f), new(0.29f, 0.14f), new(0.35f, 0.08f),
        new(0.37f, 0f), new(0.35f, -0.08f), new(0.29f, -0.14f), new(0.21f, -0.16f),
        new(-0.21f, -0.16f), new(-0.29f, -0.14f), new(-0.35f, -0.08f), new(-0.37f, 0f),
        new(-0.35f, 0.08f), new(-0.29f, 0.14f));
    static readonly SocketProfile Hdmi = new(0.62f, 10,
        new(-0.46f, 0.20f), new(0.46f, 0.20f), new(0.46f, -0.04f),
        new(0.30f, -0.20f), new(-0.30f, -0.20f), new(-0.46f, -0.04f));
    static readonly SocketProfile DisplayPort = new(0.66f, 10,
        new(-0.46f, 0.20f), new(0.46f, 0.20f), new(0.46f, -0.04f),
        new(0.30f, -0.20f), new(-0.46f, -0.20f));

    readonly struct WallFrame
    {
        public readonly Vector3 origin;
        public readonly Vector3 right;
        public readonly Vector3 up;
        public readonly Vector3 inward;
        public readonly float width;
        public readonly float height;

        public WallFrame(Vector3 origin, Vector3 right, Vector3 up, Vector3 inward, float width, float height)
        {
            this.origin = origin;
            this.right = right;
            this.up = up;
            this.inward = inward;
            this.width = width;
            this.height = height;
        }

        public Vector3 Point(float x, float y, float depthInward) =>
            origin + right * x + up * y + inward * depthInward;

        public Quaternion Rotation => Quaternion.LookRotation(inward, up);
    }

    struct FanSpin
    {
        public Transform transform;
        public float degreesPerSecond;
    }

    static readonly List<ComputerHardwareEnclosure> ActiveEnclosures = new();

    MeshFilter m_FloorFilter;
    GameObject m_Root;
    Mesh m_StaticMesh;
    Mesh m_FanGlowMesh;
    Mesh m_RotorMesh;
    Texture2D m_PcbTex;
    Texture2D m_BrushedTex;
    Texture2D m_BladeLightTex;
    Material[] m_StaticMaterials;
    Material m_CableMat;
    Material m_PatchMat;
    Material m_FanBladeMat;
    Material m_GpuBladeMat;
    Material m_FanGlowMat;

    Text m_CpuTempText;
    int m_LastDisplayedTempInt = int.MinValue;

    // Dynamic player-action thermal & fan telemetry.
    float m_CpuTemperatureC = 36f;
    float m_FanSpeedMultiplier = IdleFanMultiplier;
    float m_SmoothedLoad;
    float m_TransientBurst;
    float m_CurrentPhase;
    int m_CableIndex;
    bool m_HasCameraSample;
    Vector3 m_LastCameraPos;
    Quaternion m_LastCameraRot;
    int m_LastGrabbedCount;
    int m_LastTokens = int.MinValue;
    int m_LastObjectiveVersion = int.MinValue;
    string m_LastPath;
    bool m_WasTransitioning;
    DesktopGameHud m_CachedHud;
    FolderSceneNavigator m_CachedNavigator;

    FanSpin[] m_Fans;
    Vector3 m_LastScale;
    Bounds m_LastBounds;
    bool m_RebuildRequested;

    bool m_HasSavedLighting;
    Scene m_LightingScene;
    AmbientMode m_SavedAmbientMode;
    Color m_SavedAmbientSky;
    Color m_SavedAmbientEquator;
    Color m_SavedAmbientGround;
    bool m_SavedFog;
    FogMode m_SavedFogMode;
    Color m_SavedFogColor;
    float m_SavedFogDensity;
    float m_SavedReflectionIntensity;
    Light m_ModifiedLight;
    Color m_SavedLightColor;
    float m_SavedLightIntensity;

    public GameObject enclosureRoot => m_Root;
    internal static ComputerHardwareEnclosure current =>
        ActiveEnclosures.Count == 0 ? null : ActiveEnclosures[ActiveEnclosures.Count - 1];
    internal Bounds floorBounds => m_LastBounds;
    internal float fanSpeedFraction => Mathf.InverseLerp(IdleFanMultiplier, MaxFanMultiplier, m_FanSpeedMultiplier);
    public int spinningFanCount => m_Fans != null ? m_Fans.Length : 0;
    public float cpuTemperatureC => m_CpuTemperatureC;
    public float fanSpeedMultiplier => m_FanSpeedMultiplier;
    public float activityLoad => m_SmoothedLoad;
    public string displayedCpuTemperatureText => m_CpuTempText != null ? m_CpuTempText.text : string.Empty;

    /// <summary>
    /// Injects an explicit player-action workload burst (0..1) into the CPU thermal & fan simulation.
    /// </summary>
    public void RegisterPlayerAction(float intensity)
    {
        m_TransientBurst = Mathf.Clamp01(m_TransientBurst + Mathf.Clamp01(intensity));
    }

    void OnEnable()
    {
        if (!ActiveEnclosures.Contains(this))
            ActiveEnclosures.Add(this);
        m_FloorFilter = GetComponent<MeshFilter>();
        ResetTelemetryState();
        Rebuild();
        ApplyDarkLightingIfActiveScene();
    }

    void OnValidate() => m_RebuildRequested = true;

    void ResetTelemetryState()
    {
        m_CpuTemperatureC = 36f;
        m_SmoothedLoad = 0f;
        m_TransientBurst = 0f;
        m_FanSpeedMultiplier = ComputeFanMultiplier(m_CpuTemperatureC);
        m_HasCameraSample = false;
        m_LastGrabbedCount = 0;
        m_LastTokens = int.MinValue;
        m_LastObjectiveVersion = int.MinValue;
        m_LastPath = null;
        m_WasTransitioning = false;
        m_LastDisplayedTempInt = int.MinValue;
    }

    void Update()
    {
        if (m_FloorFilter == null)
            m_FloorFilter = GetComponent<MeshFilter>();
        if (m_FloorFilter == null || m_FloorFilter.sharedMesh == null)
            return;

        if (!HasValidEnclosure() || m_RebuildRequested ||
            m_LastScale != transform.lossyScale || m_LastBounds != m_FloorFilter.sharedMesh.bounds)
            Rebuild();

        if (!Application.isPlaying)
            return;

        var dt = Mathf.Min(Time.deltaTime, 0.1f);
        UpdatePlayerActivityAndThermals(dt);

        if (m_Fans != null)
        {
            for (var i = 0; i < m_Fans.Length; i++)
            {
                var fan = m_Fans[i];
                if (fan.transform != null)
                    fan.transform.Rotate(0f, 0f, fan.degreesPerSecond * m_FanSpeedMultiplier * dt, Space.Self);
            }
        }
    }

    void UpdatePlayerActivityAndThermals(float dt)
    {
        if (dt <= 0.00001f)
            return;

        var motionLoad = 0f;
        var cam = Camera.main;
        if (cam != null)
        {
            var pos = cam.transform.position;
            var rot = cam.transform.rotation;
            if (m_HasCameraSample)
            {
                var dist = Vector3.Distance(pos, m_LastCameraPos);
                var linearSpeed = dist / dt;
                var angularSpeed = Quaternion.Angle(m_LastCameraRot, rot) / dt;

                // Treat sudden teleport jumps (spawn / folder room swap) as a bounded CPU spike.
                if (dist > 3.5f)
                {
                    m_TransientBurst = Mathf.Clamp01(m_TransientBurst + 0.35f);
                }
                else
                {
                    var moveFactor = Mathf.InverseLerp(0.06f, 2.4f, linearSpeed);
                    var turnFactor = Mathf.InverseLerp(8f, 120f, angularSpeed);
                    motionLoad = Mathf.Clamp01(moveFactor * 0.72f + turnFactor * 0.34f);
                }
            }
            m_LastCameraPos = pos;
            m_LastCameraRot = rot;
            m_HasCameraSample = true;
        }

        // Holding/dragging files adds sustained CPU work; grab/drop edge injects a pulse.
        var grabbedCount = DesktopFileItem.ActiveGrabbedCount();
        if (grabbedCount != m_LastGrabbedCount)
        {
            m_TransientBurst = Mathf.Clamp01(m_TransientBurst + 0.28f);
            m_LastGrabbedCount = grabbedCount;
        }
        var grabLoad = grabbedCount > 0 ? 0.42f : 0f;

        // Detect order progress, token spend, and folder transitions.
        if (m_CachedHud == null)
            m_CachedHud = FindFirstObjectByType<DesktopGameHud>();
        if (m_CachedHud != null)
        {
            if (m_LastTokens != int.MinValue && m_CachedHud.tokens != m_LastTokens)
            {
                // The countdown spends tokens continuously. Weight the burst by budget delta, not tick count.
                var budgetDelta = Mathf.Abs(m_CachedHud.tokens - m_LastTokens) / (float)DesktopGameHud.TokenCapacity;
                RegisterPlayerAction(Mathf.Min(0.30f, budgetDelta * 10f));
            }
            if (m_LastObjectiveVersion != int.MinValue && m_CachedHud.objectiveVersion != m_LastObjectiveVersion)
                m_TransientBurst = Mathf.Clamp01(m_TransientBurst + 0.45f);
            m_LastTokens = m_CachedHud.tokens;
            m_LastObjectiveVersion = m_CachedHud.objectiveVersion;

            if (m_CachedNavigator == null)
                m_CachedNavigator = m_CachedHud.GetComponent<FolderSceneNavigator>();
        }

        if (m_CachedNavigator != null)
        {
            var curPath = m_CachedNavigator.currentPath;
            if (m_LastPath != null && curPath != m_LastPath)
                m_TransientBurst = Mathf.Clamp01(m_TransientBurst + 0.45f);
            if (m_CachedNavigator.isTransitioning && !m_WasTransitioning)
                m_TransientBurst = Mathf.Clamp01(m_TransientBurst + 0.40f);
            m_LastPath = curPath;
            m_WasTransitioning = m_CachedNavigator.isTransitioning;
        }

        m_TransientBurst *= Mathf.Exp(-dt / 0.4f);
        if (m_TransientBurst < 0.0001f)
            m_TransientBurst = 0f;

        var targetLoad = Mathf.Clamp01(motionLoad + grabLoad + m_TransientBurst);
        var loadRate = targetLoad > m_SmoothedLoad ? 3.2f : 1.15f;
        m_SmoothedLoad = Mathf.MoveTowards(m_SmoothedLoad, targetLoad, loadRate * dt);

        var thermalBreath = Mathf.Sin(Time.time * 0.9f) * 0.35f;
        var targetTemp = Mathf.Lerp(IdleCpuTempC, MaxCpuTempC, m_SmoothedLoad) + thermalBreath;
        var tempRate = targetTemp > m_CpuTemperatureC ? 16f : 7.5f;
        m_CpuTemperatureC = Mathf.MoveTowards(m_CpuTemperatureC, targetTemp, tempRate * dt);
        m_FanSpeedMultiplier = ComputeFanMultiplier(m_CpuTemperatureC);

        // Integrate speed rather than rescaling elapsed time when the load changes.
        m_CurrentPhase += dt * Mathf.Lerp(0.30f, 0.62f, m_SmoothedLoad);
        ApplyDynamicShaderState();
        RefreshCpuTemperatureDisplay();
    }

    static float ComputeFanMultiplier(float tempC)
    {
        var t = Mathf.InverseLerp(IdleCpuTempC, MaxCpuTempC, tempC);
        var curved = t * t * 0.55f + t * 0.45f;
        return Mathf.Lerp(IdleFanMultiplier, MaxFanMultiplier, curved);
    }

    void ApplyDynamicShaderState()
    {
        UpdateCableMaterial(m_CableMat, 1f);
        UpdateCableMaterial(m_PatchMat, 0.78f);

        if (m_FanGlowMat != null)
            SetFloat(m_FanGlowMat, IntensityProp, Mathf.Lerp(0.52f, 0.74f, m_SmoothedLoad));
    }

    void UpdateCableMaterial(Material mat, float phaseScale)
    {
        if (mat == null)
            return;
        SetFloat(mat, UseExternalPhaseProp, 1f);
        SetFloat(mat, CurrentPhaseProp, m_CurrentPhase * phaseScale);
        SetFloat(mat, ActivityProp, m_SmoothedLoad);
    }

    void RefreshCpuTemperatureDisplay()
    {
        var tempInt = Mathf.RoundToInt(m_CpuTemperatureC);
        if (m_CpuTempText == null || tempInt == m_LastDisplayedTempInt)
            return;
        m_LastDisplayedTempInt = tempInt;
        m_CpuTempText.text = tempInt + "°C";
    }

    void LateUpdate()
    {
        ApplyDarkLightingIfActiveScene();
    }

    void OnDisable()
    {
        ActiveEnclosures.Remove(this);
        RestoreLighting();
        Release();
    }

    void OnDestroy()
    {
        ActiveEnclosures.Remove(this);
        RestoreLighting();
        Release();
    }

    bool HasValidEnclosure()
    {
        if (m_Root == null || m_StaticMesh == null || m_Fans == null)
            return false;
        for (var i = 0; i < m_Fans.Length; i++)
            if (m_Fans[i].transform == null)
                return false;
        return true;
    }

    void ApplyDarkLightingIfActiveScene()
    {
        var active = SceneManager.GetActiveScene();
        if (!active.IsValid() || gameObject.scene != active)
            return;
        if (m_HasSavedLighting && m_LightingScene == active)
            return;

        RestoreLighting();

        m_LightingScene = active;
        m_SavedAmbientMode = RenderSettings.ambientMode;
        m_SavedAmbientSky = RenderSettings.ambientSkyColor;
        m_SavedAmbientEquator = RenderSettings.ambientEquatorColor;
        m_SavedAmbientGround = RenderSettings.ambientGroundColor;
        m_SavedFog = RenderSettings.fog;
        m_SavedFogMode = RenderSettings.fogMode;
        m_SavedFogColor = RenderSettings.fogColor;
        m_SavedFogDensity = RenderSettings.fogDensity;
        m_SavedReflectionIntensity = RenderSettings.reflectionIntensity;

        // Soft case light and floor bounce reach the upright icons even when they face away from the key.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.32f, 0.36f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.34f, 0.37f, 0.405f);
        RenderSettings.ambientGroundColor = new Color(0.20f, 0.22f, 0.26f);
        RenderSettings.reflectionIntensity = 0.09f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.025f, 0.05f, 0.075f);
        RenderSettings.fogDensity = 0.014f;

        m_ModifiedLight = FindMainDirectionalLight(active);
        if (m_ModifiedLight != null)
        {
            m_SavedLightColor = m_ModifiedLight.color;
            m_SavedLightIntensity = m_ModifiedLight.intensity;
            m_ModifiedLight.color = new Color(0.72f, 0.86f, 1f);
            m_ModifiedLight.intensity = 0.30f;
        }

        m_HasSavedLighting = true;
    }

    void RestoreLighting()
    {
        if (!m_HasSavedLighting)
            return;
        m_HasSavedLighting = false;

        if (m_ModifiedLight != null)
        {
            m_ModifiedLight.color = m_SavedLightColor;
            m_ModifiedLight.intensity = m_SavedLightIntensity;
            m_ModifiedLight = null;
        }

        if (m_LightingScene.IsValid() && SceneManager.GetActiveScene() == m_LightingScene &&
            !HasOtherActiveEnclosureInScene(m_LightingScene))
        {
            RenderSettings.ambientMode = m_SavedAmbientMode;
            RenderSettings.ambientSkyColor = m_SavedAmbientSky;
            RenderSettings.ambientEquatorColor = m_SavedAmbientEquator;
            RenderSettings.ambientGroundColor = m_SavedAmbientGround;
            RenderSettings.fog = m_SavedFog;
            RenderSettings.fogMode = m_SavedFogMode;
            RenderSettings.fogColor = m_SavedFogColor;
            RenderSettings.fogDensity = m_SavedFogDensity;
            RenderSettings.reflectionIntensity = m_SavedReflectionIntensity;
        }
    }

    bool HasOtherActiveEnclosureInScene(Scene scene)
    {
        for (var i = 0; i < ActiveEnclosures.Count; i++)
        {
            var other = ActiveEnclosures[i];
            if (other != null && other != this && other.isActiveAndEnabled && other.gameObject.scene == scene)
                return true;
        }
        return false;
    }

    static Light FindMainDirectionalLight(Scene scene)
    {
        Light fallback = null;
        foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional)
                continue;
            if (light.gameObject.scene == scene)
                return light;
            if (fallback == null)
                fallback = light;
        }
        return fallback;
    }

    void Rebuild()
    {
        Release();
        if (m_FloorFilter == null)
            m_FloorFilter = GetComponent<MeshFilter>();
        if (m_FloorFilter == null || m_FloorFilter.sharedMesh == null)
            return;

        if (!CreateMaterialsAndTextures())
            return;

        m_LastScale = transform.lossyScale;
        m_LastBounds = m_FloorFilter.sharedMesh.bounds;
        var sx = Mathf.Max(Mathf.Abs(m_LastScale.x), 0.0001f);
        var sy = Mathf.Max(Mathf.Abs(m_LastScale.y), 0.0001f);
        var sz = Mathf.Max(Mathf.Abs(m_LastScale.z), 0.0001f);

        var floorW = m_LastBounds.size.x * sx;
        var floorD = m_LastBounds.size.z * sz;
        var innerW = floorW + WallClearance * 2f;
        var innerD = floorD + WallClearance * 2f;
        var halfW = innerW * 0.5f;
        var halfD = innerD * 0.5f;
        var height = Mathf.Clamp(Mathf.Max(floorW, floorD) * 0.65f, 8.6f, 11.4f);

        // Clean any leftover enclosure child from a prior domain reload.
        var existing = transform.Find(EnclosureRootName);
        if (existing != null)
            Dispose(existing.gameObject);

        m_Root = new GameObject(EnclosureRootName)
        {
            hideFlags = HideFlags.DontSave,
            layer = gameObject.layer
        };
        m_Root.transform.SetParent(transform, false);
        m_Root.transform.localPosition = new Vector3(m_LastBounds.center.x, m_LastBounds.max.y, m_LastBounds.center.z);
        m_Root.transform.localRotation = Quaternion.identity;
        // Counter-scale parent floor transform so all hardware dimensions are true 1:1 world meters.
        m_Root.transform.localScale = new Vector3(1f / sx, 1f / sy, 1f / sz);

        m_RotorMesh = ComputerHardwareGeometry.BuildFanRotorMesh(9, 1f, 0.25f, 0.20f);

        var staticBuilder = new ComputerHardwareGeometry.MeshBuilder(StaticSubmeshCount);
        var fanGlowBuilder = new ComputerHardwareGeometry.MeshBuilder(1);
        var fans = new List<FanSpin>(12);
        m_CableIndex = 0;

        var north = new WallFrame(new Vector3(0f, 0f, halfD), Vector3.right, Vector3.up, Vector3.back, innerW, height);
        var east = new WallFrame(new Vector3(halfW, 0f, 0f), Vector3.back, Vector3.up, Vector3.left, innerD, height);
        var south = new WallFrame(new Vector3(0f, 0f, -halfD), Vector3.left, Vector3.up, Vector3.forward, innerW, height);
        var west = new WallFrame(new Vector3(-halfW, 0f, 0f), Vector3.forward, Vector3.up, Vector3.right, innerD, height);

        BuildShellAndColumns(staticBuilder, halfW, halfD, height);
        BuildNorthMotherboardWall(staticBuilder, north);
        var gpuOutput = BuildSouthGpuWall(staticBuilder, fanGlowBuilder, fans, south);
        BuildEastFansAndCablesWall(staticBuilder, fanGlowBuilder, fans, east);
        BuildWestServerOrdersWall(staticBuilder, west, gpuOutput);
        BuildCeilingRadiatorAndCables(staticBuilder, fanGlowBuilder, fans, innerW, innerD, height);

        m_StaticMesh = staticBuilder.ToMesh("PC Interior Static Hardware");
        m_FanGlowMesh = fanGlowBuilder.ToMesh("PC Interior Fan LED Halos");
        m_Fans = fans.ToArray();

        CreateMeshChild("Static Hardware Chassis", m_StaticMesh, m_StaticMaterials);
        CreateMeshChild("Fan Optical LED Halos", m_FanGlowMesh, new[] { m_FanGlowMat });

        m_LastDisplayedTempInt = int.MinValue;
        ApplyDynamicShaderState();
        RefreshCpuTemperatureDisplay();

        m_RebuildRequested = false;
    }

    void CreateMeshChild(string name, Mesh mesh, Material[] materials)
    {
        var child = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer))
        {
            hideFlags = HideFlags.DontSave,
            layer = gameObject.layer
        };
        child.transform.SetParent(m_Root.transform, false);
        child.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    bool CreateMaterialsAndTextures()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (lit == null || unlit == null)
        {
            Debug.LogError("ComputerHardwareEnclosure requires URP Lit and Unlit shaders.", this);
            enabled = false;
            return false;
        }

        var currentShader = Resources.Load<Shader>("Shaders/DesktopHardwareCurrent");
        var inlayShader = Resources.Load<Shader>("Shaders/DesktopHardwareInlay");
        var fanGlowShader = Resources.Load<Shader>("Shaders/DesktopHardwareFanGlow");
        var serverLedsShader = Resources.Load<Shader>("Shaders/DesktopHardwareServerLeds");
        if (currentShader == null || inlayShader == null || fanGlowShader == null || serverLedsShader == null)
        {
            Debug.LogError("ComputerHardwareEnclosure requires the current, inlay, fan glow and server LED shaders in Resources/Shaders.", this);
            enabled = false;
            return false;
        }

        m_PcbTex = ComputerHardwareGeometry.CreatePcbTexture(512);
        m_BrushedTex = ComputerHardwareGeometry.CreateBrushedMetalTexture(256);
        m_BladeLightTex = ComputerHardwareGeometry.CreateBladeLightTexture();

        var matPcb = LitMaterial(lit, "Hardware Matte Black PCB", Color.white, 0.20f, 0.26f, m_PcbTex);
        matPcb.SetTexture("_EmissionMap", m_PcbTex);
        EnableEmission(matPcb, new Color(0.15f, 0.21f, 0.27f));

        var matChassisDark = LitMaterial(lit, "Hardware Matte Black Chassis", new Color(0.13f, 0.16f, 0.19f), 0.36f, 0.34f, m_BrushedTex);
        EnableEmission(matChassisDark, new Color(0.0035f, 0.0055f, 0.0085f));

        var matHeatsinkBlack = LitMaterial(lit, "Hardware Anodized Black Heatsink", new Color(0.235f, 0.26f, 0.31f), 0.58f, 0.46f, m_BrushedTex);
        EnableEmission(matHeatsinkBlack, new Color(0.009f, 0.013f, 0.020f));

        var matMetalGunmetal = LitMaterial(lit, "Hardware Machined Gunmetal", new Color(0.48f, 0.52f, 0.58f), 0.72f, 0.56f, m_BrushedTex);
        EnableEmission(matMetalGunmetal, new Color(0.029f, 0.040f, 0.058f));

        var matAccentDim = UnlitMaterial(unlit, "Hardware Dim Accent Line", new Color(0.08f, 0.28f, 0.44f));
        var matAccentSubtle = UnlitMaterial(unlit, "Hardware Ice Blue Bezel", new Color(0.62f, 0.83f, 1f));
        var matInlay = new Material(inlayShader) { name = "Hardware RGB Inlays", hideFlags = HideFlags.HideAndDontSave };

        // Dark matte-black braided cables: zero constant base glow; only travelling electricity is luminous.
        m_CableMat = new Material(currentShader) { name = "Hardware Dark Power Cable", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_CableMat, "_BaseColor", new Color(0.115f, 0.14f, 0.18f, 1f));
        SetColor(m_CableMat, "_RimColor", new Color(0.20f, 0.27f, 0.36f, 1f));
        SetColor(m_CableMat, "_PulseColor", new Color(0.14f, 0.76f, 1f, 1f));
        SetColor(m_CableMat, "_SparkColor", new Color(0.84f, 0.98f, 1f, 1f));
        SetFloat(m_CableMat, "_GlowIntensity", 1.15f);
        SetFloat(m_CableMat, "_Speed", 0.78f);
        SetFloat(m_CableMat, "_DashScale", 18.0f);

        m_PatchMat = new Material(currentShader) { name = "Hardware Dark Patch & AIO Sleeve", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_PatchMat, "_BaseColor", new Color(0.135f, 0.16f, 0.20f, 1f));
        SetColor(m_PatchMat, "_RimColor", new Color(0.23f, 0.31f, 0.40f, 1f));
        SetColor(m_PatchMat, "_PulseColor", new Color(0.14f, 0.72f, 0.96f, 1f));
        SetColor(m_PatchMat, "_SparkColor", new Color(0.78f, 0.96f, 1f, 1f));
        SetFloat(m_PatchMat, "_GlowIntensity", 0.88f);
        SetFloat(m_PatchMat, "_Speed", 0.62f);
        SetFloat(m_PatchMat, "_DashScale", 22.0f);

        var matServerLeds = new Material(serverLedsShader) { name = "Hardware Server LED Matrix", hideFlags = HideFlags.HideAndDontSave };
        SetColor(matServerLeds, "_PanelColor", new Color(0.07f, 0.09f, 0.12f, 1f));
        SetFloat(matServerLeds, "_Columns", 12f);
        SetFloat(matServerLeds, "_Rows", 4f);
        SetFloat(matServerLeds, "_Intensity", 0.96f);

        m_StaticMaterials = new[]
        {
            matPcb, matChassisDark, matHeatsinkBlack, matMetalGunmetal,
            matAccentDim, matAccentSubtle, m_CableMat, m_PatchMat,
            matInlay, matServerLeds
        };

        m_GpuBladeMat = LitMaterial(lit, "Hardware Satin GPU Blades", new Color(0.32f, 0.35f, 0.41f), 0.28f, 0.53f, m_BrushedTex);
        m_FanBladeMat = LitMaterial(lit, "Hardware Edge Lit Blades", new Color(0.15f, 0.20f, 0.28f), 0.28f, 0.44f, m_BrushedTex);
        m_FanBladeMat.SetTexture("_EmissionMap", m_BladeLightTex);
        EnableEmission(m_FanBladeMat, Color.white);

        m_FanGlowMat = new Material(fanGlowShader) { name = "Hardware Fan Perimeter Ring", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_FanGlowMat, "_GlowColor", new Color(0.14f, 0.58f, 0.94f, 1f));
        SetColor(m_FanGlowMat, "_HotspotColor", new Color(0.56f, 0.86f, 1f, 1f));
        SetFloat(m_FanGlowMat, "_DiodeCount", 8f);
        SetFloat(m_FanGlowMat, "_RingRadius", 0.93f);

        return true;
    }

    static Material LitMaterial(Shader lit, string name, Color color, float metallic, float smoothness, Texture2D map)
    {
        var mat = new Material(lit) { name = name, hideFlags = HideFlags.HideAndDontSave };
        mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Metallic"))
            mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness"))
            mat.SetFloat("_Smoothness", smoothness);
        if (map != null && mat.HasProperty("_BaseMap"))
            mat.SetTexture("_BaseMap", map);
        return mat;
    }

    static Material UnlitMaterial(Shader unlit, string name, Color color)
    {
        var mat = new Material(unlit) { name = name, hideFlags = HideFlags.HideAndDontSave };
        mat.SetColor("_BaseColor", color);
        return mat;
    }

    static void EnableEmission(Material mat, Color emission)
    {
        if (!mat.HasProperty("_EmissionColor"))
            return;
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", emission);
    }

    static void SetColor(Material mat, string property, Color value)
    {
        if (mat.HasProperty(property))
            mat.SetColor(property, value);
    }

    static void SetFloat(Material mat, string property, float value)
    {
        if (mat.HasProperty(property))
            mat.SetFloat(property, value);
    }

    static void SetFloat(Material mat, int propertyId, float value)
    {
        if (mat.HasProperty(propertyId))
            mat.SetFloat(propertyId, value);
    }

    /// <summary>
    /// Seals all 4 sides, sub-floor chassis abyss, and 4 beveled matte-black PC case corner columns
    /// so the skybox is never visible from any viewing angle.
    /// </summary>
    void BuildShellAndColumns(ComputerHardwareGeometry.MeshBuilder b, float halfW, float halfD, float height)
    {
        var totalH = height + SubFloorDepth;
        var midY = (height - SubFloorDepth) * 0.5f;
        var w = halfW * 2f;
        var d = halfD * 2f;

        // North wall is the ATX Motherboard PCB; East/South/West/Ceiling are deep matte-black steel chassis.
        b.AddQuad(SubPcb, new Vector3(0f, midY, halfD), Vector3.right, Vector3.up, w, totalH, Vector3.back, w * 0.24f, totalH * 0.24f);
        b.AddQuad(SubChassisDark, new Vector3(halfW, midY, 0f), Vector3.back, Vector3.up, d, totalH, Vector3.left, d * 0.25f, totalH * 0.25f);
        b.AddQuad(SubChassisDark, new Vector3(0f, midY, -halfD), Vector3.left, Vector3.up, w, totalH, Vector3.forward, w * 0.25f, totalH * 0.25f);
        b.AddQuad(SubChassisDark, new Vector3(-halfW, midY, 0f), Vector3.forward, Vector3.up, d, totalH, Vector3.right, d * 0.25f, totalH * 0.25f);

        // Ceiling backplane + deep sub-floor matte-black PCB abyss plate.
        b.AddQuad(SubChassisDark, new Vector3(0f, height, 0f), Vector3.right, Vector3.forward, w, d, Vector3.down, w * 0.22f, d * 0.22f);
        b.AddQuad(SubPcb, new Vector3(0f, -SubFloorDepth, 0f), Vector3.right, Vector3.back, w, d, Vector3.up, w * 0.24f, d * 0.24f);

        // Sub-floor dark power cables carrying occasional luminous electric surges under the floating floor.
        for (var i = -1; i <= 1; i += 2)
        {
            var path = new List<Vector3>
            {
                new Vector3(i * halfW * 0.55f, -SubFloorDepth + 0.16f, -halfD + 0.3f),
                new Vector3(i * halfW * 0.55f, -SubFloorDepth + 0.16f, halfD - 0.3f)
            };
            b.AddTube(SubCurrentCable, path, 0.10f, 8, CableTag(true, 0.75f));
        }

        // 4 monumental beveled matte-black steel case corner columns.
        var colSize = 0.88f;
        var corners = new[]
        {
            new Vector2(-halfW, -halfD), new Vector2(halfW, -halfD),
            new Vector2(halfW, halfD), new Vector2(-halfW, halfD)
        };
        foreach (var corner in corners)
        {
            var insetX = -Mathf.Sign(corner.x) * (colSize * 0.38f);
            var insetZ = -Mathf.Sign(corner.y) * (colSize * 0.38f);
            var pos = new Vector3(corner.x + insetX, midY, corner.y + insetZ);
            b.AddBox(SubChassisDark, pos, new Vector3(colSize, totalH, colSize), Quaternion.identity, 0.35f);

            var inward = new Vector3(-Mathf.Sign(corner.x), 0f, -Mathf.Sign(corner.y)).normalized;
            var rot = Quaternion.LookRotation(inward, Vector3.up);
            b.AddBox(SubHeatsinkBlack, pos + inward * (colSize * 0.72f), new Vector3(0.42f, totalH, 0.10f), rot, 0.5f);
            var accentPos = new Vector3(pos.x, height * 0.5f, pos.z) + inward * (colSize * 0.78f);
            b.AddBox(SubAccentDim, accentPos, new Vector3(0.035f, height - 1.2f, 0.03f), rot, 0.5f);
        }

        // Perimeter matte-black chassis floor skirt.
        b.AddBox(SubChassisDark, new Vector3(0f, -0.35f, halfD - 0.12f), new Vector3(w, 0.7f, 0.24f), Quaternion.identity, 0.4f);
        b.AddBox(SubChassisDark, new Vector3(0f, -0.35f, -halfD + 0.12f), new Vector3(w, 0.7f, 0.24f), Quaternion.identity, 0.4f);
        b.AddBox(SubChassisDark, new Vector3(halfW - 0.12f, -0.35f, 0f), new Vector3(0.24f, 0.7f, d), Quaternion.identity, 0.4f);
        b.AddBox(SubChassisDark, new Vector3(-halfW + 0.12f, -0.35f, 0f), new Vector3(0.24f, 0.7f, d), Quaternion.identity, 0.4f);
    }

    void BuildNorthMotherboardWall(ComputerHardwareGeometry.MeshBuilder b, WallFrame w)
    {
        var s = Mathf.Min(w.width / 15.7f, w.height / 9.75f);
        var rot = w.Rotation;

        // Recessed outer motherboard mounting standoff border frame.
        b.AddBox(SubChassisDark, w.Point(0f, w.height - 0.30f, 0.14f), new Vector3(w.width - 1.2f, 0.44f, 0.28f), rot, 0.4f);
        b.AddBox(SubChassisDark, w.Point(0f, 0.24f, 0.14f), new Vector3(w.width - 1.2f, 0.44f, 0.28f), rot, 0.4f);

        // I/O armor and illuminated diagonal cutouts.
        var ioX = -4.95f * s;
        var ioY = 6.95f * s;
        b.AddBox(SubChassisDark, w.Point(ioX, ioY, 0.24f), new Vector3(2.25f * s, 3.85f * s, 0.48f), rot, 0.4f);
        b.AddBox(SubHeatsinkBlack, w.Point(ioX + 0.18f * s, ioY + 0.08f * s, 0.49f),
            new Vector3(1.88f * s, 3.25f * s, 0.08f), rot, 0.6f);
        b.AddRogInlay(SubInlay, w.Point(ioX + 0.12f * s, ioY + 0.52f * s, 0.54f),
            w.right, w.up, w.inward, 1.48f * s, Cyan, Violet);
        var diagRot = rot * Quaternion.Euler(0f, 0f, 24f);
        for (var rib = 0; rib < 4; rib++)
        {
            b.AddBox(SubChassisDark, w.Point(ioX + 0.15f * s, (5.77f + rib * 0.20f) * s, 0.54f),
                new Vector3(1.55f * s, 0.10f * s, 0.04f), diagRot, 0.8f);
        }
        b.AddLightStrip(SubInlay, w.Point(-5.60f * s, 6.78f * s, 0.57f), w.Point(-4.10f * s, 6.11f * s, 0.57f),
            w.inward, 0.065f * s, Cyan, Violet);
        b.AddLightStrip(SubInlay, w.Point(-5.60f * s, 6.51f * s, 0.57f), w.Point(-4.50f * s, 6.02f * s, 0.57f),
            w.inward, 0.035f * s, Blue, Pink);

        // TOP & LEFT VRM HEATSINKS: Heavy matte-black anodized aluminum fin blocks (Photo 1!).
        b.AddBox(SubHeatsinkBlack, w.Point(-0.55f * s, 8.28f * s, 0.24f), new Vector3(5.35f * s, 1.18f * s, 0.46f), rot, 0.5f);
        for (var fin = 0; fin < 12; fin++)
        {
            var fx = (-2.95f + fin * 0.44f) * s;
            b.AddBox(SubChassisDark, w.Point(fx, 8.28f * s, 0.49f),
                new Vector3(0.14f * s, 1.12f * s, 0.06f), rot * Quaternion.Euler(0f, 0f, -24f), 0.7f);
        }
        b.AddBox(SubHeatsinkBlack, w.Point(-3.32f * s, 5.95f * s, 0.24f), new Vector3(1.04f * s, 3.15f * s, 0.46f), rot, 0.5f);
        for (var fin = 0; fin < 8; fin++)
        {
            var fy = (4.65f + fin * 0.37f) * s;
            b.AddBox(SubChassisDark, w.Point(-3.32f * s, fy, 0.49f),
                new Vector3(0.98f * s, 0.12f * s, 0.06f), rot * Quaternion.Euler(0f, 0f, -24f), 0.7f);
        }
        // Dark heatpipe joining the left and top VRM heatsink blocks.
        var vrmPipe = ComputerHardwareGeometry.BuildFilletedPath(new[]
        {
            w.Point(-3.32f * s, 4.35f * s, 0.34f),
            w.Point(-3.32f * s, 7.68f * s, 0.34f),
            w.Point(-2.35f * s, 8.28f * s, 0.34f)
        }, 0.28f * s, 5);
        b.AddTube(SubMetalGunmetal, vrmPipe, 0.09f * s, 10, new Color32(255, 255, 255, 255));

        // Vertical row of solid-state VRM power chokes & dark capacitors flanking the CPU socket.
        for (var i = 0; i < 8; i++)
        {
            var cy = (4.42f + i * 0.42f) * s;
            b.AddBox(SubChassisDark, w.Point(-2.44f * s, cy, 0.18f), new Vector3(0.32f * s, 0.32f * s, 0.32f), rot, 0.8f);
            b.AddBox(SubMetalGunmetal, w.Point(-2.44f * s, cy, 0.35f), new Vector3(0.22f * s, 0.22f * s, 0.03f), rot, 0.8f);
            var capPos = w.Point(-1.98f * s, cy, 0.04f);
            b.AddCylinder(SubChassisDark, capPos, w.inward, 0.11f * s, 0.22f, 10, false, false);
            b.AddCylinder(SubMetalGunmetal, capPos + w.inward * 0.22f, w.inward, 0.105f * s, 0.05f, 10, false, true);
        }

        // The chip, socket and retention arm are static. Only the LCD changes with load.
        var cpuX = 0.05f * s;
        var cpuY = 5.72f * s;
        var socketSize = 3.50f * s;
        var outerR = 1.46f * s;
        var innerR = 1.22f * s;

        // Matte-black socket backplate + subtle machined gunmetal retention frame.
        b.AddBox(SubChassisDark, w.Point(cpuX, cpuY, 0.09f), new Vector3(socketSize, socketSize, 0.16f), rot, 0.5f);
        b.AddBox(SubMetalGunmetal, w.Point(cpuX, cpuY + socketSize * 0.47f, 0.19f), new Vector3(socketSize * 0.92f, 0.11f * s, 0.06f), rot, 0.7f);
        b.AddBox(SubMetalGunmetal, w.Point(cpuX, cpuY - socketSize * 0.47f, 0.19f), new Vector3(socketSize * 0.92f, 0.11f * s, 0.06f), rot, 0.7f);
        b.AddBox(SubMetalGunmetal, w.Point(cpuX - socketSize * 0.47f, cpuY, 0.19f), new Vector3(0.11f * s, socketSize * 0.92f, 0.06f), rot, 0.7f);
        b.AddBox(SubMetalGunmetal, w.Point(cpuX + socketSize * 0.47f, cpuY, 0.19f), new Vector3(0.11f * s, socketSize * 0.92f, 0.06f), rot, 0.7f);

        b.AddBox(SubPcb, w.Point(cpuX, cpuY, 0.19f), new Vector3(3.12f * s, 3.12f * s, 0.06f), rot);
        b.AddBox(SubMetalGunmetal, w.Point(cpuX, cpuY, 0.24f), new Vector3(2.94f * s, 2.94f * s, 0.05f), rot);
        var latch = ComputerHardwareGeometry.BuildFilletedPath(new[]
        {
            w.Point(cpuX + 1.30f * s, cpuY + 1.56f * s, 0.28f),
            w.Point(cpuX + 1.60f * s, cpuY + 1.56f * s, 0.28f),
            w.Point(cpuX + 1.60f * s, cpuY - 1.52f * s, 0.28f),
            w.Point(cpuX + 1.93f * s, cpuY - 1.52f * s, 0.31f)
        }, 0.10f * s);
        b.AddTube(SubMetalGunmetal, latch, 0.046f * s, 8, Color.white);

        // 4 corner AIO mounting bracket arms & hex thumbscrews.
        for (var sx = -1; sx <= 1; sx += 2)
        for (var sy = -1; sy <= 1; sy += 2)
        {
            var armX = cpuX + sx * 1.42f * s;
            var armY = cpuY + sy * 1.42f * s;
            b.AddCylinder(SubMetalGunmetal, w.Point(armX, armY, 0.20f), w.inward, 0.11f * s, 0.14f, 6, false, true);
        }

        b.AddCylinder(SubChassisDark, w.Point(cpuX, cpuY, 0.20f), w.inward, outerR, 0.36f, 32, false, true);
        b.AddCircularFrame(SubHeatsinkBlack, w.Point(cpuX, cpuY, 0.56f), w.right, w.up, w.inward,
            outerR, innerR, 0.10f, 32);
        b.AddCircularFrame(SubMetalGunmetal, w.Point(cpuX, cpuY, 0.60f), w.right, w.up, w.inward,
            outerR - 0.04f * s, outerR - 0.11f * s, 0.04f, 32);
        b.AddCircularFrame(SubAccentSubtle, w.Point(cpuX, cpuY, 0.61f), w.right, w.up, w.inward,
            innerR + 0.075f * s, innerR + 0.018f * s, 0.024f, 64);
        b.AddCircularFrame(SubInlay, w.Point(cpuX, cpuY, 0.626f), w.right, w.up, w.inward,
            innerR + 0.22f * s, innerR - 0.13f * s, 0.002f, 64, new Color32(52, 96, 255, 115));

        BuildCpuTemperatureDisplay(w, w.Point(cpuX, cpuY, 0.615f), innerR * 1.92f);

        // Two curving dark matte-black braided AIO liquid-cooling tubes sweeping up to the roof radiator (Photo 2!).
        for (var tube = 0; tube < 2; tube++)
        {
            var yOff = (tube == 0 ? 0.30f : -0.26f) * s;
            var start = w.Point(cpuX + outerR * 0.94f, cpuY + yOff, 0.44f);
            var c1 = w.Point(cpuX + (2.35f + tube * 0.28f) * s, cpuY + yOff + 0.25f * s, 0.84f);
            var c2 = w.Point(cpuX + (1.85f + tube * 0.42f) * s, w.height - 1.55f * s, 0.82f);
            var end = w.Point(cpuX + (1.25f + tube * 0.55f) * s, w.height - 0.24f, 0.44f);
            var aioPath = ComputerHardwareGeometry.BuildBezierPath(start, c1, c2, end, 18);
            b.AddTube(SubCurrentPatch, aioPath, 0.115f * s, 10, CableTag(tube == 0, 0.72f));
            b.AddCylinder(SubMetalGunmetal, start - w.right * (0.04f * s), w.right, 0.145f * s, 0.18f * s, 10, true, true);
        }

        for (var slot = 0; slot < 4; slot++)
            AddRamModule(b, w, slot, s);

        // FAR-RIGHT EDGE: 24-Pin ATX Main Power Header + Dark Braided Power Loom (luminous electricity only!).
        var atxX = 5.65f * s;
        var atxY = 5.85f * s;
        b.AddBox(SubChassisDark, w.Point(atxX, atxY, 0.24f), new Vector3(0.68f * s, 2.35f * s, 0.42f), rot, 0.6f);
        b.AddBox(SubMetalGunmetal, w.Point(atxX, atxY, 0.46f), new Vector3(0.56f * s, 2.20f * s, 0.04f), rot, 0.8f);
        for (var pin = 0; pin < 24; pin++)
        {
            var px = atxX + ((pin % 2) - 0.5f) * 0.23f * s;
            var py = atxY + ((pin / 2) - 5.5f) * 0.18f * s;
            b.AddQuad(SubChassisDark, w.Point(px, py, 0.485f), w.right, w.up, 0.17f * s, 0.14f * s, w.inward);
        }
        for (var wire = 0; wire < 4; wire++)
        {
            var wy = atxY + (-0.75f + wire * 0.50f) * s;
            var p0 = w.Point(atxX + 0.10f * s, wy, 0.44f);
            var p1 = w.Point(atxX + 0.68f * s, wy, 0.78f);
            var p2 = w.Point(w.width * 0.5f - 0.85f, wy, 0.72f);
            var p3 = w.Point(w.width * 0.5f - 0.42f, wy, 0.36f);
            b.AddTube(SubCurrentCable, ComputerHardwareGeometry.BuildBezierPath(p0, p1, p2, p3, 12),
                0.088f * s, 9, CableTag(true, 0.95f));
        }

        // Upper-left 8-Pin EPS CPU Power Cable running cleanly from top-left header into the ceiling.
        for (var eps = 0; eps < 2; eps++)
        {
            var ex = (-2.65f + eps * 0.34f) * s;
            b.AddBox(SubChassisDark, w.Point(ex, 9.02f * s, 0.22f), new Vector3(0.28f * s, 0.34f * s, 0.36f), rot, 0.8f);
            AddBentConduit(b, new[]
            {
                w.Point(ex, 9.10f * s, 0.36f),
                w.Point(ex, w.height - 0.20f, 0.42f)
            }, 0.082f * s, 0.18f, CableTag(false, 0.90f));
        }

        // LOWER-LEFT: 3 Horizontal Reinforced Matte-Black PCIe x16 Slots (Photo 1!).
        var pcieYs = new[] { 3.45f * s, 2.30f * s, 1.18f * s };
        for (var p = 0; p < pcieYs.Length; p++)
        {
            var py = pcieYs[p];
            var slotW = p == 0 ? 5.10f * s : 4.65f * s;
            var slotX = -2.45f * s;
            b.AddBox(SubMetalGunmetal, w.Point(slotX, py, 0.16f), new Vector3(slotW, 0.38f * s, 0.26f), rot, 0.6f);
            b.AddBox(SubChassisDark, w.Point(slotX, py, 0.26f), new Vector3(slotW - 0.22f * s, 0.18f * s, 0.12f), rot, 0.7f);
            for (var contact = 0; contact < 32; contact++)
            {
                var px = slotX + (contact / 31f - 0.5f) * (slotW - 0.50f * s);
                b.AddQuad(SubMetalGunmetal, w.Point(px, py - 0.035f * s, 0.325f), w.right, w.up,
                    0.055f * s, (contact == 6 ? 0.16f : 0.062f) * s, w.inward);
            }
            // Right-end PCIe slot retention latch tab.
            b.AddBox(SubHeatsinkBlack, w.Point(slotX + slotW * 0.5f + 0.18f * s, py, 0.20f),
                new Vector3(0.30f * s, 0.44f * s, 0.26f), rot, 0.8f);
        }

        // CMOS Coin Battery Disc + Lower-Left Audio EMI Shield & Capacitor Cluster (Photo 1 authentic details!).
        b.AddCylinder(SubChassisDark, w.Point(-3.85f * s, 1.74f * s, 0.06f), w.inward, 0.34f * s, 0.12f, 18, false, true);
        b.AddCylinder(SubMetalGunmetal, w.Point(-3.85f * s, 1.74f * s, 0.18f), w.inward, 0.27f * s, 0.05f, 18, false, true);
        b.AddBox(SubHeatsinkBlack, w.Point(-5.65f * s, 2.55f * s, 0.18f), new Vector3(0.95f * s, 1.05f * s, 0.30f), rot, 0.6f);
        for (var row = 0; row < 4; row++)
        for (var col = 0; col < 2; col++)
        {
            var ax = (-5.88f + col * 0.34f) * s;
            var ay = (0.95f + row * 0.32f) * s;
            b.AddCylinder(SubChassisDark, w.Point(ax, ay, 0.04f), w.inward, 0.10f * s, 0.18f, 10, false, false);
            b.AddCylinder(SubMetalGunmetal, w.Point(ax, ay, 0.22f), w.inward, 0.095f * s, 0.04f, 10, false, true);
        }

        // LOWER-RIGHT: Sculpted Matte-Black Diagonal M.2 & Chipset Armor Plates (Photo 1!).
        b.AddBox(SubChassisDark, w.Point(2.95f * s, 2.55f * s, 0.18f), new Vector3(4.55f * s, 2.85f * s, 0.30f), rot, 0.4f);
        b.AddBox(SubHeatsinkBlack, w.Point(2.95f * s, 2.55f * s, 0.34f), new Vector3(4.25f * s, 2.50f * s, 0.12f), rot, 0.5f);
        // Diagonal recessed machined channels across the chipset armor plate.
        for (var groove = -3; groove <= 3; groove++)
        {
            b.AddBox(SubChassisDark, w.Point(2.95f * s + groove * 0.42f * s, 2.55f * s, 0.41f),
                new Vector3(0.10f * s, 2.25f * s, 0.04f), rot * Quaternion.Euler(0f, 0f, -38f), 0.7f);
        }
        // Raised chipset shield and parallel light pipes.
        b.AddBox(SubHeatsinkBlack, w.Point(3.58f * s, 2.53f * s, 0.455f),
            new Vector3(2.22f * s, 1.64f * s, 0.06f), rot * Quaternion.Euler(0f, 0f, 31f));
        b.AddRogInlay(SubInlay, w.Point(3.58f * s, 2.53f * s, 0.495f), w.right, w.up, w.inward,
            1.54f * s, Violet, Pink);
        for (var line = 0; line < 3; line++)
        {
            var x = (1.12f + line * 0.20f) * s;
            b.AddLightStrip(SubInlay, w.Point(x, 3.28f * s, 0.45f), w.Point(x + 1.24f * s, 1.69f * s, 0.45f),
                w.inward, 0.045f * s, Blue, Pink);
        }
        b.AddBox(SubHeatsinkBlack, w.Point(2.55f * s, 0.96f * s, 0.26f), new Vector3(5.05f * s, 0.56f * s, 0.26f), rot, 0.6f);
        for (var side = -1; side <= 1; side += 2)
        {
            b.AddCylinder(SubMetalGunmetal, w.Point((2.55f + side * 2.22f) * s, 0.96f * s, 0.39f),
                w.inward, 0.085f * s, 0.025f, 6);
            for (var row = 0; row < 3; row++)
            {
                var mounting = w.Point(side * 6.43f * s, (0.95f + row * 3.79f) * s, 0.04f);
                b.AddCylinder(SubMetalGunmetal, mounting, w.inward, 0.13f * s, 0.06f, 12);
                b.AddCylinder(SubChassisDark, mounting + w.inward * 0.06f, w.inward, 0.075f * s, 0.024f, 6);
            }
        }

        // Lower-right dark SATA/Front-Panel cable loom curving from the bottom-right motherboard edge.
        for (var c = 0; c < 2; c++)
        {
            var cy = (1.65f + c * 0.44f) * s;
            AddBentConduit(b, new[]
            {
                w.Point(5.28f * s, cy, 0.30f),
                w.Point(w.width * 0.5f - 0.50f, cy, 0.36f)
            }, 0.085f * s, 0.18f, CableTag(true, 0.85f));
        }
    }

    RectTransform CreateHardwareDisplay(string name, WallFrame w, Vector3 position, Vector2 pixels, float scale)
    {
        var canvasGo = new GameObject(name, typeof(RectTransform), typeof(Canvas))
        {
            hideFlags = HideFlags.DontSave,
            layer = gameObject.layer
        };
        canvasGo.transform.SetParent(m_Root.transform, false);
        canvasGo.transform.localPosition = position;
        // Unity WorldSpace Canvas front face points along -forward; orient forward into wall (-inward).
        canvasGo.transform.localRotation = Quaternion.LookRotation(-w.inward, w.up);

        var rect = canvasGo.GetComponent<RectTransform>();
        rect.sizeDelta = pixels;
        rect.localScale = Vector3.one * scale;
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 10;
        return rect;
    }

    void BuildCpuTemperatureDisplay(WallFrame w, Vector3 position, float diameter)
    {
        var panel = CreateHardwareDisplay("CPU Temp Display", w, position, Vector2.one * 420f, diameter / 420f);
        var center = Vector2.one * 0.5f;
        var title = DesktopUiStyle.TelemetryLabel(DesktopUiStyle.Rect(panel, "CPU Header", center, center,
            new Vector2(0f, 86f), new Vector2(210f, 84f)), 46, DesktopUiStyle.HoloDim, TextAnchor.MiddleCenter);
        title.text = "CPU";
        m_CpuTempText = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(panel, "CPU Temperature Value", center, center,
            new Vector2(0f, -22f), new Vector2(388f, 232f)), 138, Color.white, TextAnchor.MiddleCenter);
        m_CpuTempText.horizontalOverflow = HorizontalWrapMode.Overflow;
        m_CpuTempText.verticalOverflow = VerticalWrapMode.Overflow;
        DesktopUiStyle.TextGlow(m_CpuTempText.rectTransform, 0.58f, 1.06f, new Color(0.37f, 0.66f, 1f));
    }

    Vector3 BuildSouthGpuWall(ComputerHardwareGeometry.MeshBuilder b,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder,
        List<FanSpin> fans, WallFrame w)
    {
        // Fit the card and the wider output together, reserving a metre for each beveled corner.
        const float cardWidth = 13f;
        const float bracketX = cardWidth * 0.5f + 0.34f;
        const float bracketWidth = 0.76f;
        var s = Mathf.Min((w.width - 2f) / (2f * bracketX + bracketWidth), w.height / 9.75f);
        var rot = w.Rotation;

        var gpuY = 4.65f * s;
        var gpuW = cardWidth * s;
        var gpuH = 4.85f * s;

        // Recessed matte-black structural chassis support rails behind the giant GPU.
        b.AddBox(SubHeatsinkBlack, w.Point(0f, gpuY + gpuH * 0.5f + 0.55f * s, 0.12f),
            new Vector3(w.width - 1.3f, 0.34f * s, 0.22f), rot, 0.4f);
        b.AddBox(SubHeatsinkBlack, w.Point(0f, gpuY - gpuH * 0.5f - 0.55f * s, 0.12f),
            new Vector3(w.width - 1.3f, 0.34f * s, 0.22f), rot, 0.4f);

        // Exposed dense vertical dark-gunmetal aluminum heatsink fin stack seated cleanly behind the fans & peeking top/bottom!
        const int finCount = 34;
        var finSpan = gpuW - 0.80f * s;
        for (var i = 0; i < finCount; i++)
        {
            var fx = -finSpan * 0.5f + (i / (float)(finCount - 1)) * finSpan;
            b.AddBox(SubMetalGunmetal, w.Point(fx, gpuY, 0.25f),
                new Vector3(0.065f * s, gpuH + 0.62f * s, 0.26f), rot, 0.7f);
        }

        // 2 exposed horizontal dark nickel-plated heatpipes running along top and bottom heatsink margins.
        for (var side = -1; side <= 1; side += 2)
        {
            var hy = gpuY + side * (gpuH * 0.5f + 0.18f * s);
            var pipePath = new List<Vector3>
            {
                w.Point(-gpuW * 0.47f, hy, 0.34f),
                w.Point(gpuW * 0.47f, hy, 0.34f)
            };
            b.AddTube(SubMetalGunmetal, pipePath, 0.085f * s, 10, new Color32(255, 255, 255, 255));
        }

        // Sculpted monolithic matte-black GPU backplate (seated strictly behind the 3 fan housings) + wrap-around shroud rails!
        b.AddBox(SubChassisDark, w.Point(0f, gpuY, 0.24f), new Vector3(gpuW, gpuH, 0.26f), rot, 0.4f);
        // Upper and lower chamfered anodized-black armor rails framing the triple fans (Photo 2 ROG Astral look).
        b.AddBox(SubHeatsinkBlack, w.Point(0f, gpuY + gpuH * 0.5f - 0.34f * s, 0.54f),
            new Vector3(gpuW - 0.12f * s, 0.68f * s, 0.34f), rot, 0.5f);
        b.AddBox(SubHeatsinkBlack, w.Point(0f, gpuY - gpuH * 0.5f + 0.34f * s, 0.54f),
            new Vector3(gpuW - 0.12f * s, 0.68f * s, 0.34f), rot, 0.5f);
        // Left, right, and inter-fan brushed-black shroud pillars seamlessly enclosing the 3 recessed fan bores.
        b.AddBox(SubHeatsinkBlack, w.Point(-gpuW * 0.5f + 0.44f * s, gpuY, 0.54f),
            new Vector3(0.84f * s, gpuH - 0.10f * s, 0.34f), rot, 0.5f);
        b.AddBox(SubHeatsinkBlack, w.Point(gpuW * 0.5f - 0.44f * s, gpuY, 0.54f),
            new Vector3(0.84f * s, gpuH - 0.10f * s, 0.34f), rot, 0.5f);
        b.AddBox(SubChassisDark, w.Point(-1.91f * s, gpuY, 0.54f), new Vector3(0.28f * s, 3.56f * s, 0.34f), rot, 0.5f);
        b.AddBox(SubChassisDark, w.Point(1.91f * s, gpuY, 0.54f), new Vector3(0.28f * s, 3.56f * s, 0.34f), rot, 0.5f);

        for (var i = -2; i <= 2; i++)
        {
            var bx = i * 2.65f * s;
            if (i >= 0)
                b.AddCylinder(SubMetalGunmetal, w.Point(bx, gpuY + gpuH * 0.5f - 0.34f * s, 0.71f),
                    w.inward, 0.075f * s, 0.05f, 6, false, true);
            b.AddCylinder(SubMetalGunmetal, w.Point(bx, gpuY - gpuH * 0.5f + 0.34f * s, 0.71f),
                w.inward, 0.075f * s, 0.05f, 6, false, true);
        }

        // Light the chamfered shroud, not the fan bores.
        Vector3 Edge(float x, float y) => w.Point(x * s, gpuY + y * s, 0.735f);
        b.AddLightStrip(SubInlay, Edge(-1.92f, 2.29f), Edge(5.74f, 2.29f), w.inward, 0.068f * s, Blue, Cyan);
        b.AddLightStrip(SubInlay, Edge(-5.74f, -2.29f), Edge(5.74f, -2.29f), w.inward, 0.048f * s, Blue, Violet);
        for (var side = -1; side <= 1; side += 2)
        {
            b.AddLightStrip(SubInlay, Edge(side * 6.22f, -1.68f), Edge(side * 6.22f, 1.68f),
                w.inward, 0.04f * s, Blue, Cyan);
            for (var sign = -1; sign <= 1; sign += 2)
            {
                b.AddLightStrip(SubInlay, Edge(side * 6.22f, sign * 1.68f), Edge(side * 5.74f, sign * 2.29f),
                    w.inward, 0.052f * s, Blue, sign > 0 ? Cyan : Violet);
                b.AddBox(SubMetalGunmetal, w.Point(side * 1.95f * s, gpuY + sign * 1.79f * s, 0.72f),
                    new Vector3(0.88f * s, 0.10f * s, 0.05f), rot * Quaternion.Euler(0f, 0f, side * sign * 43f));
            }

            // Two broad, shadowless reflections from the upper rail, not lights on the rotors.
            var spill = new GameObject("GPU Rail Spill", typeof(Light)) { hideFlags = HideFlags.DontSave };
            spill.transform.SetParent(m_Root.transform, false);
            spill.transform.localPosition = w.Point(side * 3.35f * s, gpuY + 1.80f * s, 0.74f + 2.4f * s);
            var light = spill.GetComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.color = new Color(0.53f, 0.71f, 1f);
            light.range = 7.2f * s;
            light.intensity = 6.5f * s * s;
        }

        var nameplate = CreateHardwareDisplay("GPU Edge Lettering", w, Edge(-3.96f, 2.065f),
            new Vector2(520f, 140f), 0.007f * s);
        var lettering = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(nameplate, "GPU Model",
            Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, nameplate.sizeDelta),
            86, new Color(0.85f, 0.92f, 1f), TextAnchor.MiddleCenter);
        lettering.fontStyle = FontStyle.Italic;
        lettering.text = "GEFORCE RTX";
        DesktopUiStyle.TextGlow(lettering.rectTransform, 0.54f, 1.06f, new Color(0.20f, 0.38f, 1f));

        var output = w.Point(bracketX * s, gpuY, SocketFace);
        b.AddBox(SubMetalGunmetal, output - w.inward * 0.17f,
            new Vector3(bracketWidth * s, gpuH + 0.70f * s, 0.34f), rot, 0.6f);
        for (var side = -1; side <= 1; side += 2)
        for (var vent = 0; vent < 4; vent++)
        {
            b.AddQuad(SubChassisDark, output + w.up * (side * (1.02f + vent * 0.48f) * s) + w.inward * 0.01f,
                w.right, w.up, 0.48f * s, 0.22f * s, w.inward);
        }
        b.AddSocketRim(SubMetalGunmetal, SubAccentSubtle, output, w.up, -w.right, w.inward,
            DisplayPort.outline, DisplayConnectorScale * s);
        var plug = AddDisplayPlug(b, w, output, s, vertical: true);

        var gpuFanSize = 3.55f * s;
        var gpuBore = gpuFanSize * 0.435f;
        var gpuFanXs = new[] { -3.82f * s, 0f, 3.82f * s };
        var gpuSpeeds = new[] { 162f, -174f, 162f };
        for (var i = 0; i < 3; i++)
        {
            AddCoolingFan(b, fanGlowBuilder, fans, w, gpuFanXs[i], gpuY, 0.56f,
                gpuFanSize, 0.34f, gpuBore, gpuSpeeds[i], isGpu: true);
            b.AddOctagonFrame(SubMetalGunmetal, w.Point(gpuFanXs[i], gpuY, 0.72f), w.right, w.up, w.inward,
                gpuBore + 0.20f * s, gpuBore + 0.105f * s, 0.05f);
            b.AddCircularFrame(SubHeatsinkBlack, w.Point(gpuFanXs[i], gpuY, 0.74f), w.right, w.up, w.inward,
                gpuBore + 0.045f * s, gpuBore - 0.018f * s, 0.04f, 48);
        }

        // TOP 16-PIN (12VHPWR) DARK GPU POWER HEADER & 4 CURVING JET-BLACK POWER CABLES!
        var pwrX = 1.95f * s;
        var pwrY = gpuY + gpuH * 0.5f + 0.22f * s;
        b.AddBox(SubChassisDark, w.Point(pwrX, pwrY, 0.48f), new Vector3(1.55f * s, 0.46f * s, 0.36f), rot, 0.6f);
        b.AddBox(SubMetalGunmetal, w.Point(pwrX, pwrY + 0.14f * s, 0.66f), new Vector3(1.38f * s, 0.12f * s, 0.04f), rot, 0.8f);
        for (var c = 0; c < 4; c++)
        {
            var cx = pwrX + (-0.48f + c * 0.32f) * s;
            var p0 = w.Point(cx, pwrY + 0.18f * s, 0.50f);
            var p1 = w.Point(cx, pwrY + 1.05f * s, 0.86f);
            var p2 = w.Point(cx + 0.35f * s, w.height - 0.85f * s, 0.78f);
            var p3 = w.Point(cx + 0.45f * s, w.height - 0.22f, 0.44f);
            b.AddTube(SubCurrentCable, ComputerHardwareGeometry.BuildBezierPath(p0, p1, p2, p3, 14),
                0.095f * s, 9, CableTag(false, 1.0f));
        }

        // LOWER PCIe RISER RIBBON CABLE & MATTE-BLACK ANTI-SAG GPU SUPPORT PILLAR.
        b.AddBox(SubChassisDark, w.Point(-1.85f * s, 1.05f * s, 0.24f), new Vector3(2.85f * s, 1.90f * s, 0.18f), rot, 0.6f);
        for (var lane = -3; lane <= 3; lane++)
        {
            var lx = (-1.85f + lane * 0.36f) * s;
            AddBentConduit(b, new[]
            {
                w.Point(lx, 0.18f * s, 0.34f),
                w.Point(lx, gpuY - gpuH * 0.5f - 0.10f * s, 0.34f)
            }, 0.055f * s, 0.14f, CableTag(true, 0.75f));
        }
        // Dark anti-sag GPU support stand on lower-right.
        b.AddBox(SubHeatsinkBlack, w.Point(4.85f * s, 1.08f * s, 0.42f), new Vector3(0.44f * s, 1.98f * s, 0.34f), rot, 0.6f);
        b.AddBox(SubMetalGunmetal, w.Point(4.85f * s, 0.18f * s, 0.42f), new Vector3(0.88f * s, 0.22f * s, 0.44f), rot, 0.6f);
        return plug;
    }

    void BuildEastFansAndCablesWall(ComputerHardwareGeometry.MeshBuilder b,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder,
        List<FanSpin> fans, WallFrame w)
    {
        var s = Mathf.Min(w.width / 15.7f, w.height / 9.75f);
        var rot = w.Rotation;

        // LEFT & RIGHT INTERLOCKING 3-FAN VERTICAL CASE FAN STACKS (Photo 2 Lian Li UNI FAN stacks!).
        var stackFanSize = 2.48f * s;
        var stackBore = stackFanSize * 0.435f;
        var fanYs = new[] { 2.02f * s, 4.64f * s, 7.26f * s };

        for (var side = -1; side <= 1; side += 2)
        {
            var fx = side * 4.72f * s;
            // Interlocking outer matte-black radiator/fan mounting bracket channel (seated cleanly behind fan housings).
            b.AddBox(SubHeatsinkBlack, w.Point(fx, 4.64f * s, 0.12f),
                new Vector3(stackFanSize + 0.42f * s, 8.15f * s, 0.20f), rot, 0.4f);
            // Thin dim vertical infinity-edge accent line on the outer side of each fan stack (Photo 2!).
            b.AddBox(SubAccentDim, w.Point(fx + side * (stackFanSize * 0.5f + 0.14f * s), 4.64f * s, 0.36f),
                new Vector3(0.05f * s, 7.65f * s, 0.04f), rot, 1f);

            for (var i = 0; i < 3; i++)
            {
                var speed = (side > 0 ? 1f : -1f) * (142f + i * 14f);
                AddCoolingFan(b, fanGlowBuilder, fans, w, fx, fanYs[i], 0.42f,
                    stackFanSize, 0.34f, stackBore, speed);
            }
        }

        // CENTER SPINE: Matte-Black Stealth Cable Management Raceway & Modular PSU Power Bar!
        // Recessed vertical dark steel cable channel behind the cables.
        b.AddBox(SubChassisDark, w.Point(0f, 5.15f * s, 0.14f), new Vector3(4.95f * s, 7.35f * s, 0.24f), rot, 0.4f);
        b.AddBox(SubHeatsinkBlack, w.Point(-2.52f * s, 5.15f * s, 0.24f), new Vector3(0.24f * s, 7.50f * s, 0.38f), rot, 0.5f);
        b.AddBox(SubHeatsinkBlack, w.Point(2.52f * s, 5.15f * s, 0.24f), new Vector3(0.24f * s, 7.50f * s, 0.38f), rot, 0.5f);

        // Lower Matte-Black Modular PSU Power Distribution Basement (Photo 2 Lian Li EDGE PSU style).
        b.AddBox(SubHeatsinkBlack, w.Point(0f, 0.96f * s, 0.32f), new Vector3(5.30f * s, 1.56f * s, 0.56f), rot, 0.4f);
        b.AddBox(SubChassisDark, w.Point(0f, 0.96f * s, 0.61f), new Vector3(4.85f * s, 1.12f * s, 0.05f), rot, 0.5f);

        // Place the combs behind the sleeves so a passing pulse stays visually continuous.
        var combYs = new[] { 3.15f * s, 5.45f * s, 7.65f * s };
        for (var k = 0; k < combYs.Length; k++)
        {
            b.AddBox(SubHeatsinkBlack, w.Point(0f, combYs[k], 0.31f), new Vector3(4.70f * s, 0.26f * s, 0.10f), rot, 0.6f);
            for (var tooth = -3; tooth <= 3; tooth++)
                b.AddBox(SubMetalGunmetal, w.Point(tooth * 0.70f * s, combYs[k], 0.42f),
                    new Vector3(0.14f * s, 0.18f * s, 0.20f), rot, 0.8f);
        }

        // 6 Parallel Thick Matte-Black Braided Vertical Power Looms rising from modular PSU sockets to ceiling!
        for (var c = 0; c < 6; c++)
        {
            var cx = (-1.75f + c * 0.70f) * s;
            var sockY = (0.72f + (c & 1) * 0.44f) * s;
            // Modular PSU socket plug bezel.
            b.AddBox(SubMetalGunmetal, w.Point(cx, sockY, 0.62f), new Vector3(0.42f * s, 0.28f * s, 0.10f), rot, 0.8f);
            b.AddCylinder(SubHeatsinkBlack, w.Point(cx, w.height - 0.40f, 0.46f), w.up, 0.16f * s, 0.40f, 10, true, false);
            var loom = ComputerHardwareGeometry.BuildFilletedPath(new[]
            {
                w.Point(cx, sockY, 0.64f),
                w.Point(cx, sockY + 0.42f * s, 0.64f),
                w.Point(cx, 1.95f * s, 0.48f),
                w.Point(cx, w.height - 0.22f, 0.46f)
            }, 0.22f * s, 5);
            b.AddTube(SubCurrentCable, loom, 0.115f * s, 10, CableTag((c & 1) == 0, 1f));
        }

        // 4 Sweeping Curved Dark Braided Branch Harnesses routing from the center grommets to both fan stacks & corners!
        for (var side = -1; side <= 1; side += 2)
        for (var tier = 0; tier < 2; tier++)
        {
            var startY = (2.25f + tier * 3.65f) * s;
            var endY = (3.35f + tier * 3.70f) * s;
            var p0 = w.Point(side * 2.10f * s, startY, 0.46f);
            var p1 = w.Point(side * 2.95f * s, startY + 0.15f * s, 0.82f);
            var p2 = w.Point(side * 3.15f * s, endY - 0.20f * s, 0.76f);
            var p3 = w.Point(side * 3.40f * s, endY, 0.36f);
            b.AddBox(SubHeatsinkBlack, w.Point(side * 2.10f * s, startY, 0.36f), new Vector3(0.36f * s, 0.32f * s, 0.28f), rot);
            b.AddBox(SubMetalGunmetal, w.Point(side * 3.40f * s, endY, 0.30f), new Vector3(0.20f * s, 0.30f * s, 0.20f), rot);
            b.AddTube(SubCurrentPatch, ComputerHardwareGeometry.BuildBezierPath(p0, p1, p2, p3, 14),
                0.085f * s, 9, CableTag(side > 0, 0.90f));
        }
    }

    void BuildWestServerOrdersWall(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, Vector3 gpuOutput)
    {
        var s = Mathf.Min(w.width / 15.7f, w.height / 9.75f);
        var rot = w.Rotation;

        var usableSpan = w.width - 1.65f;
        var rackH = w.height - 0.68f;
        var postW = Mathf.Clamp(0.32f * s, 0.22f, 0.40f);

        // 4 Full-Height Matte-Black Server Rack Vertical Posts dividing West Wall into Left Rack,
        // Center Orders Console + Upper Server Bay, and Right Rack.
        var centerHalfW = 3.35f * s;
        var outerHalfW = usableSpan * 0.5f;
        var postXs = new[] { -outerHalfW, -centerHalfW, centerHalfW, outerHalfW };
        for (var i = 0; i < postXs.Length; i++)
        {
            b.AddBox(SubHeatsinkBlack, w.Point(postXs[i], rackH * 0.5f, 0.32f),
                new Vector3(postW, rackH, 0.62f), rot, 0.4f);
            b.AddBox(SubMetalGunmetal, w.Point(postXs[i], rackH * 0.5f, 0.64f),
                new Vector3(0.055f * s, rackH - 0.30f, 0.03f), rot, 0.6f);
        }
        // Top & bottom matte-black server rack header beams.
        b.AddBox(SubHeatsinkBlack, w.Point(0f, rackH + 0.14f, 0.32f), new Vector3(w.width - 1.1f, 0.38f, 0.62f), rot, 0.4f);
        b.AddBox(SubHeatsinkBlack, w.Point(0f, 0.20f, 0.32f), new Vector3(w.width - 1.1f, 0.38f, 0.62f), rot, 0.4f);

        // The console backs the objectives and current path on DesktopWallStatus.
        var recessW = (centerHalfW * 2f) - postW;
        var recessBot = 1.12f * s;
        var recessTop = 4.78f * s;
        var recessY = (recessTop + recessBot) * 0.5f;
        b.AddBox(SubHeatsinkBlack, w.Point(0f, recessY, 0.56f),
            new Vector3(recessW, recessTop - recessBot, 1.04f), rot);
        b.AddBox(SubChassisDark, w.Point(0f, recessY, 1.10f),
            new Vector3(recessW - 0.36f * s, recessTop - recessBot - 0.42f * s, 0.10f), rot);
        var consoleLed = new Color32(14, 162, 246, 132);
        for (var side = -1; side <= 1; side += 2)
        {
            var edgeY = recessY + side * 1.70f * s;
            b.AddLightStrip(SubInlay, w.Point(-2.85f * s, edgeY, 1.10f), w.Point(2.85f * s, edgeY, 1.10f),
                w.inward, 0.035f * s, consoleLed, consoleLed);
        }

        Vector3 RackSocket(SocketProfile socket, float x, float y, bool occupied = false)
        {
            var center = w.Point(x, y, SocketFace);
            var scale = socket == Hdmi || socket == DisplayPort ? DisplayConnectorScale * s : s;
            b.AddSocketRim(SubMetalGunmetal, SubAccentSubtle, center, w.right, w.up, w.inward, socket.outline, scale);
            if (!occupied)
                AddSocketContacts(b, w, center, socket, scale);
            return center;
        }

        var portY = 5.65f * s;
        AddSocketPanel(b, w, 0f, portY, recessW - 0.10f * s, 1.18f * s, s);
        RackSocket(UsbC, -2.10f * s, portY);
        AddUsbReceiver(b, w, RackSocket(UsbA, -0.70f * s, portY, occupied: true), s);
        RackSocket(UsbA, 0.70f * s, portY);
        RackSocket(UsbC, 2.10f * s, portY);

        for (var blade = 0; blade < 2; blade++)
        {
            var by = (6.88f + blade * 1.02f) * s;
            AddServerBlade(b, w, 0f, by, recessW - 0.10f * s, 0.84f * s, blade == 0, (byte)(48 + blade * 83));
        }

        // LOWER-CENTER PATCH PANEL (below User Orders Display) + Drooping Jet-Black Data Patch Cables.
        b.AddBox(SubChassisDark, w.Point(0f, 0.66f * s, 0.36f), new Vector3(recessW - 0.12f * s, 0.64f * s, 0.36f), rot, 0.5f);
        b.AddQuad(SubServerLeds, w.Point(0f, 0.80f * s, 0.55f), w.right, w.up,
            recessW - 0.55f * s, 0.18f * s, w.inward, 3f, 0.25f, new Color32(190, 255, 255, 255));
        for (var c = 0; c < 4; c++)
        {
            var x0 = (-2.35f + c * 1.32f) * s;
            var x1 = x0 + 0.88f * s;
            var sag = (0.36f + (c & 1) * 0.12f) * s;
            var bulge = Mathf.Min(0.36f, (0.26f + (c & 1) * 0.08f) * s);
            var cat = ComputerHardwareGeometry.BuildCatenaryPath(
                w.Point(x0, 0.62f * s, 0.54f), w.Point(x1, 0.62f * s, 0.54f), sag, w.inward, bulge, 10);
            AddPatchLead(b, w, cat, s, (c & 1) == 0);
        }

        // LEFT & RIGHT FLANKING FULL-HEIGHT MATTE-BLACK SERVER RACK CABINETS!
        var sideRackW = (outerHalfW - centerHalfW) - postW;
        for (var side = -1; side <= 1; side += 2)
        {
            var rx = side * (centerHalfW + outerHalfW) * 0.5f;

            for (var blade = 0; blade < 3; blade++)
            {
                var by = (6.35f + blade * 0.88f) * s;
                AddServerBlade(b, w, rx, by, sideRackW - 0.08f * s, 0.76f * s, blade == 1,
                    (byte)(110 + (side + 1) * 41 + blade * 29));
            }

            var bayWidth = sideRackW - 0.10f * s;
            AddDriveBank(b, w, rx, 5.29f * s, bayWidth, s);
            var displayY = 4.16f * s;
            AddSocketPanel(b, w, rx, displayY, bayWidth, 1.06f * s, s);
            var displayX = rx + side * (bayWidth * 0.5f - 1.16f * s);
            var ventWidth = bayWidth - 2.50f * s;
            for (var slat = -2; slat <= 2; slat++)
                b.AddBox(SubHeatsinkBlack, w.Point(rx - side * 0.95f * s, displayY + slat * 0.13f * s, SocketFace + 0.025f),
                    new Vector3(ventWidth, 0.06f * s, 0.06f), rot);
            if (side < 0)
            {
                var input = RackSocket(DisplayPort, displayX, displayY, occupied: true);
                var rackPlug = AddDisplayPlug(b, w, input, s);
                AddDisplayCable(b, w, gpuOutput, rackPlug, s);
            }
            else
                RackSocket(Hdmi, displayX, displayY);

            AddServerBlade(b, w, rx, 3.05f * s, bayWidth, 0.80f * s, false, (byte)(65 + side * 15));

            // Lower patch panel + 3 drooping jet-black catenary server cable bundles (luminous electricity only!).
            var patchY = 2.15f * s;
            b.AddBox(SubChassisDark, w.Point(rx, patchY, 0.40f), new Vector3(sideRackW - 0.10f * s, 0.54f * s, 0.36f), rot, 0.5f);
            b.AddQuad(SubServerLeds, w.Point(rx, patchY + 0.12f * s, 0.59f), w.right, w.up,
                sideRackW - 0.44f * s, 0.18f * s, w.inward, 2f, 0.25f, new Color32((byte)(215 + side * 19), 255, 255, 255));

            var cableSpan = sideRackW - 0.60f * s;
            for (var c = 0; c < 3; c++)
            {
                var x0 = rx - cableSpan * 0.46f + c * (cableSpan * 0.34f);
                var x1 = x0 + cableSpan * 0.24f;
                var sag = (0.68f + (c & 1) * 0.18f) * s;
                var bulge = Mathf.Min(0.40f, (0.30f + (c & 1) * 0.08f) * s);
                var cat = ComputerHardwareGeometry.BuildCatenaryPath(
                    w.Point(x0, patchY - 0.12f * s, 0.58f), w.Point(x1, patchY - 0.12f * s, 0.58f), sag, w.inward, bulge, 12);
                AddPatchLead(b, w, cat, s, (c & 1) == 0);
            }

            // Bottom heavy matte-black storage cabinet drawer.
            b.AddBox(SubChassisDark, w.Point(rx, 0.86f * s, 0.38f), new Vector3(sideRackW - 0.12f * s, 0.88f * s, 0.34f), rot, 0.5f);
        }
    }

    static void AddSocketPanel(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, float x, float y,
        float width, float height, float s)
    {
        b.AddBox(SubHeatsinkBlack, w.Point(x, y, SocketFace - 0.23f), new Vector3(width, height, 0.40f), w.Rotation);
        b.AddBox(SubChassisDark, w.Point(x, y, SocketFace - 0.03f),
            new Vector3(width - 0.28f * s, height - 0.16f * s, 0.06f), w.Rotation);
        for (var side = -1; side <= 1; side += 2)
        for (var row = -1; row <= 1; row += 2)
            b.AddCylinder(SubMetalGunmetal, w.Point(x + side * (width * 0.5f - 0.08f * s), y + row * height * 0.36f,
                SocketFace - 0.03f), w.inward, 0.05f * s, 0.035f, 6);
    }

    static void AddDriveBank(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, float x, float y, float width, float s)
    {
        AddSocketPanel(b, w, x, y, width, 0.92f * s, s);
        var pitch = (width - 0.38f * s) / 4f;
        for (var drive = 0; drive < 4; drive++)
        {
            var cx = x + (drive - 1.5f) * pitch;
            Vector3 Face(float u, float v, float depth) => w.Point(cx + u * pitch, y + v * s, SocketFace + depth);
            b.AddBox(SubHeatsinkBlack, Face(0f, 0f, 0.04f), new Vector3(pitch * 0.93f, 0.66f * s, 0.10f), w.Rotation);
            for (var slot = -2; slot <= 2; slot++)
                b.AddQuad(SubChassisDark, Face(slot * 0.12f, 0.11f, 0.095f), w.right, w.up,
                    pitch * 0.065f, 0.25f * s, w.inward);
            b.AddBox(SubMetalGunmetal, Face(-0.07f, -0.16f, 0.13f),
                new Vector3(pitch * 0.62f, 0.11f * s, 0.10f), w.Rotation);
            b.AddQuad(SubServerLeds, Face(0.32f, -0.16f, 0.10f), w.right, w.up,
                0.10f * s, 0.16f * s, w.inward, 1f / 12f, 0.25f, new Color32((byte)(drive * 47 + 32), 255, 255, 255));
        }
    }

    static void AddSocketContacts(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, Vector3 center,
        SocketProfile socket, float s)
    {
        var isTypeA = socket == UsbA;
        var tongue = center + w.up * (isTypeA ? 0.066f * s : 0f) + w.inward * 0.035f;
        b.AddBox(isTypeA ? SubAccentDim : SubMetalGunmetal, tongue,
            new Vector3(socket.tongueWidth * s, (isTypeA ? 0.13f : 0.064f) * s, 0.06f), w.Rotation);
        var gold = new Color32(255, 158, 48, 98);
        var pitch = socket.tongueWidth * 0.88f * s / socket.contacts;
        for (var pin = 0; pin < socket.contacts; pin++)
        {
            var p = tongue + w.right * ((pin - (socket.contacts - 1) * 0.5f) * pitch) + w.inward * 0.032f;
            b.AddLightStrip(SubInlay, p - w.up * (isTypeA ? 0.055f : 0.024f) * s, p + w.up * 0.024f * s,
                w.inward, pitch * 0.34f, gold, gold);
        }
    }

    static void AddUsbReceiver(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, Vector3 socket, float s)
    {
        Vector3 At(float depth) => socket + w.inward * depth;
        b.AddBox(SubMetalGunmetal, At(0.09f), new Vector3(0.70f * s, 0.28f * s, 0.18f), w.Rotation);
        b.AddBox(SubHeatsinkBlack, At(0.32f), new Vector3(0.79f * s, 0.40f * s, 0.32f), w.Rotation);
        b.AddBox(SubChassisDark, At(0.48f), new Vector3(0.71f * s, 0.34f * s, 0.04f), w.Rotation);
        for (var ridge = 0; ridge < 3; ridge++)
            b.AddBox(SubChassisDark, At(0.27f + ridge * 0.065f), new Vector3(0.81f * s, 0.43f * s, 0.026f), w.Rotation);
    }

    static Vector3 AddDisplayPlug(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, Vector3 socket, float s,
        bool vertical = false)
    {
        var rot = vertical ? Quaternion.LookRotation(w.inward, -w.right) : w.Rotation;
        Vector3 At(float depth) => socket + w.inward * depth;
        var scale = DisplayConnectorScale * s;
        b.AddBox(SubMetalGunmetal, At(0.08f), new Vector3(0.66f * scale, 0.20f * scale, 0.16f), rot);
        b.AddBox(SubHeatsinkBlack, At(0.23f), new Vector3(0.81f * scale, 0.37f * scale, 0.20f), rot);
        b.AddBox(SubMetalGunmetal, At(0.20f), new Vector3(0.82f * scale, 0.38f * scale, 0.035f), rot);
        b.AddBox(SubChassisDark, At(0.34f), new Vector3(0.70f * scale, 0.32f * scale, 0.04f), rot);
        b.AddCylinder(SubMetalGunmetal, At(0.35f), w.inward, 0.19f * s, 0.055f, 12);
        return At(0.36f);
    }

    void AddDisplayCable(ComputerHardwareGeometry.MeshBuilder b, WallFrame west, Vector3 gpuPlug, Vector3 rackPlug, float s)
    {
        // Quarter-circle elbows keep the thicker sleeve clear of the floor without pinching at either plug.
        const float elbow = 0.21f;
        const float handle = elbow * 0.5523f;
        var gpuBend = gpuPlug + (west.right - west.up) * elbow;
        var rackBend = rackPlug + (west.inward - west.up) * elbow;
        var corner = new Vector3(rackBend.x, Mathf.Min(rackBend.y, gpuBend.y) - 1.16f * s, gpuBend.z);
        var rackReturn = new Vector3(rackBend.x, corner.y, rackBend.z);
        var path = ComputerHardwareGeometry.BuildBezierPath(gpuPlug, gpuPlug + west.right * handle,
            gpuBend + west.up * handle, gpuBend, 8);
        path.RemoveAt(path.Count - 1);
        path.AddRange(ComputerHardwareGeometry.BuildFilletedPath(new[]
        {
            gpuBend, gpuBend - west.up * (0.58f * s), corner, rackReturn, rackBend
        }, 0.36f * s, 6));
        path.RemoveAt(path.Count - 1);
        path.AddRange(ComputerHardwareGeometry.BuildBezierPath(rackBend, rackBend + west.up * handle,
            rackPlug + west.inward * handle, rackPlug, 8));
        b.AddTube(SubCurrentCable, path, 0.13f * s, 12, CableTag(true, 1f));
    }

    void AddPatchLead(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, List<Vector3> path, float s, bool forward)
    {
        var plug = new Vector3(0.19f * s, 0.17f * s, 0.14f);
        b.AddBox(SubMetalGunmetal, path[0], plug, w.Rotation);
        b.AddBox(SubMetalGunmetal, path[path.Count - 1], plug, w.Rotation);
        b.AddTube(SubCurrentPatch, path, 0.055f * s, 8, CableTag(forward, 0.90f));
    }

    static void AddServerBlade(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, float x, float y,
        float width, float height, bool meter, byte seed)
    {
        var tag = new Color32(seed, 255, 255, 255);
        Vector3 Face(float u, float v, float depth) => w.Point(x + u * width, y + v * height, depth);
        b.AddBox(SubHeatsinkBlack, Face(0f, 0f, 0.38f), new Vector3(width, height, 0.4f), w.Rotation);
        b.AddBox(SubChassisDark, Face(0f, 0f, 0.58f), new Vector3(width * 0.90f, height * 0.84f, 0.06f), w.Rotation);
        b.AddQuad(SubMetalGunmetal, Face(0f, 0.46f, 0.59f), w.right, w.up, width, height * 0.035f, w.inward);
        for (var side = -1; side <= 1; side += 2)
        {
            b.AddBox(SubMetalGunmetal, Face(side * 0.445f, 0f, 0.63f),
                new Vector3(0.05f, height * 0.76f, 0.11f), w.Rotation);
            for (var screw = -1; screw <= 1; screw += 2)
                b.AddCylinder(SubMetalGunmetal, Face(side * 0.475f, screw * 0.29f, 0.58f),
                    w.inward, height * 0.066f, 0.034f, 6);
        }
        b.AddQuad(SubServerLeds, Face(-0.37f, 0.12f, 0.62f), w.right, w.up,
            width * 0.10f, height * 0.29f, w.inward, 0.25f, 0.5f, tag);

        if (!meter)
            for (var slot = 0; slot < 12; slot++)
                b.AddQuad(SubHeatsinkBlack, Face(-0.28f + slot * 0.023f, 0f, 0.62f), w.right, w.up,
                    width * 0.012f, height * 0.56f, w.inward);
        b.AddQuad(SubServerLeds, Face(meter ? -0.025f : 0.132f, 0f, 0.62f), w.right, w.up,
            width * (meter ? 0.54f : 0.245f), height * (meter ? 0.68f : 0.27f), w.inward,
            meter ? 1f : 0.5f, meter ? 1f : 0.25f, tag);
        for (var slat = -2; slat <= 2; slat++)
            b.AddQuad(SubHeatsinkBlack, Face(0.346f, slat * 0.135f, 0.62f), w.right, w.up,
                width * 0.145f, height * 0.065f, w.inward);
    }

    /// <summary>
    /// Ceiling / Roof (+Y): Matte-black steel case trusses, 3-fan overhead 360mm liquid-cooling
    /// radiator (Photo 2 Lian Li top radiator style, dim fan lighting, dynamic speed), and dark
    /// braided overhead power/data cable highways connecting all four walls.
    /// </summary>
    void BuildCeilingRadiatorAndCables(ComputerHardwareGeometry.MeshBuilder b,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder,
        List<FanSpin> fans, float innerW, float innerD, float height)
    {
        var s = Mathf.Min(innerW / 15.7f, innerD / 15.7f);
        var ceilFrame = new WallFrame(new Vector3(0f, height, 0f), Vector3.right, Vector3.forward, Vector3.down, innerW, innerD);

        // Matte-black structural steel roof trusses dividing the ceiling into hardware coffers.
        var beamDepth = 0.52f;
        var beamThick = 0.44f;
        for (var i = -1; i <= 1; i += 2)
        {
            var bx = i * innerW * 0.35f;
            var bz = i * innerD * 0.26f;
            b.AddBox(SubChassisDark, new Vector3(bx, height - beamDepth * 0.5f, 0f),
                new Vector3(beamThick, beamDepth, innerD - 0.8f), Quaternion.identity, 0.4f);
            b.AddBox(SubChassisDark, new Vector3(0f, height - beamDepth * 0.5f, bz),
                new Vector3(innerW - 0.8f, beamDepth, beamThick), Quaternion.identity, 0.4f);
            b.AddBox(SubHeatsinkBlack, new Vector3(bx, height - beamDepth - 0.02f, 0f),
                new Vector3(beamThick * 0.46f, 0.05f, innerD - 1.0f), Quaternion.identity, 0.5f);
            b.AddBox(SubHeatsinkBlack, new Vector3(0f, height - beamDepth - 0.02f, bz),
                new Vector3(innerW - 1.0f, 0.05f, beamThick * 0.46f), Quaternion.identity, 0.5f);
        }

        // CENTRAL OVERHEAD 360mm LIQUID-COOLING RADIATOR BAY: 3 colossal matte-black exhaust fans!
        var radFanSize = 3.05f * s;
        var radSpeeds = new[] { 96f, -104f, 92f };
        for (var i = -1; i <= 1; i++)
        {
            var fx = i * 3.40f * s;
            AddCoolingFan(b, fanGlowBuilder, fans, ceilFrame, fx, 0f, 0.28f,
                radFanSize, 0.38f, radFanSize * 0.435f, radSpeeds[i + 1]);
        }

        // Dark anodized radiator fin banks flanking North and South of the overhead fans.
        for (var side = -1; side <= 1; side += 2)
        {
            var fz = side * 4.85f * s;
            for (var fin = -6; fin <= 6; fin++)
            {
                b.AddBox(SubHeatsinkBlack, new Vector3(fin * 0.82f * s, height - 0.14f, fz),
                    new Vector3(0.08f * s, 0.20f, 2.25f * s), Quaternion.identity, 0.6f);
            }
        }

        // OVERHEAD DARK BRAIDED CABLE HIGHWAYS (dark black cables; luminous travelling electricity only!).
        var highwayX = new[] { -6.55f * s, -6.00f * s, 6.00f * s, 6.55f * s };
        for (var i = 0; i < highwayX.Length; i++)
        {
            var hx = highwayX[i];
            AddBentConduit(b, new[]
            {
                new Vector3(hx, height - 0.32f, -innerD * 0.5f + 0.55f),
                new Vector3(hx, height - 0.32f, innerD * 0.5f - 0.55f)
            }, 0.12f * s, 0.25f, CableTag((i & 1) == 0, 0.96f));
        }

        for (var side = -1; side <= 1; side += 2)
        {
            var hz = side * 2.55f * s;
            AddBentConduit(b, new[]
            {
                new Vector3(-innerW * 0.5f + 0.55f, height - 0.42f, hz),
                new Vector3(innerW * 0.5f - 0.55f, height - 0.42f, hz)
            }, 0.105f * s, 0.25f, CableTag(side > 0, 0.88f));
        }
    }

    void AddCoolingFan(ComputerHardwareGeometry.MeshBuilder staticBuilder,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder, List<FanSpin> fans,
        WallFrame frame, float x, float y, float depthInward, float size, float depth,
        float boreRadius, float degreesPerSecond, bool isGpu = false)
    {
        var center = frame.Point(x, y, depthInward);
        staticBuilder.AddFanHousing(SubChassisDark, center, frame.right, frame.up, frame.inward,
            size, depth, boreRadius, size > 1.2f ? 24 : 14);

        if (size > 1.2f)
        {
            var cornerOff = size * 0.43f;
            var screwFront = depth * 0.5f;
            for (var sx = -1; sx <= 1; sx += 2)
            for (var sy = -1; sy <= 1; sy += 2)
            {
                var p = center + frame.right * (sx * cornerOff) + frame.up * (sy * cornerOff) + frame.inward * screwFront;
                staticBuilder.AddCylinder(SubMetalGunmetal, p, frame.inward, size * 0.028f, 0.04f, 6, false, true);
            }
        }

        // The motor caps stay stationary so the hub marks remain legible at full speed.
        var rotorRadius = boreRadius * 0.93f;
        var hubRadius = rotorRadius * 0.26f;
        var cap = center + frame.inward * (depth * 0.32f);
        staticBuilder.AddCylinder(SubMetalGunmetal, center - frame.inward * (depth * 0.12f),
            frame.inward, hubRadius, depth * 0.44f, 24);
        staticBuilder.AddCylinder(SubHeatsinkBlack, cap, frame.inward, hubRadius * 0.91f, depth * 0.06f, 24);
        if (isGpu)
        {
            var silver = new Color32(152, 181, 255, 72);
            staticBuilder.AddRogInlay(SubInlay, cap + frame.inward * (depth * 0.08f), frame.right, frame.up,
                frame.inward, hubRadius * 1.42f, silver, silver);
        }
        else
        {
            var haloSize = boreRadius * 2.02f;
            fanGlowBuilder.AddQuad(0, center + frame.inward * (depth * 0.28f),
                frame.right, frame.up, haloSize, haloSize, frame.inward, 1f, 1f);
        }

        var rotor = new GameObject($"Fan Rotor {fans.Count}", typeof(MeshFilter), typeof(MeshRenderer))
        {
            hideFlags = HideFlags.DontSave,
            layer = gameObject.layer
        };
        rotor.transform.SetParent(m_Root.transform, false);
        rotor.transform.localPosition = center + frame.inward * (depth * 0.06f);
        rotor.transform.localRotation = Quaternion.LookRotation(frame.inward, frame.up) *
            Quaternion.Euler(0f, 0f, (fans.Count * 37f) % 360f);
        rotor.transform.localScale = new Vector3(rotorRadius, rotorRadius, Mathf.Clamp(depth * 0.72f, 0.14f, 0.34f));

        rotor.GetComponent<MeshFilter>().sharedMesh = m_RotorMesh;
        var mr = rotor.GetComponent<MeshRenderer>();
        mr.sharedMaterial = isGpu ? m_GpuBladeMat : m_FanBladeMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        fans.Add(new FanSpin { transform = rotor.transform, degreesPerSecond = degreesPerSecond });
    }

    static void AddRamModule(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, int slot, float s)
    {
        var rot = w.Rotation;
        var x = (2.73f + slot * 0.64f) * s;
        var y = 6.36f * s;
        b.AddBox(SubHeatsinkBlack, w.Point(x, y, 0.21f), new Vector3(0.42f * s, 4.12f * s, 0.36f), rot, 0.6f);
        b.AddBox(SubChassisDark, w.Point(x, y, 0.39f), new Vector3(0.32f * s, 3.96f * s, 0.06f), rot, 0.6f);
        for (var chip = -3; chip <= 3; chip++)
        {
            b.AddBox(SubHeatsinkBlack, w.Point(x, y + chip * 0.51f * s, 0.43f),
                new Vector3(0.22f * s, 0.39f * s, 0.035f), rot);
        }
        var mid = Color32.Lerp(Violet, Blue, slot / 3f);
        for (var side = -1; side <= 1; side += 2)
        {
            b.AddBox(SubMetalGunmetal, w.Point(x, y + side * 2.18f * s, 0.23f),
                new Vector3(0.46f * s, 0.18f * s, 0.34f), rot);
            var edge = x + side * 0.17f * s;
            var split = w.Point(edge, y + (slot - 1.5f) * 0.32f * s, 0.43f);
            b.AddLightStrip(SubInlay, w.Point(edge, y - 1.96f * s, 0.43f), split, w.inward, 0.054f * s, Pink, mid);
            b.AddLightStrip(SubInlay, split, w.Point(edge, y + 1.96f * s, 0.43f), w.inward, 0.054f * s, mid, Cyan);
        }
    }

    void AddBentConduit(ComputerHardwareGeometry.MeshBuilder b, Vector3[] waypoints, float radius,
        float bendRadius, Color32 tag)
    {
        var path = ComputerHardwareGeometry.BuildFilletedPath(waypoints, bendRadius, 5);
        b.AddTube(SubCurrentCable, path, radius, 10, tag);

        if (path.Count >= 2)
        {
            var dirStart = (path[1] - path[0]).normalized;
            var dirEnd = (path[path.Count - 1] - path[path.Count - 2]).normalized;
            b.AddCylinder(SubMetalGunmetal, path[0], dirStart, radius * 1.38f, radius * 1.6f, 10, true, true);
            b.AddCylinder(SubMetalGunmetal, path[path.Count - 1] - dirEnd * (radius * 1.6f), dirEnd,
                radius * 1.38f, radius * 1.6f, 10, true, true);
        }
    }

    Color32 CableTag(bool forward, float weight)
    {
        // Odd strides give each sleeve a distinct phase and rate without per-cable materials.
        var index = ++m_CableIndex;
        return new Color32((byte)((index * 157) & 255), (byte)(forward ? 255 : 0),
            (byte)Mathf.RoundToInt(weight * 255f), (byte)((index * 73) & 255));
    }

    void Release()
    {
        if (m_Root != null)
            m_Root.SetActive(false);
        Dispose(m_Root);
        Dispose(m_StaticMesh);
        Dispose(m_FanGlowMesh);
        Dispose(m_RotorMesh);
        Dispose(m_PcbTex);
        Dispose(m_BrushedTex);
        Dispose(m_BladeLightTex);
        Dispose(m_FanBladeMat);
        Dispose(m_GpuBladeMat);
        Dispose(m_FanGlowMat);
        if (m_StaticMaterials != null)
            foreach (var mat in m_StaticMaterials)
                Dispose(mat);

        m_Root = null;
        m_StaticMesh = null;
        m_FanGlowMesh = null;
        m_RotorMesh = null;
        m_PcbTex = null;
        m_BrushedTex = null;
        m_BladeLightTex = null;
        m_StaticMaterials = null;
        m_CableMat = null;
        m_PatchMat = null;
        m_FanBladeMat = null;
        m_GpuBladeMat = null;
        m_FanGlowMat = null;
        m_CpuTempText = null;
        m_Fans = null;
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
