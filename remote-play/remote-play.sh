#!/usr/bin/env bash
# Bomb Rush Cyberfunk over Steam Remote Play Together, for Linux. See README.md.
# The game doesn't have Remote Play Together, so it is started through the launch options of a game of yours that does.
#
#   remote-play.sh              set up if needed, and start
#   remote-play.sh --undo       put the other game's launch options back and remove what this made
#   remote-play.sh --list       only show which of your games can be used
set -eu

HOME_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/brc-remote-play"
SELF="$HOME_DIR/remote-play.sh"      # the copy that Steam's launch options call, so this download can be deleted
NEXT="$HOME_DIR/start-game"      # while this exists, the next start of the other game is Bomb Rush Cyberfunk
GAME_ID=1353230
RETRO=1306180   # Retrocycles
EXE="Bomb Rush Cyberfunk.exe"

die() { echo "Error: $*" >&2; exit 1; }

# For when there is no terminal to read: a window with the text.
popup() {
  if command -v kdialog >/dev/null 2>&1; then kdialog --title "Bomb Rush Cyberfunk Remote Play" --msgbox "$1"
  elif command -v zenity >/dev/null 2>&1; then zenity --info --no-wrap --title "Bomb Rush Cyberfunk Remote Play" --text "$1"
  elif command -v xmessage >/dev/null 2>&1; then xmessage "$1"
  elif command -v notify-send >/dev/null 2>&1; then notify-send "Bomb Rush Cyberfunk Remote Play" "$1"
  fi >/dev/null 2>&1 || true
}

# Started from a file manager there is no terminal: nothing would be seen and nothing could be asked. Open one, which
# stays until Enter is pressed.
open_terminal() { # open_terminal ARGUMENTS
  local term tmp started run
  tmp=$(mktemp -d "${TMPDIR:-/tmp}/brc-remote-play.XXXXXX") || return 1
  started="$tmp/started"
  run=(bash -c ': 2>/dev/null > "$0"; BRCRP_IN_TERMINAL=1 bash "$@"; echo; read -r -p "Press Enter to close this window." _; exit 0' "$started" "$SCRIPT" "$@")
  for term in "${TERMINAL:-}" xdg-terminal-exec konsole gnome-terminal ptyxis kgx xfce4-terminal mate-terminal lxterminal tilix kitty alacritty foot wezterm x-terminal-emulator xterm; do
    [ -n "$term" ] && command -v "$term" >/dev/null 2>&1 || continue
    case ${term##*/} in
      xdg-terminal-exec|kitty|foot) "$term" "${run[@]}" ;;
      gnome-terminal|ptyxis) "$term" -- "${run[@]}" ;;
      xfce4-terminal|mate-terminal) "$term" -x "${run[@]}" ;;
      wezterm) "$term" start -- "${run[@]}" ;;
      lxterminal) "$term" -e "$(printf '%q ' "${run[@]}")" ;;
      *) "$term" -e "${run[@]}" ;;
    esac && return 0
    # Whatever it says on closing: once the script has run in it, no other terminal is opened.
    [ ! -e "$started" ] || return 0
  done
  return 1
}

# ------------------------------------------------------------------ Steam's files

find_steam() {
  local d
  for d in "${BRCRP_STEAM:-}" "$HOME/.local/share/Steam" "$HOME/.steam/steam" \
           "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam"; do
    if [ -n "$d" ] && [ -d "$d/steamapps" ]; then STEAM=$d; return; fi
  done
  die "Steam wasn't found. Set BRCRP_STEAM to its folder."
}

libraries() {
  { echo "$STEAM"
    sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$STEAM/steamapps/libraryfolders.vdf" 2>/dev/null
  } | while read -r l; do [ -d "$l/steamapps" ] && (cd "$l" && pwd -P); done | sort -u
}

acf() { sed -n "s/^[[:space:]]*\"$2\"[[:space:]]*\"\(.*\)\"[[:space:]]*\$/\1/p" "$1" | head -n 1; }

find_brc() {
  local l
  while read -r l; do
    if [ -f "$l/steamapps/appmanifest_$GAME_ID.acf" ]; then
      LIB=$l; GAME="$l/steamapps/common/$(acf "$l/steamapps/appmanifest_$GAME_ID.acf" installdir)"
      [ -d "$GAME" ] && return
    fi
  done <<EOF
$(libraries)
EOF
  die "Bomb Rush Cyberfunk isn't installed through Steam."
}

# Installed games, one "appid<tab>name" a line.
installed() {
  libraries | while read -r l; do
    for f in "$l"/steamapps/appmanifest_*.acf; do
      [ -f "$f" ] && printf '%s\t%s\n' "$(acf "$f" appid)" "$(acf "$f" name)"
    done
  done | grep -v -E "	(Proton|Steam Linux Runtime|Steamworks Common)" | grep -v "^$GAME_ID	" | sort -u
}

# Installed to the end, not only on its way.
is_installed() {
  local l
  while read -r l; do
    [ -f "$l/steamapps/appmanifest_$1.acf" ] && [ "$(acf "$l/steamapps/appmanifest_$1.acf" StateFlags)" = 4 ] && return 0
  done <<EOF
$(libraries)
EOF
  return 1
}

# Which of them have Remote Play Together (category 44), asked of the Steam store.
supported() {
  local id name json
  installed | while IFS='	' read -r id name; do
    json=$(curl -fsS --max-time 15 "https://store.steampowered.com/api/appdetails?appids=$id&filters=categories" 2>/dev/null) || {
      echo "  (the store didn't answer for $name)" >&2; continue; }
    case "$json" in *'"id":44,'*) printf '%s\t%s\n' "$id" "$name" ;; esac
  done
}

# The config of the account that was signed in last.
find_config() {
  local id64
  id64=$(awk -F'"' '/^[[:space:]]*"7656[0-9]+"[[:space:]]*$/ { id = $2 } tolower($2) == "mostrecent" && $4 == "1" { print id; exit }' \
    "$STEAM/config/loginusers.vdf" 2>/dev/null || true)
  if [ -n "$id64" ] && [ -f "$STEAM/userdata/$((id64 - 76561197960265728))/config/localconfig.vdf" ]; then
    CONFIG="$STEAM/userdata/$((id64 - 76561197960265728))/config/localconfig.vdf"
  else
    CONFIG=$(ls -t "$STEAM"/userdata/*/config/localconfig.vdf 2>/dev/null | head -n 1)
  fi
  [ -f "${CONFIG:-}" ] || die "Steam's localconfig.vdf wasn't found. Sign in to Steam once."
}

# vdf get|set FILE APPID [VALUE]: the launch options of a game. They are escaped as in the file.
vdf() {
  MODE=$1 APP=$3 VALUE=${4:-} awk '
    BEGIN { mode = ENVIRON["MODE"]; app = ENVIRON["APP"]; value = ENVIRON["VALUE"]; depth = 0
            apps = "/userlocalconfigstore/software/valve/steam/apps"; want = apps "/" app }
    function path(   i, p) { p = ""; for (i = 1; i <= depth; i++) p = p "/" name[i]; return p }
    function indent(n,   i, s) { s = ""; for (i = 0; i < n; i++) s = s "\t"; return s }
    function line(n) { return indent(n) "\"LaunchOptions\"\t\t\"" value "\"" }
    {
      cr = sub(/\r$/, "")
      text = $0; sub(/^[ \t]+/, "", text); sub(/[ \t]+$/, "", text)
      if (text == "{") { name[++depth] = tolower(key); if (path() == want) seen = 1 }
      else if (text == "}") {
        if (mode == "set" && !done && path() == want) { print line(depth); done = 1 }
        if (mode == "set" && !done && !seen && path() == apps) {
          print indent(depth) "\"" app "\""; print indent(depth) "{"; print line(depth + 1); print indent(depth) "}"; done = 1 }
        depth--
      } else if (text ~ /^"[^"]*"$/) key = substr(text, 2, length(text) - 2)
      else if (path() == want && tolower(text) ~ /^"launchoptions"[ \t]/) {
        v = text; sub(/^"[^"]*"[ \t]+"/, "", v); sub(/"$/, "", v)
        if (mode == "get") { print v; exit }
        if (mode == "set") { print line(depth); done = 1; next }
      }
      if (mode == "set") print
    }
    END { if (mode == "set" && !done) exit 3 }
  ' "$2"
}

escape() { local s=${1//\\/\\\\}; printf '%s' "${s//\"/\\\"}"; }
unescape() { local s=${1//\\\"/\"}; printf '%s' "${s//\\\\/\\}"; }

# A game's Steam Input setting (Properties > Controller): 0 is off, 2 is on, 1 or nothing is Steam's default.
steam_input() { # steam_input APPID
  APP=$1 awk -F'"' '
    BEGIN { want = "/userlocalconfigstore/apps/" ENVIRON["APP"]; depth = 0 }
    function path(   i, p) { p = ""; for (i = 1; i <= depth; i++) p = p "/" name[i]; return p }
    { sub(/\r$/, "") }
    /^[ \t]*\{[ \t]*$/ { name[++depth] = tolower(key); next }
    /^[ \t]*\}[ \t]*$/ { depth--; next }
    /^[ \t]*"[^"]*"[ \t]*$/ { key = $2; next }
    tolower($2) == "usesteamcontrollerconfig" && path() == want { print $4; exit }
  ' "$CONFIG"
}

# ------------------------------------------------------------------ Steam itself

steam_running() { pgrep -u "$(id -u)" -x steam >/dev/null; }

flatpak_steam() { case "$STEAM" in *com.valvesoftware.Steam*) return 0 ;; *) return 1 ;; esac; }

steam_open() { # steam_open [url or option]
  # In a session of its own, so that closing the terminal leaves Steam running.
  if flatpak_steam; then ($(command -v setsid || true) nohup flatpak run com.valvesoftware.Steam ${1:+"$1"} >/dev/null 2>&1 &)
  else ($(command -v setsid || true) nohup steam ${1:+"$1"} >/dev/null 2>&1 &); fi
}

close_steam() {
  steam_running || return 0
  echo "Steam has to be closed to change its settings. It is opened again right after."
  printf 'Save any game you have running. Close Steam now? [y/N] '; read -r a
  case "$a" in y|Y|yes) ;; *) die "nothing was changed." ;; esac
  steam_open -shutdown
  local i=0
  echo "Waiting for Steam to close..."
  while steam_running; do
    sleep 1; i=$((i + 1))
    # A process of Steam's can stay after this, and start Steam again. It is asked to quit as well.
    if [ $i -ge 20 ] && [ $((i % 10)) = 0 ]; then pkill -TERM -u "$(id -u)" -x steam || true; fi
    [ $i -lt 90 ] || die "Steam didn't close. Choose Steam > Exit in its menu, then run this again."
  done
  sleep 2
  REOPEN=1
}

write_options() { # write_options APPID ESCAPED_VALUE
  cp "$CONFIG" "$CONFIG.before-remote-play"
  vdf set "$CONFIG" "$1" "$2" > "$CONFIG.new" || { rm -f "$CONFIG.new"; die "couldn't change $CONFIG."; }
  cat "$CONFIG.new" > "$CONFIG"; rm -f "$CONFIG.new"
}

# ------------------------------------------------------------------ the controllers

# Steam takes the controller layout of the game it thinks is running. The other game's may turn a controller into a
# keyboard, as Retrocycles' does, and then no button reaches the mod. So while Bomb Rush Cyberfunk runs, Steam is told to treat
# the controllers as it does for Bomb Rush Cyberfunk itself.
steam_url() { # steam_url URL: to the Steam that is running
  if command -v steam >/dev/null 2>&1; then env -u LD_PRELOAD steam "$1" >/dev/null 2>&1 &
  else steam_open "$1"; fi
}

FORCED=
use_game_controls() {
  local other
  other=$(sed -n 1p "$HOME_DIR/chosen" 2>/dev/null || true)
  find_config
  # With Steam Input off for the other game, nothing is in the way.
  [ -n "$other" ] && [ "$(steam_input "$other")" != 0 ] || return 0
  # Steam also named the controllers to leave alone, going by the other game. Without Steam Input for Bomb Rush Cyberfunk, none are.
  [ "$(steam_input $GAME_ID)" != 0 ] || unset SDL_GAMECONTROLLER_IGNORE_DEVICES SDL_GAMECONTROLLER_IGNORE_DEVICES_EXCEPT
  FORCED=1
  steam_url "steam://forceinputappid/$GAME_ID"
}

# Back to normal. Steam only lets go after it was first given the desktop's layout (413080).
release_controls() {
  [ -n "$FORCED" ] || return 0
  FORCED=
  steam_url steam://forceinputappid/413080
  sleep 1
  steam_url steam://forceinputappid/0
}

# ------------------------------------------------------------------ the game, with Proton

# The installer puts these in.
check_mod() {
  [ -f "$GAME/winhttp.dll" ] && [ -n "$(find "$GAME/BepInEx/plugins" -name SplitScreen.dll 2>/dev/null)" ] ||
    die "The Split Screen mod isn't in the game. Run the installer first (install_linux.sh)."
}

# The Proton that the game was last started with, and the runtime that this Proton wants.
find_proton() {
  COMPAT="$LIB/steamapps/compatdata/$GAME_ID"
  PROTON=$(sed -n '2s|/files/share/fonts/$||p; 2s|/dist/share/fonts/$||p' "$COMPAT/config_info" 2>/dev/null || true)
  [ -n "$PROTON" ] && [ -f "$PROTON/proton" ] || die "Start Bomb Rush Cyberfunk once from Steam, up to the title screen, and quit it again."
  RUNTIME=()
  local tool l dir
  tool=$(acf "$PROTON/toolmanifest.vdf" require_tool_appid 2>/dev/null || true)
  [ -n "$tool" ] || return 0
  while read -r l; do
    [ -f "$l/steamapps/appmanifest_$tool.acf" ] || continue
    dir="$l/steamapps/common/$(acf "$l/steamapps/appmanifest_$tool.acf" installdir)"
    if [ -x "$dir/_v2-entry-point" ]; then RUNTIME=("$dir/_v2-entry-point" --verb=waitforexitandrun --); return 0; fi
  done <<EOF
$(libraries)
EOF
  die "The Steam Linux Runtime that Proton needs isn't installed. Start Bomb Rush Cyberfunk once from Steam."
}

backup_saves() {
  local d=${CONFIG%/config/localconfig.vdf}/$GAME_ID/remote
  [ -d "$d" ] || return 0
  rm -rf -- "$HOME_DIR/saves-before-last-session"
  cp -R "$d" "$HOME_DIR/saves-before-last-session"
}

run_game() {
  find_steam; find_brc; check_mod; find_proton; find_config; backup_saves
  # Steam set these for the other game. With the game's own number it reads and writes its own cloud saves.
  export SteamAppId=$GAME_ID SteamGameId=$GAME_ID STEAM_COMPAT_APP_ID=$GAME_ID
  export STEAM_COMPAT_DATA_PATH="$COMPAT" STEAM_COMPAT_INSTALL_PATH="$GAME" STEAM_COMPAT_CLIENT_INSTALL_PATH="$STEAM"
  export STEAM_COMPAT_LIBRARY_PATHS="$LIB/steamapps"
  export WINEDLLOVERRIDES="winhttp=n,b${WINEDLLOVERRIDES:+;$WINEDLLOVERRIDES}"
  # Steam can't record a Wayland window: it then shows guests nothing and takes no input from them.
  unset WAYLAND_DISPLAY PROTON_ENABLE_WAYLAND
  cd "$GAME"
  use_game_controls
  # Not exec: the controllers are given back afterwards. How the game ends is its own matter.
  ${RUNTIME[@]+"${RUNTIME[@]}"} "$PROTON/proton" waitforexitandrun "$GAME/$EXE" || echo "The game ended with $?."
}

# ------------------------------------------------------------------ what was asked for

# Steam starts the other game through here: remote-play.sh --steam <the game's own command>
if [ "${1:-}" = --steam ]; then
  shift
  if [ -f "$NEXT" ] && [ -n "$(find "$NEXT" -mmin -10)" ]; then
    rm -f "$NEXT"
    exec >"$HOME_DIR/last-run.log" 2>&1
    # Only fails when Bomb Rush Cyberfunk couldn't be started.
    trap 'code=$?; release_controls; [ $code = 0 ] || popup "Bomb Rush Cyberfunk could not be started. Details are in $HOME_DIR/last-run.log"' EXIT
    run_game
    exit 0
  fi
  rm -f "$NEXT"
  exec "$@"
fi

# Only past this point: what Steam starts above has no terminal and needs none.
if [ -z "${BRCRP_IN_TERMINAL:-}" ] && [ ! -t 0 ] && [ ! -t 1 ] && [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]; then
  SCRIPT=$(cd "$(dirname "$0")" && pwd)/${0##*/}
  open_terminal "$@" && exit 0
  popup "No terminal program was found. Open a terminal in this folder and run:  bash remote-play.sh"
  exit 1
fi

# A window that Steam opened, such as a file manager from "Browse local files", hands this on to what is run from it. A
# Steam started with it starts no launcher service of its own, and then games with launch options close at once.
unset SRT_LAUNCHER_SERVICE_ALONGSIDE_STEAM

find_steam

if [ "${1:-}" = --list ]; then
  echo "Asking the Steam store which of your games have Remote Play Together..."
  supported; exit
fi

find_config
APP=; NAME=; ORIGINAL=
[ -f "$HOME_DIR/chosen" ] && { APP=$(sed -n 1p "$HOME_DIR/chosen"); NAME=$(sed -n 2p "$HOME_DIR/chosen"); ORIGINAL=$(sed -n 3p "$HOME_DIR/chosen"); }
current() { vdf get "$CONFIG" "$APP"; }
is_set() { [ -n "$APP" ] && case "$(current)" in *"$(escape "$SELF")"*) return 0 ;; *) return 1 ;; esac; }
REOPEN=

if [ "${1:-}" = --undo ]; then
  if is_set; then close_steam; write_options "$APP" "$ORIGINAL"; echo "The launch options of $NAME are as before."; fi
  rm -rf -- "$HOME_DIR"
  [ -z "$REOPEN" ] || steam_open
  echo "Removed."; exit
fi
[ -z "${1:-}" ] || die "unknown option $1. There are --undo and --list."

find_brc
check_mod
mkdir -p "$HOME_DIR"
# A newer download replaces the installed copy.
[ "$0" -ef "$SELF" ] || cp "$0" "$SELF"
chmod +x "$SELF"

if ! is_set; then
  echo "Bomb Rush Cyberfunk is started in place of another game, one with Remote Play Together."
  echo "Retrocycles is best for this: it is free and small (about 40 MB), and your own games stay as they are."
  printf 'Use Retrocycles? [Y/n] '; read -r a || die "nothing was changed."
  case "$a" in
    ""|y|Y|yes)
      APP=$RETRO; NAME=Retrocycles
      if ! is_installed "$RETRO"; then
        steam_open "steam://install/$RETRO"
        echo "Install Retrocycles in the window that Steam opens."
        while ! is_installed "$RETRO"; do
          printf 'Press Enter here once it has finished (q to give up). '
          read -r a || die "nothing was changed."
          [ "$a" != q ] || die "nothing was changed."
        done
      fi ;;
    *)
      echo "Asking the Steam store which of your games have Remote Play Together..."
      list=$(supported | grep -v "^$RETRO	" || true)
      [ -n "$list" ] || die "none of your other installed games has Remote Play Together. Run this again and take Retrocycles."
      echo "The game still works as usual when you press Play on it."
      echo "$list" | awk -F'\t' '{ printf "  %d) %s\n", NR, $2 }'
      printf 'Which? [1] '; read -r n; n=${n:-1}
      case "$n" in *[!0-9]*) die "that isn't a number." ;; esac
      pick=$(echo "$list" | sed -n "${n}p"); [ -n "$pick" ] || die "there is no number $n."
      APP=${pick%%	*}; NAME=${pick#*	} ;;
  esac
  close_steam
  ORIGINAL=$(current)
  before=$(unescape "$ORIGINAL")
  call="\"$SELF\" --steam %command%"
  case "$before" in
    *%command%*) options=${before/\%command\%/$call} ;;
    "") options=$call ;;
    *) options="$call $before" ;;
  esac
  printf '%s\n%s\n%s\n' "$APP" "$NAME" "$ORIGINAL" > "$HOME_DIR/chosen"
  write_options "$APP" "$(escape "$options")"
fi

: > "$NEXT"
if ! steam_running; then steam_open; echo "Waiting for Steam..."; sleep 15; fi
steam_open "steam://rungameid/$APP"
cat <<EOF

Bomb Rush Cyberfunk is starting in place of $NAME.
  1. Press Shift+Tab, pick a friend and choose Remote Play Together.
  2. Your friend presses Start on their controller to join.
EOF
