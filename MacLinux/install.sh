#!/usr/bin/env bash
# PlimpMods for macOS and Linux: installs BepInEx (the mod loader) and the mods into MINDNIGHT.
# Usually started by double-clicking "PlimpMods" (windows, no terminal needed).
# From a terminal:  bash install.sh [--status | --install | --uninstall | --enable | --disable] [--game "<folder>"] [--yes]
#
# Everything stays inside the MINDNIGHT folder (and the game's Steam launch option). Nothing is sent anywhere: the
# launcher only downloads the latest version of itself and of the mods from https://plimpmods.pages.dev.

set -u

HERE="$(cd "$(dirname "$0")" && pwd)"
# Dossier du paquet telecharge (BepInEx et mods livres avec) : celui du script, ou celui d'origine quand c'est une
# version plus recente du script, telechargee depuis le site, qui tourne.
PKG="${PLIMPMODS_HERE:-$HERE}"
SITE="${PLIMPMODS_TEST_SITE:-https://plimpmods.pages.dev}"   # variable de test seulement
RELEASE_TAG="__TAG__"
QOL_SHA="__QOL_SHA__"
MOREGAMEMODES_SHA="__MOREGAMEMODES_SHA__"
UPDATE_PROBLEM=""
UPDATED=""          # mods mis a jour a cette ouverture
UPDATE_WAITING=""   # mods en retard, pas mis a jour parce que le jeu est ouvert
BEPINEX_VERSION="__BEPINEX_VERSION__"
QOL_VERSION="__QOL_VERSION__"
MOREGAMEMODES_VERSION="__MOREGAMEMODES_VERSION__"
APP_ID="667870"
TITLE="PlimpMods"

# ------------------------------------------------------------------ systeme

OS="${MINDNIGHT_MODS_TEST_OS:-$(uname -s)}"   # variable de test seulement
case "$OS" in
    Darwin) PLATFORM="macos"; BEPINEX_ZIP="$PKG/bepinex/BepInEx_macos_universal_${BEPINEX_VERSION}.zip"; DOORSTOP_LIB="libdoorstop.dylib" ;;
    Linux)  PLATFORM="linux"; BEPINEX_ZIP="$PKG/bepinex/BepInEx_linux_x64_${BEPINEX_VERSION}.zip"; DOORSTOP_LIB="libdoorstop.so" ;;
    *) echo "This is for macOS and Linux. On Windows, use PlimpMods-x.y.z.exe."; exit 1 ;;
esac

# ------------------------------------------------------------------ interface : fenetres (Mac / Linux) ou terminal

GUI=""
pick_gui() {
    if [ "$PLATFORM" = "macos" ] && command -v osascript >/dev/null 2>&1; then GUI="osascript"
    elif command -v zenity >/dev/null 2>&1; then GUI="zenity"
    elif command -v kdialog >/dev/null 2>&1; then GUI="kdialog"
    else GUI=""; fi
}

if [ -t 1 ] && command -v tput >/dev/null 2>&1 && [ "$(tput colors 2>/dev/null || echo 0)" -ge 8 ]; then
    B="$(tput bold)"; R="$(tput setaf 1)"; G="$(tput setaf 2)"; Y="$(tput setaf 3)"; C="$(tput setaf 6)"; N="$(tput sgr0)"
else
    B=""; R=""; G=""; Y=""; C=""; N=""
fi

as_quote() { printf '%s' "$1" | sed 's/\\/\\\\/g; s/"/\\"/g'; }   # texte -> chaine AppleScript

# ui_info / ui_warn / ui_error texte
ui_msg() {
    local kind="$1" text="$2"
    case "$GUI" in
        osascript)
            local icon="note"; [ "$kind" != "info" ] && icon="caution"
            osascript -e "display dialog \"$(as_quote "$text")\" with title \"$TITLE\" buttons {\"OK\"} default button \"OK\" with icon $icon" >/dev/null 2>&1 ;;
        zenity) zenity "--$([ "$kind" = info ] && echo info || ([ "$kind" = warn ] && echo warning || echo error))" --title="$TITLE" --width=480 --no-markup --text="$text" 2>/dev/null ;;
        kdialog) kdialog --title "$TITLE" "--$([ "$kind" = info ] && echo msgbox || ([ "$kind" = warn ] && echo sorry || echo error))" "$text" 2>/dev/null ;;
        *) printf '\n%s\n' "$text" ;;
    esac
}
ui_info()  { ui_msg info "$1"; }
ui_warn()  { ui_msg warn "$1"; }
ui_error() { ui_msg error "$1"; }

# ui_ask texte bouton_oui bouton_non -> 0 si oui
ui_ask() {
    local text="$1" yes="$2" no="$3" answer
    case "$GUI" in
        osascript) osascript -e "display dialog \"$(as_quote "$text")\" with title \"$TITLE\" buttons {\"$no\", \"$yes\"} default button \"$yes\"" 2>/dev/null | grep -q "button returned:$yes" ;;
        zenity) zenity --question --title="$TITLE" --width=480 --no-markup --text="$text" --ok-label="$yes" --cancel-label="$no" 2>/dev/null ;;
        kdialog) kdialog --title "$TITLE" --yesno "$text" --yes-label "$yes" --no-label "$no" 2>/dev/null ;;
        *)
            if [ "${ASSUME_YES:-0}" = "1" ]; then return 0; fi
            printf '%s [%s / %s] ' "$text" "$yes" "$no"
            read -r answer || answer=""
            answer="$(printf '%s' "$answer" | tr '[:upper:]' '[:lower:]')"
            [ -z "$answer" ] || [ "$answer" = "y" ] || [ "$answer" = "yes" ] || [ "$answer" = "$(printf '%s' "$yes" | tr '[:upper:]' '[:lower:]')" ] ;;
    esac
}

# ui_menu texte option1 option2 ... -> affiche l'option choisie (vide si annule)
ui_menu() {
    local text="$1"; shift
    local items="" i n=1 answer
    case "$GUI" in
        osascript)
            for i in "$@"; do items="$items${items:+, }\"$(as_quote "$i")\""; done
            osascript -e "choose from list {$items} with title \"$TITLE\" with prompt \"$(as_quote "$text")\" default items {\"$(as_quote "$1")\"} OK button name \"Go\" cancel button name \"Quit\"" 2>/dev/null | grep -v '^false$' ;;
        zenity)
            zenity --list --title="$TITLE" --width=560 --height=460 --text="$text" --column="What do you want to do?" "$@" 2>/dev/null ;;
        kdialog)
            local args=(); for i in "$@"; do args+=("$i" "$i"); done
            kdialog --title "$TITLE" --menu "$text" "${args[@]}" 2>/dev/null ;;
        *)
            # affichage sur stderr : seule l'option choisie sort sur stdout (capturee par l'appelant)
            printf '\n%s\n' "$text" >&2
            for i in "$@"; do printf '  %s%d%s) %s\n' "$B" "$n" "$N" "$i" >&2; n=$((n + 1)); done
            printf 'Choice (empty = quit): ' >&2
            read -r answer || answer=""
            case "$answer" in ''|*[!0-9]*) return 0 ;; esac
            n=1; for i in "$@"; do [ "$n" = "$answer" ] && { printf '%s' "$i"; return 0; }; n=$((n + 1)); done ;;
    esac
}

# ui_mods : choix des mods a installer -> WANT_QOL / WANT_MOREGAMEMODES (1/0) ; retourne 1 si annule
ui_mods() {
    local qol="Quality Of Life  (notes, tags, hammer, flags, chat tools)" mgm="More Game Modes  (Payload and Alphas game modes, every player needs it)" out=""
    WANT_QOL=1; WANT_MOREGAMEMODES=1
    case "$GUI" in
        osascript)
            out="$(osascript -e "choose from list {\"$qol\", \"$mgm\"} with title \"$TITLE\" with prompt \"Mods to install (Cmd-click to change the selection):\" default items {\"$qol\", \"$mgm\"} with multiple selections allowed and empty selection allowed" 2>/dev/null)" || return 1
            [ "$out" = "false" ] && return 1 ;;
        zenity)
            out="$(zenity --list --checklist --title="$TITLE" --width=600 --height=260 --text="Mods to install:" --column="" --column="Mod" TRUE "$qol" TRUE "$mgm" --separator="|" 2>/dev/null)" || return 1 ;;
        kdialog)
            out="$(kdialog --title "$TITLE" --checklist "Mods to install:" qol "$qol" on mgm "$mgm" on 2>/dev/null)" || return 1
            out="$(printf '%s' "$out" | sed 's/qol/Quality Of Life/; s/mgm/More Game Modes/')" ;;
        *)
            ui_ask "Install Quality Of Life (notes, tags, hammer, flags, chat tools)?" "yes" "no" || WANT_QOL=0
            ui_ask "Install More Game Modes (Payload and Alphas game modes, every player needs it)?" "yes" "no" || WANT_MOREGAMEMODES=0
            return 0 ;;
    esac
    printf '%s' "$out" | grep -q "Quality Of Life" || WANT_QOL=0
    printf '%s' "$out" | grep -q "More Game Modes" || WANT_MOREGAMEMODES=0
    return 0
}

ui_notify() {   # petite notification pendant l'installation (pas bloquante)
    case "$GUI" in
        osascript) osascript -e "display notification \"$(as_quote "$1")\" with title \"$TITLE\"" >/dev/null 2>&1 ;;
        zenity|kdialog) command -v notify-send >/dev/null 2>&1 && notify-send "$TITLE" "$1" 2>/dev/null ;;
        *) printf '  %s\n' "$1" ;;
    esac
}

die() { ui_error "$1"; exit 1; }

# ------------------------------------------------------------------ jeu et Steam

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
        if [ -f "$root/steamapps/libraryfolders.vdf" ]; then
            while IFS= read -r lib; do
                if is_game_dir "$lib/steamapps/common/MINDNIGHT"; then printf '%s' "$lib/steamapps/common/MINDNIGHT"; return 0; fi
            done < <(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$root/steamapps/libraryfolders.vdf")
        fi
    done < <(steam_roots)
    return 1
}

# Si le jeu n'est pas trouve : on demande son dossier (fenetre de choix de dossier)
ask_game_dir() {
    local d=""
    case "$GUI" in
        osascript) d="$(osascript -e "POSIX path of (choose folder with prompt \"MINDNIGHT was not found. Pick the MINDNIGHT folder (in Steam: right-click MINDNIGHT > Manage > Browse local files):\")" 2>/dev/null)" ;;
        zenity) d="$(zenity --file-selection --directory --title="Pick the MINDNIGHT folder (Steam: right-click MINDNIGHT > Manage > Browse local files)" 2>/dev/null)" ;;
        kdialog) d="$(kdialog --title "Pick the MINDNIGHT folder" --getexistingdirectory "$HOME" 2>/dev/null)" ;;
    esac
    d="${d%/}"
    [ -n "$d" ] && is_game_dir "$d" && { printf '%s' "$d"; return 0; }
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

game_running()  { pgrep -f "MINDNIGHT\.x86_64|MINDNIGHT\.app/Contents/MacOS" >/dev/null 2>&1; }
steam_running() { pgrep -x steam >/dev/null 2>&1 || pgrep -x steam_osx >/dev/null 2>&1 || pgrep -f "Steam\.app/Contents/MacOS" >/dev/null 2>&1; }

launch_option() {
    if [ "$PLATFORM" = "macos" ]; then printf '"%s/run_bepinex.sh" %%command%%' "$1"; else printf './run_bepinex.sh %%command%%'; fi
}

local_configs() {
    local root cfg
    while IFS= read -r root; do
        for cfg in "$root"/userdata/*/config/localconfig.vdf; do [ -f "$cfg" ] && printf '%s\n' "$cfg"; done
    done < <(steam_roots)
}

launch_option_set() {
    local cfg
    while IFS= read -r cfg; do
        awk -v id="\"$APP_ID\"" '$1 == id { found = 1 } found && /LaunchOptions/ { print; exit }' "$cfg" | grep -q "run_bepinex" && return 0
    done < <(local_configs)
    return 1
}

# Reecrit localconfig.vdf avec "LaunchOptions" = $VDF_VAL pour MINDNIGHT (vide = supprime). Steam doit etre ferme.
vdf_launch() {
    awk -v id="\"$APP_ID\"" '
    function trim(s) { gsub(/^[ \t]+|[ \t]+$/, "", s); return s }
    function tabs(n,   s, i) { s = ""; for (i = 0; i < n; i++) s = s "\t"; return s }
    BEGIN { val = ENVIRON["VDF_VAL"]; depth = 0; apps = 0; app = 0; done = 0 }
    {
        t = trim($0)
        if (t == "{") {
            depth++
            key[depth] = pending; pending = ""
            print
            if (apps && depth == apps + 1 && key[depth] == id) {
                app = depth
                if (val != "") { print tabs(depth) "\"LaunchOptions\"\t\t\"" val "\""; done = 1 }
            }
            if (!apps && tolower(key[depth]) == "\"apps\"" && tolower(key[depth - 1]) == "\"steam\"") apps = depth
            next
        }
        if (t == "}") {
            if (apps && depth == apps && !done && val != "") {
                print tabs(depth) id
                print tabs(depth) "{"
                print tabs(depth + 1) "\"LaunchOptions\"\t\t\"" val "\""
                print tabs(depth) "}"
                done = 1
            }
            if (depth == app) app = 0
            if (depth == apps) apps = -1
            depth--
            print
            next
        }
        if (app && depth == app && t ~ /^"LaunchOptions"/) next
        if (t ~ /^"[^"]*"$/) pending = t
        print
    }' "$1"
}

# Regle (ou retire, si $1 vide) l'option de lancement dans tous les comptes Steam de ce PC. 0 si fait, 2 si Steam est ouvert.
write_launch_option() {
    local value="$1" cfg count=0
    steam_running && return 2
    export VDF_VAL; VDF_VAL="$(printf '%s' "$value" | sed 's/\\/\\\\/g; s/"/\\"/g')"
    while IFS= read -r cfg; do
        [ -f "$cfg.mindnight-mods.bak" ] || cp -f "$cfg" "$cfg.mindnight-mods.bak"
        if vdf_launch "$cfg" > "$cfg.tmp" && [ -s "$cfg.tmp" ]; then mv -f "$cfg.tmp" "$cfg"; count=$((count + 1)); else rm -f "$cfg.tmp"; fi
    done < <(local_configs)
    [ "$count" -gt 0 ]
}

copy_to_clipboard() {
    if command -v pbcopy >/dev/null 2>&1; then printf '%s' "$1" | pbcopy
    elif command -v wl-copy >/dev/null 2>&1; then printf '%s' "$1" | wl-copy
    elif command -v xclip >/dev/null 2>&1; then printf '%s' "$1" | xclip -selection clipboard
    elif command -v xsel >/dev/null 2>&1; then printf '%s' "$1" | xsel --clipboard --input
    else return 1; fi
}

unzip_to() {
    if command -v unzip >/dev/null 2>&1; then unzip -oq "$1" -d "$2"
    elif command -v bsdtar >/dev/null 2>&1; then bsdtar -xf "$1" -C "$2"
    elif command -v python3 >/dev/null 2>&1; then python3 -m zipfile -e "$1" "$2"
    else return 1; fi
}

set_script_value() { sed "s|^$2=.*|$2=\"$3\"|" "$1" > "$1.tmp" && mv "$1.tmp" "$1" && chmod +x "$1"; }
script_value() { sed -n "s/^$2=\"\(.*\)\"/\1/p" "$1" | head -n 1; }
mod_version() { [ -f "$1/version.txt" ] && cat "$1/version.txt" || printf '?'; }

# version_gt a b : vrai si a est une version plus recente que b (8.10 > 8.9 ; "?" compte pour 0)
version_gt() { [ "$1" != "$2" ] && [ "$(printf '%s\n%s\n' "$1" "$2" | sort -t. -k1,1n -k2,2n -k3,3n | tail -n 1)" = "$1" ]; }

# ------------------------------------------------------------------ mises a jour (site plimpmods.pages.dev)

cache_dir() {
    case "$PLATFORM" in macos) printf '%s' "$HOME/Library/Caches/PlimpMods" ;; *) printf '%s' "${XDG_CACHE_HOME:-$HOME/.cache}/plimpmods" ;; esac
}

# Journal, pour comprendre une mise a jour ratee chez un joueur (il peut l'envoyer) : macOS ~/Library/Logs/PlimpMods.log
log_file() {
    case "$PLATFORM" in macos) printf '%s' "$HOME/Library/Logs/PlimpMods.log" ;; *) printf '%s' "$(cache_dir)/plimpmods.log" ;; esac
}
log() {
    local f; f="$(log_file)"
    mkdir -p "$(dirname "$f")" 2>/dev/null || return 0
    [ -f "$f" ] && [ "$(wc -c < "$f" 2>/dev/null || echo 0)" -gt 300000 ] && mv -f "$f" "$f.old" 2>/dev/null
    printf '%s  %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*" >> "$f" 2>/dev/null
    return 0
}
LOG_HINT="details in $( [ "$PLATFORM" = macos ] && printf '~/Library/Logs/PlimpMods.log' || printf '~/.cache/plimpmods/plimpmods.log')"

fetch() {   # url fichier : 10 s pour se connecter, 2 min au plus
    if command -v curl >/dev/null 2>&1; then curl -fsSL --connect-timeout 10 --max-time 120 -o "$2" "$1"
    elif command -v wget >/dev/null 2>&1; then wget -q -T 10 -O "$2" "$1"
    else return 1; fi
}

sha256_of() {
    # par l'entree standard : le nom du fichier ne peut pas changer la sortie (un "\" en tete si le chemin en contient)
    if command -v shasum >/dev/null 2>&1; then shasum -a 256 < "$1" | cut -d' ' -f1
    elif command -v sha256sum >/dev/null 2>&1; then sha256sum < "$1" | cut -d' ' -f1
    else printf ''; fi
}

sha_ok() {   # fichier empreinte : vrai si elle correspond (ou si aucun outil ne sait la calculer)
    local got; got="$(sha256_of "$1")"
    [ -z "$got" ] || [ -z "$2" ] || [ "$got" = "$2" ]
}

# Lanceur toujours a jour : on telecharge le script de la derniere release ; s'il est plus recent, c'est lui qui tourne
# (avec les fichiers du paquet d'origine). Sans reseau, on continue avec celui-ci. Chaque echec est dit au joueur.
self_update() {
    if [ -n "${PLIMPMODS_UPDATED:-}" ]; then log "running the downloaded launcher $RELEASE_TAG (package: $PKG)"; return 0; fi
    log "launcher $RELEASE_TAG started ($HERE), bash $BASH_VERSION, $(uname -sr 2>/dev/null)"
    local dir tag; dir="$(cache_dir)"
    if ! mkdir -p "$dir" 2>/dev/null; then
        UPDATE_PROBLEM="the folder $dir can't be created"; log "launcher update: $UPDATE_PROBLEM"; return 0
    fi
    if ! fetch "$SITE/install.sh" "$dir/install.sh.download"; then
        rm -f "$dir/install.sh.download"; UPDATE_PROBLEM="the update server can't be reached"; log "launcher update: $UPDATE_PROBLEM"; return 0
    fi
    tag="$(sed -n 's/^RELEASE_TAG="\([^"]*\)".*/\1/p' "$dir/install.sh.download" | head -n 1)"
    if [ -z "$tag" ]; then
        rm -f "$dir/install.sh.download"; UPDATE_PROBLEM="the update server sent an unreadable launcher"; log "launcher update: $UPDATE_PROBLEM"; return 0
    fi
    if [ "$tag" = "$RELEASE_TAG" ]; then rm -f "$dir/install.sh.download"; log "launcher up to date ($tag)"; return 0; fi
    # le nouveau script doit pouvoir tourner ici (bash 3.2 sur macOS) : sinon on garde celui-ci plutot que de planter
    if ! "${BASH:-bash}" -n "$dir/install.sh.download" 2>/dev/null; then
        rm -f "$dir/install.sh.download"; UPDATE_PROBLEM="the launcher update $tag can't run on this system"; log "launcher update: $UPDATE_PROBLEM"; return 0
    fi
    if ! { mv -f "$dir/install.sh.download" "$dir/install.sh" && chmod +x "$dir/install.sh"; }; then
        UPDATE_PROBLEM="the launcher update can't be saved in $dir"; log "launcher update: $UPDATE_PROBLEM"; return 0
    fi
    log "launcher updated: $RELEASE_TAG -> $tag"
    export PLIMPMODS_UPDATED=1 PLIMPMODS_HERE="$PKG"
    exec "${BASH:-bash}" "$dir/install.sh" "$@"
}

# Chemin d'une DLL de mod verifiee : celle du paquet si c'est la bonne version, sinon telechargee depuis le site.
mod_file() {   # nom version empreinte
    local f="$PKG/mods/$1.dll" d
    if [ -f "$f" ] && [ -n "$3" ] && [ "$(sha256_of "$f")" = "$3" ]; then printf '%s' "$f"; return 0; fi
    d="$(cache_dir)"; mkdir -p "$d" 2>/dev/null
    f="$d/$1-$2.dll"
    if [ -f "$f" ] && sha_ok "$f" "$3"; then printf '%s' "$f"; return 0; fi
    if fetch "$SITE/$1-$2.dll" "$f.download" && sha_ok "$f.download" "$3"; then mv -f "$f.download" "$f"; printf '%s' "$f"; return 0; fi
    rm -f "$f.download"
    # hors ligne : la copie du paquet, meme si ce n'est pas la derniere version
    [ -f "$PKG/mods/$1.dll" ] && { printf '%s' "$PKG/mods/$1.dll"; return 2; }
    return 1
}

install_mod() {   # nom version empreinte : copie la DLL (et sa version) dans le dossier du mod
    local src rc have dest="$GAME/BepInEx/plugins/$1"; have="$(mod_version "$dest")"
    if [ -f "$dest/$1.dll" ] && version_gt "$have" "$2"; then
        log "$1: v$have installed is newer than v$2, kept"; return 0   # jamais de retour a une ancienne version
    fi
    src="$(mod_file "$1" "$2" "$3")"; rc=$?
    if [ $rc -eq 1 ]; then log "$1 v$2: no file to install (download failed, none in the package)"; return 1; fi
    if [ $rc -eq 2 ]; then
        UPDATE_PROBLEM="$(mod_name "$1") v$2 could not be downloaded"
        # la copie du paquet peut etre plus ancienne que celle installee : elle ne sert que s'il n'y en a pas
        if [ -f "$dest/$1.dll" ]; then log "$1 v$2: download failed, v$have kept"; return 2; fi
        log "$1 v$2: download failed, the package copy is installed"
    fi
    mkdir -p "$dest"
    if ! cp -f "$src" "$dest/$1.dll"; then log "$1 v$2: copy to $dest failed"; return 1; fi
    [ $rc -eq 2 ] && return 2   # version inconnue : pas de version.txt
    printf '%s' "$2" > "$GAME/BepInEx/plugins/$1/version.txt"
    [ "$PLATFORM" = "macos" ] && xattr -dr com.apple.quarantine "$GAME/BepInEx/plugins/$1" 2>/dev/null
    log "$1: v$have -> v$2 installed"
    return 0
}

# A chaque ouverture : les mods installes passent a la derniere version (mises a jour obligatoires).
auto_update_mods() {
    [ -n "${GAME:-}" ] || return 0
    local d="$GAME/BepInEx/plugins" todo="" m v
    [ -f "$d/QualityOfLife/QualityOfLife.dll" ] && [ "$(mod_version "$d/QualityOfLife")" != "$QOL_VERSION" ] && todo="$todo QualityOfLife"
    [ -f "$d/MoreGamemodes/MoreGamemodes.dll" ] && [ "$(mod_version "$d/MoreGamemodes")" != "$MOREGAMEMODES_VERSION" ] && todo="$todo MoreGamemodes"
    if [ -z "$todo" ]; then log "mods up to date (Quality Of Life v$QOL_VERSION, More Game Modes v$MOREGAMEMODES_VERSION)"; return 0; fi
    if game_running; then
        UPDATE_WAITING="$todo"; log "mods to update:$todo, but MINDNIGHT is running: not updated"; return 0
    fi
    for m in $todo; do
        case "$m" in
            QualityOfLife) v="$QOL_VERSION"; install_mod QualityOfLife "$QOL_VERSION" "$QOL_SHA" ;;
            MoreGamemodes) v="$MOREGAMEMODES_VERSION"; install_mod MoreGamemodes "$MOREGAMEMODES_VERSION" "$MOREGAMEMODES_SHA" ;;
        esac
        case $? in
            0) [ "$(mod_version "$d/$m")" = "$v" ] && UPDATED="$UPDATED$(mod_name "$m") v$v, " ;;
            1) [ -n "$UPDATE_PROBLEM" ] || UPDATE_PROBLEM="$(mod_name "$m") v$v could not be installed" ;;
        esac
    done
    UPDATED="${UPDATED%, }"
    [ -n "$UPDATED" ] && ui_notify "Mods updated: $UPDATED"
    return 0
}

mod_name() { case "$1" in QualityOfLife) printf 'Quality Of Life' ;; MoreGamemodes) printf 'More Game Modes' ;; *) printf '%s' "$1" ;; esac; }

update_problem_text() {
    [ -n "$UPDATE_PROBLEM" ] || return 0
    printf 'Could not update: %s (%s). You can still play with the mods you have, or download the latest PlimpMods yourself: %s' "$UPDATE_PROBLEM" "$LOG_HINT" "$SITE"
}

# ------------------------------------------------------------------ diagnostic

# STATUS : texte (une ligne par point), PROBLEMS : nombre de choses a regler
build_status() {
    STATUS=""; PROBLEMS=0
    add_ok()  { STATUS="$STATUS[OK]  $1"$'\n'; }
    add_bad() { STATUS="$STATUS[--]  $1"$'\n'; PROBLEMS=$((PROBLEMS + 1)); }
    add_tip() { STATUS="$STATUS        -> $1"$'\n'; }
    # mod_status nom installee derniere : en retard = probleme ; plus recente que ce launcher = rien a faire
    mod_status() {
        if [ "$2" = "$3" ] || version_gt "$2" "$3"; then add_ok "$1 v$2 installed."
        else add_bad "$1 v$2 installed, v$3 is out."; add_tip "Choose 'Install / update'."; fi
    }
    if [ -z "${GAME:-}" ]; then add_bad "MINDNIGHT not found."; return; fi
    add_ok "MINDNIGHT found: $GAME"
    if [ -f "$GAME/BepInEx/core/BepInEx.dll" ] && [ -f "$GAME/run_bepinex.sh" ] && [ -f "$GAME/$DOORSTOP_LIB" ]; then
        add_ok "BepInEx (the mod loader) is installed."
        if [ "$(script_value "$GAME/run_bepinex.sh" enabled)" = "0" ]; then add_bad "Mods are turned off: the game starts vanilla."; add_tip "Choose 'Turn the mods back on'."; fi
    else
        add_bad "BepInEx (the mod loader) is not installed."; add_tip "Choose 'Install / update'."
    fi
    local d="$GAME/BepInEx/plugins"
    if [ -n "$UPDATE_WAITING" ]; then
        add_bad "MINDNIGHT is running, so the mods could not be updated."; add_tip "Close MINDNIGHT, then open PlimpMods again."
    fi
    if [ -f "$d/QualityOfLife/QualityOfLife.dll" ]; then
        mod_status "Quality Of Life" "$(mod_version "$d/QualityOfLife")" "$QOL_VERSION"
    else STATUS="$STATUS[  ]  Quality Of Life is not installed (this package: v$QOL_VERSION)."$'\n'; fi
    if [ -f "$d/MoreGamemodes/MoreGamemodes.dll" ]; then
        mod_status "More Game Modes" "$(mod_version "$d/MoreGamemodes")" "$MOREGAMEMODES_VERSION"
    else STATUS="$STATUS[  ]  More Game Modes is not installed (optional, this package: v$MOREGAMEMODES_VERSION)."$'\n'; fi
    if [ -d "$d/Payload" ]; then   # ancien nom de More Game Modes
        add_bad "The old Payload mod (now part of More Game Modes) is still installed."; add_tip "'Install / update' removes it."
    fi
    if launch_option_set; then add_ok "Steam launch option is set: Steam starts the game with the mods."
    else add_bad "Steam launch option is not set: without it the mods do NOT load."; add_tip "'Install / update' sets it for you (Steam must be closed)."; fi
    return 0
}

print_status() {
    printf '\n%sPlimpMods: status (%s)%s\n' "$B" "$PLATFORM" "$N"
    printf '%s' "$STATUS" | sed -e "s/^\[OK\]/  $G[ OK ]$N/" -e "s/^\[--\]/  $R[ -- ]$N/" -e "s/^\[  \]/  [    ]/" -e "s/^        ->/         $C>$N/"
}

# ------------------------------------------------------------------ actions

set_launch_option_flow() {   # regle l'option de lancement, avec aide si Steam est ouvert
    local opt rc; opt="$(launch_option "$GAME")"
    while true; do
        write_launch_option "$opt"; rc=$?
        if [ $rc -eq 0 ]; then LAUNCH_MSG="The Steam launch option is set: just press Play in Steam."; return 0; fi
        if [ $rc -eq 2 ] && ui_ask "Steam is open. To set the launch option for you, close Steam completely (Steam > Exit), then click 'Retry'.

Or set it yourself: in Steam, right-click MINDNIGHT > Properties > General > Launch Options, and paste:
$opt" "Retry" "I'll do it myself"; then continue; fi
        if copy_to_clipboard "$opt"; then
            LAUNCH_MSG="Set the Steam launch option yourself (it is in your clipboard): right-click MINDNIGHT > Properties > General > Launch Options, and paste:
$opt"
        else
            LAUNCH_MSG="Set the Steam launch option yourself: right-click MINDNIGHT > Properties > General > Launch Options, and type:
$opt"
        fi
        return 1
    done
}

install_mods() {
    game_running && die "MINDNIGHT is running: close it, then start the launcher again."
    if [ ! -f "$BEPINEX_ZIP" ]; then
        # version plus recente du lanceur : BepInEx a pu changer, on le prend sur sa page officielle
        local bz; bz="$(cache_dir)/$(basename "$BEPINEX_ZIP")"
        if [ -f "$bz" ] || fetch "https://github.com/BepInEx/BepInEx/releases/download/v${BEPINEX_VERSION}/$(basename "$BEPINEX_ZIP")" "$bz"; then BEPINEX_ZIP="$bz"
        else die "Some files of the package are missing ($(basename "$BEPINEX_ZIP")). Download the latest version from $SITE"; fi
    fi
    ui_mods || return 0

    ui_notify "Installing BepInEx $BEPINEX_VERSION..."
    unzip_to "$BEPINEX_ZIP" "$GAME" || die "Could not extract BepInEx (no unzip tool found: install 'unzip')."
    set_script_value "$GAME/run_bepinex.sh" executable_name "$(game_executable "$GAME")"
    set_script_value "$GAME/run_bepinex.sh" enabled "1"
    if [ "$PLATFORM" = "macos" ]; then
        # fichiers telecharges marques "quarantaine" : macOS refuserait de charger BepInEx
        xattr -dr com.apple.quarantine "$GAME/$DOORSTOP_LIB" "$GAME/run_bepinex.sh" "$GAME/BepInEx" 2>/dev/null || true
    fi

    mkdir -p "$GAME/BepInEx/plugins"
    rm -rf "$GAME/BepInEx/plugins/Dossier" 2>/dev/null                 # ancien nom de Quality Of Life
    rm -rf "$GAME/BepInEx/plugins/Payload" 2>/dev/null                 # ancien nom de More Game Modes
    find "$GAME/BepInEx/plugins" -name "*.download" -delete 2>/dev/null  # restes de telechargements
    local done_list=""
    if [ "$WANT_QOL" = "1" ]; then
        install_mod QualityOfLife "$QOL_VERSION" "$QOL_SHA"
        [ $? -eq 1 ] && die "Quality Of Life v$QOL_VERSION could not be installed. Download the latest version from $SITE"
        done_list="$done_list- Quality Of Life v$QOL_VERSION"$'\n'
    else rm -rf "$GAME/BepInEx/plugins/QualityOfLife"; fi
    if [ "$WANT_MOREGAMEMODES" = "1" ]; then
        install_mod MoreGamemodes "$MOREGAMEMODES_VERSION" "$MOREGAMEMODES_SHA"
        [ $? -eq 1 ] && die "More Game Modes v$MOREGAMEMODES_VERSION could not be installed. Download the latest version from $SITE"
        done_list="$done_list- More Game Modes v$MOREGAMEMODES_VERSION"$'\n'
    else rm -rf "$GAME/BepInEx/plugins/MoreGamemodes"; fi

    LAUNCH_MSG=""
    set_launch_option_flow
    ui_info "Done! BepInEx $BEPINEX_VERSION is installed, with:
${done_list:-(no mod)}
$LAUNCH_MSG

Start MINDNIGHT from Steam: 'Quality Of Life ... loaded' at the bottom of the main menu means it works. Problem? Open this launcher again: it shows what is missing.${UPDATE_PROBLEM:+

$(update_problem_text)}"
}

uninstall_mods() {
    game_running && die "MINDNIGHT is running: close it first."
    ui_ask "Remove BepInEx and every mod from MINDNIGHT? The game goes back to vanilla." "Uninstall" "Cancel" || return 0
    # tout BepInEx/plugins part avec BepInEx, y compris l'ancien dossier Payload (ancien nom de More Game Modes)
    rm -rf "$GAME/BepInEx" "$GAME/run_bepinex.sh" "$GAME/$DOORSTOP_LIB" "$GAME/.doorstop_version" "$GAME/changelog.txt"
    local msg="BepInEx and the mods were removed: MINDNIGHT is vanilla again."
    if write_launch_option ""; then msg="$msg The Steam launch option was cleared too."
    else msg="$msg Now clear the Steam launch option (right-click MINDNIGHT > Properties > General > Launch Options), otherwise Steam can't start the game."; fi
    ui_info "$msg"
}

set_enabled() {
    [ -f "$GAME/run_bepinex.sh" ] || die "BepInEx is not installed: choose 'Install / update' first."
    set_script_value "$GAME/run_bepinex.sh" enabled "$1"
    if [ "$1" = "1" ]; then ui_info "Mods turned back on."; else ui_info "Mods turned off: the game starts vanilla. Open the launcher again to turn them back on."; fi
}

# ------------------------------------------------------------------ main

self_update "$@"

ACTION=""; GAME_DIR=""; ASSUME_YES=0; FORCE_TERMINAL=0
ARGS=("$@")
while [ $# -gt 0 ]; do
    case "$1" in
        --status) ACTION="status" ;;
        --install) ACTION="install" ;;
        --uninstall) ACTION="uninstall" ;;
        --enable) ACTION="enable" ;;
        --disable) ACTION="disable" ;;
        --game) shift; GAME_DIR="${1:-}" ;;
        --yes|-y) ASSUME_YES=1 ;;
        --terminal) FORCE_TERMINAL=1 ;;
        -h|--help) sed -n '2,6p' "$0"; exit 0 ;;
        *) echo "unknown option: $1 (see bash install.sh --help)"; exit 1 ;;
    esac
    shift
done

# Fenetres si on n'est pas dans un terminal (double-clic), ou si MINDNIGHT_MODS_GUI est defini ; terminal sinon
if [ "$FORCE_TERMINAL" = "0" ] && [ "$ASSUME_YES" = "0" ] && { [ ! -t 0 ] || [ -n "${MINDNIGHT_MODS_GUI:-}" ]; }; then pick_gui; fi
if [ -z "$GUI" ] && [ ! -t 0 ] && [ "$ASSUME_YES" = "0" ] && [ "$FORCE_TERMINAL" = "0" ]; then
    # double-clic sans outil de fenetres (Linux sans zenity ni kdialog) : on ouvre un terminal
    for term in x-terminal-emulator konsole gnome-terminal xfce4-terminal xterm; do
        if command -v "$term" >/dev/null 2>&1; then
            case "$term" in
                gnome-terminal) exec "$term" -- bash "$0" --terminal "${ARGS[@]+"${ARGS[@]}"}" ;;
                *) exec "$term" -e bash "$0" --terminal "${ARGS[@]+"${ARGS[@]}"}" ;;
            esac
        fi
    done
fi

GAME="$(find_game)" || GAME=""
if [ -z "$GAME" ] && [ -n "$GUI" ]; then
    ui_warn "MINDNIGHT was not found in your Steam libraries. Pick its folder in the next window."
    GAME="$(ask_game_dir)" || GAME=""
fi
[ -n "$GAME" ] || die "MINDNIGHT not found. Install it with Steam, or give its folder: bash install.sh --game \"/path/to/MINDNIGHT\""

log "game: $GAME"
[ "$ACTION" = "status" ] || auto_update_mods
build_status
log "status ($PROBLEMS to fix): $(printf '%s' "$STATUS" | tr '\n' '|')${UPDATE_PROBLEM:+ problem: $UPDATE_PROBLEM}"
case "$ACTION" in
    status) print_status ;;
    install) install_mods ;;
    uninstall) uninstall_mods ;;
    enable) set_enabled 1 ;;
    disable) set_enabled 0 ;;
    *)
        [ -z "$GUI" ] && print_status
        if [ "$PROBLEMS" -eq 0 ]; then header="Everything is ready: start MINDNIGHT from Steam."
        elif [ -n "$UPDATE_WAITING" ]; then header="Close MINDNIGHT, then open PlimpMods again: it updates the mods."
        else header="Something is not ready yet ($PROBLEMS). 'Install / update' fixes it."; fi
        [ -n "$UPDATED" ] && header="Mods updated: $UPDATED.
$header"
        [ -n "$UPDATE_PROBLEM" ] && header="$header

$(update_problem_text)"
        if [ -n "$GUI" ]; then
            menu_text="PlimpMods $RELEASE_TAG  -  Quality Of Life v$QOL_VERSION, More Game Modes v$MOREGAMEMODES_VERSION, BepInEx $BEPINEX_VERSION

$STATUS
$header"
        else menu_text="$header"; fi
        choice="$(ui_menu "$menu_text" "Install / update the mods" "Turn the mods off (play vanilla)" "Turn the mods back on" "Uninstall everything")"
        case "$choice" in
            "Install / update the mods") install_mods ;;
            "Turn the mods off (play vanilla)") set_enabled 0 ;;
            "Turn the mods back on") set_enabled 1 ;;
            "Uninstall everything") uninstall_mods ;;
        esac
        ;;
esac
