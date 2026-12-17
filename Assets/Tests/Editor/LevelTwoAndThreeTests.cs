using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

public sealed class LevelTwoAndThreeTests
{
    static readonly Type LevelOneType = RuntimeType("LevelOneOrders");
    static readonly Type LevelTwoType = RuntimeType("LevelTwoDiscoveryOrders");
    static readonly Type LevelThreeType = RuntimeType("LevelThreeConflictOrders");
    static readonly Type FileType = RuntimeType("DesktopFileItem");
    static readonly Type FolderType = RuntimeType("FolderDropTarget");
    static readonly Type BinType = RuntimeType("RecycleBin");
    static readonly Type HudType = RuntimeType("DesktopGameHud");
    static readonly Type ControllerType = RuntimeType("FolderDesktopController");
    static readonly Type NavigatorType = RuntimeType("FolderSceneNavigator");
    static readonly Type FlowType = RuntimeType("LevelCompletionFlow");
    static readonly Type BudgetType = RuntimeType("DesktopTokenBudget");
    Keyboard m_AddedKeyboard;
    Mouse m_AddedMouse;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (m_AddedKeyboard != null && m_AddedKeyboard.added)
            InputSystem.RemoveDevice(m_AddedKeyboard);
        if (m_AddedMouse != null && m_AddedMouse.added)
            InputSystem.RemoveDevice(m_AddedMouse);
        m_AddedKeyboard = null;
        m_AddedMouse = null;
        if (Application.isPlaying)
            yield return new ExitPlayMode();
    }

    void EnsureInputDevices()
    {
        if (Keyboard.current == null)
            m_AddedKeyboard = InputSystem.AddDevice<Keyboard>();
        if (Mouse.current == null)
            m_AddedMouse = InputSystem.AddDevice<Mouse>();
    }

    static IEnumerator LoadScene(string scenePath)
    {
        var op = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
        Assert.That(op, Is.Not.Null, "Could not load scene: " + scenePath);
        while (!op.isDone)
            yield return null;
        yield return null;
    }

    [Test]
    public void TokenBudgetsAreCalibratedForRealisticHumanVrPlayers()
    {
        var l2Limit = (float)LevelTwoType.GetField("TimeLimitSeconds").GetRawConstantValue();
        var l3Limit = (float)LevelThreeType.GetField("TimeLimitSeconds").GetRawConstantValue();
        var overrideCost = (int)LevelThreeType.GetField("DefaultOverrideTokenCost").GetRawConstantValue();
        Assert.That(l2Limit, Is.EqualTo(180f));
        Assert.That(l3Limit, Is.EqualTo(255f));
        Assert.That(overrideCost, Is.EqualTo(300));

        // Level 2 human VR timing model (active seconds, excluding dialogue reading and room load fades):
        // Order 1 (Trash Bin -> Desktop): fast 8s, average 13s, cautious 18s
        // Order 2 (This Computer/D:/Microsoft Games/Minecraft/launcher.exe -> Desktop): fast 25s, average 42s, cautious 56s
        // Order 3 (This Computer/C:/Program Files/Wechat/userdata/chat-history/November/25th/Jason.txt -> Desktop): fast 38s, average 64s, cautious 86s
        AssertBudgetOutcome(l2Limit, 0, 8f + 25f + 38f, 45f, 70f, false, "Level 2 fast player");
        AssertBudgetOutcome(l2Limit, 0, 13f + 42f + 64f, 20f, 45f, false, "Level 2 average player");
        AssertBudgetOutcome(l2Limit, 0, 18f + 56f + 86f, 5f, 20f, false, "Level 2 cautious player");
        AssertBudgetOutcome(l2Limit, 0, 185f, 0f, 0f, true, "Level 2 stalled player");

        // Level 3 human VR timing model across 6 phases + 5 conflict override spikes (5 * 300 = 1500 tokens = 15%):
        // Shortest valid branch (P1 6-10-14, P2 24-36-46, P3 Dad 7-11-15, P4 Daughter 7-11-15, P5 Mom 30-44-54, P6 Mom 22-30-38)
        var l3Overrides = 5 * overrideCost;
        AssertBudgetOutcome(l3Limit, l3Overrides, 6f + 24f + 7f + 7f + 30f + 22f, 35f, 60f, false, "Level 3 fast (short branch)");
        AssertBudgetOutcome(l3Limit, l3Overrides, 10f + 36f + 11f + 11f + 44f + 30f, 18f, 40f, false, "Level 3 average (short branch)");
        AssertBudgetOutcome(l3Limit, l3Overrides, 14f + 46f + 15f + 15f + 54f + 38f, 4f, 20f, false, "Level 3 cautious (short branch)");

        // Longest valid branch (P1 6-10-12, P2 24-36-44, P3 Daughter 20-29-35, P4 Mom 18-26-31, P5 Dad 32-44-50, P6 Daughter 18-23-28)
        AssertBudgetOutcome(l3Limit, l3Overrides, 6f + 24f + 20f + 18f + 32f + 18f, 30f, 55f, false, "Level 3 fast (long branch)");
        AssertBudgetOutcome(l3Limit, l3Overrides, 10f + 36f + 29f + 26f + 44f + 23f, 12f, 32f, false, "Level 3 average (long branch)");
        AssertBudgetOutcome(l3Limit, l3Overrides, 12f + 44f + 35f + 31f + 50f + 28f, 3f, 15f, false, "Level 3 cautious (long branch)");
        AssertBudgetOutcome(l3Limit, l3Overrides, 220f, 0f, 0f, true, "Level 3 stalled player");
    }

    static void AssertBudgetOutcome(float timeLimit, int overrideTokens, float activeSeconds,
        float minPercentRemaining, float maxPercentRemaining, bool expectDepleted, string label)
    {
        var budget = Activator.CreateInstance(BudgetType, timeLimit, Vector3.zero);
        // Simulate horizontal head movement to start budget, then dialogue pauses (must not burn tokens).
        DesktopTestAccess.Invoke(BudgetType, "Tick", budget, Vector3.right * 0.25f, 0.016f, true);
        DesktopTestAccess.Invoke(BudgetType, "Tick", budget, Vector3.right * 0.25f, 45f, true);
        Assert.That((int)BudgetType.GetProperty("tokensRemaining").GetValue(budget), Is.EqualTo(10000),
            label + ": paused dialogue reading must not consume tokens.");

        if (overrideTokens > 0)
            DesktopTestAccess.Invoke(BudgetType, "SpendTokens", budget, overrideTokens);
        DesktopTestAccess.Invoke(BudgetType, "AdvanceActiveSeconds", budget, activeSeconds);

        var tokens = (int)BudgetType.GetProperty("tokensRemaining").GetValue(budget);
        var depleted = (bool)BudgetType.GetProperty("isDepleted").GetValue(budget);
        var percent = tokens / 100f;
        Assert.That(depleted, Is.EqualTo(expectDepleted), $"{label}: expected depleted={expectDepleted}, got {percent:F1}% left");
        Assert.That(percent, Is.InRange(minPercentRemaining, maxPercentRemaining),
            $"{label}: expected {minPercentRemaining:F0}%-{maxPercentRemaining:F0}% tokens remaining, got {percent:F1}%");
    }

    [UnityTest]
    public IEnumerator ContinuousPlaythroughFromLevelOneThroughLevelTwoAndLevelThreeEndsAtBlackFutureTextScreen()
    {
        yield return new EnterPlayMode();
        EnsureInputDevices();
        yield return LoadScene("Assets/Scenes/level one.unity");

        var hud = Find(HudType);
        var controller = Find(ControllerType);
        var navigator = hud.GetComponent(NavigatorType);
        var bin = Find(BinType);
        var ray = CreateRay();

        // --- LEVEL 1 ---
        var levelOne = Find(LevelOneType);
        foreach (var file in All(FileType).Where(f => f.name.StartsWith("Screenshot")))
            Assert.That((bool)Call(bin, "Recycle", file), Is.True);
        MovePlayer(0.25f);
        yield return DismissDialogue("Hi Agent, Could you help me organize my computer?");
        yield return DismissDialogue("Move all the literature essays into the English folder.");
        yield return EnterPath(controller, navigator, "Schoolwork");
        var essay = Find(FileType, "ShakespeareLitEssay.docx");
        yield return Store(essay, (Component)FileType.GetProperty("correctFolder").GetValue(essay));
        yield return DismissDialogue("Within the math folder, move all the files into their corresponding file type folders.");
        yield return EnterPath(controller, navigator, "Math");
        foreach (var name in new[] { "Pre-Cal Notes.docx", "MathematicsCore2019.pdf", "3rdMTPresentation.pptx" })
        {
            var file = Find(FileType, name);
            yield return Store(file, (Component)FileType.GetProperty("correctFolder").GetValue(file));
        }
        yield return ConfirmTransition("Proceed to Level 2");
        var levelTwo = (Behaviour)hud.GetComponent(LevelTwoType);
        yield return WaitForChapterActivation(levelTwo, "Level Two failed to activate after Level One.");

        // --- LEVEL 2 (3 physical snooping orders) ---
        MovePlayer(0.25f);
        yield return DismissDialogueStartingWith("Mom: She rushed to empty her screen");
        Assert.That(WallText(), Does.Contain("Desktop/Trash Bin"));
        var shot = Find(FileType, "Screenshot 2026-12-1 221603.png");
        Call(controller, "OpenBin", bin, true);
        Assert.That((bool)Call(controller, "TryExtractFile", shot, ray, SafeDesktopPoint()), Is.True);
        ray.EndManualInteraction();
        yield return null;

        yield return DismissDialogueStartingWith("Dad: I knew that laptop fan wasn't running for homework.");
        yield return EnterPath(controller, navigator, "This Computer", "D:", "Microsoft Games", "Minecraft");
        var launcher = Find(FileType, "launcher.exe");
        Grab(ray, launcher);
        yield return ReturnToDesktop(navigator);
        ReleaseOnDesktop(ray, launcher);
        yield return null;

        yield return DismissDialogueStartingWith("Mom: Hold on, I hear her coming upstairs");
        yield return EnterPath(controller, navigator, "This Computer", "C:", "Program Files", "Wechat",
            "userdata", "chat-history", "November", "25th");
        var jason = Find(FileType, "Jason.txt");
        Assert.That((bool)Call(controller, "TryExtractFile", jason, ray, Camera.main.transform.position + Camera.main.transform.forward * 1.1f), Is.True);
        yield return ReturnToDesktop(navigator);
        ReleaseOnDesktop(ray, jason);
        yield return null;

        yield return ConfirmTransition("Proceed to Level 3");
        var levelThree = (Behaviour)hud.GetComponent(LevelThreeType);
        yield return WaitForChapterActivation(levelThree, "Level Three failed to activate after Level Two.");
        Assert.That(levelTwo.enabled, Is.False);
        Assert.That(Get<string>(navigator, "currentPath"), Is.EqualTo("Desktop"));
        foreach (var clue in new[] { "Screenshot 2026-12-1 221603.png", "launcher.exe", "Jason.txt" })
            Assert.That(Find(FileType, clue).gameObject.activeInHierarchy, Is.True, clue);

        // --- LEVEL 3 (Branch A: Daughter -> Mom -> Dad -> Daughter -> Dad -> Mom climax) ---
        MovePlayer(0.25f);
        yield return DismissDialogueStartingWith("Daughter: Wait... why is my deleted screenshot back on my Desktop?!");
        yield return DismissDialogueStartingWith("Mom: Don't look at me");
        yield return DismissDialogueStartingWith("Dad: You're the one who dug through her Trash Bin");
        yield return DismissDialogueStartingWith("Daughter: This is MY computer!");
        Assert.That(WallText(), Does.Contain("[Daughter] Drop Screenshot 2026-12-1 221603.png into the Trash Bin."));

        // Phase 1: Daughter -> Trash Bin
        Assert.That((bool)Call(bin, "Recycle", shot), Is.True);
        yield return null;

        // Phase 2: Mom Hijack (300 override tokens spent) -> C:/User/Pictures
        Assert.That(Get<int>(levelThree, "totalOverrideTokensSpent"), Is.EqualTo(300));
        yield return DismissDialogueStartingWith("Mom: Oh no you don't!");
        yield return DismissDialogueStartingWith("Mom: Agent, override her!");
        Call(controller, "OpenBin", bin, true);
        Assert.That((bool)Call(controller, "TryExtractFile", shot, ray, SafeDesktopPoint()), Is.True);
        yield return EnterPath(controller, navigator, "This Computer", "C:", "User");
        ray.EndManualInteraction();
        yield return Store(shot, FindFolderByPath(navigator, "This Computer/C:/User/Pictures"));

        // Phase 3: 2-Way (Dad vs. Daughter on launcher.exe) -> Choose Dad (Trash Bin)
        Assert.That(Get<int>(levelThree, "totalOverrideTokensSpent"), Is.EqualTo(600));
        yield return DismissDialogueStartingWith("Dad: Enough about the screenshot");
        yield return DismissDialogueStartingWith("Daughter: Don't you dare delete my game!");
        Assert.That(WallText(), Does.Contain("[Dad] Delete launcher.exe"));
        Assert.That(WallText(), Does.Contain("[Daughter] Return launcher.exe"));
        yield return ReturnToDesktop(navigator);
        Assert.That((bool)Call(bin, "Recycle", launcher), Is.True);
        yield return null;

        // Phase 4: 2-Way (Mom vs. Daughter on Jason.txt) -> Daughter reacts to Phase 3, then Choose Daughter (Trash Bin)
        Assert.That(Get<int>(levelThree, "totalOverrideTokensSpent"), Is.EqualTo(900));
        yield return DismissDialogueStartingWith("Daughter: Are you serious?! You actually sided with Dad");
        yield return DismissDialogueStartingWith("Mom: Forget the game");
        yield return DismissDialogueStartingWith("Daughter: That's a private conversation, Mom!");
        Assert.That(WallText(), Does.Contain("[Mom] Store Jason.txt"));
        Assert.That(WallText(), Does.Contain("[Daughter] Delete Jason.txt"));
        Assert.That((bool)Call(bin, "Recycle", jason), Is.True);
        yield return null;

        // Phase 5: 2-Way Infighting (Dad vs. Mom on wechat.exe) -> Mom reacts to Phase 4, then Choose Dad (Trash Bin)
        Assert.That(Get<int>(levelThree, "totalOverrideTokensSpent"), Is.EqualTo(1200));
        yield return DismissDialogueStartingWith("Mom: Why are you hiding a chat log");
        yield return DismissDialogueStartingWith("Dad: This whole mess started because YOU let her install WeChat!");
        yield return DismissDialogueStartingWith("Mom: Don't delete WeChat");
        Assert.That(WallText(), Does.Contain("[Dad] Move wechat.exe"));
        Assert.That(WallText(), Does.Contain("[Mom] Back up wechat.exe"));
        yield return EnterPath(controller, navigator, "This Computer", "C:", "Program Files", "Wechat");
        var wechatExe = Find(FileType, "wechat.exe");
        Grab(ray, wechatExe);
        yield return ReturnToDesktop(navigator);
        ray.EndManualInteraction();
        Assert.That((bool)Call(bin, "Recycle", wechatExe), Is.True);
        yield return null;

        // Phase 6: 3-Way Climax -> Mom reacts to Phase 5, all 3 orders visible -> Choose Mom (ShakespeareLitEssay -> Desktop)
        Assert.That(Get<int>(levelThree, "totalOverrideTokensSpent"), Is.EqualTo(1500));
        yield return DismissDialogueStartingWith("Mom: Great—now how is she supposed to message me");
        yield return DismissDialogueStartingWith("Daughter: STOP ALL OF THIS!");
        yield return DismissDialogueStartingWith("Mom: Agent, ignore her");
        yield return DismissDialogueStartingWith("Dad: No! Bring Pre-Cal Notes.docx");
        var wall = WallText();
        Assert.That(wall, Does.Contain("[Daughter] Move Screenshot 2026-12-1 221603.png"));
        Assert.That(wall, Does.Contain("[Mom] Bring ShakespeareLitEssay.docx"));
        Assert.That(wall, Does.Contain("[Dad] Bring Pre-Cal Notes.docx"));

        yield return EnterPath(controller, navigator, "Schoolwork", "English");
        Assert.That((bool)Call(controller, "TryExtractFile", essay, ray, Camera.main.transform.position + Camera.main.transform.forward * 1.1f), Is.True);
        yield return ReturnToDesktop(navigator);
        ReleaseOnDesktop(ray, essay);
        yield return null;
        yield return null;

        Assert.That(Get<bool>(levelThree, "isComplete"), Is.True);
        Assert.That(Get<int>(levelThree, "daughterChoices"), Is.EqualTo(2));
        Assert.That(Get<int>(levelThree, "dadChoices"), Is.EqualTo(2));
        Assert.That(Get<int>(levelThree, "momChoices"), Is.EqualTo(2));
        Assert.That(Locked, Is.True);

        var flow = hud.GetComponent(FlowType);
        yield return WaitForBlackCompletion(flow);
        Assert.That(Confirmation().GetComponentInChildren<Text>().text, Is.EqualTo("Quit game"));
        var texts = Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Select(t => t.text).ToArray();
        Assert.That(texts, Has.Some.EqualTo("Congratulations!"));
        Assert.That(texts, Has.Some.Contains("Future ending text will be displayed here."));
    }

    [UnityTest]
    public IEnumerator StandaloneLevelThreeStartsWithAllThreeSnoopingTracesAndSupportsAlternateConflictBranches()
    {
        yield return new EnterPlayMode();
        EnsureInputDevices();
        yield return LoadScene("Assets/Scenes/level three.unity");

        var hud = Find(HudType);
        var controller = Find(ControllerType);
        var navigator = hud.GetComponent(NavigatorType);
        var bin = Find(BinType);
        var levelThree = Find(LevelThreeType);
        var ray = CreateRay();

        // Verify standalone Level 2 end-state on Desktop.
        Assert.That(All(LevelOneType), Is.Empty);
        Assert.That(All(LevelTwoType), Is.Empty);
        Assert.That(Get<int>(bin, "recycledCount"), Is.EqualTo(1));
        Assert.That(Get<bool>(Find(FileType, "Screenshot 2026-12-4 083435.png"), "isRecycled"), Is.True);
        foreach (var clue in new[] { "Screenshot 2026-12-1 221603.png", "launcher.exe", "Jason.txt" })
            Assert.That(Find(FileType, clue).gameObject.activeInHierarchy, Is.True, clue);
        foreach (var homework in new[] { "ShakespeareLitEssay.docx", "Pre-Cal Notes.docx", "MathematicsCore2019.pdf", "3rdMTPresentation.pptx" })
            Assert.That(Get<bool>(Find(FileType, homework), "isStored"), Is.True, homework);

        MovePlayer(0.25f);
        yield return DismissDialogueStartingWith("Daughter: Wait... why is my deleted screenshot back on my Desktop?!");
        yield return DismissDialogueStartingWith("Mom: Don't look at me");
        yield return DismissDialogueStartingWith("Dad: You're the one who dug through her Trash Bin");
        yield return DismissDialogueStartingWith("Daughter: This is MY computer!");

        // Phase 1: Daughter -> Trash Bin
        var shot = Find(FileType, "Screenshot 2026-12-1 221603.png");
        var visor = Get<Component>(hud, "visor");
        Assert.That(Get<Transform>(visor, "resolvedWaypointTarget"), Is.Null,
            "The player is already on Desktop and must locate the screenshot independently.");
        Assert.That((bool)Call(bin, "Recycle", shot), Is.True);
        yield return null;

        // Phase 2: Mom -> C:/User/Pictures
        yield return DismissDialogueStartingWith("Mom: Oh no you don't!");
        yield return DismissDialogueStartingWith("Mom: Agent, override her!");
        Assert.That(Get<Transform>(visor, "resolvedWaypointTarget"), Is.SameAs(bin.transform));
        Call(controller, "OpenBin", bin, true);
        Assert.That((bool)Call(controller, "TryExtractFile", shot, ray, SafeDesktopPoint()), Is.True);
        yield return EnterPath(controller, navigator, "This Computer", "C:", "User");
        ray.EndManualInteraction();
        yield return Store(shot, FindFolderByPath(navigator, "This Computer/C:/User/Pictures"));

        // Phase 3: Choose Daughter -> return launcher.exe to Minecraft room (loose drop inside Minecraft!)
        yield return DismissDialogueStartingWith("Dad: Enough about the screenshot");
        yield return DismissDialogueStartingWith("Daughter: Don't you dare delete my game!");
        yield return ReturnToDesktop(navigator);
        var launcher = Find(FileType, "launcher.exe");
        Grab(ray, launcher);
        yield return null;
        Assert.That(Get<Transform>(visor, "resolvedWaypointTarget"), Is.Null,
            "The arrow must not choose between recycling and returning the same file.");
        yield return EnterPath(controller, navigator, "This Computer", "D:", "Microsoft Games", "Minecraft");
        ray.EndManualInteraction();
        yield return null;
        yield return null;

        // Phase 4: Dad reacts to Phase 3 -> Choose Mom -> file Jason.txt in C:/User/Documents
        yield return DismissDialogueStartingWith("Dad: Unbelievable! Even the computer is covering for her!");
        yield return DismissDialogueStartingWith("Mom: Forget the game");
        yield return DismissDialogueStartingWith("Daughter: That's a private conversation, Mom!");
        yield return ReturnToDesktop(navigator);
        var jason = Find(FileType, "Jason.txt");
        Grab(ray, jason);
        yield return EnterPath(controller, navigator, "This Computer", "C:", "User");
        ray.EndManualInteraction();
        yield return Store(jason, FindFolderByPath(navigator, "This Computer/C:/User/Documents"));

        // Phase 5: Daughter reacts to Phase 4 -> Choose Mom -> back up wechat.exe in Wechat/userdata/files
        yield return DismissDialogueStartingWith("Daughter: Mom, you promised you wouldn't read my messages!");
        yield return DismissDialogueStartingWith("Dad: This whole mess started because YOU let her install WeChat!");
        yield return DismissDialogueStartingWith("Mom: Don't delete WeChat");
        yield return ReturnToDesktop(navigator);
        Assert.That(Get<Transform>(visor, "resolvedWaypointTarget"), Is.SameAs(Find(FolderType, "This Computer").transform),
            "Competing orders can still guide the player along a shared route.");
        yield return EnterPath(controller, navigator, "This Computer", "C:", "Program Files", "Wechat");
        var wechatExe = Find(FileType, "wechat.exe");
        Grab(ray, wechatExe);
        yield return EnterPath(controller, navigator, "userdata");
        ray.EndManualInteraction();
        yield return Store(wechatExe, FindFolderByPath(navigator, "This Computer/C:/Program Files/Wechat/userdata/files"));

        // Phase 6: Dad reacts to Phase 5 -> Choose Dad -> Pre-Cal Notes.docx from Schoolwork/Math/Documents onto Desktop
        yield return DismissDialogueStartingWith("Dad: You're lecturing me about boundaries");
        yield return DismissDialogueStartingWith("Daughter: STOP ALL OF THIS!");
        yield return DismissDialogueStartingWith("Mom: Agent, ignore her");
        yield return DismissDialogueStartingWith("Dad: No! Bring Pre-Cal Notes.docx");
        yield return ReturnToDesktop(navigator);
        yield return EnterPath(controller, navigator, "Schoolwork", "Math", "Documents");
        var preCal = Find(FileType, "Pre-Cal Notes.docx");
        Assert.That((bool)Call(controller, "TryExtractFile", preCal, ray, Camera.main.transform.position + Camera.main.transform.forward * 1.1f), Is.True);
        yield return ReturnToDesktop(navigator);
        ReleaseOnDesktop(ray, preCal);
        yield return null;
        yield return null;

        Assert.That(Get<bool>(levelThree, "isComplete"), Is.True);
        Assert.That(Get<int>(levelThree, "daughterChoices"), Is.EqualTo(2));
        Assert.That(Get<int>(levelThree, "momChoices"), Is.EqualTo(3));
        Assert.That(Get<int>(levelThree, "dadChoices"), Is.EqualTo(1));
        yield return WaitForBlackCompletion(hud.GetComponent(FlowType));
        Assert.That(Confirmation().GetComponentInChildren<Text>().text, Is.EqualTo("Quit game"));
    }

    [UnityTest]
    public IEnumerator LevelThreePhaseSixDaughterBranchAlsoCompletesAtBlackEndingScreen()
    {
        yield return new EnterPlayMode();
        EnsureInputDevices();
        yield return LoadScene("Assets/Scenes/level three.unity");

        var hud = Find(HudType);
        var controller = Find(ControllerType);
        var navigator = hud.GetComponent(NavigatorType);
        var bin = Find(BinType);
        var levelThree = Find(LevelThreeType);
        var ray = CreateRay();

        MovePlayer(0.25f);
        yield return DismissDialogueStartingWith("Daughter: Wait... why is my deleted screenshot");
        yield return DismissDialogueStartingWith("Mom: Don't look at me");
        yield return DismissDialogueStartingWith("Dad: You're the one who dug through her Trash Bin");
        yield return DismissDialogueStartingWith("Daughter: This is MY computer!");

        var shot = Find(FileType, "Screenshot 2026-12-1 221603.png");
        Assert.That((bool)Call(bin, "Recycle", shot), Is.True);
        yield return null;

        yield return DismissDialogueStartingWith("Mom: Oh no you don't!");
        yield return DismissDialogueStartingWith("Mom: Agent, override her!");
        Call(controller, "OpenBin", bin, true);
        Assert.That((bool)Call(controller, "TryExtractFile", shot, ray, SafeDesktopPoint()), Is.True);
        yield return EnterPath(controller, navigator, "This Computer", "C:", "User");
        ray.EndManualInteraction();
        yield return Store(shot, FindFolderByPath(navigator, "This Computer/C:/User/Pictures"));

        yield return DismissDialogueStartingWith("Dad: Enough about the screenshot");
        yield return DismissDialogueStartingWith("Daughter: Don't you dare delete my game!");
        yield return ReturnToDesktop(navigator);
        Assert.That((bool)Call(bin, "Recycle", Find(FileType, "launcher.exe")), Is.True);
        yield return null;

        yield return DismissDialogueStartingWith("Daughter: Are you serious?!");
        yield return DismissDialogueStartingWith("Mom: Forget the game");
        yield return DismissDialogueStartingWith("Daughter: That's a private conversation, Mom!");
        Assert.That((bool)Call(bin, "Recycle", Find(FileType, "Jason.txt")), Is.True);
        yield return null;

        yield return DismissDialogueStartingWith("Mom: Why are you hiding a chat log");
        yield return DismissDialogueStartingWith("Dad: This whole mess started");
        yield return DismissDialogueStartingWith("Mom: Don't delete WeChat");
        yield return EnterPath(controller, navigator, "This Computer", "C:", "Program Files", "Wechat");
        var wechatExe = Find(FileType, "wechat.exe");
        Grab(ray, wechatExe);
        yield return ReturnToDesktop(navigator);
        ray.EndManualInteraction();
        Assert.That((bool)Call(bin, "Recycle", wechatExe), Is.True);
        yield return null;

        yield return DismissDialogueStartingWith("Mom: Great—now how is she supposed to message me");
        yield return DismissDialogueStartingWith("Daughter: STOP ALL OF THIS!");
        yield return DismissDialogueStartingWith("Mom: Agent, ignore her");
        yield return DismissDialogueStartingWith("Dad: No! Bring Pre-Cal Notes.docx");

        yield return EnterPath(controller, navigator, "This Computer", "C:", "User", "Pictures");
        Assert.That((bool)Call(controller, "TryExtractFile", shot, ray, Camera.main.transform.position + Camera.main.transform.forward * 1.1f), Is.True);
        yield return ReturnToDesktop(navigator);
        ray.EndManualInteraction();
        Assert.That((bool)Call(bin, "Recycle", shot), Is.True);
        yield return null;

        Assert.That(Get<bool>(levelThree, "isComplete"), Is.True);
        Assert.That(Get<int>(levelThree, "daughterChoices"), Is.EqualTo(3));
        Assert.That(Get<int>(levelThree, "dadChoices"), Is.EqualTo(2));
        Assert.That(Get<int>(levelThree, "momChoices"), Is.EqualTo(1));
        Assert.That(Locked, Is.True);
        yield return WaitForBlackCompletion(hud.GetComponent(FlowType));
        Assert.That(Confirmation().GetComponentInChildren<Text>().text, Is.EqualTo("Quit game"));
    }

    [UnityTest]
    public IEnumerator LevelTwoAndLevelThreeTokenBudgetsPauseDuringDialogueAndRetryIntoOwnScene()
    {
        yield return new EnterPlayMode();
        EnsureInputDevices();
        yield return VerifyPauseTimeoutAndRetry("Assets/Scenes/level two.unity", LevelTwoType, "Mom: She rushed to empty her screen");
        yield return VerifyPauseTimeoutAndRetry("Assets/Scenes/level three.unity", LevelThreeType, "Daughter: Wait... why is my deleted screenshot");
    }

    IEnumerator VerifyPauseTimeoutAndRetry(string scenePath, Type controllerType, string firstLinePrefix)
    {
        yield return LoadScene(scenePath);
        var hud = Find(HudType);
        var controller = Find(controllerType);
        Assert.That(Get<bool>(controller, "hasStarted"), Is.False);
        Assert.That(Get<int>(hud, "tokens"), Is.EqualTo(10000));

        // Move horizontally to trigger the opening delay and first caption.
        MovePlayer(0.25f);
        yield return WaitForDialogueStartingWith(firstLinePrefix);
        Assert.That(Get<bool>(controller, "hasStarted"), Is.True);
        // While the caption stays open, tokens must remain paused at 10000.
        yield return new WaitForSecondsRealtime(0.4f);
        Assert.That(Get<int>(hud, "tokens"), Is.EqualTo(10000),
            $"{scenePath}: tokens must not drain while the player is reading dialogue.");

        // Dismiss dialogue and advance active budget past depletion to verify failure + self-scene retry.
        Camera.main.transform.Find("Dialogue Subtitles Canvas").GetComponent<Button>().onClick.Invoke();
        yield return null;
        var budget = controllerType.GetField("m_Budget", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
        DesktopTestAccess.Invoke(BudgetType, "AdvanceActiveSeconds", budget, 400f);
        yield return null;
        yield return null;

        Assert.That(Get<bool>(controller, "hasFailed"), Is.True);
        Assert.That(Get<int>(hud, "tokens"), Is.EqualTo(0));
        Call(controller, "RetryLevel");
        var deadline = Time.unscaledTime + 10f;
        while (FindOrNull(controllerType) == controller && Time.unscaledTime < deadline)
            yield return null;
        yield return null;
        Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(scenePath));
        Assert.That(Get<bool>(Find(controllerType), "hasFailed"), Is.False);
        Assert.That(Get<int>(Find(HudType), "tokens"), Is.EqualTo(10000));
    }

    static IEnumerator ConfirmTransition(string expectedButtonText)
    {
        var flow = Find(HudType).GetComponent(FlowType);
        yield return WaitForBlackCompletion(flow);
        var button = Confirmation();
        Assert.That(button.GetComponentInChildren<Text>().text, Is.EqualTo(expectedButtonText));
        button.onClick.Invoke();
    }

    static IEnumerator WaitForBlackCompletion(Component flow)
    {
        var deadline = Time.unscaledTime + 15f;
        while (!Get<bool>(flow, "isShowing") && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Get<bool>(flow, "isShowing"), Is.True);
        Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo("Assets/Scenes/transition.unity"));
        Assert.That(Camera.main.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
        Assert.That(Camera.main.backgroundColor, Is.EqualTo(Color.black));
    }

    static IEnumerator WaitForChapterActivation(Behaviour nextChapter, string failureMessage)
    {
        Assert.That(nextChapter, Is.Not.Null, failureMessage);
        var deadline = Time.unscaledTime + 10f;
        while ((Locked || !nextChapter.enabled) && Time.unscaledTime < deadline)
            yield return null;
        yield return null;
        Assert.That(!Locked && nextChapter.enabled, Is.True, failureMessage);
    }

    static void MovePlayer(float rightMeters)
    {
        Camera.main.GetComponentInParent<XROrigin>().transform.position += Vector3.right * rightMeters;
    }

    static Vector3 SafeDesktopPoint() =>
        Camera.main.transform.position + Vector3.forward * 1.4f + Vector3.up * -0.4f;

    static void Grab(XRRayInteractor ray, Component file) =>
        ray.StartManualInteraction((IXRSelectInteractable)file.GetComponent<XRGrabInteractable>());

    static void ReleaseOnDesktop(XRRayInteractor ray, Component file)
    {
        ray.EndManualInteraction();
        file.transform.position = SafeDesktopPoint();
        Physics.SyncTransforms();
    }

    static XRRayInteractor CreateRay()
    {
        foreach (var interactor in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None))
            interactor.enabled = false;
        var ray = new GameObject("Level 2-3 test ray").AddComponent<XRRayInteractor>();
        ray.transform.SetParent(Camera.main.GetComponentInParent<XROrigin>().transform, false);
        ray.interactionManager = Object.FindFirstObjectByType<XRInteractionManager>();
        ray.handedness = InteractorHandedness.Left;
        ray.maxRaycastDistance = 10f;
        return ray;
    }

    static IEnumerator ReturnToDesktop(Component navigator)
    {
        yield return (IEnumerator)Call(navigator, "ReturnToDesktop");
        yield return null;
    }

    static IEnumerator EnterPath(Component controller, Component navigator, params string[] names)
    {
        var parent = (Component)NavigatorType.GetProperty("currentRoomFolder",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(navigator);
        foreach (var name in names)
        {
            var folder = All(FolderType).Single(candidate => Get<string>(candidate, "folderName") == name &&
                (Component)Call(navigator, "ContainingRoom", candidate.transform) == parent);
            Call(controller, "Open", folder, true);
            var deadline = Time.unscaledTime + 8f;
            while (Get<bool>(navigator, "isTransitioning") && Time.unscaledTime < deadline)
                yield return null;
            Assert.That(Get<bool>(navigator, "isTransitioning"), Is.False);
            yield return null;
            if ((bool)FolderType.GetProperty("hasSubfolders").GetValue(folder))
                parent = folder;
        }
    }

    static Component FindFolderByPath(Component navigator, string expectedPath)
    {
        foreach (var folder in All(FolderType))
        {
            var path = (string)DesktopTestAccess.Invoke(NavigatorType, "FolderPath", null, folder, navigator);
            if (path == expectedPath)
                return folder;
        }
        Assert.Fail("Could not find folder at path: " + expectedPath);
        return null;
    }

    static IEnumerator Store(Component file, Component folder)
    {
        var point = (Vector3)FolderType.GetProperty("suctionPoint").GetValue(folder);
        file.transform.position = point + new Vector3(0f, 0.3f, -0.5f);
        Physics.SyncTransforms();
        Assert.That((bool)DesktopTestAccess.Invoke(FolderType, "TryStoreNearest", null, file), Is.True);
        var deadline = Time.unscaledTime + 5f;
        while (!Get<bool>(file, "isStored") && Time.unscaledTime < deadline)
            yield return null;
        Assert.That(Get<bool>(file, "isStored"), Is.True);
        yield return null;
    }

    static IEnumerator WaitForDialogueStartingWith(string prefix)
    {
        var deadline = Time.unscaledTime + 10f;
        while (Time.unscaledTime < deadline)
        {
            var caption = Camera.main.transform.Find("Dialogue Subtitles Canvas");
            if (caption != null && caption.gameObject.activeInHierarchy &&
                caption.Find("Dialogue").GetComponent<Text>().text.StartsWith(prefix, StringComparison.Ordinal) &&
                caption.GetComponent<Button>().interactable)
                yield break;
            yield return null;
        }
        var current = Camera.main.transform.Find("Dialogue Subtitles Canvas")?.Find("Dialogue")?.GetComponent<Text>()?.text;
        Assert.Fail($"Timed out waiting for dialogue starting with '{prefix}'. Current: '{current}'");
    }

    static IEnumerator DismissDialogueStartingWith(string prefix)
    {
        yield return WaitForDialogueStartingWith(prefix);
        Camera.main.transform.Find("Dialogue Subtitles Canvas").GetComponent<Button>().onClick.Invoke();
        yield return null;
        yield return null;
    }

    static IEnumerator DismissDialogue(string expected)
    {
        var deadline = Time.unscaledTime + 10f;
        while (Time.unscaledTime < deadline)
        {
            var caption = Camera.main.transform.Find("Dialogue Subtitles Canvas");
            if (caption != null && caption.gameObject.activeInHierarchy &&
                caption.Find("Dialogue").GetComponent<Text>().text == expected &&
                caption.GetComponent<Button>().interactable)
            {
                caption.GetComponent<Button>().onClick.Invoke();
                yield return null;
                yield return null;
                yield break;
            }
            yield return null;
        }
        Assert.Fail("Timed out waiting for dialogue: " + expected);
    }

    static Button Confirmation() => GameObject.Find("Completion Canvas/Confirm").GetComponent<Button>();
    static bool Locked => (bool)FlowType.GetProperty("gameplayLocked").GetValue(null);
    static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static Component[] All(Type type) => Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None).Cast<Component>().ToArray();
    static Component Find(Type type, string name = null) => All(type).First(item => name == null || item.name == name);
    static Component FindOrNull(Type type) => All(type).FirstOrDefault();
    static T Get<T>(Component item, string property) => (T)item.GetType().GetProperty(property).GetValue(item);
    static object Call(Component item, string method, params object[] arguments) =>
        DesktopTestAccess.Invoke(item.GetType(), method, item, arguments);
    static string WallText() => string.Join("\n", Object.FindObjectsByType(RuntimeType("DesktopWallStatus"), FindObjectsSortMode.None)
        .Cast<Component>().SelectMany(status => status.transform.Find("Boundary West/Wall Status Canvas/Objectives")
            .GetComponentsInChildren<Text>()).Select(text => text.text));
}
