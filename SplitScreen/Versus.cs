using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace SplitScreen;

public enum Game { ScoreBattle, BestCombo, FirstThere, GraffitiWar, Crown, BeatThat }
public enum Length { Short, Normal, Long }
public enum Word { Cyber, Brc }

/// A match between the players, in a versus session (Party). What all modes have in common; the modes themselves are at the end.
static class Versus
{
    public enum State { Off, Lobby, Free, Countdown, Playing, Overtime, Over }
    public static State Now;
    public static Game Game => Settings.Game.Value;

    public class Entry
    {
        public Slot S;
        public bool Out;
        public float Banked, Best, Clock, Lost;
        public bool Closed;             // the last combo is in
        public int Points, Letters;
        public int Gone;                // in which order they dropped out, 0: still in
        public int Place;
        public bool In => !Out;
        public float Running => S.P && !Closed && S.P.IsComboing() ? S.P.baseScore * S.P.scoreMultiplier : 0;
    }

    public static readonly List<Entry> All = new();
    public static IEnumerable<Entry> Playing => All.Where(e => e.In);
    public static readonly int[] Wins = new int[4];
    /// Placings of the last match, for the lobby.
    public static List<string> Results = new();
    public static float Left;           // seconds on the clock
    static float timer;                 // of the state
    static int gone;

    static Mode mode;
    static readonly string[] names = { "SCORE BATTLE", "BEST COMBO", "FIRST THERE", "GRAFFITI WAR", "CROWN", "BEAT THAT" };
    public static string NameOf(Game g) => names[(int)g];
    public static string Letters => Settings.Word.Value == Word.Brc ? "BRC" : "CYBER";
    public static float Scale => Settings.Length.Value switch { Length.Short => 0.5f, Length.Long => 2f, _ => 1f };

    public static string RulesOf(Game g) => g switch
    {
        Game.ScoreBattle => $"Most points in {Clock(120 * Scale)}. A combo that is running at the end still counts. Every corner counts once.",
        Game.BestCombo => $"The best single combo in {Clock(120 * Scale)}. A combo that is running at the end still counts.",
        Game.FirstThere => $"Be the first to touch the beacon. Then the next one appears. First to {Goal} wins.",
        Game.GraffitiWar => $"Paint the lit spots in the whole borough, also over the others. Who has most after {Clock(180 * Scale)} wins. Big ones count up to 4.",
        Game.Crown => $"Have the crown for {Mathf.RoundToInt(60 * Scale)} seconds in all. To steal it, do a combo of {CrownMode.Tricks} tricks or more and run into the holder: that knocks them down. The holder can't boost; the others get more of it.",
        _ => $"One good combo in 20 seconds. The lowest gets a letter. {string.Join("-", Letters.ToCharArray())} and you are out.",
    };
    /// One line for the countdown.
    static string Aim => Game switch
    {
        Game.ScoreBattle => "MOST POINTS WINS", Game.BestCombo => "THE BEST SINGLE COMBO WINS", Game.FirstThere => $"FIRST TO {Goal} BEACONS WINS",
        Game.GraffitiWar => "PAINT THE MOST SPOTS", Game.Crown => $"HOLD THE CROWN FOR {Mathf.RoundToInt(60 * Scale)} SECONDS", _ => "THE LOWEST COMBO GETS A LETTER",
    };
    public static int Goal => Settings.Length.Value switch { Length.Short => 3, Length.Long => 9, _ => 5 };
    public static string Clock(float s) { int t = Mathf.Max(0, Mathf.CeilToInt(s)); return t / 60 + ":" + (t % 60).ToString("00"); }
    public static string Number(float n) => Mathf.RoundToInt(n).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);

    public static bool Running => Now is State.Countdown or State.Playing or State.Overtime or State.Over;
    public static bool Live => Now is State.Playing or State.Overtime;
    public static bool Is<T>() where T : Mode => Live && mode is T;
    /// Nobody can move while it counts down.
    public static bool Blocks => Now == State.Countdown;
    public static Entry Of(Reptile.Player p) => Coop.Of(p) is { } s ? All.FirstOrDefault(e => e.S == s) : null;
    public static bool Enough => Coop.Count >= 2;

    /// Another stage, or the session is over.
    public static void Forget()
    {
        mode?.End(); mode = null;
        Now = State.Off; All.Clear(); Results.Clear();
        Ground.Forget(); VersusHud.Forget(); Markers.Points.Clear();
        Lobby.Close();
        if (!Party.On) Array.Clear(Wins, 0, 4);
    }

    public static void ToLobby() { if (!Party.On || Running) return; Now = State.Lobby; Ground.Survey(); Lobby.Show(); }
    public static void ToFree() { if (Party.On && !Running) { Now = State.Free; Lobby.Close(); } }

    public static void Begin()
    {
        if (Running || !Enough) return;
        Lobby.Close();
        All.Clear(); Results.Clear();
        gone = 0;
        foreach (var s in Coop.Here) All.Add(new Entry { S = s });
        foreach (var e in All)
        {
            if (e.S.Painting && e.S.Graffiti) { int prev = Coop.Enter(e.S.Index); try { e.S.Graffiti.CancelGame(); } finally { Coop.Exit(prev); } }
        }
        Ground.Survey();
        mode = Game switch { Game.ScoreBattle => new ScoreMode(), Game.BestCombo => new ScoreMode { Single = true }, Game.FirstThere => new BeaconMode(), Game.GraffitiWar => new PaintMode(), Game.Crown => new CrownMode(), _ => new LetterMode() };
        Now = State.Countdown; timer = 0; counted.Clear();
        Left = mode.Time;
        lined = false;
        Plugin.Log.LogInfo("Match: " + Game + " with " + All.Count);
    }
    static bool lined;

    /// Everybody next to player 1, standing still, healthy and without a combo.
    static void LineUp()
    {
        foreach (var e in All)
        {
            if (!e.S.Alive) continue;
            if (e.S.P.IsDead()) Rules.GetUp(e.S, 1);
            if (e.S.Index > 0) Rules.Bring(e.S, Coop.Main.P);
            int prev = Coop.Enter(e.S.Index);
            try { e.S.P.CompletelyStop(); e.S.P.FlushInput(); e.S.P.DropCombo(); e.S.P.ResetHP(); e.S.P.boostCharge = e.S.P.maxBoostCharge; e.S.P.phone.TurnOff(); }
            finally { Coop.Exit(prev); }
        }
    }

    public static void Tick()
    {
        if (!Party.On) { if (Now != State.Off) Forget(); return; }
        if (Now == State.Off) { if (!Coop.CanSpawn() || Coop.Slots.Any(s => s.Joined && !s.P)) return; if (Party.SkateFirst) { Party.SkateFirst = false; Now = State.Free; } else ToLobby(); return; }
        if (!Running || Core.Instance.IsCorePaused) return;
        float dt = Core.dt;
        Dropped(dt);
        if (!Running) return;
        if (All.Any(e => e.In && Inputs.Lost(e.S))) { VersusHud.Hold = true; return; }
        VersusHud.Hold = false;
        timer += dt;
        switch (Now)
        {
            case State.Countdown:
                if (!lined)
                {
                    // Looking around the borough may not be over yet.
                    if (mode.NeedsGround && !Ground.Done && timer < 20) { VersusHud.Say("GET READY", 0.3f); return; }
                    if (All.Any(e => e.S.Alive && !e.S.P.IsDead() && !Rules.Movable(e.S))) return;
                    if (mode is PaintMode && Ground.Done && Ground.Spots.Count == 0) { Abort(); VersusHud.Say("THERE IS NOTHING TO PAINT HERE", 4); return; }
                    if (mode.NeedsGround) { Ground.Choose(mode is PaintMode); if (Ground.Here != null) Rules.Put(Coop.Main, Ground.Here.From, Ground.Here.Facing); }
                    LineUp();
                    mode.Start();
                    lined = true; timer = 0;
                    VersusHud.Say(NameOf(Game) + "\n<size=60%>" + Aim + "</size>", 5);
                    return;
                }
                // Two seconds to read what it is about, then 3, 2, 1.
                if (timer < 5) { CountDown("start", 5 - timer, 3, null); return; }
                VersusHud.Say("GO!", 1);
                Sounds.Go();
                Now = State.Playing;
                mode.Go();
                break;
            case State.Playing:
                mode.Tick(dt);
                if (Now != State.Playing) break;
                if (mode.Time <= 0) break;
                if (mode.Time > 60 && Left > 30 && Left - dt <= 30) { VersusHud.Say("30 SECONDS LEFT", 2); Sounds.Notice(); }
                Left -= dt;
                CountDown("end", Left, 5, mode.EndsIn);
                if (Left <= 0) { Left = 0; timer = 0; if (mode.TimeUp()) Finish(); else { Now = State.Overtime; Sounds.Notice(); } }
                break;
            case State.Overtime:
                mode.Tick(dt);
                if (Now != State.Overtime) break;
                CountDown("late", mode.OvertimeCap - timer, 5, mode.OvertimeName);
                if (mode.OvertimeDone(timer)) Finish();
                break;
            case State.Over:
                if (timer < 4) break;
                Now = State.Lobby;
                mode?.End(); mode = null;
                Markers.Points.Clear();
                Lobby.Show();
                break;
        }
    }

    /// The last seconds before something happens: a large number in every view, and a tick for each.
    static void CountDown(string what, float left, int from, string label)
    {
        if (left <= 0 || left > from) { counted.Remove(what); return; }
        int n = Mathf.CeilToInt(left);
        VersusHud.Ticker(label == null ? n.ToString() : "<size=40%>" + label + "</size> " + n);
        if (counted.TryGetValue(what, out int last) && last == n) return;
        counted[what] = n;
        Sounds.Tick();
    }
    static readonly Dictionary<string, int> counted = new();

    /// Whoever leaves, or has no controller for half a minute, is out. The last one left wins.
    static void Dropped(float dt)
    {
        foreach (var e in All)
        {
            if (e.Out || Now == State.Over) continue;
            e.Lost = e.S.Joined && Inputs.Lost(e.S) ? e.Lost + dt : 0;
            if (e.S.Alive && e.Lost < 30) continue;
            Remove(e);
            VersusHud.Say(Hud.Tinted(e.S) + " IS OUT", 2);
            Sounds.Bad();
        }
        if (Now != State.Over && Playing.Count() <= 1) Finish();
    }

    public static void Remove(Entry e) { if (e.Out) return; e.Out = true; e.Gone = ++gone; }

    public static void Finish()
    {
        if (Now == State.Over || mode == null) return;
        var order = All.OrderBy(e => e.Out).ThenByDescending(e => e.Out ? e.Gone : 0).ThenByDescending(e => mode.Value(e)).ToList();
        for (int i = 0; i < order.Count; i++)
        {
            bool same = i > 0 && order[i].Out == order[i - 1].Out && (order[i].Out ? order[i].Gone == order[i - 1].Gone : Mathf.Approximately(mode.Value(order[i]), mode.Value(order[i - 1])));
            order[i].Place = same ? order[i - 1].Place : i + 1;
        }
        Now = State.Over; timer = 0;
        var first = order.Where(e => e.Place == 1).ToList();
        // A tie is nobody's win.
        if (first.Count == 1) Wins[first[0].S.Index]++;
        Results = order.Select(e => $"<color=#{ColorUtility.ToHtmlStringRGB(Hud.Colors[e.S.Index])}>{e.Place}.  {Hud.Name(e.S)}   {Shown(e)}</color>").ToList();
        if (first.Count == 1) VersusHud.Say(Hud.Tinted(first[0].S) + " WINS!", 4, first[0].S, "YOU WIN!");
        else VersusHud.Say("IT'S A DRAW" + (first.Count < All.Count ? "\n<size=60%>" + string.Join(" AND ", first.Select(e => Hud.Tinted(e.S))) + "</size>" : ""), 4);
        if (first.Count == 1) Sounds.Win(); else Sounds.Notice();
        Plugin.Log.LogInfo("Match over: " + string.Join(", ", order.Select(e => $"{e.Place}. P{e.S.Index + 1} {mode.Text(e)}")));
        mode.Stop();
    }
    static string Shown(Entry e) => e.Out && mode is not LetterMode ? "OUT" : mode.Text(e);

    public static void Abort() { if (!Running) return; mode?.Stop(); mode?.End(); mode = null; Markers.Points.Clear(); Now = State.Lobby; Lobby.Show(); }

    /// The line above everybody's view: who has what, best first.
    public static string Board()
    {
        if (mode == null) return "";
        return string.Join("    ", All.OrderBy(e => e.Out).ThenByDescending(e => mode.Value(e)).Select(e =>
            $"<color=#{ColorUtility.ToHtmlStringRGB(Hud.Colors[e.S.Index])}{(e.Out ? "80" : "")}>{Short(Hud.Name(e.S))} {Shown(e)}</color>"));
    }
    static string Short(string n) => n.Length > 9 ? n.Substring(0, 8) + "." : n;
    public static string Top() => Menu.Paused is { } p ? "PAUSED BY " + Hud.Name(p) : VersusHud.Hold ? "WAITING FOR A CONTROLLER " + Mathf.CeilToInt(30 - Playing.Max(e => e.Lost))
        : Now == State.Overtime ? mode.OvertimeName + (mode.OvertimeCap > 0 ? "  " + Mathf.CeilToInt(Mathf.Max(0, mode.OvertimeCap - timer)) : "") : mode is { Time: > 0 } && Live && Left <= 10 ? "<color=#FF5040>" + Clock(Left) + "</color>" : mode is { Time: > 0 } ? Clock(Left) : "";

    /// A combo has ended, landed or not: the points are in either way.
    public static void Scored(Reptile.Player p, float points)
    {
        if (Live && points > 0 && Of(p) is { In: true } e) mode.Scored(e, points);
    }

    public static List<Vector3> Places() => Playing.Where(e => e.S.Alive).Select(e => e.S.P.tf.position).ToList();

    // ---- modes ----

    public abstract class Mode
    {
        public virtual float Time => 0;
        public virtual bool NeedsGround => false;
        public virtual string OvertimeName => "LAST COMBO";
        /// Seconds that what is still running may take. 0: nothing to count down.
        public virtual float OvertimeCap => 0;
        public virtual string EndsIn => "THE MATCH ENDS IN";
        /// Before the countdown, with the ground known.
        public virtual void Start() { }
        public virtual void Go() { }
        public virtual void Tick(float dt) { }
        /// True: that's it. False: something is still running.
        public virtual bool TimeUp() => true;
        public virtual bool OvertimeDone(float t) => true;
        public virtual void Scored(Entry e, float points) { }
        /// What decides. It has to be what the display says: who looks tied is tied.
        public abstract float Value(Entry e);
        /// Somebody is ahead of all others.
        protected bool Decided() { float top = Playing.Max(Value); return Playing.Count(e => Mathf.Approximately(Value(e), top)) == 1; }
        public abstract string Text(Entry e);
        public virtual void Stop() { }
        public virtual void End() { }
    }

    public class ScoreMode : Mode
    {
        public bool Single;
        public readonly HashSet<(int, GrindNode)> Corners = new();
        public override float Time => 120 * Scale;
        public override float OvertimeCap => 15;
        public override void Scored(Entry e, float points)
        {
            if (e.Closed) return;
            e.Banked += points; e.Best = Mathf.Max(e.Best, points);
            if (Now == State.Overtime) e.Closed = true;
        }
        public override bool TimeUp()
        {
            foreach (var e in All) e.Closed = !(e.S.P && e.S.P.IsComboing());
            return All.All(e => e.Closed);
        }
        public override bool OvertimeDone(float t)
        {
            if (t > OvertimeCap) foreach (var e in Playing) if (!e.Closed) Scored(e, e.Running);
            return Playing.All(e => e.Closed);
        }
        public override float Value(Entry e) => Mathf.Round(Single ? Mathf.Max(e.Best, e.Running) : e.Banked + e.Running);
        public override string Text(Entry e) => Number(Value(e));
    }

    public class LetterMode : ScoreMode
    {
        bool between; float wait; int round, equal;
        public override float Time => 20;
        public override string OvertimeName => between ? "ROUND " + round + " IS OVER" : "LAST COMBO";
        public override float OvertimeCap => between ? 0 : 10;
        public override string EndsIn => "THE ROUND ENDS IN";
        public override void Go() { round++; Fresh(); }
        void Fresh() { between = false; Left = Time; Corners.Clear(); foreach (var e in All) { e.Best = e.Banked = 0; e.Closed = false; } }
        public override bool TimeUp() { if (between) return false; base.TimeUp(); return false; }
        public override void Scored(Entry e, float points) { if (!between) base.Scored(e, points); }
        public override bool OvertimeDone(float t)
        {
            if (!between)
            {
                if (t > OvertimeCap) foreach (var e in Playing) if (!e.Closed) Scored(e, e.Running);
                if (Playing.Any(e => !e.Closed)) return false;
                between = true; wait = 0;
                Sounds.Bad();
                float low = Playing.Min(e => e.Best);
                if (Playing.All(e => Mathf.Approximately(e.Best, low))) { VersusHud.Say("ALL EQUAL: NO LETTER", 3.5f); return ++equal >= 3; }
                equal = 0;
                var lowest = Playing.Where(e => Mathf.Approximately(e.Best, low)).ToList();
                foreach (var e in lowest) e.Letters++;
                VersusHud.Say(string.Join("\n", lowest.Select(e => e.Letters >= Letters.Length ? Hud.Tinted(e.S) + " IS OUT" : Hud.Tinted(e.S) + " GETS " + Letters[e.Letters - 1])), 3.5f);
                int place = gone + 1;
                foreach (var e in lowest) if (e.Letters >= Letters.Length) { e.Out = true; e.Gone = place; gone = place; }
                return Playing.Count() <= 1;
            }
            wait += Core.dt;
            if (wait < 5) { CountDown("round", 5 - wait, 3, "ROUND " + (round + 1) + " IN"); return false; }
            Now = State.Playing;
            Go();
            foreach (var e in Playing) if (e.S.P && e.S.P.IsComboing()) { int prev = Coop.Enter(e.S.Index); try { e.S.P.DropCombo(); } finally { Coop.Exit(prev); } }
            Fresh();
            VersusHud.Say("ROUND " + round + ": GO!", 1.5f);
            Sounds.Go();
            return false;
        }
        public override float Value(Entry e) => -e.Letters;
        public override string Text(Entry e) => "<b>" + (e.Letters == 0 ? "-" : Letters.Substring(0, Mathf.Min(e.Letters, Letters.Length))) + "</b>" + (Live && e.In ? " " + Number(Mathf.Max(e.Best, between ? 0 : e.Running)) : "");
    }

    public class BeaconMode : Mode
    {
        GameObject pillar; Vector3 at; float wait, age, height, look;
        const float Pause = 3;
        /// Longer on a custom map, where the next one may be a long way off.
        static float Stays => Ground.Here?.Squares == null ? 60 : 90;
        public override float Time => 240 * Scale;
        public override bool NeedsGround => true;
        public override string OvertimeName => "LAST BEACON";
        public override float OvertimeCap => 120;
        public override void Go() => Next();
        void Next()
        {
            at = Ground.Pick(Places()); age = 0; wait = 0;
            Light(true);
            Markers.Points["beacon"] = new Markers.Point { At = at + Vector3.up * 2.5f, Floor = at.y, Name = "BEACON", Color = Things.Light, Edge = true };
            Sounds.Appears();
        }
        /// The light ends at the ceiling: on the floors above and below there is nothing to mistake for the beacon.
        /// What is far from everybody is switched off, so the ceiling may turn up only when somebody comes near.
        void Light(bool fresh)
        {
            look = 0.5f;
            float h = Physics.Raycast(at + Vector3.up, Vector3.up, out var hit, 90, Ground.Mask, QueryTriggerInteraction.Ignore) ? hit.distance + 0.9f : 90;
            if (!fresh && pillar && Mathf.Abs(h - height) < 0.5f) return;
            height = h;
            End();
            pillar = Things.Beacon(h);
            pillar.transform.position = at;
        }
        public override void Tick(float dt)
        {
            if (wait > 0)
            {
                wait -= dt;
                CountDown("beacon", wait, 3, "NEXT BEACON IN");
                if (wait <= 0) { VersusHud.Say("A NEW BEACON!", 1.2f); Next(); }
                return;
            }
            if ((age += dt) > Stays) { VersusHud.Say("THE BEACON HAS MOVED", 1.5f); Next(); return; }
            CountDown("beacon", Stays - age, 5, "THE BEACON MOVES IN");
            if ((look -= dt) <= 0) Light(false);
            var there = Playing.Where(e => e.S.Alive && !e.S.P.IsDead() && Near(e.S.P.tf.position, at, 2.6f)).ToList();
            if (there.Count == 0) return;
            foreach (var e in there) e.Points++;
            if (there.Count == 1) VersusHud.Say(Hud.Tinted(there[0].S) + " HAS THE BEACON!", 2.5f, there[0].S, "YOU HAVE THE BEACON!");
            else VersusHud.Say(string.Join(" AND ", there.Select(e => Hud.Tinted(e.S))) + " HAVE THE BEACON!", 2.5f);
            Sounds.Got();
            pillar.SetActive(false); Markers.Points.Remove("beacon"); wait = Pause;
            if (Playing.Any(e => e.Points >= Goal) || Now == State.Overtime && Decided()) Finish();
        }
        public override bool TimeUp() => Decided();
        public override bool OvertimeDone(float t) => t > 120;
        public override float Value(Entry e) => e.Points;
        public override string Text(Entry e) => e.Points.ToString();
        public override void Stop() { if (pillar) pillar.SetActive(false); Markers.Points.Clear(); }
        public override void End() { if (pillar) UnityEngine.Object.Destroy(pillar); }
    }

    public static bool Near(Vector3 a, Vector3 b, float r) => a.y > b.y - 2.5f && a.y < b.y + 4 && (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z) < r * r;

    public class PaintMode : Mode
    {
        public class Spot { public GraffitiSpot G; public Entry Owner; public float Locked; }
        public readonly List<Spot> Spots = new();
        readonly List<int> moving = new();      // on trains and the like
        public override float Time => 180 * Scale;
        public override string OvertimeName => "TIED: THE NEXT LEAD WINS";
        public override float OvertimeCap => 60;
        public override bool TimeUp() => Decided();
        public override bool OvertimeDone(float t) => t > OvertimeCap || Decided();
        public override bool NeedsGround => true;
        public override void Start()
        {
            // Every spot that the game lights up counts, wherever it is.
            var chosen = Ground.Spots.Where(g => g).ToList();
            foreach (var g in chosen)
            {
                if (g.GetComponentInParent<MoveAlongPoints>()) moving.Add(Spots.Count);
                g.ClearPaint();
                g.SetState(GraffitiState.NONE);
                Spots.Add(new Spot { G = g });
            }
            Plugin.Log.LogInfo($"Graffiti war: {chosen.Count} spots");
            Show();
        }
        void Show()
        {
            for (int i = 0; i < Spots.Count; i++)
            {
                var s = Spots[i];
                int shut = Shut(s);
                Markers.Points["spot" + i] = new Markers.Point { At = s.G.transform.position + Vector3.up * 0.5f, Name = Worth(s) + (shut > 0 ? " <size=75%>LOCKED " + shut + "</size>" : ""), Color = s.Owner == null ? Color.white : Hud.Colors[s.Owner.S.Index], Nearest = true, Owner = s.Owner?.S };
            }
        }
        static int Shut(Spot s) => Mathf.Max(0, Mathf.CeilToInt(s.Locked - UnityEngine.Time.time));
        int shown;
        public override void Tick(float dt)
        {
            int now = Spots.Sum(Shut);
            if (now != shown) { shown = now; Show(); }
            foreach (int i in moving) if (Spots[i].G) Markers.Points["spot" + i].At = Spots[i].G.transform.position + Vector3.up * 0.5f;
        }
        static int Worth(Spot s) => s.G.size switch { GraffitiSize.M => 2, GraffitiSize.L => 3, GraffitiSize.XL => 4, _ => 1 };
        public bool Allowed(GraffitiSpot g, Reptile.Player p)
        {
            var s = Spots.FirstOrDefault(x => x.G == g);
            return s != null && Of(p) is { In: true } e && s.Owner != e && UnityEngine.Time.time > s.Locked;
        }
        public void Painted(GraffitiSpot g, Reptile.Player p)
        {
            var s = Spots.FirstOrDefault(x => x.G == g);
            if (s == null || Of(p) is not { In: true } e) return;
            if (s.Owner != null && s.Owner != e) { VersusHud.Say(Hud.Tinted(e.S) + " PAINTED OVER " + Hud.Tinted(s.Owner.S), 2); Sounds.Bad(); }
            else { VersusHud.Say(Hud.Tinted(e.S) + " HAS A SPOT: +" + Worth(s), 2); Sounds.Notice(); }
            s.Owner = e; s.Locked = UnityEngine.Time.time + 10;
            Show();
        }
        public override float Value(Entry e) => Spots.Where(s => s.Owner == e).Sum(s => Worth(s));
        public override string Text(Entry e) => Mathf.RoundToInt(Value(e)).ToString();
        public override void Stop()
        {
            foreach (var s in Coop.Here)
                if (s.Painting && s.Graffiti) { int prev = Coop.Enter(s.Index); try { s.Graffiti.CancelGame(); } finally { Coop.Exit(prev); } }
        }
    }

    public class CrownMode : Mode
    {
        /// A combo is more than one trick.
        public const int Tricks = 2;
        /// Seconds that a combo still counts after it has ended: one lands and runs on into the holder.
        const float After = 1.5f;
        /// Seconds from empty to full for those without the crown, and how many times the game's boost their tricks give.
        const float Refill = 25, Gain = 3;
        readonly float[] ready = new float[4];
        GameObject crown; Entry holder; Vector3 at; float safe, taken;
        public override float Time => 300 * Scale;
        public override bool NeedsGround => true;
        public override void Start() { crown = CrownModel.Make(); crown.SetActive(false); }
        public override void Go() => Put(Ground.Pick(Places()));
        void Put(Vector3 p) { holder = null; at = p; safe = 0; crown.SetActive(true); Mark(); }
        void Mark() => Markers.Points["crown"] = new Markers.Point { At = at + Vector3.up * 2.6f, Floor = at.y, Name = holder == null ? "CROWN" : Hud.Name(holder.S) + " · CROWN", Color = Things.Gold, Edge = true, Hide = holder?.S };
        public override void Tick(float dt)
        {
            safe -= dt;
            foreach (var e in Playing)
                if (e.S.Alive) ready[e.S.Index] = e.S.P.tricksInCombo >= Tricks ? After : ready[e.S.Index] - dt;
            if (holder != null && (holder.Out || !holder.S.Alive || holder.S.P.IsDead() || holder.S.Teleporting))
            {
                VersusHud.Say("THE CROWN IS FREE!", 2);
                Sounds.Bad();
                Put(Ground.Pick(Places(), 15, 60));
            }
            if (holder == null)
            {
                var first = Playing.Where(e => e.S.Alive && !e.S.P.IsDead() && Near(e.S.P.tf.position, at, 2f)).OrderBy(e => (e.S.P.tf.position - at).sqrMagnitude).FirstOrDefault();
                if (first != null) Take(first);
            }
            else if (safe <= 0)
            {
                var thief = Playing.Where(e => e != holder && e.S.Alive && !e.S.P.IsDead() && !e.S.Painting && Combo(e) && (e.S.P.tf.position - holder.S.P.tf.position).sqrMagnitude < 2.3f * 2.3f)
                    .OrderBy(e => (e.S.P.tf.position - holder.S.P.tf.position).sqrMagnitude).FirstOrDefault();
                if (thief != null) { KnockDown(holder, thief); Take(thief); }
            }
            foreach (var e in Playing) VersusHud.Tell(e.S, holder == null ? "GET THE CROWN" : e == holder ? "YOU HAVE THE CROWN: KEEP AWAY FROM THE OTHERS"
                : safe > 0 ? Hud.Name(holder.S) + " IS SAFE FOR " + Mathf.CeilToInt(safe) : Combo(e) ? "COMBO READY: RUN INTO " + Hud.Name(holder.S) + "!" : "DO A COMBO, THEN RUN INTO " + Hud.Name(holder.S));
            // Whoever hasn't got it catches up: their boost comes back by itself.
            foreach (var e in Playing)
                if (e != holder && e.S.Alive && !e.S.P.IsDead() && !e.S.P.boosting)
                    e.S.P.boostCharge = Mathf.Min(e.S.P.maxBoostCharge, e.S.P.boostCharge + e.S.P.maxBoostCharge * dt / Refill);
            if (holder == null) return;
            at = holder.S.P.tf.position;
            holder.S.P.boostCharge = 0;
            holder.Clock += dt;
            Mark();
            CountDown("crown", 60 * Scale - holder.Clock, 5, Hud.Tinted(holder.S) + " WINS IN");
            if (holder.Clock >= 60 * Scale) { holder.Clock = 60 * Scale; Finish(); }
        }
        void Take(Entry e)
        {
            if (holder == null) VersusHud.Say(Hud.Tinted(e.S) + " HAS THE CROWN!", 2.5f, e.S, "YOU HAVE THE CROWN!");
            else VersusHud.Say(Hud.Tinted(e.S) + " STOLE THE CROWN!", 2.5f, e.S, "YOU STOLE THE CROWN!");
            holder = e; safe = 3; taken = UnityEngine.Time.time;
            Sounds.Got();
        }
        /// One more trick in somebody's combo. The game itself gives boost from the fifth on; here every trick counts.
        public void Trick(Slot s)
        {
            var p = s.P;
            if (p.tricksInCombo >= Tricks) ready[s.Index] = After;
            if (holder?.S == s || !Playing.Any(e => e.S == s)) return;
            float one = p.gainBoostChargeCurve.Evaluate(Mathf.Min(p.tricksInCombo, 50f) / 50), more = one * (p.tricksInCombo >= 5 ? Gain - 1 : Gain);
            p.boostCharge = Mathf.Min(p.maxBoostCharge, p.boostCharge + more);
            p.showAddCharge = one * Gain;
        }
        bool Combo(Entry e) => ready[e.S.Index] > 0;
        /// Thrown back and onto the ground, as by a heavy hit, but it costs no health.
        void KnockDown(Entry down, Entry by)
        {
            var from = by.S.P.tf.position - down.S.P.tf.position; from.y = 0;
            if (from.sqrMagnitude < 0.01f) from = -by.S.P.tf.forward;
            int prev = Coop.Enter(down.S.Index);
            try
            {
                if (down.S.Painting && down.S.Graffiti) down.S.Graffiti.CancelGame();
                down.S.P.DropCombo();
                down.S.P.GetHit(0, from.normalized, KnockbackAbility.KnockbackType.BIG);
            }
            finally { Coop.Exit(prev); }
            ready[down.S.Index] = 0;
            Sounds.Hit();
        }
        /// After everybody has moved, so that it sits still on the head.
        public void Follow()
        {
            if (!crown) return;
            float now = UnityEngine.Time.time, jump = Mathf.Max(0, 1 - (now - taken) / 0.45f);
            var p = holder?.S.P;
            if (p)
            {
                // It stays upright over the head, whatever trick the head is doing, and sits a little askew.
                var head = p.headTf ? p.headTf.position : p.tf.position + Vector3.up * p.heightToHead;
                crown.transform.position = head + Vector3.up * (0.38f + Mathf.Sin(now * 3) * 0.02f + jump * 0.5f);
                crown.transform.rotation = Quaternion.Euler(0, p.tf.eulerAngles.y + jump * 360, 0) * Quaternion.Euler(-6, 0, -11);
                crown.transform.localScale = Vector3.one * (0.8f + jump * 0.5f);
                return;
            }
            crown.transform.position = at + Vector3.up * (0.9f + Mathf.Sin(now * 2) * 0.15f);
            crown.transform.rotation = Quaternion.Euler(0, now * 90, 0) * Quaternion.Euler(0, 0, 12);
            crown.transform.localScale = Vector3.one * 2;
        }
        public override string OvertimeName => "TIED: THE NEXT LEAD WINS";
        public override float OvertimeCap => 60;
        public override bool TimeUp() => Decided();
        public override bool OvertimeDone(float t) => t > OvertimeCap || Decided();
        public override float Value(Entry e) => Mathf.Floor(e.Clock);
        public override string Text(Entry e) => Mathf.FloorToInt(e.Clock) / 60 + ":" + (Mathf.FloorToInt(e.Clock) % 60).ToString("00");
        public override void Stop() { if (crown) crown.SetActive(false); Markers.Points.Clear(); }
        public override void End() { if (crown) UnityEngine.Object.Destroy(crown); }
    }

    public static void LateTick() { if (Live && mode is CrownMode c) c.Follow(); }
    public static CrownMode Crown => Live ? mode as CrownMode : null;
    public static PaintMode Paint => Live ? mode as PaintMode : null;
    public static HashSet<(int, GrindNode)> Corners => Live ? (mode as ScoreMode)?.Corners : null;
}

/// Things that stand in the world, made of nothing but a few triangles.
static class Things
{
    public static readonly Color Gold = new(1f, 0.8f, 0.1f), Light = new(1f, 0.95f, 0.35f);
    static Material Plain(Color c) => new(Shader.Find("Sprites/Default")) { color = c };

    static GameObject Make(string name, Mesh mesh, Color c)
    {
        var go = new GameObject("SplitScreen" + name);
        go.AddComponent<MeshFilter>().mesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.material = Plain(c);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return go;
    }

    /// A pillar of light on a bright disc, fading upwards.
    public static GameObject Beacon(float height)
    {
        var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
        void Tube(float r, float h, float alpha)
        {
            const int n = 24; int b = v.Count;
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2 / n;
                v.Add(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); v.Add(new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r));
                col.Add(new Color(1, 1, 1, alpha)); col.Add(new Color(1, 1, 1, 0));
            }
            for (int i = 0; i < n; i++) { int k = b + i * 2; tri.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 }); }
        }
        Tube(2.6f, Mathf.Min(5, height), 0.75f); Tube(2.2f, Mathf.Min(70, height), 0.45f); Tube(0.7f, height, 0.8f);
        // The disc, just above the ground.
        int mid = v.Count; const int rim = 32;
        v.Add(Vector3.up * 0.12f); col.Add(new Color(1, 1, 1, 0.25f));
        for (int i = 0; i <= rim; i++) { float a = i * Mathf.PI * 2 / rim; v.Add(new Vector3(Mathf.Cos(a) * 2.6f, 0.12f, Mathf.Sin(a) * 2.6f)); col.Add(new Color(1, 1, 1, 0.9f)); }
        for (int i = 0; i < rim; i++) tri.AddRange(new[] { mid, mid + 2 + i, mid + 1 + i });
        var m = new Mesh(); m.SetVertices(v); m.SetColors(col); m.SetTriangles(tri, 0); m.RecalculateBounds();
        return Make("Beacon", m, Light);
    }
}

[HarmonyPatch(typeof(Reptile.Player), "DoTrick")]
static class MoreBoostWithoutTheCrown
{
    static void Prefix(Reptile.Player __instance, out int __state) => __state = __instance.tricksInCombo;
    static void Postfix(Reptile.Player __instance, int __state)
    {
        if (__instance.tricksInCombo > __state && Versus.Crown is { } c && Coop.Of(__instance) is { } s) c.Trick(s);
    }
}

[HarmonyPatch(typeof(Reptile.Player), "HitScore")]
static class PointsAreIn
{
    static void Prefix(Reptile.Player __instance) { if (Versus.Live) Versus.Scored(__instance, __instance.baseScore * __instance.scoreMultiplier); }
}

/// Otherwise one corner, over and over, would win every battle.
[HarmonyPatch(typeof(Reptile.Player), "HardCornerGrindLine")]
static class CornersCountOnce
{
    static bool Prefix(Reptile.Player __instance, GrindNode node) => Versus.Corners is not { } used || Coop.Of(__instance) is not { } s || used.Add((s.Index, node));
}

[HarmonyPatch(typeof(GraffitiSpot), "CanDoGraffiti")]
static class WhoMayPaint
{
    static void Postfix(GraffitiSpot __instance, Reptile.Player byPlayer, ref bool __result)
    {
        if (!byPlayer || byPlayer.isAI) return;
        if (Versus.Paint is { } war) __result = !__instance.inGraffitiMode && !byPlayer.spraycanLocked && war.Allowed(__instance, byPlayer);
        else if (Versus.Running) __result = false;  // nothing to gain, and it takes time
    }
}

[HarmonyPatch(typeof(GraffitiSpot), "SetLastPlayer")]
static class WhoPainted { static void Postfix(GraffitiSpot __instance, Reptile.Player player) => Versus.Paint?.Painted(__instance, player); }

[HarmonyPatch(typeof(GraffitiSpot), "GiveRep")]
static class NoRep { static bool Prefix() => !Party.On; }
