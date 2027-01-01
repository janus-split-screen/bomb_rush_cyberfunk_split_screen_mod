using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Reptile;
using Rewired;
using UnityEngine;

namespace SplitScreen;

/// The game has one Rewired player. Here are three more, and the rules for who gets which controller.
static class Inputs
{
    static readonly Joystick[] pads = new Joystick[4];
    static readonly string[] lostId = new string[4];
    static bool ready;

    public static Joystick Pad(Slot s) => pads[s.Index];
    public static bool Lost(Slot s) => s.Joined && s.Index > 0 && pads[s.Index] == null;
    public static Rewired.Player Rewired(int i) => ReInput.isReady && i < ReInput.players.playerCount ? ReInput.players.GetPlayer(i) : null;
    public static IEnumerable<Joystick> Free => ReInput.controllers.Joysticks.Where(j => !pads.Contains(j));

    public static void Tick()
    {
        if (!ReInput.isReady || Core.Instance.GameInput == null) return;
        if (!ready) { ready = true; Plugin.Log.LogInfo("Controller seats: " + ReInput.players.playerCount); }
        var all = ReInput.controllers.Joysticks;
        for (int i = 0; i < 4; i++)
            if (pads[i] != null && !all.Contains(pads[i]))
            {
                Plugin.Log.LogInfo($"Player {i + 1}'s controller is gone");
                pads[i] = null;
            }
        if (Settings.KeyboardP1.Value && pads[0] != null) Take(Coop.Main);
        if (!Coop.InStage && !Lobby.InMainMenu)
        {
            // Menus before the game: every controller nobody owns works for player 1, as without the mod.
            foreach (var j in Free.ToList()) Assign(j, 0);
            return;
        }
        // Player 1's controller: the one last used, or the first.
        if (pads[0] == null && !Settings.KeyboardP1.Value && !keys)
        {
            var r = Rewired(0);
            var last = r.controllers.GetLastActiveController(ControllerType.Joystick) as Joystick;
            pads[0] = Launch.For(0) is { } mine && Free.Contains(mine) ? mine : last != null && Free.Contains(last) ? last : Free.FirstOrDefault();
            if (pads[0] != null) Assign(pads[0], 0);
        }
        // An open dance wheel is operated with the menu buttons, whatever the others switch meanwhile.
        if (Coop.On)
            foreach (var s in Coop.Here)
                if (s.Dance && s.Dance.IsEnabled) Rewired(s.Index).controllers.maps.SetMapsEnabled(true, 1);
        // Somebody whose controller went away gets the next one that turns up.
        foreach (var s in Coop.Slots)
            if (Lost(s) && Free.FirstOrDefault(j => !Launch.Reserved(j)) is { } found) Give(s, found);
        foreach (var j in Free.ToList())
        {
            Unassign(j);
            if (Launch.Reserved(j)) continue;
            if (Start(j) || Lobby.Open && Pressed(j, t => t.actionBottomRow1))
            {
                if (Coop.Count < 4) Coop.Join(j);
            }
            else if (!Coop.On && !Lobby.Open && !Settings.KeyboardP1.Value && j.GetAnyButtonDown())
            {
                // Alone, player 1 may pick up any controller.
                if (pads[0] != null) Unassign(pads[0]);
                pads[0] = j; keys = false;
                Assign(j, 0);
            }
        }
    }

    /// Player 1 has put the controller down for somebody else, until the lobby is opened with one again.
    static bool keys;
    public static void SwitchKeys()
    {
        if (Settings.KeyboardP1.Value) { Settings.KeyboardP1.Value = keys = false; return; }
        keys = pads[0] != null;
        if (keys) Take(Coop.Main);
    }
    /// Opening the lobby with a controller takes it up again. Mouse and keyboard say nothing: player 1 has a controller
    /// if there is one, until they choose otherwise.
    public static void WhoOpened()
    {
        if (Rewired(0)?.controllers.GetLastActiveController() is Joystick) keys = false;
    }

    // ---- the mod's own menus ----

    public struct Nav { public int X, Y; public bool Ok, Back, X1, Y1; }
    static readonly float[] repeat = new float[4];

    public static bool Pressed(Joystick j, Func<IGamepadTemplate, IControllerTemplateButton> b) { var t = j?.GetTemplate<IGamepadTemplate>(); return t != null && b(t).justPressed; }
    public static bool Held(Joystick j, Func<IGamepadTemplate, IControllerTemplateButton> b) { var t = j?.GetTemplate<IGamepadTemplate>(); return t != null && b(t).value; }

    /// What somebody does in a menu, with their controller or player 1's keyboard. Directions repeat while they are held.
    public static Nav Read(Slot s)
    {
        var pad = Pad(s);
        bool k = s.Index == 0;
        var n = new Nav();
        var g = pad?.GetTemplate<IGamepadTemplate>();
        Vector2 stick = g != null ? g.leftStick.value : Vector2.zero;
        if (Held(pad, t => t.dPad.up) || stick.y > 0.6f || k && Input.GetKey(KeyCode.UpArrow)) n.Y = -1;
        else if (Held(pad, t => t.dPad.down) || stick.y < -0.6f || k && Input.GetKey(KeyCode.DownArrow)) n.Y = 1;
        else if (Held(pad, t => t.dPad.left) || stick.x < -0.6f || k && Input.GetKey(KeyCode.LeftArrow)) n.X = -1;
        else if (Held(pad, t => t.dPad.right) || stick.x > 0.6f || k && Input.GetKey(KeyCode.RightArrow)) n.X = 1;
        if (n.X == 0 && n.Y == 0) repeat[s.Index] = 0;
        else if (Time.realtimeSinceStartup > repeat[s.Index]) repeat[s.Index] = Time.realtimeSinceStartup + (repeat[s.Index] == 0 ? 0.35f : 0.13f);
        else n.X = n.Y = 0;
        n.Ok = Pressed(pad, t => t.actionBottomRow1) || k && Input.GetKeyDown(KeyCode.Return);
        n.Back = Pressed(pad, t => t.actionBottomRow2) || k && Input.GetKeyDown(KeyCode.Escape);
        n.X1 = Pressed(pad, t => t.actionTopRow1) || k && Input.GetKeyDown(KeyCode.X);
        n.Y1 = Pressed(pad, t => t.actionTopRow2) || k && Input.GetKeyDown(KeyCode.Y);
        return n;
    }

    public static bool Start(Joystick j)
    {
        if (j == null) return false;
        var t = j.GetTemplate<IGamepadTemplate>();
        if (t != null) return t.center2.justPressed;
        foreach (var b in j.ButtonElementIdentifiers)
            if (b.name is "Start" or "Options" or "Menu" or "+" && j.GetButtonDownById(b.id)) return true;
        return false;
    }

    public static void Give(Slot s, Joystick j)
    {
        pads[s.Index] = j;
        if (j != null) Assign(j, s.Index);
    }

    public static void Take(Slot s)
    {
        if (pads[s.Index] != null) Unassign(pads[s.Index]);
        pads[s.Index] = null;
    }

    static void Unassign(Joystick j)
    {
        for (int i = 0; i < 4; i++) { var r = Rewired(i); if (r != null && r.controllers.ContainsController(j)) r.controllers.RemoveController(j); }
    }

    static void Assign(Joystick j, int i)
    {
        var r = Rewired(i);
        if (r == null || r.controllers.ContainsController(j)) return;
        r.controllers.AddController(j, true);
        SyncMaps(i);
    }

    /// A controller that just arrived has all its button layouts on: make them what the game has switched on now.
    static void SyncMaps(int i)
    {
        var game = Core.Instance.GameInput;
        var on = game.RewiredMappingHandler.GetAllUniqueEnabledControllerMapCategoryIDs(0);
        var maps = Rewired(i).controllers.maps;
        maps.SetAllMapsEnabled(false);
        foreach (int c in on) maps.SetMapsEnabled(true, For(i, c));
    }

    /// Somebody who is painting keeps the painting layout when the game switches everybody to playing.
    public static int For(int i, int category) => category is 0 or 6 && Coop.Slots[i].Painting ? 4 : category;

    public static int Player => Coop.Ctx < 0 ? 0 : Coop.Ctx;
    public static bool Shared(int playerId) => playerId == 0 && Coop.Ctx < 0 && Coop.On;
}

[HarmonyPatch(typeof(GameInput), "InitializeRewiredPrefab")]
static class MoreSeats
{
    static void Prefix(GameInput __instance)
    {
        var data = __instance.rewiredInputManagerPrefab.GetComponent<InputManager_Base>().userData;
        var players = Traverse.Create(data).Field("players").GetValue<List<Rewired.Data.Player_Editor>>();
        int first = players.FindIndex(p => p.name != "System" && Traverse.Create(p).Field("_startPlaying").GetValue<bool>());
        if (first < 0) first = players.Count - 1;
        if (players.Count > 2) return;
        for (int i = 1; i < 4; i++) data.DuplicatePlayer(first);
        for (int i = 1; i < 4; i++)
        {
            var t = Traverse.Create(players[first + i]);    // copies are put right after the original
            t.Field("_name").SetValue("Player" + i);
            t.Field("_descriptiveName").SetValue("Player " + i);
            t.Field("_assignMouseOnStart").SetValue(false);
            t.Field("_assignKeyboardOnStart").SetValue(false);
            t.Field("_excludeFromControllerAutoAssignment").SetValue(true);
        }
        Plugin.Log.LogInfo("Rewired players: " + string.Join(", ", players.Select(p => p.id + " " + p.name)));
    }
}

/// "The player" is whoever is being updated.
[HarmonyPatch]
static class WhoseController
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(GameInput), "GetRewiredPlayer"),
        AccessTools.Method(typeof(RewiredControllerHandler), "GetRewiredPlayer"),
        AccessTools.Method(typeof(RewiredMappingHandler), "GetRewiredPlayer"),
    };
    static bool Prefix(int playerId, ref Rewired.Player __result)
    {
        if (playerId != 0 || Coop.Ctx <= 0) return true;
        __result = Inputs.Rewired(Coop.Ctx);
        return __result == null;
    }
}

/// Whoever hasn't pressed anything yet counts as somebody at a keyboard, which the others don't have: their button hints failed.
/// Player 1 gets a controller's hints from the start if a launcher gave them one.
[HarmonyPatch(typeof(RewiredControllerHandler), "GetPlayerFirstAssignedController")]
static class HintsBeforeTheFirstButton
{
    static void Postfix(int playerId, ref Controller __result)
    {
        if (playerId != 0) return;
        var mine = Coop.Ctx > 0 ? Inputs.Pad(Coop.Slots[Coop.Ctx]) : Launch.For(0);
        if (mine != null) __result = mine;
    }
}

/// In menus and cutscenes anybody's buttons count. The game asks for buttons well over a hundred times a frame, so this has to be quick:
/// one hook for each kind of question, which needn't look up what it was asked.
static class AnybodysButtons
{
    public static void Answer(int kind, int actionId, int playerId, ref bool result)
    {
        if (result && playerId == 0 && Coop.InStage && (Coop.Ctx >= 0 ? Menu.Blocks(Coop.Ctx) : Menu.Open) || result && actionId == 4 && Menu.Combination(Math.Max(0, Coop.Ctx))) { result = false; return; }
        if (result || !Inputs.Shared(playerId)) return;
        for (int i = 1; i < 4 && !result; i++)
        {
            if (!Coop.Slots[i].Joined || Menu.Blocks(i) || actionId == 4 && Menu.Combination(i)) continue;
            var r = Inputs.Rewired(i);
            result = kind switch { 0 => r.GetButtonDown(actionId), 1 => r.GetButton(actionId), _ => r.GetButtonUp(actionId) };
        }
    }
}

[HarmonyPatch(typeof(GameInput), "GetButtonNew", typeof(int), typeof(int))]
static class AnybodyPressed { static void Postfix(int actionId, int playerId, ref bool __result) => AnybodysButtons.Answer(0, actionId, playerId, ref __result); }
[HarmonyPatch(typeof(GameInput), "GetButtonHeld")]
static class AnybodyHolds { static void Postfix(int actionId, int playerId, ref bool __result) => AnybodysButtons.Answer(1, actionId, playerId, ref __result); }
[HarmonyPatch(typeof(GameInput), "GetButtonUp")]
static class AnybodyLetGo { static void Postfix(int actionId, int playerId, ref bool __result) => AnybodysButtons.Answer(2, actionId, playerId, ref __result); }

[HarmonyPatch(typeof(GameInput), "GetAxis")]
static class AnybodysSticks
{
    static void Postfix(int actionId, int playerId, ref float __result)
    {
        if (playerId == 0 && Coop.InStage && Menu.Uses(Math.Max(0, Coop.Ctx))) { __result = 0; return; }
        if (!Inputs.Shared(playerId)) return;
        for (int i = 1; i < 4; i++)
        {
            if (!Coop.Slots[i].Joined) continue;
            float v = Inputs.Rewired(i).GetAxis(actionId);
            if (Math.Abs(v) > Math.Abs(__result)) __result = v;
        }
    }
}

/// Button layouts switched for everybody when nobody in particular is being updated.
[HarmonyPatch]
static class EverybodysLayouts
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(RewiredMappingHandler), "EnableControllerMap"),
        AccessTools.Method(typeof(RewiredMappingHandler), "DisableControllerMap"),
        AccessTools.Method(typeof(RewiredMappingHandler), "DisableAllControllerInputMaps"),
    };
    static void Postfix(System.Reflection.MethodBase __originalMethod, object[] __args)
    {
        bool all = __args.Length == 1;
        if ((int)__args[__args.Length - 1] != 0 || Coop.Ctx >= 0) return;
        int category = all ? -1 : (int)__args[0];
        bool on = __originalMethod.Name == "EnableControllerMap";
        for (int i = 0; i < 4; i++)
        {
            var maps = Inputs.Rewired(i)?.controllers.maps;
            if (maps == null) continue;
            if (all) { if (i > 0) maps.SetAllMapsEnabled(false); }
            else if (on && Inputs.For(i, category) != category) { maps.SetMapsEnabled(false, category); maps.SetMapsEnabled(true, 4); }
            else if (i > 0) maps.SetMapsEnabled(on, category);
        }
    }
}

/// The menus' own input module listens to everybody as well.
[HarmonyPatch(typeof(MenuNavigationController), "SetupUINavigation")]
static class MenuPlayers
{
    static void Prefix(MenuNavigationController __instance)
    {
        var module = Core.Instance.UIManager.uiEventSystem?.GetComponent<Rewired.Integration.UnityUI.RewiredStandaloneInputModule>();
        if (module) module.UseAllRewiredGamePlayers = true;
    }
}
