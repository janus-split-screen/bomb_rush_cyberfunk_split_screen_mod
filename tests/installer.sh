#!/usr/bin/env bash
# Tests installer/install_linux.sh (Linux and macOS) against stand-ins for Steam, a Wine bottle and the game. Downloads the real
# BepInEx. Nothing outside a temporary folder is touched.
set -u
REPO_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
T=$(mktemp -d "${TMPDIR:-/tmp}/installer-test.XXXXXX"); T=$(cd "$T" && pwd -P); trap 'rm -rf -- "$T"' EXIT
APPID=1353230 FOLDER=BombRushCyberfunk EXE="Bomb Rush Cyberfunk.exe"
cp -R "$REPO_DIR/installer" "$T/pkg with spaces"; PKG="$T/pkg with spaces"; printf 'the mod' > "$PKG/SplitScreen.dll"
FAILED=0
check() { if eval "$2" >/dev/null 2>&1; then echo "  ok    $1"; else echo "  FAIL  $1"; FAILED=1; fi; }
run() { HOME="$H" XDG_DATA_HOME= XDG_CONFIG_HOME= NO_STEAM_CHECK=1 OS_NAME=$OSN bash "$PKG/install_linux.sh" --yes "$@"; }
installed() { cmp -s "$G/BepInEx/plugins/SplitScreen.dll" "$PKG/SplitScreen.dll" && [ -f "$G/winhttp.dll" ] && [ -f "$G/BepInEx/core/BepInEx.dll" ]; }
gone() { [ ! -e "$G/BepInEx" ] && [ ! -e "$G/winhttp.dll" ] && [ -f "$G/$EXE" ]; }

make_game() { # name launch-options|none
  H="$T/$1"; ROOT="$H/.local/share/Steam"; LIB="$H/My Library"; G="$LIB/steamapps/common/$FOLDER"; V="$ROOT/userdata/111/config/localconfig.vdf"
  mkdir -p "$G" "$ROOT/steamapps" "${V%/*}" "$ROOT/userdata/111/$APPID/remote"; : > "$G/$EXE"; : > "$ROOT/userdata/111/$APPID/remote/save"
  printf '"libraryfolders"\n{\n\t"0"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n\t"1"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n}\n' "$ROOT" "$LIB" > "$ROOT/steamapps/libraryfolders.vdf"
  printf '"AppState"\n{\n\t"appid"\t\t"%s"\n\t"installdir"\t\t"%s"\n}\n' "$APPID" "$FOLDER" > "$LIB/steamapps/appmanifest_$APPID.acf"
  {
    printf '"UserLocalConfigStore"\n{\n\t"Software"\n\t{\n\t\t"Valve"\n\t\t{\n\t\t\t"Steam"\n\t\t\t{\n\t\t\t\t"apps"\n\t\t\t\t{\n'
    printf '\t\t\t\t\t"440"\n\t\t\t\t\t{\n\t\t\t\t\t\t"LaunchOptions"\t\t"-novid"\n\t\t\t\t\t}\n'
    [ "$2" = none ] || printf '\t\t\t\t\t"%s"\n\t\t\t\t\t{\n\t\t\t\t\t\t"LaunchOptions"\t\t"%s"\n\t\t\t\t\t}\n' "$APPID" "$2"
    printf '\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n}\n'
  } > "$V"
}
option() { awk -v id="\"$APPID\"" 'index($0, id) { a=1 } a && /"LaunchOptions"/ { sub(/^[ \t]*"LaunchOptions"[ \t]*/, ""); print; exit }' "$V"; }

OSN=$(uname -s)
if [ "$OSN" != Darwin ]; then
  echo "== Linux, Proton"; make_game linux none
  run; check "finds the game and installs" installed
  check "launch option" '[ "$(option)" = "\"WINEDLLOVERRIDES=\\\"winhttp=n,b\\\" %command%\"" ]'
  check "other games untouched" 'grep -q -- "-novid" "$V"'
  check "saves backed up" '[ -f "$ROOT/userdata/111/$APPID/remote-before-split-screen/save" ]'
  cp "$V" "$T/once.vdf"; run; check "a second run changes nothing in Steam" 'cmp -s "$V" "$T/once.vdf"'
  run --uninstall; check "uninstall" '[ "$(option)" = "\"\"" ] && gone'

  echo "== Linux, own launch options"; make_game own 'PROTON_LOG=1 %command% -x'
  run; check "kept" '[ "$(option)" = "\"WINEDLLOVERRIDES=\\\"winhttp=n,b\\\" PROTON_LOG=1 %command% -x\"" ]'
  run --uninstall; check "back as before" '[ "$(option)" = "\"PROTON_LOG=1 %command% -x\"" ]'
  make_game dll 'WINEDLLOVERRIDES=\"dxgi=n\" %command%'
  run; check "added to their overrides" '[ "$(option)" = "\"WINEDLLOVERRIDES=\\\"winhttp=n,b;dxgi=n\\\" %command%\"" ]'
  run --uninstall; check "back as before" '[ "$(option)" = "\"WINEDLLOVERRIDES=\\\"dxgi=n\\\" %command%\"" ]'

  echo "== Started from a file manager: no terminal"; make_game files none; mkdir "$T/bin"
  # No real terminal may open: the desktop is hidden, and every name the installer knows is a stand-in.
  for n in xdg-terminal-exec konsole gnome-terminal ptyxis kgx xfce4-terminal mate-terminal lxterminal tilix kitty alacritty foot wezterm x-terminal-emulator xterm; do
    printf '#!/bin/sh\necho %s >> "%s"\nexit 1\n' "$n" "$T/terminal.log" > "$T/bin/$n"; chmod +x "$T/bin/$n"
  done
  printf '#!/bin/sh\nshift\necho opened >> "%s"\n"$@"\nexit 1\n' "$T/terminal.log" > "$T/bin/fake-terminal"; chmod +x "$T/bin/fake-terminal"
  PATH="$T/bin:$PATH" HOME="$H" XDG_DATA_HOME= XDG_CONFIG_HOME= NO_STEAM_CHECK=1 DISPLAY=:none WAYLAND_DISPLAY= TERMINAL="$T/bin/fake-terminal" bash "$PKG/install_linux.sh" </dev/null >/dev/null 2>&1
  check "opens one terminal, only one, and installs there" '[ "$(cat "$T/terminal.log")" = opened ] && installed'

  echo "== BepInEx and another mod already there"; make_game other none
  mkdir -p "$G/BepInEx/core" "$G/BepInEx/plugins/own folder"; : > "$G/BepInEx/core/BepInEx.dll"; : > "$G/winhttp.dll"; : > "$G/BepInEx/plugins/Other.dll"
  printf 'old' > "$G/BepInEx/plugins/own folder/SplitScreen.dll"
  run; check "updated where it is, no second copy" 'cmp -s "$G/BepInEx/plugins/own folder/SplitScreen.dll" "$PKG/SplitScreen.dll" && [ ! -e "$G/BepInEx/plugins/SplitScreen.dll" ] && [ ! -s "$G/BepInEx/core/BepInEx.dll" ]'
  run --uninstall; check "their BepInEx stays" '[ -f "$G/BepInEx/core/BepInEx.dll" ] && [ -f "$G/BepInEx/plugins/Other.dll" ] && [ ! -e "$G/BepInEx/plugins/own folder/SplitScreen.dll" ]'
fi

echo "== a Wine bottle (CrossOver)"
H="$T/bottle home"; B="$H/Library/Application Support/CrossOver/Bottles/Steam"; G="$B/drive_c/Program Files (x86)/Steam/steamapps/common/$FOLDER"
mkdir -p "$G"; : > "$G/$EXE"
printf 'WINE REGISTRY Version 2\n\n[Software\\\\Wine\\\\DllOverrides] 1\n"dxgi"="native"\n"winhttp"="builtin"\n\n[Software\\\\Other] 1\n"a"="b"\n' > "$B/user.reg"
run; check "finds the game and installs" installed
check "override set, once" '[ "$(grep -c winhttp "$B/user.reg")" = 1 ] && grep -qx "\"winhttp\"=\"native,builtin\"" "$B/user.reg" && grep -q dxgi "$B/user.reg"'
cp "$B/user.reg" "$T/once.reg"; run; check "a second run changes nothing" 'cmp -s "$B/user.reg" "$T/once.reg"'
run --uninstall; check "uninstall" '! grep -q winhttp "$B/user.reg" && grep -q dxgi "$B/user.reg" && gone'
printf 'WINE REGISTRY Version 2\n' > "$B/user.reg"; run
check "section added when there is none" 'grep -qx "\[Software\\\\\\\\Wine\\\\\\\\DllOverrides\]" "$B/user.reg" && grep -q "native,builtin" "$B/user.reg"'

echo "== the game in a folder given by hand"; G="$T/some folder"; H="$T/empty"; mkdir -p "$G" "$H"; : > "$G/$EXE"
run --game-dir "$G"; check "installs" installed

[ $FAILED = 0 ] && echo "All passed." || echo "Something failed."
exit $FAILED
