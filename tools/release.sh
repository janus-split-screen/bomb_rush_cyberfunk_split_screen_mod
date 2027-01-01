#!/usr/bin/env bash
# Makes everything a release consists of, in dist/: the zip with the installers, the one of the Janus handler, and the mod by
# itself, which the Janus handler downloads from the newest release. Raise the version for every change that should reach people.
# --publish [notes.md] also makes a GitHub release of the version in SplitScreen/Plugin.cs (commit first).
set -eu
cd "$(dirname "${BASH_SOURCE[0]}")/.."
[ "${1:-}" != --publish ] || [ -z "$(git status --porcelain -- . ':!dist')" ] || { echo "Commit first."; exit 1; }
tools/package.sh
tools/package-janus.sh
cp SplitScreen/bin/SplitScreen.dll dist/
[ "${1:-}" = --publish ] || exit 0
v=$(sed -n 's/.*Version = "\(.*\)".*/\1/p' SplitScreen/Plugin.cs)
git push
gh release create "v$v" "dist/SplitScreen-$v.zip" "dist/bomb-rush-cyberfunk-janus-$v.zip" dist/SplitScreen.dll --target "$(git rev-parse HEAD)" --title "$v" --notes-file "${2:-tools/release-notes.md}"
