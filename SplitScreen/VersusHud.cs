using TMPro;
using UnityEngine;

namespace SplitScreen;

/// The clock and everybody's score at the top of each view, what has just happened and the last seconds in large letters,
/// and a line for each player about what to do now.
static class VersusHud
{
    static readonly TextMeshProUGUI[] board = new TextMeshProUGUI[4], news = new TextMeshProUGUI[4], number = new TextMeshProUGUI[4], advice = new TextMeshProUGUI[4];
    static string said, toOne, count;
    static Slot one;
    static float since, until, counting;
    static readonly string[] told = new string[4];
    static readonly float[] telling = new float[4];
    public static bool Hold;

    /// News for everybody; whoever it is about can be told in other words.
    public static void Say(string text, float seconds, Slot who = null, string toThem = null)
    {
        if (said != text) since = Time.realtimeSinceStartup;
        said = text; one = who; toOne = toThem; until = Time.realtimeSinceStartup + seconds;
    }
    /// These two are said again every frame for as long as they hold.
    public static void Ticker(string text) { count = text; counting = Time.realtimeSinceStartup + 0.15f; }
    public static void Tell(Slot s, string text) { told[s.Index] = text; telling[s.Index] = Time.realtimeSinceStartup + 0.15f; }
    public static void Forget() { said = count = null; Hold = false; }

    public static void Tick(bool split)
    {
        float now = Time.realtimeSinceStartup;
        bool on = split && Versus.Running, loud = split && Party.On && said != null && now < until, last = on && count != null && now < counting;
        string top = on ? Versus.Top() : "", text = on ? (top == "" ? "" : "<size=135%>" + top + "</size>\n") + Versus.Board() : "";
        // News jump at you.
        float pop = 1 + 0.5f * Mathf.Clamp01(1 - (now - since) / 0.18f);
        for (int i = 0; i < 4; i++)
        {
            var s = Coop.Slots[i];
            bool see = s.Alive && !Menu.Shows(i);
            Line(ref board[i], on && see, text, 26, s, 0.92f);
            Line(ref advice[i], on && see && told[i] != null && now < telling[i], told[i], 22, s, 0.795f);
            Line(ref news[i], loud && see, s == one && toOne != null ? toOne : said, 48, s, 0.685f, pop);
            Line(ref number[i], last && see, count, 80, s, 0.53f);
            if (news[i]) news[i].color = s == one && toOne != null ? Hud.Colors[i] : Color.white;
        }
    }

    static void Line(ref TextMeshProUGUI t, bool on, string text, float size, Slot s, float y, float scale = 1)
    {
        if (on && !t) { t = Hud.Label(Hud.Canvas.transform, size, TextAlignmentOptions.Center); t.color = Color.white; }
        if (!t) return;
        if (!on) { Hud.Show(t, false); return; }
        if (t.text != text) { t.text = text; Hud.Back(t); }
        var view = Views.RectOf(s);
        Hud.At(t.rectTransform, view, 0.5f, y, new Vector2(900, 100));
        Hud.Fit(t, view.width * ((RectTransform)Hud.Canvas.transform).rect.width - 60, scale);
        Hud.Show(t, true);
    }
}
