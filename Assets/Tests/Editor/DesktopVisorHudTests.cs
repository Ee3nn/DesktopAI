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
    public IEnumerator VisorDisplaysCurrentPathTokenBarAndNextWaypointAndUpdatesAcrossNavigation()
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

        Assert.That(VisorType.GetProperty("displayedCurrentPath").GetValue(m_Visor), Is.EqualTo("DESKTOP"));

        // Verify horizontal token percentage bar fill and color progression.
        var fill = canvas.transform.Find("Bottom Bar/Tokens Panel/Bar Track/Bar Fill").GetComponent<Image>();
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

        DesktopTestAccess.Invoke(HudType, "SetTokens", m_Hud, 1200);
        yield return null;
        Assert.That((float)VisorType.GetProperty("tokenBarFill").GetValue(m_Visor), Is.EqualTo(0.12f).Within(0.001f));
        Assert.That(VisorType.GetProperty("displayedTokenPercent").GetValue(m_Visor), Is.EqualTo("12%"));
        Assert.That(fill.color.r, Is.GreaterThan(healthyColor.r));

        // Verify next waypoint parses Go to / Do directions and resolves the in-room 3D target on Desktop.
        SetSingleObjective("Sort English essay",
            "Go to: Desktop/Schoolwork/English\nDo: Drop ShakespeareLitEssay.docx into Desktop/Schoolwork/English.");
        yield return new WaitForSecondsRealtime(0.25f);
        Assert.That(VisorType.GetProperty("displayedWaypointPath").GetValue(m_Visor),
            Is.EqualTo("DESKTOP  /  SCHOOLWORK  /  ENGLISH"));
        Assert.That((string)VisorType.GetProperty("displayedWaypointAction").GetValue(m_Visor),
            Does.Contain("ShakespeareLitEssay.docx"));
        var targetOnDesktop = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(targetOnDesktop, Is.Not.Null);
        Assert.That(targetOnDesktop.name, Does.Contain("Schoolwork"));

        // Enter Schoolwork -> Current Path updates and waypoint resolves English inside Schoolwork.
        yield return DesktopTestAccess.EnterSchoolwork(m_Navigator);
        yield return new WaitForSecondsRealtime(0.25f);
        Assert.That(VisorType.GetProperty("displayedCurrentPath").GetValue(m_Visor),
            Is.EqualTo("DESKTOP  /  SCHOOLWORK"));
        var targetInSchoolwork = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(targetInSchoolwork, Is.Not.Null);
        Assert.That(targetInSchoolwork.name, Does.Contain("English"));

        // When next waypoint is outside the current room, compass locks onto the Exit Pad.
        SetSingleObjective("Recycle photo",
            "Go to: Desktop/Trash Bin\nDo: Drop photo1.png into Desktop/Trash Bin.");
        yield return new WaitForSecondsRealtime(0.25f);
        var exitTarget = (Transform)VisorType.GetProperty("resolvedWaypointTarget").GetValue(m_Visor);
        Assert.That(exitTarget, Is.Not.Null);
        Assert.That(exitTarget.GetComponentInParent(Type.GetType("FolderExitPad, Assembly-CSharp", true)), Is.Not.Null);
        Assert.That(canvas.transform.Find("Bottom Bar/Waypoint Panel/Header").GetComponent<Text>().text,
            Does.Contain("EXIT PAD"));
    }

    [UnityTest]
    public IEnumerator BottomVisorDucksCleanlyBelowDialogueSubtitlesWithoutOverlap()
    {
        var canvas = (Canvas)VisorType.GetProperty("canvas").GetValue(m_Visor);
        var bottomBar = (RectTransform)canvas.transform.Find("Bottom Bar");
        var normalY = bottomBar.anchoredPosition.y;

        DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud, "Hi Agent, please check your visor.");
        yield return null;
        Canvas.ForceUpdateCanvases();

        Assert.That(bottomBar.anchoredPosition.y, Is.LessThan(normalY - 100f));
        var camera = Camera.main;
        var dialogueCorners = new Vector3[4];
        var visorCorners = new Vector3[4];
        camera.transform.Find("Dialogue Subtitles Canvas").GetComponent<RectTransform>().GetWorldCorners(dialogueCorners);
        bottomBar.GetWorldCorners(visorCorners);

        var dialogueBottom = float.MaxValue;
        foreach (var corner in dialogueCorners)
            dialogueBottom = Mathf.Min(dialogueBottom, camera.WorldToViewportPoint(corner).y);
        var visorTop = float.MinValue;
        foreach (var corner in visorCorners)
            visorTop = Mathf.Max(visorTop, camera.WorldToViewportPoint(corner).y);

        Assert.That(visorTop, Is.LessThan(dialogueBottom),
            "Bottom visor telemetry must sit below the dialogue subtitle box when dialogue is open.");
    }

    void SetSingleObjective(string text, string directions)
    {
        var array = Array.CreateInstance(ObjectiveType, 1);
        array.SetValue(Activator.CreateInstance(ObjectiveType, text, false, directions), 0);
        DesktopTestAccess.Invoke(HudType, "SetObjectiveEntries", m_Hud, array);
    }
}
