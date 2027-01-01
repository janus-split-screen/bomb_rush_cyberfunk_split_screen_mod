using System.Collections.Generic;
using System.Linq;
using Reptile;
using UnityEngine;

namespace SplitScreen;

/// One player's seat: controller, body, camera, score display.
class Slot
{
    public int Index;
    public bool Joined;
    public int Since;               // the frame they joined in
    public Player P;
    public GameplayCamera Cam;
    public Camera View;             // what WorldHandler.currentCamera is while this player is being updated
    public GameplayUI Ui;
    public DanceAbilityUI Dance;
    public EffectsUI Effects;
    public GraffitiGame Graffiti;
    public Characters Character = Characters.NONE;
    public int Outfit;
    public MoveStyle Style = MoveStyle.SKATEBOARD;
    public (Characters, int, MoveStyle) Known;  // what is remembered, or was given at the start
    public float HP = -1;
    public bool Held;               // stopped along with player 1 for a cutscene
    public bool Teleporting;        // between two places, in the dark
    public StageTransition Exit;    // waiting here for the others
    public float Down;              // seconds until getting up without help
    public float Help;              // how far somebody's help has got
    public PlayerPhoneCameras PhoneCams;

    public bool Alive => Joined && P != null;
    public bool Painting => P != null && P.inGraffitiGame;
}

/// The seats, and whose turn it is.
/// The game knows one human player: WorldHandler.currentPlayer, one camera, one score display, one controller.
/// While something is updated for player N those are switched to player N's, and back afterwards.
static class Coop
{
    public static readonly Slot[] Slots = Enumerable.Range(0, 4).Select(i => new Slot { Index = i, Joined = i == 0 }).ToArray();
    public static Slot Main => Slots[0];
    /// Whose turn it is; -1 is nobody's: menus and cutscenes, which everybody controls, and where player 1 is "the player".
    public static int Ctx = -1;
    static int loaded;
    static WorldHandler world;

    public static int Count => Slots.Count(s => s.Joined);
    public static bool On;          // more than one player in the stage
    public static IEnumerable<Slot> Here => Slots.Where(s => s.Alive);
    public static IEnumerable<Slot> Others => Slots.Where(s => s.Index > 0 && s.Alive);

    public static Slot Of(Player p)
    {
        if (p is null || p.isAI) return null;
        for (int i = 0; i < 4; i++) if (ReferenceEquals(Slots[i].P, p)) return Slots[i];
        return null;
    }

    public const int None = int.MinValue;

    public static int EnterFor(Player p)
    {
        if (!On) return None;
        var s = Of(p);
        return s == null ? None : Enter(s.Index);
    }

    public static int Enter(int ctx)
    {
        int prev = Ctx;
        Ctx = ctx;
        Load(ctx < 0 ? 0 : ctx);
        Effects();
        return prev;
    }

    public static void Exit(int prev) { if (prev != None) Enter(prev); }

    static EffectsUI wholeScreen;
    static void Effects()
    {
        var ui = Core.Instance?.UIManager;
        if (!On || !ui || !wholeScreen) return;
        var mine = Ctx < 0 ? null : Slots[Ctx].Effects;
        ui.effects = mine ? mine : wholeScreen;
    }

    static void Load(int i)
    {
        if (i == loaded) return;
        var w = WorldHandler.instance;
        if (!w) { loaded = i; return; }
        Slots[loaded].View = w.currentCamera;
        var s = Slots[i];
        loaded = i;
        w.currentPlayer = s.P;
        if (s.View)
        {
            w.currentCamera = s.View;
            w.currentCameraTransform = s.View.transform;
            w.currentCameraPosition = w.currentCameraTransform.position;
        }
        if (s.Cam) GameplayCamera.instance = s.Cam;
        PlayerPhoneCameras.Instance = s.PhoneCams;
        var ui = Core.Instance?.UIManager;
        if (!ui) return;    // the game is closing
        if (s.Ui) ui.gameplay = s.Ui;
        if (s.Dance) ui.danceAbilityUI = s.Dance;
    }

    // ---- every frame ----

    public static bool InStage => WorldHandler.instance && Main.P && Core.Instance.BaseModule.IsPlayingInStage && !Core.Instance.BaseModule.IsLoading;

    public static bool NewPhone;
    static float nextLook;

    public static void Tick()
    {
        if (Core.Instance == null) return;
        // An exception in the game between a switch and its way back must not leave somebody else's turn on.
        if (Ctx != -1) Enter(-1);
        var w = WorldHandler.instance;
        if (w != world) { Forget(); world = w; }
        if (w && loaded == 0)
        {
            Main.P = w.currentPlayer;
            if (Main.P) { Main.Cam = Main.P.cam; if (Main.Cam) GameplayCamera.instance = Main.Cam; }
            var ui = Core.Instance.UIManager;
            Main.Ui = ui.gameplay; Main.Dance = ui.danceAbilityUI;
        }
        // A character has several phones; the cameras start with the one that is taken out. Until then there is nothing to find,
        // and looking through a whole character takes time: only when some have started, and now and then.
        if (On && (NewPhone || Time.unscaledTime > nextLook))
        {
            NewPhone = false; nextLook = Time.unscaledTime + 1;
            foreach (var s in Here)
                if (!s.PhoneCams || !s.PhoneCams.transform.IsChildOf(s.P.transform))
                    s.PhoneCams = s.P.GetComponentsInChildren<PlayerPhoneCameras>(true).FirstOrDefault(c => c.Cameras != null);
        }
        if (On && Main.PhoneCams) PlayerPhoneCameras.Instance = Main.PhoneCams;
        Inputs.Tick();
        Menu.Tick();
        Lobby.Tick();
        Launch.Tick();
        if (!InStage) return;
        foreach (var s in Slots)
            if (s.Index > 0 && s.Joined && !s.P && CanSpawn()) Spawn(s);
        Rules.Tick();
        Versus.Tick();
        Police.Tick();
    }

    /// The stage is gone, and with it the bodies. The seats stay.
    static void Forget()
    {
        foreach (var s in Slots) { s.P = null; s.Cam = null; s.View = null; s.Ui = null; s.Dance = null; s.Effects = null; s.Graffiti = null; s.PhoneCams = null; s.Exit = null; s.Held = s.Teleporting = false; s.Down = s.Help = 0; s.HP = -1; }
        Versus.Forget();
        Rules.Forget(); Targets.Forget(); Hud.Forget(); HoldStillToBePainted.Forget();
        On = false; loaded = 0; Ctx = -1; wholeScreen = null;
        Views.Forget();
    }

    public static bool CanSpawn() =>
        Main.P && Main.P.sequenceState == SequenceState.NONE && !Main.P.isDisabled && !Main.P.inGraffitiGame && !Main.P.IsDead()
        && Main.P.gameObject.activeInHierarchy && !Core.Instance.IsCorePaused;

    public static void Join(Rewired.Joystick pad)
    {
        var s = Slots.FirstOrDefault(x => !x.Joined);
        if (s == null) return;
        s.Joined = true; s.Since = Time.frameCount;
        Inputs.Give(s, pad);
        Launch.Meet(s);
        Plugin.Log.LogInfo($"Player {s.Index + 1} joins on {(pad == null ? "no controller yet" : pad.name)}" + (Launch.NameOf(s.Index) is { } n ? " as " + n : ""));
    }

    public static void Leave(Slot s)
    {
        if (s.Index == 0 || !s.Joined) return;
        Plugin.Log.LogInfo($"Player {s.Index + 1} leaves");
        if (s.P) { s.HP = s.P.HP; Memory.Look(s); Remove(s); }
        s.Joined = false;
        Inputs.Take(s);
        Launch.Meet(s);
        On = Others.Any();
        if (!On && Main.P) { Core.Instance.UIManager.effects = wholeScreen; Views.Single(); Maps.Alone(); }
        Views.Dirty = true;
    }

    static void Remove(Slot s)
    {
        var w = WorldHandler.instance;
        int prev = Enter(s.Index);
        if (s.Painting && s.Graffiti) s.Graffiti.CancelGame();
        Exit(prev);
        w.RemovePlayer(s.P);
        var p = s.P; var phone = p.phone; var cam = s.Cam;
        Rules.Gone(p);
        prev = Enter(s.Index);
        Object.DestroyImmediate(p.gameObject);
        if (phone) Object.DestroyImmediate(phone.gameObject);
        if (cam) Object.DestroyImmediate(cam.gameObject);
        Views.Remove(s);
        s.Held = s.Teleporting = false; s.Exit = null; s.Down = s.Help = 0; s.PhoneCams = null;
        s.P = null; s.Cam = null; s.View = null; s.Ui = null; s.Dance = null; s.Effects = null; s.Graffiti = null;
        Exit(prev);
    }

    static void Spawn(Slot s)
    {
        var w = WorldHandler.instance;
        var p1 = Main.P;
        if (!On) wholeScreen = Core.Instance.UIManager.effects;
        Views.Create(Main);
        Views.Create(s);
        if (s.Character == Characters.NONE || !Open(s.Character) || Slots.Any(o => o != s && o.P && o.P.character == s.Character)) Pick(s);
        var at = new GameObject("SplitScreenSpawn").transform;
        at.SetPositionAndRotation(Rules.Beside(p1, s.Index), p1.tf.rotation);
        On = true;
        int prev = Enter(s.Index);
        try
        {
            var p = w.CreatePlayerObjectAt(at);
            s.P = p;
            w.currentPlayer = p;
            s.Cam = Object.Instantiate(w.cameraPrefab).GetComponent<GameplayCamera>();
            p.cam = s.Cam;
            s.View = s.Cam.cam;
            w.currentCamera = s.View; w.currentCameraTransform = s.View.transform; w.currentCameraPosition = s.View.transform.position;
            var ears = s.Cam.GetComponent<AudioListener>();
            if (ears) ears.enabled = false;
            s.Cam.cam.enabled = true;
            w.RegisterPlayer(p);
            w.InitPlayerObject(p, s.Character, s.Outfit, s.Style);
            // A new body feels no ground on its first frame and starts to fall. Being placed, it was also told to skip
            // the next landing: that would leave it standing in the falling pose until it moves.
            p.skipLanding = false;
            Memory.Start(s);
            Rules.CopyLocks(p1, p);
            if (s.HP > 0) p.HP = Mathf.Min(s.HP, p.maxHP);
            Views.WrapPhone(s);
            WantedInEveryView.Catch(p, p1);
        }
        finally { Exit(prev); Object.Destroy(at.gameObject); }
        Views.WrapPhone(Main);
        Views.Dirty = true;
        Plugin.Log.LogInfo($"Player {s.Index + 1} in the stage as {s.Character}");
    }

    static readonly Characters[] crew = { Characters.girl1, Characters.blockGuy, Characters.spaceGirl, Characters.metalHead, Characters.legendFace };

    static bool Open(Characters c) { var g = Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(c); return g != null && (g.unlocked || Mods.Custom(c)); }

    /// What they had last time, or a character nobody else has: one that is unlocked in the save if possible, otherwise one of the crew.
    static void Pick(Slot s)
    {
        var save = Core.Instance.SaveManager.CurrentSaveSlot;
        bool Free(Characters c) => !Slots.Any(o => o != s && ((o.P && o.P.character == c) || (o.Joined && o.Index > 0 && o.Character == c)));
        if (Memory.Recall(s, out var was, out int outfit, out var style) && Open(was) && Free(was))
        {
            s.Character = was; s.Outfit = Memory.HasOutfit(was, outfit) ? outfit : 0; s.Style = style;
            return;
        }
        var all = Mods.Everybody();
        var c1 = crew.Where(c => Open(c) && Free(c)).Concat(all.Where(c => Open(c) && Free(c))).Concat(crew.Where(Free)).First();
        s.Character = c1;
        var progress = save.GetCharacterProgress(c1);
        s.Outfit = progress?.outfit ?? 0;
        s.Style = progress != null && progress.moveStyle != MoveStyle.ON_FOOT ? progress.moveStyle : MoveStyle.SKATEBOARD;
    }
}
