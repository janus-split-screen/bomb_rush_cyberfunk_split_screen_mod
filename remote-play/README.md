# Split screen over Steam Remote Play Together

Friends who aren't in the room can play on your screen. This needs the Split Screen mod: run the installer first.

Bomb Rush Cyberfunk doesn't have Remote Play Together, so this starts it in place of a game of yours that does.

## You need

- The mod installed (the installer beside this folder).
- Bomb Rush Cyberfunk from Steam, started once up to the title screen.
- [Retrocycles](https://store.steampowered.com/app/1306180/), which is free and about 40 MB. The script offers to install it.
  Another installed game with *Remote Play Together* on its store page works too.
- Windows or Linux (also Steam Deck). Not a Mac.

## Use

- **Windows:** double-click `remote-play.cmd`.
- **Linux:** run `remote-play.sh` from your file manager (it opens a terminal), or `bash remote-play.sh`.

The first time, press Enter to use Retrocycles, or pick one of your games. Steam is closed and opened again to set that game's launch options. The game then starts.
Press **Shift+Tab**, pick a friend and choose **Remote Play Together**. Your friend presses **Start** on their controller to join.

Next time, run it again. Pressing Play on the other game in Steam starts that game as usual.

`--list` shows which games can be used. `--undo` puts the launch options back and removes what was made. Run it before you choose another game.

## What it does

- Sets the other game's launch options so that they call a small copy of this script. What was there before is kept, and
  `localconfig.vdf.before-remote-play` is a copy of Steam's file.
- Starts the game from its own folder; on Linux with the Proton it was last started with.
- While the game runs, has Steam treat the controllers as it does for the game itself (its *Properties > Controller*),
  not as for the other game. Retrocycles' layout would turn them into a keyboard.
- Plays with your real saves. A copy of them from before the last session is in `saves-before-last-session`, next to the installed script:
  `~/.local/share/brc-remote-play` or `%LOCALAPPDATA%\brc-remote-play`.
- Asks the Steam store which of your installed games have Remote Play Together.

## If something doesn't work

- **A controller does nothing, or types:** in the game's *Properties > Controller*, pick a *Gamepad* layout for it.
- **Guests read "input is temporarily disabled":** Steam can't record the game. On Linux with Wayland, the script already
  avoids this; if it happens anyway, start Steam with `steam -pipewire`.
- **The game doesn't start:** see `last-run.log` in the folder above.

Steam doesn't offer this for Bomb Rush Cyberfunk itself, and an update of Steam could stop it from working. While you play this way,
Steam counts the time for the other game. Start Bomb Rush Cyberfunk normally now and then so that Steam Cloud uploads your saves.
