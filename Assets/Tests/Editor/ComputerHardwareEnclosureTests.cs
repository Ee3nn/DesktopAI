using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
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
        Assert.That(fanCount, Is.EqualTo(12), "Only the GPU, intake stacks and roof radiator should spin.");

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
        var asyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;

        try
        {
            var eyePos = root.transform.position + Vector3.up * 1.75f;
            var views = new (string label, Vector3 lookDir)[]
            {
                ("North Motherboard & CPU Temp", new Vector3(0f, 0.25f, 1f)),
                ("East Fans & Cables", new Vector3(1f, 0.22f, 0f)),
                ("South GPU Wall", new Vector3(0f, 0.20f, -1f)),
                ("West Server I/O & User Orders", new Vector3(-1f, 0.22f, 0f)),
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
                var readable = 0;
                var luminanceSum = 0.0;
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    if (p.r > 180 && p.b > 180 && p.g < 70)
                        magenta++;
                    var luma = (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0;
                    if (luma > 0.40)
                        glowing++;
                    if (luma >= 0.045 && luma < 0.23)
                        readable++;
                    luminanceSum += luma;
                }

                var avgLuma = luminanceSum / pixels.Length;
                Assert.That(magenta, Is.Zero, $"{label} must contain no error-shader magenta pixels.");
                Assert.That(avgLuma, Is.InRange(0.06, 0.24), $"{label} should be dim, not black or washed out.");
                Assert.That(readable, Is.GreaterThan(pixels.Length * 0.4), $"{label} must retain detail on unlit hardware.");
                Assert.That(glowing, Is.GreaterThan(100), $"{label} must have distinct luminous highlights.");

                if (dir.z > 0.9f)
                {
                    var digits = root.transform.Find("CPU Temp Display/CPU Temperature Value");
                    var center = camera.WorldToScreenPoint(digits.position);
                    var bright = 0;
                    for (var y = -4; y <= 4; y++)
                    for (var x = -8; x <= 8; x++)
                    {
                        var p = image.GetPixel(Mathf.RoundToInt(center.x) + x, Mathf.RoundToInt(center.y) + y);
                        if (p.r > 0.65f && p.g > 0.7f && p.b > 0.7f)
                            bright++;
                    }
                    Assert.That(bright, Is.GreaterThan(8), "The LCD must render the digits, not just its bezel and title.");
                }
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            RenderTexture.active = previous;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(image);
            Object.Destroy(camera.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator LongCablesShowOnePacketThenGoDarkAndRestartIndependently()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;

        var ground = (Component)Object.FindFirstObjectByType(BoundaryType);
        var chassis = ground.transform.Find("Computer Hardware Enclosure/Static Hardware Chassis").GetComponent<MeshRenderer>();
        var cable = Array.Find(chassis.sharedMaterials, m => m.shader.name == "DesktopAI/HardwareCurrent");
        var phase = cable.GetFloat("_CurrentPhase");
        var activity = cable.GetFloat("_Activity");
        var layer = chassis.gameObject.layer;

        // Look down between the platform and the PCB to isolate two uninterrupted, room-length leads.
        const int size = 192;
        var camera = new GameObject("Cable Render Check").AddComponent<Camera>();
        camera.enabled = false;
        camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.orthographic = true;
        camera.orthographicSize = chassis.bounds.extents.z;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 0.98f;
        var center = chassis.bounds.center;
        camera.transform.SetPositionAndRotation(new Vector3(center.x, chassis.bounds.min.y + 1f, center.z),
            Quaternion.LookRotation(Vector3.down, Vector3.forward));
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var image = new Texture2D(size, size, TextureFormat.RGB24, false);
        var asyncCompilation = ShaderUtil.allowAsyncCompilation;
        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            chassis.gameObject.layer = 30;
            camera.targetTexture = target;
            var starts = new[] { new List<int>(), new List<int>() };
            var lastHead = new[] { -1, -1 };
            for (var frame = 0; frame < 40; frame++)
            {
                cable.SetFloat("_CurrentPhase", frame * 0.08f);
                cable.SetFloat("_Activity", frame < 20 ? 0f : 1f);
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                var pixels = image.GetPixels32();
                for (var side = 0; side < 2; side++)
                {
                    var tail = size;
                    var head = -1;
                    for (var y = 0; y < size; y++)
                    for (var x = side * size / 2; x < (side + 1) * size / 2; x++)
                    {
                        var p = pixels[y * size + x];
                        if (p.b < 90 || p.g < 65)
                            continue;
                        tail = Mathf.Min(tail, y);
                        head = y;
                        break;
                    }
                    // Sample the whole glow envelope, not gaps where the filament curls behind the sleeve.
                    Assert.That(head - tail, Is.LessThan(size / 4), $"Separated pulses on cable {side} at frame {frame}.");
                    if (head >= 0 && lastHead[side] >= 0)
                        Assert.That(head, Is.AtLeast(lastHead[side] - 1), "The head must not wrap while the tail is visible.");
                    if (head < 0 && lastHead[side] >= 0)
                        Assert.That(lastHead[side], Is.GreaterThan(size * 0.8f), "The packet must reach the far end.");
                    if (frame > 0 && head >= 0 && lastHead[side] < 0)
                    {
                        Assert.That(head, Is.LessThan(size * 0.2f), "Each packet must enter at the source.");
                        starts[side].Add(frame);
                    }
                    lastHead[side] = head;
                }
            }
            foreach (var times in starts)
                Assert.That(times.Count, Is.AtLeast(2), "A dark interval must separate successive packets.");
            Assert.That(starts[0][0], Is.Not.EqualTo(starts[1][0]), "Starts should be staggered.");
            Assert.That(starts[0][1] - starts[0][0], Is.Not.EqualTo(starts[1][1] - starts[1][0]),
                "Cables should travel at different rates, not just with a fixed offset.");
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            cable.SetFloat("_CurrentPhase", phase);
            cable.SetFloat("_Activity", activity);
            chassis.gameObject.layer = layer;
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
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
        foreach (var factor in new[] { new Vector3(1.25f, 1f, 0.9f), new Vector3(0.8f, 1f, 1.2f) })
        {
            ground.transform.localScale = Vector3.Scale(originalScale, factor);
            yield return null;
            yield return null;
            AssertEnclosure(ground, "Resized Ground");
            Assert.That(CountChildrenNamed(ground.transform, "Computer Hardware Enclosure"), Is.EqualTo(1));
        }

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
    public IEnumerator HardwareAmbienceDucksForDialogueAndRecoversWhenCleared()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return new WaitForSecondsRealtime(0.4f);
        var hudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
        var hud = (Component)Object.FindFirstObjectByType(hudType);
        var fans = hud.transform.Find("Cooling Fans").GetComponent<AudioSource>();
        var drive = hud.transform.Find("Drive Activity").GetComponent<AudioSource>();
        var music = hud.transform.Find("Background Music").GetComponent<AudioSource>();
        var idleFans = fans.volume;
        var idleDrive = drive.volume;
        var idleMusic = music.volume;
        Assert.That(Camera.main.GetComponent<AudioListener>().isActiveAndEnabled, Is.True);
        Assert.That(Mathf.Min(idleFans, idleDrive), Is.GreaterThan(0f));
        Assert.That(music.isPlaying && music.loop, Is.True);
        Assert.That(music.spatialBlend, Is.Zero, "Turning the headset must not pan the soundtrack.");
        Assert.That(idleMusic, Is.GreaterThan(0f));
        var playhead = music.timeSamples;

        DesktopTestAccess.Invoke(hudType, "SetDialogueSubtitle", hud, "Hi Agent, Could you help me organize my computer?");
        yield return new WaitForSecondsRealtime(0.4f);
        Assert.That(fans.volume, Is.LessThan(idleFans * 0.5f));
        Assert.That(drive.volume, Is.LessThan(idleDrive * 0.5f));
        Assert.That(music.volume, Is.LessThan(idleMusic * 0.5f));
        DesktopTestAccess.Invoke(hudType, "SetDialogueSubtitle", hud, string.Empty);
        yield return new WaitForSecondsRealtime(0.4f);
        Assert.That(fans.volume, Is.GreaterThan(idleFans * 0.9f));
        Assert.That(drive.volume, Is.GreaterThan(idleDrive * 0.9f));
        Assert.That(music.volume, Is.GreaterThan(idleMusic * 0.9f));
        Assert.That(music.timeSamples, Is.GreaterThan(playhead), "Dialogue should duck the loop, not reset it.");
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
        Assert.That(root.transform.Find("CPU Action Die"), Is.Null);
        Assert.That(cpuDisplay.GetComponentsInChildren<Image>(), Is.Empty, "No activity or progress gauges on the chip.");
        Assert.That(cpuDisplay.GetComponentsInChildren<Text>().Length, Is.EqualTo(2), "Only CPU and its temperature belong here.");
        Assert.That(cpuDisplay.Find("CPU Header").GetComponent<Text>().text, Is.EqualTo("CPU"));

        var rotor = root.transform.Find("Fan Rotor 0");
        Assert.That(rotor, Is.Not.Null);

        // Stand completely still first so CPU idles cool and fans spin slowly.
        for (var i = 0; i < 12; i++)
            yield return null;

        var idleTemp = (float)EnclosureType.GetProperty("cpuTemperatureC").GetValue(enclosure);
        var idleFanMult = (float)EnclosureType.GetProperty("fanSpeedMultiplier").GetValue(enclosure);
        var sources = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        var cooling = sources.Single(source => source.name == "Cooling Fans");
        var drive = sources.Single(source => source.name == "Drive Activity");
        Assert.That(cooling.isPlaying && cooling.loop && drive.isPlaying && drive.loop, Is.True);
        Assert.That(cooling.transform.position.x, Is.GreaterThan(drive.transform.position.x));
        var idlePitch = cooling.pitch;
        var idleText = (string)EnclosureType.GetProperty("displayedCpuTemperatureText").GetValue(enclosure);
        Assert.That(idleText, Is.EqualTo(Mathf.RoundToInt(idleTemp) + "°C"));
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
        Assert.That(cooling.pitch, Is.GreaterThan(idlePitch), "The sound should follow the same fan curve as the rotors.");
        Assert.That(activeDegPerSec, Is.GreaterThan(idleDegPerSec * 1.35f), "Physical fan rotors should spin measurably faster when active.");
        Assert.That(activeText, Is.EqualTo(Mathf.RoundToInt(activeTemp) + "°C"), "The LCD should track the live temperature.");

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

    static void AssertRackConnections(Transform root, Transform gpu)
    {
        Assert.That(root.Find("Rack Port Labels"), Is.Null);
        Assert.That(Array.Exists(root.GetComponentsInChildren<Text>(true),
            t => t.text is "2.4G" or "USB-A" or "USB-C" or "HDMI" or "DP"), Is.False);
        var chassis = root.Find("Static Hardware Chassis");
        var mesh = chassis.GetComponent<MeshFilter>().sharedMesh;
        var materials = chassis.GetComponent<MeshRenderer>().sharedMaterials;
        var vertices = mesh.vertices;
        var bezel = mesh.GetTriangles(Array.FindIndex(materials, m => m.name == "Hardware Ice Blue Bezel"));
        var west = float.MaxValue;
        foreach (var i in bezel)
            west = Mathf.Min(west, vertices[i].x);

        // Join the triangles of each separate rim, not the now-retired text labels.
        var rims = new List<HashSet<Vector3>>();
        for (var i = 0; i < bezel.Length; i += 3)
        {
            if (vertices[bezel[i]].x > west + 0.001f)
                continue;
            var rim = new HashSet<Vector3> { vertices[bezel[i]], vertices[bezel[i + 1]], vertices[bezel[i + 2]] };
            for (var j = rims.Count - 1; j >= 0; j--)
            {
                if (!rim.Overlaps(rims[j])) continue;
                rim.UnionWith(rims[j]);
                rims.RemoveAt(j);
            }
            rims.Add(rim);
        }
        var sockets = rims.ConvertAll(points =>
        {
            var bounds = new Bounds(points.First(), Vector3.zero);
            foreach (var p in points)
                bounds.Encapsulate(p);
            return (sides: points.Count / 2, bounds);
        });
        Assert.That(sockets.ConvertAll(p => p.sides), Is.EquivalentTo(new[] { 4, 4, 14, 14, 6, 5 }),
            "Two rectangular USB-A, two rounded USB-C, one double-chamfer HDMI and one single-chamfer DP.");
        var usbA = sockets.FindAll(p => p.sides == 4);
        var displayPort = sockets.Find(p => p.sides == 5).bounds;
        foreach (var display in sockets.FindAll(p => p.sides is 5 or 6))
        foreach (var usb in sockets.FindAll(p => p.sides is 4 or 14))
        {
            Assert.That(display.bounds.size.z, Is.GreaterThan(usb.bounds.size.z));
            Assert.That(display.bounds.size.y, Is.GreaterThan(usb.bounds.size.y));
        }
        var inlays = mesh.GetTriangles(Array.FindIndex(materials, m => m.shader.name == "DesktopAI/HardwareInlay"));
        var receivers = 0;
        foreach (var (_, socket) in usbA)
        {
            var tip = new Bounds(socket.center + Vector3.right * 0.38f, socket.size + Vector3.right * 0.18f);
            if (!Array.Exists(vertices, tip.Contains)) continue;
            receivers++;
            Assert.That(Array.Exists(inlays, i => tip.Contains(vertices[i])), Is.False, "Receiver should be unlit.");
        }
        Assert.That(receivers, Is.EqualTo(1));

        // The two ends of a continuous cable share a timing tag even across a corner.
        var tags = mesh.colors32;
        var uv = new List<Vector3>();
        mesh.GetUVs(0, uv);
        var onGpu = new HashSet<Color32>();
        var onRack = new HashSet<Color32>();
        var gpuDepth = gpu.localPosition.z;
        var socketEdge = bezel.Select(i => vertices[i]).Where(p => p.z < gpuDepth).Min(p => p.x);
        Assert.That(socketEdge - west, Is.GreaterThan(0.32f),
            "The beveled corner projects another 32 cm beyond the rack rims. Keep the GPU connector clear.");
        for (var sub = 0; sub < materials.Length; sub++)
        {
            if (materials[sub].shader.name != "DesktopAI/HardwareCurrent")
                continue;
            foreach (var i in mesh.GetTriangles(sub))
            {
                if (uv[i].z != 0f && uv[i].z != 1f)
                    continue;
                var p = vertices[i];
                if (p.x < 0f && Mathf.Abs(p.z - gpuDepth) < 0.3f)
                    onGpu.Add(tags[i]);
                if (Vector3.Distance(displayPort.center, p) < 0.5f)
                {
                    onRack.Add(tags[i]);
                    var radial = Vector3.ProjectOnPlane(p - displayPort.center, Vector3.right);
                    Assert.That(radial.magnitude, Is.GreaterThan(usbA[0].bounds.size.y * 0.25f),
                        "Display lead should be heavier than the thin rack patch cords.");
                }
            }
        }
        onGpu.IntersectWith(onRack);
        Assert.That(onGpu.Count, Is.EqualTo(1), "Exactly one DisplayPort cable should reach the GPU.");
    }

    static void AssertEnclosure(Component ground, string context)
    {
        Assert.That(ground, Is.Not.Null, context);
        var enclosure = ground.GetComponent(EnclosureType);
        Assert.That(enclosure, Is.Not.Null, $"{context}: AdaptivePlaneBoundary should attach ComputerHardwareEnclosure.");
        var root = (GameObject)EnclosureType.GetProperty("enclosureRoot").GetValue(enclosure);
        Assert.That(root, Is.Not.Null, $"{context}: Enclosure root should exist.");
        var cpu = root.transform.Find("CPU Temp Display");
        var gpu = root.transform.Find("GPU Edge Lettering");
        Assert.That(cpu.localPosition.z, Is.Positive, $"{context}: CPU should be on the north wall.");
        Assert.That(gpu.localPosition.z, Is.Negative, $"{context}: GPU should be on the south wall.");
        Assert.That(Vector3.Dot(cpu.forward, gpu.forward), Is.LessThan(-0.99f), "GPU and motherboard must face each other.");
        Assert.That(root.transform.Find("Fan Optical LED Halos").GetComponent<Renderer>().bounds.min.z,
            Is.GreaterThan(gpu.position.z + 0.5f), "GPU fans must have no LED rings.");
        Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty, $"{context}: Enclosure must not add colliders.");
        AssertRackConnections(root.transform, gpu);

        var renderers = root.GetComponentsInChildren<MeshRenderer>();
        var foundShaders = new HashSet<string>();
        var bounds = renderers[0].bounds;
        var gpuFans = 0;
        var roofFans = 0;
        var intakeFans = new int[2];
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
            if (!renderer.name.StartsWith("Fan Rotor ", StringComparison.Ordinal))
                continue;
            var isGpu = Vector3.Dot(renderer.transform.forward, ground.transform.forward) > 0.99f;
            Assert.That(renderer.sharedMaterial.IsKeywordEnabled("_EMISSION"), Is.EqualTo(!isGpu),
                $"{context}: Only GPU rotors should have unlit blades.");
            if (isGpu)
                gpuFans++;
            else if (Vector3.Dot(renderer.transform.forward, -ground.transform.right) > 0.99f)
                intakeFans[renderer.transform.localPosition.z < 0f ? 0 : 1]++;
            else if (Vector3.Dot(renderer.transform.forward, -ground.transform.up) > 0.99f)
                roofFans++;
            else
                Assert.Fail($"{context}: Server rack sockets must not have cooling rotors.");
        }

        Assert.That(gpuFans, Is.EqualTo(3));
        Assert.That(intakeFans, Is.EqualTo(new[] { 3, 3 }), "Two vertical intake stacks should flank the east cable run.");
        Assert.That(roofFans, Is.EqualTo(3));
        Assert.That(foundShaders, Does.Contain("DesktopAI/HardwareCurrent"), context);
        Assert.That(foundShaders, Does.Contain("DesktopAI/HardwareInlay"), context);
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
