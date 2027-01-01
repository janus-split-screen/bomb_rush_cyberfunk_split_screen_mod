using System.Collections.Generic;
using System.Linq;
using Reptile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// What the game's own display has no place for: who is down or waiting, how to join, the line between the views.
/// Written in the game's lettering.
static class Hud
{
    public static readonly Color[] Colors = { new(1f, 0.83f, 0.1f), new(0.2f, 0.85f, 1f), new(1f, 0.35f, 0.65f), new(0.5f, 1f, 0.35f) };
    static readonly TextMeshProUGUI[] big = new TextMeshProUGUI[4], tag = new TextMeshProUGUI[4];
    static TextMeshProUGUI hint;
    static readonly Image[] lines = new Image[2];
    static Canvas canvas;
    static float hintUntil;

    public static string Name(Slot s) => Launch.NameOf(s.Index)?.ToUpper() ?? "P" + (s.Index + 1);

    public static string Tinted(Slot s) => "<color=#" + ColorUtility.ToHtmlStringRGB(Colors[s.Index]) + ">" + Name(s) + "</color>";

    public static Canvas Canvas
    {
        get
        {
            if (canvas) return canvas;
            var go = new GameObject("SplitScreenCanvas", typeof(Canvas), typeof(CanvasScaler));
            Object.DontDestroyOnLoad(go);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var cs = go.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920, 1080);
            cs.matchWidthOrHeight = 1;
            return canvas;
        }
    }

    public static TextMeshProUGUI Label(Transform parent, float size, TextAlignmentOptions align)
    {
        var like = Core.Instance.UIManager.gameplay ? Core.Instance.UIManager.gameplay.trickNameLabel : null;
        var t = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false);
        // The main menu has that lettering only after a borough was loaded; until then it is that of its headline.
        if (!like && Core.Instance.UIManager.mainMenu) like = Core.Instance.UIManager.mainMenu.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(x => x.name == "MenuHeaderText");
        if (like) { t.font = like.font; t.fontSharedMaterial = like.fontSharedMaterial; }
        t.fontSize = size; t.alignment = align; t.raycastTarget = false; t.enableWordWrapping = false;
        return t;
    }

    /// A dark strip behind a text, so that it can be read on anything.
    public static void Back(TextMeshProUGUI t)
    {
        var name = "Back of " + t.GetInstanceID();
        var old = t.transform.parent.Find(name);
        var img = old ? old.GetComponent<Image>() : new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        if (!old)
        {
            img.transform.SetParent(t.transform.parent, false);
            img.transform.SetSiblingIndex(t.transform.GetSiblingIndex());
            img.color = new Color(0, 0, 0, 0.62f); img.raycastTarget = false;
            backs[t] = img.rectTransform;
        }
        t.ForceMeshUpdate();
        img.rectTransform.sizeDelta = new Vector2(t.preferredWidth + 36, t.preferredHeight + 14);
    }
    static readonly Dictionary<TextMeshProUGUI, RectTransform> backs = new();

    /// Smaller if it is too wide for the view.
    public static void Fit(TextMeshProUGUI t, float width, float scale = 1)
    {
        if (!backs.TryGetValue(t, out var b) || !b) return;
        t.rectTransform.localScale = b.localScale = Vector3.one * Mathf.Min(scale, width / Mathf.Max(1, b.sizeDelta.x));
    }

    public static void Show(TextMeshProUGUI t, bool on)
    {
        t.gameObject.SetActive(on);
        if (!backs.TryGetValue(t, out var b) || !b) return;
        b.gameObject.SetActive(on);
        b.anchorMin = b.anchorMax = t.rectTransform.anchorMin;
        b.anchoredPosition = t.rectTransform.anchoredPosition;
    }

    /// Puts something at a place in somebody's view: 0,0 bottom left, 1,1 top right.
    public static void At(RectTransform rt, Rect view, float x, float y, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(view.x + view.width * x, view.y + view.height * y);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
    }

    public static void Forget() { hintUntil = 0; arrived = -1; }

    public static void Tick()
    {
        if (Core.Instance == null || Core.Instance.UIManager == null) return;
        bool stage = Coop.InStage && !Core.Instance.BaseModule.IsInGamePaused && !Core.Instance.UIManager.Overlay.IsShowingLoadingScreen;
        if (!stage && !canvas) return;
        bool split = stage && Coop.On && !Views.WholeScreen;
        for (int i = 0; i < 4; i++)
        {
            var s = Coop.Slots[i];
            string text = split && s.Alive ? Text(s) : null;
            if (text != null && !big[i]) big[i] = Label(Canvas.transform, 34, TextAlignmentOptions.Center);
            if (!big[i]) continue;
            Show(big[i], text != null);
            if (text == null) continue;
            if (big[i].text != text) { big[i].text = text; Back(big[i]); }
            big[i].color = Colors[i];
            At(big[i].rectTransform, Views.RectOf(s), 0.5f, 0.3f, new Vector2(900, 120));
        }
        Lines(split);
        VersusHud.Tick(split);
        bool paused = Coop.InStage && Core.Instance.BaseModule.IsInGamePaused && Settings.JoinHint.Value;
        string h = stage && !Views.WholeScreen ? Hint() : paused ? HowToJoin() : null;
        if (h != null && !hint) hint = Label(Canvas.transform, 26, TextAlignmentOptions.Center);
        if (!hint) return;
        Show(hint, h != null);
        if (h != null) { if (hint.text != h) { hint.text = h; Back(hint); } // In the pause menu: right of "quit".
            At(hint.rectTransform, paused ? new Rect(0.43f, 0, 0.57f, 1) : new Rect(0, 0, 1, 1), 0.5f, paused ? 0.055f : 0.05f, new Vector2(1600, 40)); Fit(hint, ((RectTransform)Canvas.transform).rect.width * (paused ? 0.55f : 1) - 40); }
    }

    static string Text(Slot s)
    {
        if (Party.On && s.P.IsDead()) return "BACK IN " + Mathf.CeilToInt(Mathf.Max(0, s.Down));
        if (s.P.IsDead())
        {
            if (s.Help > 0.1f) return "GETTING UP " + Mathf.RoundToInt(Mathf.Clamp01(s.Help / Rules.HelpTime) * 100) + "%";
            return "KNOCKED OUT\n<size=70%>A partner next to you can help" + (Settings.GetUpAfter.Value > 0 ? " · " + Mathf.CeilToInt(Mathf.Max(0, s.Down)) : "") + "</size>";
        }
        if (s.Exit)
        {
            var others = Coop.Here.Where(o => o != s && Rules.Up(o) && o.Exit != s.Exit).Select(Name);
            return "WAITING FOR " + string.Join(", ", others) + "\n<size=70%>" + Button(s, 65) + " goes back</size>";
        }
        if (Inputs.Lost(s)) return "CONTROLLER DISCONNECTED";
        if (Party.On) return null;
        var fallen = Coop.Here.FirstOrDefault(o => o != s && o.P.IsDead());
        if (fallen != null) return "<size=70%>" + Name(fallen) + " IS DOWN · " + Mathf.RoundToInt((fallen.P.tf.position - s.P.tf.position).magnitude) + " M</size>";
        var waiting = Coop.Here.FirstOrDefault(o => o != s && o.Exit);
        if (waiting != null && Core.Instance.Localizer != null)
            return "<size=70%>" + Name(waiting) + " IS WAITING AT THE EXIT TO " + Core.Instance.Localizer.GetStageName(waiting.Exit.GetStageToLoad()).ToUpper() + "</size>";
        return null;
    }

    static string Button(Slot s, int action)
    {
        var r = Inputs.Rewired(s.Index);
        var m = Inputs.Pad(s) != null ? r.controllers.maps.GetFirstElementMapWithAction(Inputs.Pad(s), action, true) : r.controllers.maps.GetFirstElementMapWithAction(action, true);
        return m == null ? "B" : m.elementIdentifierName;
    }

    /// Shown for a while when a free controller is there, then out of the way.
    static string Hint()
    {
        if (Launch.Missing is { } m) return m;
        if (!Settings.JoinHint.Value || Coop.Count >= 4 || Menu.Open) return null;
        if (arrived < 0) arrived = Time.realtimeSinceStartup;
        bool free = Inputs.Free.Any();
        if (!free) hintUntil = 0;
        else if (hintUntil == 0) hintUntil = Time.realtimeSinceStartup + 12;
        if (free && Time.realtimeSinceStartup < hintUntil || Coop.Count == 1 && Time.realtimeSinceStartup < arrived + 12)
            return HowToJoin() + (Coop.Count == 1 ? "\n<size=85%>MORE ABOUT PLAYING TOGETHER: PRESS START, THEN SPLIT SCREEN</size>" : "");
        return null;
    }
    static float arrived = -1;

    /// What has to be done for one more player, as things are now. Null: all four are here.
    public static string HowToJoin()
    {
        if (Coop.Count >= 4) return null;
        if (Inputs.Free.Any()) return "ADD A PLAYER: PRESS START ON ANOTHER CONTROLLER";
        string s = "ADD A PLAYER: CONNECT ANOTHER CONTROLLER AND PRESS START ON IT";
        return Coop.Count == 1 && Inputs.Pad(Coop.Main) != null ? s + "\nONLY ONE? PLAYER 1 CAN USE THE KEYBOARD: SEE OPTIONS" : s;
    }

    static void Lines(bool on)
    {
        int n = on && Settings.Divider.Value && !Core.Instance.UIManager.IsShowingAnyMenu ? Coop.Here.Count() : 0;
        for (int i = 0; i < 2; i++)
        {
            bool side = i == 0; // 0: up and down between left and right
            bool show = n > 2 || n == 2 && side == (Settings.TwoPlayers.Value == Layout.SideBySide);
            if (show && !lines[i])
            {
                lines[i] = new GameObject("Line", typeof(RectTransform)).AddComponent<Image>();
                lines[i].transform.SetParent(Canvas.transform, false);
                lines[i].transform.SetAsFirstSibling();
                lines[i].color = Color.black; lines[i].raycastTarget = false;
                var rt = lines[i].rectTransform;
                rt.anchorMin = side ? new Vector2(0.5f, 0) : new Vector2(0, 0.5f);
                rt.anchorMax = side ? new Vector2(0.5f, 1) : new Vector2(1, 0.5f);
                rt.sizeDelta = side ? new Vector2(6, 0) : new Vector2(0, 6);
                rt.anchoredPosition = Vector2.zero;
            }
            // With three the upper view is undivided.
            if (side && lines[i]) lines[i].rectTransform.anchorMax = new Vector2(0.5f, n == 3 ? 0.5f : 1);
            if (lines[i]) lines[i].gameObject.SetActive(show);
        }
    }
}
