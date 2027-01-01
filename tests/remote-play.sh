#!/usr/bin/env bash
# Tests remote-play/remote-play.sh against stand-ins for Steam, Proton and the game. No real Steam is touched or started.
set -u
REPO_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
T=$(mktemp -d "${TMPDIR:-/tmp}/remote-play-test.XXXXXX"); T=$(cd "$T" && pwd -P); trap 'rm -rf -- "$T"' EXIT
FAILED=0
check() { if eval "$2" >/dev/null 2>&1; then echo "  ok    $1"; else echo "  FAIL  $1"; FAILED=1; fi; }
H="$T/home"; STEAM="$H/.local/share/Steam"; LIB="$T/My Library"; GAME="$LIB/steamapps/common/BombRushCyberfunk"
PROTON="$STEAM/steamapps/common/Proton 11.0"; RT="$STEAM/steamapps/common/SteamLinuxRuntime_4"; V="$STEAM/userdata/111/config/localconfig.vdf"
mkdir -p "$STEAM/config" "${V%/*}" "$PROTON" "$RT" "$GAME/BepInEx/plugins" "$LIB/steamapps/compatdata/1353230" "$STEAM/userdata/111/1353230/remote" "$T/bin"
acf() { printf '"AppState"\n{\n\t"appid"\t\t"%s"\n\t"installdir"\t\t"%s"\n\t"StateFlags"\t\t"4"\n}\n' "$2" "$3" > "$1/steamapps/appmanifest_$2.acf"; }
printf '"libraryfolders"\n{\n\t"1"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n}\n' "$LIB" > "$STEAM/steamapps/libraryfolders.vdf"
acf "$LIB" 1353230 BombRushCyberfunk; acf "$STEAM" 4183110 SteamLinuxRuntime_4; acf "$STEAM" 1306180 Retrocycles
: > "$GAME/Bomb Rush Cyberfunk.exe"; : > "$GAME/winhttp.dll"; : > "$GAME/BepInEx/plugins/SplitScreen.dll"; : > "$STEAM/userdata/111/1353230/remote/save"
printf 'x\n%s/files/share/fonts/\n' "$PROTON" > "$LIB/steamapps/compatdata/1353230/config_info"
printf '"manifest"\n{\n\t"require_tool_appid" "4183110"\n}\n' > "$PROTON/toolmanifest.vdf"
printf '#!/bin/sh\nshift 2\nexec "$@"\n' > "$RT/_v2-entry-point"
printf '#!/bin/sh\n{ echo "$SteamAppId|$SteamGameId|$WINEDLLOVERRIDES|$STEAM_COMPAT_DATA_PATH|${WAYLAND_DISPLAY:-none}"; echo "$*"; pwd; } > "%s"\n' "$T/ran" > "$PROTON/proton"
printf '"UserLocalConfigStore"\n{\n\t"Software"\n\t{\n\t\t"Valve"\n\t\t{\n\t\t\t"Steam"\n\t\t\t{\n\t\t\t\t"apps"\n\t\t\t\t{\n\t\t\t\t\t"1306180"\n\t\t\t\t\t{\n\t\t\t\t\t\t"LaunchOptions"\t\t"-x"\n\t\t\t\t\t}\n\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n}\n' > "$V"
printf '#!/bin/sh\nexit 1\n' > "$T/bin/pgrep"                        # Steam isn't running
printf '#!/bin/sh\necho "$@" >> "%s"\n' "$T/steam.log" > "$T/bin/steam"
printf '#!/bin/sh\n:\n' > "$T/bin/sleep"
chmod +x "$T/bin"/* "$PROTON/proton" "$RT/_v2-entry-point"
run() { BRCRP_IN_TERMINAL=1 HOME="$H" XDG_DATA_HOME= BRCRP_STEAM="$STEAM" PATH="$T/bin:$PATH" DISPLAY= WAYLAND_DISPLAY=wayland-0 bash "$@"; }
SELF="$H/.local/share/brc-remote-play/remote-play.sh"
option() { sed -n 's/^[ \t]*"LaunchOptions"[ \t]*//p' "$V"; }

echo "== set up"
echo | run "$REPO_DIR/remote-play/remote-play.sh" >/dev/null 2>&1; sleep 0.2
check "launch option calls the installed copy, theirs kept" '[ "$(option)" = "\"\\\"$SELF\\\" --steam %command% -x\"" ] && [ -x "$SELF" ]'
check "Steam asked to start the other game" 'grep -q rungameid/1306180 "$T/steam.log"'
echo "== Steam starts it"
run "$SELF" --steam false
check "the game runs with Proton as itself" '[ "$(sed -n 1p "$T/ran")" = "1353230|1353230|winhttp=n,b|$LIB/steamapps/compatdata/1353230|none" ] && [ "$(sed -n 2p "$T/ran")" = "waitforexitandrun $GAME/Bomb Rush Cyberfunk.exe" ]'
check "saves backed up" '[ -f "$H/.local/share/brc-remote-play/saves-before-last-session/save" ]'
rm "$T/ran"; run "$SELF" --steam touch "$T/other"
check "the next start is the other game" '[ -f "$T/other" ] && [ ! -e "$T/ran" ]'
echo "== without the mod"; rm "$GAME/winhttp.dll"
check "says to install it" 'run "$REPO_DIR/remote-play/remote-play.sh" </dev/null 2>&1 | grep -q installer'
echo "== undo"
run "$REPO_DIR/remote-play/remote-play.sh" --undo >/dev/null 2>&1
check "as before" '[ "$(option)" = "\"-x\"" ] && [ ! -e "$SELF" ]'

[ $FAILED = 0 ] && echo "All passed." || echo "Something failed."
exit $FAILED
