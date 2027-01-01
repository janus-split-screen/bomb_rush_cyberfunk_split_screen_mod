#!/usr/bin/env bash
# Plays the dev copy on the normal desktop with real controllers. It has its own Proton prefix and saves,
# separate from the real game and from the tests; of the test harness only the part that replaces Steam is active. SDL_* hides Steam's
# virtual copies of controllers, so one controller doesn't count as two.
# Arguments go to the game: tools/play.sh --ss-players 2 --ss-load last
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/env.sh"
unset BRCSS_PORT
export BRCSS_OFFLINE=1 STEAM_COMPAT_DATA_PATH=$DEV/play SDL_GAMECONTROLLER_IGNORE_DEVICES=0x28de/0x11ff
mkdir -p "$STEAM_COMPAT_DATA_PATH"
cd "$GAME"
exec "$PROTON" run "./$EXE" "$@"
