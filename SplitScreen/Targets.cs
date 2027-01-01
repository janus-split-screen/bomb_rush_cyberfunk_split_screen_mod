using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// Whom an enemy is after. The game gives every enemy "the player" once and for all, in several of its parts.
static class Targets
{
    class Mind { public Reptile.Player Target; public float Next; public readonly List<(object, FieldInfo, bool)> Fields = new(); }
    static readonly Dictionary<Component, Mind> minds = new();

    public static bool Standing(Slot s) => s.Alive && !s.P.IsDead() && !s.Painting && s.P.gameObject.activeInHierarchy && !s.Teleporting;

    public static Reptile.Player Nearest(Vector3 at)
    {
        Reptile.Player best = null; float d = float.MaxValue;
        foreach (var s in Coop.Here)
        {
            if (!Standing(s)) continue;
            float m = (s.P.tf.position - at).sqrMagnitude;
            if (m < d) { d = m; best = s.P; }
        }
        return best ?? Coop.Main.P;
    }

    static Mind Of(Component root)
    {
        if (minds.TryGetValue(root, out var m)) return m;
        m = new Mind();
        foreach (var part in root.GetComponentsInChildren<MonoBehaviour>(true))
            if (part && part is not Reptile.Player && part.GetType().Namespace?.StartsWith("Reptile") == true) Collect(m, part, 0);
        minds[root] = m;
        return m;
    }

    static void Collect(Mind m, object o, int depth)
    {
        for (var t = o.GetType(); t != null && t.Namespace?.StartsWith("Reptile") == true; t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (f.FieldType == typeof(Reptile.Player)) m.Fields.Add((o, f, false));
                else if (f.FieldType == typeof(Transform) && f.Name == "playerTf") m.Fields.Add((o, f, true));
                // Helpers that aren't components of their own.
                else if (depth < 2 && f.FieldType.IsClass && !typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType) && f.FieldType.Namespace?.StartsWith("Reptile") == true
                    && !typeof(Delegate).IsAssignableFrom(f.FieldType) && f.GetValue(o) is { } inner && m.Fields.All(x => !ReferenceEquals(x.Item1, inner)))
                    Collect(m, inner, depth + 1);
            }
    }

    public static Reptile.Player Get(Component enemy) => enemy is BasicEnemy e ? e.player : minds.TryGetValue(enemy, out var m) ? m.Target : null;

    public static void Set(Component enemy, Reptile.Player p)
    {
        if (!enemy || !p) return;
        var m = Of(enemy);
        m.Target = p;
        // Let it deal with this one before it looks for another.
        m.Next = Mathf.Max(m.Next, Time.time + 1f);
        foreach (var (o, f, tf) in m.Fields) f.SetValue(o, tf ? p.tf : p);
    }

    /// The enemies that are awake choose again now and then: whoever is nearest, but not in the middle of an attack, and not for a small difference.
    public static void Tick()
    {
        var w = WorldHandler.instance;
        for (int i = w.subscribedEnemies.Count - 1; i >= 0; i--)
        {
            var e = w.subscribedEnemies[i];
            if (!e || !e.player) continue;
            var m = Of(e);
            // Somebody riding on it is the one it throws off.
            var rider = Coop.Here.FirstOrDefault(x => x.Alive && x.P.ability is GrindAbility g && g.grindingOnEnemy && g.grindingOnEnemy.GetComponentInParent<BasicEnemy>() == e);
            if (rider != null) { if (rider.P != e.player && !(Coop.Of(e.player)?.P.ability is GrindAbility g2 && g2.grindingOnEnemy)) Set(e, rider.P); continue; }
            // Knocked over, it can be painted by whoever is in the air next to it, but it only looks at its target.
            if (e.GetComponentInChildren<EnemyHitResponse>() is { State: EnemyHitResponse.HitResponseState.KNOCKDOWN })
            {
                if (!CanFinish(e.player, e) && Coop.Here.FirstOrDefault(x => Standing(x) && CanFinish(x.P, e)) is { } f) Set(e, f.P);
                continue;
            }
            var s = Coop.Of(e.player);
            bool gone = s == null || !Standing(s);
            if (!gone && (Time.time < m.Next || w.attackingEnemies.Contains(e))) continue;
            m.Next = Time.time + UnityEngine.Random.Range(0.8f, 1.2f);
            var best = Nearest(e.transform.position);
            if (best == e.player || !best) continue;
            float now = (e.player.tf.position - e.transform.position).magnitude, then = (best.tf.position - e.transform.position).magnitude;
            if (gone || then < now * 0.7f - 1f) Set(e, best);
        }
        if (minds.Count > 60) foreach (var dead in minds.Keys.Where(k => !k).ToList()) minds.Remove(dead);
    }

    /// The game's own condition.
    static bool CanFinish(Reptile.Player p, BasicEnemy e) => p && !p.IsGrounded() && (p.tf.position - e.tf.position).sqrMagnitude < 4 * 4 && e.tf.position.y - p.tf.position.y < 2;

    public static void Drop(Reptile.Player p)
    {
        foreach (var k in minds.Keys.ToList()) if (k && Get(k) == p) Set(k, Coop.Main.P);
        foreach (var e in Resources.FindObjectsOfTypeAll<BasicEnemy>()) if (e.player == p) Set(e, Coop.Main.P);
    }

    public static void Forget() => minds.Clear();

    public static Slot Who(Collider c)
    {
        var p = c ? c.GetComponentInParent<Reptile.Player>() : null;
        return p ? Coop.Of(p) : null;
    }
}

/// An enemy only notices hits by its own target. Whoever touches it is its target while that is dealt with, and stays it if it was a hit.
[HarmonyPatch]
static class HitBySomebodyElse
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var t in typeof(BasicEnemy).Assembly.GetTypes())
        {
            if (t.Namespace != "Reptile" || typeof(Reptile.Player).IsAssignableFrom(t)) continue;
            bool enemy = typeof(BasicEnemy).IsAssignableFrom(t) || t == typeof(EnemyHitResponse) || t == typeof(EnemyExtension) || t == typeof(MissileEnemy) || t == typeof(CuffMissileEnemy) || t == typeof(Projectile);
            if (!enemy) continue;
            foreach (var n in new[] { "OnTriggerStay", "OnTriggerEnter" })
            {
                var m = t.GetMethod(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (m != null && !m.IsAbstract) yield return m;
            }
        }
    }
    static void Prefix(MonoBehaviour __instance, Collider other, out (Component, Reptile.Player) __state)
    {
        __state = default;
        if (!Coop.On || Targets.Who(other) is not { } s) return;
        Component root = __instance.GetComponentInParent<BasicEnemy>();
        if (!root) root = __instance;
        var now = Targets.Get(root);
        if (now == s.P) return;
        Targets.Set(root, s.P);
        bool aiming = other.gameObject == s.P.autoAimCheck;
        if (now && aiming) __state = (root, now);
        else if (now && __instance is EnemyHitResponse r && !r.hitToRespondTo) __state = (root, now);
    }
    static void Finalizer(MonoBehaviour __instance, (Component, Reptile.Player) __state)
    {
        if (!__state.Item1) return;
        if (__instance is EnemyHitResponse { hitToRespondTo: true }) return;
        Targets.Set(__state.Item1, __state.Item2);
    }
}

/// Finishing an enemy by painting it counts for the painter.
[HarmonyPatch(typeof(GraffitiSpot), "SetLastPlayer")]
static class FinishedBy
{
    static void Postfix(GraffitiSpot __instance, Reptile.Player player)
    {
        if (!Coop.On || Coop.Of(player) == null) return;
        if (__instance.GetComponentInParent<BasicEnemy>() is { } e && e) { Targets.Set(e, player); Rules.Struck(player); }
    }
}

/// When it is gone for good it unhooks itself from "the player": from the one it was hooked to.
[HarmonyPatch(typeof(BasicEnemy), "OnDestroy")]
static class EnemyGone
{
    static void Prefix(BasicEnemy __instance) { if (Coop.On && __instance.player && Coop.Main.P) __instance.player = Coop.Main.P; }
}

/// Missiles, mines and bullets go for the nearest one when they are fired.
[HarmonyPatch]
static class FiredAt
{
    static readonly Type[] types = { typeof(Projectile), typeof(ProximityMine), typeof(MissileEnemy), typeof(CuffMissileEnemy) };
    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var t in types)
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (m.Name is "InitPoolable" or "Init" or "Launch" or "Shoot" or "Setup") yield return m;
    }
    static void Postfix(MonoBehaviour __instance)
    {
        if (!Coop.On || !Coop.Main.P) return;
        AccessTools.Field(__instance.GetType(), "player")?.SetValue(__instance, Targets.Nearest(__instance.transform.position));
    }
}

/// Handcuffs pull their wearer towards the cop who shot them. The game takes them off "the player" when that cop is
/// dealt with; left on somebody else they keep pulling, and once the cop is gone moving fails altogether.
[HarmonyPatch]
static class NoCuffsFromNobody
{
    [HarmonyPostfix, HarmonyPatch(typeof(CuffMissileLauncher), "ClearMissiles")]
    static void Cleared(CuffMissileLauncher __instance)
    {
        if (!Coop.On) return;
        foreach (var s in Coop.Here.ToList()) s.P.RemoveAllCuffs(__instance);
    }
}

[HarmonyPatch]
static class NoCuffsToNowhere
{
    static IEnumerable<MethodBase> TargetMethods() => new[] { "GetNettoCuffPull", "TryToRemoveCuff", "RemoveCuff", "RemoveAllCuffs" }.Select(n => (MethodBase)AccessTools.Method(typeof(Reptile.Player), n));
    static void Prefix(Reptile.Player __instance)
    {
        var p = __instance;
        if (p.isAI || p.attachedCuffs == null) return;
        for (int i = 0; i < p.attachedCuffs.Length; i++)
        {
            var c = p.attachedCuffs[i];
            if (c is null) continue;
            var cop = c && c.owner ? c.owner.GetComponentInParent<BasicEnemy>() : null;
            if (cop && !cop.IsDead()) continue;
            p.attachedCuffs[i] = null;
            if (p.cuffs[i]) p.cuffs[i].SetState(PlayerCuff.CuffState.Hidden);
            if (!c) continue;
            c.transform.GetChild(0).gameObject.SetActive(true);
            c.Delete();
        }
    }
}

/// More players, more attackers at once. Enemies keep the health the game gives them: some bosses count on it, with one
/// place to paint or to flee to for every hit, and could not be beaten with more.
[HarmonyPatch(typeof(WantedManager), "GetMaxAttacksForWantedLevel")]
static class MoreAttackers
{
    static void Postfix(ref int __result) { if (Coop.On && __result > 0 && Settings.MoreAttackers.Value) __result += Coop.Count - 1; }
}
