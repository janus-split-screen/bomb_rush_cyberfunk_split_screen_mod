#!/usr/bin/env bash
# Installs the Split Screen mod for Bomb Rush Cyberfunk on Linux (also Steam Deck) and, started by install_mac.command, on macOS:
# finds the game, puts BepInEx and the mod beside this script in, and lets Wine load them. Run a newer installer to update.
# The game is a Windows one: on Linux it runs under Proton, on a Mac under CrossOver, Whisky or another Wine.
# Keep it working with macOS's bash 3.2.
set -u

usage() {
  cat <<EOF
Usage: bash install_linux.sh [options]
  --game-dir DIR        the game's folder, if it isn't found by itself
  --uninstall           take the mod out again
  --no-launch-options   don't touch Steam's or Wine's settings
  --yes                 don't ask anything
  --pause               wait for Enter before ending
EOF
}

HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
NAME="Bomb Rush Cyberfunk"
APPID=1353230
FOLDER=BombRushCyberfunk
EXE="Bomb Rush Cyberfunk.exe"

BEPINEX=5.4.23.6
BEPINEX_URL=${BEPINEX_URL:-https://github.com/BepInEx/BepInEx/releases/download/v$BEPINEX}
SHA_windows=6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755
OS=${OS_NAME:-$(uname -s)}
MARK=BepInEx/.installed-by-splitscreen
MOD="$HERE/SplitScreen.dll"
OVERRIDE='"winhttp"="native,builtin"'

GAME_DIR= UNINSTALL= OPTIONS=yes ASK=yes IN_TERMINAL= PAUSE=
ARGS=("$@")
while [ $# -gt 0 ]; do
  case $1 in
    --game-dir) GAME_DIR=${2:?--game-dir needs a folder}; shift ;;
    --uninstall) UNINSTALL=yes ;;
    --no-launch-options) OPTIONS= ;;
    --yes) ASK= ;;
    --pause) PAUSE=yes ;;
    --in-terminal) IN_TERMINAL=yes ;; # set by the script itself, below
    -h|--help) usage; exit 0 ;;
    *) echo "Unknown option $1"; usage; exit 1 ;;
  esac
  shift
done

say() { printf '%s\n' "$*"; }
die() { printf '\n%s\n' "$*" >&2; exit 1; }

TMP=$(mktemp -d "${TMPDIR:-/tmp}/splitscreen.XXXXXX") || die "Can't make a temporary folder."
finish() {
  rm -rf -- "$TMP"
  [ -z "$PAUSE" ] || { echo; read -r -p "Press Enter to close this window." _; }
}
trap finish EXIT

# Started from a file manager there is no terminal: nothing would be seen and nothing could be asked. Open one.
popup() {
  if command -v kdialog >/dev/null 2>&1; then kdialog --title "Split Screen installer" --msgbox "$1"
  elif command -v zenity >/dev/null 2>&1; then zenity --info --no-wrap --title "Split Screen installer" --text "$1"
  elif command -v xmessage >/dev/null 2>&1; then xmessage "$1"
  elif command -v notify-send >/dev/null 2>&1; then notify-send "Split Screen installer" "$1"
  fi 2>/dev/null
}
open_terminal() {
  local term run started="$TMP/started"
  run=(bash -c ': 2>/dev/null > "$0"; bash "$@"; echo; read -r -p "Press Enter to close this window." _; exit 0' "$started" "$HERE/install_linux.sh" --in-terminal ${ARGS[@]+"${ARGS[@]}"})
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
if [ "$OS" != Darwin ] && [ -n "$ASK" ] && [ -z "$IN_TERMINAL" ] && [ ! -t 0 ] && [ ! -t 1 ] && [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]; then
  open_terminal && exit 0
  popup "No terminal program was found. Open a terminal in this folder and run:  bash install_linux.sh"
  exit 1
fi
[ -t 0 ] || ASK=

# ---- finding the game --------------------------------------------------------------------

real() { (cd "$1" 2>/dev/null && pwd -P); }

# Every native Steam installation, once (Linux: Steam on a Mac can't have this game).
steams() {
  [ "$OS" = Darwin ] && return
  printf '%s\n' "$HOME/.steam/steam" "$HOME/.steam/root" "${XDG_DATA_HOME:-$HOME/.local/share}/Steam" \
    "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" "$HOME/.var/app/com.valvesoftware.Steam/data/Steam" \
    "$HOME/snap/steam/common/.local/share/Steam" |
    while IFS= read -r r; do [ -d "$r/steamapps" ] && real "$r"; done | awk '!seen[$0]++'
}

# Every library of them.
libraries() {
  steams | while IFS= read -r root; do
    printf '%s\n' "$root"
    [ -f "$root/steamapps/libraryfolders.vdf" ] &&
      sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$root/steamapps/libraryfolders.vdf" | sed 's/\\\\/\\/g'
  done | while IFS= read -r l; do real "$l"; done | awk '!seen[$0]++'
}

# Wine bottles that may have a Windows Steam in them.
bottles() {
  local b
  for b in "$HOME/Library/Application Support/CrossOver/Bottles"/* "$HOME/Library/Containers/com.isaacmarovitz.Whisky/Data/Library/Application Support/com.isaacmarovitz.Whisky/Bottles"/* \
           "$HOME/Library/Containers/com.isaacmarovitz.Whisky/Bottles"/* "$HOME/.cxoffice"/* "$HOME/.wine"; do
    [ -d "$b/drive_c" ] && printf '%s\n' "$b"
  done
}

find_games() {
  {
    libraries | while IFS= read -r lib; do
      m="$lib/steamapps/appmanifest_$APPID.acf"
      [ -f "$m" ] || continue
      dir=$(sed -n 's/^[[:space:]]*"installdir"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$m" | head -n 1)
      printf '%s\n' "$lib/steamapps/common/${dir:-$FOLDER}"
    done
    bottles | while IFS= read -r b; do
      for s in "$b/drive_c/Program Files (x86)/Steam" "$b/drive_c/Program Files/Steam"; do printf '%s\n' "$s/steamapps/common/$FOLDER"; done
    done
  } | while IFS= read -r d; do
    [ -f "$d/$EXE" ] && real "$d"
  done | awk '!seen[$0]++'
}

# ---- downloading -------------------------------------------------------------------------

get() { # url file
  if command -v curl >/dev/null 2>&1; then curl -fsSL --retry 3 --connect-timeout 20 -o "$2" "$1"
  elif command -v wget >/dev/null 2>&1; then wget -q -O "$2" "$1"
  else die "Neither curl nor wget is installed."; fi
}

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1
  else shasum -a 256 "$1" | cut -d' ' -f1; fi
}

unpack() { # zip folder
  if command -v unzip >/dev/null 2>&1; then unzip -oq "$1" -d "$2"
  elif command -v python3 >/dev/null 2>&1; then python3 -I -m zipfile -e "$1" "$2"
  elif command -v bsdtar >/dev/null 2>&1; then bsdtar -xf "$1" -C "$2"
  else die "Please install unzip."; fi
}

install_bepinex() { # folder
  if [ -f "$1/BepInEx/core/BepInEx.Unity.Mono.dll" ] || [ -f "$1/BepInEx/core/BepInEx.Core.dll" ]; then
    die "BepInEx 6 is installed in $1. This mod needs BepInEx 5: remove BepInEx 6 first."
  fi
  if [ -f "$1/BepInEx/core/BepInEx.dll" ] && [ -f "$1/winhttp.dll" ]; then say "BepInEx is there already."; return; fi
  say "Downloading BepInEx $BEPINEX (the mod loader)..."
  local zip="$TMP/bepinex.zip"
  [ -f "$zip" ] || get "$BEPINEX_URL/BepInEx_win_x64_$BEPINEX.zip" "$zip" || die "BepInEx can't be downloaded. Check the internet connection."
  [ "$(sha256 "$zip")" = "$SHA_windows" ] || die "The BepInEx download is damaged (wrong checksum). Run the installer again."
  # Only what was not there before is ours to remove later.
  local ours=; [ -d "$1/BepInEx" ] || ours=yes
  unpack "$zip" "$1" || die "Can't write to $1"
  [ -z "$ours" ] || : > "$1/$MARK"
}

# Story saves are in Steam's cloud folder: a copy of them beside it, once.
backup_saves() { # folder
  { steams; case $1 in */steamapps/common/*) printf '%s\n' "${1%/steamapps/common/*}" ;; esac; } | awk '!seen[$0]++' | while IFS= read -r root; do
    for d in "$root"/userdata/*/"$APPID"/remote; do
      [ -d "$d" ] && [ ! -e "$d-before-split-screen" ] || continue
      cp -R "$d" "$d-before-split-screen" && say "Your saves are backed up in: $d-before-split-screen"
    done
  done
}

# ---- Steam's launch options --------------------------------------------------------------

steam_running() {
  [ -n "${NO_STEAM_CHECK:-}" ] && return 1
  if [ "$OS" = Darwin ]; then pgrep -x steam_osx >/dev/null 2>&1; else pgrep -x steam >/dev/null 2>&1; fi
}

# Reads a localconfig.vdf and writes it with the game's LaunchOptions changed. MODE: set or remove.
# The new value is worked out from the old one, so that options people have set themselves stay.
edit_vdf() {
  awk '
    function unesc(s,   o,i,c) { o=""; for (i=1;i<=length(s);i++) { c=substr(s,i,1); if (c=="\\" && i<length(s)) { i++; c=substr(s,i,1) } o=o c } return o }
    function esc(s,   o,i,c) { o=""; for (i=1;i<=length(s);i++) { c=substr(s,i,1); if (c=="\\" || c=="\"") o=o "\\"; o=o c } return o }
    function swap(s,from,to,   p) { p=index(s,from); return p ? substr(s,1,p-1) to substr(s,p+length(from)) : s }
    function value(old,   mine,kind,r) {
      mine=ENVIRON["SS_PART"]
      if (ENVIRON["SS_MODE"]=="remove") {
        r=swap(swap(swap(old, mine " ", ""), mine, ""), "winhttp=n,b;", "")
        gsub(/^ +| +$/, "", r); if (r=="%command%") r=""
        return r
      }
      if (index(old, "winhttp=n")) return old
      if (old=="") return mine " %command%"
      # A second WINEDLLOVERRIDES would replace ours: add to theirs.
      if (index(old, "WINEDLLOVERRIDES=\"")) return swap(old, "WINEDLLOVERRIDES=\"", "WINEDLLOVERRIDES=\"winhttp=n,b;")
      if (index(old,"%command%")) return mine " " old
      return mine " %command% " old
    }
    function tabs(n,   s) { s=""; while (n-- > 0) s=s "\t"; return s }
    function line(v) { return tabs(depth) "\"LaunchOptions\"\t\t\"" esc(v) "\"" }
    function block(   n) { n=tabs(depth); print n "\"" ENVIRON["SS_APPID"] "\""; print n "{"; depth++; print line(value("")); depth--; print n "}" }
    BEGIN { depth=0; steam="userlocalconfigstore/software/valve/steam"; apps=steam "/apps"; app=apps "/" ENVIRON["SS_APPID"] }
    {
      raw=$0; t=$0; sub(/\r$/,"",t); gsub(/^[ \t]+|[ \t]+$/,"",t)
      if (t=="{") { depth++; path[depth]=(depth>1 ? path[depth-1] "/" : "") tolower(key); print raw; next }
      if (t=="}") {
        here=path[depth]
        if (here==app && !done) { print line(value("")); done=1 }
        if (here==apps && !done && ENVIRON["SS_MODE"]!="remove") { block(); done=1 }
        if (here==steam && !done && ENVIRON["SS_MODE"]!="remove") { print tabs(depth) "\"apps\""; print tabs(depth) "{"; depth++; block(); depth--; print tabs(depth) "}"; done=1 }
        depth--; print raw; next
      }
      if (t ~ /^"([^"\\]|\\.)*"$/) { key=substr(t,2,length(t)-2); print raw; next }
      if (depth>0 && path[depth]==app && match(t, /^"[Ll]aunch[Oo]ptions"[ \t]+"/)) {
        old=substr(t, RLENGTH+1, length(t)-RLENGTH-1)
        print line(value(unesc(old))); done=1; next
      }
      print raw
    }
    END { if (!done && ENVIRON["SS_MODE"]!="remove") exit 3 }
  ' "$1"
}

PART='WINEDLLOVERRIDES="winhttp=n,b"'

by_hand() {
  say ""
  say "Set it yourself: in Steam, right click $NAME, Properties, and put this in Launch Options:"
  say ""
  say "    $PART %command%"
}

# Waits until a program is closed. Fails if it stays open.
closed() { # check what
  while "$1"; do
    [ -n "$ASK" ] || return 1
    say ""
    say "Please close $2 completely, then press Enter. Type s and Enter to skip."
    read -r answer || answer=s
    [ "$answer" != s ] || return 1
    sleep 2
  done
}

steam_options() { # set|remove
  if [ -z "$OPTIONS" ]; then [ "$1" = set ] && by_hand; return; fi
  if ! closed steam_running "Steam (Steam menu, Exit)"; then
    [ "$1" = set ] && { by_hand; say "Or close Steam and run the installer again."; FAILED=yes; }
    return
  fi
  local file found= out
  while IFS= read -r file; do
    [ -f "$file" ] || continue
    out="$TMP/localconfig.vdf"
    if SS_APPID=$APPID SS_PART=$PART SS_MODE=$1 edit_vdf "$file" > "$out"; then
      found=yes
      cmp -s "$out" "$file" && continue
      cp "$file" "$file.before-split-screen"
      cat "$out" > "$file" || die "Can't write $file"
    fi
  done <<EOF
$(steams | while IFS= read -r r; do for f in "$r"/userdata/*/config/localconfig.vdf; do printf '%s\n' "$f"; done; done)
EOF
  if [ "$1" = set ]; then
    if [ -n "$found" ]; then say "Steam's launch options are set."; else by_hand; FAILED=yes; fi
  fi
}

# ---- a Wine bottle -----------------------------------------------------------------------

wine_running() {
  [ -z "${NO_STEAM_CHECK:-}" ] && pgrep wineserver >/dev/null 2>&1
}

wine_by_hand() {
  say ""
  say "Set it yourself: run winecfg in the bottle that has the game, Libraries, add \"winhttp\" (native, then builtin)."
}

# There are no launch options for Wine there: the bottle's registry says to load BepInEx's winhttp.dll.
bottle_option() { # prefix set|remove
  local reg="$1/user.reg"
  if [ -z "$OPTIONS" ] || [ ! -f "$reg" ]; then [ "$2" = set ] && wine_by_hand; return; fi
  if ! closed wine_running "the game, Steam and everything else running in Wine or CrossOver"; then
    [ "$2" = set ] && { wine_by_hand; say "Or close them and run the installer again."; FAILED=yes; }
    return
  fi
  SS_LINE=$OVERRIDE SS_MODE=$2 awk '
    BEGIN { head="[Software\\\\Wine\\\\DllOverrides]"; set=ENVIRON["SS_MODE"]=="set" }
    /^\[/ { here = index($0, head)==1; print; if (here && set) { print ENVIRON["SS_LINE"]; done=1 } next }
    here && set && index($0, "\"winhttp\"=")==1 { next }
    here && !set && $0==ENVIRON["SS_LINE"] { next }
    { print }
    END { if (set && !done) { print ""; print head; print ENVIRON["SS_LINE"] } }
  ' "$reg" > "$TMP/user.reg" || die "Can't read $reg"
  cmp -s "$TMP/user.reg" "$reg" && return
  cp "$reg" "$reg.before-split-screen"
  cat "$TMP/user.reg" > "$reg" || die "Can't write $reg"
  [ "$2" != set ] || say "The bottle is set to load the mod."
}

launch_options() { # folder set|remove
  case $1 in
    */drive_c/*) bottle_option "${1%%/drive_c/*}" "$2" ;;
    */steamapps/common/*) if [ "$OS" = Darwin ]; then [ "$2" = set ] && wine_by_hand; else steam_options "$2"; fi ;;
    *) if [ "$2" = set ]; then say ""; say "Start the game with this set:  $PART"; fi ;;
  esac
}

# ---- install and uninstall ---------------------------------------------------------------

# The mod, wherever it is among the plugins: some have it in a folder of its own.
copies() { [ ! -d "$1/BepInEx/plugins" ] || find "$1/BepInEx/plugins/" -name SplitScreen.dll; }

# Replaces every copy, so that no old one is left to be loaded instead.
install_mod() { # folder
  local had f
  had=$(copies "$1")
  [ -n "$had" ] || had="$1/BepInEx/plugins/SplitScreen.dll"
  mkdir -p "$1/BepInEx/plugins" || die "Can't write to $1"
  while IFS= read -r f; do
    cp "$MOD" "$f" || die "Can't write to $1. Is the game still running?"
  done <<EOF
$had
EOF
  say "The mod is installed."
}

install_into() { # folder
  say ""
  say "== $1"
  [ -w "$1" ] || die "You can't write to $1"
  backup_saves "$1"
  install_bepinex "$1"
  install_mod "$1"
  launch_options "$1" set
}

uninstall_from() { # folder
  local others f
  say ""
  say "== $1"
  while IFS= read -r f; do
    [ -z "$f" ] || rm -f "$f" || die "Can't remove the mod. Is the game still running?"
  done <<EOF
$(copies "$1")
EOF
  others=$(find "$1/BepInEx/plugins" -name '*.dll' 2>/dev/null | head -n 1)
  if [ -f "$1/$MARK" ] && [ -z "$others" ]; then
    launch_options "$1" remove
    rm -rf -- "$1/BepInEx"
    rm -f -- "$1/winhttp.dll" "$1/doorstop_config.ini" "$1/.doorstop_version" "$1/changelog.txt"
    say "Removed the mod and BepInEx."
  else
    say "Removed the mod. BepInEx stays: it was there before, or other mods use it."
  fi
}

# What was typed or dragged into the terminal: quoted, or with backslashes.
typed_path() {
  local t=$1
  t=${t%% }
  case $t in
    \'*\') t=${t#\'}; t=${t%\'} ;;
    *) t=$(printf '%s' "$t" | sed 's/\\\(.\)/\1/g') ;;
  esac
  real "$t"
}

FAILED=
say "Split Screen for $NAME"
[ -n "$UNINSTALL" ] || [ -f "$MOD" ] || die "SplitScreen.dll is missing beside this installer. Unpack the whole zip first."
if [ -n "$GAME_DIR" ]; then
  GAMES=$(real "$GAME_DIR")
  [ -n "$GAMES" ] && [ -f "$GAMES/$EXE" ] || die "$NAME is not in $GAME_DIR"
else
  GAMES=$(find_games)
  [ "$OS" != Darwin ] || [ -n "$GAMES" ] || say "There is no Mac version of the game: it has to be installed in CrossOver, Whisky or another Wine."
  if [ -z "$GAMES" ] && [ -n "$ASK" ]; then
    say "$NAME wasn't found. Drag the game's folder into this window (in Steam: Manage, Browse local files) and press Enter:"
    read -r typed || typed=
    GAMES=$(typed_path "$typed")
    [ -n "$GAMES" ] && [ -f "$GAMES/$EXE" ] || die "$NAME is not in that folder."
  fi
  [ -n "$GAMES" ] || die "$NAME wasn't found. Run again with --game-dir followed by the game's folder."
fi

# Not a pipe: the loop may ask questions.
while IFS= read -r game <&3; do
  if [ -n "$UNINSTALL" ]; then uninstall_from "$game"; else install_into "$game"; fi
done 3<<EOF
$GAMES
EOF

say ""
if [ -n "$UNINSTALL" ]; then say "Done."
elif [ -n "$FAILED" ]; then say "Almost done: see the step above."; exit 2
else say "Done. Start the game as usual: Split screen is in the main menu."; fi
