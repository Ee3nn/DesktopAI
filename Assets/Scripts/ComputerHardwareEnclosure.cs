using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Encloses any playable desktop or nested folder floor inside a matte-black, animated
/// computer chassis interior with four dedicated walls:
/// - North (+Z): ATX Motherboard + circular AIO CPU temperature LCD
/// - East  (+X): Colossal horizontal triple-fan flagship GPU
/// - South (-Z): Interlocking case fans & dark stealth cable-management looms
/// - West  (-X): Matte-black server rack components framing the User Orders display
/// Plus an overhead 3-fan radiator roof and dynamic CPU temperature / fan speed driven by player actions.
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
    const int SubCurrentRam = 8;
    const int SubServerLeds = 9;
    const int StaticSubmeshCount = 10;

    const float WallClearance = 1.65f;
    const float SubFloorDepth = 2.4f;

    // Thermal & PWM fan curve constants.
    const float IdleCpuTempC = 35f;
    const float MaxCpuTempC = 84f;
    const float IdleFanMultiplier = 0.22f;
    const float MaxFanMultiplier = 2.45f;

    static readonly int CurrentPhaseProp = Shader.PropertyToID("_CurrentPhase");
    static readonly int UseExternalPhaseProp = Shader.PropertyToID("_UseExternalPhase");
    static readonly int ActivityProp = Shader.PropertyToID("_Activity");
    static readonly int CorePhaseProp = Shader.PropertyToID("_CorePhase");
    static readonly int IntensityProp = Shader.PropertyToID("_Intensity");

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
    Mesh m_CpuMesh;
    Mesh m_FanGlowMesh;
    Mesh m_LargeRotorMesh;
    Mesh m_SmallRotorMesh;
    Texture2D m_PcbTex;
    Texture2D m_BrushedTex;
    Texture2D m_CpuTex;
    Material[] m_StaticMaterials;
    Material m_CableMat;
    Material m_PatchMat;
    Material m_RamMat;
    Material m_FanBladeMat;
    Material m_CpuMat;
    Material m_FanGlowMat;

    // Live CPU temperature LCD widgets on the Motherboard wall.
    Canvas m_CpuTempCanvas;
    Image m_CpuTempRingFill;
    Text m_CpuTempText;
    Text m_CpuStatusText;
    int m_LastDisplayedTempInt = int.MinValue;
    int m_LastDisplayedRpmBucket = int.MinValue;

    // Dynamic player-action thermal & fan telemetry.
    float m_CpuTemperatureC = 36f;
    float m_FanSpeedMultiplier = IdleFanMultiplier;
    float m_SmoothedLoad;
    float m_TransientBurst;
    float m_CurrentPhase;
    float m_CpuCorePhase;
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
        m_LastDisplayedRpmBucket = int.MinValue;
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
                m_TransientBurst = Mathf.Clamp01(m_TransientBurst + 0.30f);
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

        m_TransientBurst *= Mathf.Exp(-dt / 2.6f);
        if (m_TransientBurst < 0.002f)
            m_TransientBurst = 0f;

        var targetLoad = Mathf.Clamp01(motionLoad + grabLoad + m_TransientBurst);
        var loadRate = targetLoad > m_SmoothedLoad ? 3.2f : 1.15f;
        m_SmoothedLoad = Mathf.MoveTowards(m_SmoothedLoad, targetLoad, loadRate * dt);

        var thermalBreath = Mathf.Sin(Time.time * 0.9f) * 0.35f;
        var targetTemp = Mathf.Lerp(IdleCpuTempC, MaxCpuTempC, m_SmoothedLoad) + thermalBreath;
        var tempRate = targetTemp > m_CpuTemperatureC ? 16f : 7.5f;
        m_CpuTemperatureC = Mathf.MoveTowards(m_CpuTemperatureC, targetTemp, tempRate * dt);
        m_FanSpeedMultiplier = ComputeFanMultiplier(m_CpuTemperatureC);

        // Smoothly advance shader phases so electricity & CPU traces accelerate without jumping.
        m_CurrentPhase += dt * Mathf.Lerp(0.42f, 2.25f, m_SmoothedLoad);
        m_CpuCorePhase += dt * Mathf.Lerp(0.32f, 1.85f, m_SmoothedLoad);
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
        UpdateCableMaterial(m_RamMat, 0.52f);

        if (m_CpuMat != null)
        {
            SetFloat(m_CpuMat, UseExternalPhaseProp, 1f);
            SetFloat(m_CpuMat, CorePhaseProp, m_CpuCorePhase);
            SetFloat(m_CpuMat, IntensityProp, Mathf.Lerp(0.32f, 0.85f, m_SmoothedLoad));
        }

        if (m_FanGlowMat != null)
        {
            // Keep fan lighting dim at all times, warming subtly under heavier player load.
            SetFloat(m_FanGlowMat, IntensityProp, Mathf.Lerp(0.24f, 0.44f, m_SmoothedLoad));
        }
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
        if (m_CpuTempText == null || m_CpuTempRingFill == null || m_CpuStatusText == null)
            return;

        var tempInt = Mathf.RoundToInt(m_CpuTemperatureC);
        var rpm = Mathf.RoundToInt(Mathf.Lerp(540f, 2680f,
            Mathf.InverseLerp(IdleFanMultiplier, MaxFanMultiplier, m_FanSpeedMultiplier)));
        var rpmBucket = (rpm / 20) * 20;

        if (tempInt != m_LastDisplayedTempInt)
        {
            m_LastDisplayedTempInt = tempInt;
            m_CpuTempText.text = tempInt + "°C";
        }

        var fill = Mathf.Clamp01(Mathf.InverseLerp(24f, 92f, m_CpuTemperatureC));
        m_CpuTempRingFill.fillAmount = fill;
        m_CpuTempRingFill.color = TemperatureAccentColor(m_CpuTemperatureC);

        if (rpmBucket != m_LastDisplayedRpmBucket)
        {
            m_LastDisplayedRpmBucket = rpmBucket;
            var state = m_CpuTemperatureC < 43f ? "IDLE" : (m_CpuTemperatureC < 64f ? "ACTIVE" : "BOOST");
            m_CpuStatusText.text = $"{state}  ·  {rpmBucket} RPM";
        }
    }

    static Color TemperatureAccentColor(float tempC)
    {
        if (tempC < 52f)
            return Color.Lerp(new Color(0.18f, 0.62f, 0.88f, 0.82f), new Color(0.26f, 0.84f, 0.96f, 0.88f),
                Mathf.InverseLerp(34f, 52f, tempC));
        if (tempC < 70f)
            return Color.Lerp(new Color(0.26f, 0.84f, 0.96f, 0.88f), new Color(0.96f, 0.64f, 0.18f, 0.92f),
                Mathf.InverseLerp(52f, 70f, tempC));
        return Color.Lerp(new Color(0.96f, 0.64f, 0.18f, 0.92f), new Color(0.96f, 0.28f, 0.22f, 0.95f),
            Mathf.InverseLerp(70f, 84f, tempC));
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

        // Keep RenderSettings.skybox untouched to preserve existing scene/navigation contracts,
        // while using neutral obsidian ambient lighting and near-zero skybox reflections so black
        // hardware stays truly black rather than washed out in blue.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.022f, 0.026f, 0.034f);
        RenderSettings.ambientEquatorColor = new Color(0.012f, 0.014f, 0.018f);
        RenderSettings.ambientGroundColor = new Color(0.006f, 0.007f, 0.009f);
        RenderSettings.reflectionIntensity = 0.06f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.005f, 0.006f, 0.009f);
        RenderSettings.fogDensity = 0.009f;

        m_ModifiedLight = FindMainDirectionalLight(active);
        if (m_ModifiedLight != null)
        {
            m_SavedLightColor = m_ModifiedLight.color;
            m_SavedLightIntensity = m_ModifiedLight.intensity;
            m_ModifiedLight.color = new Color(0.76f, 0.82f, 0.90f);
            m_ModifiedLight.intensity = 0.42f;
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

        m_LargeRotorMesh = ComputerHardwareGeometry.BuildFanRotorMesh(9, 1f, 0.25f, 0.20f);
        m_SmallRotorMesh = ComputerHardwareGeometry.BuildFanRotorMesh(7, 1f, 0.28f, 0.22f);

        var staticBuilder = new ComputerHardwareGeometry.MeshBuilder(StaticSubmeshCount);
        var cpuBuilder = new ComputerHardwareGeometry.MeshBuilder(1);
        var fanGlowBuilder = new ComputerHardwareGeometry.MeshBuilder(1);
        var fans = new List<FanSpin>(32);

        var north = new WallFrame(new Vector3(0f, 0f, halfD), Vector3.right, Vector3.up, Vector3.back, innerW, height);
        var east = new WallFrame(new Vector3(halfW, 0f, 0f), Vector3.back, Vector3.up, Vector3.left, innerD, height);
        var south = new WallFrame(new Vector3(0f, 0f, -halfD), Vector3.left, Vector3.up, Vector3.forward, innerW, height);
        var west = new WallFrame(new Vector3(-halfW, 0f, 0f), Vector3.forward, Vector3.up, Vector3.right, innerD, height);

        BuildShellAndColumns(staticBuilder, halfW, halfD, height);
        BuildNorthMotherboardWall(staticBuilder, cpuBuilder, north);
        BuildEastGpuWall(staticBuilder, fanGlowBuilder, fans, east);
        BuildSouthFansAndCablesWall(staticBuilder, fanGlowBuilder, fans, south);
        BuildWestServerOrdersWall(staticBuilder, fanGlowBuilder, fans, west);
        BuildCeilingRadiatorAndCables(staticBuilder, fanGlowBuilder, fans, innerW, innerD, height);

        m_StaticMesh = staticBuilder.ToMesh("PC Interior Static Hardware");
        m_CpuMesh = cpuBuilder.ToMesh("PC Interior CPU Core");
        m_FanGlowMesh = fanGlowBuilder.ToMesh("PC Interior Fan LED Halos");
        m_Fans = fans.ToArray();

        CreateMeshChild("Static Hardware Chassis", m_StaticMesh, m_StaticMaterials);
        CreateMeshChild("CPU Action Die", m_CpuMesh, new[] { m_CpuMat });
        CreateMeshChild("Fan Optical LED Halos", m_FanGlowMesh, new[] { m_FanGlowMat });

        m_LastDisplayedTempInt = int.MinValue;
        m_LastDisplayedRpmBucket = int.MinValue;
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

        var currentShader = LoadCustomShader("Shaders/DesktopHardwareCurrent", "DesktopAI/HardwareCurrent", unlit);
        var cpuShader = LoadCustomShader("Shaders/DesktopHardwareCpuCore", "DesktopAI/HardwareCpuCore", unlit);
        var fanGlowShader = LoadCustomShader("Shaders/DesktopHardwareFanGlow", "DesktopAI/HardwareFanGlow", unlit);
        var serverLedsShader = LoadCustomShader("Shaders/DesktopHardwareServerLeds", "DesktopAI/HardwareServerLeds", unlit);

        m_PcbTex = ComputerHardwareGeometry.CreatePcbTexture(512);
        m_BrushedTex = ComputerHardwareGeometry.CreateBrushedMetalTexture(256);
        m_CpuTex = ComputerHardwareGeometry.CreateCpuCircuitTexture(512);

        // Deep matte-black motherboard PCB & anodized chassis palette (Photo 1 & Photo 2).
        var matPcb = LitMaterial(lit, "Hardware Matte Black PCB", new Color(0.68f, 0.70f, 0.74f), 0.20f, 0.26f, m_PcbTex);
        EnableEmission(matPcb, new Color(0.002f, 0.003f, 0.004f));

        var matChassisDark = LitMaterial(lit, "Hardware Matte Black Chassis", new Color(0.018f, 0.020f, 0.024f), 0.45f, 0.34f, m_BrushedTex);
        EnableEmission(matChassisDark, new Color(0.001f, 0.0015f, 0.002f));

        var matHeatsinkBlack = LitMaterial(lit, "Hardware Anodized Black Heatsink", new Color(0.044f, 0.048f, 0.056f), 0.70f, 0.48f, m_BrushedTex);
        EnableEmission(matHeatsinkBlack, new Color(0.003f, 0.0035f, 0.0045f));

        var matMetalGunmetal = LitMaterial(lit, "Hardware Machined Gunmetal", new Color(0.15f, 0.165f, 0.185f), 0.84f, 0.58f, m_BrushedTex);
        EnableEmission(matMetalGunmetal, new Color(0.006f, 0.007f, 0.009f));

        var matAccentDim = UnlitMaterial(unlit, "Hardware Dim Accent Line", new Color(0.08f, 0.28f, 0.44f));
        var matAccentSubtle = UnlitMaterial(unlit, "Hardware Subtle Cyan Accent", new Color(0.14f, 0.52f, 0.72f));

        // Dark matte-black braided cables: zero constant base glow; only travelling electricity is luminous.
        m_CableMat = new Material(currentShader) { name = "Hardware Dark Power Cable", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_CableMat, "_BaseColor", new Color(0.012f, 0.014f, 0.018f, 1f));
        SetColor(m_CableMat, "_RimColor", new Color(0.030f, 0.036f, 0.044f, 1f));
        SetColor(m_CableMat, "_PulseColor", new Color(0.14f, 0.76f, 1f, 1f));
        SetColor(m_CableMat, "_SparkColor", new Color(0.84f, 0.98f, 1f, 1f));
        SetFloat(m_CableMat, "_GlowIntensity", 1.15f);
        SetFloat(m_CableMat, "_Speed", 0.78f);
        SetFloat(m_CableMat, "_PulseScale", 0.26f);
        SetFloat(m_CableMat, "_DashScale", 18.0f);
        SetFloat(m_CableMat, "_AmbientGlow", 0.0f);

        m_PatchMat = new Material(currentShader) { name = "Hardware Dark Patch & AIO Sleeve", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_PatchMat, "_BaseColor", new Color(0.014f, 0.016f, 0.020f, 1f));
        SetColor(m_PatchMat, "_RimColor", new Color(0.032f, 0.038f, 0.046f, 1f));
        SetColor(m_PatchMat, "_PulseColor", new Color(0.14f, 0.72f, 0.96f, 1f));
        SetColor(m_PatchMat, "_SparkColor", new Color(0.78f, 0.96f, 1f, 1f));
        SetFloat(m_PatchMat, "_GlowIntensity", 0.88f);
        SetFloat(m_PatchMat, "_Speed", 0.62f);
        SetFloat(m_PatchMat, "_PulseScale", 0.38f);
        SetFloat(m_PatchMat, "_DashScale", 22.0f);
        SetFloat(m_PatchMat, "_AmbientGlow", 0.0f);

        m_RamMat = new Material(currentShader) { name = "Hardware Dark RAM Bus Spine", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_RamMat, "_BaseColor", new Color(0.018f, 0.020f, 0.026f, 1f));
        SetColor(m_RamMat, "_RimColor", new Color(0.040f, 0.052f, 0.068f, 1f));
        SetColor(m_RamMat, "_PulseColor", new Color(0.14f, 0.62f, 0.88f, 1f));
        SetColor(m_RamMat, "_SparkColor", new Color(0.70f, 0.92f, 1f, 1f));
        SetFloat(m_RamMat, "_GlowIntensity", 0.58f);
        SetFloat(m_RamMat, "_Speed", 0.45f);
        SetFloat(m_RamMat, "_PulseScale", 0.42f);
        SetFloat(m_RamMat, "_DashScale", 16.0f);
        SetFloat(m_RamMat, "_AmbientGlow", 0.03f);

        var matServerLeds = new Material(serverLedsShader) { name = "Hardware Server LED Matrix", hideFlags = HideFlags.HideAndDontSave };
        SetColor(matServerLeds, "_PanelColor", new Color(0.014f, 0.016f, 0.020f, 1f));
        SetFloat(matServerLeds, "_Columns", 26f);
        SetFloat(matServerLeds, "_Rows", 4f);
        SetFloat(matServerLeds, "_Intensity", 0.58f);

        m_StaticMaterials = new[]
        {
            matPcb, matChassisDark, matHeatsinkBlack, matMetalGunmetal,
            matAccentDim, matAccentSubtle, m_CableMat, m_PatchMat,
            m_RamMat, matServerLeds
        };

        m_FanBladeMat = LitMaterial(lit, "Hardware Matte Black Fan Blades", new Color(0.028f, 0.032f, 0.038f), 0.50f, 0.48f, m_BrushedTex);
        EnableEmission(m_FanBladeMat, new Color(0.002f, 0.003f, 0.004f));

        m_CpuMat = new Material(cpuShader) { name = "Hardware CPU Socket Traces", hideFlags = HideFlags.HideAndDontSave };
        if (m_CpuMat.HasProperty("_MainTex"))
            m_CpuMat.SetTexture("_MainTex", m_CpuTex);
        SetFloat(m_CpuMat, "_Intensity", 0.45f);
        SetFloat(m_CpuMat, "_Speed", 0.55f);

        // Dim perimeter LED ring for black case / GPU / radiator fans (Photo 2 aesthetic).
        m_FanGlowMat = new Material(fanGlowShader) { name = "Hardware Dim Fan Perimeter Ring", hideFlags = HideFlags.HideAndDontSave };
        SetColor(m_FanGlowMat, "_GlowColor", new Color(0.14f, 0.58f, 0.94f, 1f));
        SetColor(m_FanGlowMat, "_HotspotColor", new Color(0.56f, 0.86f, 1f, 1f));
        SetFloat(m_FanGlowMat, "_Intensity", 0.30f);
        SetFloat(m_FanGlowMat, "_DiodeCount", 8f);
        SetFloat(m_FanGlowMat, "_RingRadius", 0.88f);

        return true;
    }

    static Shader LoadCustomShader(string resourcePath, string shaderName, Shader fallback)
    {
        var shader = Resources.Load<Shader>(resourcePath) ?? Shader.Find(shaderName);
        return shader != null ? shader : fallback;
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
            b.AddTube(SubCurrentCable, path, 0.10f, 8, CableTag(0.2f + i * 0.3f, true, 0.75f));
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

    /// <summary>
    /// North Wall (+Z): Dedicated Matte-Black ATX Motherboard Wall (inspired by Photo 1 ASUS ROG
    /// Strix + Photo 2 circular CPU LCD cooler) — sculpted I/O armor shroud, finned VRM heatsinks,
    /// CPU socket with live circular CPU Temperature LCD display and curving dark braided AIO tubes,
    /// 4 vertical black DDR5 RAM DIMMs, 3 reinforced PCIe slots, angled M.2/chipset armor plates,
    /// 24-pin ATX dark power loom, audio capacitors, and CMOS coin cell.
    /// </summary>
    void BuildNorthMotherboardWall(ComputerHardwareGeometry.MeshBuilder b,
        ComputerHardwareGeometry.MeshBuilder cpuBuilder, WallFrame w)
    {
        var s = Mathf.Min(w.width / 15.7f, w.height / 9.75f);
        var rot = w.Rotation;

        // Recessed outer motherboard mounting standoff border frame.
        b.AddBox(SubChassisDark, w.Point(0f, w.height - 0.30f, 0.14f), new Vector3(w.width - 1.2f, 0.44f, 0.28f), rot, 0.4f);
        b.AddBox(SubChassisDark, w.Point(0f, 0.24f, 0.14f), new Vector3(w.width - 1.2f, 0.44f, 0.28f), rot, 0.4f);

        // TOP-LEFT: Sculpted Matte-Black I/O Armor Shroud (Photo 1 signature angled hood).
        var ioX = -4.95f * s;
        var ioY = 6.95f * s;
        b.AddBox(SubChassisDark, w.Point(ioX, ioY, 0.24f), new Vector3(2.25f * s, 3.85f * s, 0.48f), rot, 0.4f);
        b.AddBox(SubHeatsinkBlack, w.Point(ioX + 0.18f * s, ioY + 0.08f * s, 0.49f),
            new Vector3(1.88f * s, 3.25f * s, 0.08f), rot, 0.6f);
        // Machined diagonal bevel ribs across the I/O cover.
        var diagRot = rot * Quaternion.Euler(0f, 0f, -32f);
        for (var rib = -2; rib <= 2; rib++)
        {
            b.AddBox(SubChassisDark, w.Point(ioX + 0.15f * s, ioY + rib * 0.48f * s, 0.54f),
                new Vector3(1.55f * s, 0.10f * s, 0.04f), diagRot, 0.8f);
        }
        // Very subtle thin dim accent hairline along the inner I/O shroud edge.
        b.AddBox(SubAccentDim, w.Point(ioX + 1.06f * s, ioY, 0.50f),
            new Vector3(0.04f * s, 2.85f * s, 0.03f), rot, 1f);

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

        // CENTER HERO: CPU SOCKET + CIRCULAR AIO COOLER WITH LIVE TEMPERATURE LCD (Photo 1 + Photo 2!).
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

        // Subtle dark animated CPU circuit trace field peeking from beneath the circular AIO cooler block.
        cpuBuilder.AddQuad(0, w.Point(cpuX, cpuY, 0.19f), w.right, w.up, socketSize * 0.88f, socketSize * 0.88f, w.inward, 1f, 1f);

        // 4 corner AIO mounting bracket arms & hex thumbscrews.
        for (var sx = -1; sx <= 1; sx += 2)
        for (var sy = -1; sy <= 1; sy += 2)
        {
            var armX = cpuX + sx * 1.42f * s;
            var armY = cpuY + sy * 1.42f * s;
            b.AddCylinder(SubMetalGunmetal, w.Point(armX, armY, 0.20f), w.inward, 0.11f * s, 0.14f, 6, false, true);
        }

        // Circular matte-black AIO cooler housing & gunmetal bezel (Photo 2 HydroShift II LCD!).
        b.AddCylinder(SubChassisDark, w.Point(cpuX, cpuY, 0.20f), w.inward, outerR, 0.36f, 32, false, true);
        b.AddCircularFrame(SubHeatsinkBlack, w.Point(cpuX, cpuY, 0.56f), w.right, w.up, w.inward,
            outerR, innerR, 0.10f, 32);
        b.AddCircularFrame(SubMetalGunmetal, w.Point(cpuX, cpuY, 0.60f), w.right, w.up, w.inward,
            outerR - 0.04f * s, outerR - 0.11f * s, 0.04f, 32);

        // Live World-Space CPU Temperature LCD Display recessed cleanly inside the circular bezel.
        BuildCpuTemperatureDisplay(w, cpuX, cpuY, 0.615f, innerR * 1.92f);

        // Two curving dark matte-black braided AIO liquid-cooling tubes sweeping up to the roof radiator (Photo 2!).
        for (var tube = 0; tube < 2; tube++)
        {
            var yOff = (tube == 0 ? 0.30f : -0.26f) * s;
            var start = w.Point(cpuX + outerR * 0.94f, cpuY + yOff, 0.44f);
            var c1 = w.Point(cpuX + (2.35f + tube * 0.28f) * s, cpuY + yOff + 0.25f * s, 0.84f);
            var c2 = w.Point(cpuX + (1.85f + tube * 0.42f) * s, w.height - 1.55f * s, 0.82f);
            var end = w.Point(cpuX + (1.25f + tube * 0.55f) * s, w.height - 0.24f, 0.44f);
            var aioPath = ComputerHardwareGeometry.BuildBezierPath(start, c1, c2, end, 18);
            b.AddTube(SubCurrentPatch, aioPath, 0.115f * s, 10, CableTag(0.15f + tube * 0.42f, tube == 0, 0.72f));
            b.AddCylinder(SubMetalGunmetal, start - w.right * (0.04f * s), w.right, 0.145f * s, 0.18f * s, 10, true, true);
        }

        // UPPER-RIGHT: 4 Vertical Matte-Black DDR5 RAM DIMM Slots (Photo 1 & Photo 2).
        for (var slot = 0; slot < 4; slot++)
        {
            var rx = (2.82f + slot * 0.64f) * s;
            AddRamModule(b, w, rx, 6.55f * s, 0.36f * s, 3.65f * s, false, slot * 0.24f);
            // Top & bottom RAM DIMM slot retention clips.
            b.AddBox(SubChassisDark, w.Point(rx, 8.50f * s, 0.22f), new Vector3(0.42f * s, 0.20f * s, 0.28f), rot, 0.8f);
            b.AddBox(SubChassisDark, w.Point(rx, 4.60f * s, 0.22f), new Vector3(0.42f * s, 0.20f * s, 0.28f), rot, 0.8f);
        }

        // FAR-RIGHT EDGE: 24-Pin ATX Main Power Header + Dark Braided Power Loom (luminous electricity only!).
        var atxX = 5.65f * s;
        var atxY = 5.85f * s;
        b.AddBox(SubChassisDark, w.Point(atxX, atxY, 0.24f), new Vector3(0.68f * s, 2.35f * s, 0.42f), rot, 0.6f);
        b.AddBox(SubMetalGunmetal, w.Point(atxX, atxY, 0.46f), new Vector3(0.56f * s, 2.20f * s, 0.04f), rot, 0.8f);
        for (var wire = 0; wire < 4; wire++)
        {
            var wy = atxY + (-0.75f + wire * 0.50f) * s;
            var p0 = w.Point(atxX + 0.10f * s, wy, 0.44f);
            var p1 = w.Point(atxX + 0.68f * s, wy, 0.78f);
            var p2 = w.Point(w.width * 0.5f - 0.85f, wy, 0.72f);
            var p3 = w.Point(w.width * 0.5f - 0.42f, wy, 0.36f);
            b.AddTube(SubCurrentCable, ComputerHardwareGeometry.BuildBezierPath(p0, p1, p2, p3, 12),
                0.088f * s, 9, CableTag(0.11f + wire * 0.23f, true, 0.95f));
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
            }, 0.082f * s, 0.18f, CableTag(0.35f + eps * 0.37f, false, 0.90f));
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
        // Horizontal lower M.2 SSD matte-black heatsink bar + subtle dim slash accent.
        b.AddBox(SubHeatsinkBlack, w.Point(2.55f * s, 0.96f * s, 0.26f), new Vector3(5.05f * s, 0.56f * s, 0.26f), rot, 0.6f);
        b.AddBox(SubAccentDim, w.Point(4.15f * s, 2.35f * s, 0.42f), new Vector3(1.15f * s, 0.04f * s, 0.02f),
            rot * Quaternion.Euler(0f, 0f, -38f), 1f);

        // Lower-right dark SATA/Front-Panel cable loom curving from the bottom-right motherboard edge.
        for (var c = 0; c < 2; c++)
        {
            var cy = (1.65f + c * 0.44f) * s;
            AddBentConduit(b, new[]
            {
                w.Point(5.28f * s, cy, 0.30f),
                w.Point(w.width * 0.5f - 0.50f, cy, 0.36f)
            }, 0.085f * s, 0.18f, CableTag(0.62f + c * 0.31f, true, 0.85f));
        }
    }

    /// <summary>
    /// Builds the circular World-Space CPU Temperature LCD Display mounted inside the circular
    /// AIO cooler bezel on the North Motherboard Wall (Photo 2 HydroShift II LCD style).
    /// Uses normal depth-tested UI rendering so desktop objects in front occlude it naturally.
    /// </summary>
    void BuildCpuTemperatureDisplay(WallFrame w, float x, float y, float depthInward, float worldDiameter)
    {
        var canvasGo = new GameObject("CPU Temp Display", typeof(RectTransform), typeof(Canvas))
        {
            hideFlags = HideFlags.DontSave,
            layer = gameObject.layer
        };
        canvasGo.transform.SetParent(m_Root.transform, false);
        canvasGo.transform.localPosition = w.Point(x, y, depthInward);
        // Unity WorldSpace Canvas front face points along -forward; orient forward into wall (-inward).
        canvasGo.transform.localRotation = Quaternion.LookRotation(-w.inward, w.up);

        const float pxSize = 420f;
        var scale = worldDiameter / pxSize;
        var rect = canvasGo.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(pxSize, pxSize);
        rect.localScale = new Vector3(scale, scale, scale);

        m_CpuTempCanvas = canvasGo.GetComponent<Canvas>();
        m_CpuTempCanvas.renderMode = RenderMode.WorldSpace;
        m_CpuTempCanvas.sortingOrder = 10;

        // Dim circular track ring + live temperature progress arc.
        var trackRect = DesktopUiStyle.Rect(rect, "Temp Ring Track", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, new Vector2(396f, 396f));
        DesktopUiStyle.Ring(trackRect, new Color(0.24f, 0.38f, 0.48f, 0.22f));

        var fillRect = DesktopUiStyle.Rect(rect, "Temp Ring Fill", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, new Vector2(396f, 396f));
        m_CpuTempRingFill = DesktopUiStyle.Ring(fillRect, TemperatureAccentColor(m_CpuTemperatureC));
        m_CpuTempRingFill.type = Image.Type.Filled;
        m_CpuTempRingFill.fillMethod = Image.FillMethod.Radial360;
        m_CpuTempRingFill.fillOrigin = (int)Image.Origin360.Top;
        m_CpuTempRingFill.fillClockwise = true;

        var title = DesktopWindow.Label(DesktopUiStyle.Rect(rect, "CPU Header",
            Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(0f, 94f), new Vector2(240f, 48f)),
            34, TextAnchor.MiddleCenter);
        title.font = DesktopUiStyle.TelemetryFont;
        title.text = "CPU TEMP";
        title.color = new Color(0.62f, 0.78f, 0.90f, 0.86f);
        title.raycastTarget = false;

        m_CpuTempText = DesktopWindow.Label(DesktopUiStyle.Rect(rect, "CPU Temperature Value",
            Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(0f, 6f), new Vector2(320f, 132f)),
            106, TextAnchor.MiddleCenter);
        m_CpuTempText.font = DesktopUiStyle.DisplayFont;
        m_CpuTempText.color = new Color(0.95f, 0.98f, 1f, 0.96f);
        m_CpuTempText.raycastTarget = false;

        m_CpuStatusText = DesktopWindow.Label(DesktopUiStyle.Rect(rect, "CPU Fan Status",
            Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(0f, -86f), new Vector2(310f, 44f)),
            26, TextAnchor.MiddleCenter);
        m_CpuStatusText.font = DesktopUiStyle.TelemetryFont;
        m_CpuStatusText.color = new Color(0.48f, 0.76f, 0.90f, 0.82f);
        m_CpuStatusText.raycastTarget = false;
    }

    /// <summary>
    /// East Wall (+X): Dedicated Flagship GPU Wall (inspired by Photo 2 ASUS ROG Astral RTX 5080)
    /// — colossal monolithic matte-black horizontal triple-fan graphics card with exposed dense
    /// heatsink fin arrays, horizontal heatpipes, alternating-spin black axial fans with dim outer
    /// rings, sleek top accent line, PCIe mounting bracket, and dark 16-pin power cables with
    /// travelling luminous electricity.
    /// </summary>
    void BuildEastGpuWall(ComputerHardwareGeometry.MeshBuilder b,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder,
        List<FanSpin> fans, WallFrame w)
    {
        var s = Mathf.Min(w.width / 15.7f, w.height / 9.75f);
        var rot = w.Rotation;

        var gpuY = 4.65f * s;
        var gpuW = 13.0f * s;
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

        // Diagonal armor accents & metallic hex bolts along top/bottom shroud edges.
        for (var i = -2; i <= 2; i++)
        {
            var bx = i * 2.65f * s;
            b.AddCylinder(SubMetalGunmetal, w.Point(bx, gpuY + gpuH * 0.5f - 0.34f * s, 0.71f),
                w.inward, 0.075f * s, 0.05f, 6, false, true);
            b.AddCylinder(SubMetalGunmetal, w.Point(bx, gpuY - gpuH * 0.5f + 0.34f * s, 0.71f),
                w.inward, 0.075f * s, 0.05f, 6, false, true);
        }

        // Sleek dim backlit hairline running along the top GPU shroud edge (Photo 2 RTX top strip).
        b.AddBox(SubAccentDim, w.Point(0f, gpuY + gpuH * 0.5f - 0.06f * s, 0.72f),
            new Vector3(gpuW - 0.90f * s, 0.05f * s, 0.03f), rot, 1f);
        b.AddBox(SubAccentSubtle, w.Point(-2.85f * s, gpuY + gpuH * 0.5f - 0.34f * s, 0.72f),
            new Vector3(2.45f * s, 0.06f * s, 0.03f), rot, 1f);

        // Left-side heavy gunmetal PCIe I/O Steel Mounting Bracket with exhaust slots.
        var ioBracketX = -gpuW * 0.5f - 0.24f * s;
        b.AddBox(SubMetalGunmetal, w.Point(ioBracketX, gpuY, 0.38f),
            new Vector3(0.32f * s, gpuH + 0.70f * s, 0.34f), rot, 0.6f);
        for (var vent = -3; vent <= 3; vent++)
        {
            b.AddBox(SubChassisDark, w.Point(ioBracketX, gpuY + vent * 0.55f * s, 0.56f),
                new Vector3(0.18f * s, 0.28f * s, 0.04f), rot, 0.8f);
        }

        // TRIPLE GIANT AXIAL-TECH MATTE-BLACK FANS (alternating CW / CCW / CW rotation, dim outer ring).
        var gpuFanSize = 3.55f * s;
        var gpuBore = gpuFanSize * 0.435f;
        var gpuFanXs = new[] { -3.82f * s, 0f, 3.82f * s };
        var gpuSpeeds = new[] { 162f, -174f, 162f };
        for (var i = 0; i < 3; i++)
        {
            AddCoolingFan(b, fanGlowBuilder, fans, w, gpuFanXs[i], gpuY, 0.56f,
                gpuFanSize, 0.34f, gpuBore, true, gpuSpeeds[i], true);
            // Machined octagonal gunmetal trim ring framing each GPU fan bore (Photo 2 ROG Astral detail).
            b.AddOctagonFrame(SubMetalGunmetal, w.Point(gpuFanXs[i], gpuY, 0.72f), w.right, w.up, w.inward,
                gpuBore + 0.14f * s, gpuBore + 0.02f * s, 0.05f);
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
                0.095f * s, 9, CableTag(0.14f + c * 0.23f, false, 1.0f));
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
            }, 0.055f * s, 0.14f, CableTag(0.45f + (lane + 3) * 0.13f, true, 0.75f));
        }
        // Dark anti-sag GPU support stand on lower-right.
        b.AddBox(SubHeatsinkBlack, w.Point(4.85f * s, 1.08f * s, 0.42f), new Vector3(0.44f * s, 1.98f * s, 0.34f), rot, 0.6f);
        b.AddBox(SubMetalGunmetal, w.Point(4.85f * s, 0.18f * s, 0.42f), new Vector3(0.88f * s, 0.22f * s, 0.44f), rot, 0.6f);
    }

    /// <summary>
    /// South Wall (-Z): Dedicated Fans & Cables Wall (inspired by Photo 2 Lian Li UNI FAN TL
    /// interlocking matte-black case fan stacks + clean dark stealth cable management) — twin
    /// 3-fan vertical black case fan columns flanking a central matte-black cable-routing spine
    /// with modular lower PSU ports and pure-black braided cables carrying luminous electricity.
    /// </summary>
    void BuildSouthFansAndCablesWall(ComputerHardwareGeometry.MeshBuilder b,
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
                    stackFanSize, 0.34f, stackBore, true, speed, true);
                // Brushed dark-gunmetal Lian Li style center hub cap disc.
                b.AddCylinder(SubMetalGunmetal, w.Point(fx, fanYs[i], 0.54f), w.inward, 0.22f * s, 0.04f, 14, false, true);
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

        // 3 Horizontal Matte-Black Rubberized Grommet & Cable-Comb Clamps organizing the vertical looms.
        var combYs = new[] { 3.15f * s, 5.45f * s, 7.65f * s };
        for (var k = 0; k < combYs.Length; k++)
        {
            b.AddBox(SubHeatsinkBlack, w.Point(0f, combYs[k], 0.56f), new Vector3(4.70f * s, 0.26f * s, 0.16f), rot, 0.6f);
            b.AddBox(SubMetalGunmetal, w.Point(0f, combYs[k], 0.65f), new Vector3(4.50f * s, 0.06f * s, 0.03f), rot, 0.8f);
        }

        // 6 Parallel Thick Matte-Black Braided Vertical Power Looms rising from modular PSU sockets to ceiling!
        for (var c = 0; c < 6; c++)
        {
            var cx = (-1.75f + c * 0.70f) * s;
            var sockY = (0.72f + (c & 1) * 0.44f) * s;
            // Modular PSU socket plug bezel.
            b.AddBox(SubMetalGunmetal, w.Point(cx, sockY, 0.62f), new Vector3(0.42f * s, 0.28f * s, 0.10f), rot, 0.8f);
            var loom = ComputerHardwareGeometry.BuildFilletedPath(new[]
            {
                w.Point(cx, sockY, 0.64f),
                w.Point(cx, sockY + 0.42f * s, 0.64f),
                w.Point(cx, 1.95f * s, 0.48f),
                w.Point(cx, w.height - 0.22f, 0.46f)
            }, 0.22f * s, 5);
            b.AddTube(SubCurrentCable, loom, 0.115f * s, 10, CableTag(0.08f + c * 0.17f, true, 1.0f));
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
            b.AddTube(SubCurrentPatch, ComputerHardwareGeometry.BuildBezierPath(p0, p1, p2, p3, 14),
                0.085f * s, 9, CableTag(0.27f + (side + 1) * 0.19f + tier * 0.31f, side > 0, 0.90f));
        }
    }

    /// <summary>
    /// West Wall (-X): Dedicated Server-Like Components + Visual Display of User Orders
    /// (seamlessly framing DesktopWallStatus's Wall Status Canvas inside a matte-black industrial
    /// server rack bay flanked by full-height black 42U server cabinets, blinking switch blades,
    /// compact spinning server cooling fans, and drooping dark catenary patch cables).
    /// </summary>
    void BuildWestServerOrdersWall(ComputerHardwareGeometry.MeshBuilder b,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder,
        List<FanSpin> fans, WallFrame w)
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

        // CENTER BAY: Clean Jet-Black Server Console Recess behind DesktopWallStatus (User Orders Display!).
        var recessW = (centerHalfW * 2f) - postW;
        var recessBot = 1.12f * s;
        var recessTop = 4.78f * s;
        b.AddBox(SubHeatsinkBlack, w.Point(0f, recessTop + 0.16f * s, 0.28f), new Vector3(recessW, 0.28f * s, 0.50f), rot, 0.5f);
        b.AddBox(SubHeatsinkBlack, w.Point(0f, recessBot - 0.14f * s, 0.28f), new Vector3(recessW, 0.26f * s, 0.50f), rot, 0.5f);
        b.AddBox(SubAccentDim, w.Point(0f, recessTop + 0.03f * s, 0.54f), new Vector3(recessW - 0.35f * s, 0.04f * s, 0.03f), rot, 1f);
        b.AddBox(SubAccentDim, w.Point(0f, recessBot - 0.02f * s, 0.54f), new Vector3(recessW - 0.35f * s, 0.04f * s, 0.03f), rot, 1f);

        // UPPER-CENTER SERVER BLADES (above User Orders Display): 1x5 Server Fan Blade + 2 Blinking Switch Blades!
        var fanBladeY = 5.65f * s;
        b.AddBox(SubChassisDark, w.Point(0f, fanBladeY, 0.24f), new Vector3(recessW - 0.10f * s, 1.18f * s, 0.24f), rot, 0.5f);
        var centerFanCell = 0.94f * s;
        for (var col = 0; col < 5; col++)
        {
            var fx = (-2.12f + col * 1.06f) * s;
            AddCoolingFan(b, fanGlowBuilder, fans, w, fx, fanBladeY, 0.50f,
                centerFanCell, 0.24f, centerFanCell * 0.43f, false, (col % 2 == 0 ? 195f : -190f) + col * 7f, true);
            b.AddCylinder(SubAccentSubtle, w.Point(fx, fanBladeY, 0.57f), w.inward, 0.08f * s, 0.03f, 10, false, true);
        }

        for (var blade = 0; blade < 2; blade++)
        {
            var by = (6.88f + blade * 1.02f) * s;
            b.AddBox(SubChassisDark, w.Point(0f, by, 0.38f), new Vector3(recessW - 0.10f * s, 0.84f * s, 0.38f), rot, 0.5f);
            b.AddQuad(SubServerLeds, w.Point(0f, by, 0.58f), w.right, w.up,
                recessW - 0.52f * s, 0.56f * s, w.inward, 1.3f, 1f, new Color32((byte)(48 + blade * 83), 255, 255, 255));
            b.AddBox(SubMetalGunmetal, w.Point(-(recessW * 0.5f - 0.16f * s), by, 0.58f),
                new Vector3(0.10f * s, 0.64f * s, 0.07f), rot, 0.8f);
            b.AddBox(SubMetalGunmetal, w.Point(recessW * 0.5f - 0.16f * s, by, 0.58f),
                new Vector3(0.10f * s, 0.64f * s, 0.07f), rot, 0.8f);
        }

        // LOWER-CENTER PATCH PANEL (below User Orders Display) + Drooping Jet-Black Data Patch Cables.
        b.AddBox(SubChassisDark, w.Point(0f, 0.66f * s, 0.36f), new Vector3(recessW - 0.12f * s, 0.64f * s, 0.36f), rot, 0.5f);
        b.AddQuad(SubServerLeds, w.Point(0f, 0.80f * s, 0.55f), w.right, w.up,
            recessW - 0.55f * s, 0.18f * s, w.inward, 1.4f, 0.5f, new Color32(190, 255, 255, 255));
        for (var c = 0; c < 4; c++)
        {
            var x0 = (-2.35f + c * 1.32f) * s;
            var x1 = x0 + 0.88f * s;
            var sag = (0.36f + (c & 1) * 0.12f) * s;
            var bulge = Mathf.Min(0.36f, (0.26f + (c & 1) * 0.08f) * s);
            var cat = ComputerHardwareGeometry.BuildCatenaryPath(
                w.Point(x0, 0.62f * s, 0.54f), w.Point(x1, 0.62f * s, 0.54f), sag, w.inward, bulge, 10);
            b.AddTube(SubCurrentPatch, cat, 0.052f * s, 8, CableTag(0.19f + c * 0.24f, (c & 1) == 0, 0.86f));
        }

        // LEFT & RIGHT FLANKING FULL-HEIGHT MATTE-BLACK SERVER RACK CABINETS!
        var sideRackW = (outerHalfW - centerHalfW) - postW;
        for (var side = -1; side <= 1; side += 2)
        {
            var rx = side * (centerHalfW + outerHalfW) * 0.5f;

            // Upper 3 stacked matte-black network switch blades with blinking emerald/cyan/amber LEDs.
            for (var blade = 0; blade < 3; blade++)
            {
                var by = (6.35f + blade * 0.88f) * s;
                b.AddBox(SubChassisDark, w.Point(rx, by, 0.38f), new Vector3(sideRackW - 0.08f * s, 0.72f * s, 0.38f), rot, 0.5f);
                b.AddQuad(SubServerLeds, w.Point(rx, by, 0.58f), w.right, w.up,
                    sideRackW - 0.42f * s, 0.48f * s, w.inward, 0.9f, 1f,
                    new Color32((byte)(110 + (side + 1) * 41 + blade * 29), 255, 255, 255));
                b.AddBox(SubMetalGunmetal, w.Point(rx - (sideRackW * 0.5f - 0.14f * s), by, 0.58f),
                    new Vector3(0.08f * s, 0.56f * s, 0.07f), rot, 0.8f);
                b.AddBox(SubMetalGunmetal, w.Point(rx + (sideRackW * 0.5f - 0.14f * s), by, 0.58f),
                    new Vector3(0.08f * s, 0.56f * s, 0.07f), rot, 0.8f);
            }

            // Mid-height 2 x 3 compact dark spinning server rack cooling fan module.
            var smallCell = Mathf.Min(0.84f * s, (sideRackW - 0.30f * s) / 3.15f);
            for (var row = 0; row < 2; row++)
            {
                var fy = (4.20f + row * (smallCell + 0.14f * s));
                for (var col = 0; col < 3; col++)
                {
                    var fx = rx + (-1 + col) * (smallCell + 0.08f * s);
                    AddCoolingFan(b, fanGlowBuilder, fans, w, fx, fy, 0.46f,
                        smallCell, 0.24f, smallCell * 0.43f, false,
                        (row == 0 ? 210f : -200f) + col * 10f, true);
                    b.AddCylinder(SubAccentSubtle, w.Point(fx, fy, 0.54f), w.inward, 0.07f * s, 0.03f, 10, false, true);
                }
            }

            // Lower-mid matte-black hot-swap RAID drive chassis with dim telemetry strip.
            b.AddBox(SubHeatsinkBlack, w.Point(rx, 3.05f * s, 0.40f), new Vector3(sideRackW - 0.10f * s, 0.78f * s, 0.36f), rot, 0.5f);
            b.AddBox(SubChassisDark, w.Point(rx, 3.05f * s, 0.59f), new Vector3(sideRackW - 0.40f * s, 0.48f * s, 0.04f), rot, 0.6f);
            b.AddBox(SubAccentDim, w.Point(rx, 3.05f * s, 0.62f), new Vector3(0.75f * s, 0.10f * s, 0.02f), rot, 1f);

            // Lower patch panel + 3 drooping jet-black catenary server cable bundles (luminous electricity only!).
            var patchY = 2.15f * s;
            b.AddBox(SubChassisDark, w.Point(rx, patchY, 0.40f), new Vector3(sideRackW - 0.10f * s, 0.54f * s, 0.36f), rot, 0.5f);
            b.AddQuad(SubServerLeds, w.Point(rx, patchY + 0.12f * s, 0.59f), w.right, w.up,
                sideRackW - 0.44f * s, 0.18f * s, w.inward, 0.8f, 0.5f, new Color32((byte)(215 + side * 19), 255, 255, 255));

            var cableSpan = sideRackW - 0.60f * s;
            for (var c = 0; c < 3; c++)
            {
                var x0 = rx - cableSpan * 0.48f + c * (cableSpan * 0.28f);
                var x1 = x0 + cableSpan * 0.34f;
                var sag = (0.68f + (c & 1) * 0.18f) * s;
                var bulge = Mathf.Min(0.40f, (0.30f + (c & 1) * 0.08f) * s);
                var cat = ComputerHardwareGeometry.BuildCatenaryPath(
                    w.Point(x0, patchY - 0.12f * s, 0.58f), w.Point(x1, patchY - 0.12f * s, 0.58f), sag, w.inward, bulge, 12);
                b.AddTube(SubCurrentPatch, cat, 0.055f * s, 8, CableTag((side + 1) * 0.25f + c * 0.23f, (c & 1) == 0, 0.90f));
            }

            // Bottom heavy matte-black storage cabinet drawer.
            b.AddBox(SubChassisDark, w.Point(rx, 0.86f * s, 0.38f), new Vector3(sideRackW - 0.12f * s, 0.88f * s, 0.34f), rot, 0.5f);
        }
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
            var bx = i * innerW * 0.26f;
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
                radFanSize, 0.38f, radFanSize * 0.435f, true, radSpeeds[i + 1], true);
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
        var highwayX = new[] { -5.20f * s, -4.55f * s, 4.55f * s, 5.20f * s };
        for (var i = 0; i < highwayX.Length; i++)
        {
            var hx = highwayX[i];
            AddBentConduit(b, new[]
            {
                new Vector3(hx, height - 0.32f, -innerD * 0.5f + 0.55f),
                new Vector3(hx, height - 0.32f, innerD * 0.5f - 0.55f)
            }, 0.12f * s, 0.25f, CableTag(0.11f + i * 0.24f, (i & 1) == 0, 0.96f));
        }

        for (var side = -1; side <= 1; side += 2)
        {
            var hz = side * 2.55f * s;
            AddBentConduit(b, new[]
            {
                new Vector3(-innerW * 0.5f + 0.55f, height - 0.42f, hz),
                new Vector3(innerW * 0.5f - 0.55f, height - 0.42f, hz)
            }, 0.105f * s, 0.25f, CableTag(0.62f + side * 0.21f, side > 0, 0.88f));
        }
    }

    /// <summary>
    /// Adds a sculpted matte-black cooling fan shroud to the static mesh, an optional dim perimeter
    /// LED halo quad, and spawns a lightweight spinning 3D black rotor sharing one of two cached meshes.
    /// </summary>
    void AddCoolingFan(ComputerHardwareGeometry.MeshBuilder staticBuilder,
        ComputerHardwareGeometry.MeshBuilder fanGlowBuilder, List<FanSpin> fans,
        WallFrame frame, float x, float y, float depthInward, float size, float depth,
        float boreRadius, bool nineBlades, float degreesPerSecond, bool addOpticalHalo)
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

        if (addOpticalHalo)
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
        var rotorRadius = boreRadius * 0.93f;
        rotor.transform.localScale = new Vector3(rotorRadius, rotorRadius, Mathf.Clamp(depth * 0.72f, 0.14f, 0.34f));

        rotor.GetComponent<MeshFilter>().sharedMesh = nineBlades ? m_LargeRotorMesh : m_SmallRotorMesh;
        var mr = rotor.GetComponent<MeshRenderer>();
        mr.sharedMaterial = m_FanBladeMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        fans.Add(new FanSpin { transform = rotor.transform, degreesPerSecond = degreesPerSecond });
    }

    void AddRamModule(ComputerHardwareGeometry.MeshBuilder b, WallFrame w, float x, float y,
        float width, float height, bool horizontal, float phase)
    {
        var rot = w.Rotation;
        // Matte-black anodized DDR5 heat spreader with dark gunmetal bevel.
        b.AddBox(SubHeatsinkBlack, w.Point(x, y, 0.16f), new Vector3(width, height, 0.24f), rot, 0.6f);
        b.AddBox(SubChassisDark, w.Point(x, y, 0.25f), new Vector3(width * 0.84f, height * 0.88f, 0.12f), rot, 0.6f);

        // Very thin dark spine light strip carrying subtle data pulses under load.
        var tag = CableTag(phase, true, 0.80f);
        if (horizontal)
        {
            var span = width * 0.44f;
            b.AddTube(SubCurrentRam, new List<Vector3>
            {
                w.Point(x - span, y, 0.31f),
                w.Point(x + span, y, 0.31f)
            }, height * 0.11f, 8, tag);
        }
        else
        {
            var span = height * 0.45f;
            b.AddTube(SubCurrentRam, new List<Vector3>
            {
                w.Point(x, y - span, 0.31f),
                w.Point(x, y + span, 0.31f)
            }, width * 0.12f, 8, tag);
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

    static Color32 CableTag(float phase01, bool forward, float weight01)
    {
        return new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Repeat(phase01, 1f) * 255f), 0, 255),
            (byte)(forward ? 255 : 0),
            (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(weight01) * 255f), 0, 255),
            255);
    }

    void Release()
    {
        if (m_Root != null)
            m_Root.SetActive(false);
        Dispose(m_Root);
        Dispose(m_StaticMesh);
        Dispose(m_CpuMesh);
        Dispose(m_FanGlowMesh);
        Dispose(m_LargeRotorMesh);
        Dispose(m_SmallRotorMesh);
        Dispose(m_PcbTex);
        Dispose(m_BrushedTex);
        Dispose(m_CpuTex);
        Dispose(m_FanBladeMat);
        Dispose(m_CpuMat);
        Dispose(m_FanGlowMat);
        if (m_StaticMaterials != null)
            foreach (var mat in m_StaticMaterials)
                Dispose(mat);

        m_Root = null;
        m_StaticMesh = null;
        m_CpuMesh = null;
        m_FanGlowMesh = null;
        m_LargeRotorMesh = null;
        m_SmallRotorMesh = null;
        m_PcbTex = null;
        m_BrushedTex = null;
        m_CpuTex = null;
        m_StaticMaterials = null;
        m_CableMat = null;
        m_PatchMat = null;
        m_RamMat = null;
        m_FanBladeMat = null;
        m_CpuMat = null;
        m_FanGlowMat = null;
        m_CpuTempCanvas = null;
        m_CpuTempRingFill = null;
        m_CpuTempText = null;
        m_CpuStatusText = null;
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
