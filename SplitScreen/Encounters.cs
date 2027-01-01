using System.Linq;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// Challenges, battles and bosses with a team.

[HarmonyPatch(typeof(Encounter), "ActivateEncounter")]
static class FreshStart
{
    static void Postfix()
    {
        if (!Coop.On) return;
        foreach (var s in Coop.Here)
        {
            if (s.P.IsDead()) Rules.GetUp(s, 1);
            if (s.Index > 0) { s.P.ClearMultipliersDone(); s.P.ResetHP(); }
        }
    }
}

[HarmonyPatch(typeof(ScoreEncounter), "StartMainEvent")]
static class TeamScoreStart
{
    static void Postfix(ScoreEncounter __instance)
    {
        if (!Coop.On) return;
        foreach (var s in Coop.Others) s.P.score = 0;
        if (!Settings.RaiseScores.Value) return;
        if (__instance.hasOpponents) __instance.AIOpponentScoreIncrease *= Coop.Count;
        else __instance.opponentsScore *= Coop.Count;
    }
}

[HarmonyPatch(typeof(ScoreEncounter), "UpdateMainEvent")]
static class TeamScore
{
    static void Prefix(ScoreEncounter __instance, out float __state)
    {
        __state = 0;
        if (!Coop.On) return;
        __state = Coop.Others.Sum(s => s.P.score + s.P.baseScore * s.P.scoreMultiplier);
        __instance.player.score += __state;
    }
    static void Finalizer(ScoreEncounter __instance, float __state) { if (__state != 0 && __instance.player) __instance.player.score -= __state; }
}

/// The score board of a challenge, in every view.
[HarmonyPatch]
static class ScoreBoards
{
    static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ScoreEncounter), "SetScoreUI");
        yield return AccessTools.Method(typeof(ScoreEncounter), "TurnOffScoreUI");
    }
    static void Postfix()
    {
        if (!Coop.On || Coop.Main.Ui == null) return;
        var a = Coop.Main.Ui;
        foreach (var s in Coop.Others)
        {
            var b = s.Ui;
            if (!b) continue;
            b.challengeGroup.SetActive(a.challengeGroup.activeSelf);
            b.timeLimitLabel.text = a.timeLimitLabel.text;
            b.targetScoreLabel.text = a.targetScoreLabel.text;
            b.totalScoreLabel.text = a.totalScoreLabel.text;
            b.targetScoreTitleLabel.text = a.targetScoreTitleLabel.text;
            b.totalScoreTitleLabel.text = a.totalScoreTitleLabel.text;
        }
    }
}

/// One combo is enough, anybody's. It has failed when nobody is at it any more.
[HarmonyPatch(typeof(ComboEncounter), "UpdateMainEvent")]
static class AnybodysCombo
{
    static void Prefix(ComboEncounter __instance)
    {
        if (!Coop.On) return;
        bool Did(Slot s) => s.P.lastCornered >= __instance.cornersRequired && s.P.lastScore >= __instance.scoreRequired && s.P.tricksInLastCombo >= __instance.tricksRequired;
        var here = Coop.Here.ToList();
        var best = here.FirstOrDefault(Did) ?? here.FirstOrDefault(s => s.P.IsComboing() || !s.P.IsGrounded()) ?? Coop.Main;
        __instance.player = best.P;
    }
    static void Finalizer(ComboEncounter __instance) { if (Coop.On) __instance.player = Coop.Main.P; }
}

[HarmonyPatch(typeof(ComboEncounter), "ReadyPlayer")]
static class ReadyEverybody
{
    static void Postfix()
    {
        if (!Coop.On) return;
        foreach (var s in Coop.Others)
        {
            int prev = Coop.Enter(s.Index);
            try
            {
                s.P.ClearMultipliersDone();
                s.P.lastScore = 0; s.P.tricksInLastCombo = 0; s.P.lastCornered = 0;
                OnWheels(s.P);
            }
            finally { Coop.Exit(prev); }
        }
    }
    internal static void OnWheels(Reptile.Player p)
    {
        p.SwitchToEquippedMovestyle(set: false, doAirTrick: false, changeProp: true, showEffect: false);
        p.ActivateAbility(p.switchMoveStyleAbility);
    }
}

[HarmonyPatch]
static class ReadyForTheBattle
{
    static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ScoreEncounter), "EnterEncounterState");
        yield return AccessTools.Method(typeof(RaceEncounter), "EnterEncounterState");
    }
    static void Postfix(Encounter __instance, Encounter.EncounterState setState)
    {
        if (!Coop.On || setState != Encounter.EncounterState.INTRO || __instance is RaceEncounter { playerStartOnMovestyle: false }) return;
        foreach (var s in Coop.Others)
        {
            int prev = Coop.Enter(s.Index);
            try { ReadyEverybody.OnWheels(s.P); }
            finally { Coop.Exit(prev); }
        }
    }
}

/// Whoever touches the ground starts this part again, and nobody else.
[HarmonyPatch(typeof(FloorIsLavaEncounter), "UpdateMainEvent")]
static class FloorIsLavaForEach
{
    static void Prefix(FloorIsLavaEncounter __instance)
    {
        if (!Coop.On) return;
        var start = __instance.spawners[__instance.atTrack];
        foreach (var s in Coop.Here.ToList())
        {
            if (!s.P.IsGrounded() || s.P.tf.position.y > 0.25f || !Rules.Movable(s)) continue;
            int prev = Coop.Enter(s.Index);
            try
            {
                WorldHandler.instance.PlacePlayerAt(s.P, start.position, start.rotation);
                if (s.Cam) s.Cam.ResetCameraPositionRotation();
            }
            finally { Coop.Exit(prev); }
        }
    }
}

/// The dream has its own sky, drawn by special camera settings.
[HarmonyPatch]
static class DreamInEveryView
{
    static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(DreamEncounter), "EnterEncounterState");
        yield return AccessTools.Method(typeof(DreamEncounter), "ActivateEncounter");
    }
    static void Postfix()
    {
        if (!Coop.On || !Coop.Main.Cam) return;
        var from = Coop.Main.Cam.cam;
        // The game doesn't clear the picture here. With more than one view, old pictures would shine through.
        if (from.clearFlags == CameraClearFlags.Nothing) { from.clearFlags = CameraClearFlags.SolidColor; from.backgroundColor = Color.black; }
        foreach (var s in Coop.Others)
            if (s.Cam && s.Cam.cam) { s.Cam.cam.clearFlags = from.clearFlags; s.Cam.cam.backgroundColor = from.backgroundColor; s.Cam.cam.farClipPlane = from.farClipPlane; }
    }
}

/// People who ask for a good combo accept anybody's.
[HarmonyPatch(typeof(Reptile.Player), "LandCombo")]
static class GoodCombo
{
    static void Postfix(Reptile.Player __instance)
    {
        if (!Coop.On || Coop.Of(__instance) is not { Index: > 0 } || !Coop.Main.P) return;
        if (__instance.lastScore > Coop.Main.P.lastScore && Coop.Main.P.showLastScoreTimer <= 0) Coop.Main.P.lastScore = __instance.lastScore;
    }
}
