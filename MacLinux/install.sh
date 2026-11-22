#!/usr/bin/env bash
# MINDNIGHT Mods for macOS and Linux: installs BepInEx (the mod loader) and the mods into MINDNIGHT.
# Run it from a terminal:  bash install.sh
# Options:  --status  --install  --uninstall  --enable  --disable  --game "<MINDNIGHT folder>"  --yes
#
# Everything stays inside the MINDNIGHT folder. Nothing is sent anywhere.

set -u

HERE="$(cd "$(dirname "$0")" && pwd)"
BEPINEX_VERSION="__BEPINEX_VERSION__"
QOL_VERSION="__QOL_VERSION__"
PAYLOAD_VERSION="__PAYLOAD_VERSION__"
APP_ID="667870"

# ------------------------------------------------------------------ affichage

if [ -t 1 ] && command -v tput >/dev/null 2>&1 && [ "$(tput colors 2>/dev/null || echo 0)" -ge 8 ]; then
    B="$(tput bold)"; R="$(tput setaf 1)"; G="$(tput setaf 2)"; Y="$(tput setaf 3)"; C="$(tput setaf 6)"; N="$(tput sgr0)"
else
    B=""; R=""; G=""; Y=""; C=""; N=""
fi
say()   { printf '%s\n' "$*"; }
title() { printf '\n%s%s%s\n' "$B" "$*" "$N"; }
ok()    { printf '  %s[ OK ]%s %s\n' "$G" "$N" "$*"; }
bad()   { printf '  %s[ -- ]%s %s\n' "$R" "$N" "$*"; }
warn()  { printf '  %s[ !! ]%s %s\n' "$Y" "$N" "$*"; }
tip()   { printf '         %s> %s%s\n' "$C" "$*" "$N"; }
die()   { printf '\n%sError:%s %s\n' "$R" "$N" "$*"; exit 1; }

ask_yes() {   # ask_yes "question" default(y/n)
    local q="$1" def="${2:-y}" answer
    if [ "${ASSUME_YES:-0}" = "1" ]; then [ "$def" = "y" ]; return; fi
    if [ "$def" = "y" ]; then printf '%s [Y/n] ' "$q"; else printf '%s [y/N] ' "$q"; fi
    read -r answer || answer=""
    answer="$(printf '%s' "$answer" | tr '[:upper:]' '[:lower:]')"
    [ -z "$answer" ] && answer="$def"
    [ "$answer" = "y" ] || [ "$answer" = "yes" ]
}

# ------------------------------------------------------------------ systeme et jeu

OS="${MINDNIGHT_MODS_TEST_OS:-$(uname -s)}"   # variable de test seulement
case "$OS" in
    Darwin) PLATFORM="macos"; BEPINEX_ZIP="$HERE/bepinex/BepInEx_macos_universal_${BEPINEX_VERSION}.zip"; DOORSTOP_LIB="libdoorstop.dylib" ;;
    Linux)  PLATFORM="linux"; BEPINEX_ZIP="$HERE/bepinex/BepInEx_linux_x64_${BEPINEX_VERSION}.zip"; DOORSTOP_LIB="libdoorstop.so" ;;
    *) die "this script is for macOS and Linux. On Windows, use MindnightModsLauncher.exe." ;;
esac

steam_roots() {
    if [ "$PLATFORM" = "macos" ]; then
        printf '%s\n' "$HOME/Library/Application Support/Steam"
    else
        printf '%s\n' "$HOME/.steam/steam" "$HOME/.local/share/Steam" "$HOME/.steam/root" \
            "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" "$HOME/snap/steam/common/.local/share/Steam"
    fi
}

is_game_dir() {
    local d="$1"
    [ -d "$d" ] || return 1
    if [ "$PLATFORM" = "macos" ]; then ls -d "$d"/*.app >/dev/null 2>&1; else [ -d "$d/MINDNIGHT_Data" ] || ls "$d"/*.x86_64 >/dev/null 2>&1; fi
}

find_game() {
    local root lib
    if [ -n "${GAME_DIR:-}" ]; then is_game_dir "$GAME_DIR" && { printf '%s' "$GAME_DIR"; return 0; }; return 1; fi
    while IFS= read -r root; do
        [ -d "$root" ] || continue
        if is_game_dir "$root/steamapps/common/MINDNIGHT"; then printf '%s' "$root/steamapps/common/MINDNIGHT"; return 0; fi
        # autres bibliotheques Steam (disques externes...)
        if [ -f "$root/steamapps/libraryfolders.vdf" ]; then
            while IFS= read -r lib; do
                if is_game_dir "$lib/steamapps/common/MINDNIGHT"; then printf '%s' "$lib/steamapps/common/MINDNIGHT"; return 0; fi
            done < <(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$root/steamapps/libraryfolders.vdf")
        fi
    done < <(steam_roots)
    return 1
}

game_executable() {   # Linux : le binaire Unity ; macOS : le dossier .app
    local d="$1" f
    if [ "$PLATFORM" = "macos" ]; then
        for f in "$d"/*.app; do [ -d "$f" ] && { basename "$f"; return; }; done
    else
        for f in "$d"/*.x86_64; do [ -f "$f" ] && { basename "$f"; return; }; done
    fi
}

# le jeu tourne-t-il ? (Linux : MINDNIGHT.x86_64, macOS : MINDNIGHT.app/Contents/MacOS/...)
game_running() { pgrep -f "MINDNIGHT\.x86_64|MINDNIGHT\.app/Contents/MacOS" >/dev/null 2>&1; }

launch_option() {
    if [ "$PLATFORM" = "macos" ]; then printf '"%s/run_bepinex.sh" %%command%%' "$1"; else printf './run_bepinex.sh %%command%%'; fi
}

# L'option de lancement est-elle deja reglee dans Steam ? (lecture seule de localconfig.vdf)
launch_option_set() {
    local root cfg
    while IFS= read -r root; do
        for cfg in "$root"/userdata/*/config/localconfig.vdf; do
            [ -f "$cfg" ] || continue
            awk -v id="\"$APP_ID\"" '$1 == id { found = 1 } found && /LaunchOptions/ { print; exit }' "$cfg" | grep -q "run_bepinex" && return 0
        done
    done < <(steam_roots)
    return 1
}

copy_to_clipboard() {
    if command -v pbcopy >/dev/null 2>&1; then printf '%s' "$1" | pbcopy
    elif command -v wl-copy >/dev/null 2>&1; then printf '%s' "$1" | wl-copy
    elif command -v xclip >/dev/null 2>&1; then printf '%s' "$1" | xclip -selection clipboard
    elif command -v xsel >/dev/null 2>&1; then printf '%s' "$1" | xsel --clipboard --input
    else return 1; fi
}

unzip_to() {   # unzip_to archive dossier
    if command -v unzip >/dev/null 2>&1; then unzip -oq "$1" -d "$2"
    elif command -v bsdtar >/dev/null 2>&1; then bsdtar -xf "$1" -C "$2"
    elif command -v python3 >/dev/null 2>&1; then python3 -m zipfile -e "$1" "$2"
    else die "no tool to open zip files (install 'unzip')."; fi
}

set_script_value() {   # set_script_value fichier cle valeur  (dans run_bepinex.sh)
    local f="$1" k="$2" v="$3"
    sed "s|^$k=.*|$k=\"$v\"|" "$f" > "$f.tmp" && mv "$f.tmp" "$f" && chmod +x "$f"
}

script_value() { sed -n "s/^$2=\"\(.*\)\"/\1/p" "$1" | head -n 1; }

mod_version() { [ -f "$1/version.txt" ] && cat "$1/version.txt" || printf '?'; }

# ------------------------------------------------------------------ diagnostic

status() {
    title "MINDNIGHT Mods: status ($PLATFORM)"
    GAME="$(find_game)" || GAME=""
    if [ -z "$GAME" ]; then
        bad "MINDNIGHT not found."
        tip "Install MINDNIGHT with Steam, or give its folder: bash install.sh --game \"/path/to/MINDNIGHT\""
        tip "In Steam: right-click MINDNIGHT > Manage > Browse local files shows that folder."
        return 1
    fi
    ok "MINDNIGHT found: $GAME"

    if [ -f "$GAME/BepInEx/core/BepInEx.dll" ] && [ -f "$GAME/run_bepinex.sh" ] && [ -f "$GAME/$DOORSTOP_LIB" ]; then
        ok "BepInEx (the mod loader) is installed."
        if [ "$(script_value "$GAME/run_bepinex.sh" enabled)" = "0" ]; then
            warn "Mods are DISABLED: the game starts vanilla."
            tip "Turn them back on: bash install.sh --enable"
        fi
        if [ -z "$(script_value "$GAME/run_bepinex.sh" executable_name)" ]; then
            warn "run_bepinex.sh doesn't know the game executable yet."
            tip "Run the installation again to fix it: bash install.sh --install"
        fi
    else
        bad "BepInEx (the mod loader) is not installed."
        tip "Choose 'Install' below: it is included in this package."
    fi

    local d="$GAME/BepInEx/plugins"
    if [ -f "$d/QualityOfLife/QualityOfLife.dll" ]; then ok "Quality Of Life v$(mod_version "$d/QualityOfLife") installed (this package: v$QOL_VERSION)."
    else bad "Quality Of Life is not installed (this package: v$QOL_VERSION)."; fi
    if [ -f "$d/Payload/Payload.dll" ]; then ok "Payload v$(mod_version "$d/Payload") installed (this package: v$PAYLOAD_VERSION)."
    else bad "Payload is not installed (this package: v$PAYLOAD_VERSION). Optional: a MAINFRAME game mode where every player needs it."; fi

    if launch_option_set; then
        ok "Steam launch option is set: Steam starts the game with BepInEx."
    else
        warn "Steam launch option not found: without it, the mods do NOT load."
        tip "Set it once in Steam: right-click MINDNIGHT > Properties > General > Launch Options, and paste:"
        tip "$(launch_option "$GAME")"
    fi
    return 0
}

# ------------------------------------------------------------------ installation

install_mods() {
    title "Installing"
    GAME="$(find_game)" || die "MINDNIGHT not found. Give its folder: bash install.sh --game \"/path/to/MINDNIGHT\""
    if game_running; then die "MINDNIGHT is running: close it first, then run this script again."; fi
    [ -f "$BEPINEX_ZIP" ] || die "missing $(basename "$BEPINEX_ZIP") next to this script. Extract the whole package before running it."

    say "  1/4  BepInEx $BEPINEX_VERSION (the mod loader) goes into: $GAME"
    unzip_to "$BEPINEX_ZIP" "$GAME" || die "could not extract BepInEx."
    local exe; exe="$(game_executable "$GAME")"
    set_script_value "$GAME/run_bepinex.sh" executable_name "$exe"
    set_script_value "$GAME/run_bepinex.sh" enabled "1"
    if [ "$PLATFORM" = "macos" ]; then
        # macOS : fichiers telecharges marques "quarantaine" -> le jeu refuserait de charger BepInEx
        xattr -dr com.apple.quarantine "$GAME/$DOORSTOP_LIB" "$GAME/run_bepinex.sh" "$GAME/BepInEx" 2>/dev/null || true
    fi
    ok "BepInEx installed (game executable: ${exe:-not found}, the launch option still works without it)."

    say "  2/4  Mods"
    mkdir -p "$GAME/BepInEx/plugins"
    # anciennes versions : l'ancien nom du mod (Dossier) et les restes de telechargement
    rm -rf "$GAME/BepInEx/plugins/Dossier" 2>/dev/null
    find "$GAME/BepInEx/plugins" -name "*.download" -delete 2>/dev/null
    if ask_yes "     Install Quality Of Life (notes, tags, hammer, flags, chat tools...)?" y; then
        mkdir -p "$GAME/BepInEx/plugins/QualityOfLife"
        cp -f "$HERE/mods/QualityOfLife.dll" "$GAME/BepInEx/plugins/QualityOfLife/" && printf '%s' "$QOL_VERSION" > "$GAME/BepInEx/plugins/QualityOfLife/version.txt"
        ok "Quality Of Life v$QOL_VERSION installed."
    else
        rm -rf "$GAME/BepInEx/plugins/QualityOfLife"; say "     Quality Of Life skipped (removed if it was installed)."
    fi
    if ask_yes "     Install Payload (MAINFRAME game mode, every player needs it)?" y; then
        mkdir -p "$GAME/BepInEx/plugins/Payload"
        cp -f "$HERE/mods/Payload.dll" "$GAME/BepInEx/plugins/Payload/" && printf '%s' "$PAYLOAD_VERSION" > "$GAME/BepInEx/plugins/Payload/version.txt"
        ok "Payload v$PAYLOAD_VERSION installed."
    else
        rm -rf "$GAME/BepInEx/plugins/Payload"; say "     Payload skipped (removed if it was installed)."
    fi

    say "  3/4  Steam launch option (needed once, Steam must start the game through BepInEx)"
    local opt; opt="$(launch_option "$GAME")"
    if launch_option_set; then
        ok "Already set in Steam."
    else
        warn "In Steam: right-click MINDNIGHT > Properties > General > Launch Options, and paste:"
        say "         $B$opt$N"
        if copy_to_clipboard "$opt"; then tip "It is already in your clipboard: just paste it."; fi
        tip "Steam must be the one launching MINDNIGHT (Play button in Steam), with this option."
    fi

    say "  4/4  Done"
    ok "Start MINDNIGHT from Steam. In the main menu, 'Quality Of Life ... loaded' at the bottom means it works."
    tip "Nothing at the bottom of the main menu? Check the launch option, then run: bash install.sh --status"
    tip "BepInEx writes a log in: $GAME/BepInEx/LogOutput.log (useful if something goes wrong)."
}

uninstall_mods() {
    title "Uninstalling"
    GAME="$(find_game)" || die "MINDNIGHT not found."
    if game_running; then die "MINDNIGHT is running: close it first."; fi
    ask_yes "Remove BepInEx and all the mods from $GAME?" n || { say "Nothing removed."; return; }
    rm -rf "$GAME/BepInEx" "$GAME/run_bepinex.sh" "$GAME/$DOORSTOP_LIB" "$GAME/.doorstop_version" "$GAME/changelog.txt"
    ok "BepInEx and the mods were removed: MINDNIGHT is vanilla again."
    tip "Also clear the Steam launch option (right-click MINDNIGHT > Properties > General > Launch Options),"
    tip "otherwise Steam can't start the game."
}

set_enabled() {
    GAME="$(find_game)" || die "MINDNIGHT not found."
    [ -f "$GAME/run_bepinex.sh" ] || die "BepInEx is not installed: run bash install.sh --install first."
    set_script_value "$GAME/run_bepinex.sh" enabled "$1"
    if [ "$1" = "1" ]; then ok "Mods enabled."; else ok "Mods disabled: the game starts vanilla (the launch option can stay)."; fi
}

# ------------------------------------------------------------------ main

ACTION=""
GAME_DIR=""
ASSUME_YES=0
while [ $# -gt 0 ]; do
    case "$1" in
        --status) ACTION="status" ;;
        --install) ACTION="install" ;;
        --uninstall) ACTION="uninstall" ;;
        --enable) ACTION="enable" ;;
        --disable) ACTION="disable" ;;
        --game) shift; GAME_DIR="${1:-}" ;;
        --yes|-y) ASSUME_YES=1 ;;
        -h|--help) sed -n '2,6p' "$0"; exit 0 ;;
        *) die "unknown option: $1 (see bash install.sh --help)" ;;
    esac
    shift
done

say "${B}MINDNIGHT Mods${N} for macOS and Linux  -  Quality Of Life v$QOL_VERSION, Payload v$PAYLOAD_VERSION, BepInEx $BEPINEX_VERSION"
case "$ACTION" in
    status) status ;;
    install) install_mods ;;
    uninstall) uninstall_mods ;;
    enable) set_enabled 1 ;;
    disable) set_enabled 0 ;;
    *)
        status
        say ""
        say "  ${B}1${N}) Install / update the mods   ${B}2${N}) Disable   ${B}3${N}) Enable   ${B}4${N}) Uninstall everything   ${B}5${N}) Quit"
        printf 'Choice: '
        read -r choice || choice="5"
        case "$choice" in
            1) install_mods ;;
            2) set_enabled 0 ;;
            3) set_enabled 1 ;;
            4) uninstall_mods ;;
            *) say "Bye." ;;
        esac
        ;;
esac
