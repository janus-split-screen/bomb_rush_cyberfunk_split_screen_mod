using System.Collections.Generic;
using System.Linq;
using Reptile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// Where the partners are: name and distance above their heads, or an arrow at the edge of the view when they are out of it.
static class Markers
{
    class Marker { public RectTransform Root, Arrow, Back; public TextMeshProUGUI Label; public RawImage Picture; public string Name; public int Far = -1; }

    /// A place that everybody is shown during a match.
    public class Point
    {
        public Vector3 At; public string Name; public Color Color;
        public bool Edge;       // also when it is out of view
        public bool Nearest;    // many of them: when out of view only the nearest one that isn't theirs
        public Slot Owner, Hide;
        public float? Floor;    // how high it stands: said when the looker is on another floor
    }
    public static readonly Dictionary<string, Point> Points = new();
    static readonly Dictionary<string, Marker>[] places = { new(), new(), new(), new() };

    static readonly Marker[,] all = new Marker[4, 4];   // who looks, who is shown
    static Texture2D triangle;
    static bool hooked;
    static readonly List<Vector2> taken = new();        // where this view already has a name
    const float EdgeY = 58, FarAway = 10;

    /// The cameras move late in the frame. The markers come after them, right before the display is drawn.
    public static void Install()
    {
        if (hooked) return;
        hooked = true;
        Canvas.preWillRenderCanvases += () => Plugin.Guard(Place);
    }

    static void Place()
    {
        if (Core.Instance == null || Core.Instance.UIManager == null) return;
        bool split = Coop.On && Coop.InStage && !Views.WholeScreen && !Core.Instance.UIManager.Overlay.IsShowingLoadingScreen, on = split && Settings.Markers.Value;
        for (int i = 0; i < 4; i++)
        {
            taken.Clear();
            for (int k = 0; k < 4; k++)
            {
                if (i == k) continue;
                Slot me = Coop.Slots[i], other = Coop.Slots[k];
                bool show = on && me.Alive && other.Alive && me.Cam && !me.Painting && !Menu.Uses(i) && !(me.P.phone && me.P.phone.IsOn)
                    && other.P.gameObject.activeInHierarchy && !Points.Values.Any(p => p.Hide == other);
                var m = all[i, k];
                if (m == null || !m.Root)
                {
                    if (!show) continue;
                    m = all[i, k] = Create(k);
                }
                if (m.Root.gameObject.activeSelf != show) m.Root.gameObject.SetActive(show);
                if (show) Place(m, me, other.P.tf.position, other.P.tf.position + Vector3.up * (other.P.heightToHead + 0.3f), Hud.Name(other), true);
            }
            PlacePoints(Coop.Slots[i], split);
        }
    }

    static void PlacePoints(Slot me, bool split)
    {
        var mine = places[me.Index];
        bool on = split && Points.Count > 0 && me.Alive && me.Cam && !me.Painting && !Menu.Uses(me.Index);
        Point nearest = null; float least = float.MaxValue;
        if (on)
            foreach (var p in Points.Values)
                if (p.Nearest && p.Owner != me && (p.At - me.P.tf.position).sqrMagnitude is var d && d < least) { least = d; nearest = p; }
        foreach (var old in mine) if ((!on || !Points.ContainsKey(old.Key)) && old.Value.Root && old.Value.Root.gameObject.activeSelf) old.Value.Root.gameObject.SetActive(false);
        if (!on) return;
        foreach (var kv in Points.OrderBy(x => x.Value == nearest ? 0 : 1))
        {
            var p = kv.Value;
            if (!mine.TryGetValue(kv.Key, out var m) || !m.Root) m = mine[kv.Key] = Create(0);
            bool close = !p.Nearest || p == nearest || (p.At - me.P.tf.position).sqrMagnitude < 70 * 70;
            bool show = p.Hide != me && close;
            if (m.Root.gameObject.activeSelf != show) m.Root.gameObject.SetActive(show);
            if (!show) continue;
            if (m.Picture.color != p.Color) m.Picture.color = m.Label.color = p.Color;
            // Many in one direction: only as many names as there is room for.
            float up = p.Floor is { } f ? f - me.P.tf.position.y : 0;
            string level = Mathf.Abs(up) < 3 ? "" : " <size=75%>· " + Mathf.RoundToInt(Mathf.Abs(up)) + (up > 0 ? " M UP" : " M DOWN") + "</size>";
            if (!Place(m, me, p.At, p.At, p.Name, p.Edge || p == nearest, p.Nearest && p != nearest, level)) m.Root.gameObject.SetActive(false);
        }
    }

    /// False: it is out of view and shouldn't be shown then.
    static bool Place(Marker m, Slot me, Vector3 feet, Vector3 head, string name, bool edges, bool minor = false, string level = "")
    {
        float d = (feet - me.P.tf.position).magnitude;
        int far = d < FarAway || minor ? 0 : Mathf.RoundToInt(d);
        if (far != m.Far || name + level != m.Name)
        {
            m.Far = far; m.Name = name + level;
            m.Label.text = (far == 0 ? name : name + " <size=75%>" + far + " M</size>") + level;
            m.Back.sizeDelta = new Vector2(m.Label.GetPreferredValues().x + 16, 28);
        }
        float edge = m.Back.sizeDelta.x / 2 + 34;

        Rect view = Views.RectOf(me);
        Vector2 screen = ((RectTransform)Hud.Canvas.transform).rect.size;
        var half = new Vector2(view.width * screen.x / 2, view.height * screen.y / 2);
        var cam = me.Cam.cam;
        Vector3 v = cam.WorldToViewportPoint(head);
        var at = new Vector2((v.x - 0.5f) * 2 * half.x, (v.y - 0.5f) * 2 * half.y);
        bool seen = v.z > 0.1f && Mathf.Abs(at.x) < half.x - edge && at.y < half.y - EdgeY && at.y > EdgeY - half.y;
        if (!seen && !edges) return false;
        if (!seen)
        {
            // Behind the camera the picture is upside down. What is behind is shown at the bottom or the sides.
            Vector3 p = cam.transform.InverseTransformPoint(head);
            var dir = new Vector2(p.x, p.y + Mathf.Min(0, p.z) * 0.7f);
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
            at = dir * Mathf.Min((half.x - edge) / Mathf.Max(0.0001f, Mathf.Abs(dir.x)), (half.y - EdgeY) / Mathf.Max(0.0001f, Mathf.Abs(dir.y)));
        }
        m.Root.anchorMin = m.Root.anchorMax = view.center;
        m.Root.anchoredPosition = at;

        Vector2 to = seen ? Vector2.down : at.normalized;
        m.Arrow.localRotation = Quaternion.FromToRotation(Vector3.up, to);
        // Two partners in the same direction: one name above the other, or below it at the upper edge.
        var label = new Vector2(0, seen ? 34 : to.y > 0.5f ? -14 : 14);
        float step = at.y + label.y > half.y - EdgeY * 2 ? -32 : 32;
        if (minor && taken.Any(t => Mathf.Abs(t.x - at.x) < 60 && Mathf.Abs(t.y - at.y - label.y) < 31)) return false;
        while (taken.Any(t => Mathf.Abs(t.x - at.x) < 120 && Mathf.Abs(t.y - at.y - label.y) < 31)) label.y += step;
        taken.Add(at + label);
        m.Label.rectTransform.anchoredPosition = m.Back.anchoredPosition = label;
        bool side = !seen && Mathf.Abs(at.x) > half.x - edge - 1;
        m.Arrow.anchoredPosition = seen ? new Vector2(0, 8) : side ? label + new Vector2(Mathf.Sign(to.x) * (edge - 20), 0) : to * 24;
        return true;
    }

    static Marker Create(int who)
    {
        var root = new GameObject("Marker", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(Hud.Canvas.transform, false);
        root.SetAsFirstSibling();   // under the messages and the menu
        root.sizeDelta = Vector2.zero;
        var back = new GameObject("Back", typeof(RectTransform)).AddComponent<Image>();
        back.transform.SetParent(root, false);
        back.color = new Color(0, 0, 0, 0.55f); back.raycastTarget = false;
        var m = new Marker { Back = back.rectTransform, Root = root, Picture = new GameObject("Arrow", typeof(RectTransform)).AddComponent<RawImage>(), Label = Hud.Label(root, 24, TextAlignmentOptions.Center) };
        m.Arrow = m.Picture.rectTransform;
        m.Arrow.SetParent(root, false);
        m.Arrow.sizeDelta = new Vector2(22, 18);
        m.Picture.texture = Triangle(); m.Picture.raycastTarget = false;
        m.Picture.color = m.Label.color = Hud.Colors[who];
        m.Label.rectTransform.sizeDelta = new Vector2(400, 30);
        return m;
    }

    /// Points up; white with a dark rim, so that it can be seen on anything.
    static Texture2D Triangle()
    {
        if (triangle) return triangle;
        const int n = 64;
        triangle = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // How far inside the nearest side, in pixels.
                float side = ((n - 1 - y) / 2f - Mathf.Abs(x - (n - 1) / 2f)) * 0.894f, inside = Mathf.Min(side, y);
                float white = Mathf.Clamp01(inside - 7);
                triangle.SetPixel(x, y, new Color(white, white, white, Mathf.Clamp01(inside)));
            }
        triangle.Apply();
        return triangle;
    }
}
