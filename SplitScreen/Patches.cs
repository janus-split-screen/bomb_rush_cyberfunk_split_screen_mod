using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// Everything a player's body does is done in that player's turn.
[HarmonyPatch]
static class PlayersTurn
{
    static readonly string[] names =
    {
        "Init", "UpdatePlayer", "FixedUpdatePlayer", "LateUpdatePlayer", "UpdateUIDisplay", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit",
        "OnCollisionEnter", "OnCollisionStay", "OnCoreUpdatePaused", "OnCoreUpdateUnPaused", "StartGraffitiMode", "EndGraffitiMode",
        "ChangeHP", "GetHit", "ActivateAbility", "StopCurrentAbility", "CompletelyStop", "ShowAddRep", "AddBoostCharge", "PickupVisualization",
        "StartHitpause", "OnDestroy", "Revive", "ResetHP", "RemoveAllCuffs", "StartScreenShake", "OnLanguageChanged", "StopHoldProps",
    };
    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(Reptile.Player)).Where(m => names.Contains(m.Name) && !m.IsGenericMethod);
    static void Prefix(Reptile.Player __instance, out int __state) => __state = Coop.EnterFor(__instance);
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// The graffiti minigame belongs to the one who is painting.
[HarmonyPatch]
static class PaintersTurn
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "Init", "Update", "End", "OnLanguageChanged" }.Select(n => (MethodBase)AccessTools.Method(typeof(GraffitiGame), n)).Where(m => m != null);
    static void Prefix(GraffitiGame __instance, MethodBase __originalMethod, object[] __args, out int __state)
    {
        var p = __originalMethod.Name == "Init" ? __args.OfType<Reptile.Player>().FirstOrDefault() : __instance.player;
        __state = Coop.EnterFor(p);
        if (!Coop.On || Coop.Of(p) is not { } s) return;
        s.Graffiti = __instance;
        // The dots hang at one fixed place in the world. Two who paint at once would see each other's: each gets a place of their own.
        if (__originalMethod.Name == "Init") __instance.transform.position += Vector3.down * (300 * s.Index);
    }
    static void Finalizer(int __state) => Coop.Exit(__state);
}

[HarmonyPatch(typeof(DanceAbilityUI), "UpdateUI")]
static class DancersTurn
{
    static void Prefix(DanceAbilityUI __instance, out int __state)
    {
        __state = Coop.None;
        if (!Coop.On) return;
        foreach (var s in Coop.Slots) if (ReferenceEquals(s.Dance, __instance)) { __state = Coop.Enter(s.Index); return; }
    }
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// The dance wheel is a menu to the game, and menus stop everybody. With several players it opens in the dancer's view only.
[HarmonyPatch(typeof(UIManager), "PushNewMenu")]
static class OpenWheel
{
    static bool Prefix(IUIMenuController newMenu)
    {
        if (!Coop.On || newMenu is not DanceAbilityUI wheel) return true;
        wheel.gameObject.SetActive(true);
        wheel.IsEnabled = true;
        wheel.Activate();
        wheel.ShowOpeningMenuTransitionAnimation(default);
        return false;
    }
}

[HarmonyPatch(typeof(UIManager), "PopCurrentMenu")]
static class CloseWheel
{
    public static bool Close()
    {
        if (!Coop.On || Coop.Ctx < 0) return false;
        var wheel = Coop.Slots[Coop.Ctx].Dance;
        if (!wheel || !wheel.IsEnabled) return false;
        wheel.IsEnabled = false;
        wheel.Deactivate();
        wheel.gameObject.SetActive(false);
        return true;
    }
    static bool Prefix() => !Close();
}

[HarmonyPatch(typeof(DanceAbility), "OnStopAbility")]
static class StopDancing
{
    static void Prefix(DanceAbility __instance, out int __state) { __state = Coop.EnterFor(__instance.p); CloseWheel.Close(); }
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// What an app on the phone does belongs to the phone's owner, also when an animation sets it off.
[HarmonyPatch]
static class PhoneOwnersTurn
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        var apps = typeof(Reptile.Phone.App).Assembly.GetTypes().Where(t => typeof(Reptile.Phone.App).IsAssignableFrom(t) && !t.IsGenericTypeDefinition);
        foreach (var t in apps)
            foreach (var m in AccessTools.GetDeclaredMethods(t))
                if (!m.IsStatic && !m.IsAbstract && !m.IsGenericMethod && m.ReturnType == typeof(void)
                    && (m.Name is "OnAppEnable" or "OnAppDisable" or "OnAppRefresh" or "OpenContent" || t == typeof(Reptile.Phone.AppCamera) && m.Name != "OnAppTerminate" && m.Name != "Awake"))
                    yield return m;
    }
    static void Prefix(Reptile.Phone.App __instance, out int __state) => __state = __instance.MyPhone ? Coop.EnterFor(__instance.MyPhone.player) : Coop.None;
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// Cameras for cutscenes are "the player's", whoever set them off.
[HarmonyPatch(typeof(WorldHandler), "SetCurrentCamera")]
static class SharedCamera
{
    static void Prefix(out int __state) => __state = Coop.On && Coop.Ctx > 0 ? Coop.Enter(-1) : Coop.None;
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// The world goes on while somebody paints; only the painter is away.
[HarmonyPatch(typeof(Core), "PauseCore")]
static class PaintWhileTheWorldGoesOn
{
    static bool Prefix(PauseType pauseType)
    {
        if (!Coop.On || pauseType != PauseType.Graffiti) return true;
        if (Coop.Ctx >= 0) Coop.Slots[Coop.Ctx].P.OnCoreUpdatePaused();
        return false;
    }
}

[HarmonyPatch(typeof(Core), "UnPauseCore")]
static class BackFromPainting
{
    static bool Prefix(PauseType pauseType)
    {
        if (!Coop.On || pauseType != PauseType.Graffiti) return true;
        if (Core.Instance.IsCorePaused) return true;    // started alone, ends with company
        if (Coop.Ctx >= 0) Coop.Slots[Coop.Ctx].P.OnCoreUpdateUnPaused();
        return false;
    }
}

[HarmonyPatch]
static class PainterIsAway
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "UpdatePlayer", "FixedUpdatePlayer", "LateUpdatePlayer" }.Select(n => (MethodBase)AccessTools.Method(typeof(Reptile.Player), n));
    static bool Prefix(Reptile.Player __instance) => !Coop.On || __instance.isAI || !__instance.inGraffitiGame;
}

/// Alone, painting stops the world. With company the one being painted still has to hold still:
/// the dots and the painter's camera hang on them.
[HarmonyPatch]
static class HoldStillToBePainted
{
    static readonly Dictionary<Reptile.Player, BasicEnemy> held = new();

    [HarmonyPostfix, HarmonyPatch(typeof(Reptile.Player), "StartGraffitiMode")]
    static void Start(Reptile.Player __instance, GraffitiSpot graffitiSpot)
    {
        if (!Coop.On || !__instance.inGraffitiGame || Core.Instance.IsCorePaused) return;
        if (graffitiSpot.GetComponentInParent<BasicEnemy>() is not { } e || !e) return;
        Release(__instance);
        held[__instance] = e;
        e.Pause();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Reptile.Player), "EndGraffitiMode")]
    static void End(Reptile.Player __instance) => Release(__instance);

    static void Release(Reptile.Player p)
    {
        if (!held.TryGetValue(p, out var e)) return;
        held.Remove(p);
        if (e) e.UnPause();
    }

    /// Somebody else can end the fight meanwhile. The one being painted is about to go: the painter stops first.
    [HarmonyPrefix, HarmonyPatch(typeof(Battle), "DestroyAllEnemies")]
    static void Cleared(Battle __instance)
    {
        foreach (var (p, e) in held.Select(h => (h.Key, h.Value)).ToList())
        {
            if (Coop.Of(p) is not { } s || !s.Painting || !s.Graffiti || !__instance.spawnedEnemies.Any(x => x.enemy == e)) continue;
            int prev = Coop.Enter(s.Index);
            try
            {
                s.Graffiti.CancelGame();
                // Giving up in the middle of the close-up would leave its picture on the screen.
                if (p.ui) p.ui.closeUp.enabled = false;
            }
            finally { Coop.Exit(prev); }
        }
    }

    public static void Forget() => held.Clear();
}

/// Everybody in a borough keeps hold of "the player" for good: what a conversation changes, player 1 would get.
[HarmonyPatch]
static class TalkersChange
{
    static Reptile.Player talker;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NPC), "StartTalking")]
    static void Talk() => Note();

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NPC), "StartTalkingWithConvoStarter")]
    static void Answer() => Note();

    static void Note()
    {
        if (Coop.On && Coop.Ctx >= 0) talker = Coop.Slots[Coop.Ctx].P;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NPC), "ChangeMovestyle")]
    static void Before(NPC __instance, out (Reptile.Player, int, MoveStyle) __state)
    {
        __state = (__instance.player, Coop.None, default);
        if (!Coop.On || Coop.Of(talker) is not { Index: > 0 }) return;
        __instance.player = talker;
        var progress = Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(talker.character);
        __state = (__state.Item1, Coop.Enter(Coop.Of(talker).Index), progress.moveStyle);
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(NPC), "ChangeMovestyle")]
    static void After(NPC __instance, (Reptile.Player, int, MoveStyle) __state)
    {
        if (__state.Item2 == Coop.None) return;
        // Player 1's save stays player 1's; theirs is remembered in the options.
        var save = Core.Instance.SaveManager;
        save.CurrentSaveSlot.GetCharacterProgress(__instance.player.character).moveStyle = __state.Item3;
        save.SaveCurrentSaveSlot();
        __instance.player = __state.Item1;
        Coop.Exit(__state.Item2);
    }
}

/// The game quits on any error in its update. With several players it carries on, and the log says what happened.
[HarmonyPatch(typeof(Core), "HandleExceptionInGame")]
static class CarryOn
{
    static string last;
    static bool Prefix(System.Exception exception)
    {
        if (!Coop.On) return true;
        string s = exception.ToString();
        if (s != last) Plugin.Log.LogError("Error in the game: " + (last = s));
        return false;
    }
}

// ---- player 1's save stays player 1's ----

[HarmonyPatch(typeof(Reptile.Player), "SaveSelectedCharacter")]
static class OwnCharacterOnly
{
    static bool Prefix(Reptile.Player __instance) => Coop.Ctx <= 0 && Coop.Of(__instance) is not { Index: > 0 };
}

[HarmonyPatch(typeof(WorldHandler), "SetNPCAvailabilityBasedOnCharacter")]
static class NpcsFollowPlayerOne
{
    static bool Prefix() => Coop.Ctx <= 0;
}

[HarmonyPatch(typeof(Reptile.Player), "SetOutfit")]
static class OwnOutfitOnly
{
    static int Who(Reptile.Player p) => p.isAI ? 0 : Coop.Of(p) is { } s ? s.Index : Coop.Ctx;

    // CrewBoom, which dresses the characters that came with it, notes the outfit in the save for whoever it is.
    [HarmonyPriority(Priority.First)]
    static bool Prefix(Reptile.Player __instance, int setOutfit, out int __state)
    {
        int i = Who(__instance);
        __state = -1;
        if (i <= 0) return true;
        __state = Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(__instance.character)?.outfit ?? -1;
        // Only CrewBoom can dress its own.
        if (Mods.Custom(__instance.character)) { Coop.Slots[i].Outfit = setOutfit; return true; }
        __instance.characterVisual.GetComponentInChildren<SkinnedMeshRenderer>().material = __instance.characterConstructor.CreateCharacterMaterial(__instance.character, setOutfit);
        Coop.Slots[i].Outfit = setOutfit;
        return false;
    }

    static void Postfix(Reptile.Player __instance, int __state)
    {
        if (__state >= 0 && Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(__instance.character) is { } g) g.outfit = __state;
    }
}

/// Scenes fill the whole screen. Whoever starts or ends one, its curtain and bars are everybody's.
[HarmonyPatch]
static class ScenesAreEverybodys
{
    static IEnumerable<MethodBase> TargetMethods() => typeof(SequenceHandler).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
        .Where(m => m.ReturnType == typeof(void) && (m.Name.StartsWith("StartEntering") || m.Name.StartsWith("Exit") || m.Name.StartsWith("Skip") || m.Name.StartsWith("SetIn") || m.Name.StartsWith("SetExit")));
    static void Prefix(out int __state) => __state = Coop.On ? Coop.Enter(-1) : Coop.None;
    static void Finalizer(int __state) => Coop.Exit(__state);
}
