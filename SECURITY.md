# Security

## What is published here

- `PlimpMods-x.y.z.exe` (the launcher): built from `Launcher/` with `tools/make-release.ps1`. It installs BepInEx (downloaded from the official BepInEx GitHub releases) and the mods into the MINDNIGHT folder, checks every download against the SHA-256 in the release's `manifest.json`, and starts the game through Steam.
- `QualityOfLife.dll`: built from `QualityOfLife/`. A client-side BepInEx plugin that only changes what you see in your own game. It sends nothing extra to the game server and shows no hidden information.
- `MoreGamemodes.dll`: built from `MoreGamemodes/`. A client-side BepInEx plugin that adds game modes for custom lobbies (Payload, Alphas). The mods of the players in the game coordinate through short coded messages in the game chat, sent like any other chat message; it opens no other connection.

Every release file can be rebuilt from this repository (see "For developers" in the README) and compared with the SHA-256 listed in `manifest.json`.

## Reporting a problem

If you think a release file is harmful, was tampered with, or does something it should not, please open an issue in this repository with the file name, the release tag and what you observed. For something that should not be public, use the repository's "Report a vulnerability" button (Security tab) to contact the maintainer privately.
