using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class DesktopVisorHudTests
{
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type VisorType = Type.GetType("DesktopVisorHud, Assembly-CSharp", true);
    static readonly Type NavigatorType = Type.GetType("FolderSceneNavigator, Assembly-CSharp", true);
    static readonly Type ObjectiveType = HudType.GetNestedType("Objective");

    Component m_Hud;
    Component m_Visor;
    Component m_Navigator;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/level one.unity", LoadSceneMode.Single);
        yield return null;
        m_Hud = (Component)Object.FindFirstObjectByType(HudType);
        m_Visor = m_Hud.GetComponent(VisorType);
        m_Navigator = m_Hud.GetComponent(NavigatorType);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator VisorShowsCompactBudgetAndOnlyABlueArrowToTheNextLocation()
    {
        var orders = (Behaviour)Object.FindFirstObjectByType(Type.GetType("LevelOneOrders, Assembly-CSharp", true));
        if (orders != null)
            orders.enabled = false;

        Assert.That(m_Visor, Is.Not.Null);
        var canvas = (Canvas)VisorType.GetProperty("canvas").GetValue(m_Visor);
        Assert.That(canvas, Is.Not.Null);
        Assert.That(canvas.gameObject.activeInHierarchy, Is.True);
        Assert.That(canvas.transform.parent, Is.EqualTo(Camera.main.transform));

        foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
        {
            Assert.That(graphic.raycastTarget, Is.False, graphic.name);
            Assert.That(graphic.material.shader.name, Is.EqualTo("UI/NoZTest"), graphic.name);
        }

        Assert.That(canvas.transform.childCount, Is.EqualTo(1));
        var panel = (RectTransform)canvas.transform.Find("Tokens Panel");
        Assert.That(panel, Is.Not.Null);
        Assert.That(panel.rect.width * panel.lossyScale.x, Is.LessThan(0.22f));
        Assert.That(panel.rect.height * panel.lossyScale.y, Is.LessThan(0.056f));
        Assert.That(canvas.GetComponentsInChildren<Text>(true).Length, Is.EqualTo(3),
            "Only the token count, unit and percentage belong on the visor.");

        var fill = panel.Find("Bar Track/Bar Fill").GetComponent<Image>();
        Assert.That(fill.type, Is.EqualTo(Image.Type.Filled));
        Assert.That(fill.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 10000);
        yield return null;
        Assert.That((float)VisorType.GetProperty("tokenBarFill").GetValue(m_Visor), Is.EqualTo(1f).Within(0.001f));
        Assert.That(VisorType.GetProperty("displayedTokenPercent").GetValue(m_Visor), Is.EqualTo("100%"));
        var healthyColor = fill.color;

        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 4200);
        yield return null;
        Assert.That((float)VisorType.GetProperty("tokenBarFill").GetValue(m_Visor), Is.EqualTo(0.42f).Within(0.001f));
        Assert.That(VisorType.GetProperty("displayedTokenPercent").GetValue(m_Visor), Is.EqualTo("42%"));
        Assert.That(panel.Find("Count").GetComponent<Text>().text, Is.EqualTo($"{4200:N0}"));

        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 1200);
        yield return null;
        Assert.That((float)VisorType.GetProperty("tokenBarFill").GetValue(m_Visor), Is.EqualTo(0.12f).Within(0.001f));
        Assert.That(VisorType.GetProperty("displayedTokenPercent").GetValue(m_Visor), Is.EqualTo("12%"));
        Assert.That(fill.color.r, Is.GreaterThan(healthyColor.r));

        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 0);
        yield return null;
        Assert.That(fill.fillAmount, Is.Zero);
        Assert.That(panel.Find("Bar Track/Bar Tip").gameObject.activeSelf, Is.False);
        Assert.That(VisorType.GetProperty("displayedTokenPercent").GetValue(m_Visor), Is.EqualTo("0%"));

        SetSingleObjective("Sort English essay",
            "Go to: Desktop/Schoolwork/English\nDo: Drop ShakespeareLitEssay.docx into Desktop/Schoolwork/English.");
        yield return new WaitForSecondsRealtime(0.25f);
        var targetOnDesktop = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(targetOnDesktop, Is.Not.Null);
        Assert.That(targetOnDesktop.name, Does.Contain("Schoolwork"));
        var waypoint = m_Hud.transform.Find("Action Waypoint");
        Assert.That(waypoint.IsChildOf(Camera.main.transform), Is.False);
        Assert.That(waypoint.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.WorldSpace));
        Assert.That(waypoint.GetComponent<Canvas>().enabled, Is.True);
        foreach (var graphic in waypoint.GetComponentsInChildren<Graphic>(true))
            Assert.That(graphic.raycastTarget, Is.False, graphic.name);
        AssertBlueArrowOnly(waypoint);
        var nameplate = (RectTransform)targetOnDesktop.Find("Projected Label/Label Card");
        Assert.That(Vector3.Distance(waypoint.position, nameplate.TransformPoint(Vector3.up * nameplate.rect.yMax)),
            Is.LessThan(0.01f), "The arrow must point to the actual folder, not a position on the visor.");

        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        yield return new WaitForSecondsRealtime(0.25f);
        var targetInSchoolwork = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(targetInSchoolwork, Is.Not.Null);
        Assert.That(targetInSchoolwork.name, Does.Contain("English"));
        var controller = m_Hud.GetComponent(Type.GetType("FolderDesktopController, Assembly-CSharp", true));
        var folder = targetInSchoolwork.GetComponent(Type.GetType("FolderDropTarget, Assembly-CSharp", true));
        DesktopTestAccess.Invoke(controller.GetType(), "Open", controller, folder, true);
        yield return null;
        Assert.That(waypoint.GetComponent<Canvas>().enabled, Is.False,
            "Opening the destination folder ends navigation, even before the task is done.");
        DesktopTestAccess.Invoke(controller.GetType(), "Close", controller);
        yield return null;
        Assert.That(VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor), Is.SameAs(targetInSchoolwork));

        SetSingleObjective("Recycle photo",
            "Go to: Desktop/Trash Bin\nDo: Drop photo1.png into Desktop/Trash Bin.");
        yield return new WaitForSecondsRealtime(0.25f);
        var exitTarget = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(exitTarget, Is.Not.Null);
        Assert.That(exitTarget.GetComponentInParent(Type.GetType("FolderExitPad, Assembly-CSharp", true)), Is.Not.Null);
        AssertBlueArrowOnly(waypoint);
        SetSingleObjective("Recycle photo", string.Empty, true);
        yield return null;
        Assert.That(waypoint.GetComponent<Canvas>().enabled, Is.False);
        Assert.That(VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor), Is.Null);
    }

    [UnityTest]
    public IEnumerator RootedDriveRouteStartsAtComputerAndLeavesOnlyAPointerWhenBehind()
    {
        ((Behaviour)Object.FindFirstObjectByType(Type.GetType("LevelOneOrders, Assembly-CSharp", true))).enabled = false;
        SetSingleObjective("Find launcher.exe", "Go to: This Computer/D:/Microsoft Games/Minecraft\nDo: Grab launcher.exe.");
        yield return null;
        var computer = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(computer, Is.Not.Null);
        Assert.That(computer.name, Is.EqualTo("This Computer"));
        var camera = Camera.main;
        var origin = camera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
        origin.MatchOriginUpCameraForward(Vector3.up, Vector3.ProjectOnPlane(
            camera.transform.position - computer.position, Vector3.up).normalized);
        yield return null;
        var waypoint = m_Hud.transform.Find("Action Waypoint");
        AssertBlueArrowOnly(waypoint);
        Assert.That(waypoint.GetComponent<Canvas>().enabled, Is.True);
        var direction = camera.WorldToViewportPoint(waypoint.Find("Pointer").position);
        Assert.That(direction.z, Is.Positive);
        Assert.That(direction.x, Is.InRange(0.05f, 0.95f));
        Assert.That(direction.y, Is.InRange(0.05f, 0.95f));
        DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud, "One moment.");
        yield return null;
        Assert.That(waypoint.GetComponent<Canvas>().enabled, Is.False);
    }

    [UnityTest]
    public IEnumerator BottomVisorDucksCleanlyBelowDialogueSubtitlesWithoutOverlap()
    {
        var canvas = (Canvas)VisorType.GetProperty("canvas").GetValue(m_Visor);
        var bottomBar = (RectTransform)canvas.transform.Find("Tokens Panel");
        var normalY = Camera.main.WorldToViewportPoint(bottomBar.position).y;

        DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud, "Hi Agent, please check your visor.");
        yield return null;
        Canvas.ForceUpdateCanvases();

        var camera = Camera.main;
        Assert.That(camera.WorldToViewportPoint(bottomBar.position).y, Is.LessThan(normalY - 0.05f));
        var dialogueCorners = new Vector3[4];
        var visorCorners = new Vector3[4];
        camera.transform.Find("Dialogue Subtitles Canvas").GetComponent<RectTransform>().GetWorldCorners(dialogueCorners);
        bottomBar.GetWorldCorners(visorCorners);

        var dialogueBottom = float.MaxValue;
        foreach (var corner in dialogueCorners)
            dialogueBottom = Mathf.Min(dialogueBottom, camera.WorldToViewportPoint(corner).y);
        var visorTop = float.MinValue;
        foreach (var corner in visorCorners)
        {
            var point = camera.WorldToViewportPoint(corner);
            Assert.That(point.x, Is.InRange(0f, 0.5f));
            Assert.That(point.y, Is.Positive);
            visorTop = Mathf.Max(visorTop, point.y);
        }

        Assert.That(visorTop, Is.LessThan(dialogueBottom),
            "Bottom visor telemetry must sit below the dialogue subtitle box when dialogue is open.");
    }

    [UnityTest]
    public IEnumerator HeadsetReadoutsStayLegibleAndSeparateAcrossFieldsOfView()
    {
        var camera = Camera.main;
        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 10000);
        DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud,
            "Daughter: Wait... why is my deleted screenshot back on my Desktop?! And who dragged Minecraft and Jason's chat out here?!");
        yield return null;

        var canvas = (Canvas)VisorType.GetProperty("canvas").GetValue(m_Visor);
        var panel = (RectTransform)canvas.transform.Find("Tokens Panel");
        var caption = (RectTransform)camera.transform.Find("Dialogue Subtitles Canvas");
        var follow = caption.GetComponent(Type.GetType("SubtitleGazeFollow, Assembly-CSharp", true));
        var text = caption.Find("Dialogue").GetComponent<Text>();
        camera.aspect = 1f;
        foreach (var fov in new[] { 90f, 110f })
        {
            camera.fieldOfView = fov;
            DesktopTestAccess.Invoke(HudType, "ConfigureDialogue", m_Hud, camera, true);
            DesktopTestAccess.Invoke(follow.GetType(), "SnapToTarget", follow, camera);
            DesktopTestAccess.Invoke(VisorType, "PlaceTokens", m_Visor, camera, true, false, true);
            Canvas.ForceUpdateCanvases();

            var eye = camera.transform.position;
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            Assert.That(camera.WorldToViewportPoint(corners[0]).y, Is.GreaterThan(0.24f));
            Assert.That(camera.WorldToViewportPoint(corners[0]).x, Is.GreaterThan(0.22f));
            Assert.That(Vector3.Angle(corners[1] - eye, corners[2] - eye), Is.InRange(14f, 19f));
            var visorTop = camera.WorldToViewportPoint(corners[1]).y;
            foreach (var label in panel.GetComponentsInChildren<Text>())
            {
                Assert.That(label.cachedTextGenerator.lineCount, Is.EqualTo(1), label.name);
                Assert.That(label.cachedTextGenerator.characterCountVisible, Is.EqualTo(label.text.Length), label.name);
            }

            caption.GetWorldCorners(corners);
            var bottom = camera.WorldToViewportPoint(corners[0]);
            Assert.That(bottom.y, Is.GreaterThan(visorTop + 0.01f));
            Assert.That(camera.WorldToViewportPoint(corners[1]).y, Is.LessThan(0.48f));
            Assert.That(bottom.z, Is.InRange(1f, 1.5f));
            Assert.That(camera.WorldToViewportPoint(panel.position).z, Is.EqualTo(bottom.z).Within(0.01f));
            Assert.That(text.cachedTextGenerator.characterCountVisible, Is.EqualTo(text.text.Length));
            var emHeight = text.cachedTextGenerator.fontSizeUsedForBestFit * text.transform.lossyScale.y;
            Assert.That(Mathf.Atan(emHeight / bottom.z) * Mathf.Rad2Deg, Is.GreaterThan(2f));
        }
    }

    static void AssertBlueArrowOnly(Transform waypoint)
    {
        var pointer = waypoint.Find("Pointer");
        Assert.That(pointer.gameObject.activeInHierarchy, Is.True);
        var arms = pointer.GetComponentsInChildren<Image>();
        Assert.That(arms, Is.Not.Empty);
        foreach (var arm in arms)
            Assert.That(arm.color.b, Is.GreaterThan(arm.color.r));
        Assert.That(waypoint.GetComponentsInChildren<Graphic>(), Is.EquivalentTo(arms),
            "Regular levels should not show a tutorial leader, contact marker or action instructions.");
    }

    void SetSingleObjective(string text, string directions, bool completed = false)
    {
        var array = Array.CreateInstance(ObjectiveType, 1);
        array.SetValue(Activator.CreateInstance(ObjectiveType, text, completed, directions), 0);
        DesktopTestAccess.Invoke(HudType, "SetObjectiveEntries", m_Hud, array);
    }
}
