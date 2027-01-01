using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// What changes in the game's rules with more than one player.
static class Rules
{
    static float slow;

    public static void Tick()
    {
        if (!Coop.On) return;
        Hold();
        Downs();
        Waiting();
        if (Core.Instance.IsCorePaused) return;
        Targets.Tick();
        Maps.Tick();
        if (Time.time < slow) return;
        slow = Time.time + 1;
        foreach (var s in Coop.Others)
        {
            CopyLocks(Coop.Main.P, s.P);
            Memory.Look(s);
        }
        float rep = Core.Instance.SaveManager.CurrentSaveSlot.GetCurrentStageProgress().reputation;
        foreach (var s in Coop.Here) if (s.P.showAddRep == 0 && s.P.showRepLingerTimer <= 0) s.P.rep = rep;
    }

    public static void Forget() { over = false; slow = 0; striker = lead = null; scene = false; Changing = null; }

    // ---- cutscenes and conversations ----

    static bool Choosing => WorldHandler.instance.characterSelect && WorldHandler.instance.characterSelect.characterSelectCameraTf;

    /// Who is in a toilet, changing.
    public static Reptile.Player Changing;

    static Reptile.Player striker, lead;
    static float struck;
    static bool scene;
    static Vector3 sceneFrom;

    /// Somebody has just landed a blow that counts.
    public static void Struck(Reptile.Player p)
    {
        if (!Coop.On || Coop.Of(p) == null) return;
        striker = p; struck = Time.time;
    }

    /// The game stops "the player" for a cutscene. The others are stopped with them. Whoever ends up far away is brought
    /// along: to player 1 if the cutscene moved them, and else, in a fight, to whoever's blow set it off, player 1 too.
    static void Hold()
    {
        var p1 = Coop.Main.P;
        bool wasDancing = Dancer;
        var chooser = Choosing ? WorldHandler.instance.characterSelect.player : null;
        bool held = p1.sequenceState != SequenceState.NONE && p1.sequenceState != SequenceState.PRE_ENTERING || p1.isDisabled && !Coop.Main.Held;
        bool hidden = p1.sequenceState == SequenceState.IN_SEQUENCE && !p1.gameObject.activeSelf;
        bool stopMain = chooser && chooser != p1;
        if (stopMain != Coop.Main.Held && !held)
        {
            Coop.Main.Held = stopMain;
            if (stopMain) Stop(Coop.Main); else p1.EnablePlayer();
        }
        if (held && !scene)
        {
            sceneFrom = p1.tf.position;
            lead = WorldHandler.instance.currentEncounter != null && Time.time - struck < 10 ? striker : null;
            striker = null;
        }
        bool ended = scene && !held;
        scene = held;
        // Player 1 has not been taken anywhere, so the fight goes on where the blow was landed.
        var gather = p1;
        if (ended && lead && lead != p1 && Coop.Of(lead) is { } by && Up(by) && (p1.tf.position - sceneFrom).sqrMagnitude < 3 * 3) gather = lead;
        foreach (var s in Coop.Others)
        {
            s.P.sequenceState = p1.sequenceState;
            if (s.Painting) continue;
            bool stop = held || chooser && chooser != s.P;
            if (stop && !s.Held)
            {
                s.Held = true;
                if (s.P.IsDead()) GetUp(s, 0.35f);
                Stop(s);
            }
            if (hidden != !s.P.gameObject.activeSelf) s.P.HideForSequence(hidden);
            if (!stop && s.Held)
            {
                s.Held = false;
                s.P.EnablePlayer();
                s.P.userInputEnabled = s.Exit == null && !s.Teleporting;
                // A dream is one path for everybody: its doors open on where player 1 stands.
                float apart = WorldHandler.instance.currentEncounter is DreamEncounter ? 4 : 25;
                if (!wasDancing && !Changing && (s.P.tf.position - gather.tf.position).sqrMagnitude > apart * apart) Bring(s, gather);
            }
        }
        if (gather != p1 && (p1.tf.position - gather.tf.position).sqrMagnitude > 25 * 25) Bring(Coop.Main, gather);
        if (!held) Dancer = null;
        if (ended) Changing = null;
        if (held && p1.IsDead() && !over) GetUp(Coop.Main, 0.35f);
    }

    /// Who is showing off the character just chosen. Everybody else stays where they are.
    public static Reptile.Player Dancer;

    static void Stop(Slot s)
    {
        int prev = Coop.Enter(s.Index);
        try
        {
            s.P.FlushInput();
            s.P.CompletelyStop();
            s.P.phone.TurnOff();
            s.P.DisablePlayer();
        }
        finally { Coop.Exit(prev); }
    }

    // ---- knocked out ----

    static bool over;
    public const float HelpTime = 2.5f;
    public static bool Up(Slot s) => s.Alive && !s.P.IsDead();

    /// Called when somebody runs out of health. True: they only lie down, because somebody else is still up.
    public static bool LieDown(Reptile.Player p)
    {
        if (!Coop.On || over || Coop.Of(p) is not { } s || !Party.On && Settings.KnockedOut.Value != Fall.Revive) return false;
        if (!Party.On && !Coop.Here.Any(o => o != s && Up(o))) return false;
        s.Down = Party.On ? 5 : Settings.GetUpAfter.Value; s.Help = 0;
        p.SwitchToEquippedMovestyle(set: false);
        p.StartScreenShake(ScreenShakeType.MEDIUM, 0.6f);
        p.PlayVoice(AudioClipID.VoiceDie, VoicePriority.DIE);
        p.PlayAnim(Animator.StringToHash("die"));
        p.RemoveAllCuffs();
        p.DropCombo();
        p.phone.TurnOff();
        Plugin.Log.LogInfo($"Player {s.Index + 1} is down");
        return true;
    }

    /// The last one is down: game over for everybody, shown on player 1. True: that is taken care of.
    public static bool LastOne(Reptile.Player p)
    {
        if (!Coop.On || Coop.Of(p) is not { } s) return false;
        if (over) return !starting;
        if (s.Index > 0) p.PlayAnim(Animator.StringToHash("die"));
        GameOver();
        return true;
    }

    static bool starting;
    static void GameOver()
    {
        over = starting = true;
        Plugin.Log.LogInfo("Everybody is down");
        foreach (var o in Coop.Here) o.Down = o.Help = 0;
        var p1 = Coop.Main.P;
        int prev = Coop.Enter(0);
        try
        {
            if (p1.ability == p1.dieAbility) p1.dieAbility.OnStartAbility();
            else p1.ActivateAbility(p1.dieAbility);
        }
        finally { Coop.Exit(prev); starting = false; }
    }

    static void Downs()
    {
        if (over || Core.Instance.IsCorePaused) return;
        foreach (var s in Coop.Here.ToList())
        {
            if (!s.P.IsDead()) { s.Down = s.Help = 0; continue; }
            // In versus everybody looks after themselves.
            if (Party.On) { if ((s.Down -= Core.dt) <= 0) GetUp(s, 1); continue; }
            if (!Coop.Here.Any(Up)) { GameOver(); return; } // the one who was up has left
            var helper = Coop.Here.FirstOrDefault(o => Up(o) && Targets.Standing(o) && o.P.IsGrounded() && (o.P.tf.position - s.P.tf.position).sqrMagnitude < 2.2f * 2.2f);
            s.Help = helper != null ? s.Help + Core.dt : Mathf.Max(0, s.Help - Core.dt);
            if (s.Help >= HelpTime)
            {
                float share = Mathf.Max(1, helper.P.HP / 2);
                helper.P.HP = Mathf.Max(1, helper.P.HP - share);
                GetUp(s, share / s.P.maxHP);
            }
            else if (Settings.GetUpAfter.Value > 0 && (s.Down -= Core.dt) <= 0) GetUp(s, 0.5f);
        }
    }

    public static void GetUp(Slot s, float part)
    {
        var p = s.P;
        s.Down = s.Help = 0;
        int prev = Coop.Enter(s.Index);
        try
        {
            p.HP = Mathf.Max(1, p.maxHP * part);
            p.ActivateAbility(p.recoverAbility);
        }
        finally { Coop.Exit(prev); }
        Plugin.Log.LogInfo($"Player {s.Index + 1} gets up with {p.HP} health");
    }

    // ---- leaving a borough ----

    /// True: wait for the others instead of leaving.
    public static bool WaitAt(StageTransition exit, Reptile.Player p)
    {
        if (Party.On || !Coop.On || Settings.Exits.Value != Exits.WaitForEverybody || Coop.Of(p) is not { } s) return false;
        if (WorldHandler.instance.currentEncounter != null || !(exit.allowEntry || exit.ChapterReached(exit.entryFromChapter))) return false;
        if (s.Exit == null)
        {
            s.Exit = exit;
            int prev = Coop.Enter(s.Index);
            try { p.CompletelyStop(); p.FlushInput(); p.phone.TurnOff(); } finally { Coop.Exit(prev); }
            p.userInputEnabled = false;
            Plugin.Log.LogInfo($"Player {s.Index + 1} waits at the exit to {exit.SceneToLoad}");
        }
        if (Coop.Here.Any(o => Up(o) && o.Exit != exit)) return true;
        foreach (var o in Coop.Here) o.Exit = null;
        return false;
    }

    static void Waiting()
    {
        foreach (var s in Coop.Here)
        {
            if (s.Exit == null) continue;
            s.P.userInputEnabled = false;
            s.P.SetVelocity(new Vector3(0, Mathf.Min(0, s.P.GetVelocity().y), 0));
            if (Core.Instance.IsCorePaused || s.P.sequenceState != SequenceState.NONE) continue;
            var r = Inputs.Rewired(s.Index);
            // Somebody who was waiting elsewhere may have left or gone down: look again.
            if (Coop.Here.All(o => !Up(o) || o.Exit == s.Exit))
            {
                var exit = s.Exit;
                foreach (var o in Coop.Here) o.Exit = null;
                Core.Instance.BaseModule.StageManager.ExitCurrentStage(exit.GetStageToLoad());
                return;
            }
            if (r == null || !r.GetButtonDown(65)) continue;
            var back = s.Exit;
            s.Exit = null;
            back.TeleportBackToSpawner(s.P);
        }
    }

    // ---- doors and falling ----

    /// The game's own teleport has one screen to darken and one player to think of.
    public static bool Teleport(Reptile.Teleport t, Reptile.Player p)
    {
        if (!Coop.On || Coop.Of(p) is not { } s) return false;
        if (!s.Teleporting) Plugin.Instance.StartCoroutine(Through(t, s, p));
        return true;
    }

    static bool InSequence => Reptile.Teleport.IsInSequenceOrTransition();

    static IEnumerator Through(Reptile.Teleport t, Slot s, Reptile.Player p)
    {
        bool safe = t.automaticallyReturnPlayerToLastSafeLocation;
        float dark = safe ? 1.2f : 0.5f, open = safe ? 2f : 1.2f;
        var fx = s.Effects;
        s.Teleporting = true;
        if (t.doDamage) p.PlayVoice(AudioClipID.VoiceDieFall, VoicePriority.COMBAT);
        p.userInputEnabled = false;
        fx.FadeToBlack(0.4f);
        yield return new WaitForSeconds(0.45f);
        if (!p || s.P != p) { s.Teleporting = false; yield break; }
        p.CompletelyStop();
        yield return new WaitForSeconds(dark);
        while (p && s.P == p && InSequence) yield return null;
        if (!p || s.P != p) { s.Teleporting = false; yield break; }
        s.Teleporting = false;
        Plugin.Guard(() =>
        {
            int prev = Coop.Enter(s.Index);
            try { t.PlacePlayer(p); } finally { Coop.Exit(prev); }
            // A way onwards in a dream takes everybody. Falling off it is each one's own affair.
            if (WorldHandler.instance.currentEncounter is DreamEncounter dream && t != dream.deathZoneTeleporter && !safe)
                foreach (var o in Coop.Here.Where(o => o != s && Movable(o) && !o.P.IsDead()).ToList()) Bring(o, p);
        });
        p.userInputEnabled = true;
        yield return null;
        yield return null;
        if (fx) fx.FadeOpen(open);
    }

    // ---- places ----

    static readonly float[] sides = { 0, 1.3f, -1.3f, 2.6f };

    /// A free spot next to somebody, on the same floor.
    public static Vector3 Beside(Reptile.Player p, int i)
    {
        Vector3 from = p.tf.position + Vector3.up;
        // Far away the ground itself may not be there yet, for anybody.
        bool ground = Physics.Raycast(from, Vector3.down, 2.5f, 1041, QueryTriggerInteraction.Ignore);
        foreach (float side in new[] { sides[i], -sides[i], sides[i] / 2, -sides[i] / 2 })
        {
            Vector3 d = p.tf.right * side;
            if (Physics.SphereCast(from, 0.35f, d.normalized, out _, d.magnitude, 1041, QueryTriggerInteraction.Ignore)) continue;
            if (ground && p.IsGrounded() && !Physics.Raycast(from + d, Vector3.down, 2.5f, 1041, QueryTriggerInteraction.Ignore)) continue;
            return p.tf.position + d;
        }
        return p.tf.position;
    }

    public static bool Movable(Slot s) => s.Alive && !s.Painting && !s.Held && !s.Teleporting && s.P.sequenceState == SequenceState.NONE && !s.P.isDisabled;

    public static void Put(Slot s, Vector3 at, Quaternion facing)
    {
        int prev = Coop.Enter(s.Index);
        try
        {
            WorldHandler.instance.PlacePlayerAt(s.P, at, facing, !s.P.IsDead());
            if (s.Cam) s.Cam.ResetCameraPositionRotation();
        }
        finally { Coop.Exit(prev); }
    }

    public static void Bring(Slot s) => Bring(s, Coop.Main.P);
    public static void Bring(Slot s, Reptile.Player to)
    {
        if (s.P == to) return;
        if (s.Exit) { s.Exit = null; s.P.userInputEnabled = true; }
        bool down = s.P.IsDead();
        int prev = Coop.Enter(s.Index);
        try
        {
            WorldHandler.instance.PlacePlayerAt(s.P, Beside(to, s.Index == 0 ? 1 : s.Index), to.tf.rotation, !down);
            if (s.Cam) s.Cam.ResetCameraPositionRotation();
        }
        finally { Coop.Exit(prev); }
    }

    /// What the story has not unlocked yet is not unlocked for the others either.
    public static void CopyLocks(Reptile.Player from, Reptile.Player to)
    {
        to.phoneLocked = from.phoneLocked;
        to.spraycanLocked = from.spraycanLocked;
        to.fortuneAppLocked = from.fortuneAppLocked;
        to.cameraAppLocked = from.cameraAppLocked;
        to.switchToEquippedMovestyleLocked = from.switchToEquippedMovestyleLocked;
        to.boostAbility.locked = from.boostAbility.locked;
        to.airDashAbility.locked = from.airDashAbility.locked;
        to.slideAbility.locked = from.slideAbility.locked;
        to.specialAirAbility.locked = from.specialAirAbility.locked;
        to.ledgeClimbAbility.locked = from.ledgeClimbAbility.locked;
        to.danceAbility.locked = from.danceAbility.locked;
    }

    /// Somebody is leaving: nothing may hold on to them.
    public static void Gone(Reptile.Player p) => Targets.Drop(p);
}

/// A toilet is for changing clothes. The cutscene is player 1's, as all are, but it shows and dresses whoever went in,
/// and leaves everybody where they are.
[HarmonyPatch]
static class TheirToilet
{
    [HarmonyPrefix, HarmonyPatch(typeof(PublicToilet), "DoSequence")]
    static void Entered() { if (Coop.On) Rules.Changing = WorldHandler.instance.GetCurrentPlayer(); }

    [HarmonyPrefix, HarmonyPatch(typeof(SequenceHandler), "ReplacePlayerVisualsInCutscene")]
    static void Shown(out int __state) => __state = Coop.On && Rules.Changing ? Coop.EnterFor(Rules.Changing) : Coop.None;
    [HarmonyFinalizer, HarmonyPatch(typeof(SequenceHandler), "ReplacePlayerVisualsInCutscene")]
    static void ShownDone(int __state) => Coop.Exit(__state);

    [HarmonyPostfix, HarmonyPatch(typeof(OutfitSwitchMenu), "StartMenu")]
    static void Menu(OutfitSwitchMenu __instance)
    {
        if (!Coop.On || !Rules.Changing) return;
        __instance.player = Rules.Changing;
        __instance.charProgress = Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(Rules.Changing.character);
    }

    /// The others' outfits are the mod's to remember.
    [HarmonyPostfix, HarmonyPatch(typeof(Reptile.Player), "SetOutfit")]
    static void Dressed(Reptile.Player __instance, int setOutfit) { if (Coop.On && Coop.Of(__instance) is { Index: > 0 } s) s.Outfit = setOutfit; }
}

/// Every blow an enemy takes, and by whom: enemies are after whoever hits them.
[HarmonyPatch(typeof(BasicEnemy), "ReceiveDamage")]
static class Blow
{
    static void Prefix(BasicEnemy __instance) => Rules.Struck(__instance.player);
}

/// The DJ counts the kicks that hit on its own.
[HarmonyPatch]
static class KickedDJ
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(DJBoss), "SetState");
        yield return AccessTools.Method(typeof(DJBossJumper), "SetState");
    }
    static void Prefix(BasicEnemy __instance, object[] __args) { if (__args[0].ToString() == "KICKIMPACT") Rules.Struck(__instance.player); }
}

[HarmonyPatch(typeof(DieAbility), "OnStartAbility")]
static class KnockedOut
{
    static bool Prefix(DieAbility __instance) => !Rules.LieDown(__instance.p) && !Rules.LastOne(__instance.p);
}

/// "Is the player dead" asks for everybody.
[HarmonyPatch]
static class SomebodyStands
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Battle), "UpdateBattle");
        yield return AccessTools.Method(typeof(StageManager), "IsPauseMenuAllowed");
    }
    static void Prefix(out int __state)
    {
        __state = Coop.None;
        if (!Coop.On || Coop.Ctx >= 0 || Rules.Up(Coop.Main)) return;
        if (Coop.Here.FirstOrDefault(Rules.Up) is { } s) __state = Coop.Enter(s.Index);
    }
    static void Finalizer(int __state) => Coop.Exit(__state);
}

[HarmonyPatch(typeof(StageTransition), "PlayerHitTrigger")]
static class AtTheExit
{
    static bool Prefix(StageTransition __instance, Reptile.Player player) => !Rules.WaitAt(__instance, player);
}

[HarmonyPatch(typeof(Teleport), "DoTeleport")]
static class OwnTeleport
{
    static bool Prefix(Teleport __instance, Reptile.Player player) => !Rules.Teleport(__instance, player);
}

/// Where the story puts player 1, it puts everybody.
[HarmonyPatch(typeof(WorldHandler), "PlaceCurrentPlayerAt", typeof(Vector3), typeof(Quaternion), typeof(bool))]
static class EverybodyPlaced
{
    static void Postfix()
    {
        if (!Coop.On) return;
        var main = Coop.Ctx > 0 ? Coop.Slots[Coop.Ctx] : Coop.Main;
        foreach (var s in Coop.Here.ToList())
            if (s != main && !s.Painting) Rules.Bring(s, main.P);
    }
}

/// Choosing a character takes the whole screen, whoever does it.
[HarmonyPatch(typeof(WorldHandler), "CreateCharacterSelect")]
static class SharedCharacterSelect
{
    static void Prefix(out int __state) => __state = Coop.On ? Coop.Enter(-1) : Coop.None;
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// The dance after choosing a character is danced by whoever chose it.
[HarmonyPatch(typeof(CharacterSelect), "DoSelectSequence")]
static class OwnDance
{
    static void Prefix(CharacterSelect __instance) => Rules.Dancer = Coop.On ? __instance.player : null;
}

[HarmonyPatch(typeof(SequenceHandler), "ReplacePlayerVisualsInCutscene")]
static class OwnDanceVisuals
{
    static void Prefix(SequenceHandler __instance, out (int, Reptile.Player) __state)
    {
        __state = (Coop.None, __instance.player);
        if (!Coop.On || !Rules.Dancer) return;
        __state.Item1 = Coop.EnterFor(Rules.Dancer);
        __instance.player = Rules.Dancer;
    }
    static void Finalizer(SequenceHandler __instance, (int, Reptile.Player) __state)
    {
        __instance.player = __state.Item2;
        Coop.Exit(__state.Item1);
    }
}
