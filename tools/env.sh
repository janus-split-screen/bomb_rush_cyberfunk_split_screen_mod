# Shared by the other scripts.
# Paths of your own computer go into local.env beside this file (not in the repository).
[ ! -f "$(dirname "${BASH_SOURCE[0]}")/local.env" ] || . "$(dirname "${BASH_SOURCE[0]}")/local.env"
DEV=${BRC_DEV:-$HOME/.local/share/brc_dev}
export BrcPath=${BrcPath:-$DEV/game}   # what the mod is built against (common.props)
GAME=${BRC_GAME:-$DEV/game}     # another copy, e.g. one with other people's mods in it
EXE="Bomb Rush Cyberfunk.exe"
PROTON=${PROTON:-$HOME/.local/share/Steam/steamapps/common/Proton 11.0/proton}
export DOTNET_ROOT=${DOTNET_ROOT:-$HOME/.dotnet} DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export STEAM_COMPAT_CLIENT_INSTALL_PATH=$HOME/.local/share/Steam
# No Steam in the dev copy: it must not touch the real profile, achievements or cloud saves.
unset SteamAppId SteamGameId SteamAppUser
export WINEDLLOVERRIDES="winhttp=n,b" WINEDEBUG=${WINEDEBUG:--all}
