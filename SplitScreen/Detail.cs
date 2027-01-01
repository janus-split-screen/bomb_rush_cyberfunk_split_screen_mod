using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// Every view is drawn like a whole screen, and the time for that is what the players feel between a button and the picture.
/// A small view can't show the finest detail anyway, so it is left out while the screen is divided.
static class Detail
{
    static bool on;
    static float lod, distance, lodNow, distanceNow;
    static int cascades;

    public static void Tick()
    {
        // In the pause menu the player's own settings are back: the options there read them, and could save ours otherwise.
        bool want = Coop.On && Coop.InStage && !Views.WholeScreen && Settings.Lighter.Value;
        if (!want) { Restore(); return; }
        if (!on)
        {
            on = true;
            lod = QualitySettings.lodBias; distance = QualitySettings.shadowDistance; cascades = QualitySettings.shadowCascades;
        }
        // Half as high: things are as small at half the distance, and can be as simple.
        float high = 0;
        foreach (var s in Coop.Slots) if (s.Alive) high = Mathf.Max(high, Views.RectOf(s).height);
        float l = lod * high, d = Mathf.Min(distance, Mathf.Max(30, distance * 0.7f));
        if (l == lodNow && d == distanceNow) return;
        Set(lodNow = l, distanceNow = d, Mathf.Min(cascades, 2));
    }

    public static void Restore()
    {
        if (!on) return;
        on = false; lodNow = distanceNow = 0;
        Set(lod, distance, cascades);
    }

    static void Set(float l, float d, int c)
    {
        QualitySettings.lodBias = l; QualitySettings.shadowDistance = d; QualitySettings.shadowCascades = c;
        // The game's shaders fade shadows out before they end; it tells them where only when the light changes.
        Shader.SetGlobalFloat("shadowFadeDistance", d - 5);
    }
}

/// The phone's cameras start when a phone is taken out for the first time.
[HarmonyPatch(typeof(PlayerPhoneCameras), "Awake")]
static class PhoneTakenOut { static void Postfix() => Coop.NewPhone = true; }
