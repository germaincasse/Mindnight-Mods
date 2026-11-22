# Mindnight Mods

Community mods for [MINDNIGHT](https://store.steampowered.com/app/667870/MINDNIGHT/), plus a small launcher that installs them and keeps them up to date.

Made by **Plimpton**. If you like it, you can [buy me a coffee!](https://ko-fi.com/germaincasse)

## Download

### [Download MindnightModsLauncher.exe](https://github.com/germaincasse/Mindnight-Mods/releases/latest/download/MindnightModsLauncher.exe)

Windows 10/11, nothing else to install. All versions are on the [Releases page](https://github.com/germaincasse/Mindnight-Mods/releases).

> Unofficial project, not affiliated with No Moon. Everything runs on your side only: the mods add information and tools to your own screen, never send anything extra to the server, and never show hidden information.

## Install (players)

1. Download **`MindnightModsLauncher.exe`** (link above) and put it wherever you like.
2. Run it. It finds your MINDNIGHT install, sets up [BepInEx](https://github.com/BepInEx/BepInEx) (the mod loader) and downloads the mods.
3. Click **PLAY**.

The launcher checks for updates every time you open it, for itself and for the mods. You can also start the game from Steam as usual: once installed, the mods load anyway. Untick **MODS ENABLED** in the launcher to play the vanilla game.

Windows may warn you the first time because the launcher is not signed: click "More info" then "Run anyway".

## QualityOfLife

Press **F8** in game (or click the heart icon in the main menu) to open the settings. Every feature can be switched on or off, sorted in PLAYERS, CHAT and GAME tabs.

**Players**
- **Player numbers**: `1 - Name`, counted from the first proposer, counter-clockwise.
- **Right-click a player** to open their card: notes, suspicion tags (trust, unsure, suspect, hacker) and the nodes they went on (green = secured, red = hacked).
- **Hammer icon** on the player who makes the last proposal of the node if nobody passes.
- **Country flags** read from each player's public Steam profile, in custom lobbies and in game (in quick play games the game only reveals Steam accounts at the end).
- **Node team pips**: next to each finished node, colored pips show who was on the team.

**Chat**
- **Notes tab** next to CHAT and VOTE HISTORY, for your own notes on the game.
- **Timestamps** (optionally with seconds) and a **filter** to read a single player.
- **Resizable chat**: drag the icon above its top right corner (double-click to reset), and a **bigger text** option.
- **Export** at the end of the game: a text file with players, roles, nodes, votes, the timestamped chat and your notes (saved in `Documents/MINDNIGHT QualityOfLife`).

**Game**
- **Game timer**: total game time, kept if you disconnect and reconnect.
- **Login fix**: waits for Steam to validate the login ticket before sending it, and retries more. It also tells you when Steam itself is offline (a common cause of being stuck on "Authorizing...").
- **Offline test game**: from the PLAY menu, a fake local game with 5 to 10 players to try everything without the server.

## Uninstall

Untick **MODS ENABLED** in the launcher, or delete `winhttp.dll` from the MINDNIGHT folder. To remove everything, also delete the `BepInEx` folder and `doorstop_config.ini`.

## For developers

- `QualityOfLife/`: the BepInEx 5 plugin (C#, Harmony patches, uGUI built at runtime).
- `Launcher/`: the launcher (WinForms, .NET Framework 4.8, no install needed).
- `tools/make-release.ps1`: builds both and writes `dist/` (files + `manifest.json` with versions and SHA-256). Publish them as a GitHub release; the launcher reads `releases/latest/download/manifest.json`.

Build: `dotnet build QualityOfLife -c Release` (copies the DLL into the game's `BepInEx/plugins` if found) and `dotnet build Launcher -c Release`.

## Credits

- [BepInEx](https://github.com/BepInEx/BepInEx) and [HarmonyX](https://github.com/BepInEx/HarmonyX).
- The launcher uses the **Munro** font by Ten by Twenty (Ed Merritt), under the SIL Open Font License 1.1 (see `Launcher/Resources/MUNRO-OFL.txt`).
- Country flag images from [Flagpedia / flagcdn](https://flagpedia.net) (national flags are in the public domain).
- The launcher background is read from your own MINDNIGHT install, nothing from the game is redistributed here.

## License

GPL-3.0, see [LICENSE](LICENSE).
