using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Fonctions que l'hote d'une partie custom peut interdire (tournois). L'ordre fixe le bit de chaque fonction dans
    /// le message envoye aux autres joueurs : on ajoute a la fin, on ne reordonne jamais.
    /// </summary>
    internal enum Ban
    {
        PlayerNumbers, HammerIcon, NodePips, GameTimer, GameMode, DetailedVotes,
        ChatTimestamps, ChatTextSize, ChatResize, NotesAndTags, ChatFilter,
    }

    /// <summary>Une ligne du panneau de parametres : case a cocher (Entry), slider (Choice) ou bouton (OnClick).</summary>
    internal class FeatureToggle
    {
        public string Label;
        public string Hint;
        public string Category;
        public ConfigEntry<bool> Entry;
        public ConfigEntry<int> Choice;
        public string Suffix = "";
        public bool IsSlider;
        public int Min, Max, Step = 1;
        // Ligne-bouton : action au clic, texte vert a droite (ex. "RESET")
        public Action OnClick;
        public string ActionText;
        // Fonction que l'hote peut interdire (la ligne est alors barree et bloquee)
        public Ban? Ban;

        public string Key => Entry != null ? Entry.Definition.Key : Choice != null ? Choice.Definition.Key : Label.Trim().Replace(' ', '_');

        public bool Banned => Tournament.IsBanned(Ban);
    }

    /// <summary>Option a cocher. Sa valeur lue est fausse quand l'hote l'a interdite pour la partie en cours.</summary>
    internal sealed class BoolOption
    {
        public readonly ConfigEntry<bool> Entry;
        private readonly Ban? ban;

        public BoolOption(ConfigEntry<bool> entry, Ban? ban)
        {
            Entry = entry;
            this.ban = ban;
        }

        public bool Value
        {
            get => Entry.Value && !Tournament.IsBanned(ban);
            set => Entry.Value = value;
        }
    }

    /// <summary>Reglage numerique. Interdit par l'hote : valeur par defaut.</summary>
    internal sealed class IntOption
    {
        public readonly ConfigEntry<int> Entry;
        private readonly Ban? ban;

        public IntOption(ConfigEntry<int> entry, Ban? ban)
        {
            Entry = entry;
            this.ban = ban;
        }

        public int Value
        {
            get => Tournament.IsBanned(ban) ? (int)Entry.DefaultValue : Entry.Value;
            set => Entry.Value = value;
        }
    }

    /// <summary>Fonction sans option dans le panneau (aucune raison de la couper), sauf si l'hote l'interdit.</summary>
    internal sealed class AlwaysOn
    {
        private readonly Ban? ban;

        public AlwaysOn(Ban? ban = null) => this.ban = ban;

        public bool Value => !Tournament.IsBanned(ban);
    }

    internal static class Settings
    {
        public const string CatPlayers = "Players";
        public const string CatGame = "Game";
        public const string CatChat = "Chat";
        public const string CatMisc = "Miscellaneous";

        // Toujours actives : la fiche du clic droit (notes, tags), l'onglet NOTES, le filtre du chat
        // et le bouton d'export de fin de partie.
        public static readonly AlwaysOn PlayerNotes = new AlwaysOn(QualityOfLife.Ban.NotesAndTags);
        public static readonly AlwaysOn PlayerTags = new AlwaysOn(QualityOfLife.Ban.NotesAndTags);
        public static readonly AlwaysOn GlobalNotes = new AlwaysOn(QualityOfLife.Ban.NotesAndTags);
        public static readonly AlwaysOn ChatFilter = new AlwaysOn(QualityOfLife.Ban.ChatFilter);
        public static readonly AlwaysOn ChatExport = new AlwaysOn();

        public static BoolOption PlayerNumbers;
        public static BoolOption HammerIcon;
        public static ConfigEntry<bool> CountryFlags;
        public static BoolOption NodePips;
        public static BoolOption GameTimer;
        public static BoolOption GameModeBadge;
        public static BoolOption DetailedVotes;
        public static BoolOption ChatTimestamps;
        public static BoolOption TimestampSeconds;
        public static IntOption ChatTextSize;

        /// <summary>Texte des notes (d'un joueur et onglet NOTES) : 20 a 100 %, suit la taille du texte du chat.</summary>
        public static int NotesFontSize => UnityEngine.Mathf.RoundToInt(20f * ChatTextSize.Value / 100f);
        public static BoolOption ChatResize;
        public static ConfigEntry<bool> AuthFix;
        public static ConfigEntry<bool> PerfStats;
        public static ConfigEntry<bool> ModPauseMenu;
        public static ConfigEntry<KeyCode> ScreenshotKey;

        public static readonly List<FeatureToggle> Toggles = new List<FeatureToggle>();

        public static event Action Changed;

        /// <summary>Les options ont change sans passer par la config (fonctions interdites par l'hote).</summary>
        public static void RaiseChanged() => Changed?.Invoke();

        public static void Bind(ConfigFile cfg)
        {
            // Sections et cles de config inchangees (les choix des joueurs sont gardes), seules les categories bougent.
            PlayerNumbers = new BoolOption(Add(cfg, CatPlayers, "Players", "Numbers", true, "Show player positions", "\"1. Name\", counted from the first proposer, counter-clockwise", QualityOfLife.Ban.PlayerNumbers), QualityOfLife.Ban.PlayerNumbers);
            HammerIcon = new BoolOption(Add(cfg, CatPlayers, "Players", "Hammer", true, "Show hammer icon", "Hammer on the player who makes the last proposal of the node if nobody passes", QualityOfLife.Ban.HammerIcon), QualityOfLife.Ban.HammerIcon);
            CountryFlags = Add(cfg, CatPlayers, "Players", "CountryFlags", true, "Show country flags", "Flag from each player's public Steam profile, in lobbies and in custom games (only for real names, never when names are anonymous)", null);

            NodePips = new BoolOption(Add(cfg, CatGame, "Nodes", "TeamPips", true, "Show node team pips", "Colored pips next to each finished node showing who was on it", QualityOfLife.Ban.NodePips), QualityOfLife.Ban.NodePips);
            GameTimer = new BoolOption(Add(cfg, CatGame, "Game", "Timer", true, "Show game timer", "Total game duration", QualityOfLife.Ban.GameTimer), QualityOfLife.Ban.GameTimer);
            GameModeBadge = new BoolOption(Add(cfg, CatGame, "Game", "ModeBadge", true, "Show game mode", "Shows the game mode at the top of the screen (DEFAULT, BLIND HACKERS, MAINFRAME, PAYLOAD, ALPHAS)", QualityOfLife.Ban.GameMode), QualityOfLife.Ban.GameMode);
            DetailedVotes = new BoolOption(Add(cfg, CatGame, "Game", "DetailedVoteHistory", true, "Better vote history", "VOTE HISTORY tab: every proposal of every node (who proposed, the team, the votes), not only the team that went. Off: the game's table.", QualityOfLife.Ban.DetailedVotes), QualityOfLife.Ban.DetailedVotes);

            ChatTimestamps = new BoolOption(Add(cfg, CatChat, "Chat", "Timestamps", true, "Show chat timestamps", "Shows the time of each chat message", QualityOfLife.Ban.ChatTimestamps), QualityOfLife.Ban.ChatTimestamps);
            TimestampSeconds = new BoolOption(Add(cfg, CatChat, "Chat", "TimestampSeconds", false, "  With seconds", "Timestamps as HH:MM:SS instead of HH:MM", QualityOfLife.Ban.ChatTimestamps), QualityOfLife.Ban.ChatTimestamps);
            ChatTextSize = new IntOption(AddSlider(cfg, CatChat, "Chat", "TextSize", 100, 80, 200, 5, "%", "Chat text size", "Size of the chat messages", QualityOfLife.Ban.ChatTextSize), QualityOfLife.Ban.ChatTextSize);
            ChatResize = new BoolOption(Add(cfg, CatChat, "Chat", "Resize", true, "Chat resize", "Handle at the top right of the chat: drag it to make the chat bigger. Off: the chat keeps its original size.", QualityOfLife.Ban.ChatResize), QualityOfLife.Ban.ChatResize);
            AddAction(CatChat, "  Reset chat size", "Reset", "Puts the chat back to its original size (it also starts at that size every time you launch the game)", global::QualityOfLife.ChatResize.ResetSize, QualityOfLife.Ban.ChatResize);

            // skins favoris : toujours actifs, sans option
            global::QualityOfLife.FavoriteSkins.Bind(cfg);
            RedeemCodes.Bind(cfg);
            PerfStats = Add(cfg, CatMisc, "Debug", "PerfStats", false, "Performance stats", "FPS, frame, CPU and GPU times and memory, bottom right.", null);
            AuthFix = Add(cfg, CatMisc, "Network", "LoginFix", true, "Login fix", "Waits for Steam to validate your login ticket before sending it, and retries more. Helps when stuck on Authorizing.", null);

            // Pas dans le panneau, seulement dans le fichier de config.
            ModPauseMenu = Hidden(cfg, "Game", "PauseMenu", true, "Escape in game opens the mod panel, with the sound sliders, instead of the game's menu.");
            Tournament.HostBans = cfg.Bind("Tournament", "BannedFeatures", 0,
                "Features banned in the games of the custom lobbies you host (set with the QoL RULES button of the lobby). 0 = everything allowed.");
            Tournament.HostModBans = cfg.Bind("Tournament", "BannedMods", 0,
                "Mods that are not part of PlimpMods, banned in the games of the custom lobbies you host (2 = banned, 0 = allowed).");

            RemoveOldChatSize(cfg);
            ScreenshotKey = cfg.Bind("Debug", "ScreenshotKey", KeyCode.F11, "Saves a screenshot to BepInEx/config/QualityOfLife/screenshots (to share layout issues).");
        }

        private static ConfigEntry<bool> Add(ConfigFile cfg, string category, string section, string key, bool def, string label, string hint, Ban? ban)
        {
            var e = cfg.Bind(section, key, def, hint);
            e.SettingChanged += (s, a) => Changed?.Invoke();
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, Entry = e, Ban = ban });
            return e;
        }

        private static ConfigEntry<bool> Hidden(ConfigFile cfg, string section, string key, bool def, string description)
        {
            var e = cfg.Bind(section, key, def, description);
            e.SettingChanged += (s, a) => Changed?.Invoke();
            return e;
        }

        /// <summary>
        /// Jusqu'a la 0.6.0, la taille du chat etait gardee dans la config : une poignee perdue derriere l'interface
        /// restait perdue d'un lancement a l'autre. Elle ne dure plus que la session, on efface les anciennes valeurs.
        /// </summary>
        private static void RemoveOldChatSize(ConfigFile cfg)
        {
            try
            {
                var orphans = HarmonyLib.Traverse.Create(cfg).Property("OrphanedEntries").GetValue<Dictionary<ConfigDefinition, string>>();
                if (orphans == null) return;
                bool removed = orphans.Remove(new ConfigDefinition("Chat", "Width"));
                removed |= orphans.Remove(new ConfigDefinition("Chat", "Height"));
                if (removed) cfg.Save();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Old chat size not removed from the config: " + e.Message);
            }
        }

        private static void AddAction(string category, string label, string actionText, string hint, Action onClick, Ban? ban)
        {
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, OnClick = onClick, ActionText = actionText, Ban = ban });
        }

        private static ConfigEntry<int> AddSlider(ConfigFile cfg, string category, string section, string key, int def, int min, int max, int step, string suffix, string label, string hint, Ban? ban)
        {
            var e = cfg.Bind(section, key, def, new ConfigDescription(hint, new AcceptableValueRange<int>(min, max)));
            e.SettingChanged += (s, a) => Changed?.Invoke();
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, Choice = e, IsSlider = true, Min = min, Max = max, Step = step, Suffix = suffix, Ban = ban });
            return e;
        }
    }
}
