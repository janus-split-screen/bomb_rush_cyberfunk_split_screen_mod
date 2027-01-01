using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Reptile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SplitScreen;

/// SPLIT SCREEN as an entry of the game's own menus, above OPTIONS.
static class Entries
{
    const string Name = "SplitScreenTextButton";

    /// One more line in the box: it grows upwards, what is above OPTIONS moves up, and this takes its place.
    public static TextMeshProMenuButton Add(Component menu, string options, string first, float height, Action act, params RectTransform[] along)
    {
        var all = menu.GetComponentsInChildren<TextMeshProMenuButton>(true);
        var like = all.FirstOrDefault(b => b.name == options);
        if (!like || all.Any(b => b.name == Name)) return null;
        var go = UnityEngine.Object.Instantiate(like.gameObject, like.transform.parent, false);
        go.name = Name;
        var b = go.GetComponent<TextMeshProMenuButton>();
        foreach (var words in go.GetComponentsInChildren<TMProLocalizationAddOn>(true)) UnityEngine.Object.DestroyImmediate(words);
        b.textMeshProLocalizationAddon = null;
        go.GetComponentInChildren<TextMeshProUGUI>(true).text = "Split screen";
        b.onClick = new Button.ButtonClickedEvent();
        b.onDelayedButtonClick = new TextMeshProMenuButton.DelayedButtonClick();
        // In a menu that has not been open yet it does these by itself when it wakes up.
        if (b.textMeshProButton) { b.InitializeLastCharacterExtension(); b.InitializeOnClickListeners(); }
        if (b.UseDelayedButtonClick) b.onDelayedButtonClick.AddListener(() => Plugin.Guard(act));
        else b.onClick.AddListener(() => Plugin.Guard(act));
        var top = (RectTransform)all.First(x => x.name == first).transform;
        var rt = (RectTransform)go.transform;
        rt.anchorMin = top.anchorMin; rt.anchorMax = top.anchorMax; rt.offsetMin = top.offsetMin; rt.offsetMax = top.offsetMax;
        var row = new Vector2(0, height);
        top.offsetMin += row; top.offsetMax += row;
        foreach (var x in along) if (x) x.anchoredPosition += row;
        // The menu's animations fade the game's own entries only.
        var fade = go.AddComponent<SameFade>();
        fade.From = like.GetComponentInChildren<TextMeshProUGUI>(true); fade.To = go.GetComponentInChildren<TextMeshProUGUI>(true);
        go.transform.SetSiblingIndex(like.transform.GetSiblingIndex());
        return b;
    }
}

[HarmonyPatch(typeof(MainMenuManager), "Init")]
static class MainMenuEntry
{
    static void Postfix(MainMenuManager __instance) => Plugin.Guard(() => Add(__instance));

    static void Add(MainMenuManager menu)
    {
        var b = Entries.Add(menu, "OptionsTextButton", "StartGameTextButton", 66, Lobby.FromMainMenu,
            menu.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(x => x.name == "VersionText"));
        if (!b) return;
        if (menu.transform.Find("BackgroundButtonImage") is RectTransform box) box.offsetMax += new Vector2(0, 66);
        menu.textMeshProMenuButtons = menu.textMeshProMenuButtons?.Append(b).ToArray();
        menu.textSelectables = menu.textSelectables?.Append(b).ToArray();
    }
}

[HarmonyPatch(typeof(PauseMenu), "Init")]
static class PauseMenuEntry
{
    static void Postfix(PauseMenu __instance) => Plugin.Guard(() => Add(__instance));

    static void Add(PauseMenu menu)
    {
        var b = Entries.Add(menu, "OptionsButton", "ResumeButton", 66, () => { Menu.After(PauseKey.By); menu.ResumeCurrentGame(); },
            menu.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(x => x.name == "MenuSubHeaderText"));
        if (!b) return;
        if (menu.transform.Find("PauseMenuButtonsBackground") is RectTransform box) box.offsetMax += new Vector2(-300, 66); // not over the objective
        menu.textMeshProMenuButtons = menu.textMeshProMenuButtons?.Append(b).ToArray();
        menu.textSelectables = menu.textSelectables?.Append(b).ToArray();
    }
}

/// In a versus session Start is the split screen menu; the game's own is an entry of that.
[HarmonyPatch(typeof(UIManager), "TogglePauseMenu")]
static class PauseKey
{
    public static Slot By = Coop.Main;
    static bool Prefix()
    {
        if (!Coop.InStage || Core.Instance.BaseModule.IsInGamePaused) return true;
        By = Menu.Presser;
        return !Party.On;
    }
}
