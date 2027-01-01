#!/usr/bin/env bash
# Compiles a C# snippet (a file with a static Run()) against the game and the mod, and runs it in
# the running test game. Usage: snippet.sh file.cs [timeout in seconds]
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
OUT=$(mktemp -d "$DEV/snip.XXXXXX"); trap 'rm -rf -- "$OUT"' EXIT
REF=$HOME/.nuget/packages/microsoft.netframework.referenceassemblies.net472/1.0.3/build/.NETFramework/v4.7.2
M="$GAME/Bomb Rush Cyberfunk_Data/Managed"
args=(-nologo -target:library -unsafe -langversion:latest -nostdlib -noconfig -nowarn:CS0436,CS1701,CS1702,CS0162,CS0168,CS0219 "-out:$OUT/s$RANDOM$RANDOM.dll")
for a in mscorlib System System.Core; do args+=("-r:$REF/$a.dll"); done
args+=("-r:$M/netstandard.dll")
for f in ${REFS:-}; do args+=("-r:$f"); done     # further assemblies, e.g. of other mods
for f in "$M"/UnityEngine*.dll "$M"/Unity.*.dll "$M/Rewired_Core.dll" "$M/DOTween.dll" "$M/Assembly-CSharp-firstpass.dll" "$GAME/BepInEx/core/0Harmony.dll" "$GAME/BepInEx/core/BepInEx.dll"; do args+=("-r:$f"); done
for f in "$HERE"/../Harness/obj/Release/PublicizedAssemblies/*/*.dll "$GAME"/BepInEx/plugins/*.dll; do args+=("-r:$f"); done
"$DOTNET_ROOT/dotnet" "$(ls -d "$DOTNET_ROOT"/sdk/*/Roslyn/bincore/csc.dll | tail -1)" "${args[@]}" "$1" "$HERE/unsafe.cs"
if [ -n "${JANUS_SESSION:-}" ]; then     # in janus-session.sh, whose network is its own
  rm -f "$DEV/janus-answer"; echo "snippet $(ls "$OUT"/*.dll) ${2:-60}" > "$DEV/janus-command"
  for _ in $(seq $((${2:-60} * 5 + 25))); do [ -e "$DEV/janus-answer" ] && break; sleep 0.2; done
  cat "$DEV/janus-answer"
else
  python3 -I "$HERE/send.py" "Z:$(ls "$OUT"/*.dll)" "${2:-60}"
fi
