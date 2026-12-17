using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class DesktopWallStatusTests
{
    static readonly Type StatusType = Type.GetType("DesktopWallStatus, Assembly-CSharp", true);
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    Component m_Hud;
    Component m_Navigator;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Hud = (Component)Object.FindFirstObjectByType(HudType);
        m_Navigator = m_Hud.GetComponent(NavigatorType);
    }

    [UnityTearDown]
    public IEnumerator TearDown() { yield return new ExitPlayMode(); }

    static Transform Panel()
    {
        var status = (Component)Object.FindFirstObjectByType(StatusType);
        Assert.That(status, Is.Not.Null);
        var panel = status.transform.Find("Boundary West/Wall Status Canvas");
        Assert.That(panel, Is.Not.Null);
        return panel;
    }

    [UnityTest]
    public IEnumerator DisplayIsFramelessFixedOnLeftWallAndAboveEyeLevel()
    {
        var panel = Panel();
        var floor = panel.parent.parent;
        var bounds = floor.GetComponent<MeshFilter>().sharedMesh.bounds;
        var floorPoint = floor.TransformPoint(new Vector3(bounds.min.x, bounds.max.y, bounds.center.z));
        Assert.That(panel.parent.name, Is.EqualTo("Boundary West"));
        Assert.That(Vector3.Dot(panel.position - floorPoint, floor.right), Is.EqualTo(0.05f).Within(0.001f));
        Assert.That(Vector3.Dot(panel.position - floorPoint, floor.forward), Is.EqualTo(0f).Within(0.001f));
        Assert.That(Vector3.Dot(-panel.forward, floor.right), Is.GreaterThan(0.999f));
        Assert.That(panel.position.y, Is.GreaterThanOrEqualTo(Camera.main.transform.position.y + 0.3f));
        Assert.That(panel.GetComponent<Canvas>().enabled, Is.True);
        Assert.That(panel.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.WorldSpace));
        Assert.That(panel.GetComponentsInChildren<Button>(), Is.Empty);
        Assert.That(panel.GetComponentsInChildren<Collider>(), Is.Empty);
        var background = panel.Find("Background");
        Assert.That(background.GetComponent<Image>(), Is.Null);
        Assert.That(background.Find("Panel Border"), Is.Null);
        foreach (var graphic in panel.GetComponentsInChildren<Graphic>())
        {
            Assert.That(graphic.raycastTarget, Is.False);
            Assert.That(graphic.material.shader.name, Is.EqualTo("UI/NoZTest"));
        }
        Assert.That(panel.Find("Current Path").GetComponent<Text>().text, Is.EqualTo("DESKTOP"));
        Assert.That(panel.Find("Token Ring/Percentage").GetComponent<Text>().text, Is.EqualTo("100%"));
        var position = panel.position;
        var rotation = panel.rotation;
        Camera.main.transform.root.SetPositionAndRotation(new Vector3(1f, 0f, 1f), Quaternion.Euler(0f, 70f, 0f));
        yield return null;
        yield return null;
        Assert.That(Vector3.Distance(panel.position, position), Is.LessThan(0.001f));
        Assert.That(Quaternion.Angle(panel.rotation, rotation), Is.LessThan(0.001f));
        Assert.That(panel.IsChildOf(Camera.main.transform), Is.False);
    }

    [UnityTest]
    public IEnumerator RingUsesTenThousandTokenBudgetAndCorrectFillAtEveryLevel()
    {
        var panel = Panel();
        var ring = panel.Find("Token Ring/Fill").GetComponent<Image>();
        var percentage = panel.Find("Token Ring/Percentage").GetComponent<Text>();
        var count = panel.Find("Token Count").GetComponent<Text>();
        foreach (var remaining in new[] { 10000, 7500, 5000, 2500, 0, -50, 20000 })
        {
            DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, remaining);
            yield return null;
            var fraction = Mathf.Clamp01(remaining / 10000f);
            Assert.That(ring.fillAmount, Is.EqualTo(fraction).Within(0.0001f));
            Assert.That(panel.Find("Budget Track/Bar Fill").GetComponent<Image>().fillAmount, Is.EqualTo(fraction).Within(0.0001f));
            Assert.That(percentage.text, Is.EqualTo(Mathf.RoundToInt(fraction * 100f) + "%"));
            Assert.That(count.text, Is.EqualTo($"{Mathf.Clamp(remaining, 0, 10000):N0}  /  {10000:N0}"));
            Assert.That(ring.type, Is.EqualTo(Image.Type.Filled));
            Assert.That(ring.fillMethod, Is.EqualTo(Image.FillMethod.Radial360));
            Assert.That(ring.rectTransform.rect.width, Is.EqualTo(ring.rectTransform.rect.height));
            Assert.That(ring.color.a, Is.LessThan(1f));
        }
    }

    [UnityTest]
    public IEnumerator RingAndPathRenderClearlyFromInsideTheRoom()
    {
        var panel = Panel();
        var graphics = panel.GetComponentsInChildren<Transform>();
        var layers = new int[graphics.Length];
        for (var i = 0; i < graphics.Length; i++)
        {
            layers[i] = graphics[i].gameObject.layer;
            graphics[i].gameObject.layer = 30;
        }
        var camera = new GameObject("Wall Status Render Test").AddComponent<Camera>();
        camera.enabled = false;
        camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.18f, 0.24f, 0.3f);
        camera.transform.position = panel.position - panel.forward * 6f - panel.up * 0.35f;
        camera.transform.rotation = Quaternion.LookRotation(
            panel.position + panel.up * 0.48f - camera.transform.position, panel.up);
        var target = new RenderTexture(1200, 700, 24);
        var image = new Texture2D(1200, 700, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        var previous = RenderTexture.active;
        try
        {
            var fullRingPixels = 0;
            foreach (var tokens in new[] { 10000, 5000, 0 })
            {
                DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, tokens);
                yield return null;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                var ringPixels = CountPixels(camera, image,
                    panel.Find("Token Ring").GetComponent<RectTransform>(),
                    color => color.g > 0.5f && color.g > color.r + 0.15f);
                if (tokens == 10000)
                {
                    fullRingPixels = ringPixels;
                    Assert.That(fullRingPixels, Is.GreaterThan(150), "The ring must be visible from inside the room.");
                }
                else if (tokens == 5000)
                    Assert.That(ringPixels / (float)fullRingPixels, Is.InRange(0.42f, 0.58f));
                else
                    Assert.That(ringPixels, Is.EqualTo(0), "An empty budget must have no cyan fill.");
                Assert.That(CountPixels(camera, image, panel.Find("Token Count").GetComponent<RectTransform>(),
                    color => Mathf.Max(color.r, color.g) > 0.75f), Is.GreaterThan(100), "Budget digits must be visible.");
                foreach (var label in new[] { "Current Path", "Token Ring/Percentage" })
                    Assert.That(CountPixels(camera, image, panel.Find(label).GetComponent<RectTransform>(),
                        color => Mathf.Min(color.r, Mathf.Min(color.g, color.b)) > 0.7f),
                        Is.GreaterThan(60), label + " must contain visible text, not just a populated Text component.");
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
            for (var i = 0; i < graphics.Length; i++)
                graphics[i].gameObject.layer = layers[i];
        }
    }

    static int CountPixels(Camera camera, Texture2D image, RectTransform rect, Func<Color, bool> matches)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        var min = new Vector2(image.width, image.height);
        var max = Vector2.zero;
        foreach (var corner in corners)
        {
            var screen = (Vector2)camera.WorldToScreenPoint(corner);
            min = Vector2.Min(min, screen);
            max = Vector2.Max(max, screen);
        }
        var count = 0;
        for (var y = Mathf.Max(0, Mathf.CeilToInt(min.y)); y < Mathf.Min(image.height, Mathf.FloorToInt(max.y)); y++)
            for (var x = Mathf.Max(0, Mathf.CeilToInt(min.x)); x < Mathf.Min(image.width, Mathf.FloorToInt(max.x)); x++)
                if (matches(image.GetPixel(x, y))) count++;
        return count;
    }

    [UnityTest]
    public IEnumerator LevelTwoLoadsWithTheSameEnvironmentAndSharedInventory()
    {
        var skybox = RenderSettings.skybox;
        var originalFloor = Panel().parent.parent.GetComponent<Renderer>();
        var bounds = originalFloor.bounds;
        var material = originalFloor.sharedMaterial;
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return null;
        var panel = Panel();
        var ground = panel.parent.parent;
        Assert.That(Camera.main, Is.Not.Null);
        Assert.That(Camera.main.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>(), Is.Not.Null);
        Assert.That(skybox, Is.Not.Null);
        Assert.That(RenderSettings.skybox, Is.SameAs(skybox));
        Assert.That(ground.GetComponent<Renderer>().bounds, Is.EqualTo(bounds));
        Assert.That(ground.GetComponent<Renderer>().sharedMaterial, Is.SameAs(material));
        foreach (var side in new[] { "North", "South", "East", "West" })
        {
            var wall = ground.Find("Boundary " + side).GetComponent<BoxCollider>();
            Assert.That(wall.enabled && !wall.isTrigger, Is.True, side);
        }
        var fileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
        Assert.That(Object.FindObjectsByType(fileType, FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            Is.EqualTo(12));
        var loose = Object.FindObjectsByType(fileType, FindObjectsSortMode.None);
        Assert.That(loose, Is.Empty, "Standalone Level Two begins from Level One's completed desktop state.");
        Assert.That(Object.FindObjectsByType(Type.GetType("LevelOneOrders, Assembly-CSharp", true),
            FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
        var binType = Type.GetType("RecycleBin, Assembly-CSharp", true);
        var bin = Object.FindFirstObjectByType(binType);
        Assert.That(bin, Is.Not.Null);
        Assert.That(binType.GetProperty("recycledCount").GetValue(bin), Is.EqualTo(2));
        var computer = ground.Find("This Computer");
        Assert.That(computer, Is.Not.Null, "The monitor icon should be part of the desktop.");
        var screen = computer.Find("Screen").GetComponent<Renderer>();
        var toPlayer = Camera.main.transform.position - screen.bounds.center;
        Assert.That(Vector3.Dot(-screen.transform.forward, toPlayer.normalized), Is.GreaterThan(0.8f),
            "Show the screen, not the back of the monitor, at spawn.");
        Assert.That(computer.Find("Projected Label/Label Card/Name").GetComponent<Text>().text, Is.EqualTo("This Computer"));
        Assert.That(panel.GetComponent<Canvas>().enabled, Is.True);
        Assert.That(panel.Find("Objectives Title").gameObject.activeInHierarchy, Is.False);
        Assert.That(panel.Find("Current Path").GetComponent<Text>().text, Is.EqualTo("DESKTOP"));
        Assert.That(panel.Find("Token Ring/Percentage").GetComponent<Text>().text, Is.EqualTo("100%"));
    }

    [UnityTest]
    public IEnumerator CornerComputerTracksThePlayerWithTheLevelOneNameplate()
    {
        var folder = (Component)Object.FindFirstObjectByType(FolderType);
        var reference = folder.transform.Find("Projected Label/Label Card").GetComponent<Image>();
        var referenceText = reference.GetComponentInChildren<Text>();
        var font = referenceText.font;
        var size = referenceText.fontSize;
        var style = referenceText.fontStyle;
        var textColor = referenceText.color;
        var cardColor = reference.color;
        var worldScale = reference.transform.lossyScale;

        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level two.unity", LoadSceneMode.Single);
        yield return null;
        var ground = Panel().parent.parent;
        var computer = ground.Find("This Computer");
        var anchor = computer.position;
        var bounds = ground.GetComponent<Renderer>().bounds;
        Assert.That(anchor.x - bounds.min.x, Is.InRange(0.7f, 1.2f), "Left wall clearance");
        Assert.That(bounds.max.z - anchor.z, Is.InRange(0.7f, 1.2f), "Far wall clearance");
        var screen = computer.Find("Screen");
        var card = computer.Find("Projected Label/Label Card").GetComponent<Image>();
        var text = card.GetComponentInChildren<Text>();
        Assert.That((text.text, text.font, text.fontSize, text.fontStyle, text.color),
            Is.EqualTo(("This Computer", font, size, style, textColor)));
        Assert.That(card.color, Is.EqualTo(cardColor));
        Assert.That(card.sprite, Is.Not.Null, "Use the rounded Level One card, not a sprite-less rectangle.");
        var head = Camera.main.transform;
        var rig = head.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>().transform;
        foreach (var offset in new[] { Vector3.right * 2f, Vector3.forward * 0.6f, Vector3.left * 0.6f, Vector3.back * 2f })
        {
            rig.position += Vector3.ProjectOnPlane(anchor + offset - head.position, Vector3.up);
            yield return null;
            yield return null;
            var toHead = Vector3.ProjectOnPlane(head.position - anchor, Vector3.up).normalized;
            Assert.That(Vector3.Dot(-screen.forward, toHead), Is.GreaterThan(0.999f));
            Assert.That(Vector3.Dot(screen.up, Vector3.up), Is.GreaterThan(0.999f));
            Assert.That(Vector3.Distance(anchor, computer.position), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(card.transform.lossyScale, worldScale), Is.LessThan(0.00001f));
            Assert.That(card.transform.position.y, Is.GreaterThan(computer.GetComponent<Renderer>().bounds.max.y));
            Assert.That(Vector3.Dot(-card.transform.forward, (head.position - card.transform.position).normalized),
                Is.GreaterThan(0.999f));
        }
    }

    [UnityTest]
    public IEnumerator BothMainScenesAndNestedRoomsShowSharedBudgetAndCurrentPath()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MainFunctions.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        Assert.That(Panel().Find("Current Path").GetComponent<Text>().text, Is.EqualTo("DESKTOP"));
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Hud = (Component)Object.FindFirstObjectByType(HudType);
        m_Navigator = m_Hud.GetComponent(NavigatorType);
        ((Behaviour)Object.FindFirstObjectByType(Type.GetType("LevelOneOrders, Assembly-CSharp", true))).enabled = false;
        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 3750);
        var path = new[] { "Schoolwork", "Math", "Documents" };
        foreach (var name in path)
        {
            Component folder = null;
            foreach (Component candidate in Object.FindObjectsByType(FolderType, FindObjectsSortMode.None))
                if (candidate.name == name) folder = candidate;
            Assert.That(folder, Is.Not.Null);
            if (name == "Documents")
            {
                var leaf = new GameObject("Nested Leaf");
                leaf.transform.SetParent(folder.transform, false);
                leaf.AddComponent(FolderType);
            }
            DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, folder);
            yield return WaitForNavigation();
            AssertCurrentRoom();
        }
        for (var i = 0; i < path.Length; i++)
        {
            DesktopTestAccess.Invoke(NavigatorType, "Exit", m_Navigator);
            yield return WaitForNavigation();
            AssertCurrentRoom();
        }
    }

    void AssertCurrentRoom()
    {
        var panel = Panel();
        Assert.That(Object.FindObjectsByType(StatusType, FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length,
            Is.EqualTo(1), "Only the current room's wall display should be active.");
        var path = (string)NavigatorType.GetProperty("currentPath").GetValue(m_Navigator);
        Assert.That(panel.Find("Current Path").GetComponent<Text>().text,
            Is.EqualTo(path.ToUpperInvariant().Replace("/", "  /  ")));
        Assert.That(panel.Find("Token Ring/Fill").GetComponent<Image>().fillAmount, Is.EqualTo(0.375f).Within(0.0001f));
        Assert.That(panel.gameObject.activeInHierarchy, Is.True);
    }

    IEnumerator WaitForNavigation()
    {
        yield return null;
        var deadline = Time.unscaledTime + 10f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator), Is.False);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ResizingAndReenablingKeepOneWallDisplayAndPreserveCollision()
    {
        var panel = Panel();
        var floor = panel.parent.parent;
        var status = (Behaviour)floor.GetComponent(StatusType);
        var collider = floor.Find("Boundary West").GetComponent<BoxCollider>();
        floor.localScale *= 1.3f;
        yield return null;
        yield return null;
        var bounds = floor.GetComponent<MeshFilter>().sharedMesh.bounds;
        var expected = floor.TransformPoint(new Vector3(bounds.min.x, bounds.max.y, bounds.center.z));
        Assert.That(Vector3.Dot(panel.position - expected, floor.right), Is.EqualTo(0.05f).Within(0.001f));
        status.enabled = false;
        yield return null;
        status.enabled = true;
        yield return null;
        yield return null;
        Assert.That(floor.Find("Boundary West").GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1));
        Assert.That(collider.enabled, Is.True);
        Assert.That(collider.isTrigger, Is.False);
    }
}
