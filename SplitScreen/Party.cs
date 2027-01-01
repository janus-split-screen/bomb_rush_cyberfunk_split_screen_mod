using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// A visit to a borough for skating freely and versus modes: no story, police only if wanted, and a save slot of its own that exists in memory only.
/// Player 1's story is put away while it lasts, and nothing at all is written.
static class Party
{
    public static bool On { get; private set; }
    /// There is a story to go back to; otherwise it goes back to the main menu.
    public static bool FromStory { get; private set; }
    static SaveSlotData story;
    static byte[] stats;
    static bool moving;
    /// Chosen in the main menu: the session starts out skating, without the lobby.
    public static bool SkateFirst;

    public static readonly Stage[] Boroughs = { Stage.downhill, Stage.square, Stage.tower, Stage.Mall, Stage.pyramid, Stage.osaka, Stage.hideout };
    /// The boroughs, and the custom maps that are installed.
    public static List<Stage> Places() => Boroughs.Concat(Mods.Maps().Select(m => m.Stage)).ToList();
    public static string NameOf(Stage s) => Mods.IsMap(s) ? (Mods.Maps().FirstOrDefault(m => m.Stage == s).Name ?? "UNKNOWN MAP").ToUpper() : Core.Instance.Localizer.GetStageName(s).ToUpper();

    /// The place chosen last for versus. A custom map that is gone counts as not chosen.
    public static Stage Chosen
    {
        get => Mods.Maps().FirstOrDefault(m => m.Name == Settings.Map.Value) is { Name: not null } map ? map.Stage : Boroughs[(int)Settings.Borough.Value];
        set
        {
            int i = System.Array.IndexOf(Boroughs, value);
            if (i >= 0) { Settings.Borough.Value = (Borough)i; Settings.Map.Value = ""; }
            else if (Mods.Maps().FirstOrDefault(m => m.Stage == value) is { Name: not null } map) Settings.Map.Value = map.Name;
        }
    }

    static SaveManager Saves => Core.Instance.SaveManager;
    static SaveSlotData Slot { get => Saves.saveSlotHandler.currentSaveSlot; set => Saves.saveSlotHandler.currentSaveSlot = value; }

    /// The story whose characters and outfits are used: the one being played, or the last one.
    static SaveSlotData Source => On ? story ?? Saves.saveSlotHandler.FindLastPlayedSaveSlot() : Saves.FindLastPlayedSaveSlot();

    /// Characters that some story on this computer has unlocked; the first four always are.
    public static bool HasCharacter(Characters c) => new SaveSlotData().GetCharacterProgress(c)?.unlocked == true
        || Saves.saveSlotHandler.saveSlots.Any(s => s.GetCharacterProgress(c)?.unlocked == true);

    static SaveSlotData NewSlot(Stage stage)
    {
        var from = Source;
        var s = new SaveSlotData { saveSlotId = -1, CurrentStage = stage, CurrentStoryObjective = Story.ObjectiveID.HangOut, characterSelectLocked = true, taxiLocked = true };
        for (int i = 0; i < s.dancesUnlocked.Length; i++) s.dancesUnlocked[i] = true;
        for (var c = (Characters)0; c < Characters.MAX; c++)
        {
            var to = s.GetCharacterProgress(c);
            if (to == null) continue;
            to.unlocked = HasCharacter(c);
            if (from?.GetCharacterProgress(c) is { } was) { to.outfit = was.outfit; to.moveStyle = was.moveStyle; to.moveStyleSkin = was.moveStyleSkin; }
        }
        if (from != null) foreach (var u in from.unlockables) s.GetUnlockableDataByUid(u.Uid).IsUnlocked = u.IsUnlocked;
        // As wanted as the story has got, and at least as wanted as a new one.
        if (from != null) s.maxWantedStars = Mathf.Max(s.maxWantedStars, from.maxWantedStars);
        s.currentCharacter = from != null && s.GetCharacterProgress(from.currentCharacter)?.unlocked == true ? from.currentCharacter : Characters.metalHead;
        return s;
    }

    static void Begin(Stage stage, bool fromStory)
    {
        var slot = NewSlot(stage);
        Mods.ReadCharacterSaves(Source?.saveSlotId ?? 0);
        story = Slot; FromStory = fromStory;
        using (var m = new MemoryStream()) { Saves.PlayerStats.Write(new BinaryWriter(m)); stats = m.ToArray(); }
        On = true;
        Slot = slot;
        Plugin.Log.LogInfo("Versus session in " + stage);
    }

    static void End()
    {
        if (!On) return;
        Versus.Forget();
        Slot = story;
        using (var m = new MemoryStream(stats)) Saves.PlayerStats.Read(new BinaryReader(m));
        story = null; stats = null; FromStory = false; On = false;
        Plugin.Log.LogInfo("Versus session over");
    }

    /// From the main menu.
    public static void Start(Stage stage, bool skate = false)
    {
        SkateFirst = skate;
        var c = Core.Instance;
        Begin(stage, false);
        c.UIManager.PopAllMenusInstant();
        c.UIManager.RemoveMainMenu();
        c.BaseModule.StopMainMenuSceneMusic();
        c.BaseModule.UnloadMainMenuScene();
        c.BaseModule.LoadStage(stage);
    }

    /// Not in the middle of something.
    public static bool CanLeaveStory => !On && Coop.InStage && Rules.Movable(Coop.Main) && !Coop.Main.P.IsDead() && WorldHandler.instance.currentEncounter == null && !WorldHandler.instance.characterSelect
        && Coop.Here.All(s => !s.Painting) && Core.Instance.BaseModule.CurrentStage != Stage.Prelude;

    /// From a story, or from one borough to another.
    public static void Go(Stage stage) { if (!moving) Plugin.Instance.StartCoroutine(Moving(stage, false)); }
    /// Back to where the story was left, or to the main menu.
    public static void Leave() { if (!moving && On) Plugin.Instance.StartCoroutine(Moving(Stage.NONE, true)); }

    static IEnumerator Moving(Stage stage, bool back)
    {
        moving = true;
        yield return new WaitForEndOfFrame();
        Plugin.Guard(() =>
        {
            var b = Core.Instance.BaseModule;
            if (back && !FromStory) { b.QuitCurrentGameSession(); return; }
            if (!On)
            {
                WorldHandler.instance.SavePosToNearestReachedRespawner();
                Saves.SaveBeforeStageExit();
                Begin(stage, true);
            }
            Versus.Forget();
            var to = back ? story.CurrentStage : stage;
            b.StageManager.ExitCurrentStageImmediately(to, to);
            if (back) End();
        });
        moving = false;
    }

    /// However it was left: in the main menu it is over.
    public static void InMainMenu() => End();
}

[HarmonyPatch(typeof(UIManager), "ShowMainMenu")]
static class PartyOver
{
    static void Prefix() => Plugin.Guard(Party.InMainMenu);
}

/// Every song is on the phone. It is noted in the session's own save slot, so a story's songs stay as they are.
[HarmonyPatch(typeof(AUser), "GetUnlockableSaveDataFor")]
static class AllTheMusic
{
    static void Postfix(AUnlockable unlockable, UnlockableSaveData __result)
    {
        if (Party.On && unlockable is MusicTrack && !__result.IsUnlocked) __result.IsUnlocked = __result.HasSeen = true;
    }
}

/// Nothing of a versus session is written.
[HarmonyPatch]
static class NothingIsSaved
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "SaveCurrentSaveSlot", "SaveCurrentSaveSlotImmediate", "SaveCurrentSaveSlotBackup", "SavePlayerStats", "SaveAchievementsCache" }
        .Select(n => (MethodBase)AccessTools.Method(typeof(SaveManager), n));
    static bool Prefix() => !Party.On;
}

/// The last gate before the files, whoever asks.
[HarmonyPatch]
static class NoSlotIsWritten
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "SaveSaveSlot", "SaveSaveSlotBackup" }.Select(n => (MethodBase)AccessTools.Method(typeof(SaveSlotHandler), n));
    static bool Prefix() => !Party.On;
}

[HarmonyPatch]
static class NoAchievements
{
    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(Achievements)).Where(m => m.Name == "UnlockAchievement");
    static bool Prefix() => !Party.On;
}

// ---- every door is open ----

/// Doors, gates and the walls of the old heads stay shut until the story opens them, and there is none here.
/// A session has a save slot of its own, so this changes nothing in anybody's story.
static class Doors
{
    static bool IsDoor(string name) => new[] { "door", "gate", "wall" }.Any(w => name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0);

    public static void Open()
    {
        if (!Party.On) return;
        int n = 0;
        foreach (var p in Object.FindObjectsOfType<ProgressObject>(true))
        {
            // The lion in Mataan is two statues, one with the way in.
            bool lion = p.name == "LionStatueModelOpen";
            if (!lion && p.name != "LionStatueModelClosed" && !IsDoor(p.name) || p.isActive == lion) continue;
            p.isActive = lion;
            p.gameObject.SetActive(lion);
            n++;
        }
        // Their mascots have nothing left to do.
        foreach (var m in Object.FindObjectsOfType<ComboMascotSystem>(true)) if (m.comboMascots != null) m.TurnOffMascots();
        // These ask for a BMX.
        foreach (var g in Object.FindObjectsOfType<BMXOnlyGateway>(true)) if (g.door) { Object.Destroy(g.door); g.enabled = false; n++; }
        Plugin.Log.LogInfo(n + " doors opened, " + OpenSpots() + " more graffiti spots");
    }

    /// Graffiti spots that wait for something in the story, the whole hideout's among them.
    static int OpenSpots()
    {
        int n = 0;
        foreach (var g in Object.FindObjectsOfType<GraffitiSpot>(true))
        {
            if (g is GraffitiSpotFinisher || g.attachedTo != GraffitiSpot.AttachType.DEFAULT || g.isOpen && g.gameObject.activeInHierarchy || Elsewhere(g.transform)) continue;
            // What it belongs to stays away, and so does what would happen next in the story.
            g.transform.SetParent(null, true);
            g.OnFinish = new UnityEngine.Events.UnityEvent();
            g.isOpen = true;
            g.gameObject.SetActive(true);
            n++;
        }
        return n;
    }

    /// On a train, under water, or on the statue's back.
    static bool Elsewhere(Transform t)
    {
        for (; t; t = t.parent) if (t.name.StartsWith("monorail") || t.name.StartsWith("Underwater") || t.name.StartsWith("NPC_Lion") || t.GetComponent<StageChunk>()) return true;
        return false;
    }
}

// ---- no story ----

[HarmonyPatch(typeof(SequenceHandler), "StartEnteringSequence")]
static class NoScenes { static bool Prefix() => !Party.On; }

[HarmonyPatch(typeof(Encounter), "SetEncounterState")]
static class NoEncounters { static void Prefix(ref Encounter.EncounterState setState) { if (Party.On) setState = Encounter.EncounterState.CLOSED; } }

[HarmonyPatch(typeof(ProgressObject), "Trigger")]
static class NoProgress { static bool Prefix() => !Party.On; }

[HarmonyPatch(typeof(NPC), "CanDoConversationStarter")]
static class NobodyTalks { static bool Prefix(ref bool __result) { if (!Party.On) return true; __result = false; return false; } }

[HarmonyPatch(typeof(WantedManager), "CrimePerpetrated")]
static class NoPolice { static bool Prefix() => Police.On; }

[HarmonyPatch(typeof(PublicToilet), "DoSequence")]
static class ToiletStaysOpen { static bool Prefix() => !Party.On; }

/// The way out of the borough leads back in.
[HarmonyPatch(typeof(StageTransition), "PlayerHitTrigger")]
static class NoExit
{
    [HarmonyPriority(Priority.First)]
    static bool Prefix(StageTransition __instance, Reptile.Player __0)
    {
        if (!Party.On) return true;
        if (__0 && !__0.isAI) __instance.TeleportBackToSpawner(__0);
        return false;
    }
}
