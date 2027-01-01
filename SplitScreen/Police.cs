using System.Linq;
using BepInEx.Configuration;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// Police on or off, as chosen in the menus: one choice for the story, one for the sessions without a save.
static class Police
{
    public static ConfigEntry<bool> Setting => Party.On ? Settings.SessionPolice : Settings.StoryPolice;
    public static bool On => Setting.Value;

    public static void Tick()
    {
        if (!Coop.InStage) return;
        // A session's own save slot knows no borough with police, so it has to be told. The story decides that itself.
        if (Party.On && Core.Instance.SaveManager.CurrentSaveSlot?.GetCurrentStageProgress() is { } here) here.policeAllowed = On;
        var w = WantedManager.instance;
        if (On || !w || !w.Wanted || !Coop.Main.P) return;
        w.StopPlayerWantedStatus(showMessage: false);
        foreach (var s in Coop.Here.ToList())
        {
            int prev = Coop.Enter(s.Index);
            try { s.P.RemoveAllCuffs(); } finally { Coop.Exit(prev); }
        }
    }
}
