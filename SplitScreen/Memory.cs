using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// What players 2 to 4 have chosen: character, outfit and style, kept in the options file for the next time.
/// Player 1's are in the game's own save.
static class Memory
{
    /// Who sits there: the name given at the start, or the seat.
    static string Key(Slot s)
    {
        var name = new string((Launch.NameOf(s.Index) ?? "").Select(c => c is ';' or '=' or ':' || char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return name == "" ? "P" + (s.Index + 1) : name;
    }

    static List<KeyValuePair<string, string>> All() => Settings.Players.Value.Split(';').Select(x => x.Split('='))
        .Where(x => x.Length == 2 && x[0].Trim() != "").Select(x => new KeyValuePair<string, string>(x[0].Trim(), x[1].Trim())).ToList();

    public static bool Recall(Slot s, out Characters character, out int outfit, out MoveStyle style)
    {
        character = Characters.NONE; outfit = 0; style = MoveStyle.SKATEBOARD;
        string key = Key(s), was = All().FirstOrDefault(x => x.Key == key).Value;
        var w = was?.Split(':');
        return w != null && w.Length == 3 && Mods.Parse(w[0], out character)
            && int.TryParse(w[1], out outfit) && outfit >= 0 && outfit < 4 && Enum.TryParse(w[2], out style) && Rides(style);
    }

    static bool Rides(MoveStyle m) => m is MoveStyle.BMX or MoveStyle.SKATEBOARD or MoveStyle.INLINE;

    /// What they were given to start with is not a choice of theirs.
    public static void Start(Slot s) => s.Known = (s.P.character, s.Outfit, s.P.moveStyleEquipped);

    /// Looks whether they have changed something.
    public static void Look(Slot s)
    {
        if (s.Index == 0 || !s.P) return;
        s.Character = s.P.character;
        if (Rides(s.P.moveStyleEquipped)) s.Style = s.P.moveStyleEquipped;
        var now = (s.Character, s.Outfit, s.Style);
        if (now == s.Known) return;
        s.Known = now;
        string key = Key(s);
        var all = All();
        all.RemoveAll(x => x.Key == key);
        all.Add(new KeyValuePair<string, string>(key, $"{Mods.IdOf(s.Character)}:{s.Outfit}:{s.Style}"));
        Settings.Players.Value = string.Join("; ", all.Select(x => x.Key + "=" + x.Value));
    }

    /// Another save may not have found the outfit yet.
    public static bool HasOutfit(Characters c, int outfit)
    {
        if (outfit == 0 || Mods.Custom(c)) return true;
        foreach (var menu in Resources.FindObjectsOfTypeAll<OutfitSwitchMenu>())
        {
            var u = menu.outfitUnlockables?.FirstOrDefault(x => x && x.character == c && x.outfitIndex == outfit);
            if (u) return Core.Instance.Platform.User.GetUnlockableSaveDataFor(u).IsUnlocked;
        }
        return false;
    }
}

/// The game only sets an outfit for a new character if it isn't the first one.
[HarmonyPatch(typeof(Reptile.Player), "SetCharacter")]
static class OutfitOfNewCharacter
{
    static void Prefix(Reptile.Player __instance, Characters setChar, int setOutfit)
    {
        if (!__instance.isAI && __instance.character != setChar && Coop.Of(__instance) is { Index: > 0 } s) s.Outfit = setOutfit;
    }
}
