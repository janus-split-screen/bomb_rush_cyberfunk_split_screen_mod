using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// For testing: F10 jumps to any fight or set piece of the story. It works on a story made up for the occasion, held
/// in memory: the save is neither read on nor written to until it is loaded again from the main menu.
static class DebugMenu
{
    /// The switch. Off, there is no menu and no key. The packaging scripts build with it off.
    public static readonly bool Enabled =
#if PACKAGE
        false;
#else
        true;
#endif

    const KeyCode Key = KeyCode.F10;

    public sealed class Place
    {
        public string Chapter { get; }
        public string Name { get; }
        public Stage Stage { get; }
        public Story.ObjectiveID Objective { get; }
        public string Encounter { get; }
        /// The fight is won on arrival, by the game's own shortcut.
        public bool Won { get; }
        /// What to stand next to afterwards, on the side of the fight.
        public string Beside { get; }
        public Place(string chapter, string name, Stage stage, Story.ObjectiveID objective, string encounter = null, bool won = false, string beside = null)
        {
            Chapter = chapter; Name = name; Stage = stage; Objective = objective; Encounter = encounter; Won = won; Beside = beside;
        }
    }

    public static readonly Place[] Places =
    {
        new("Chapter 1", "Police station: start", Stage.Prelude, Story.ObjectiveID.EscapePoliceStation),
        new("Chapter 1", "BOSS Police captain (police station)", Stage.Prelude, Story.ObjectiveID.EscapePoliceStation, "/story_prelude/combatEncounter"),
        new("Chapter 1", "Crew battle: Franks", Stage.downhill, Story.ObjectiveID.BeatFranks, "/story_Downhill/chapter1/CrewBattle_ScoreEncounter"),
        new("Chapter 1", "BOSS Police after the Franks", Stage.downhill, Story.ObjectiveID.BeatFranks, "/story_Downhill/chapter1/BossFight"),
        new("Chapter 1", "Dream (starts by the door)", Stage.downhill, Story.ObjectiveID.DJChallenge1, "/story_Downhill/chapter1/DreamEncounter"),
        new("Chapter 1", "Challenge: corners", Stage.downhill, Story.ObjectiveID.BeatFranks, "/story_Downhill/chapter1/CornersScoreChallenge/Combo_lEncounter_Corners"),
        new("Chapter 1", "Challenge: manual", Stage.downhill, Story.ObjectiveID.BeatFranks, "/story_Downhill/chapter1/ManualChallenge/ComboManualEncounter"),
        new("Chapter 1", "Challenge: wall runs", Stage.downhill, Story.ObjectiveID.BeatFranks, "/story_Downhill/chapter1/WallrunsChallenge/ComboEncounter_Wallruns"),

        new("Chapter 2", "BOSS Sniper captain", Stage.tower, Story.ObjectiveID.BeatEclipse, "/Story_Tower/Chapter2/CombatEncounter_SniperCaptain"),
        new("Chapter 2", "Challenge: score", Stage.tower, Story.ObjectiveID.BeatEclipse, "/Story_Tower/Chapter2/CrewChallenges/Score_Challenge/ScoreEncounter"),
        new("Chapter 2", "Crew battle: Eclipse", Stage.tower, Story.ObjectiveID.BeatEclipse, "/Story_Tower/Chapter2/ScoreEncounter_CrewBattle"),
        new("Chapter 2", "Dream", Stage.tower, Story.ObjectiveID.DJChallenge2, "/Story_Tower/Chapter2/DJChallengeEncounter"),

        new("Chapter 3", "Police with guns", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/CombatEncounter_CopsWithGuns"),
        new("Chapter 3", "BOSS Tank walker", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/CombatEncounter_Tankwalker"),
        new("Chapter 3", "After the Tank walker", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/CombatEncounter_Tankwalker", won: true),
        new("Chapter 3", "After the Tank walker, at the guard", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/CombatEncounter_Tankwalker", won: true,
            beside: "/story_Mall/Chapter3/NPC_Crew_GUARDING"),
        new("Chapter 3", "Crew battle: DOT.EXE", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/CrewBattle/CrewBattle_ScoreEncounter"),
        new("Chapter 3", "Dream", Stage.Mall, Story.ObjectiveID.DJChallenge3, "/story_Mall/Chapter3/DreamEncounter"),
        new("Chapter 3", "Challenge: palms", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/Palms_Challenge/ComboEncounter_Palms"),
        new("Chapter 3", "Challenge: tricks", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/Tricks_Challenge/ScoreEncounter_Tricks"),
        new("Chapter 3", "Challenge: fish", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/Fish_Challenge /Fish_Combo_Encounter"),
        new("Chapter 3", "Challenge: slide pads", Stage.Mall, Story.ObjectiveID.BeatDotExe, "/story_Mall/Chapter3/Slidepads_Challenge/SlidePad_Combo_Encounter"),

        new("Chapter 4", "BOSS Helicopter", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/CombatEncounter_Copter"),
        new("Chapter 4", "Trap 1", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/CombatEncounter_Trap1"),
        new("Chapter 4", "Trap 2", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/CombatEncounter_Trap2"),
        new("Chapter 4", "Crew battle: Devil Theory", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/CrewBattle_ScoreEncounter"),
        new("Chapter 4", "Dream", Stage.pyramid, Story.ObjectiveID.DJChallenge4, "/story_Pyramid/Chapter4/DreamEncounter"),
        new("Chapter 4", "BOSS DJ Cyber, phase 1", Stage.pyramid, Story.ObjectiveID.DJChallenge4, "/story_Pyramid/Chapter4/DJBossEncounter/DJBossEncounterPhase1"),
        new("Chapter 4", "BOSS DJ Cyber, phase 2", Stage.pyramid, Story.ObjectiveID.DJChallenge4, "/story_Pyramid/Chapter4/DJBossEncounter/DJBossEncounterPhase2"),
        new("Chapter 4", "Challenge: tricks 1", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/Tricks_ScoreChallenge/ScoreEncounter_Tricks1"),
        new("Chapter 4", "Challenge: tricks 2", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/Tricks2_ScoreChallenge/ScoreEncounter_Tricks2"),
        new("Chapter 4", "Challenge: race", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/Race_Challenge/raceEncounter"),
        new("Chapter 4", "Challenge: manual", Stage.pyramid, Story.ObjectiveID.BeatSamurai, "/story_Pyramid/Chapter4/Manual_Challenge/Manual_Combo_Encounter"),

        new("Chapter 5", "BOSS Tank walker", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/TankwalkerCombatEncounter"),
        new("Chapter 5", "After the Tank walker", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/TankwalkerCombatEncounter", won: true),
        new("Chapter 5", "After the Tank walker, at the gate", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/TankwalkerCombatEncounter", won: true,
            beside: "/StageChunks/OsakaArena/GameplayElements_OsakaArena/ProgressObjectGateArena"),
        new("Chapter 5", "BOSS Snake", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/SnakeBossEncounter"),
        new("Chapter 5", "Crew battle: Futurism", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/CrewBattle/ScoreEncounter_CrewBattle"),
        new("Chapter 5", "Dream", Stage.osaka, Story.ObjectiveID.DJChallenge5, "/storyOsaka/Chapter5/Dream_Encounter"),
        new("Chapter 5", "Challenge: score", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/ScoreChallenge/ScoreEncounter"),
        new("Chapter 5", "Challenge: wall runs", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/WallrunsChallenge/ComboWalrunlEncounter"),
        new("Chapter 5", "Challenge: race", Stage.osaka, Story.ObjectiveID.BeatOsaka, "/storyOsaka/Chapter5/Race_Challenge/RaceEncounter"),

        // Not as after the story: arriving at the hideout then plays the finale, and the credits.
        new("After the story", "Hideout, with the skate, board and BMX shops", Stage.hideout, Story.ObjectiveID.BeatFranks),
        new("After the story", "Police captain rematch", Stage.downhill, Story.ObjectiveID.HangOut, "/story_Downhill/Chapter6/CombatEncounter_IreneUnlockChallenge"),
    };

    static bool open;
    static int at;
    static SaveSlotData ours;
    public static bool Busy { get; private set; }
    public static string Problem { get; private set; }

    /// On the made-up story.
    public static bool Away => ours != null && Core.Instance && Core.Instance.SaveManager.HasCurrentSaveSlot && ReferenceEquals(Core.Instance.SaveManager.CurrentSaveSlot, ours);

    public static void Tick()
    {
        if (!Enabled) return;
        if (Input.GetKeyDown(Key)) { open = !open; Problem = null; }
        if (!open) return;
        if (Input.GetKeyDown(KeyCode.Escape)) open = false;
        int n = Places.Length;
        if (Input.GetKeyDown(KeyCode.UpArrow)) at = (at + n - 1) % n;
        if (Input.GetKeyDown(KeyCode.DownArrow)) at = (at + 1) % n;
        // Left and right go from chapter to chapter.
        int step = Input.GetKeyDown(KeyCode.RightArrow) ? 1 : Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : 0;
        if (step != 0)
        {
            var chapters = Places.Select(p => p.Chapter).Distinct().ToList();
            var to = chapters[(chapters.IndexOf(Places[at].Chapter) + step + chapters.Count) % chapters.Count];
            at = System.Array.FindIndex(Places, p => p.Chapter == to);
        }
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Go(at);
    }

    public static void Go(int index)
    {
        if (!Enabled || Busy) return;
        if (!WorldHandler.instance || Core.Instance.BaseModule.IsLoading) Problem = "Load a save first: this works from inside a level.";
        else if (Party.On) Problem = "Not during a versus match.";
        else { open = false; Plugin.Instance.StartCoroutine(Jump(Places[index])); return; }
        open = true;
    }

    static string PathOf(Transform t) => t ? PathOf(t.parent) + "/" + t.name : "";

    static IEnumerator Jump(Place place)
    {
        Busy = true;
        Problem = null;
        try
        {
            MakeUpStory(place);
            Core.Instance.BaseModule.StageManager.ExitCurrentStage(place.Stage);
            for (int i = 0; i < 5; i++) yield return null;
            while (Core.Instance.BaseModule.IsLoading || Core.Instance.UIManager.Overlay.IsShowingLoadingScreen) yield return null;
            yield return new WaitForSecondsRealtime(2);
            // Arriving may set off a cutscene of its own.
            yield return EndCutscene();

            if (place.Stage == Stage.hideout)
                foreach (var npc in Object.FindObjectsOfType<NPC>(true).Where(x => x.name.StartsWith("NPC_MovestyleChanger"))) SwitchOn(npc.transform);

            if (place.Encounter == null) yield break;
            var e = Object.FindObjectsOfType<Encounter>(true).FirstOrDefault(x => PathOf(x.transform) == place.Encounter);
            if (!e) { Problem = "Not found: " + place.Encounter; open = true; yield break; }
            SwitchOn(e.transform);
            yield return new WaitForSecondsRealtime(0.5f);
            if (e.startSpawner) WorldHandler.instance.PlaceCurrentPlayerAt(e.startSpawner);
            yield return new WaitForSecondsRealtime(0.5f);
            e.shownOpening = true;
            e.SetEncounterState(Encounter.EncounterState.OPEN);
            e.ActivateEncounter();
            if (place.Won) yield return Win(place, e);
        }
        finally { Busy = false; }
    }

    static IEnumerator Win(Place place, Encounter e)
    {
        // Through whatever opens the fight, then win it and sit out the ending.
        for (float t = 0; t < 20 && e.state != Encounter.EncounterState.MAIN_EVENT; t += Time.unscaledDeltaTime) { yield return EndCutscene(); yield return null; }
        yield return new WaitForSecondsRealtime(1);
        e.CheatComplete();
        for (float t = 0; t < 30 && WorldHandler.instance.currentEncounter == e; t += Time.unscaledDeltaTime) { yield return EndCutscene(); yield return null; }
        yield return new WaitForSecondsRealtime(1);
        yield return EndCutscene();
        if (WorldHandler.instance.currentEncounter == e) { Problem = "The fight did not end."; open = true; yield break; }
        var p = WorldHandler.instance.GetCurrentPlayer();
        if (place.Beside != null)
        {
            var by = Object.FindObjectsOfType<Transform>(true).FirstOrDefault(x => PathOf(x) == place.Beside);
            if (!by) { Problem = "Not found: " + place.Beside; open = true; yield break; }
            var side = e.transform.position - by.position;
            side.y = 0;
            var at = by.position + side.normalized * 6 + Vector3.up * 3;
            if (Physics.Raycast(at, Vector3.down, out var ground, 20, 1041, QueryTriggerInteraction.Ignore)) at = ground.point;
            WorldHandler.instance.PlacePlayerAt(p, at, Quaternion.LookRotation(-side.normalized));
        }
        foreach (var s in Coop.Others.ToList()) Rules.Bring(s, p);
    }

    static IEnumerator EndCutscene()
    {
        var p = WorldHandler.instance.GetCurrentPlayer();
        if (p.sequenceState == SequenceState.NONE) yield break;
        SequenceHandler.instance.ExitCurrentSequence();
        for (float t = 0; t < 8 && p.sequenceState != SequenceState.NONE; t += Time.unscaledDeltaTime) yield return null;
        Core.Instance.UIManager.PopAllMenusInstant();
    }

    /// Much of the story's scenery stays switched off until the story gets there.
    static void SwitchOn(Transform t)
    {
        for (; t; t = t.parent) if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
    }

    static void MakeUpStory(Place place)
    {
        var saves = Core.Instance.SaveManager;
        // What was played so far goes to disk before writing stops.
        if (!Away) saves.SaveCurrentSaveSlotImmediate();
        var s = new SaveSlotData { saveSlotId = saves.CurrentSaveSlot.saveSlotId };
        s.CurrentStoryObjective = place.Objective;
        s.CurrentStage = place.Stage;
        s.currentCharacter = place.Objective == Story.ObjectiveID.EscapePoliceStation ? Characters.metalHead : Characters.girl1;
        s.characterSelectLocked = s.boostAbilityLocked = s.boostpackLocked = s.phoneLocked = s.spraycanLocked = s.fortuneAppLocked = s.cameraAppLocked = s.switchToEquippedMovestyleLocked = s.taxiLocked = false;
        for (int i = 0; i < 6; i++) s.dancesUnlocked[i] = true;
        foreach (var c in new[] { Characters.girl1, Characters.blockGuy, Characters.spaceGirl, Characters.metalHead, Characters.frank }) s.GetCharacterProgress(c).unlocked = true;
        ours = s;
        // Only the pointer to the current save changes. The real one stays as it is in the game's list.
        saves.saveSlotHandler.currentSaveSlot = s;
    }

    public static void Draw()
    {
        if (!Enabled || !open && !Away && !Busy) return;
        float k = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1));
        var text = new GUIStyle(GUI.skin.label) { fontSize = 22, richText = true };
        if (!open)
        {
            GUI.Label(new Rect(10, 1045, 900, 35), Busy ? "<color=#ffd040>Jumping...</color>" : "<color=#ffd040>Test jump: nothing is being saved (F10)</color>", text);
            return;
        }
        const int rows = 26;
        const float x = 560, w = 800;
        GUI.Box(new Rect(x, 80, w, rows * 30 + 130), GUIContent.none);
        GUI.Box(new Rect(x, 80, w, rows * 30 + 130), GUIContent.none);
        GUI.Label(new Rect(x + 20, 90, w, 35), "<b>Jump to</b>   arrows, Enter, Esc.  Nothing is saved afterwards.", text);
        int first = Mathf.Clamp(at - rows / 2, 0, Mathf.Max(0, Places.Length - rows));
        for (int i = first; i < Mathf.Min(first + rows, Places.Length); i++)
        {
            var p = Places[i];
            var line = new Rect(x + 20, 135 + (i - first) * 30, w - 40, 32);
            string s = p.Chapter + "   " + p.Name;
            if (GUI.Button(line, i == at ? "<color=#ffd040><b>> " + s + "</b></color>" : s, text)) { at = i; Go(i); }
        }
        if (Problem != null) GUI.Label(new Rect(x + 20, 140 + rows * 30, w - 40, 60), "<color=#ff8080>" + Problem + "</color>", text);
    }
}

/// Nothing made up reaches the disk.
[HarmonyPatch]
static class NoSavingAway
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "SaveCurrentSaveSlot", "SaveCurrentSaveSlotImmediate", "SaveCurrentSaveSlotBackup" }.Select(n => (MethodBase)AccessTools.Method(typeof(SaveManager), n));
    static bool Prefix() => !DebugMenu.Away;
}

/// A boss beaten by jumping to it earns nothing.
[HarmonyPatch]
static class NoAchievementsAway
{
    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(Achievements)).Where(m => m.Name == "UnlockAchievement");
    static bool Prefix() => !DebugMenu.Away;
}
