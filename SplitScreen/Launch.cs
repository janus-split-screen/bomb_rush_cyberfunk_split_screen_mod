using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Reptile;
using Rewired;
using UnityEngine;

namespace SplitScreen;

/// Starting straight into a session, for launchers: from the command line, from SS_... in the environment,
/// or from a file splitscreen.txt in BepInEx/config with the same words as the command line.
static class Launch
{
    /// The names given at the start, by seat.
    static string[] names;
    /// Names that a launcher keeps up to date in a file, one line for each controller: "1=Name". Empty: nobody's yet.
    static readonly string[] called = new string[4];
    static readonly string namesFile = Path.Combine(BepInEx.Paths.ConfigPath, "splitscreen-names.txt");
    static DateTime written;
    static float looked;

    /// The name of whoever sits there, or null.
    public static string NameOf(int i)
    {
        string n = called[i] ?? (names != null && i < names.Length ? names[i] : "");
        return n == "" ? null : n;
    }
    static string Clean(string n) { n = n.Replace('<', ' ').Replace('>', ' ').Trim(); return n.Length > 16 ? n.Substring(0, 15).Trim() + "." : n; }

    /// People can come and go while the game runs, so the name goes with the controller, not with the seat.
    public static void Meet(Slot s)
    {
        called[s.Index] = null;
        if (s.Index == 0 || !s.Joined || !File.Exists(namesFile)) return;
        var pad = Inputs.Pad(s);
        int k = pad == null ? -1 : ReInput.controllers.Joysticks.IndexOf(pad);
        var lines = File.ReadAllLines(namesFile);
        string n = k >= 0 && k < lines.Length ? Clean(lines[k].Substring(lines[k].IndexOf('=') + 1)) : "";
        called[s.Index] = Coop.Slots.Any(o => o != s && o.Joined && NameOf(o.Index) == n) ? "" : n;
    }

    static void Names()
    {
        if (Time.unscaledTime < looked + 1) return;
        looked = Time.unscaledTime;
        if (!File.Exists(namesFile) || File.GetLastWriteTimeUtc(namesFile) is var t && t == written) return;
        written = File.GetLastWriteTimeUtc(namesFile);
        foreach (var s in Coop.Slots) Meet(s);
    }

    static int players;
    static string load;
    static string[] pads;
    static bool loading, passed;
    /// The window's size, whatever the game's own settings say. 0: not given.
    public static int Width, Height;

    /// The title screen waits for a button: a direct start goes on by itself, once.
    public static void Title(SplashScreen title)
    {
        if (load == null || passed) return;
        passed = true;
        title.DelayedContinueToGame();
    }
    static float since;
    /// What is said on the screen about a controller that isn't there.
    public static string Missing;

    public static void Read()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToList();
        string path = Path.Combine(BepInEx.Paths.ConfigPath, "splitscreen.txt");
        if (File.Exists(path)) a = File.ReadAllText(path).Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Concat(a).ToList();
        foreach (var n in new[] { "players", "pads", "load", "names", "size", "option" })
            if (Environment.GetEnvironmentVariable("SS_" + n.ToUpper()) is { Length: > 0 } v)
                foreach (var part in n == "option" ? v.Split(';') : new[] { v }) { a.Insert(0, part); a.Insert(0, "--ss-" + n); }
        for (int i = 0; i < a.Count; i++)
        {
            if (!a[i].StartsWith("--ss-")) continue;
            string key = a[i].Substring(5), value = null;
            int eq = key.IndexOf('=');
            if (eq > 0) { value = key.Substring(eq + 1); key = key.Substring(0, eq); }
            else if (i + 1 < a.Count && !a[i + 1].StartsWith("--")) value = a[++i];
            Plugin.Log.LogInfo($"Launch setting {key} = {value}");
            if (string.IsNullOrEmpty(value)) { Bad(key, "needs a value"); continue; }
            switch (key)
            {
                case "players":
                    if (int.TryParse(value, out int n) && n >= 1 && n <= 4) players = n; else Bad(key, "must be 1 to 4, not " + value);
                    break;
                case "pads":
                    var list = value.Split(',').Select(x => x.Trim().ToLower()).ToArray();
                    if (list.Length > 4 || list.Where((x, k) => !(int.TryParse(x, out int p) && p >= 0) && !(x == "keyboard" && k == 0)).Any()) Bad(key, "must be numbers such as 0,1,2 (keyboard only for player 1), not " + value);
                    else if (list.Distinct().Count() != list.Length) Bad(key, "has the same controller twice: " + value);
                    else pads = list;
                    break;
                case "load":
                    if (value is "last" or "new" or "menu" or "versus" || int.TryParse(value, out int s) && s >= 1 && s <= 4) load = value; else Bad(key, "must be last, new, menu, versus or a save slot from 1 to 4, not " + value);
                    break;
                case "size":
                    var wh = value.ToLower().Split('x');
                    if (wh.Length == 2 && int.TryParse(wh[0], out int w) && int.TryParse(wh[1], out int h) && w >= 320 && h >= 240) { Width = w; Height = h; } else Bad(key, "must be like 1920x1080, not " + value);
                    break;
                case "names": names = value.Split(',').Select(Clean).ToArray(); break;
                case "option":
                    int e = value.IndexOf('=');
                    if (e < 1 || !Settings.Override(value.Substring(0, e), value.Substring(e + 1))) Bad(key, "isn't an option with a fitting value: " + value);
                    break;
                default: Bad(key, "is unknown"); break;
            }
        }
        if (pads != null && pads[0] == "keyboard") Settings.Override("Player1KeyboardOnly", "true");
    }

    static void Bad(string key, string why) => Plugin.Log.LogWarning($"Launch setting --ss-{key} ignored: it {why}");

    /// Only until everybody has arrived: after that any controller can join, or stand in for a lost one.
    public static bool Reserved(Joystick j) => players > 0 && pads != null && Wanted(j) >= 0;
    static int Wanted(Joystick j)
    {
        var all = ReInput.controllers.Joysticks;
        for (int i = 0; i < pads.Length; i++) if (int.TryParse(pads[i], out int k) && k < all.Count && all[k] == j) return i;
        return -1;
    }
    /// The controller meant for a player, if it is connected.
    public static Joystick For(int i)
    {
        if (pads == null || i >= pads.Length || !int.TryParse(pads[i], out int k)) return null;
        var all = ReInput.controllers.Joysticks;
        return k < all.Count ? all[k] : null;
    }

    public static void Tick()
    {
        Missing = null;
        if (!ReInput.isReady) return;
        Names();
        if (load != null && !loading) Load();
        if (!Coop.InStage && !Lobby.InMainMenu) return;
        // Player 1 picks first, unless it is said who gets what.
        if (players > 1 && pads == null && !Settings.KeyboardP1.Value && Inputs.Pad(Coop.Main) == null) { Missing = "WAITING FOR THE CONTROLLER OF " + Seat(0); return; }
        for (int i = 1; i < players; i++)
        {
            var s = Coop.Slots[i];
            if (s.Joined && Inputs.Pad(s) != null) continue;
            var j = pads != null ? For(i) : Inputs.Free.FirstOrDefault();
            if (j != null && Inputs.Free.Contains(j))
            {
                if (s.Joined) Inputs.Give(s, j); else Coop.Join(j);
                Plugin.Log.LogInfo($"Player {i + 1} has controller {ReInput.controllers.Joysticks.IndexOf(j)}: {j.name}");
            }
            else { Missing ??= "WAITING FOR THE CONTROLLER OF " + Seat(i); if (!s.Joined) break; }
        }
        // Everybody has been here once: from now on leaving is allowed.
        if (Enumerable.Range(1, Math.Max(0, players - 1)).All(i => Coop.Slots[i].Joined && Inputs.Pad(Coop.Slots[i]) != null)) players = 0;
    }

    static string Seat(int i) => NameOf(i)?.ToUpper() ?? "PLAYER " + (i + 1);

    /// As if the save had been picked in the main menu.
    static void Load()
    {
        var c = Core.Instance;
        if (c.UIManager.mainMenu == null || !c.UIManager.IsShowingAnyMenu || c.BaseModule.IsLoading) { since = 0; return; }
        since += Time.unscaledDeltaTime;
        if (since < 1) return;
        loading = true;
        if (load == "menu") return;
        if (load == "versus") { Party.Start(Party.Chosen); return; }
        var sm = c.SaveManager;
        int slot = -1;
        if (load == "last") { var last = sm.FindLastPlayedSaveSlot(); slot = last != null ? last.saveSlotId : 0; }
        else if (load == "new") { for (int i = 0; i < 4 && slot < 0; i++) if (!sm.IsSaveSlotOccupied(i)) slot = i; }
        else slot = int.Parse(load) - 1;
        if (slot < 0) { Plugin.Log.LogWarning("Launch setting --ss-load new: every save slot is in use. Staying in the menu."); return; }
        Plugin.Log.LogInfo("Loading save slot " + (slot + 1));
        c.UIManager.PopAllMenusInstant();
        c.UIManager.RemoveMainMenu();
        var b = c.BaseModule;
        b.StopMainMenuSceneMusic();
        b.UnloadMainMenuScene();
        if (sm.IsSaveSlotOccupied(slot)) b.StartGameFromSaveSlot(slot); else b.StartNewGameForSaveSlot(slot);
    }
}

/// The saved resolution would replace the size a launcher asked for. The settings themselves stay as they are.
[HarmonyLib.HarmonyPatch(typeof(VideoSettingsManager), "ApplyResolution")]
static class SizeFromOutside
{
    static bool Prefix()
    {
        if (Launch.Width == 0) return true;
        Screen.SetResolution(Launch.Width, Launch.Height, FullScreenMode.Windowed);
        return false;
    }
}

[HarmonyLib.HarmonyPatch(typeof(SplashScreen), "AddRewiredInputListener")]
static class PastTheTitle
{
    static void Postfix(SplashScreen __instance) => Plugin.Guard(() => Launch.Title(__instance));
}
