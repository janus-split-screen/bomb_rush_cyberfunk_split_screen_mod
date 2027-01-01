using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Reptile;

namespace SplitScreen;

/// Other people's mods that bring maps (MapStation) and characters (CrewBoom). Both are looked for while the game runs:
/// neither is needed, and without them everything is as before.
static class Mods
{
    public const string MapStation = "MapStation.Plugin", CrewBoom = "CrewBoom";

    static Type Find(string name) => AccessTools.TypeByName(name);
    static readonly Lazy<Type> maps = new(() => Find("MapStation.Plugin.MapDatabase"));
    static readonly Lazy<Type> characters = new(() => Find("CrewBoom.CharacterDatabase"));
    static readonly Lazy<Type> saves = new(() => Find("CrewBoom.CharacterSaveSlots"));

    // ---- maps ----

    /// The custom maps that are installed, by name.
    public static List<(Stage Stage, string Name)> Maps()
    {
        var all = new List<(Stage, string)>();
        var db = maps.Value == null ? null : Traverse.Create(maps.Value).Field("Instance").GetValue();
        if (db == null || Traverse.Create(db).Field("maps").GetValue() is not IDictionary found) return all;
        foreach (DictionaryEntry e in found)
        {
            var map = Traverse.Create(e.Value);
            string name = map.Field("Properties").Field("displayName").GetValue<string>();
            all.Add(((Stage)e.Key, string.IsNullOrEmpty(name) ? map.Field("internalName").GetValue<string>() : name));
        }
        return all.OrderBy(m => m.Item2, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// MapStation numbers its maps from here on.
    public static bool IsMap(Stage s) => (int)s >= 15;

    // ---- characters ----

    static int Added => characters.Value == null ? 0 : Traverse.Create(characters.Value).Property("NewCharacterCount").GetValue<int>();

    /// A character that came with a mod, on top of the game's own. CrewBoom numbers them after the last of those.
    public static bool Custom(Characters c) => c > Characters.MAX && (int)c <= (int)Characters.MAX + Added;

    /// Everybody who can be chosen, the game's own first.
    public static List<Characters> Everybody() => Enumerable.Range(0, (int)Characters.MAX).Concat(Enumerable.Range((int)Characters.MAX + 1, Added)).Select(i => (Characters)i).ToList();

    public static bool Real(Characters c) => c >= 0 && c < Characters.MAX || Custom(c);

    /// The game's own look-up fails for a character that came with a mod; its name is in the mod.
    public static string NameOf(Characters c)
    {
        if (!Custom(c)) return Core.Instance.Localizer.GetCharacterName(c);
        object[] args = { c, null };
        return AccessTools.Method(characters.Value, "GetCharacter", new[] { typeof(Characters), AccessTools.TypeByName("CrewBoom.Data.CustomCharacter").MakeByRefType() }).Invoke(null, args) is true
            ? Traverse.Create(args[1]).Property("Definition").Field("CharacterName").GetValue<string>() ?? Traverse.Create(args[1]).Property("Definition").Property("CharacterName").GetValue<string>() ?? "?" : "?";
    }

    /// A custom character's number depends on what else is installed; its id stays.
    public static string IdOf(Characters c)
    {
        if (!Custom(c)) return c.ToString();
        object[] args = { c, Guid.Empty };
        return AccessTools.Method(characters.Value, "GetFirstOrConfigCharacterId").Invoke(null, args) is true ? args[1].ToString() : c.ToString();
    }

    public static bool Parse(string id, out Characters c)
    {
        if (Guid.TryParse(id, out var guid))
        {
            c = Characters.NONE;
            if (characters.Value == null) return false;
            object[] args = { guid, Characters.NONE };
            bool found = AccessTools.Method(characters.Value, "GetCharacterValueFromGuid").Invoke(null, args) is true;
            c = (Characters)args[1];
            return found && Real(c);
        }
        return Enum.TryParse(id, out c) && c >= 0 && c < Characters.MAX;
    }

    /// CrewBoom reads its characters' outfits and styles when a save is picked. A versus match from the main menu picks none,
    /// and without them the game has nothing to read for such a character.
    public static void ReadCharacterSaves(int slot)
    {
        if (saves.Value == null || Traverse.Create(saves.Value).Property("CurrentSaveSlotId").GetValue<int>() != -1) return;
        var load = AccessTools.Method(saves.Value, "LoadSlot");
        // The first time it may only make its folder.
        load.Invoke(null, new object[] { Math.Max(0, slot) });
        load.Invoke(null, new object[] { Math.Max(0, slot) });
    }
}

/// CrewBoom keeps saves of its own: nothing of a versus session goes into them, and nothing that players 2 to 4 choose.
[HarmonyPatch]
static class NoCharacterSaves
{
    static bool Prepare() => AccessTools.TypeByName("CrewBoom.CharacterSaveSlots") != null;
    static IEnumerable<MethodBase> TargetMethods() => new[] { "SaveSlot", "SaveCharacterData" }.Select(n => (MethodBase)AccessTools.Method("CrewBoom.CharacterSaveSlots:" + n));
    static bool Prefix() => !Party.On && Coop.Ctx <= 0;
}

/// Its own note of which character was chosen last: player 1's only, and not one from a versus session.
[HarmonyPatch]
static class OwnCustomCharacterOnly
{
    static bool Prepare() => AccessTools.TypeByName("CrewBoom.Patches.PlayerSaveCharacterPatch") != null;
    static MethodBase TargetMethod() => AccessTools.Method("CrewBoom.Patches.PlayerSaveCharacterPatch:Prefix");
    static bool Prefix(Reptile.Player __0, ref bool __result)
    {
        if (!Party.On && Coop.Ctx <= 0 && Coop.Of(__0) is not { Index: > 0 }) return true;
        __result = true;
        return false;
    }
}
