using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Unity.XR.CoreUtils;
using Object = UnityEngine.Object;

public sealed class DesktopUpgradeTests
{
    static readonly Type OrdersType = Type.GetType("LevelOneOrders, Assembly-CSharp", true);
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
    static readonly Type StatusType = Type.GetType("DesktopWallStatus, Assembly-CSharp", true);
    static readonly Type PadType = Type.GetType("FolderExitPad, Assembly-CSharp", true);
    Component m_Orders;
    Component m_Hud;
    Component m_Navigator;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Orders = (Component)Object.FindFirstObjectByType(OrdersType);
        m_Hud = (Component)Object.FindFirstObjectByType(HudType);
        m_Navigator = m_Hud.GetComponent(NavigatorType);
    }

    [UnityTearDown]
    public IEnumerator TearDown() { yield return new ExitPlayMode(); }

    int Tokens => (int)HudType.GetProperty("tokens").GetValue(m_Hud);
    bool Failed => (bool)OrdersType.GetProperty("hasFailed").GetValue(m_Orders);
    string Path => (string)NavigatorType.GetProperty("currentPath").GetValue(m_Navigator);

    void Elapse(float seconds) => OrdersType.GetField("m_TimerStartedAt", BindingFlags.Instance | BindingFlags.NonPublic)
        .SetValue(m_Orders, Time.unscaledTime - seconds);

    static Component Find(Type type, string name = null)
    {
        foreach (Component item in Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (name == null || item.name == name) return item;
        Assert.Fail("Missing " + type.Name + " " + name);
        return null;
    }

    IEnumerator EnterMath()
    {
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        DesktopTestAccess.Invoke(NavigatorType, "Enter", m_Navigator, Find(FolderType, "Math"));
        yield return null;
        var deadline = Time.unscaledTime + 5f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
    }

    void StartLevel() => Camera.main.GetComponentInParent<XROrigin>().transform.position += Vector3.right * 0.25f;

    [UnityTest]
    public IEnumerator MovementStartsAContinuousTwoMinuteBudgetAndTimeoutStopsProgress()
    {
        Camera.main.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        Camera.main.transform.position += Vector3.up * 0.1f;
        yield return new WaitForSecondsRealtime(0.15f);
        Assert.That(OrdersType.GetProperty("hasStarted").GetValue(m_Orders), Is.False,
            "Looking and vertical head motion must not start the Level 1 timer.");
        Assert.That(Tokens, Is.EqualTo(10000));
        StartLevel();
        yield return null;
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(OrdersType.GetProperty("hasStarted").GetValue(m_Orders), Is.True);
        Assert.That(Tokens, Is.InRange(9800, 9999));
        Elapse(60f);
        yield return null;
        Assert.That(Tokens, Is.EqualTo(5000).Within(30));
        Assert.That((float)OrdersType.GetProperty("secondsRemaining").GetValue(m_Orders), Is.EqualTo(60f).Within(0.3f));
        Elapse(119.5f);
        yield return null;
        Assert.That(Failed, Is.False);
        Elapse(120f);
        yield return null;
        Assert.That(Failed, Is.True);
        Assert.That(Tokens, Is.Zero);
        var order = OrdersType.GetProperty("currentOrderIndex").GetValue(m_Orders);
        yield return new WaitForSecondsRealtime(0.15f);
        Assert.That(OrdersType.GetProperty("currentOrderIndex").GetValue(m_Orders), Is.EqualTo(order));
        Assert.That(Camera.main.transform.Find("Dialogue Subtitles Canvas").gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator RetryFromInsideFolderReloadsTheOriginalLevelAndResetsTimerAndObjectives()
    {
        StartLevel();
        yield return null;
        yield return EnterMath();
        Elapse(121f);
        yield return null;
        yield return null;
        Assert.That(Failed, Is.True);
        var retry = m_Hud.transform.Find("Game HUD Canvas/Retry").GetComponent<Button>();
        Assert.That(retry.gameObject.activeInHierarchy, Is.True);
        var id = m_Orders.GetInstanceID();
        retry.onClick.Invoke();
        var deadline = Time.unscaledTime + 10f;
        Component reloaded = null;
        while (Time.unscaledTime < deadline)
        {
            reloaded = (Component)Object.FindFirstObjectByType(OrdersType);
            if (reloaded != null && reloaded.GetInstanceID() != id) break;
            yield return null;
        }
        Assert.That(reloaded, Is.Not.Null);
        Assert.That(reloaded.GetInstanceID(), Is.Not.EqualTo(id));
        yield return null;
        m_Orders = reloaded;
        m_Hud = (Component)Object.FindFirstObjectByType(HudType);
        m_Navigator = m_Hud.GetComponent(NavigatorType);
        Assert.That(Failed, Is.False);
        Assert.That(OrdersType.GetProperty("hasStarted").GetValue(m_Orders), Is.False);
        Assert.That(OrdersType.GetProperty("currentOrderIndex").GetValue(m_Orders), Is.EqualTo(0));
        Assert.That(Tokens, Is.EqualTo(10000));
        Assert.That(Path, Is.EqualTo("Desktop"));
        Assert.That(((System.Collections.ICollection)HudType.GetProperty("objectiveEntries").GetValue(m_Hud)).Count, Is.Zero);
        Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator CompletedObjectivesStayVisibleDimmedWithOneStrikeAndPathAtBottomRight()
    {
        var panel = Find(StatusType).transform.Find("Boundary West/Wall Status Canvas");
        Assert.That(panel.Find("Objectives").GetComponentsInChildren<Text>(), Is.Empty,
            "The wall must not fall back to the serialized instruction before dialogue is acknowledged.");
        Assert.That(panel.Find("Objectives Title").gameObject.activeSelf, Is.False);
        StartLevel();
        var deadline = Time.unscaledTime + 25f;
        while (panel.Find("Objectives").GetComponentsInChildren<Text>().Length == 0 && Time.unscaledTime < deadline)
        {
            var subtitle = Camera.main.transform.Find("Dialogue Subtitles Canvas").GetComponent<Button>();
            if (subtitle.gameObject.activeInHierarchy && subtitle.interactable)
                subtitle.onClick.Invoke();
            yield return null;
        }
        Assert.That(panel.Find("Objectives").GetComponentsInChildren<Text>().Length, Is.EqualTo(1),
            "The first instruction should appear after its subtitle is dismissed.");
        var first = panel.Find("Objectives/Objective 0").GetComponent<Text>();
        var original = first.text.Split('\n')[0];
        Assert.That(panel.Find("Objectives").GetComponentsInChildren<Text>().Length, Is.EqualTo(1));
        Assert.That(first.transform.Find("Strike").gameObject.activeSelf, Is.False);
        var file = Find(FileType, "ShakespeareLitEssay.docx");
        DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, FileType.GetProperty("correctFolder").GetValue(file));
        file.gameObject.SetActive(false);
        yield return null;
        yield return null;
        Assert.That(first.gameObject.activeInHierarchy, Is.True);
        Assert.That(first.text, Is.EqualTo(original));
        Assert.That(first.color.a, Is.InRange(0.3f, 0.5f));
        Assert.That(first.transform.childCount, Is.EqualTo(1));
        Assert.That(first.transform.Find("Strike").gameObject.activeSelf, Is.True);
        Assert.That(panel.Find("Objectives").GetComponentsInChildren<Text>().Length, Is.EqualTo(1),
            "Completed objectives remain, but the next instruction still needs acknowledgement.");
        var path = panel.Find("Current Path").GetComponent<Text>();
        Assert.That(path.alignment, Is.EqualTo(TextAnchor.LowerRight));
        Assert.That(path.rectTransform.anchorMin, Is.EqualTo(new Vector2(1f, 0f)));
        Assert.That(path.rectTransform.anchoredPosition.y, Is.LessThan(30f));
        AssertCompletedObjectiveRenders(panel);
    }

    [UnityTest]
    public IEnumerator CaptionsReturnToTheirOriginalLowerPositionAndDistance()
    {
        DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud, "Caption placement check");
        yield return null;
        var camera = Camera.main;
        var caption = (RectTransform)camera.transform.Find("Dialogue Subtitles Canvas");
        var corners = new Vector3[4];
        caption.GetWorldCorners(corners);
        foreach (var corner in corners)
        {
            var viewport = camera.WorldToViewportPoint(corner);
            Assert.That(viewport.y, Is.InRange(0.2f, 0.4f));
            Assert.That(viewport.z, Is.EqualTo(0.7f).Within(0.01f));
        }
        Assert.That(camera.WorldToViewportPoint(caption.position).y, Is.EqualTo(0.3f).Within(0.01f));
    }

    [UnityTest]
    public IEnumerator ExitIgnoresAirbornePlayerAndNearbyFeetButAcceptsSteppingOntoPad()
    {
        yield return EnterMath();
        var pad = Find(PadType);
        var origin = Camera.main.GetComponentInParent<XROrigin>();
        var character = origin.GetComponent<CharacterController>();
        void FeetAt(Vector3 position)
        {
            var feet = character.transform.TransformPoint(character.center - Vector3.up * (character.height * 0.5f));
            origin.transform.position += position - feet;
            Physics.SyncTransforms();
        }
        yield return new WaitForSecondsRealtime(0.8f);
        FeetAt(pad.transform.position + Vector3.up * 3f);
        yield return new WaitForSecondsRealtime(0.1f);
        Assert.That(m_Navigator.transform.Find("Return Destinations"), Is.Null);
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
        FeetAt(pad.transform.position + Vector3.right * 0.7f);
        yield return null;
        Assert.That(m_Navigator.transform.Find("Return Destinations"), Is.Null);
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
        FeetAt(pad.transform.position);
        yield return null;
        yield return null;
        Assert.That(Path, Is.EqualTo("Desktop/Schoolwork/Math"));
        m_Navigator.transform.Find("Return Destinations/Return 0").GetComponent<Button>().onClick.Invoke();
        var deadline = Time.unscaledTime + 5f;
        while ((bool)NavigatorType.GetProperty("isTransitioning").GetValue(m_Navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Path, Is.EqualTo("Desktop"));
    }

    static void AssertCompletedObjectiveRenders(Transform panel)
    {
        var objects = panel.GetComponentsInChildren<Transform>();
        var layers = new int[objects.Length];
        for (var i = 0; i < objects.Length; i++) { layers[i] = objects[i].gameObject.layer; objects[i].gameObject.layer = 30; }
        var camera = new GameObject("Objectives Preview").AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 1.65f;
        camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.18f, 0.24f, 0.3f);
        var center = panel.TransformPoint(((RectTransform)panel).rect.center);
        camera.transform.SetPositionAndRotation(center - panel.forward * 6f, panel.rotation);
        var target = new RenderTexture(1200, 700, 24);
        var image = new Texture2D(1200, 700, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            var corners = new Vector3[4];
            panel.Find("Objectives/Objective 0/Strike").GetComponent<RectTransform>().GetWorldCorners(corners);
            var min = camera.WorldToViewportPoint(corners[0]);
            var max = camera.WorldToViewportPoint(corners[2]);
            var startX = Mathf.Clamp(Mathf.FloorToInt(min.x * target.width), 0, target.width - 1);
            var endX = Mathf.Clamp(Mathf.CeilToInt(max.x * target.width), 0, target.width);
            var startY = Mathf.Clamp(Mathf.FloorToInt(min.y * target.height), 0, target.height - 1);
            var endY = Mathf.Clamp(Mathf.CeilToInt(max.y * target.height), 0, target.height);
            var visible = 0;
            for (var y = startY; y < endY; y++)
                for (var x = startX; x < endX; x++)
                {
                    var pixel = image.GetPixel(x, y);
                    if (Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b)) > 0.5f) visible++;
                }
            Assert.That(visible, Is.GreaterThan((endX - startX) * 0.5f),
                "The completed objective must visibly render its strike, not only enable an Image.");
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target); Object.Destroy(image); Object.Destroy(camera.gameObject);
            for (var i = 0; i < objects.Length; i++) objects[i].gameObject.layer = layers[i];
        }
    }
}
