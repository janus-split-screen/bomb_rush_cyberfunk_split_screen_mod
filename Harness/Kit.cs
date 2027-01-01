using System.Collections;
using System.Linq;
using Reptile;
using UnityEngine;

namespace SplitScreenHarness;

/// Shortcuts for test snippets.
public static class Kit
{
    static Core C => Core.Instance;

    /// Loads a stage in a test save: after the story with everything open, or a new one.
    public static IEnumerator Play(Stage stage, int slot = 2, bool open = true)
    {
        Pads.All[0].On = true;
        float t = Time.realtimeSinceStartup;
        if (WorldHandler.instance != null)
        {
            C.BaseModule.StageManager.ExitCurrentStage(stage);
            for (int i = 0; i < 5; i++) yield return null;
        }
        else
        {
            while (Time.realtimeSinceStartup - t < 60 && !(C.UIManager.mainMenu && C.UIManager.IsShowingAnyMenu))
            {
                Pads.All[0].Buttons = (int)(Time.realtimeSinceStartup * 4) % 2 == 0 ? Pads.B.A : 0;
                yield return null;
            }
            Pads.All[0].Buttons = 0;
            yield return new WaitForSecondsRealtime(2);
            C.UIManager.PopAllMenusInstant();
            C.UIManager.mainMenu.gameObject.SetActive(false);
            var sm = C.SaveManager;
            if (!sm.IsSaveSlotOccupied(slot)) sm.CreateNewSaveSlot(slot);
            sm.SetCurrentSaveSlot(slot);
            if (open) Open(sm.CurrentSaveSlot);
            sm.CurrentSaveSlot.CurrentStage = stage;
            C.BaseModule.LoadStage(stage);
            yield return null;
        }
        t = Time.realtimeSinceStartup;
        while ((C.BaseModule.IsLoading || C.BaseModule.StageManager == null || C.UIManager.Overlay.IsShowingLoadingScreen) && Time.realtimeSinceStartup - t < 120) yield return null;
        yield return new WaitForSecondsRealtime(2);
    }

    static void Open(SaveSlotData s)
    {
        if (s.CurrentStoryObjective == Story.ObjectiveID.HangOut) return;
        s.CurrentStoryObjective = Story.ObjectiveID.HangOut;
        s.currentCharacter = Characters.girl1;
        s.characterSelectLocked = s.boostAbilityLocked = s.boostpackLocked = s.phoneLocked = s.spraycanLocked = s.fortuneAppLocked = s.cameraAppLocked = s.switchToEquippedMovestyleLocked = s.taxiLocked = false;
        for (int i = 0; i < 6; i++) s.dancesUnlocked[i] = true;
        foreach (var c in new[] { Characters.girl1, Characters.blockGuy, Characters.spaceGirl, Characters.metalHead, Characters.frank }) s.GetCharacterProgress(c).unlocked = true;
    }

    public static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

    public static IEnumerator Tap(int pad, Pads.B button, float hold = 0.15f, float after = 0.25f)
    {
        Pads.All[pad].Buttons |= button;
        yield return new WaitForSecondsRealtime(hold);
        Pads.All[pad].Buttons &= ~button;
        yield return new WaitForSecondsRealtime(after);
    }

    /// Connects a controller and presses Start on it.
    public static IEnumerator Join(int pad)
    {
        Pads.All[pad].On = true;
        yield return new WaitForSecondsRealtime(1);
        yield return Tap(pad, Pads.B.Start, 0.15f, 2);
    }

    public static Reptile.Player[] Humans => WorldHandler.instance?.SceneObjectsRegister?.players.Where(p => p && !p.isAI).ToArray() ?? new Reptile.Player[0];

    /// Puts somebody in front of a graffiti spot that can be painted.
    public static GraffitiSpot ToSpot(int i, GraffitiSize size = GraffitiSize.M)
    {
        var w = WorldHandler.instance; var p = Humans[i];
        foreach (var g in w.SceneObjectsRegister.grafSpots.Where(x => x.gameObject.activeInHierarchy && x is not GraffitiSpotFinisher && x.size == size && !x.GetComponentInParent<MoveAlongPoints>()).OrderBy(x => (x.transform.position - p.tf.position).sqrMagnitude))
        {
            var at = g.transform.position + g.transform.forward * 1.2f;
            if (!Physics.Raycast(at, Vector3.down, out var hit, 2.5f, 1, QueryTriggerInteraction.Ignore) || !g.CanDoGraffiti(p)) continue;
            w.PlacePlayerAt(p, hit.point, Quaternion.LookRotation(-g.transform.forward));
            return g;
        }
        return null;
    }

    /// Puts somebody into a trigger.
    public static void Into(int i, Component where)
    {
        var c = where.GetComponentsInChildren<Collider>().First(x => x.isTrigger && x.gameObject.layer == 19);
        WorldHandler.instance.PlacePlayerAt(Humans[i], c.bounds.center, Quaternion.identity);
    }

    public static StageTransition Exit(Stage to) => Object.FindObjectsOfType<StageTransition>().First(x => x.GetStageToLoad() == to);

    public static string State()
    {
        var w = WorldHandler.instance;
        if (!w) return "no stage, loading " + C.BaseModule.IsLoading + "\nerrors " + Harness.Errors.Count;
        return C.BaseModule.CurrentStage + " cam " + (w.CurrentCamera ? w.CurrentCamera.name + " " + w.CurrentCamera.enabled : "none") + " menu " + C.UIManager.IsShowingAnyMenu + " paused " + C.IsCorePaused + "\n"
            + string.Join("\n", Humans.Select(p => $"  {p.character} {p.tf.position} hp {p.HP} seq {p.sequenceState} ab {p.ability?.GetType().Name} v {p.GetVelocity().magnitude:0.0} score {p.score}x{p.scoreMultiplier} boost {p.boostCharge:0} input {p.userInputEnabled} off {p.isDisabled} graf {p.inGraffitiGame}"))
            + "\nerrors " + Harness.Errors.Count + " " + string.Join("\n", Harness.Errors.Distinct().Take(4));
    }
}
