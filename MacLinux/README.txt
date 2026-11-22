MINDNIGHT Mods for macOS and Linux
===================================

This package installs BepInEx (the mod loader) and the mods into your MINDNIGHT folder:
  - Quality Of Life : notes and suspicion tags on players, hammer, country flags, chat tools, game timer...
  - Payload         : a MAINFRAME game mode with one more role (every player needs it)

On Windows, use MindnightModsLauncher.exe instead.


INSTALL (about one minute)
--------------------------
1. Close MINDNIGHT.
2. Extract this whole folder anywhere (keep the "mods" and "bepinex" folders next to install.sh).
3. Open a terminal in this folder and run:

       bash install.sh

   It shows what is installed and what is missing, then choose "1) Install / update".
   On a Mac: Applications > Utilities > Terminal, type "bash " (with a space), drag install.sh
   into the window, press Enter.

4. Set the Steam launch option, once. Without it the mods do NOT load:
   in Steam, right-click MINDNIGHT > Properties > General > Launch Options, and paste
   what the script shows (it also copies it to your clipboard when it can):

       Linux / Steam Deck : ./run_bepinex.sh %command%
       macOS              : "<your MINDNIGHT folder>/run_bepinex.sh" %command%

5. Start MINDNIGHT from Steam. "Quality Of Life ... loaded" at the bottom of the main menu means it works.


OTHER COMMANDS
--------------
  bash install.sh --status      what is installed, what is missing, and how to fix it
  bash install.sh --disable     play vanilla (the launch option can stay)
  bash install.sh --enable      turn the mods back on
  bash install.sh --uninstall   remove BepInEx and every mod (then clear the launch option)
  bash install.sh --game "/path/to/MINDNIGHT"   if your game is in an unusual place

To update the mods, download the new package and run "bash install.sh" again.


SOMETHING DOESN'T WORK?
-----------------------
- Run "bash install.sh --status": every line marked [ -- ] or [ !! ] says what to do.
- Steam won't start the game after an uninstall: clear the launch option.
- macOS blocks a file: the script already removes the "downloaded file" flag on BepInEx;
  if it still happens, run: xattr -dr com.apple.quarantine "<your MINDNIGHT folder>"
- BepInEx writes a log in <your MINDNIGHT folder>/BepInEx/LogOutput.log.

Everything stays in your MINDNIGHT folder. The mods only change what you see in your own game.
