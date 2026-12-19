using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using Object = UnityEngine.Object;

public sealed class LevelOneDialogueTests
{
    static readonly Type OrdersType = Type.GetType("LevelOneOrders, Assembly-CSharp", true);
    static readonly Type HudType = Type.GetType("DesktopGameHud, Assembly-CSharp", true);
    static readonly Type StyleType = Type.GetType("DesktopUiStyle, Assembly-CSharp", true);
    static readonly Type FollowType = Type.GetType("SubtitleGazeFollow, Assembly-CSharp", true);
    static readonly Type ShadowType = Type.GetType("SubtitleTextShadow, Assembly-CSharp", true);
    static readonly Type GlowType = Type.GetType("DesktopTextGlow, Assembly-CSharp", true);
    static readonly Type FileType = Type.GetType("DesktopFileItem, Assembly-CSharp", true);
    static readonly Type FolderType = Type.GetType("FolderDropTarget, Assembly-CSharp", true);
    readonly Component[] m_Files = new Component[3];
    Component m_Orders;
    Component m_Hud;
    Component m_Folder;
    Camera m_Camera;

    Transform Caption => m_Camera.transform.Find("Dialogue Subtitles Canvas");
    int Index => (int)OrdersType.GetProperty("currentOrderIndex").GetValue(m_Orders);
    int Tokens => (int)HudType.GetProperty("tokens").GetValue(m_Hud);
    float SecondsRemaining => (float)OrdersType.GetProperty("secondsRemaining").GetValue(m_Orders);
    int VisibleObjectives => ((System.Collections.ICollection)HudType.GetProperty("objectiveEntries").GetValue(m_Hud)).Count;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return new EnterPlayMode();
        var scene = SceneManager.CreateScene("Dialogue Test");
        SceneManager.SetActiveScene(scene);
        for (var index = SceneManager.sceneCount - 1; index >= 0; index--)
        {
            var previous = SceneManager.GetSceneAt(index);
            if (previous != scene)
                yield return SceneManager.UnloadSceneAsync(previous);
        }
        m_Camera = new GameObject("Dialogue Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        m_Camera.tag = "MainCamera";
        m_Hud = new GameObject("Dialogue HUD").AddComponent(HudType);
        var hudSettings = new SerializedObject(m_Hud);
        hudSettings.FindProperty("m_DialogueSubtitleMaterial").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Samples/XR Interaction Toolkit/3.0.11/Starter Assets/Materials/UI-NoZTest.mat");
        hudSettings.ApplyModifiedPropertiesWithoutUndo();
        m_Folder = new GameObject("Destination").AddComponent(FolderType);
        var root = new GameObject("Dialogue Orders");
        root.SetActive(false);
        m_Orders = root.AddComponent(OrdersType);
        var settings = new SerializedObject(m_Orders);
        settings.FindProperty("m_Hud").objectReferenceValue = m_Hud;
        settings.FindProperty("m_MinimumOrderDisplayTime").floatValue = 0f;
        var orders = settings.FindProperty("m_Orders");
        orders.arraySize = 3;
        for (var index = 0; index < 3; index++)
        {
            m_Files[index] = new GameObject($"File {index}").AddComponent(FileType);
            var fileSettings = new SerializedObject(m_Files[index]);
            fileSettings.FindProperty("m_CorrectFolder").objectReferenceValue = m_Folder;
            fileSettings.ApplyModifiedPropertiesWithoutUndo();
            var order = orders.GetArrayElementAtIndex(index);
            order.FindPropertyRelative("instruction").stringValue = $"Order {index}";
            order.FindPropertyRelative("subtitle").stringValue = $"Silent order {index}";
            var files = order.FindPropertyRelative("files");
            files.arraySize = 1;
            files.GetArrayElementAtIndex(0).objectReferenceValue = m_Files[index];
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    IEnumerator BeginDialogue()
    {
        var settings = new SerializedObject(m_Orders);
        settings.FindProperty("m_FirstOrderDelay").floatValue = 0f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        m_Orders.gameObject.SetActive(true);
        yield return null;
        yield return null;
        m_Camera.transform.position += Vector3.forward * 0.2f;
        yield return null;
        yield return null;
        Assert.That(Caption.gameObject.activeSelf, Is.True, "The first order must appear after player movement.");
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        Time.timeScale = 1f;
        if (m_Orders != null)
            ((Behaviour)m_Orders).enabled = false;
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator SilentDialogueIsFramelessAndCannotBeClickedAway()
    {
        yield return BeginDialogue();
        Assert.That(m_Hud.transform.Find("Dialogue Voice").GetComponent<AudioSource>().isPlaying, Is.False);
        var dialogueText = Caption.Find("Dialogue").GetComponent<Text>();
        Assert.That(dialogueText.text, Is.EqualTo("Silent order 0"));
        Assert.That(Caption.GetComponent<Button>(), Is.Null);
        Assert.That(Caption.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(Caption.GetComponentsInChildren<Graphic>(), Is.EquivalentTo(new Graphic[] { dialogueText }),
            "Only the caption should render, without a hitbox, panel or skip hint.");
        Assert.That(dialogueText.raycastTarget, Is.False);

        var expectedYellow = (Color)StyleType.GetField("AlyxSubtitle").GetValue(null);
        Assert.That(dialogueText.color.r, Is.EqualTo(expectedYellow.r).Within(0.01f));
        Assert.That(dialogueText.color.g, Is.EqualTo(expectedYellow.g).Within(0.01f));
        Assert.That(dialogueText.color.b, Is.EqualTo(expectedYellow.b).Within(0.01f));
        Assert.That(dialogueText.fontSize, Is.EqualTo(36));
        var subtitleShadow = dialogueText.GetComponent(ShadowType) as Behaviour;
        Assert.That(subtitleShadow != null && subtitleShadow.enabled, Is.True,
            "Subtitles must use a crisp dark outline/drop shadow for readability without a panel box.");
        var textGlow = dialogueText.GetComponent(GlowType) as Behaviour;
        Assert.That(textGlow == null || !textGlow.enabled, Is.True,
            "Cyan neon text glow must be disabled on Alyx-style subtitles.");

        // Smooth delayed gaze follow: turning the head must produce noticeable lag first,
        // then smoothly glide along a constant-radius arc and settle at (0.5, 0.3, 0.7) even at timeScale = 0.
        var follow = Caption.GetComponent(FollowType);
        Assert.That(follow, Is.Not.Null);
        var lagProp = FollowType.GetProperty("currentLagAngleDegrees");

        m_Camera.transform.SetPositionAndRotation(new Vector3(3f, 1f, 2f), Quaternion.Euler(10f, 65f, 0f));
        Time.timeScale = 0f;
        yield return null;
        var initialLag = (float)lagProp.GetValue(follow);
        var initialDistance = Vector3.Distance(m_Camera.transform.position, Caption.position);
        Assert.That(initialLag, Is.GreaterThan(20f),
            "Subtitles must lag smoothly behind an abrupt gaze turn instead of snapping rigidly.");
        Assert.That(initialDistance, Is.GreaterThan(0.55f),
            "Delayed spherical follow must never cut through the player's face during large turns.");

        var turnStart = Time.unscaledTime;
        var midLagSampled = false;
        var midLag = initialLag;
        while (Time.unscaledTime - turnStart < 1.6f)
        {
            yield return null;
            var elapsed = Time.unscaledTime - turnStart;
            if (!midLagSampled && elapsed >= 0.18f)
            {
                midLag = (float)lagProp.GetValue(follow);
                midLagSampled = true;
            }
        }

        Assert.That(midLagSampled, Is.True);
        Assert.That(midLag, Is.LessThan(initialLag - 5f),
            "Subtitles must visibly glide toward the new gaze direction during the transition.");
        var settledLag = (float)lagProp.GetValue(follow);
        Assert.That(settledLag, Is.LessThan(0.5f),
            "Subtitles must finish settling onto the new gaze direction.");

        var position = m_Camera.WorldToViewportPoint(Caption.position);
        Assert.That(position.x, Is.EqualTo(0.5f).Within(0.01f));
        Assert.That(position.y, Is.EqualTo(0.3f).Within(0.01f));
        Assert.That(position.z, Is.EqualTo(0.7f).Within(0.01f));
        Assert.That(Caption.lossyScale.x / position.z, Is.EqualTo(0.001f / 1.2f).Within(0.00001f),
            "Moving subtitles nearer must not enlarge them across the player's view.");
        ClickCaption();
        DesktopTestAccess.Invoke(HudType, "SetObjectives", m_Hud, "Updated objective text");
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(Caption.gameObject.activeSelf, Is.True);
        Assert.That(dialogueText.text, Is.EqualTo("Silent order 0"));
        Assert.That(VisibleObjectives, Is.Zero);
    }

    [UnityTest]
    public IEnumerator FamilyVoicesFollowTheCurrentCaptionAndClearWithoutSpeakingSpeakerLabels()
    {
        var text = Caption.Find("Dialogue").GetComponent<Text>();
        var voice = m_Hud.transform.Find("Dialogue Voice").GetComponent<AudioSource>();
        void Show(string line) => DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud, line);
        Show("Mom: 10:16 PM? You told me you were asleep!");
        Assert.That(text.text, Is.EqualTo("10:16 PM? You told me you were asleep!"));
        Assert.That(text.color.r, Is.GreaterThan(text.color.b));
        var first = voice.clip;
        Assert.That(first.name, Does.EndWith("_Mom"));
        var fade = HudType.GetField("m_FadeAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That((float)fade.GetValue(m_Hud) - Time.unscaledTime, Is.EqualTo(first.length + 2.25f).Within(0.05f));
        yield return null;
        Assert.That(voice.isPlaying, Is.True);

        Show("Dad: Unbelievable! Even the computer is covering for her!");
        Assert.That(text.text, Is.EqualTo("Unbelievable! Even the computer is covering for her!"));
        Assert.That(text.color.b, Is.GreaterThan(text.color.r));
        Assert.That(voice.clip.name, Does.EndWith("_Dad"));
        Show("Daughter: Mom, you promised you wouldn't read my messages!");
        Assert.That(text.text, Is.EqualTo("Mom, you promised you wouldn't read my messages!"));
        Assert.That(text.color, Is.EqualTo(StyleType.GetField("AlyxSubtitle").GetValue(null)));
        Assert.That(voice.clip.name, Does.EndWith("_Daughter"));
        Show("User: Check C:/User/Documents.");
        Assert.That(text.text, Is.EqualTo("Check C:/User/Documents."));
        Assert.That(voice.isPlaying, Is.False, "An unrecorded line must not keep playing the previous voice.");
        Show(string.Empty);
        Assert.That(Caption.gameObject.activeSelf, Is.False);
        Assert.That(voice.clip, Is.Null);
    }

    [UnityTest]
    public IEnumerator DialogueAllowsSpeechAndReadingTimeThenFadesIntoTheNextLine()
    {
        const string greeting = "Agent: Check the photos, then move them.";
        var settings = new SerializedObject(m_Orders);
        settings.FindProperty("m_GreetingSubtitle").stringValue = greeting;
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return BeginDialogue();
        var text = Caption.Find("Dialogue").GetComponent<Text>();
        var opacity = Caption.GetComponent<CanvasGroup>();
        Time.timeScale = 0f;
        var pausedTokens = Tokens;
        var pausedSeconds = SecondsRemaining;
        var start = Time.unscaledTime;
        var fading = false;
        while (text.text == greeting && Time.unscaledTime - start < 7f)
        {
            Assert.That(SecondsRemaining, Is.EqualTo(pausedSeconds), "Speech, reading and fade must all be free.");
            if (Time.unscaledTime - start < 4.3f)
                Assert.That(opacity.alpha, Is.EqualTo(1f), "Six spoken words plus at least two seconds to read.");
            if (!fading && opacity.alpha > 0f && opacity.alpha < 1f)
            {
                fading = true;
                ClickCaption();
                Assert.That(text.text, Is.EqualTo(greeting), "Even a fading line cannot be skipped.");
            }
            yield return null;
        }
        var greetingTime = Time.unscaledTime - start;
        Assert.That(greetingTime, Is.InRange(4.8f, 6.5f));
        Assert.That(fading, Is.True);
        Assert.That(text.text, Is.EqualTo("Silent order 0"));
        Assert.That(opacity.alpha, Is.EqualTo(1f));
        Assert.That(VisibleObjectives, Is.Zero);
        start = Time.unscaledTime;
        while (Caption.gameObject.activeSelf && Time.unscaledTime - start < 6f)
        {
            Assert.That(Tokens, Is.EqualTo(pausedTokens), "No drain between the greeting and first order.");
            yield return null;
        }
        Assert.That(Time.unscaledTime - start, Is.InRange(3.5f, greetingTime - 0.5f));
        Assert.That(VisibleObjectives, Is.EqualTo(1));
        Assert.That(Index, Is.Zero, "Finishing dialogue reveals an order; it must not complete it.");
        var resumedAt = Time.unscaledTime;
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(Tokens, Is.LessThan(pausedTokens), "The budget must resume without further movement.");
        Assert.That(pausedSeconds - SecondsRemaining, Is.LessThanOrEqualTo(Time.unscaledTime - resumedAt + 0.01f),
            "Resuming must not charge time spent reading.");
    }

    [UnityTest]
    public IEnumerator SubtitlesStayWorldUprightWhenHeadRolls()
    {
        yield return BeginDialogue();
        m_Camera.transform.rotation = Quaternion.Euler(6f, 25f, 22f);
        var start = Time.unscaledTime;
        while (Time.unscaledTime - start < 1.5f)
            yield return null;

        Assert.That(Vector3.Dot(Caption.up, Vector3.up), Is.GreaterThan(0.98f),
            "Subtitles must remain comfortably level with the world horizon when the player tilts their head.");
    }

    [UnityTest]
    public IEnumerator ControllerTriggerCannotTargetOrSkipSubtitles()
    {
        yield return BeginDialogue();
        yield return null;
        var ray = new GameObject("Subtitle Controller").AddComponent<XRRayInteractor>();
        ray.transform.position = m_Camera.transform.position + m_Camera.transform.forward * 0.4f;
        ray.transform.rotation = Quaternion.LookRotation(Caption.position - ray.transform.position, m_Camera.transform.up);
        ray.maxRaycastDistance = 2f;
        ray.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        yield return null;
        yield return null;
        Assert.That(ray.TryGetCurrentUIRaycastResult(out var hit) && hit.gameObject.transform.IsChildOf(Caption), Is.False);
        ray.uiPressInput.manualPerformed = true;
        yield return null;
        yield return null;
        ray.uiPressInput.manualPerformed = false;
        yield return null;
        yield return null;
        Assert.That(Caption.gameObject.activeSelf, Is.True);
        Assert.That(VisibleObjectives, Is.Zero);
    }

    [UnityTest]
    public IEnumerator EarlyCompletionAndPresortedOrdersCannotOverlapOrSkipDialogue()
    {
        yield return BeginDialogue();
        for (var index = 0; index < 2; index++)
        {
            var file = m_Files[index];
            DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, m_Folder);
            file.gameObject.SetActive(false);
        }
        for (var index = 0; index < 2; index++)
        {
            Assert.That(VisibleObjectives, Is.EqualTo(index), "Future objectives must stay hidden until their dialogue ends.");
            Assert.That(Index, Is.EqualTo(index));
            Assert.That(Caption.gameObject.activeSelf, Is.True);
            Assert.That(Caption.Find("Dialogue").GetComponent<Text>().text, Is.EqualTo($"Silent order {index}"));
            yield return DesktopTestAccess.ElapseDialogue($"Silent order {index}");
            Assert.That(VisibleObjectives, Is.EqualTo(index + 1));
            var deadline = Time.unscaledTime + 2f;
            while (Index == index && Time.unscaledTime < deadline)
                yield return null;
            Assert.That(Index, Is.EqualTo(index + 1));
        }
        Assert.That(Caption.Find("Dialogue").GetComponent<Text>().text, Is.EqualTo("Silent order 2"));
        yield return DesktopTestAccess.ElapseDialogue("Silent order 2");
        yield return null;
        Assert.That((bool)OrdersType.GetProperty("isComplete").GetValue(m_Orders), Is.False);
        Assert.That(Index, Is.EqualTo(2), "The last order still needs its file; final-action completion is tested in the scene flow.");
        Assert.That(Caption.gameObject.activeSelf, Is.False);
        Assert.That(m_Hud.transform.Find("Dialogue Voice").GetComponent<AudioSource>().isPlaying, Is.False);
    }

    [UnityTest]
    public IEnumerator DisablingOrdersClearsCaption()
    {
        yield return BeginDialogue();
        Assert.That(Caption.gameObject.activeSelf, Is.True);
        ((Behaviour)m_Orders).enabled = false;
        yield return null;
        Assert.That(Caption.gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator FirstDialogueWaitsForWalkingThenTwoSecondsEvenWhenOrdersAreAlreadySorted()
    {
        yield return VerifyMovementDelay(false);
    }

    [UnityTest]
    public IEnumerator FirstDialogueWaitsForRigLocomotionThenTwoSeconds()
    {
        yield return VerifyMovementDelay(true);
    }

    IEnumerator VerifyMovementDelay(bool moveRig)
    {
        Assert.That(new SerializedObject(m_Orders).FindProperty("m_FirstOrderDelay").floatValue, Is.EqualTo(2f));
        foreach (var file in m_Files)
        {
            DesktopTestAccess.Invoke(FileType, "AssignStoredFolder", file, m_Folder);
            file.gameObject.SetActive(false);
        }
        var rig = new GameObject("Movement Test Rig").transform;
        m_Camera.transform.SetParent(rig, true);
        var hand = new GameObject("Left Controller").transform;
        hand.SetParent(rig, false);
        m_Camera.transform.localPosition = new Vector3(0.3f, 1.6f, 0.2f);
        m_Orders.gameObject.SetActive(true);
        yield return null;
        yield return null;
        var idleStartedAt = Time.unscaledTime;
        var initialPosition = m_Camera.transform.position;
        while (Time.unscaledTime - idleStartedAt < 5.5f)
        {
            m_Camera.transform.rotation = Quaternion.Euler(20f, Time.unscaledTime * 90f, 0f);
            hand.localPosition = Vector3.right * Mathf.Sin(Time.unscaledTime);
            rig.RotateAround(m_Camera.transform.position, Vector3.up, 10f);
            m_Camera.transform.position = initialPosition + new Vector3(0.01f * Mathf.Sin(Time.unscaledTime), 0.05f, 0f);
            Assert.That(Caption.gameObject.activeSelf, Is.False, "Looking, turning and hand movement must not start dialogue.");
            yield return null;
        }
        Assert.That(Tokens, Is.EqualTo(10000), "Looking, turning and tracking jitter must not start the budget.");
        var startedAt = Time.unscaledTime;
        if (moveRig)
            rig.position += Vector3.forward * 0.2f;
        else
            m_Camera.transform.position += Vector3.forward * 0.2f;
        while (Time.unscaledTime - startedAt < 1.9f)
        {
            Assert.That(Caption.gameObject.activeSelf, Is.False, "The first dialogue must not appear early.");
            Assert.That(Index, Is.Zero, "Pre-sorted files must not bypass the first dialogue.");
            yield return null;
        }
        Assert.That(Tokens, Is.LessThan(10000), "The opening delay is active play time.");
        while (!Caption.gameObject.activeSelf && Time.unscaledTime - startedAt < 2.5f)
            yield return null;
        Assert.That(Time.unscaledTime - startedAt, Is.GreaterThanOrEqualTo(2f));
        Assert.That(Caption.gameObject.activeSelf, Is.True);
        Assert.That(Caption.Find("Dialogue").GetComponent<Text>().text, Is.EqualTo("Silent order 0"));
        Assert.That(Index, Is.Zero);
    }

    [UnityTest]
    public IEnumerator GreetingAndOrderIgnoreClicksAndRevealOnlyAfterTheOrderFinishes()
    {
        var settings = new SerializedObject(m_Orders);
        settings.FindProperty("m_GreetingSubtitle").stringValue = "Hi Agent, Could you help me organize my computer?";
        settings.ApplyModifiedPropertiesWithoutUndo();
        yield return BeginDialogue();
        Assert.That(VisibleObjectives, Is.Zero);
        Assert.That(Caption.Find("Dialogue").GetComponent<Text>().text,
            Is.EqualTo("Hi Agent, Could you help me organize my computer?"));
        ClickCaption();
        yield return DesktopTestAccess.ElapseDialogue("Hi Agent, Could you help me organize my computer?");
        Assert.That(VisibleObjectives, Is.Zero, "Finishing the greeting must not reveal the first order.");
        Assert.That(Caption.gameObject.activeSelf, Is.True);
        Assert.That(Caption.Find("Dialogue").GetComponent<Text>().text, Is.EqualTo("Silent order 0"));
        ClickCaption();
        yield return DesktopTestAccess.ElapseDialogue("Silent order 0");
        Assert.That(VisibleObjectives, Is.EqualTo(1));
        yield return null;
        Assert.That(Index, Is.Zero, "Finishing an order's dialogue does not complete its task.");
        Assert.That(Caption.gameObject.activeSelf, Is.False);
    }

    void ClickCaption()
    {
        ExecuteEvents.Execute(Caption.gameObject, new PointerEventData(EventSystem.current)
            { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
    }

    [UnityTest]
    public IEnumerator SubtitlesRenderInFrontOfOpaqueGeometry()
    {
        yield return BeginDialogue();
        ((Behaviour)m_Orders).enabled = false;
        var occluder = GameObject.CreatePrimitive(PrimitiveType.Cube);
        occluder.transform.position = Vector3.forward * 0.6f;
        occluder.transform.localScale = new Vector3(3f, 3f, 0.1f);
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetColor("_BaseColor", Color.green);
        occluder.GetComponent<Renderer>().sharedMaterial = material;
        var target = new RenderTexture(800, 600, 24);
        var pixels = new Texture2D(800, 600, TextureFormat.RGB24, false);
        var oldTarget = RenderTexture.active;
        var oldCameraTarget = m_Camera.targetTexture;
        try
        {
            m_Camera.targetTexture = target;
            m_Camera.aspect = 800f / 600f;
            DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud,
                "Now sort the files in Math by type.");
            Canvas.ForceUpdateCanvases();
            var graphics = Caption.GetComponentsInChildren<Graphic>();
            var overlay = graphics[0].material;
            foreach (var graphic in graphics)
                graphic.material = null;
            var obscured = CountSubtitlePixels(m_Camera, target, pixels);
            foreach (var graphic in graphics)
                graphic.material = overlay;
            var visible = CountSubtitlePixels(m_Camera, target, pixels);
            Assert.That(obscured, Is.LessThan(10), "The test geometry must obscure a normal world-space subtitle.");
            Assert.That(visible, Is.GreaterThan(100), "Warm yellow subtitle glyphs must render through the opaque occluder.");
        }
        finally
        {
            m_Camera.targetTexture = oldCameraTarget;
            RenderTexture.active = oldTarget;
            Object.Destroy(target);
            Object.Destroy(pixels);
            Object.Destroy(occluder);
            Object.Destroy(material);
        }
    }

    [UnityTest]
    public IEnumerator SubtitlesRenderOverTransparentGeometryAndCloserWorldUi()
    {
        yield return BeginDialogue();
        ((Behaviour)m_Orders).enabled = false;

        // Place a closer URP transparent 3D wall between the camera (z=0.2) and subtitle (z=0.9).
        var transparentWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        transparentWall.transform.position = m_Camera.transform.position + m_Camera.transform.forward * 0.45f;
        transparentWall.transform.localScale = new Vector3(3f, 3f, 0.05f);
        var transparentMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        transparentMaterial.SetFloat("_Surface", 1f);
        transparentMaterial.SetFloat("_Blend", 0f);
        transparentMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        transparentMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        transparentMaterial.SetInt("_ZWrite", 0);
        transparentMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        transparentMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        transparentMaterial.SetColor("_BaseColor", new Color(0.02f, 0.35f, 0.85f, 0.95f));
        transparentWall.GetComponent<Renderer>().sharedMaterial = transparentMaterial;

        // Place an even closer world-space UI canvas with an opaque blue card overlapping the subtitle.
        var closerUi = new GameObject("Closer World UI", typeof(RectTransform), typeof(Canvas));
        var closerCanvas = closerUi.GetComponent<Canvas>();
        closerCanvas.renderMode = RenderMode.WorldSpace;
        closerCanvas.worldCamera = m_Camera;
        closerCanvas.sortingOrder = 400;
        var closerRect = (RectTransform)closerUi.transform;
        closerRect.sizeDelta = new Vector2(1400f, 900f);
        closerRect.localScale = Vector3.one * 0.001f;
        closerRect.position = m_Camera.transform.position + m_Camera.transform.forward * 0.35f;
        closerRect.rotation = m_Camera.transform.rotation;
        var blocker = new GameObject("Blocker", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        blocker.transform.SetParent(closerRect, false);
        blocker.rectTransform.anchorMin = Vector2.zero;
        blocker.rectTransform.anchorMax = Vector2.one;
        blocker.rectTransform.offsetMin = Vector2.zero;
        blocker.rectTransform.offsetMax = Vector2.zero;
        blocker.color = new Color(0.04f, 0.16f, 0.72f, 1f);

        var target = new RenderTexture(800, 600, 24);
        var pixels = new Texture2D(800, 600, TextureFormat.RGB24, false);
        var oldTarget = RenderTexture.active;
        var oldCameraTarget = m_Camera.targetTexture;
        try
        {
            m_Camera.targetTexture = target;
            m_Camera.aspect = 800f / 600f;
            DesktopTestAccess.Invoke(HudType, "SetDialogueSubtitle", m_Hud,
                "You deal with the Combine situation.");
            yield return null;
            Canvas.ForceUpdateCanvases();

            var dialogueGraphic = Caption.Find("Dialogue").GetComponent<Graphic>();
            Assert.That(dialogueGraphic.material, Is.Not.Null);
            Assert.That(dialogueGraphic.material.renderQueue,
                Is.GreaterThanOrEqualTo((int)UnityEngine.Rendering.RenderQueue.Overlay),
                "Subtitle overlay material must render in the Overlay queue so closer transparents cannot cover it.");

            var visible = CountSubtitlePixels(m_Camera, target, pixels);
            Assert.That(visible, Is.GreaterThan(100),
                "Subtitles must render cleanly on top of closer transparent 3D objects and overlapping world-space UI.");
        }
        finally
        {
            m_Camera.targetTexture = oldCameraTarget;
            RenderTexture.active = oldTarget;
            Object.Destroy(target);
            Object.Destroy(pixels);
            Object.Destroy(transparentWall);
            Object.Destroy(transparentMaterial);
            Object.Destroy(closerUi);
        }
    }

    static int CountSubtitlePixels(Camera camera, RenderTexture target, Texture2D pixels)
    {
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        var count = 0;
        var colors = pixels.GetPixels();
        var corners = new Vector3[4];
        camera.transform.Find("Dialogue Subtitles Canvas/Dialogue").GetComponent<RectTransform>().GetWorldCorners(corners);
        var min = camera.WorldToViewportPoint(corners[0]);
        var max = camera.WorldToViewportPoint(corners[2]);
        for (var y = Mathf.Max(0, Mathf.FloorToInt(min.y * target.height)); y < Mathf.Min(target.height, Mathf.CeilToInt(max.y * target.height)); y++)
            for (var x = Mathf.Max(0, Mathf.FloorToInt(min.x * target.width)); x < Mathf.Min(target.width, Mathf.CeilToInt(max.x * target.width)); x++)
            {
                var color = colors[y * target.width + x];
                if (color.r > 0.75f && color.g > 0.70f && color.b > 0.30f)
                    count++;
            }
        return count;
    }
}
