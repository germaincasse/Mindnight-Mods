# PlimpMods

Community mods for [MINDNIGHT](https://store.steampowered.com/app/667870/MINDNIGHT/), plus PlimpMods, a small launcher that installs them and keeps them up to date.

Made by **Plimpton**. If you like it, you can [buy me a coffee!](https://ko-fi.com/germaincasse)

![A PAYLOAD game with Quality Of Life: player numbers and flags, hammer, game timer and mode, notes popup, chat tabs](docs/screenshot.png)

## Download

### [plimpmods.pages.dev](https://plimpmods.pages.dev)

Windows: **PlimpMods-x.y.z.exe** (or **PlimpMods-Windows-vX.zip**, the same launcher with a short guide). macOS: **PlimpMods-macOS-vX.zip**. Linux / Steam Deck: **PlimpMods-Linux-vX.zip**.

Windows 10/11, nothing else to install.

> Unofficial project, not affiliated with No Moon. Everything runs on your side only: the mods add information and tools to your own screen, never send anything extra to the server, and never show hidden information.

## Install (players)

1. Download **`PlimpMods-x.y.z.exe`** from the site (link above) and put it wherever you like.
2. Run it. It finds your MINDNIGHT install, sets up [BepInEx](https://github.com/BepInEx/BepInEx) (the mod loader) and downloads the mods.
3. Click **PLAY MODDED** (it installs or updates the ticked mods, then starts the game), or **PLAY VANILLA** to play without mods. With no mod ticked, only PLAY VANILLA is offered.

The launcher checks for updates every time you open it, for itself and for the mods, and always installs the latest version. You can also start the game from Steam as usual: the mods load if the last launch was modded. If your mods are older than the latest release, the game shows UPDATE REQUIRED and can't be played until you update them with the launcher. **[reset mod settings]** puts every mod setting back to its default.

Windows may warn you the first time because the launcher is not signed: click "More info" then "Run anyway".

### What the launcher does on your PC

The launcher is built from the source code in this repository (`Launcher/`), nothing else. It:

- looks for MINDNIGHT in your Steam libraries (or the folder you pick);
- downloads the official [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) archive from the BepInEx GitHub releases and unzips it into the MINDNIGHT folder (only there);
- downloads the mod DLLs and its own updates from plimpmods.pages.dev, and checks every file against the SHA-256 listed in the release's `manifest.json` before using it (plus the site's background image, shown behind the launcher);
- starts the game through Steam.

It does not run in the background, does not need admin rights, and does not touch anything outside the MINDNIGHT folder and its own folder in `%APPDATA%` (`MindnightModsLauncher`, with its settings and the background image). You can check a downloaded file with `Get-FileHash <file>` in PowerShell and compare it with `manifest.json`, or build everything yourself (see "For developers").

### macOS and Linux

Download **PlimpMods-macOS-vX.zip** or **PlimpMods-Linux-vX.zip** from [plimpmods.pages.dev](https://plimpmods.pages.dev), extract it, and double-click **PlimpMods** (no terminal needed). It shows what is installed and what is missing, installs BepInEx and the mods, and sets the Steam launch option for you when Steam is closed (otherwise it copies it to your clipboard). macOS asks to confirm the first time because the app isn't signed by Apple; the README inside each package explains every step, and `bash install.sh` does the same in a terminal.

## Quality Of Life

Click the **QoL** icon in the main menu, or press **Escape** in game, to open the settings. The display options (player position, hammer, flags, node pips, timestamps, text size, timer) and the login fix can be changed there, all on one screen.

**Players**
- **Player position**: `1. Name`, counted from the first proposer, counter-clockwise.
- **Right-click a player** to open their card (drag it anywhere, it remembers its place for each player; click elsewhere to close): notes, your opinion of them (one icon, from red to green: hacker, suspect, a bit sus, unsure, like, trust, agent), as many traits as you want (chaotic, silent, chatty, leader, follower, smart, rookie, emotional, stubborn, troll), an Alpha / Beta guess in Alphas games, and the nodes they went on (green = secured, red = hacked). CLEAR removes every icon. The icons show under the player's name, with a sheet of paper if you took notes on them. Notes and icons only last for the game: the next one always starts blank (they only come back if you reconnect to the same game).
- **Hammer icon** (under the vote square) on the player who makes the last proposal of the node if nobody passes.
- **Country flags** read from each player's public Steam profile, in lobbies and in custom games. When the names are anonymous (quick play, animal names...) no flag is shown, so nobody is identified. With shuffled nicknames, the flag follows the nickname you see, not the person behind it.

**Chat**
- **Notes tab** next to CHAT and VOTE HISTORY, for your own notes on the game (erased when it ends).
- **Timestamps** (optionally with seconds) and a **filter** to read one player, or a discussion between two or three (click their numbers above the chat).
- **Resizable chat**: drag the icon above its top right corner (double-click to reset), up to a large part of the screen; the messages use the full width. "Chat resize" turns it off, "Reset chat size" goes back to the original size, and the chat starts at that size every time the game launches. A slider sets the **text size**.
- **Export** at the end of the game: a text file with players, roles, nodes, votes, the timestamped chat and your notes (saved in `Documents/MINDNIGHT QualityOfLife`).

**Game**
- **Node team pips**: next to each finished node, colored pips show who was on the team.
- **Game timer**: total game time, kept if you disconnect and reconnect.
- **Time limit**: under CREATE GAME, the host of a custom lobby can set a time limit (15 min, 30 min, 1 h, 2 h, 3 h or a custom time) that the other players see. Nothing stops the game: the game timer shows the total time and a progress bar, blinks red every 30 minutes, turns red for the last 5 minutes and blinks for the last one. A short text warns at 5 minutes, at 1 minute and when no time remains, and the chat says at the end if the game finished in time. The limit is kept from game to game as long as the lobby stays together; a new lobby has none.
- **Better vote history**: the VOTE HISTORY tab lists every proposal of every node (who proposed, the team, the votes).
- **Pause menu**: Escape opens the mod settings, with the game's sound sliders, Resume and Leave game.
- **Login fix**: waits for Steam to validate the login ticket before sending it, and retries more. It also tells you when Steam itself is offline (a common cause of being stuck on "Authorizing...").
- **Offline test game**: from the small button of the PLAY menu, a fake local game with 5 to 10 bots in the game mode of your choice (DEFAULT, BLIND HACKER, MAINFRAME, plus PAYLOAD and ALPHAS when More Game Modes is installed) that plays every phase (talk, proposals, votes, missions), to try everything without the server. Pick your role (agent, hacker, Admin, Nuker, Scriptie, Payload... depending on the mode) or leave it random. The bots talk too, and blame their team when they lose.
- **Tournament rules**: the host of a custom lobby can ban Quality Of Life features and the mods that are not part of PlimpMods with the **QoL Rules** button (Mod Options column, left of the game options). The other players of the lobby see the rules (read only), and the host can export them to a file and import them, to give the same rules to every tournament host. When the game starts, the players who have the mod get those features turned off and locked (crossed out in the settings) until the end of the game. Country flags can't be banned: they only show names that are already visible.

## More Game Modes

New game modes for custom lobbies. The game server doesn't know them: it plays a normal game, and the mods hand out the rest themselves through short coded messages in the chat. The mods read those messages but never show them; only players without the mod see them. **Every player in the lobby needs the More Game Modes mod** (ticked by default in the launcher). The host picks the mode in the custom lobby's **GAME MODE** list; a mode is greyed out when the number of players doesn't fit.

### Payload (5 to 8 players)

**MAINFRAME with one more role, the Payload.** The Payload is an agent who knows two names: one is the Admin, the other is the Scriptie (the Nuker below 7 players), but not which is which.

- The host picks **Payload** in GAME MODE (the server sees a normal MAINFRAME game; the host's mod tells the other mods with a coded message in the lobby chat, which players with the mod don't see).
- When the game starts, every mod posts a short coded `[PAYLOAD] ...` message, encrypted for each player: only the Payload's mod can read who the two are. The Admin's mod picks a regular agent as the Payload; the Payload then sees their role at the top left, and the two players as "Admin or Scriptie" (or "Admin or Nuker").
- Player 1 confirms in the chat that the Payload mode is ready. If something went wrong, anyone can type `!payload` (or `/payload`) to hand the role out again. Once it worked, the command does nothing, so nobody can disrupt the game.
- At the end of the game, every mod shows who the Payload was.

### Alphas (5 to 7 players)

**DEFAULT where every player is secretly Alpha or Beta.**

- Alpha hackers must hack, Beta hackers secure. A Beta hacker always secures when an Alpha teammate is on the node; otherwise they may hack a node of 3 or more players, or a 2-player node once 2 nodes are already secured. Hacking turns them Alpha for the rest of the game.
- Hackers know each other's alignment; nobody else sees anyone's alignment before the end.
- The mod blocks the forbidden HACK or SECURE button with a black cross.
- Experimental: the rules may still change.
- When the game starts, player 1's mod hands out the alignments in short coded `[ALPHAS] ...` messages (the mods read them without showing them), every other mod answers, and the chat says when the mode is ready (or whose mod didn't answer). Anyone can type `!alphas` (or `/alphas`) to try again; once it worked, the command does nothing.
- 5 players: 2 Alphas, 2 Betas, 1 random. 6 players: 3 Alphas, 2 Betas, 1 random. 7 players: 3 Alphas, 3 Betas, 1 random.
- At the end of the game, every mod reveals everyone's alignment.

## Uninstall

Untick a mod in the launcher, or in the game by clicking the "loaded" lines at the bottom of the main menu, to stop loading it from the next start. **PLAY VANILLA** plays the game without mods. **[uninstall all]** in the launcher removes BepInEx and every mod from the MINDNIGHT folder (your exported games in Documents are kept). By hand: delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt` and the `BepInEx` folder from the MINDNIGHT folder.

## For developers

- `QualityOfLife/`: the BepInEx 5 plugin (C#, Harmony patches, uGUI built at runtime).
- `MoreGamemodes/`: the More Game Modes plugin, with the Payload and Alphas game modes (works with or without QualityOfLife; with both installed, the offline test game offers PAYLOAD and ALPHAS modes).
- `Launcher/`: the PlimpMods launcher (WinForms, .NET Framework 4.8, no install needed; builds `PlimpMods.exe`).
- `tools/make-release.ps1`: builds everything and writes `dist/` (files + `manifest.json` with versions and SHA-256). Every build file carries its version in its name, except `manifest.json`, which the launcher reads.
- `tools/test-launcher.bat`: runs the launcher of `dist/` on the files of `dist/` (nothing comes from the site). `tools/deploy-pages.ps1` publishes `dist/` on the site (Cloudflare account needed).

Build: `dotnet build QualityOfLife -c Release` and `dotnet build MoreGamemodes -c Release` (each copies its DLL into the game's `BepInEx/plugins` if found), then `dotnet build Launcher -c Release` (the launcher embeds both mods and BepInEx, so it can install everything without a network).

## Credits

- [BepInEx](https://github.com/BepInEx/BepInEx) and [HarmonyX](https://github.com/BepInEx/HarmonyX).
- The launcher uses the **Munro** font by Ten by Twenty (Ed Merritt), under the SIL Open Font License 1.1 (see `Launcher/Resources/MUNRO-OFL.txt`).
- Country flag images from [Flagpedia / flagcdn](https://flagpedia.net) (national flags are in the public domain).
- The launcher and site background is MINDNIGHT's official wallpaper, served by plimpmods.pages.dev (it is not in this repository).

## License

GPL-3.0, see [LICENSE](LICENSE).
