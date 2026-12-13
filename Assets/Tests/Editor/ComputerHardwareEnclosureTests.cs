using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class ComputerHardwareEnclosureTests
{
    static readonly Type BoundaryType = Type.GetType("AdaptivePlaneBoundary, Assembly-CSharp", true);
    static readonly Type EnclosureType = Type.GetType("ComputerHardwareEnclosure, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (Application.isPlaying)
            yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator MainScenesAndNestedFolderRoomsBuildDarkHardwareEnclosureWithoutTouchingSkybox()
    {
        yield return new EnterPlayMode();
        foreach (var sceneName in new[] { "tutorial", "level one", "level two", "level three" })
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/{sceneName}.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var skybox = RenderSettings.skybox;
            Assert.That(skybox, Is.Not.Null, $"{sceneName} should keep its skybox reference intact.");
            var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
            AssertEnclosure(ground, sceneName);

            if (sceneName != "level one")
                continue;

            var navigator = (Component)Object.FindFirstObjectByType(NavigatorType);
            Component schoolwork = null;
            foreach (Component folder in Object.FindObjectsByType(FolderType, FindObjectsSortMode.None))
                if (folder.name == "Schoolwork")
                    schoolwork = folder;
            Assert.That(schoolwork, Is.Not.Null);
            DesktopTestAccess.Invoke(NavigatorType, "Enter", navigator, schoolwork);
            var deadline = Time.unscaledTime + 10f;
            while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(navigator) && Time.unscaledTime < deadline)
                yield return null;
            yield return null;

            AssertEnclosure((Component)Object.FindFirstObjectByType(BoundaryType), "Nested Schoolwork Folder");
            Assert.That(RenderSettings.skybox, Is.SameAs(skybox));
        }
    }

    [UnityTest]
    public IEnumerator FansSpinAndAllFourWallsPlusRoofRenderDarkWithGlowingComponents()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;

        var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
        var enclosure = ground.GetComponent(EnclosureType);
        Assert.That(enclosure, Is.Not.Null);

        var root = (GameObject)EnclosureType.GetProperty("enclosureRoot").GetValue(enclosure);
        var fanCount = (int)EnclosureType.GetProperty("spinningFanCount").GetValue(enclosure);
        Assert.That(fanCount, Is.GreaterThanOrEqualTo(25), "Should build GPU, server rack, PSU, and ceiling fans.");

        var rotor0 = root.transform.Find("Fan Rotor 0");
        var rotor1 = root.transform.Find("Fan Rotor 1");
        Assert.That(rotor0, Is.Not.Null);
        Assert.That(rotor1, Is.Not.Null);
        var before0 = rotor0.localRotation;
        var before1 = rotor1.localRotation;

        for (var f = 0; f < 5; f++)
            yield return null;

        Assert.That(Quaternion.Angle(before0, rotor0.localRotation), Is.GreaterThan(0.1f), "Fan 0 must spin in PlayMode.");
        Assert.That(Quaternion.Angle(before1, rotor1.localRotation), Is.GreaterThan(0.1f), "Fan 1 must spin in PlayMode.");

        var camera = new GameObject("Enclosure Render Check Camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.fieldOfView = 70f;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 60f;
        var target = new RenderTexture(320, 180, 24);
        var image = new Texture2D(320, 180, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        camera.targetTexture = target;

        try
        {
            var eyePos = new Vector3(0f, 1.75f, 0f);
            var views = new (string label, Vector3 lookDir)[]
            {
                ("North Motherboard & CPU Temp", new Vector3(0f, 0.25f, 1f)),
                ("East GPU Wall", new Vector3(1f, 0.22f, 0f)),
                ("South Fans & Cables", new Vector3(0f, 0.20f, -1f)),
                ("West Server & User Orders", new Vector3(-1f, 0.22f, 0f)),
                ("Overhead Roof Radiator", new Vector3(0f, 1f, 0.08f))
            };

            foreach (var (label, dir) in views)
            {
                camera.transform.position = eyePos;
                camera.transform.rotation = Quaternion.LookRotation(dir.normalized,
                    Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up);
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();

                var pixels = image.GetPixels32();
                var magenta = 0;
                var glowing = 0;
                var luminanceSum = 0.0;
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    if (p.r > 180 && p.b > 180 && p.g < 70)
                        magenta++;
                    if (p.b > 95 || p.g > 95 || p.r > 120)
                        glowing++;
                    luminanceSum += (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0;
                }

                var avgLuma = luminanceSum / pixels.Length;
                Assert.That(magenta, Is.Zero, $"{label} must contain no error-shader magenta pixels.");
                Assert.That(avgLuma, Is.InRange(0.008, 0.24), $"{label} should look matte black and dark, not washed out.");
                Assert.That(glowing, Is.GreaterThan(25), $"{label} should display dim fan lights, CPU display, or electric pulses.");
            }
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(image);
            Object.Destroy(camera.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator ResizingAndDisablingCleanlyRestoresLightingAndAvoidsDuplicates()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;

        var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
        var enclosure = (Behaviour)ground.GetComponent(EnclosureType);
        var originalScale = ground.transform.localScale;
        ground.transform.localScale = new Vector3(originalScale.x * 1.25f, originalScale.y, originalScale.z * 0.9f);
        yield return null;
        yield return null;

        AssertEnclosure(ground, "Resized Ground");
        Assert.That(CountChildrenNamed(ground.transform, "Computer Hardware Enclosure"), Is.EqualTo(1));

        enclosure.enabled = false;
        yield return null;
        Assert.That(ground.transform.Find("Computer Hardware Enclosure"), Is.Null);
        Assert.That(RenderSettings.fog, Is.False, "Disabling the enclosure should restore original scene fog state.");

        enclosure.enabled = true;
        yield return null;
        yield return null;
        Assert.That(CountChildrenNamed(ground.transform, "Computer Hardware Enclosure"), Is.EqualTo(1));
        Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight));
    }

    [UnityTest]
    public IEnumerator PlayerCannotEnterHardwareWallsFromAnyDirection()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;

        var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
        var floorBounds = ground.GetComponent<Renderer>().bounds;
        var rig = Camera.main.transform.root;

        foreach (var push in new[]
        {
            new Vector3(0f, 0f, -20f),
            new Vector3(0f, 0f, 20f),
            new Vector3(-20f, 0f, 0f),
            new Vector3(20f, 0f, 0f)
        })
        {
            rig.position += push;
            yield return null;
            var camPos = Camera.main.transform.position;
            Assert.That(camPos.x, Is.InRange(floorBounds.min.x + 0.20f, floorBounds.max.x - 0.20f));
            Assert.That(camPos.z, Is.InRange(floorBounds.min.z + 0.20f, floorBounds.max.z - 0.20f));
        }
    }

    [UnityTest]
    public IEnumerator CpuTemperatureDisplayAndFanSpeedReactToPlayerActions()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;

        var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
        var enclosure = ground.GetComponent(EnclosureType);
        var root = (GameObject)EnclosureType.GetProperty("enclosureRoot").GetValue(enclosure);
        var cpuDisplay = root.transform.Find("CPU Temp Display");
        Assert.That(cpuDisplay, Is.Not.Null, "North Motherboard CPU should mount a live CPU Temp Display.");

        var rotor = root.transform.Find("Fan Rotor 0");
        Assert.That(rotor, Is.Not.Null);

        // Stand completely still first so CPU idles cool and fans spin slowly.
        for (var i = 0; i < 12; i++)
            yield return null;

        var idleTemp = (float)EnclosureType.GetProperty("cpuTemperatureC").GetValue(enclosure);
        var idleFanMult = (float)EnclosureType.GetProperty("fanSpeedMultiplier").GetValue(enclosure);
        var idleText = (string)EnclosureType.GetProperty("displayedCpuTemperatureText").GetValue(enclosure);
        Assert.That(idleText, Does.EndWith("°C"));
        Assert.That(idleTemp, Is.InRange(34f, 41f), "Standing still should keep CPU cool around idle baseline.");
        Assert.That(idleFanMult, Is.LessThan(0.45f), "Fans should turn slowly while the player stands still.");

        var idleAngle = 0f;
        var idlePrev = rotor.localRotation;
        var idleTimeStart = Time.unscaledTime;
        for (var i = 0; i < 6; i++)
        {
            yield return null;
            var curr = rotor.localRotation;
            idleAngle += Quaternion.Angle(idlePrev, curr);
            idlePrev = curr;
        }
        var idleDegPerSec = idleAngle / Mathf.Max(0.001f, Time.unscaledTime - idleTimeStart);

        // Simulate active player movement, turning, and object interaction.
        var rig = Camera.main.transform.root;
        var registerAction = EnclosureType.GetMethod("RegisterPlayerAction");
        Assert.That(registerAction, Is.Not.Null);

        var startPos = rig.position;
        var activeDeadline = Time.unscaledTime + 1.2f;
        var step = 0;
        while (Time.unscaledTime < activeDeadline)
        {
            step++;
            var angle = step * 0.25f;
            rig.position = startPos + new Vector3(Mathf.Sin(angle) * 0.9f, 0f, Mathf.Cos(angle) * 0.9f);
            rig.Rotate(0f, 14f, 0f, Space.World);
            if (step % 4 == 0)
                registerAction.Invoke(enclosure, new object[] { 0.7f });
            yield return null;
        }

        var activeTemp = (float)EnclosureType.GetProperty("cpuTemperatureC").GetValue(enclosure);
        var activeFanMult = (float)EnclosureType.GetProperty("fanSpeedMultiplier").GetValue(enclosure);
        var activeText = (string)EnclosureType.GetProperty("displayedCpuTemperatureText").GetValue(enclosure);

        var activeAngle = 0f;
        var activePrev = rotor.localRotation;
        var activeTimeStart = Time.unscaledTime;
        for (var i = 0; i < 6; i++)
        {
            yield return null;
            var curr = rotor.localRotation;
            activeAngle += Quaternion.Angle(activePrev, curr);
            activePrev = curr;
        }
        var activeDegPerSec = activeAngle / Mathf.Max(0.001f, Time.unscaledTime - activeTimeStart);

        Assert.That(activeTemp, Is.GreaterThan(idleTemp + 4f), "Player actions should raise CPU temperature.");
        Assert.That(activeFanMult, Is.GreaterThan(idleFanMult * 1.5f), "Player actions should ramp fan speed multiplier.");
        Assert.That(activeDegPerSec, Is.GreaterThan(idleDegPerSec * 1.35f), "Physical fan rotors should spin measurably faster when active.");
        Assert.That(activeText, Is.Not.EqualTo(idleText), "Live CPU Temp Display text should update as temperature rises.");

        // Stand still again and confirm CPU cools and fans throttle back down.
        var coolDeadline = Time.unscaledTime + 1.8f;
        while (Time.unscaledTime < coolDeadline)
            yield return null;

        var cooledTemp = (float)EnclosureType.GetProperty("cpuTemperatureC").GetValue(enclosure);
        var cooledFanMult = (float)EnclosureType.GetProperty("fanSpeedMultiplier").GetValue(enclosure);
        Assert.That(cooledTemp, Is.LessThan(activeTemp - 1.5f), "CPU should cool down after player stops acting.");
        Assert.That(cooledFanMult, Is.LessThan(activeFanMult - 0.1f), "Fan speed should slow back down when idle.");
    }

    static int CountChildrenNamed(Transform parent, string name)
    {
        var count = 0;
        for (var i = 0; i < parent.childCount; i++)
            if (parent.GetChild(i).name == name)
                count++;
        return count;
    }

    static void AssertEnclosure(Component ground, string context)
    {
        Assert.That(ground, Is.Not.Null, context);
        var enclosure = ground.GetComponent(EnclosureType);
        Assert.That(enclosure, Is.Not.Null, $"{context}: AdaptivePlaneBoundary should attach ComputerHardwareEnclosure.");
        var root = (GameObject)EnclosureType.GetProperty("enclosureRoot").GetValue(enclosure);
        Assert.That(root, Is.Not.Null, $"{context}: Enclosure root should exist.");
        Assert.That(root.transform.Find("CPU Temp Display"), Is.Not.Null, $"{context}: North CPU should have a temperature display.");
        Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty, $"{context}: Enclosure must not add colliders.");

        var renderers = root.GetComponentsInChildren<MeshRenderer>();
        Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(28), $"{context}: Should render static chassis, CPU, fan halos, and spinning rotors.");

        var foundShaders = new HashSet<string>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
        {
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), context);
            bounds.Encapsulate(renderer.bounds);
            foreach (var mat in renderer.sharedMaterials)
            {
                Assert.That(mat, Is.Not.Null, context);
                Assert.That(mat.shader, Is.Not.Null, context);
                Assert.That(mat.shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"), $"{context}: Shader error on {mat.name}");
                foundShaders.Add(mat.shader.name);
            }
        }

        Assert.That(foundShaders, Does.Contain("DesktopAI/HardwareCurrent"), context);
        Assert.That(foundShaders, Does.Contain("DesktopAI/HardwareCpuCore"), context);
        Assert.That(foundShaders, Does.Contain("DesktopAI/HardwareFanGlow"), context);
        Assert.That(foundShaders, Does.Contain("DesktopAI/HardwareServerLeds"), context);

        var floorBounds = ground.GetComponent<Renderer>().bounds;
        Assert.That(bounds.min.x, Is.LessThan(floorBounds.min.x - 1.2f), $"{context}: West wall encloses well outside floor.");
        Assert.That(bounds.max.x, Is.GreaterThan(floorBounds.max.x + 1.2f), $"{context}: East wall encloses well outside floor.");
        Assert.That(bounds.min.z, Is.LessThan(floorBounds.min.z - 1.2f), $"{context}: South wall encloses well outside floor.");
        Assert.That(bounds.max.z, Is.GreaterThan(floorBounds.max.z + 1.2f), $"{context}: North wall encloses well outside floor.");
        Assert.That(bounds.max.y, Is.GreaterThan(floorBounds.max.y + 7.5f), $"{context}: Roof encloses high above floor.");
        Assert.That(bounds.min.y, Is.LessThan(floorBounds.min.y - 1.5f), $"{context}: Sub-floor seals below platform.");

        // Ensure NO hardware vertex on any wall, fan, grille, rack, or cable protrudes into the playable floor volume.
        const float safetyMargin = 0.30f;
        var minX = floorBounds.min.x - safetyMargin;
        var maxX = floorBounds.max.x + safetyMargin;
        var minZ = floorBounds.min.z - safetyMargin;
        var maxZ = floorBounds.max.z + safetyMargin;
        var floorY = floorBounds.max.y - 0.05f;
        var ceilingClearY = floorBounds.max.y + 7.2f;

        foreach (var renderer in renderers)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var verts = mesh.vertices;
            var l2w = renderer.transform.localToWorldMatrix;
            for (var i = 0; i < verts.Length; i++)
            {
                var wp = l2w.MultiplyPoint3x4(verts[i]);
                if (wp.y > floorY && wp.y < ceilingClearY)
                {
                    var insidePlayableXZ = wp.x > minX && wp.x < maxX && wp.z > minZ && wp.z < maxZ;
                    Assert.That(insidePlayableXZ, Is.False,
                        $"{context}: Hardware mesh '{renderer.name}' vertex at {wp} intrudes into playable floor clearance.");
                }
            }
        }
    }
}
