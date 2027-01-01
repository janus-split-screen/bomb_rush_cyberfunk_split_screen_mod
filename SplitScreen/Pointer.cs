using System;
using System.Collections.Generic;
using System.Linq;
using Reptile;
using TMPro;
using UnityEngine;

namespace SplitScreen;

/// The mouse in the mod's menus: pointing at a row chooses it, a click does what A does, and a click on "<" goes back one.
static class Pointer
{
    /// Where it is, and whether its button has just gone down or up.
    public static Func<(Vector2 At, bool Down, bool Up)> Source = () => (Input.mousePosition, Input.GetMouseButtonDown(0), Input.GetMouseButtonUp(0));
    static Vector2 was;
    static int seen;
    static bool pressed, shown;

    /// The row pointed at, or -1 while the mouse lies still: then buttons and keys choose. Click: 0, or the direction.
    /// A click counts when the button is let go, so that the game's menu behind doesn't get the rest of it.
    public static int Read(List<(RectTransform Area, TextMeshProUGUI Text)> rows, out int click)
    {
        click = 0;
        var (at, down, up) = Source();
        if (Time.frameCount - seen > 1) { was = at; pressed = false; }
        seen = Time.frameCount;
        bool moved = (at - was).sqrMagnitude > 1;
        was = at;
        // The game hides it while somebody skates or uses a controller.
        if (moved && !Cursor.visible) { shown = true; Cursor.visible = true; Cursor.lockState = CursorLockMode.None; }
        if (down) pressed = true;
        bool done = up && pressed;
        if (up) pressed = false;
        if (!moved && !done) return -1;
        int row = rows.FindIndex(r => r.Area && r.Area.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r.Area, at, null));
        if (row >= 0 && done) click = OnArrow(rows[row].Text, at) ? -1 : 1;
        return row;
    }

    static bool OnArrow(TextMeshProUGUI t, Vector2 at)
    {
        if (!t || !RectTransformUtility.ScreenPointToLocalPointInRectangle(t.rectTransform, at, null, out var p)) return false;
        var info = t.textInfo;
        for (int i = 0; i < info.characterCount; i++)
            if (info.characterInfo[i].character == '<') return p.x > info.characterInfo[i].bottomLeft.x - 30 && p.x < info.characterInfo[i].topRight.x + 15;
        return false;
    }

    /// A menu has closed. In a borough the game wants no pointer, unless its own menu is open.
    public static void Away()
    {
        if (!shown) return;
        shown = false;
        if (Coop.InStage && !Core.Instance.BaseModule.IsInGamePaused) Core.Instance.GameInput.SetGameCursorMode();
    }
}
