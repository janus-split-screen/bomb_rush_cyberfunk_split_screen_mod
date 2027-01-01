// Bomb Rush Cyberfunk - Unity 2021.3 (Mono), Proton. The game has no multiplayer; co-op comes from the
// Split Screen mod, which is downloaded from its repository
// (newest release): up to 4 players in ONE game (Game.localMultiplayer),
// which gets every player's controller and splits the screen itself.
//
// - Janus's own BepInEx loads the mod, in the per-session mirror: the Steam install is never written.
//   A BepInEx in the install, and its mods, stay out of these sessions (mirrorExclude).
// - Goldberg, always: the game saves through Steam Cloud, which is the same for every profile. With
//   Goldberg each profile has saves of its own and the real ones are never written. It also means no
//   Steam achievements in these sessions.
// - The mod's options changed in the game are kept per profile (keepOptions): the mirror is rebuilt
//   at every launch.
// - Steam Input mode has no reliable order of the controllers, so it is off.
// - Other people's mods come from one folder (MODS), put into the mirror at every launch. The profile keeps
//   BepInEx/config, where mods have their settings and saves.
Game.appid = 1353230;
Game.minimumJanusVersion = "1.0.6";
Game.name = "Bomb Rush Cyberfunk";
Game.exeName = "Bomb Rush Cyberfunk.exe";
Game.maxPlayers = 4;
Game.localMultiplayer = true;
Game.localJoin = true;             // Start on another controller joins the running game
Game.lateJoin = false;             // older Janus: a late joiner would get a game of their own
Game.isolation = "full";
Game.borderless = false;
Game.steamInput = false;
Game.goldberg = true;
// Put there by onMirrorReady, before Janus installs BepInEx and the plugin.
Game.bepinexPlugins = ["~/.local/share/janus/mods/1353230/split-screen/SplitScreen.dll"];
Game.mirrorExclude = ["BepInEx", "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt"];
Game.hostPlayer = 1;
Game.hostNote = "The story is saved in this profile";

// --- The mod: the newest release of its repository -------------------------------
// Looked up at every launch and kept in ~/.local/share/janus/mods/; offline, the one from last time is used.
const REPO = "janus-split-screen/bomb_rush_cyberfunk_split_screen_mod";
const modDir = ctx => ctx.profilesDir.replace(/\/profiles\/?$/, "") + `/mods/${ctx.appid}/split-screen`;

// The newest release: {tag, to(path): downloads its SplitScreen.dll}.
function newest() {
  const r = Janus.fetchJson(`https://api.github.com/repos/${REPO}/releases/latest`, {timeout: 10});
  const a = r.assets.find(a => a.name === "SplitScreen.dll");
  const opts = {label: "Split Screen " + r.tag_name}, sha = (a.digest || "").replace(/^sha256:/, "");
  if (sha) opts.sha256 = sha;
  return {tag: r.tag_name, to: p => Janus.download(a.browser_download_url, p, opts)};
}

function fetchMod(ctx) {
  const dir = modDir(ctx), current = `${dir}/current.txt`, dll = `${dir}/SplitScreen.dll`;
  const have = Janus.exists(current) && Janus.exists(dll) ? Janus.readFile(current).trim() : "";
  try {
    const r = newest();
    if (r.tag !== have) {
      const tmp = `${dir}/download.dll`;
      Janus.mkdir(dir);
      r.to(tmp);
      Janus.copy(tmp, dll);
      Janus.remove(tmp);
      Janus.writeFile(current, r.tag + "\n");
      Janus.log(`Split Screen ${r.tag} downloaded`);
    }
  } catch (e) {
    if (!have)
      throw new Error(`The Split Screen mod couldn't be downloaded from github.com/${REPO}: ${e.message} ` +
                      "Check the internet connection.");
    Janus.warn(`Couldn't look for a newer Split Screen mod; using ${have}.`);
  }
}

Janus.addOption("start", {
  label: "Start with",
  description: "Main menu: player 1 chooses (Split screen: versus), then everybody is there. " +
               "Last save: straight into player 1's last game, or a new one if there is none. " +
               "New game: in a free save slot. Versus match: everybody in the lobby at once, nothing is saved.",
  type: "choice", choices: ["Main menu", "Last save", "New game", "Versus match"], default: "Main menu"});
Janus.addOption("importSave", {
  label: "Copy my Steam save",
  description: "Copy the saves from your Steam Cloud into a profile that has none yet. It is a copy: " +
               "the real saves are never written. Nobody: everybody starts their own story.",
  type: "choice", choices: ["Nobody", "Only the Steam account's player", "Every player 1"], default: "Nobody"});

Janus.addOption("installedMods", {
  label: "Use the game's installed mods",
  description: "Also load the mods installed in the game's own folder (BepInEx/plugins, patchers and config). " +
               "They are copied: that folder is never written.",
  type: "bool", default: false});

// Where map and character mods go. In Janus's own data folder, so that a new version of this handler leaves it alone.
const MODS = "~/.local/share/janus/mods/bomb-rush-cyberfunk";
Janus.addAction("openMods", {
  label: "Open mods folder",
  description: "The folder for map and character mods (" + MODS + "), with a note on what goes there.",
  run: function () {
    makeModsFolder();
    return (Janus.openFolder(MODS) ? "Put mods in " : "No file manager could be opened. Put mods in ") + MODS;
  }});

Game.launchMessage =
  "One city, one view for each player. The story is player 1's.\n\n" +
  "Start: menu, with Split screen in it (versus, go to a partner, get unstuck, options). " +
  "Knocked out? A partner stands next to you to revive you.\n\n" +
  "To leave a borough, everybody comes to the exit.";

const savesDir = prefix => `${prefix}/drive_c/users/steamuser/AppData/Roaming/GSE Saves/1353230/remote`;
// One file for each used save slot, without the backups.
const slots = dir => Janus.glob(`${dir}/GameProgress*.brp`).filter(f => /GameProgress\d+\.brp$/.test(f));

Game.profileInfo = function (ctx) {
  const n = slots(savesDir(`${ctx.saveRoot}/compatdata/pfx`)).length;
  return n ? `${n} saved ${n === 1 ? "story" : "stories"}` : "No saves yet";
};

function importSave(ctx) {
  const who = ctx.options.importSave;
  if (who === "Nobody" || (who !== "Every player 1" && !ctx.profile.owner)) return;
  const dst = savesDir(ctx.winePrefix);
  if (slots(dst).length) return;
  const dirs = Janus.glob("~/.steam/steam/userdata/*/1353230/remote")
    .concat(Janus.glob("~/.local/share/Steam/userdata/*/1353230/remote"));
  const owner = (ctx.players || []).map(p => p.profile).concat([ctx.profile]).find(p => p.owner);
  const account = owner && owner.steamId ? (BigInt(owner.steamId) - 76561197960265728n).toString() : null;
  // Several accounts on this computer and none known to be the player's: rather nothing than somebody else's.
  const src = account ? dirs.find(d => d.includes(`/userdata/${account}/`)) : new Set(dirs.map(d => d.split("/")[d.split("/").length - 3])).size === 1 ? dirs[0] : null;
  if (!src || !slots(src).length) { Janus.warn("No Steam Cloud save of Bomb Rush Cyberfunk found to copy. A new story starts."); return; }
  Janus.mkdir(dst);
  for (const f of Janus.glob(`${src}/*`)) Janus.copy(f, `${dst}/${f.split("/").pop()}`);
  Janus.log(`saves copied from ${src}`);
}

const MODS_NOTE = `Mods for Bomb Rush Cyberfunk in Janus Split Screen.

Put downloads in this folder: zip or 7z files as they are, or unpacked folders. They are installed at
every launch; take a file out to remove the mod. rar files have to be unpacked first.

Custom maps (thunderstore.io): MapStation and everything it asks for
(CommonAPI, FasterLoadTimes, SlopCrewClient, FixPluginTypesSerialization), LuaEngine if a map asks
for it, and the maps.

Characters (gamebanana.com, thunderstore.io): CrewBoom, and the characters (.cbb with its .json).

BepInEx itself is not needed: Janus brings it. Mods are programs: only use ones you trust.
`;

// The files and folders in a folder; names with brackets would otherwise be read as patterns.
const list = dir => Janus.glob(`${dir.replace(/\[/g, "[[]")}/*`);
const nameIn = path => path.split("/").pop();

function makeModsFolder() {
  Janus.mkdir(MODS);
  Janus.writeFile(`${MODS}/README.txt`, MODS_NOTE);
}

// One download, unpacked: laid out as Thunderstore packs them, or a plain plugin, map or character.
function installMod(dir, name, gameDir, config) {
  if (/BepInExPack/i.test(name)) return;
  const top = list(dir).map(nameIn);
  const root = top.includes("BepInEx") ? `${dir}/BepInEx` : dir;
  if (root !== dir || top.includes("plugins") || top.includes("patchers")) {
    for (const f of list(root)) {
      const n = nameIn(f);
      if (n === "plugins" || n === "patchers") Janus.copy(f, `${gameDir}/BepInEx/${n}`);
      else if (n === "config") Janus.copy(f, config);
    }
    return;
  }
  const inside = Janus.glob(`${dir.replace(/\[/g, "[[]")}/**`);
  const characters = inside.filter(f => /\.cbb$/i.test(f));
  for (const f of characters) {
    Janus.copy(f, `${config}/CrewBoom/${nameIn(f)}`);
    const settings = f.replace(/\.cbb$/i, ".json");
    if (Janus.exists(settings)) Janus.copy(settings, `${config}/CrewBoom/${nameIn(settings)}`);
  }
  if (!characters.length || inside.some(f => /\.(dll|brcmap)$/i.test(f))) Janus.copy(dir, `${gameDir}/BepInEx/plugins/${name}`);
}

// The mods in the game's own folder. Settings come from there too; CrewBoom's saves are the profile's once it has any.
function copyGameMods(ctx, config) {
  const from = `${ctx.installDir}/BepInEx`;
  const found = ["plugins", "patchers"].filter(n => Janus.exists(`${from}/${n}`));
  if (!found.length) { Janus.warn("There are no mods in the game's folder (BepInEx/plugins)."); return; }
  for (const n of found) Janus.copy(`${from}/${n}`, `${ctx.gameDir}/BepInEx/${n}`);
  // A Split Screen installed there would be loaded beside this handler's own.
  for (const f of Janus.glob(`${ctx.gameDir}/BepInEx/plugins/**/SplitScreen*.dll`)) Janus.remove(f);
  for (const f of list(`${from}/config`)) {
    const name = nameIn(f);
    if (name === "BepInEx.cfg" || /splitscreen/i.test(name)) continue;
    if (name !== "CrewBoom") Janus.copy(f, `${config}/${name}`);
    else for (const c of list(f))
      if (nameIn(c) !== "saves" || !Janus.exists(`${config}/CrewBoom/saves`)) Janus.copy(c, `${config}/CrewBoom/${nameIn(c)}`);
  }
}

function installMods(ctx, config) {
  // What was taken out of the folder must not stay.
  for (const f of list(`${config}/CrewBoom`).filter(f => /\.cbb$/i.test(f))) {
    Janus.remove(f, {force: true});
    Janus.remove(f.replace(/\.cbb$/i, ".json"), {force: true});
  }
  if (ctx.options.installedMods) {
    try { copyGameMods(ctx, config); }
    catch (e) { Janus.warn(`The game's installed mods could not be copied: ${e.message}`); }
  }
  const loose = `${ctx.gameDir}/janus-mods/loose`;
  for (const path of list(MODS)) {
    const name = nameIn(path);
    if (name === "README.txt") continue;
    try {
      if (/\.(zip|7z)$/i.test(name)) {
        const to = `${ctx.gameDir}/janus-mods/${name.replace(/\.(zip|7z)$/i, "")}`;
        Janus.extract(path, to);
        installMod(to, nameIn(to), ctx.gameDir, config);
      } else if (list(path).length) installMod(path, name, ctx.gameDir, config);
      else if (/\.rar$/i.test(name)) Janus.warn(`Unpack ${name} in the mods folder first: rar files can't be read.`);
      else Janus.copy(path, `${loose}/${name}`);
    } catch (e) { Janus.warn(`The mod ${name} could not be installed: ${e.message}`); }
  }
  if (list(loose).length) installMod(loose, "loose", ctx.gameDir, config);
}

// The mod's options file lives in the profile's Wine prefix, and so does BepInEx/config, where other mods keep
// their settings and saves; the mirror gets links to them.
function keepOptions(ctx) {
  const name = "amonkeyboss.brc.splitscreen.cfg", dir = `${ctx.winePrefix}/drive_c/splitscreen`, config = `${dir}/config`;
  Janus.mkdir(dir);
  if (!Janus.exists(`${dir}/${name}`)) Janus.writeFile(`${dir}/${name}`, "");
  Janus.mkdir(`${config}/CrewBoom`);
  Janus.symlink(`${dir}/${name}`, `${config}/${name}`);
  Janus.mkdir(`${ctx.gameDir}/BepInEx`);
  Janus.symlink(config, `${ctx.gameDir}/BepInEx/config`);
  makeModsFolder();
  installMods(ctx, config);
  // Who has which controller: one line for each virtual pad, in the order the game sees them.
  // The mod reads it again whenever it changes (somebody joins).
  const players = ctx.players || [], taken = players.map(p => p.instance);
  const pads = taken.concat([1, 2, 3, 4].filter(n => !taken.includes(n)));
  Janus.writeFile(namesFile(ctx), pads.map(n => `${n}=${nameOf(players.find(p => p.instance === n))}`).join("\n"));
  Janus.symlink(namesFile(ctx), `${config}/splitscreen-names.txt`);
}

const namesFile = ctx => `${ctx.winePrefix}/drive_c/splitscreen/names.txt`;
const nameOf = p => p ? p.profile.name.replace(/[,\s]+/g, " ").replace(/^[\s-]+/, "").trim() : "";

Game.onPlayerJoin = function (ctx) {
  const lines = Janus.readFile(namesFile(ctx)).split("\n"), n = ctx.player.instance;
  Janus.writeFile(namesFile(ctx), lines.map(l => l.startsWith(`${n}=`) ? `${n}=${nameOf(ctx.player)}` : l).join("\n"));
};

// Janus takes the Proton version from the Wine prefix that Steam makes at the first start.
Game.onGameResolved = function (info) {
  if (!info.isProton)
    Janus.error("Start Bomb Rush Cyberfunk once from Steam, up to the title screen, and quit it again. " +
                "Steam then sets up Proton for it, which Janus needs.");
};

Game.onMirrorReady = function (ctx) {
  fetchMod(ctx);
  keepOptions(ctx);
};

Game.play = function (ctx) {
  importSave(ctx);
  // Steam's "don't look at this controller" lists (Janus started from Steam) name the same Xbox pad
  // that Janus's virtual ones pretend to be. null removes them: for Proton an empty list of exceptions
  // means "no controllers at all".
  ctx.env.SDL_GAMECONTROLLER_IGNORE_DEVICES = null;
  ctx.env.SDL_GAMECONTROLLER_IGNORE_DEVICES_EXCEPT = null;

  if (ctx.width && ctx.height)
    // Unity's own arguments only last until the game loads its display settings.
    ctx.gameArgs.push("-screen-fullscreen", "0", "-screen-width", String(ctx.width), "-screen-height", String(ctx.height),
                      "--ss-size", `${ctx.width}x${ctx.height}`);
  const players = ctx.players || [], n = ctx.numPlayers || players.length || 1;
  ctx.gameArgs.push("--ss-players", String(n), "--ss-pads", [...Array(n).keys()].join(","),
                    "--ss-load", {"New game": "new", "Versus match": "versus", "Main menu": "menu"}[ctx.options.start] || "last");
  const names = players.map((p, i) => nameOf(p) || `P${i + 1}`);
  if (names.length) ctx.gameArgs.push("--ss-names", names.join(","));
  // Two players: split the way their screens were arranged in Janus (newer versions say how).
  if (n === 2 && players.length === 2 && players.every(p => p.posX != null && p.posY != null))
    ctx.gameArgs.push("--ss-option", "TwoPlayers=" + (players[0].posX === players[1].posX ? "TopBottom" : "SideBySide"));
};
