using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace SplitScreen;

[BepInPlugin("amonkeyboss.brc.splitscreen", "Split Screen", Version)]
// Loaded after them, so that there is something to hook into. Neither is needed.
[BepInDependency(Mods.MapStation, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(Mods.CrewBoom, BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BaseUnityPlugin
{
    public const string Version = "0.18.0";
    internal static ManualLogSource Log;
    internal static Plugin Instance;

    void Awake()
    {
        Log = Logger; Instance = this;
        Settings.Load(Config);
        Guard(Launch.Read);
        Markers.Install();
        Reptile.StageManager.OnStageInitialized += () => Guard(Doors.Open);
        var harmony = new Harmony("amonkeyboss.brc.splitscreen");
        // One by one, so that one hook that does not fit this version of the game doesn't take the others along.
        foreach (var type in typeof(Plugin).Assembly.GetTypes())
        {
            if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
            try { harmony.CreateClassProcessor(type).Patch(); }
            catch (Exception e) { Log.LogError("Hook " + type.Name + " failed: " + e); }
        }
        Log.LogInfo("Split Screen " + Version + " loaded");
    }

    void Update() { Guard(Coop.Tick); Guard(DebugMenu.Tick); }
    void OnGUI() => Guard(DebugMenu.Draw);
    void LateUpdate() { Guard(Views.Tick); Guard(Detail.Tick); Guard(Hud.Tick); Guard(Versus.LateTick); }

    static string lastError;
    /// The game quits on any exception in its own update, so nothing of the mod may throw into it.
    internal static void Guard(Action a)
    {
        try { a(); }
        catch (Exception e)
        {
            string s = e.ToString();
            if (s != lastError) Log.LogError(lastError = s);
        }
    }
}
