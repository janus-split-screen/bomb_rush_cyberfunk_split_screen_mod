Split Screen for Bomb Rush Cyberfunk - installing

Unpack the whole zip first, then close the game and Steam.

Windows
  Double click install_windows.bat.
  If Windows says it protected your PC: More info, Run anyway.

Linux and Steam Deck (the game runs with Proton)
  Double click "Install on Linux" (on a Steam Deck in desktop mode), or run
  install_linux.sh: right click, Run in Konsole / Run as a program.
  Or in a terminal in this folder:  bash install_linux.sh

Mac (the game has no Mac version: it must be installed in CrossOver, Whisky or another Wine)
  Double click install_mac.command.
  If macOS refuses to open it: right click, Open. On newer macOS: System Settings,
  Privacy & Security, Open Anyway.
  Or in Terminal:  bash install_mac.command

The installer finds the game, downloads BepInEx (the mod loader) if it isn't there,
puts the mod in, backs up your saves and makes the game load the mod. If it can't
find the game, drag the game's folder into the window when it asks.

To update: run the installer of the newer zip.
To remove: run the installer with -Uninstall (Windows: in a command prompt,
install_windows.bat -Uninstall) or --uninstall (Linux and Mac).

Playing with friends online (Windows and Linux): see remote-play/README.md.
