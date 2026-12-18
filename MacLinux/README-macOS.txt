PlimpMods: MINDNIGHT mods for macOS
===================================

Installs BepInEx (the mod loader) and the mods into MINDNIGHT:
  - Quality Of Life : notes and icons on players, hammer, country flags, chat tools, game timer...
  - More Game Modes  : the Payload and Alphas game modes for custom lobbies (every player needs it)


INSTALL
-------
1. Close MINDNIGHT. Close Steam too (Steam > Exit): the launcher can then set the Steam launch option for you.
2. Double-click "PlimpMods".
   The first time, macOS says it can't check the app (it isn't signed by Apple):
     - macOS 15 and later: System Settings > Privacy & Security, scroll down, "Open Anyway" next to
       "PlimpMods", then open it again.
     - older macOS: right-click (or Ctrl-click) the app > Open > Open.
3. The launcher shows what is installed and what is missing. Choose "Install / update the mods",
   pick the mods, and it does the rest (BepInEx, mods, Steam launch option).
4. Start Steam and MINDNIGHT. "Quality Of Life ... loaded" at the bottom of the main menu means it works.

Open the launcher again any time to update, turn the mods off (vanilla), turn them back on, or uninstall.
It updates itself and the mods every time you open it (from https://plimpmods.pages.dev).
Close MINDNIGHT first: the mods can't be updated while the game is running.
Starting the game from Steam does NOT update the mods: open PlimpMods when a new version is out.


IF STEAM WAS OPEN
-----------------
The launcher asks you to close Steam and click Retry, or to set the launch option yourself
(it copies it to your clipboard): in Steam, right-click MINDNIGHT > Properties > General > Launch Options:

    "<your MINDNIGHT folder>/run_bepinex.sh" %command%


SOMETHING DOESN'T WORK?
-----------------------
- Open the launcher again: every line marked [--] says what to do.
- The mods don't update: download PlimpMods again from https://plimpmods.pages.dev and open the new one
  (PlimpMods downloaded before November 25, 2026 can't update itself).
- Terminal version (same steps, with details):
      bash PlimpMods.app/Contents/Resources/install.sh
- The launcher writes what it does in ~/Library/Logs/PlimpMods.log (Finder: Go > Go to Folder, paste
  ~/Library/Logs). Send this file if you ask for help.
- BepInEx writes a log in <your MINDNIGHT folder>/BepInEx/LogOutput.log.
- Steam won't start the game after an uninstall: clear the launch option in Steam.

Everything stays in your MINDNIGHT folder (and the game's Steam launch option; a backup of
Steam's localconfig.vdf is kept next to it as localconfig.vdf.mindnight-mods.bak).
