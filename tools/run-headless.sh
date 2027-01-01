#!/usr/bin/env bash
# Runs the dev copy with the test harness in a virtual, invisible KWin session. It has its own
# runtime directory, home, D-Bus, Proton prefix and no sound, and it sees no input devices at all:
# neither real controllers nor virtual ones that belong to other projects.
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
export BRCSS_PORT=${BRCSS_PORT:-47950} STEAM_COMPAT_DATA_PATH=${COMPAT:-$DEV/compat-test}
RUN=$(mktemp -d /tmp/brcss-run.XXXXXX); chmod 700 "$RUN"
trap '[ -n "${PID:-}" ] && kill "$PID" 2>/dev/null; rm -rf -- "$RUN"' EXIT; trap 'exit 143' TERM INT
REAL_HOME=$HOME
export HOME=$DEV/home XDG_RUNTIME_DIR=$RUN XDG_CONFIG_HOME=$DEV/home/.config XDG_DATA_HOME=$DEV/home/.local/share XDG_CACHE_HOME=$DEV/home/.cache
mkdir -p "$STEAM_COMPAT_DATA_PATH" "$XDG_CONFIG_HOME" "$XDG_DATA_HOME" "$XDG_CACHE_HOME"
unset DISPLAY WAYLAND_DISPLAY DBUS_SESSION_BUS_ADDRESS XAUTHORITY SESSION_MANAGER SteamClientLaunch
export PULSE_SERVER=unix:/nonexistent ALSA_CONFIG_PATH=$DEV/silent-asound.conf
printf 'pcm.!default { type null }\nctl.!default { type null }\n' > "$ALSA_CONFIG_PATH"
cat > "$RUN/game.sh" <<EOF
#!/usr/bin/env bash
cd "$GAME" && "$PROTON" run "./$EXE" -screen-fullscreen 0 -screen-width ${W:-1280} -screen-height ${H:-720} ${GAME_ARGS:-}; echo "game ended with \$?"
EOF
chmod +x "$RUN/game.sh"
# A /tmp of its own, so X display numbers and lock files can't collide with the desktop's.
hide=(--tmpfs /dev/input --tmpfs /run/udev --perms 1777 --tmpfs /tmp --perms 1777 --dir /tmp/.X11-unix --bind "$RUN" "$RUN")
for d in /dev/uinput /dev/hidraw*; do [ -e "$d" ] && hide+=(--dev-bind /dev/null "$d"); done
# Other people's mods run as we do: CAGE=1 lets them write nowhere but in the dev folder, and hides the rest of the home folder.
root=(--dev-bind / /)
[ -z "${CAGE:-}" ] || root=(--ro-bind / / --dev-bind /dev /dev --tmpfs /run/user --tmpfs "$REAL_HOME" --ro-bind "$STEAM_COMPAT_CLIENT_INSTALL_PATH" "$STEAM_COMPAT_CLIENT_INSTALL_PATH" --bind "$DEV" "$DEV" --ro-bind "$HERE" "$HERE")
[ -z "${CAGE:-}" ] || for r in "$STEAM_COMPAT_CLIENT_INSTALL_PATH"/steamapps/common/{SteamLinuxRuntime,Proton}*; do [ ! -d "$r" ] || root+=(--bind "$r" "$r"); done
ulimit -c 0
# Its own PID namespace, so that stopping bwrap stops everything that was started in it, and nothing else.
bwrap "${root[@]}" --proc /proc --unshare-pid "${hide[@]}" --die-with-parent -- \
  dbus-run-session --config-file="$HERE/dbus-empty.conf" -- kwin_wayland --virtual --xwayland --no-lockscreen --no-global-shortcuts \
  --width 1920 --height 1080 --socket brcss-test --exit-with-session "$RUN/game.sh" &
PID=$!
wait "$PID"
