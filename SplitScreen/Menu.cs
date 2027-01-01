using System;
using System.Collections.Generic;
using System.Linq;
using Reptile;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// Everything about playing together, and the way out when somebody is lost or stuck. Whoever opened it operates it.
/// In a versus session Start opens it, and a match pauses for everybody. In the story it is an entry of the pause menu,
/// or Select held + Start (or F1), and the others play on.
static class Menu
{
    class Row { public Func<string> Text; public Action<int> Do; public bool Option; }

    static Slot owner;
    static bool options;
    static int at;
    static RectTransform box;
    static TextMeshProUGUI foot;   // how to add a player
    static readonly List<TextMeshProUGUI> labels = new();
    static List<Row> rows = new();

    public static bool Open => owner != null || Lobby.Open || Versus.Blocks;
    public static bool Uses(int i) => owner != null && owner.Index == i || Lobby.Open || Versus.Blocks;

    /// The seat whose view the menu covers; the lobby covers them all.
    public static bool Shows(int i) => owner != null && owner.Index == i || Lobby.Open;
    /// Who has paused the match.
    public static Slot Paused => paused ? owner : null;
    static bool paused;
    static Slot asked;

    /// From the game's pause menu: opens as soon as that has closed.
    public static void After(Slot s) => asked = s;
    /// Whoever has just pressed Start.
    public static Slot Presser => Coop.Here.FirstOrDefault(s => Inputs.Start(Inputs.Pad(s))) ?? Coop.Main;

    static void OpenFor(Slot s)
    {
        owner = s; options = false; at = 0;
        if (Versus.Live) { paused = true; Core.Instance.PauseCore(PauseType.Forced); }
        Build();
    }

    /// Select is held: Start means this menu and nothing else.
    public static bool Combination(int i)
    {
        if (!Settings.HelperMenu.Value) return false;
        var j = Inputs.Pad(Coop.Slots[i]);
        return Inputs.Held(j, t => t.center1);
    }

    public static void Tick()
    {
        if (owner != null && (!Coop.InStage || !owner.Alive || Core.Instance.BaseModule.IsInGamePaused)) Close();
        if (!Coop.InStage) { asked = null; return; }
        if (asked != null && !Core.Instance.BaseModule.IsInGamePaused)
        {
            var s = asked; asked = null;
            if (s.Alive && owner == null && !Lobby.Open) { OpenFor(s); return; }
        }
        foreach (var s in Coop.Here)
        {
            var j = Inputs.Pad(s);
            bool press = Party.On && (Inputs.Start(j) || s.Index == 0 && owner == null && Input.GetKeyDown(KeyCode.Escape))
                || Settings.HelperMenu.Value && (Inputs.Held(j, t => t.center1) && Inputs.Pressed(j, t => t.center2) || s.Index == 0 && Input.GetKeyDown(KeyCode.F1));
            if (!press || Time.frameCount - s.Since < 3 || Time.frameCount - closed < 3 || Lobby.Open || Versus.Blocks || Core.Instance.BaseModule.IsInGamePaused) continue;
            if (owner == s) { Close(); return; }
            if (owner == null) { OpenFor(s); return; }
        }
        if (owner == null) return;
        owner.P.FlushInput();
        var n = Inputs.Read(owner);
        if (n.Y != 0) at = (at + n.Y + rows.Count) % rows.Count;
        else if (n.X != 0 && rows[at].Option) rows[at].Do(n.X);
        if (n.Ok) { rows[at].Do(1); if (owner == null) return; }
        else if (n.Back) { if (options) { options = false; at = 0; Build(); } else { Close(); return; } }
        int i = Pointer.Read(labels.Skip(1).Take(rows.Count).Select(l => (l.rectTransform, l)).ToList(), out int click);
        if (i >= 0 && i < rows.Count) { at = i; if (click != 0) { rows[i].Do(rows[i].Option ? click : 1); if (owner == null) return; } }
        Draw();
    }

    static void Close()
    {
        owner = null;
        Pointer.Away();
        if (paused) { paused = false; Core.Instance.UnPauseCore(PauseType.Forced); }
        if (box) box.gameObject.SetActive(false);
        // The button that closed it must not also jump.
        JustClosed();
    }
    public static void JustClosed() => closed = Time.frameCount;
    static int closed;
    public static bool Blocks(int i) => Uses(i) || Time.frameCount - closed < 2;

    static void Build()
    {
        var me = owner;
        rows = new List<Row>();
        void Add(string text, Action act) => rows.Add(new Row { Text = () => text, Do = _ => act() });
        if (!options && Versus.Running)
        {
            Add("PLAY ON", Close);
            Add("UNSTICK ME", () => { Unstick(me); Close(); });
            Add("END THE MATCH", () => { Close(); Versus.Abort(); });
            if (me.Index > 0) Add("LEAVE THE GAME", () => { Close(); Coop.Leave(me); });
            Add("OPTIONS", () => { options = true; at = 0; Build(); });
            Add("GAME MENU: SOUND, PICTURE, QUIT", GameMenu);
        }
        else if (!options)
        {
            if (Party.On) Add("CHOOSE A MATCH", () => { Close(); Versus.ToLobby(); });
            foreach (var o in Coop.Here.Where(o => o != me))
            {
                var to = o;
                Add("GO TO " + Hud.Name(to), () => { if (Rules.Movable(me) && Rules.Movable(to)) Rules.Bring(me, to.P); Close(); });
            }
            if (Coop.On) Add("BRING EVERYBODY HERE", () => { foreach (var o in Coop.Here.ToList()) if (o != me && Rules.Movable(o)) Rules.Bring(o, me.P); Close(); });
            foreach (var o in Coop.Here.Where(o => o.P.IsDead()))
            {
                var d = o;
                Add("REVIVE " + Hud.Name(d), () => { if (d.Alive && d.P.IsDead()) Rules.GetUp(d, 1); Close(); });
            }
            Add("UNSTICK ME", () => { Unstick(me); Close(); });
            rows.Add(new Row { Option = true, Text = () => "CHARACTER  < " + Mods.NameOf(me.P.character).ToUpper() + " >", Do = d => Change(me, d) });
            if (me.Index > 0) Add("LEAVE THE GAME", () => { Close(); Coop.Leave(me); });
            foreach (var o in Coop.Others.Where(o => o != me && me.Index == 0))
            {
                var gone = o;
                Add("REMOVE " + Hud.Name(gone), () => { Close(); Coop.Leave(gone); });
            }
            if (Party.CanLeaveStory) Add("PLAY A VERSUS MATCH", () => { Close(); Lobby.FromStory(me); });
            Toggle("POLICE", Police.Setting);
            Add("OPTIONS", () => { options = true; at = 0; Build(); });
            if (Party.On) Add("GAME MENU: SOUND, PICTURE, QUIT", GameMenu);
            if (Party.On) Add(Party.FromStory ? "BACK TO THE STORY" : "MAIN MENU", () => { Close(); Party.Leave(); });
            Add("CLOSE", Close);
        }
        else
        {
            Cycle("TWO PLAYERS", Settings.TwoPlayers, "SIDE BY SIDE", "TOP AND BOTTOM");
            rows.Add(new Row { Option = true, Text = () => "WIDE VIEW OF THREE  < " + Hud.Name(Coop.Slots[(int)Settings.WidePlayer.Value]) + " >", Do = d => Settings.WidePlayer.Value = (Seat)(((int)Settings.WidePlayer.Value + d + 4) % 4) });
            Cycle("KNOCKED OUT", Settings.KnockedOut, "PARTNERS REVIVE", "GAME OVER");
            Cycle("EXITS", Settings.Exits, "WAIT FOR EVERYBODY", "FIRST ONE DECIDES");
            Toggle("MORE ATTACKERS", Settings.MoreAttackers);
            Toggle("HIGHER TARGET SCORES", Settings.RaiseScores);
            Toggle("LINE BETWEEN VIEWS", Settings.Divider);
            Toggle("PARTNER MARKERS", Settings.Markers);
            Toggle("JOIN NOTICE", Settings.JoinHint);
            Toggle("PLAYER 1 ON KEYBOARD ONLY", Settings.KeyboardP1);
            rows.Add(new Row { Option = true, Text = () => "DISPLAY SIZE  < " + Mathf.RoundToInt(Settings.HudScale.Value * 100) + "% >", Do = d => Settings.HudScale.Value = Mathf.Clamp(Settings.HudScale.Value + d * 0.04f, 0.4f, 1f) });
            Add("BACK", () => { options = false; at = 0; Build(); });
        }
        Draw();
    }

    static void GameMenu() { Close(); Core.Instance.UIManager.ShowPauseMenu(); }

    static void Toggle(string name, BepInEx.Configuration.ConfigEntry<bool> e) =>
        rows.Add(new Row { Option = true, Text = () => name + "  < " + (e.Value ? "ON" : "OFF") + " >", Do = _ => e.Value = !e.Value });
    static void Cycle<T>(string name, BepInEx.Configuration.ConfigEntry<T> e, params string[] words) where T : struct, Enum =>
        rows.Add(new Row { Option = true, Text = () => name + "  < " + words[(int)(object)e.Value] + " >", Do = d => e.Value = (T)Enum.ToObject(typeof(T), ((int)(object)e.Value + d + words.Length) % words.Length) });

    static void Unstick(Slot s)
    {
        if (s.Painting || s.P.sequenceState != SequenceState.NONE) return;
        s.Teleporting = false; s.Exit = null; s.Held = false;
        int prev = Coop.Enter(s.Index);
        try
        {
            if (s.P.IsDead()) Rules.GetUp(s, 0.5f);
            s.P.EnablePlayer();
            s.P.userInputEnabled = true;
            s.P.RemoveAllCuffs();
            var safe = s.P.GetSafeLocation();
            if (safe.timeStamp != -1f) WorldHandler.instance.PlacePlayerAt(s.P, safe.position, safe.rotation);
            if (s.Effects) s.Effects.FadeOpen(0.2f);
        }
        finally { Coop.Exit(prev); }
    }

    public static void Change(Slot s, int d)
    {
        if (!Rules.Movable(s) || s.P.IsDead() || WorldHandler.instance.currentEncounter != null) return;
        var save = Core.Instance.SaveManager.CurrentSaveSlot;
        if (save.characterSelectLocked && s.Index == 0 && !Party.On) return;
        var all = Mods.Everybody();
        int c = all.IndexOf(s.P.character), n = all.Count;
        for (int i = 1; i < n; i++)
        {
            var next = all[((c + d * i) % n + n) % n];
            var g = save.GetCharacterProgress(next);
            // Whoever installed a character has it.
            if (g == null || !g.unlocked && !Mods.Custom(next) || Coop.Here.Any(o => o.P.character == next)) continue;
            int prev = Coop.Enter(s.Index);
            try
            {
                var style = g.moveStyle == MoveStyle.ON_FOOT ? MoveStyle.SKATEBOARD : g.moveStyle;
                s.P.SwitchToEquippedMovestyle(set: false);
                s.P.SetCharacter(next, g.outfit);
                s.P.InitVisual();
                s.P.SetCurrentMoveStyleEquipped(style);
                s.Character = next; s.Outfit = g.outfit; s.Style = style;
                if (Party.On && s.Index == 0) save.currentCharacter = next;
            }
            finally { Coop.Exit(prev); }
            return;
        }
    }

    static void Draw()
    {
        if (!box)
        {
            var back = new GameObject("Menu", typeof(RectTransform)).AddComponent<Image>();
            back.transform.SetParent(Hud.Canvas.transform, false);
            back.color = new Color(0.04f, 0.04f, 0.06f, 0.88f); back.raycastTarget = false;
            box = back.rectTransform;
            labels.Clear();
        }
        box.gameObject.SetActive(true);
        const float step = 46;
        string how = options ? null : Hud.HowToJoin();
        float more = how == null ? 0 : 76;
        box.sizeDelta = new Vector2(820, (rows.Count + 1) * step + 50 + more);
        Hud.At(box, Views.WholeScreen ? new Rect(0, 0, 1, 1) : Views.RectOf(owner), 0.5f, 0.5f, new Vector2(820, (rows.Count + 1) * step + 50 + more));
        float fit = Mathf.Min(1, Views.RectOf(owner).height * 1080 / (box.sizeDelta.y + 20));
        box.localScale = new Vector3(fit, fit, 1);
        if (!foot) { foot = Hud.Label(box, 22, TextAlignmentOptions.Center); foot.enableWordWrapping = true; foot.color = Hud.Colors[0]; }
        foot.gameObject.SetActive(how != null);
        foot.text = how ?? "";
        foot.rectTransform.anchorMin = foot.rectTransform.anchorMax = foot.rectTransform.pivot = new Vector2(0.5f, 0);
        foot.rectTransform.sizeDelta = new Vector2(780, 76); foot.rectTransform.anchoredPosition = new Vector2(0, 10);
        while (labels.Count < rows.Count + 1) labels.Add(Hud.Label(box, 30, TextAlignmentOptions.Center));
        for (int i = 0; i < labels.Count; i++)
        {
            bool on = i <= rows.Count;
            labels[i].gameObject.SetActive(on);
            if (!on) continue;
            labels[i].text = i == 0 ? (paused ? "PAUSED · " : "SPLIT SCREEN · ") + Hud.Name(owner) : rows[i - 1].Text();
            labels[i].color = i == 0 || i - 1 == at ? Hud.Colors[owner.Index] : Color.white;
            var rt = labels[i].rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(800, step); rt.anchoredPosition = new Vector2(0, -20 - i * step);
            rt.localScale = Vector3.one * (i - 1 == at ? 1.08f : 1f);
        }
    }
}
