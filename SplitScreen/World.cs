using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// Parts of the world that look at "the player" or at "the camera": passers-by, traffic, police, explosions.
[HarmonyPatch]
static class NearestPlayersTurn
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(StreetLifeCluster), "UpdateStreetLife");
        yield return AccessTools.Method(typeof(StreetLifeCluster), "UpdateMovers");
        yield return AccessTools.Method(typeof(StreetLifeCluster), "SetClusterActive");
        yield return AccessTools.Method(typeof(StreetLifeCluster), "ResetStreetlifeIfActive");
        yield return AccessTools.Method(typeof(SoloMoveAlongUpdater), "UpdateSoloMover");
        yield return AccessTools.Method(typeof(PoliceTubeSpawner), "SetState");
    }
    static void Prefix(MonoBehaviour __instance, out int __state)
    {
        __state = Coop.None;
        if (!Coop.On) return;
        Vector3 at = __instance is StreetLifeCluster c ? c.clusterPosition : __instance.transform.position;
        Slot best = null; float d = float.MaxValue;
        foreach (var s in Coop.Slots)
        {
            if (!s.Alive) continue;
            float m = (s.P.tf.position - at).sqrMagnitude;
            if (m < d) { d = m; best = s; }
        }
        if (best != null) __state = Coop.Enter(best.Index);
    }
    static void Finalizer(int __state) => Coop.Exit(__state);
}

/// Traffic stops for everybody, not only for player 1.
[HarmonyPatch(typeof(MoveAlongHandler), "UpdateMoveAlongHandler")]
static class TrafficTurn
{
    static void Prefix(MoveAlongHandler __instance)
    {
        if (!Coop.On || !__instance.currentPlayer) return;
        // Who the cars look out for takes turns, frame by frame; they stop for a whole second each time.
        var here = Coop.Here.ToList();
        if (here.Count > 0) __instance.currentPlayer = here[Time.frameCount % here.Count].P;
    }
}

[HarmonyPatch(typeof(WorldHandler), "IsReallyInScreen")]
static class InAnyScreen
{
    static void Postfix(Vector3 pos, ref bool __result)
    {
        if (__result || !Coop.On) return;
        foreach (var s in Coop.Others)
        {
            if (!s.Cam) continue;
            Vector3 v = s.Cam.cam.WorldToViewportPoint(pos);
            if (v.z > 0 && v.x > 0 && v.y > 0 && v.x <= 1 && v.y <= 1) { __result = true; return; }
        }
    }
}

[HarmonyPatch(typeof(WorldHandler), "IsKindaInScreen")]
static class KindaInAnyScreen
{
    static void Postfix(Vector3 pos, ref bool __result)
    {
        if (__result || !Coop.On) return;
        foreach (var s in Coop.Others)
            if (s.Cam && Vector3.Dot(pos - s.Cam.transform.position, s.Cam.transform.forward) > 0.35f) { __result = true; return; }
    }
}

/// The crowd is culled against one camera. With several it is drawn all the time.
[HarmonyPatch(typeof(AnimationInstancingManager), "CullingStateChanged")]
static class CrowdInEveryView
{
    static bool Prefix(AnimationInstancingManager __instance, CullingGroupEvent cullingEvent)
    {
        if (!Coop.On || !cullingEvent.hasBecomeInvisible) return true;
        __instance.animationInstances[cullingEvent.index].visible = true;
        return false;
    }
}

[HarmonyPatch(typeof(AnimationInstancingManager), "Update")]
static class CrowdStartsVisible
{
    static bool done;
    static void Prefix(AnimationInstancingManager __instance)
    {
        if (!Coop.On) { done = false; return; }
        if (done || __instance.animationInstances == null) return;
        done = true;
        for (int i = 0; i < __instance.instancesCount; i++) if (__instance.animationInstances[i]) __instance.animationInstances[i].visible = true;
    }
}

/// Explosions shake every view that is near, and hurt everybody who is near.
[HarmonyPatch(typeof(Explosive), "Explode")]
static class ExplodeForAll
{
    static void Postfix(Explosive __instance)
    {
        if (!Coop.On) return;
        foreach (var s in Coop.Others.ToList())
        {
            Vector3 d = s.P.tf.position - __instance.tf.position;
            if (d.sqrMagnitude < __instance.radius * __instance.radius) s.P.GetHit(__instance.playerDamage, d.normalized, KnockbackAbility.KnockbackType.BIG);
        }
    }
}

[HarmonyPatch(typeof(GameplayCamera), "StartScreenShake", typeof(ScreenShakeType), typeof(float), typeof(bool))]
static class ShakeEveryView
{
    static bool busy;
    static bool Prefix(ScreenShakeType size, float duration, bool continuous)
    {
        if (!Coop.On || busy || Coop.Ctx >= 0) return true;
        busy = true;
        try
        {
            foreach (var s in Coop.Here)
            {
                int prev = Coop.Enter(s.Index);
                try { GameplayCamera.StartScreenShake(size, duration, continuous); } finally { Coop.Exit(prev); }
            }
        }
        finally { busy = false; }
        return false;
    }
}

// ---- wanted level: one for everybody ----

/// Police turn up around each player in turn.
[HarmonyPatch(typeof(WantedManager), "ManageHeat")]
static class PoliceForAll
{
    static bool Prefix(WantedManager __instance)
    {
        if (!Coop.On) return true;
        // Between two boroughs there is nobody to look for.
        if (!Coop.Main.P) return false;
        var up = Coop.Here.Where(Targets.Standing).ToList();
        __instance.player = up.Count > 0 ? up[Time.frameCount / 10 % up.Count].P : Coop.Main.P;
        return true;
    }
    static void Finalizer(WantedManager __instance) { if (Coop.On && Coop.Main.P) __instance.player = Coop.Main.P; }
}

[HarmonyPatch(typeof(WantedManager), "CanLosePolice")]
static class EverybodyMustLoseThem
{
    static void Postfix(ref bool __result)
    {
        if (!__result || !Coop.On) return;
        foreach (var e in WorldHandler.instance.subscribedEnemies)
            foreach (var s in Coop.Others)
                if (e && (e.tf.position - s.P.tf.position).sqrMagnitude < 60 * 60) { __result = false; return; }
    }
}

[HarmonyPatch]
static class WantedInEveryView
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "ShowWantedUI", "ChangeWantedStars", "APBTimeOut" }.Select(n => (MethodBase)AccessTools.Method(typeof(Reptile.Player), n));
    static bool busy;

    /// Somebody who joins in the middle of a chase sees the stars too.
    public static void Catch(Reptile.Player p, Reptile.Player p1)
    {
        if (!p.ui || !p1.ui || !p1.showAPB) return;
        busy = true;
        try { p.ShowWantedUI(true); p.ChangeWantedStars(new[] { p1.ui.wanted1, p1.ui.wanted2, p1.ui.wanted3, p1.ui.wanted4, p1.ui.wanted5, p1.ui.wanted6 }.Count(x => x.gameObject.activeSelf)); }
        finally { busy = false; }
    }

    static void Postfix(Reptile.Player __instance, MethodBase __originalMethod, object[] __args)
    {
        if (!Coop.On || busy || __instance.isAI) return;
        busy = true;
        try
        {
            foreach (var s in Coop.Here) if (s.P != __instance && s.P.ui) __originalMethod.Invoke(s.P, __args);
        }
        finally { busy = false; }
    }
}

// ---- one map, several phones ----

static class Maps
{
    static readonly RenderTexture[] textures = new RenderTexture[4];

    /// The map has one camera. It takes a picture for every open phone in turn.
    public static void Tick()
    {
        var m = Mapcontroller.Instance;
        if (!m || !m.m_Camera || !m.defaultRenderTexture || m.m_MapPins == null || Core.Instance.BaseModule.IsInGamePaused) return;
        foreach (var s in Coop.Here)
        {
            if (!s.P.phone || !s.P.phone.IsUsingMinimap) continue;
            var t = textures[s.Index];
            if (s.Index > 0 && !t)
            {
                t = textures[s.Index] = new RenderTexture(m.defaultRenderTexture) { name = "SplitScreenMap" + (s.Index + 1) };
                foreach (var img in s.P.phone.GetComponentsInChildren<UnityEngine.UI.RawImage>(true)) if (img.texture == m.defaultRenderTexture) img.texture = t;
            }
            if (s.Index > 0)
                foreach (var img in s.P.phone.GetComponentsInChildren<UnityEngine.UI.RawImage>(true)) if (img.texture == m.defaultRenderTexture) img.texture = t;
            m.m_Player = s.P;
            m.UpdatePlayer(s.P.tf.position, s.P.tf.eulerAngles.y);
            m.UpdateCamera();
            m.m_Camera.targetTexture = s.Index > 0 ? t : m.defaultRenderTexture;
            m.m_Camera.Render();
        }
        m.m_Player = Coop.Main.P;
        m.m_Camera.targetTexture = m.defaultRenderTexture;
        m.m_Camera.enabled = false;
    }

    public static void Alone()
    {
        var m = Mapcontroller.Instance;
        if (m && m.m_Camera && Coop.Main.P && Coop.Main.P.phone) m.m_Camera.enabled = Coop.Main.P.phone.IsUsingMinimap;
    }
}
