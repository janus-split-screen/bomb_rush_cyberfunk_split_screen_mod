#!/usr/bin/env bash
# Packs the Janus handler as dist/bomb-rush-cyberfunk-janus-<version>.zip,
# to be unpacked into ~/.config/janus/games/.
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
cd "$HERE/.."
v=$(sed -n 's/.*Version = "\(.*\)".*/\1/p' SplitScreen/Plugin.cs)
mkdir -p dist
rm -f dist/bomb-rush-cyberfunk-janus-*.zip*
(cd janus && zip -qrX "../dist/bomb-rush-cyberfunk-janus-$v.zip" bomb-rush-cyberfunk)
(cd dist && sha256sum "bomb-rush-cyberfunk-janus-$v.zip" | tee "bomb-rush-cyberfunk-janus-$v.zip.sha256")
