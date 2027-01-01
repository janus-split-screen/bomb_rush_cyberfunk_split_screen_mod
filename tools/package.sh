#!/usr/bin/env bash
# Builds the mod and packs it with the installers as dist/SplitScreen-<version>.zip. No game files in it.
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
cd "$HERE/.."
"$HERE/build-package.sh"
v=$(sed -n 's/.*Version = "\(.*\)".*/\1/p' SplitScreen/Plugin.cs); [ -n "$v" ]
t=$(mktemp -d); trap 'rm -rf -- "$t"' EXIT
d="$t/SplitScreen-$v"; mkdir -p "$d" dist
cp installer/* SplitScreen/bin/SplitScreen.dll README.md "$d/"
cp -r remote-play "$d/"
sed -i 's/\r*$/\r/' "$d"/*.bat "$d"/*.ps1 "$d"/*.txt "$d"/remote-play/*.cmd "$d"/remote-play/*.ps1    # for Notepad and cmd
chmod 755 "$d"/*.sh "$d"/*.command "$d"/*.desktop "$d"/remote-play/*.sh
rm -f dist/SplitScreen-*.zip*
(cd "$t" && zip -qrX "$OLDPWD/dist/SplitScreen-$v.zip" "SplitScreen-$v")
(cd dist && sha256sum "SplitScreen-$v.zip" | tee "SplitScreen-$v.zip.sha256")
