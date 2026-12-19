using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

// Test assemblies cannot reference Unity's predefined Assembly-CSharp assembly.
// These adapters keep the production assembly layout unchanged.
sealed class DesktopTestFile
{
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    public Component component { get; }
    public GameObject gameObject => component.gameObject;
    public Transform transform => component.transform;
    public bool isGrabbed => (bool)FileType.GetProperty("isGrabbed").GetValue(component);
    public bool isBeingStored => (bool)FileType.GetProperty("isBeingStored").GetValue(component);

    public DesktopTestFile(GameObject obj)
    {
        component = obj.AddComponent(FileType);
    }

    public T GetComponent<T>() where T : Component => component.GetComponent<T>();

    public bool TryBeginStorage() =>
        (bool)DesktopTestAccess.Invoke(FileType, "TryBeginStorage", component);

    public static Component FindNearestGrabbed(Vector3 position) =>
        (Component)DesktopTestAccess.Invoke(FileType, "FindNearestGrabbed", null, position);
}

sealed class DesktopTestFolder
{
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    public Component component { get; }
    public Transform transform => component.transform;
    public Quaternion suctionRotation => (Quaternion)FolderType.GetProperty("suctionRotation").GetValue(component);
    public int storedFileCount =>
        ((System.Collections.ICollection)FolderType.GetProperty("storedFiles").GetValue(component)).Count;

    public DesktopTestFolder(GameObject obj)
    {
        component = obj.AddComponent(FolderType);
    }

    public static bool TryAttractNearest(DesktopTestFile file, Rigidbody body) =>
        (bool)DesktopTestAccess.Invoke(FolderType, "TryAttractNearest", null, file.component, body);

    public static bool TryStoreNearest(DesktopTestFile file) =>
        (bool)DesktopTestAccess.Invoke(FolderType, "TryStoreNearest", null, file.component);
}

static class DesktopTestAccess
{
    public static IEnumerator EnableSimulator()
    {
        // The saved levels leave the simulator inactive for headset play.
        UnityEngine.Object.FindFirstObjectByType<XRDeviceSimulator>(FindObjectsInactive.Include).gameObject.SetActive(true);
        yield return null;
    }

    public static void AdvanceBudgetTo(Component orders, float activeSeconds)
    {
        var budget = orders.GetType().GetField("m_Budget", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(orders);
        var elapsed = (float)budget.GetType().GetProperty("activeElapsedSeconds").GetValue(budget);
        Invoke(budget.GetType(), "AdvanceActiveSeconds", budget, activeSeconds - elapsed);
    }

    public static IEnumerator ElapseDialogue(string expected, bool startsWith = false, Action duringFade = null)
    {
        var label = Camera.main.transform.Find("Dialogue Subtitles Canvas/Dialogue").GetComponent<Text>();
        var deadline = Time.unscaledTime + 12f;
        while (!label.isActiveAndEnabled && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(label.isActiveAndEnabled, Is.True, expected);
        var line = label.text;
        var type = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
        var hud = (Component)UnityEngine.Object.FindFirstObjectByType(type);
        foreach (var speaker in new[] { "Mom:", "Dad:", "Daughter:" })
        {
            if (!expected.StartsWith(speaker, StringComparison.Ordinal))
                continue;
            var style = Type.GetType("DesktopUiStyle, Assembly-CSharp", true);
            var color = speaker == "Daughter:" ? "AlyxSubtitle" : speaker.TrimEnd(':') + "Subtitle";
            Assert.That(label.color, Is.EqualTo(style.GetField(color).GetValue(null)), expected);
            Assert.That(line, Does.Not.StartWith(speaker));
            var clip = hud.transform.Find("Dialogue Voice").GetComponent<AudioSource>().clip;
            Assert.That(clip, Is.Not.Null, expected);
            Assert.That(clip.name, Does.EndWith("_" + speaker.TrimEnd(':')), expected);
            expected = expected.Substring(speaker.Length).TrimStart();
            break;
        }
        if (startsWith)
            Assert.That(line, Does.StartWith(expected));
        else
            Assert.That(line, Is.EqualTo(expected));

        // Shorten only the reading wait in long playthroughs. The HUD still runs its fade and advances the queue.
        var fadeAt = type.GetField("m_FadeAt", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That((float)fadeAt.GetValue(hud), Is.LessThan(float.PositiveInfinity), "Dialogue must be timed.");
        fadeAt.SetValue(hud, Time.unscaledTime);
        deadline = Time.unscaledTime + 3f;
        while (label.isActiveAndEnabled && label.text == line && Time.unscaledTime < deadline)
        {
            duringFade?.Invoke();
            yield return null;
        }
        Assert.That(label.isActiveAndEnabled && label.text == line, Is.False, "Dialogue did not advance: " + line);
        yield return null;
    }

    public static IEnumerator EnterSchoolwork(Component navigator)
    {
        var type = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
        var school = Array.Find(UnityEngine.Object.FindObjectsByType(type, FindObjectsSortMode.None),
            item => item.name == "Schoolwork");
        Assert.That(school, Is.Not.Null);
        Invoke(navigator.GetType(), "Enter", navigator, school);
        var deadline = Time.unscaledTime + 8f;
        while ((bool)navigator.GetType().GetProperty("isTransitioning").GetValue(navigator) && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(navigator.GetType().GetProperty("currentPath").GetValue(navigator), Is.EqualTo("Desktop/Schoolwork"));
    }

    public static object Invoke(Type type, string name, object target, params object[] arguments)
    {
        try
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                .Invoke(target, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
