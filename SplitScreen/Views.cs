using System.Collections.Generic;
using System.Linq;
using Reptile;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// Who sees what: the parts of the screen, and everything that is drawn flat on top of them.
static class Views
{
    public static bool Dirty;

    static Rect RectFor(int i, int n)
    {
        if (n <= 1) return new Rect(0, 0, 1, 1);
        if (n == 2)
            return Settings.TwoPlayers.Value == Layout.SideBySide ? new Rect(i * 0.5f, 0, 0.5f, 1) : new Rect(0, i == 0 ? 0.5f : 0, 1, 0.5f);
        return new Rect(i % 2 * 0.5f, i < 2 ? 0.5f : 0, 0.5f, 0.5f);
    }

    /// A player's part of the screen. Seats are filled in order; somebody leaving moves the others up.
    public static Rect RectOf(Slot s)
    {
        if (!Coop.On) return new Rect(0, 0, 1, 1);
        // Asked for dozens of times a frame, and it changes only when somebody comes or goes or an option is changed.
        int now = 1 | (int)Settings.TwoPlayers.Value << 8 | (int)Settings.WidePlayer.Value << 12;
        for (int i = 0; i < 4; i++) if (Coop.Slots[i].Alive) now |= 2 << i;
        if (now != known) { known = now; for (int i = 0; i < 4; i++) rects[i] = Divide(Coop.Slots[i]); }
        return rects[s.Index];
    }
    static readonly Rect[] rects = new Rect[4];
    static int known;

    static Rect Divide(Slot s)
    {
        var here = Coop.Here.ToList();
        if (here.Count != 3) return RectFor(here.IndexOf(s), here.Count);
        // Three: one has the upper half, the other two share the lower one.
        var wide = here.FirstOrDefault(o => o.Index == (int)Settings.WidePlayer.Value) ?? here[0];
        if (s == wide) return new Rect(0, 0.5f, 1, 0.5f);
        here.Remove(wide);
        return new Rect(here.IndexOf(s) * 0.5f, 0, 0.5f, 0.5f);
    }

    static float Scale(Rect r) => !Coop.On ? 1 : r.width < 1 && r.height < 1 ? Mathf.Min(0.55f, Settings.HudScale.Value) : Settings.HudScale.Value;

    // ---- panels: a rectangle in a canvas that stands in for the whole canvas ----

    class Panel { public Slot Slot; public RectTransform Rt; public RectTransform Canvas; public bool WholeWhenAlone; }
    static readonly List<Panel> panels = new();

    static RectTransform NewPanel(Slot s, Transform canvas, string name)
    {
        var rt = new GameObject(name + (s.Index + 1), typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(canvas, false);
        panels.Add(new Panel { Slot = s, Rt = rt, Canvas = (RectTransform)canvas });
        return rt;
    }

    static void Place(Panel p)
    {
        Rect r = RectOf(p.Slot);
        float s = Scale(r);
        var size = p.Canvas.rect.size;
        p.Rt.anchorMin = p.Rt.anchorMax = p.Rt.pivot = new Vector2(0.5f, 0.5f);
        p.Rt.anchoredPosition = new Vector2((r.center.x - 0.5f) * size.x, (r.center.y - 0.5f) * size.y);
        p.Rt.sizeDelta = new Vector2(r.width * size.x / s, r.height * size.y / s);
        p.Rt.localScale = new Vector3(s, s, 1);
        if (hud.TryGetValue(p.Slot, out var mine) && mine == p.Rt && p.Slot.Ui) Pin(p.Slot.Ui, p.Rt.sizeDelta);
    }

    class Group { public Vector2 Min, Max, From, To; public float For; }
    static readonly Dictionary<RectTransform, Group> groups = new();

    /// The groups of the score display are as high as a part of the screen, but what is in them is made for 16:9.
    /// In a tall view they keep the height they have there, and stay at the edge they belong to.
    static void Pin(GameplayUI ui, Vector2 size)
    {
        float h0 = size.x * 9 / 16, h = size.y > h0 * 1.15f ? size.y : 0;
        foreach (RectTransform rt in ui.gameplayScreen)
        {
            if (rt == ui.healthBarGroup) continue;
            if (!groups.TryGetValue(rt, out var g))
                groups[rt] = g = new Group { Min = rt.anchorMin, Max = rt.anchorMax, From = rt.offsetMin, To = rt.offsetMax };
            if (g.For == h || g.Min.y == g.Max.y || g.Max.y - g.Min.y > 0.9f) continue;
            g.For = h;
            float mid = (g.Min.y + g.Max.y) / 2, edge = h == 0 ? 0 : mid > 0.6f ? 1 : mid < 0.4f ? 0 : 0.5f;
            rt.anchorMin = h == 0 ? g.Min : new Vector2(g.Min.x, edge);
            rt.anchorMax = h == 0 ? g.Max : new Vector2(g.Max.x, edge);
            rt.offsetMin = h == 0 ? g.From : new Vector2(g.From.x, (g.Min.y - edge) * h0 + g.From.y);
            rt.offsetMax = h == 0 ? g.To : new Vector2(g.To.x, (g.Max.y - edge) * h0 + g.To.y);
        }
    }

    static readonly Dictionary<Slot, RectTransform> hud = new();

    /// Player 1's score display moves into a panel; the others get a copy of it in theirs.
    public static void Create(Slot s)
    {
        if (hud.ContainsKey(s)) return;
        var ui = Core.Instance.UIManager;
        var main = Coop.Main;
        var root = ui.canvas.transform;
        var panel = NewPanel(s, root, "SplitScreenHud");
        hud[s] = panel;
        if (s == main)
        {
            panel.SetSiblingIndex(main.Ui.transform.GetSiblingIndex());
            main.Ui.transform.SetParent(panel, false);
            main.Dance.transform.SetParent(panel, false);
            // The close-up at the end of a painting isn't inside the score display: left where it is, it fills the screen.
            main.Ui.closeUp.transform.SetParent(panel, false);
        }
        else
        {
            panel.SetSiblingIndex(hud[main].GetSiblingIndex() + 1);
            Pin(main.Ui, new Vector2(16, 9));
            s.Ui = Object.Instantiate(main.Ui.gameObject, panel, false).GetComponent<GameplayUI>();
            s.Ui.name = main.Ui.name;
            s.Ui.assignedPlayer = null;
            s.Ui.Init();
            s.Ui.currentTrickTransform.anchoredPosition = main.P.currentTrickUIStartPos;
            s.Ui.healthBarGroup.anchoredPosition = main.P.healthBarStartPos;
            s.Ui.scoreCalcLabel.fontSize = main.P.originalFontSize;
            s.Ui.chargeBar.material = new Material(s.Ui.chargeBar.material);
            s.Ui.closeUp = Object.Instantiate(main.Ui.closeUp.gameObject, panel, false).GetComponent<RawImage>();
            // Parts that are hidden haven't started yet, and the game writes to them all the same.
            foreach (var b in s.Ui.GetComponentsInChildren<UIButtonGlyphComponent>(true)) { b.gameInput = Core.Instance.GameInput; b.uIManager = ui; }
            s.Ui.gameObject.SetActive(true);
            s.Ui.gameplayScreen.gameObject.SetActive(true);
            s.Dance = Object.Instantiate(main.Dance.gameObject, panel, false).GetComponent<DanceAbilityUI>();
            s.Dance.Init(Core.Instance.GameInput, Core.Instance.SaveManager.CurrentSaveSlot);
        }
        Wheel(s, true);
        // Fades and bars that concern one player only.
        var whole = ui.effects == null || s.Effects ? null : Whole;
        s.Effects = Object.Instantiate(whole.gameObject, panel, false).GetComponent<EffectsUI>();
        s.Effects.fullScreenFade = Object.Instantiate(whole.fullScreenFade.gameObject, panel, false).GetComponent<Image>();
        // The bars sit around a 16:9 picture, which in a tall view would leave them in the middle of it.
        foreach (var fit in s.Effects.GetComponentsInChildren<AspectRatioFitter>(true))
        {
            var rt = (RectTransform)fit.transform;
            fit.enabled = false;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.anchoredPosition = rt.sizeDelta = Vector2.zero;
        }
        s.Effects.Init();
        panel.gameObject.AddComponent<RectMask2D>();
        Place(panels.Last(p => p.Rt == panel));
    }

    static Material swirl;

    /// The dance wheel's moving pattern can't be cut off at the edge of a view. A split screen has the player's colour there.
    static void Wheel(Slot s, bool split)
    {
        if (!s.Dance) return;
        bool moved = false;
        foreach (var img in s.Dance.GetComponentsInChildren<Image>(true))
        {
            if (!img.name.EndsWith("Swirl")) continue;
            if (split && img.material != img.defaultMaterial) { swirl = img.material; moved = true; }
            if (!split && img.material == img.defaultMaterial) moved = true;
            if (split || swirl) img.material = split ? null : swirl;
            img.color = split ? Hud.Colors[s.Index] : Color.white;
        }
        if (!moved) return;
        foreach (var t in s.Dance.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true))
        {
            if (!t.name.Contains("Confirm") && !t.name.Contains("Cancel")) continue;
            var by = new Vector2(split ? 0.14f : -0.14f, 0);
            t.rectTransform.anchorMin += by; t.rectTransform.anchorMax += by;
        }
    }

    static EffectsUI whole;
    static EffectsUI Whole => whole ? whole : whole = Core.Instance.UIManager.effects;

    /// The phone draws on canvases of its own: their contents go into panels too.
    public static void WrapPhone(Slot s)
    {
        var phone = s.P.phone;
        foreach (var canvas in new[] { phone.dynamicGameplayScreen.parent, phone.openPhoneCanvas.transform, phone.closedPhoneCanvas.transform })
        {
            if (canvas.name.StartsWith("SplitScreen")) continue;
            if (canvas.childCount == 1 && canvas.GetChild(0).name.StartsWith("SplitScreen")) continue;
            var kids = canvas.Cast<Transform>().ToList();
            var panel = NewPanel(s, canvas, "SplitScreenPhone");
            foreach (var k in kids) k.SetParent(panel, false);
            panel.gameObject.AddComponent<RectMask2D>();
            Place(panels.Last());
        }
    }

    public static void Remove(Slot s)
    {
        if (hud.TryGetValue(s, out var rt) && rt) Object.DestroyImmediate(rt.gameObject);
        hud.Remove(s);
        panels.RemoveAll(p => p.Slot == s || !p.Rt);
        Dirty = true;
    }

    /// Alone again: the whole screen for player 1.
    public static void Single()
    {
        foreach (var p in panels) if (p.Rt) Place(p);
        Wheel(Coop.Main, false);
        if (Coop.Main.Ui) Crop(Coop.Main.Ui.closeUp, new Rect(0, 0, 1, 1));
        if (Coop.Main.Cam) Coop.Main.Cam.cam.rect = new Rect(0, 0, 1, 1);
    }

    public static void Forget() { panels.Clear(); hud.Clear(); whole = null; }

    // ---- every frame ----

    /// Cutscenes, conversations and menus have the whole screen.
    public static bool WholeScreen
    {
        get
        {
            var main = Coop.Main;
            if (!main.P) return true;
            if (main.P.sequenceState == SequenceState.IN_SEQUENCE) return true;
            var w = WorldHandler.instance;
            if (w.characterSelect && w.characterSelect.characterSelectCameraTf) return true;
            if (w.currentCamera && main.Cam && w.currentCamera != main.Cam.cam) return true;
            return Core.Instance.BaseModule.IsInGamePaused;
        }
    }

    static int w0, h0;

    public static void Tick()
    {
        if (!Coop.On || !Coop.InStage) return;
        bool full = WholeScreen;
        if (Screen.width != w0 || Screen.height != h0) { w0 = Screen.width; h0 = Screen.height; Dirty = true; }
        foreach (var p in panels) if (p.Rt) Place(p);
        foreach (var s in Coop.Here)
        {
            Rect r = full && s.Index == 0 ? new Rect(0, 0, 1, 1) : RectOf(s);
            if (s.Cam)
            {
                if (s.Cam.cam.rect != r) s.Cam.cam.rect = r;
                if (s.Index > 0) s.Cam.cam.enabled = !full;
            }
            if (s.Painting && s.Graffiti)
            {
                SetRect(s.Graffiti.graffitiCameraTf, r);
                SetRect(s.Graffiti.UICameraTf, r);
                Fit(s, r);
                if (s.Ui) Crop(s.Ui.closeUp, r);
            }
            if (s.Index > 0 && hud.TryGetValue(s, out var rt) && rt && rt.gameObject.activeSelf == full) rt.gameObject.SetActive(!full);
            if (s.Dance) s.Dance.middleOfScreen = new Vector2(r.center.x * Screen.width, r.center.y * Screen.height);
        }
        Dirty = false;
    }

    /// The close-up is a picture of the whole screen's shape: a view of another shape shows its middle, not all of it squeezed.
    static void Crop(RawImage picture, Rect view)
    {
        float k = view.width / view.height, w = Mathf.Min(1, k), h = Mathf.Min(1, 1 / k);
        picture.uvRect = new Rect((1 - w) / 2, (1 - h) / 2, w, h);
    }

    static GraffitiGame[] fitted = new GraffitiGame[4];

    /// The dots to connect are spread over a wide picture. In a tall view both cameras step back until they all fit.
    static void Fit(Slot s, Rect r)
    {
        var g = s.Graffiti;
        if (fitted[s.Index] == g || !g.UICameraTf || !g.graffitiCameraTf) return;
        fitted[s.Index] = g;
        float aspect = r.width * Screen.width / (r.height * Screen.height);
        float need = Settings.GraffitiWidth;
        if (aspect >= need) return;
        float k = need / aspect;
        var ui = g.UICameraTf.GetComponent<Camera>(); var cam = g.graffitiCameraTf.GetComponent<Camera>();
        foreach (var c in new[] { ui, cam })
            if (c.orthographic) c.orthographicSize *= k;
            else c.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(c.fieldOfView * Mathf.Deg2Rad / 2) * k);
    }

    static void SetRect(Transform t, Rect r)
    {
        var c = t ? t.GetComponent<Camera>() : null;
        if (c && c.rect != r) c.rect = r;
    }
}
