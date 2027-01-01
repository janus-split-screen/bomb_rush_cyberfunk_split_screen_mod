Local split screen for Bomb Rush Cyberfunk, up to four players, with new versus modes.

## Install

First, on every system: download the **SplitScreen zip** below (not "Source code"), **unpack it**, and **close the game and Steam**.

### Windows
- Double click **`install_windows.bat`**.
- If Windows says it protected your PC: **More info**, then **Run anyway**.

### Linux and Steam Deck
- Easiest: use [Janus Split Screen](https://janus-split-screen.org) instead of the zip.
- Otherwise double click **Install on Linux** (on a Steam Deck, in desktop mode).
- If that doesn't start, open a terminal in the unpacked folder and run `bash install_linux.sh`

### Mac
- The game has no Mac version: it has to be installed in CrossOver, Whisky or similar.
- Double click **`install_mac.command`**.
- If macOS refuses to open it: right click it, then **Open**. On newer macOS: **System Settings > Privacy & Security > Open Anyway**.

## Play
- Start the game from Steam and choose **Split screen** in the main menu.
- Each extra player presses **Start** on their controller.

## Update or remove
- Update: run the installer from the newer zip.
- Remove on Windows: run `install_windows.bat -Uninstall` in a command prompt.
- Remove on Linux: `bash install_linux.sh --uninstall`
- Remove on Mac: `bash install_mac.command --uninstall`

## Play online (Windows and Linux)
- Install the mod as above, and start the game once from Steam.
- Download [Retrocycles](https://store.steampowered.com/app/1306180/) on Steam (free).
- Open the `remote-play` folder and run `remote-play.cmd` (Windows) or `remote-play.sh` (Linux).
- Press **Shift+Tab**, pick a friend and choose **Remote Play Together**.

---
The other files are for Janus: its handler (`bomb-rush-cyberfunk-janus`) and `SplitScreen.dll`, which the handler downloads by itself.
