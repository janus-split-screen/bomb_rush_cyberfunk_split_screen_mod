using System;
using System.Collections.Generic;
using System.Linq;
using Reptile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// The lobby in the main menu, made like the game's own menus and from their parts: the swirl with the title, cream panels,
/// the orange lettering that grows when chosen, and "back" below the panel. A brain for every seat.
static class LobbyScreen
{
    static readonly Color Ground = Hex(0xDFDEC0), Cream = Hex(0xEBE8CA), Orange = Hex(0xFE8900), Ink = Hex(0x151513);
    const float Step = 62, Bottom = 131, Row = 560, Values = 1130;

    class Line { public TextMeshProUGUI Label, Value; }
    class Seat { public Image Panel, Brain, Chip; public TextMeshProUGUI Number, Name, About; }

    static RectTransform root, column, seats, panel;
    static CanvasGroup words;
    static RectTransform box;
    static Image[] stripes;
    static readonly List<Line> lines = new();
    static readonly Seat[] seat = new Seat[4];
    static TextMeshProUGUI rules, hint, dots;
    static TextMeshProMenuButtonFont lettering;
    static TextMeshProUGUI plain;
    static float since, chosen;
    static int at = -1;

    static Color Hex(int c) => new((c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);

    public static void Close()
    {
        if (root) UnityEngine.Object.Destroy(root.gameObject);
        root = null; lines.Clear(); at = -1;
    }

    public static List<(RectTransform, TextMeshProUGUI)> Rows() => lines.Select(l => (l.Label.rectTransform, l.Value)).ToList();

    /// The last row is "back" and stands below the panel, as in the other menus.
    public static void Draw(List<(string Label, string Value)> rows, int now, string about, string under)
    {
        if (!root) Build();
        root.SetAsLastSibling();
        if (now != at) { at = now; chosen = Time.unscaledTime; }

        int inside = rows.Count - 1;
        float high = inside * Step + 26;
        Put(box, 458, Bottom, 1830, Bottom + high);
        for (int i = 0; i < 2; i++) Put(stripes[i].rectTransform, 492 + i * 24, Bottom, 497 + i * 24, Bottom + high);
        for (int i = 0; i < rows.Count || i < lines.Count; i++)
        {
            if (i == lines.Count) lines.Add(new Line { Label = Letters(panel, 41), Value = Plain(panel, 38, TextAlignmentOptions.Left) });
            var l = lines[i];
            bool on = i < rows.Count;
            l.Label.gameObject.SetActive(on); l.Value.gameObject.SetActive(on && rows[i].Value != null);
            if (!on) continue;
            float y = i == inside ? 36 : Bottom + high - 16 - (i + 1) * Step + 6;
            Put(l.Label.rectTransform, Row, y, 1800, y + 56); Put(l.Value.rectTransform, Values, y, 1810, y + 56);
            bool here = i == now;
            string s = rows[i].Label;
            // The last letter of what is chosen is drawn out.
            if (here && s != "") s += new string(s[s.Length - 1], Mathf.Clamp((int)((Time.unscaledTime - chosen) / 0.1f), 0, 2));
            Write(l.Label, s);
            var font = here ? lettering.highlightedFont : lettering.defaultFont;
            if (l.Label.font != font.FontAsset) { l.Label.font = font.FontAsset; l.Label.fontSharedMaterial = font.FontMaterial; }
            l.Label.color = here ? Color.white : Orange;
            if (rows[i].Value != null) Write(l.Value, here ? "<color=#FE8900><</color>  " + rows[i].Value + "  <color=#FE8900>></color>" : rows[i].Value);
        }
        Put(hint.rectTransform, 520, Bottom + high + 2, 1800, Bottom + high + 40);
        Write(hint, under);
        Put(rules.rectTransform, 520, Bottom + high + 46, 1860, 660);
        Write(rules, about);
        Write(dots, Coop.Slots.Count(s => s.Joined).ToString("000"));
        for (int i = 0; i < 4; i++) Show(i);

        // Everything comes in from its side.
        float k = Mathf.Clamp01((Time.unscaledTime - since) / 0.4f), off = (1 - k) * (1 - k) * (1 - k);
        column.anchoredPosition = new Vector2(0, -1090 * off);
        seats.anchoredPosition = new Vector2(0, 420 * off);
        panel.anchoredPosition = new Vector2(1500 * off, 0);
        words.alpha = Mathf.Clamp01(k * 2 - 1);
    }

    static void Show(int i)
    {
        var s = Coop.Slots[i];
        var c = seat[i];
        bool last = i > 0 && !Coop.Slots[i - 1].Joined;
        c.Panel.color = s.Joined ? Cream : new Color(Cream.r, Cream.g, Cream.b, 0.45f);
        c.Brain.color = s.Joined ? Hud.Colors[i] : new Color(1, 1, 1, 0.5f);
        c.Chip.color = s.Joined ? Hud.Colors[i] : Cream;
        c.Number.color = new Color(Ink.r, Ink.g, Ink.b, s.Joined ? 1 : 0.35f);
        string name, about;
        if (s.Joined)
        {
            var pad = Inputs.Pad(s);
            name = Launch.NameOf(i) ?? "Player " + (i + 1);
            about = (pad != null ? pad.name : i == 0 ? "Keyboard and mouse" : "Controller disconnected") + "\n<color=#8A8770>" + (i == 0 ? "Chooses" : "B: leave") + "</color>";
        }
        else if (last) name = about = "";
        else if (Inputs.Free.Any()) { name = "Press start"; about = "on another controller to join"; }
        else { name = "Free"; about = i == 1 && Inputs.Pad(Coop.Main) != null ? "Connect a controller, press Start.\nOnly one? Player 1: keyboard" : "Connect a controller\nand press Start on it"; }
        Write(c.Name, name); Write(c.About, about);
        c.Name.color = s.Joined ? Orange : new Color(Orange.r, Orange.g, Orange.b, 0.75f);
        float w = c.Name.GetPreferredValues().x;
        c.Name.rectTransform.localScale = Vector3.one * Mathf.Min(1, 300 / Mathf.Max(1, w));
    }

    // ---- building it ----

    static void Build()
    {
        Close();
        since = Time.unscaledTime;
        var menu = Core.Instance.UIManager.mainMenu;
        var texts = menu.GetComponentsInChildren<TextMeshProUGUI>(true);
        TextMeshProUGUI Like(string name) => texts.FirstOrDefault(x => x.name == name);
        lettering = menu.GetComponentInChildren<TextMeshProMenuButtonFont>(true);
        plain = Like("VersionText");

        root = New<Image>("LobbyScreen", Hud.Canvas.transform).rectTransform;
        root.GetComponent<Image>().color = Ground;
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.sizeDelta = Vector2.zero;
        var page = new GameObject("Page", typeof(RectTransform)).GetComponent<RectTransform>();
        page.SetParent(root, false); page.sizeDelta = new Vector2(1920, 1080);
        column = Group("Column", page); seats = Group("Seats", page); panel = Group("Panel", page);
        words = Group("Words", page).gameObject.AddComponent<CanvasGroup>();

        // The column with the swirl. The title stands between its two parts.
        Put(Round(column, Cream).rectTransform, 40, -60, 458, 1140);
        var mat = new Material(Find<Material>("SaveSlotMenuSwirl") ?? Find<Material>("MainMenuBackgroundSwirl"));
        mat.SetFloat("_PaletteIndex", Palette);
        foreach (var (name, y0, y1) in new[] { ("SaveSlotMenuBottomSwirl", 0f, 978f), ("SaveSlotMenuTopSwirl", 1024f, 1080f) })
        {
            var swirl = New<Image>(name, column);
            swirl.sprite = Find<Sprite>(name); swirl.material = mat;
            Put(swirl.rectTransform, 60, y0, 440, y1);
        }
        var title = Copy(Like("MenuHeaderText"), column, 40, TextAlignmentOptions.Right);
        title.text = "Split screen"; title.color = Color.black;
        Put(title.rectTransform, 60, 978, 436, 1026);

        var square = New<Image>("Box", panel); square.color = Cream; square.sprite = RightRound(); square.type = Image.Type.Sliced;
        box = square.rectTransform;
        stripes = new[] { New<Image>("Stripe", panel), New<Image>("Stripe", panel) };
        foreach (var s in stripes) s.color = Ground;

        // Takes only the outline from a picture, so that it can have any colour.
        var white = new Material(Shader.Find("GUI/Text Shader"));
        for (int i = 0; i < 4; i++)
        {
            var g = Group("Seat", seats);
            float x = 500 + i * 345;
            var c = seat[i] = new Seat { Panel = Round(g, Cream), Brain = New<Image>("Brain", g), Chip = Round(g, Cream) };
            Put(c.Panel.rectTransform, x, 690, x + 325, 1000);
            Put(c.Chip.rectTransform, x + 14, 942, x + 58, 986);
            c.Number = Plain(g, 30, TextAlignmentOptions.Center); c.Number.text = (i + 1).ToString();
            Put(c.Number.rectTransform, x + 14, 942, x + 58, 986);
            c.Brain.sprite = Find<Sprite>("MainMenuBrain"); c.Brain.material = white;
            Put(c.Brain.rectTransform, x + 110, 852, x + 215, 978);
            c.Name = Letters(g, 34); c.Name.alignment = TextAlignmentOptions.Center; c.Name.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            c.Name.rectTransform.sizeDelta = new Vector2(325, 50); c.Name.rectTransform.anchorMin = c.Name.rectTransform.anchorMax = Vector2.zero;
            c.Name.rectTransform.anchoredPosition = new Vector2(x + 162, 812);
            c.About = Plain(g, 21, TextAlignmentOptions.Top); c.About.enableWordWrapping = true;
            Put(c.About.rectTransform, x + 12, 696, x + 313, 778);
        }

        rules = Plain(words.transform, 30, TextAlignmentOptions.BottomLeft); rules.enableWordWrapping = true;
        hint = Copy(plain, words.transform, 27, TextAlignmentOptions.Left); hint.color = Orange;
        dots = Copy(Like("NumbersRightCornerText"), words.transform, 53, TextAlignmentOptions.Right); dots.color = Cream;
        Put(dots.rectTransform, 1600, 1014, 1860, 1066);
    }

    const float Palette = 0.5f;

    static T New<T>(string name, Transform parent) where T : Graphic
    {
        var g = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
        g.transform.SetParent(parent, false); g.raycastTarget = false;
        return g;
    }
    static RectTransform Group(string name, Transform parent)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.sizeDelta = Vector2.zero;
        return rt;
    }
    static TextMeshProUGUI Copy(TextMeshProUGUI like, Transform parent, float size, TextAlignmentOptions align)
    {
        var t = New<TextMeshProUGUI>("Text", parent);
        if (like) { t.font = like.font; t.fontSharedMaterial = like.fontSharedMaterial; t.fontStyle = like.fontStyle; t.characterSpacing = like.characterSpacing; }
        t.fontSize = size; t.alignment = align; t.enableWordWrapping = false;
        return t;
    }
    /// The lettering of the options, without the outline.
    static TextMeshProUGUI Plain(Transform parent, float size, TextAlignmentOptions align)
    {
        var t = Copy(plain, parent, size, align);
        t.fontSharedMaterial = t.font.material; t.fontStyle = FontStyles.Normal; t.color = Ink;
        return t;
    }
    static TextMeshProUGUI Letters(Transform parent, float size)
    {
        var t = Copy(lettering.textMesh, parent, size, TextAlignmentOptions.Left);
        t.font = lettering.defaultFont.FontAsset; t.fontSharedMaterial = lettering.defaultFont.FontMaterial; t.color = Orange;
        return t;
    }
    static void Write(TextMeshProUGUI t, string s) { if (t.text != s) t.text = s; }

    /// From the lower left corner of a screen of 1920 x 1080.
    static void Put(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(x0, y0); rt.sizeDelta = new Vector2(x1 - x0, y1 - y0);
    }

    static T Find<T>(string name) where T : UnityEngine.Object => Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(x => x.name == name);

    // ---- shapes ----

    static Sprite all, right;
    static Image Round(Transform parent, Color c)
    {
        var i = New<Image>("Round", parent);
        i.sprite = all ? all : all = Corners(true); i.type = Image.Type.Sliced; i.color = c;
        return i;
    }
    static Sprite RightRound() => right ? right : right = Corners(false);
    /// A white tile with round corners, to be stretched in the middle.
    static Sprite Corners(bool left)
    {
        const int n = 64, r = 30;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(0, x + 0.5f - (n - r), left ? r - x - 0.5f : 0), dy = Mathf.Max(0, y + 0.5f - (n - r), r - y - 0.5f);
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f)));
            }
        t.Apply();
        UnityEngine.Object.DontDestroyOnLoad(t);
        return Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one / 2, 100, 0, SpriteMeshType.FullRect, Vector4.one * r);
    }
}
