using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class LevelProgressionSetup
{
    public const string LevelOnePath = "Assets/Scenes/level one.unity";
    public const string LevelTwoPath = "Assets/Scenes/level two.unity";
    public const string LevelThreePath = "Assets/Scenes/level three.unity";

    [MenuItem("Tools/Desktop Cleanup/Configure Levels 1-3 Progression")]
    public static void ConfigureAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play mode before configuring level progression.");

        ConfigureLevelOne();
        ConfigureLevelTwo();
        ConfigureLevelThree();
        UpdateBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("LEVEL_PROGRESSION_CONFIGURED: level one, level two, level three and EditorBuildSettings updated.");
    }

    static void ConfigureLevelOne()
    {
        var scene = EditorSceneManager.OpenScene(LevelOnePath, OpenSceneMode.Single);
        var hud = FindSingle<DesktopGameHud>(scene);
        var levelOne = FindSingle<LevelOneOrders>(scene);
        var levelTwo = GetOrAdd<LevelTwoDiscoveryOrders>(hud.gameObject);
        var levelThree = GetOrAdd<LevelThreeConflictOrders>(hud.gameObject);

        ConfigureLevelTwoComponent(scene, levelTwo, levelThree, enabled: false, prepareStandaloneState: false);
        ConfigureLevelThreeComponent(scene, levelThree, enabled: false, prepareStandaloneState: false);

        var levelOneSettings = new SerializedObject(levelOne);
        levelOneSettings.FindProperty("m_NextChapter").objectReferenceValue = levelTwo;
        levelOneSettings.ApplyModifiedPropertiesWithoutUndo();
        levelOne.enabled = true;

        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save level one.");
    }

    static void ConfigureLevelTwo()
    {
        var scene = EditorSceneManager.OpenScene(LevelTwoPath, OpenSceneMode.Single);
        foreach (var stale in All<LevelOneOrders>(scene).ToArray())
            Object.DestroyImmediate(stale);

        var hud = FindSingle<DesktopGameHud>(scene);
        var levelTwo = GetOrAdd<LevelTwoDiscoveryOrders>(hud.gameObject);
        var levelThree = GetOrAdd<LevelThreeConflictOrders>(hud.gameObject);

        ConfigureLevelTwoComponent(scene, levelTwo, levelThree, enabled: true, prepareStandaloneState: true);
        ConfigureLevelThreeComponent(scene, levelThree, enabled: false, prepareStandaloneState: false);
        ClearSerializedObjectives(hud);

        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save level two.");
    }

    static void ConfigureLevelThree()
    {
        Scene scene;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LevelThreePath) == null)
        {
            var source = EditorSceneManager.OpenScene(LevelTwoPath, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(source, LevelThreePath, true))
                throw new InvalidOperationException("Could not create level three from level two.");
            AssetDatabase.ImportAsset(LevelThreePath, ImportAssetOptions.ForceSynchronousImport);
        }

        scene = EditorSceneManager.OpenScene(LevelThreePath, OpenSceneMode.Single);
        foreach (var stale in All<LevelOneOrders>(scene).ToArray())
            Object.DestroyImmediate(stale);
        foreach (var stale in All<LevelTwoDiscoveryOrders>(scene).ToArray())
            Object.DestroyImmediate(stale);

        var hud = FindSingle<DesktopGameHud>(scene);
        var levelThree = GetOrAdd<LevelThreeConflictOrders>(hud.gameObject);

        ConfigureLevelThreeComponent(scene, levelThree, enabled: true, prepareStandaloneState: true);
        ClearSerializedObjectives(hud);

        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save level three.");
    }

    static void ConfigureLevelTwoComponent(Scene scene, LevelTwoDiscoveryOrders controller,
        LevelThreeConflictOrders nextChapter, bool enabled, bool prepareStandaloneState)
    {
        var settings = new SerializedObject(controller);
        settings.FindProperty("m_NextChapter").objectReferenceValue = nextChapter;
        settings.FindProperty("m_FirstOrderDelay").floatValue = 2f;
        settings.FindProperty("m_PrepareStandaloneState").boolValue = prepareStandaloneState;

        var orders = settings.FindProperty("m_Orders");
        orders.arraySize = 3;

        SetLevelTwoOrder(orders.GetArrayElementAtIndex(0),
            "Mom: She rushed to empty her screen when I walked past. Pull Screenshot 2026-12-1 221603.png out of the Trash Bin and leave it on the Desktop so I can check the timestamp.",
            "Mom: Restore Screenshot 2026-12-1 221603.png from the Trash Bin onto the Desktop.",
            FindFile(scene, "Screenshot 2026-12-1 221603.png"),
            DesktopOrderDestinationKind.Desktop, null);

        SetLevelTwoOrder(orders.GetArrayElementAtIndex(1),
            "Dad: I knew that laptop fan wasn't running for homework. Bring Minecraft's launcher.exe out to the Desktop so I can see what she stayed up playing.",
            "Dad: Bring launcher.exe from Minecraft onto the Desktop.",
            FindFile(scene, "launcher.exe"),
            DesktopOrderDestinationKind.Desktop, null);

        SetLevelTwoOrder(orders.GetArrayElementAtIndex(2),
            "Mom: Hold on, I hear her coming upstairs—quick, bring Jason.txt from her November 25th WeChat chat history onto the Desktop so we can read it later!",
            "Mom: Bring Jason.txt from WeChat's November 25th chat history onto the Desktop.",
            FindFile(scene, "Jason.txt"),
            DesktopOrderDestinationKind.Desktop, null);

        settings.ApplyModifiedPropertiesWithoutUndo();
        controller.enabled = enabled;
        EditorUtility.SetDirty(controller);
    }

    static void ConfigureLevelThreeComponent(Scene scene, LevelThreeConflictOrders controller,
        bool enabled, bool prepareStandaloneState)
    {
        var screenshot = FindFile(scene, "Screenshot 2026-12-1 221603.png");
        var launcher = FindFile(scene, "launcher.exe");
        var jason = FindFile(scene, "Jason.txt");
        var wechatExe = FindFile(scene, "wechat.exe");
        var essay = FindFile(scene, "ShakespeareLitEssay.docx");
        var preCal = FindFile(scene, "Pre-Cal Notes.docx");

        var picturesFolder = FindFolderByPath(scene, "This Computer/C:/User/Pictures");
        var minecraftFolder = FindFolderByPath(scene, "This Computer/D:/Microsoft Games/Minecraft");
        var userDocumentsFolder = FindFolderByPath(scene, "This Computer/C:/User/Documents");
        var wechatFilesFolder = FindFolderByPath(scene, "This Computer/C:/Program Files/Wechat/userdata/files");

        var settings = new SerializedObject(controller);
        settings.FindProperty("m_FirstOrderDelay").floatValue = 2f;
        settings.FindProperty("m_PrepareStandaloneState").boolValue = prepareStandaloneState;
        settings.FindProperty("m_EndingTitle").stringValue = LevelThreeConflictOrders.DefaultEndingTitle;
        settings.FindProperty("m_EndingBody").stringValue = LevelThreeConflictOrders.DefaultEndingBody;

        SetStringArray(settings.FindProperty("m_OpeningDialogue"),
            "Daughter: Wait... why is my deleted screenshot back on my Desktop?! And who dragged Minecraft and Jason's chat out here?!",
            "Mom: Don't look at me—your father insisted on checking your games first!",
            "Dad: You're the one who dug through her Trash Bin and WeChat! Agent, don't listen to either of them—stand by for MY orders.");

        var phases = settings.FindProperty("m_Phases");
        phases.arraySize = 6;

        // Phase 1: Ping-Pong 1A (Daughter)
        SetPhase(phases.GetArrayElementAtIndex(0), 0,
            new[]
            {
                "Daughter: This is MY computer! Agent, throw Screenshot 2026-12-1 221603.png right back into the Trash Bin!"
            },
            new OptionSpec(LevelThreeConflictOrders.Speaker.Daughter,
                "[Daughter] Drop Screenshot 2026-12-1 221603.png into the Trash Bin.",
                string.Empty, screenshot, DesktopOrderDestinationKind.TrashBin, null));

        // Phase 2: Ping-Pong 1B (Mom Hijack)
        SetPhase(phases.GetArrayElementAtIndex(1), LevelThreeConflictOrders.DefaultOverrideTokenCost,
            new[]
            {
                "Mom: Oh no you don't! That screenshot has a 10:16 PM timestamp!",
                "Mom: Agent, override her! Pull Screenshot 2026-12-1 221603.png back out of the Trash Bin and store it in C:/User/Pictures!"
            },
            new OptionSpec(LevelThreeConflictOrders.Speaker.Mom,
                "[Mom] Restore Screenshot 2026-12-1 221603.png and store it in C:/User/Pictures.",
                string.Empty, screenshot, DesktopOrderDestinationKind.Folder, picturesFolder));

        // Phase 3: 2-Way Conflict (Dad vs. Daughter on launcher.exe)
        SetPhase(phases.GetArrayElementAtIndex(2), LevelThreeConflictOrders.DefaultOverrideTokenCost,
            new[]
            {
                "Dad: Enough about the screenshot—Minecraft is why her math grades slipped! Agent, drag launcher.exe into the Trash Bin!",
                "Daughter: Don't you dare delete my game! Agent, return launcher.exe to the Minecraft folder!"
            },
            new OptionSpec(LevelThreeConflictOrders.Speaker.Dad,
                "[Dad] Delete launcher.exe in the Trash Bin.",
                "Daughter: Are you serious?! You actually sided with Dad and trashed my launcher?!",
                launcher, DesktopOrderDestinationKind.TrashBin, null),
            new OptionSpec(LevelThreeConflictOrders.Speaker.Daughter,
                "[Daughter] Return launcher.exe to D:/Microsoft Games/Minecraft.",
                "Dad: Unbelievable! Even the computer is covering for her!",
                launcher, DesktopOrderDestinationKind.Folder, minecraftFolder));

        // Phase 4: 2-Way Conflict (Mom vs. Daughter on Jason.txt)
        SetPhase(phases.GetArrayElementAtIndex(3), LevelThreeConflictOrders.DefaultOverrideTokenCost,
            new[]
            {
                "Mom: Forget the game—who is Jason?! Agent, file Jason.txt into C:/User/Documents so I can read the whole log!",
                "Daughter: That's a private conversation, Mom! Agent, throw Jason.txt into the Trash Bin right now!"
            },
            new OptionSpec(LevelThreeConflictOrders.Speaker.Mom,
                "[Mom] Store Jason.txt in C:/User/Documents.",
                "Daughter: Mom, you promised you wouldn't read my messages!",
                jason, DesktopOrderDestinationKind.Folder, userDocumentsFolder),
            new OptionSpec(LevelThreeConflictOrders.Speaker.Daughter,
                "[Daughter] Delete Jason.txt in the Trash Bin.",
                "Mom: Why are you hiding a chat log if there's nothing wrong in it?!",
                jason, DesktopOrderDestinationKind.TrashBin, null));

        // Phase 5: 2-Way Conflict (Dad vs. Mom infighting on wechat.exe)
        SetPhase(phases.GetArrayElementAtIndex(4), LevelThreeConflictOrders.DefaultOverrideTokenCost,
            new[]
            {
                "Dad: This whole mess started because YOU let her install WeChat! Agent, go to C:/Program Files/Wechat and drop wechat.exe into the Trash Bin!",
                "Mom: Don't delete WeChat—that's how she texts me after school! Agent, back up wechat.exe into Wechat/userdata/files!"
            },
            new OptionSpec(LevelThreeConflictOrders.Speaker.Dad,
                "[Dad] Move wechat.exe into the Trash Bin.",
                "Mom: Great—now how is she supposed to message me when she's late?!",
                wechatExe, DesktopOrderDestinationKind.TrashBin, null),
            new OptionSpec(LevelThreeConflictOrders.Speaker.Mom,
                "[Mom] Back up wechat.exe into Wechat/userdata/files.",
                "Dad: You're lecturing me about boundaries and then backing up the exact app you were spying on!",
                wechatExe, DesktopOrderDestinationKind.Folder, wechatFilesFolder));

        // Phase 6: 3-Way Climax (Daughter vs. Mom vs. Dad)
        SetPhase(phases.GetArrayElementAtIndex(5), LevelThreeConflictOrders.DefaultOverrideTokenCost,
            new[]
            {
                "Daughter: STOP ALL OF THIS! Agent, get Screenshot 2026-12-1 221603.png out of C:/User/Pictures and drop it in the Trash Bin!",
                "Mom: Agent, ignore her—bring ShakespeareLitEssay.docx out of Schoolwork/English onto the Desktop so I can check her homework!",
                "Dad: No! Bring Pre-Cal Notes.docx out of Schoolwork/Math/Documents onto the Desktop right now!"
            },
            new OptionSpec(LevelThreeConflictOrders.Speaker.Daughter,
                "[Daughter] Move Screenshot 2026-12-1 221603.png from C:/User/Pictures into the Trash Bin.",
                string.Empty, screenshot, DesktopOrderDestinationKind.TrashBin, null),
            new OptionSpec(LevelThreeConflictOrders.Speaker.Mom,
                "[Mom] Bring ShakespeareLitEssay.docx from Schoolwork/English onto the Desktop.",
                string.Empty, essay, DesktopOrderDestinationKind.Desktop, null),
            new OptionSpec(LevelThreeConflictOrders.Speaker.Dad,
                "[Dad] Bring Pre-Cal Notes.docx from Schoolwork/Math/Documents onto the Desktop.",
                string.Empty, preCal, DesktopOrderDestinationKind.Desktop, null));

        settings.ApplyModifiedPropertiesWithoutUndo();
        controller.enabled = enabled;
        EditorUtility.SetDirty(controller);
    }

    static void UpdateBuildSettings()
    {
        var ordered = new[]
        {
            LevelCompletionFlow.TutorialScenePath,
            LevelOnePath,
            LevelTwoPath,
            LevelThreePath,
            LevelCompletionFlow.TransitionScenePath
        };
        var scenes = new List<EditorBuildSettingsScene>();
        foreach (var path in ordered)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                throw new MissingReferenceException($"Required build scene is missing: {path}");
            scenes.Add(new EditorBuildSettingsScene(path, true));
        }
        foreach (var existing in EditorBuildSettings.scenes)
        {
            if (ordered.Contains(existing.path))
                continue;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(existing.path) != null)
                scenes.Add(existing);
        }
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static void ClearSerializedObjectives(DesktopGameHud hud)
    {
        var hudSettings = new SerializedObject(hud);
        hudSettings.FindProperty("m_Objectives").stringValue = string.Empty;
        hudSettings.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(hud);
    }

    static void SetLevelTwoOrder(SerializedProperty prop, string dialogue, string objective,
        DesktopFileItem target, DesktopOrderDestinationKind kind, FolderDropTarget destination)
    {
        prop.FindPropertyRelative("dialogue").stringValue = dialogue;
        prop.FindPropertyRelative("objective").stringValue = objective;
        prop.FindPropertyRelative("target").objectReferenceValue = target;
        prop.FindPropertyRelative("destinationKind").enumValueIndex = (int)kind;
        prop.FindPropertyRelative("destination").objectReferenceValue = destination;
    }

    readonly struct OptionSpec
    {
        public readonly LevelThreeConflictOrders.Speaker speaker;
        public readonly string objective;
        public readonly string reaction;
        public readonly DesktopFileItem target;
        public readonly DesktopOrderDestinationKind destinationKind;
        public readonly FolderDropTarget destination;

        public OptionSpec(LevelThreeConflictOrders.Speaker speaker, string objective, string reaction,
            DesktopFileItem target, DesktopOrderDestinationKind destinationKind, FolderDropTarget destination)
        {
            this.speaker = speaker;
            this.objective = objective;
            this.reaction = reaction;
            this.target = target;
            this.destinationKind = destinationKind;
            this.destination = destination;
        }
    }

    static void SetPhase(SerializedProperty phaseProp, int overrideTokenCost,
        string[] introDialogue, params OptionSpec[] options)
    {
        phaseProp.FindPropertyRelative("overrideTokenCost").intValue = overrideTokenCost;
        SetStringArray(phaseProp.FindPropertyRelative("introDialogue"), introDialogue);
        var optionsProp = phaseProp.FindPropertyRelative("options");
        optionsProp.arraySize = options.Length;
        for (var i = 0; i < options.Length; i++)
        {
            var entry = optionsProp.GetArrayElementAtIndex(i);
            var spec = options[i];
            entry.FindPropertyRelative("speaker").enumValueIndex = (int)spec.speaker;
            entry.FindPropertyRelative("objective").stringValue = spec.objective;
            entry.FindPropertyRelative("reactionDialogue").stringValue = spec.reaction;
            entry.FindPropertyRelative("target").objectReferenceValue = spec.target;
            entry.FindPropertyRelative("destinationKind").enumValueIndex = (int)spec.destinationKind;
            entry.FindPropertyRelative("destination").objectReferenceValue = spec.destination;
        }
    }

    static void SetStringArray(SerializedProperty prop, params string[] values)
    {
        prop.arraySize = values.Length;
        for (var i = 0; i < values.Length; i++)
            prop.GetArrayElementAtIndex(i).stringValue = values[i];
    }

    static T GetOrAdd<T>(GameObject host) where T : Component =>
        host.TryGetComponent<T>(out var existing) ? existing : host.AddComponent<T>();

    static T FindSingle<T>(Scene scene) where T : Component
    {
        var matches = All<T>(scene).ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException($"Expected 1 {typeof(T).Name} in {scene.path}, found {matches.Length}.");
        return matches[0];
    }

    static DesktopFileItem FindFile(Scene scene, string fileName)
    {
        var matches = All<DesktopFileItem>(scene).Where(file => file.name == fileName).ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException($"Expected 1 file named '{fileName}' in {scene.path}, found {matches.Length}.");
        return matches[0];
    }

    static FolderDropTarget FindFolderByPath(Scene scene, string folderPath)
    {
        var matches = All<FolderDropTarget>(scene)
            .Where(folder => FolderHierarchyPath(folder) == folderPath)
            .ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException($"Expected 1 folder at '{folderPath}' in {scene.path}, found {matches.Length}.");
        return matches[0];
    }

    static string FolderHierarchyPath(FolderDropTarget folder)
    {
        var path = folder.name;
        for (var parent = folder.transform.parent; parent != null; parent = parent.parent)
            if (parent.TryGetComponent<FolderDropTarget>(out var container))
                path = container.name + "/" + path;
        return path;
    }

    static IEnumerable<T> All<T>(Scene scene) where T : Component
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var item in root.GetComponentsInChildren<T>(true))
                yield return item;
    }
}
