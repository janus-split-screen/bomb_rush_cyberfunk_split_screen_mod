using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Reptile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// Where people come together: from the main menu, before and after every match, or from a story to choose a match.
/// Player 1 (or whoever opened it) goes through the rows. The others join, choose their character and say that they are ready.
static class Lobby
{
    enum Kind { None, MainMenu, Story, Party }
    class Row { public Func<string> Label, Value; public Action<int> Do; public bool Option => Value != null; }

    static Kind kind;
    static Slot chief = Coop.Main;
    static int at, opened;
    static bool asked;
    static readonly bool[] ready = new bool[4];
    static List<Row> rows = new();
    /// In the main menu only: the story together or skating freely, instead of a match.
    enum Offer { Story, Skate, Match }
    static Offer offer;
    static bool Together => offer == Offer.Story;

    public static bool InMainMenu => kind == Kind.MainMenu;
    public static bool Open => kind == Kind.MainMenu || kind != Kind.None && Coop.InStage && !Core.Instance.BaseModule.IsInGamePaused;
    static Stage Borough => Party.Chosen;
    static Stage Here => Core.Instance.BaseModule.CurrentStage;

    // ---- coming and going ----

    public static void FromMainMenu() { Inputs.WhoOpened(); Show(Kind.MainMenu, Coop.Main); }
    public static void FromStory(Slot s) => Show(Kind.Story, s);
    /// In a versus session, before a match.
    public static void Show()
    {
        Party.Chosen = Here;    // another place, e.g. one that was loaded on the way, is left alone
        Show(Kind.Party, Coop.Main);
    }

    static void Show(Kind k, Slot s)
    {
        kind = k; chief = s; at = 0; asked = false; opened = Time.frameCount;
        Array.Clear(ready, 0, 4);
        Build();
    }

    public static void Close()
    {
        if (kind == Kind.None) return;
        if (kind == Kind.MainMenu) { Blocking(false); LobbyScreen.Close(); }
        kind = Kind.None;
        Pointer.Away();
        Menu.JustClosed();
        if (root) root.gameObject.SetActive(false);
        foreach (var t in seats) if (t) Hud.Show(t, false);
    }

    /// The game's menu behind it must not move along.
    static void Blocking(bool on)
    {
        var es = Core.Instance.UIManager.uiEventSystem;
        if (!es) return;
        es.sendNavigationEvents = !on;
        var module = es.GetComponent<Rewired.Integration.UnityUI.RewiredStandaloneInputModule>();
        if (module) module.allowMouseInput = !on;
    }

    // ---- rows ----

    static void Build()
    {
        rows = new List<Row>();
        void Add(Func<string> text, Action act) => rows.Add(new Row { Label = text, Do = _ => act() });
        void Option(string label, Func<string> value, Action<int> act) => rows.Add(new Row { Label = () => label, Value = value, Do = act });
        bool menu = kind == Kind.MainMenu, party = kind == Kind.Party;
        bool versus = !menu || offer == Offer.Match, skate = menu && offer == Offer.Skate;

        Add(StartText, Start);
        Option("PLAY", () => menu && Together ? "THE STORY TOGETHER" : skate ? "FREE SKATE" : (menu ? "VERSUS: " : "") + Versus.NameOf(Settings.Game.Value), d =>
        {
            // In the main menu: the story, free skating, then the matches.
            int n = Enum.GetValues(typeof(Game)).Length, i = menu && offer != Offer.Match ? (int)offer - 2 : (int)Settings.Game.Value;
            int first = menu ? -2 : 0, all = n - first;
            i = ((i + d - first) % all + all) % all + first;
            offer = i < 0 ? (Offer)(i + 2) : Offer.Match;
            if (i >= 0) Settings.Game.Value = (Game)i;
            asked = false;
            Build();
        });
        if (versus)
        {
            if (Settings.Game.Value == Game.BeatThat) Option("WORD", () => string.Join("-", Versus.Letters.ToCharArray()), d => Settings.Word.Value = 1 - Settings.Word.Value);
            else Option("LENGTH", () => Settings.Length.Value.ToString().ToUpper(), d => Settings.Length.Value = (Length)(((int)Settings.Length.Value + d + 3) % 3));
        }
        if (versus || skate) Option("PLACE", () => Party.NameOf(Borough), d => { var all = Party.Places(); Party.Chosen = all[(all.IndexOf(Borough) + d + all.Count) % all.Count]; });
        // The story's police are one choice, those of the sessions without a save another.
        var police = menu && Together ? Settings.StoryPolice : Settings.SessionPolice;
        Option("POLICE", () => police.Value ? "ON" : "OFF", _ => { police.Value = !police.Value; asked = false; });
        if (menu) Option("PLAYER 1", () => Inputs.Pad(Coop.Main) != null ? "CONTROLLER" : "KEYBOARD AND MOUSE", _ => Inputs.SwitchKeys());
        if (party)
        {
            Option("CHARACTER", () => Who(Coop.Main), d => Menu.Change(Coop.Main, d));
            Add(() => "SKATE FREELY", Versus.ToFree);
            Add(() => Party.FromStory ? "BACK TO THE STORY" : "MAIN MENU", () => { Close(); Party.Leave(); });
        }
        else Add(() => "BACK", Close);
        at = Mathf.Min(at, rows.Count - 1);
    }

    static string StartText()
    {
        if (kind == Kind.MainMenu) return Together ? "CHOOSE A SAVE" : "START";
        if (kind == Kind.Story) return "GO THERE";
        if (Borough != Here) return "GO TO " + Party.NameOf(Borough);
        if (!Versus.Enough) return "WAITING FOR A SECOND PLAYER";
        var late = Late();
        return late == "" ? "START THE MATCH" : asked ? "START WITHOUT WAITING FOR " + late : "START THE MATCH  <size=70%>(NOT READY: " + late + ")</size>";
    }

    static string Late() => string.Join(", ", Coop.Here.Where(s => s != chief && !ready[s.Index]).Select(Hud.Name));

    static void Start()
    {
        var to = Borough;
        switch (kind)
        {
            case Kind.MainMenu when Together:
                Close();
                Core.Instance.UIManager.mainMenu.ShowSaveSlotMenu();
                break;
            case Kind.MainMenu: Close(); Party.Start(to, offer == Offer.Skate); break;
            case Kind.Story: if (Party.CanLeaveStory) { Close(); Party.Go(to); } break;
            case Kind.Party:
                if (to != Here) { Close(); Party.Go(to); }
                else if (!Versus.Enough) break;
                else if (Late() != "" && !asked) asked = true;
                else Versus.Begin();
                break;
        }
    }

    // ---- every frame ----

    public static void Tick()
    {
        if (kind == Kind.None) return;
        if (kind == Kind.MainMenu && (Coop.InStage || !Core.Instance.UIManager.mainMenu) || kind != Kind.MainMenu && !Coop.InStage || !chief.Joined || kind == Kind.Story && !chief.Alive) { Close(); return; }
        if (!Open) { if (root) root.gameObject.SetActive(false); foreach (var t in seats) if (t) Hud.Show(t, false); return; }
        if (kind == Kind.MainMenu) Blocking(true);
        foreach (var s in Coop.Slots)
        {
            if (!s.Joined || Time.frameCount - Math.Max(opened, s.Since) < 3) continue;
            var n = Inputs.Read(s);
            if (s == chief) Lead(n); else if (kind != Kind.Story) Follow(s, n);
            if (kind == Kind.None) return;
            if (kind != Kind.Party || !s.Alive) continue;
            if (n.X1) NextStyle(s);
            if (n.Y1) NextOutfit(s);
        }
        if (Time.frameCount - opened >= 3) Point();
        if (kind != Kind.None) Draw();
    }

    static void Point()
    {
        int i = Pointer.Read(kind == Kind.MainMenu ? LobbyScreen.Rows() : lines.Skip(first).Take(rows.Count).Select(l => (l.rectTransform, l)).ToList(), out int click);
        if (i < 0 || i >= rows.Count) return;
        if (i != at) { at = i; asked = false; Sound(AudioClipID.selectionMove); }
        if (click == 0) return;
        Sound(rows[i].Option ? AudioClipID.selectionMove : AudioClipID.confirm);
        rows[i].Do(rows[i].Option ? click : 1);
    }
    static int first;   // of the lines, where the rows begin

    static void Lead(Inputs.Nav n)
    {
        if (n.Y != 0) { at = (at + n.Y + rows.Count) % rows.Count; asked = false; Sound(AudioClipID.selectionMove); }
        else if (n.X != 0 && rows[at].Option) { Sound(AudioClipID.selectionMove); rows[at].Do(n.X); }
        else if (n.Ok) { Sound(AudioClipID.confirm); rows[at].Do(1); }
        else if (n.Back && kind != Kind.Party) { Sound(AudioClipID.cancel); Close(); }
    }

    static void Follow(Slot s, Inputs.Nav n)
    {
        if (kind == Kind.MainMenu) { if (n.Back) { Sound(AudioClipID.cancel); Coop.Leave(s); } return; }
        if (!s.Alive) return;
        if (n.X != 0) Menu.Change(s, n.X);
        if (n.Ok || n.Back && ready[s.Index]) { ready[s.Index] = n.Ok && !ready[s.Index]; Sound(ready[s.Index] ? AudioClipID.confirm : AudioClipID.cancel); }
    }

    static void Sound(AudioClipID id) => Core.Instance.AudioManager.PlaySfxUI(SfxCollectionID.MenuSfx, id);

    static string Who(Slot s) => s.P ? Mods.NameOf(s.P.character).ToUpper() : "";

    static int OutfitOf(Slot s) => s.Index > 0 ? s.Outfit : Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(s.P.character)?.outfit ?? 0;

    static void NextOutfit(Slot s)
    {
        if (!Rules.Movable(s)) return;
        int was = OutfitOf(s), next = was;
        do next = (next + 1) % 4; while (next != was && !Memory.HasOutfit(s.P.character, next));
        if (next == was) return;
        int prev = Coop.Enter(s.Index);
        try { s.P.SetOutfit(next); } finally { Coop.Exit(prev); }
        if (s.Index > 0) s.Outfit = next;
        else if (Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(s.P.character) is { } g) g.outfit = next;
    }

    static readonly MoveStyle[] styles = { MoveStyle.SKATEBOARD, MoveStyle.INLINE, MoveStyle.BMX };
    static void NextStyle(Slot s)
    {
        if (!Rules.Movable(s)) return;
        var next = styles[(Array.IndexOf(styles, s.P.moveStyleEquipped) + 1) % 3];
        int prev = Coop.Enter(s.Index);
        try { s.P.SwitchToEquippedMovestyle(set: false); s.P.SetCurrentMoveStyleEquipped(next); s.P.SwitchToEquippedMovestyle(set: true); } finally { Coop.Exit(prev); }
        if (s.Index == 0 && Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(s.P.character) is { } g) g.moveStyle = next;
    }

    // ---- what it looks like ----

    static RectTransform root;
    static readonly List<TextMeshProUGUI> lines = new();
    static TextMeshProUGUI text;
    static readonly TextMeshProUGUI[] seats = new TextMeshProUGUI[4];

    static TextMeshProUGUI Line(int i)
    {
        while (lines.Count <= i) lines.Add(Hud.Label(root, 30, TextAlignmentOptions.Center));
        return lines[i];
    }

    /// As the game writes in its menus: "Versus: Score battle", but "Brink Terminal".
    static string Plainly(string s) => s.Contains("-") ? s : string.Join(": ", s.Split(new[] { ": " }, StringSplitOptions.None).Select(x => x.Substring(0, 1) + x.Substring(1).ToLower()));
    static string Titled(string s) => string.Join(" ", s.Split(' ').Select(x => x.Substring(0, 1) + x.Substring(1).ToLower()));

    static string About() => kind == Kind.MainMenu && Together ? "Choose a save as usual. Everybody who has joined is in the borough with you."
        : kind == Kind.MainMenu && offer == Offer.Skate ? "Just skate: every door is open, and there is no story.\nNeeds no save, and changes none." : Versus.RulesOf(Settings.Game.Value)
        + (kind == Kind.Party ? "" : kind == Kind.Story ? "\nYour story is saved first and waits for you. Nothing from the match goes into it." : "\nNeeds no save, and changes none.");

    static void Draw()
    {
        if (kind == Kind.MainMenu)
        {
            if (root) root.gameObject.SetActive(false);
            LobbyScreen.Draw(rows.Select(r => (Plainly(r.Label()), r.Value == null ? null : r.Label() == "BOROUGH" ? Titled(r.Value()) : Plainly(r.Value()))).ToList(), at,
                About(), offer == Offer.Match ? "Up to four writers, one winner" : "One city, up to four writers");
            return;
        }
        if (!root)
        {
            var back = new GameObject("Lobby", typeof(RectTransform)).AddComponent<Image>();
            back.transform.SetParent(Hud.Canvas.transform, false);
            back.raycastTarget = false;
            root = back.rectTransform;
            lines.Clear(); text = null;
        }
        root.gameObject.SetActive(true);
        root.SetAsLastSibling();
        const float width = 860, step = 43;
        float y = -18;
        int n = 0;
        void Put(string s, float size, Color c, float h, float scale = 1)
        {
            var t = Line(n++);
            t.gameObject.SetActive(true);
            if (t.text != s) t.text = s;
            t.fontSize = size; t.color = c;
            Top(t.rectTransform, y, width - 30, h);
            // Long names must not stick out of the box.
            float w = t.GetPreferredValues().x;
            t.rectTransform.localScale = Vector3.one * (Mathf.Min(1, (width - 40) / Mathf.Max(1, w * scale)) * scale);
            y -= h;
        }

        Put(kind == Kind.Story ? "VERSUS MATCH" : Versus.Results.Count > 0 ? "THE MATCH IS OVER" : "VERSUS", 36, Hud.Colors[chief.Index], 54);
        if (kind == Kind.Party && Versus.Results.Count > 0)
        {
            foreach (var r in Versus.Results) Put(r, 28, Color.white, 34);
            if (Versus.Wins.Sum() > 0) Put("MATCHES WON:  " + string.Join("   ", Coop.Here.Select(s => Hud.Name(s) + " " + Versus.Wins[s.Index])), 22, new Color(1, 1, 1, 0.75f), 40);
        }
        first = n;
        for (int i = 0; i < rows.Count; i++) Put(rows[i].Option ? rows[i].Label() + "  < " + rows[i].Value() + " >" : rows[i].Label(), 30, i == at ? Hud.Colors[chief.Index] : Color.white, step, i == at ? 1.07f : 1);

        if (!text) { text = Hud.Label(root, 26, TextAlignmentOptions.Top); text.enableWordWrapping = true; text.color = new Color(1, 1, 1, 0.8f); }
        string about = About();
        if (Hud.HowToJoin() is { } how) about += "\n<color=#FFD41A>" + how + "</color>";
        if (text.text != about) text.text = about;
        text.fontSize = 24;
        y -= 14;
        float high = text.GetPreferredValues(about, width - 60, 1000).y;
        Top(text.rectTransform, y, width - 60, high);
        y -= high + 18;
        for (int i = n; i < lines.Count; i++) lines[i].gameObject.SetActive(false);

        root.GetComponent<Image>().color = new Color(0.04f, 0.04f, 0.06f, 0.93f);
        Hud.At(root, new Rect(0, 0, 1, 1), 0.5f, 0.5f, new Vector2(width, -y));
        for (int i = 0; i < 4; i++) Seat(i);
    }

    static void Top(RectTransform rt, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1);
        rt.sizeDelta = new Vector2(w, h); rt.anchoredPosition = new Vector2(0, y);
    }

    /// In a versus session everybody sees in their own view what they can do.
    static void Seat(int i)
    {
        var s = Coop.Slots[i];
        bool on = kind == Kind.Party && s.Alive && Coop.On;
        if (on && !seats[i]) seats[i] = Hud.Label(Hud.Canvas.transform, 26, TextAlignmentOptions.Center);
        if (!seats[i]) return;
        string t = null;
        if (on)
        {
            t = $"{Hud.Name(s)} · {Who(s)} · {OutfitOf(s) + 1}\n<size=75%>" + (s == chief ? "Y: OUTFIT   X: STYLE" : "LEFT/RIGHT: CHARACTER   Y: OUTFIT   X: STYLE") + "</size>";
            if (s != chief) t += ready[i] ? "\n<b>READY</b>" : "\nPRESS A WHEN YOU ARE READY";
            if (seats[i].text != t) { seats[i].text = t; Hud.Back(seats[i]); }
            seats[i].color = Hud.Colors[i];
            var view = Views.RectOf(s);
            Hud.At(seats[i].rectTransform, view, 0.5f, view.y > 0 || view.height == 1 ? 0.9f : 0.11f, new Vector2(900, 120));
        }
        Hud.Show(seats[i], on);
    }
}

/// "Back" belongs to the lobby while it is open.
[HarmonyPatch(typeof(MenuNavigationController), "OnPressedBackButton")]
static class BackInTheLobby { static bool Prefix() => !Lobby.InMainMenu && !Menu.Blocks(0); }

class SameFade : MonoBehaviour
{
    public TextMeshProUGUI From, To;
    void LateUpdate() { if (From && To && To.color.a != From.color.a) { var c = To.color; c.a = From.color.a; To.color = c; } }
}
