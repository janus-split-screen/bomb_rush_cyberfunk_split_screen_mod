# BRC Split-Screen Multiplayer mod

Play Bomb Rush Cyberfunk in Split-Screen Multiplayer!

[Click to watch the trailer:](https://www.youtube.com/watch?v=QvqUHBIqsRQ)

<a href="https://www.youtube.com/watch?v=QvqUHBIqsRQ">
  <img src="media/thumbnail.jpg" width="480" alt="Bomb Rush Cyberfunk Split-Screen Multiplayer trailer">
</a>

The whole game is playable, and there are new PvP gamemodes.

Supports up to 4 players. One player can use the keyboard/mouse, or everyone can use controllers.

Want to play online? Steam Remote Play lets you do that - your friends can join online and stream the game.

# Features

- Play through the entire game in split-screen multiplayer.
- New multiplayer gamemodes, including Crown, Beacons, Graffiti battle, Score battle.
- Play online with Steam Remote Play.
- Mod compatibility, including with new maps and characters.

# Install

If you are on Linux or SteamOS, install easily with [Janus Split Screen](https://janus-split-screen.org).

For Windows/Mac/Linux, download the SplitScreen zip from the [latest release](https://github.com/janus-split-screen/bomb_rush_cyberfunk_split_screen_mod/releases/latest), unpack it, close the game and Steam, and run the installer for your operating system (install_windows.bat, install_linux.sh, install_mac.command). The game has no Mac version, so on a Mac it needs to be installed in CrossOver, Whisky or similar.

Alternatively, SplitScreen.dll can be loaded with BepInEx.

# Uninstall

Your saves stay normal saves. To remove the mod, run `install_windows.bat -Uninstall` on Windows, or the Linux or Mac installer with `--uninstall`.

# Remote play online

The mod adds local split-screen, but you can use Steam Remote Play Together to play online: your screen is shared with a friend, who controls one of the splits. Bomb Rush Cyberfunk doesn't allow Remote Play, so we have a workaround that starts it through a game that does. Windows and Linux only.

1. Install the mod with the installer from the release zip, and start the game once from Steam.
2. Download [Retrocycles](https://store.steampowered.com/app/1306180/) on Steam. It's free and only a few MB.
3. In the unpacked zip, open the `remote-play` folder and run the script for your system: `remote-play.cmd` (Windows) or `remote-play.sh` (Linux). Press Enter to use Retrocycles, and let it close Steam if it asks. Bomb Rush Cyberfunk launches.
4. Press Shift+Tab, pick a friend and choose **Remote Play Together**. Your friend presses **Start** on their controller to join.

# Janus Split Screen

For my fellow Linux/SteamOS users, I've been working on a new project, [Janus Split Screen](https://janus-split-screen.org). This is the all-in-one launcher that makes playing games in split screen super easy. Some games have mods like this, other games launch multiple copies and connect the multiplayer together. The program is easy to use, all the setup is automated, so you can just click Start on a controller and it works. Big games (40+ and counting) are natively compatible, such as Minecraft, Terraria, Hollow Knight, Silksong, Elden Ring, Rimworld, and many more.

# Links

- [KoFi](https://ko-fi.com/ilyaki)
- [Janus Split Screen](https://janus-split-screen.org) (Split screen all games on Linux/SteamOS).
