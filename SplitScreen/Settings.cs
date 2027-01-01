using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace SplitScreen;

public enum Layout { SideBySide, TopBottom }
public enum Seat { Player1, Player2, Player3, Player4 }
public enum Fall { Revive, GameOver }
public enum Exits { WaitForEverybody, FirstDecides }

public enum Borough { VersumHill, MillenniumSquare, BrinkTerminal, MillenniumMall, PyramidIsland, Mataan, Hideout }

/// The mod's options: the config file, overridden for one run by launch settings.
static class Settings
{
    public static ConfigEntry<Layout> TwoPlayers;
    public static ConfigEntry<Seat> WidePlayer;
    public static ConfigEntry<string> Players;
    public static ConfigEntry<float> HudScale;
    public static ConfigEntry<bool> JoinHint, Divider, Markers, Lighter, KeyboardP1, RaiseScores, HelperMenu;
    public static ConfigEntry<Fall> KnockedOut;
    public static ConfigEntry<float> GetUpAfter;
    public static ConfigEntry<Exits> Exits;
    public static ConfigEntry<bool> MoreAttackers, StoryPolice, SessionPolice;
    public static ConfigEntry<Game> Game;
    public static ConfigEntry<Length> Length;
    public static ConfigEntry<Word> Word;
    public static ConfigEntry<Borough> Borough;
    public static ConfigEntry<string> Map;
    static ConfigFile file;
    public const float GraffitiWidth = 1.12f;   // width of the graffiti game's dots, seen in heights of the screen

    public static void Load(ConfigFile c)
    {
        file = c;
        TwoPlayers = c.Bind("View", "TwoPlayers", Layout.SideBySide, "How the screen is divided for two players.");
        WidePlayer = c.Bind("View", "WidePlayer", Seat.Player1, "With three players: who has the wide view at the top. The other two share the lower half. Four get a quarter each.");
        HudScale = c.Bind("View", "HudScale", 0.56f, new ConfigDescription("Size of the score, health and phone of each player when the screen is split.", new AcceptableValueRange<float>(0.4f, 1f)));
        JoinHint = c.Bind("View", "JoinHint", true, "Show how to add players: when a borough starts, when a free controller is connected, and in the pause menu.");
        Divider = c.Bind("View", "Divider", true, "A black line between the views.");
        Lighter = c.Bind("View", "LighterViews", true, "While the screen is divided, leave out fine detail that small views can't show: a shorter delay between button and picture. Off: every view in full detail.");
        Markers = c.Bind("View", "PartnerMarkers", true, "Show where the partners are: name and distance, and an arrow when they are out of view.");
        Players = c.Bind("Players", "Remembered", "", "Written by the mod: the last character, outfit and style of players 2 to 4, by seat or by name. Empty it to forget them.");
        KeyboardP1 = c.Bind("Controls", "Player1KeyboardOnly", false, "Player 1 plays on keyboard and mouse, so that every controller is free for the others.");
        HelperMenu = c.Bind("Controls", "HelperMenu", true, "Hold Select and press Start: opens the split screen menu.");
        KnockedOut = c.Bind("Rules", "KnockedOut", Fall.Revive, "Revive: whoever is knocked out stays down until somebody helps. GameOver: one knocked out is game over, as in the game.");
        GetUpAfter = c.Bind("Rules", "GetUpAfter", 30f, new ConfigDescription("Seconds until a player who is down gets up without help. 0: never.", new AcceptableValueRange<float>(0f, 120f)));
        Exits = c.Bind("Rules", "Exits", SplitScreen.Exits.WaitForEverybody, "Leaving a borough: everybody has to be at the exit, or the first one takes everybody along.");
        RaiseScores = c.Bind("Rules", "RaiseTargetScores", true, "Score battles add up everybody's score, and ask for as much more.");
        Game = c.Bind("Versus", "Mode", SplitScreen.Game.ScoreBattle, "The versus mode chosen last.");
        Length = c.Bind("Versus", "Length", SplitScreen.Length.Normal, "How long a match is: half, normal, or twice as long.");
        Word = c.Bind("Versus", "Word", SplitScreen.Word.Cyber, "Beat that: five letters or three until somebody is out.");
        Borough = c.Bind("Versus", "Borough", SplitScreen.Borough.MillenniumSquare, "The place chosen last for versus.");
        Map = c.Bind("Versus", "Map", "", "The name of a custom map, if one was chosen last for versus instead of a borough.");
        StoryPolice = c.Bind("Rules", "StoryPolice", true, "Police go after graffiti writers in the story.");
        SessionPolice = c.Bind("Versus", "Police", false, "Police in free skating and versus matches.");
        MoreAttackers = c.Bind("Rules", "MoreAttackers", true, "With more players, more police go for you at once: one more for each extra player.");
    }

    /// What the file says, for the options that were overridden for this run.
    static readonly Dictionary<ConfigEntryBase, object> own = new();
    static bool busy;

    /// Somebody changed an option in the menu: that is saved, the overridden ones keep their own value in the file.
    static void Changed(object _, SettingChangedEventArgs e)
    {
        if (busy || own.Count == 0) return;
        own.Remove(e.ChangedSetting);
        busy = true;
        var now = new Dictionary<ConfigEntryBase, object>();
        try
        {
            foreach (var o in own) { now[o.Key] = o.Key.BoxedValue; o.Key.BoxedValue = o.Value; }
            file.Save();
        }
        finally { foreach (var o in now) o.Key.BoxedValue = o.Value; busy = false; }
    }

    /// For this run only: the file keeps its value.
    public static bool Override(string name, string value)
    {
        foreach (var def in file.Keys)
        {
            if (!string.Equals(def.Key, name, StringComparison.OrdinalIgnoreCase)) continue;
            var e = file[def];
            try
            {
                object v = e.SettingType.IsEnum ? Enum.Parse(e.SettingType, value, true) : TomlTypeConverter.ConvertToValue(value, e.SettingType);
                if (e.SettingType.IsEnum && !Enum.IsDefined(e.SettingType, v)) return false;
                if (own.Count == 0) { file.SaveOnConfigSet = false; file.SettingChanged += Changed; }
                if (!own.ContainsKey(e)) own[e] = e.BoxedValue;
                busy = true;
                try { e.BoxedValue = v; } finally { busy = false; }
                return true;
            }
            catch { return false; }
        }
        return false;
    }
}
