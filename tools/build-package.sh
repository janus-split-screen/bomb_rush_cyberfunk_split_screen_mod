#!/usr/bin/env bash
# The build that is packed: without the test menu, and not copied into the dev copy.
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
"$DOTNET_ROOT/dotnet" build "$HERE/../SplitScreen" -c Release -p:Package=true -o "$HERE/../SplitScreen/bin" -v q --nologo -clp:NoSummary
