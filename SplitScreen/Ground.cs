using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// A part of the borough where one can get about by walking, jumping and dropping, from a place where the game itself puts players.
class Area
{
    public Vector3 From; public Quaternion Facing;
    public readonly Dictionary<(int, int, int), Vector3> Reached = new();
    public readonly List<Vector3> Open = new();             // with room on all sides
    public readonly List<GraffitiSpot> Spots = new();       // can be painted from here, the nearest first
    public float Step = 2.5f;
    /// A custom map, all of it in one: places are chosen from all over, by these squares of it.
    public List<List<Vector3>> Squares;
    public float Size;

    public (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x / Step), Mathf.RoundToInt(p.y / 2), Mathf.RoundToInt(p.z / Step));

    public bool CanPaint(GraffitiSpot g)
    {
        var at = g.GetGraffitiSpotPlayerPos();
        foreach (var p in Reached.Values)
            if (p.y > at.y - 4 && p.y < at.y + 1.5f && (p.x - at.x) * (p.x - at.x) + (p.z - at.z) * (p.z - at.z) < 3.2f * 3.2f) return true;
        return false;
    }
}

/// Surveys the borough while everybody is in the lobby: beacons, the crown and the graffiti have to be where people can get to.
static class Ground
{
    const float Range = 110, Jump = 3.6f;
    public const int Mask = 1041, Water = 4;
    public static readonly List<Area> Areas = new();
    /// Every graffiti spot that the game lights up.
    public static readonly List<GraffitiSpot> Spots = new();
    /// Where the match is.
    public static Area Here;
    static readonly List<Vector3> recent = new();
    static Coroutine survey;
    static bool looking;
    public static bool Done { get; private set; }
    /// Everything is switched on, also what is far from everybody.
    public static bool Everything => looking || Versus.Now == Versus.State.Countdown;

    public static void Forget()
    {
        if (survey != null) Plugin.Instance.StopCoroutine(survey);
        survey = null; looking = Done = false; Here = null;
        Areas.Clear(); Spots.Clear(); recent.Clear(); rails.Clear();
    }

    public static void Survey() { if (survey == null && !Done) survey = Plugin.Instance.StartCoroutine(Look()); }

    static bool Cast(Vector3 from, Vector3 dir, out RaycastHit hit, float far) => Physics.Raycast(from, dir, out hit, far, Mask, QueryTriggerInteraction.Ignore);
    static bool Blocked(Vector3 from, Vector3 dir, float far) => Physics.Raycast(from, dir, far, Mask, QueryTriggerInteraction.Ignore);

    static readonly Collider[] near = new Collider[16];
    /// Exits, doors and places where one falls off the map.
    static bool Trap(Vector3 p)
    {
        int n = Physics.OverlapSphereNonAlloc(p + Vector3.up, 0.6f, near, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++) if (near[i].isTrigger && near[i].GetComponentInParent<Reptile.Teleport>()) return true;
        return false;
    }

    static readonly System.Diagnostics.Stopwatch watch = new();
    static readonly Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

    /// Spread over many frames.
    static IEnumerator Look()
    {
        looking = true;
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var p1 = Coop.Main.P.tf;
        var starts = new List<(Vector3, Quaternion)> { (p1.position, p1.rotation) };
        starts.AddRange(WorldHandler.instance.SceneObjectsRegister.playerSpawners.Where(s => s && s.gameObject.activeInHierarchy).Select(s => (s.transform.position, s.transform.rotation)));
        Spots.Clear();
        Spots.AddRange(WorldHandler.instance.SceneObjectsRegister.grafSpots
            .Where(g => g && g is not GraffitiSpotFinisher && g.isOpen && g.gameObject.activeInHierarchy && g.attachedTo == GraffitiSpot.AttachType.DEFAULT && g.notAllowedToPaint != PlayerType.HUMAN));
        var spots = Spots.Where(g => !g.GetComponentInParent<MoveAlongPoints>()).ToList();
        watch.Restart();
        if (Mods.IsMap(Core.Instance.BaseModule.CurrentStage))
        {
            var all = AllOver(starts, spots);
            while (all.MoveNext()) yield return all.Current;
            starts.Clear();
        }
        foreach (var (from, facing) in starts)
        {
            if (!Cast(from + Vector3.up, Vector3.down, out var floor, 10) || Areas.Any(a => a.Reached.ContainsKey(a.Key(floor.point)) && (a.From - from).sqrMagnitude < 50 * 50)) continue;
            var area = new Area { From = floor.point, Facing = Quaternion.Euler(0, facing.eulerAngles.y, 0) };
            var steps = Fill(area, new[] { area.From }, Range, 8000);
            while (steps.MoveNext()) if (watch.ElapsedMilliseconds > 8) { yield return null; watch.Restart(); }
            if (area.Open.Count < 60) continue;
            area.Spots.AddRange(spots.Where(area.CanPaint).OrderBy(g => (g.transform.position - area.From).sqrMagnitude));
            Areas.Add(area);
            yield return null;
            watch.Restart();
        }
        Done = true; looking = false;
        Plugin.Log.LogInfo($"Borough surveyed: {spots.Count} graffiti spots; areas " + string.Join(", ", Areas.Select(a => a.Open.Count + "/" + a.Spots.Count)));
    }

    /// Custom maps are far larger than a borough, have few start points and are often joined by rails only. So the whole
    /// map is one area, searched from every start point and graffiti spot at once, and along the rails from wherever one can get on.
    static IEnumerator AllOver(List<(Vector3, Quaternion)> starts, List<GraffitiSpot> spots)
    {
        var seeds = new List<Vector3>();
        foreach (var at in starts.Select(s => s.Item1).Concat(spots.Select(g => g.GetGraffitiSpotPlayerPos())))
            if (Cast(at + Vector3.up, Vector3.down, out var floor, 10)) seeds.Add(floor.point);
        if (seeds.Count == 0) yield break;
        var area = new Area { From = seeds[0], Facing = Quaternion.Euler(0, starts[0].Item2.eulerAngles.y, 0), Step = 4 };
        foreach (var line in Object.FindObjectsOfType<GrindLine>())
            foreach (var n in line.nodes)
                if (n)
                {
                    var key = Cell(n.position);
                    if (!rails.TryGetValue(key, out var there)) rails[key] = there = new();
                    there.Add((n, line));
                }
        var steps = Fill(area, seeds, float.MaxValue, 30000);
        while (steps.MoveNext()) if (watch.ElapsedMilliseconds > 8) { yield return null; watch.Restart(); }
        rails.Clear();
        if (area.Open.Count == 0) yield break;
        area.Spots.AddRange(spots);
        area.Squares = area.Open.GroupBy(p => (Mathf.FloorToInt(p.x / 40), Mathf.FloorToInt(p.z / 40))).Select(g => g.ToList()).ToList();
        var box = new Bounds(area.Open[0], Vector3.zero);
        foreach (var p in area.Open) box.Encapsulate(p);
        area.Size = Mathf.Max(box.size.x, box.size.z);
        Areas.Add(area);
    }

    static readonly Dictionary<(int, int), List<(GrindNode, GrindLine)>> rails = new();
    static (int, int) Cell(Vector3 p) => (Mathf.FloorToInt(p.x / 6), Mathf.FloorToInt(p.z / 6));

    /// Whoever gets on a rail here can get off anywhere along it, and along the rails it leads to.
    static void Ride(Vector3 p, HashSet<GrindLine> ridden, System.Action<Vector3> land)
    {
        var (x, z) = Cell(p);
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                if (!rails.TryGetValue((x + i, z + j), out var there)) continue;
                foreach (var (node, line) in there)
                {
                    var d = node.position - p;
                    if (ridden.Contains(line) || d.y < -1.5f || d.y > Jump + 0.5f || d.x * d.x + d.z * d.z > 4 * 4) continue;
                    var next = new Stack<GrindLine>();
                    next.Push(line);
                    ridden.Add(line);
                    while (next.Count > 0)
                    {
                        var l = next.Pop();
                        if (!l.n0 || !l.n1) continue;
                        Vector3 from = l.n0.position, to = l.n1.position;
                        for (int k = 0, n = Mathf.CeilToInt((to - from).magnitude / 6); k <= n; k++)
                            if (Cast(Vector3.Lerp(from, to, k / Mathf.Max(1f, n)) + Vector3.up * 0.5f, Vector3.down, out var hit, 14) && Footing(hit)) land(hit.point);
                        foreach (var end in l.nodes)
                            foreach (var other in end.grindLines)
                                if (other && ridden.Add(other)) next.Push(other);
                    }
                }
            }
    }

    static bool Footing(RaycastHit hit) => hit.normal.y >= 0.75f && hit.collider.gameObject.layer != Water && !Blocked(hit.point + Vector3.up * 0.1f, Vector3.up, 1.8f);

    static IEnumerator Fill(Area a, IEnumerable<Vector3> seeds, float range, int most)
    {
        var queue = new Queue<Vector3>();
        var ridden = new HashSet<GrindLine>();
        void Add(Vector3 p)
        {
            var key = a.Key(p);
            if (a.Reached.ContainsKey(key) || (p - a.From).sqrMagnitude > range * range || Trap(p)) return;
            a.Reached[key] = p;
            queue.Enqueue(p);
        }
        foreach (var s in seeds) Add(s);
        while (queue.Count > 0 && a.Reached.Count < most)
        {
            var p = queue.Dequeue();
            int sides = 0;
            bool up = !Blocked(p + Vector3.up * 0.5f, Vector3.up, Jump);
            foreach (var d in dirs)
                for (int k = 0; k < (up ? 2 : 1); k++)
                {
                    float h = k == 0 ? 1 : Jump;
                    var at = p + Vector3.up * h;
                    if (Blocked(at, d, a.Step + 0.3f) || !Cast(at + d * a.Step, Vector3.down, out var hit, h + 14)) continue;
                    if (!Footing(hit)) continue;
                    if (k == 0 && Mathf.Abs(hit.point.y - p.y) < 1.2f) sides++;
                    Add(hit.point);
                }
            if (sides == 4 && up) a.Open.Add(p);
            if (rails.Count > 0) Ride(p, ridden, Add);
            yield return null;
        }
    }

    /// Where this match is: one of the good areas, a different one each time.
    public static void Choose(bool paint)
    {
        recent.Clear();
        if (Areas.Count == 0) { Here = null; return; }
        float Worth(Area a) => paint ? Mathf.Min(14, a.Spots.Count) : Mathf.Min(900, a.Open.Count);
        float best = Areas.Max(Worth);
        var good = Areas.Where(a => Worth(a) >= best * 0.8f).ToList();
        if (good.Count > 1) good.Remove(Here);
        Here = good[Random.Range(0, good.Count)];
    }

    /// Somewhere about equally far from everybody who plays, and not where it was before.
    /// On a custom map: from all over it, any part as likely as any other, however much floor it has.
    public static Vector3 Pick(List<Vector3> players, float min = 22, float max = 0)
    {
        var squares = Here?.Squares;
        float far = max > 0 ? max : squares == null ? 85 : Mathf.Clamp(Here.Size * 0.55f, 85, 400);
        float apart = squares == null ? 25 : Mathf.Clamp(Here.Size * 0.25f, 25, 150);
        int remembered = squares == null ? 4 : 8;
        Vector3 best = players.Count > 0 ? players[0] : Vector3.zero;
        float least = float.MaxValue;
        if (players.Count > 0 && Here != null)
            for (int i = 0; i < 150; i++)
            {
                var from = squares == null ? Here.Open : squares[Random.Range(0, squares.Count)];
                var p = from[Random.Range(0, from.Count)];
                float a = players.Min(x => (x - p).magnitude), b = players.Max(x => (x - p).magnitude);
                // Over a whole map, being fair matters less than getting about.
                float bad = (b - a) * (squares == null ? 1 : 0.3f) + Mathf.Max(0, min - a) * 4 + Mathf.Max(0, b - far) * (squares == null ? 2 : 0.5f) + Random.Range(0f, squares == null ? 8f : 30f);
                foreach (var r in recent) bad += Mathf.Max(0, apart - (r - p).magnitude);
                if (bad < least) { least = bad; best = p; }
            }
        recent.Add(best);
        if (recent.Count > remembered) recent.RemoveAt(0);
        return best;
    }
}

/// The game switches off the parts of a borough that player 1's camera is far from. The others are somewhere too.
[HarmonyLib.HarmonyPatch(typeof(StageChunk), "UpdateChunk")]
static class PartsWithSomebodyInThem
{
    static void Prefix(StageChunk __instance)
    {
        if (!Ground.Everything && !Coop.On) return;
        if (!Ground.Everything && !SomebodyIn(__instance)) return;
        __instance.timer = 1;
        if (!__instance.isActive) __instance.ActivateChunk(true);
    }

    static bool SomebodyIn(StageChunk c)
    {
        foreach (var s in Coop.Slots)
        {
            if (s.Index == 0 || !s.Alive || !s.Cam) continue;
            var p = s.Cam.transform.position;
            foreach (var box in c.colliders) if (StageChunk.PointInOBB(p, box)) return true;
        }
        return false;
    }
}
