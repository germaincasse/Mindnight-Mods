using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>Une ligne du panneau de parametres : case a cocher (Entry) ou valeur a faire defiler (Choice).</summary>
    internal class FeatureToggle
    {
        public string Label;
        public string Hint;
        public string Category;
        public ConfigEntry<bool> Entry;
        public ConfigEntry<int> Choice;
        public int[] Values;
        public string Suffix = "";
        public bool IsSlider;
        public int Min, Max, Step = 1;

        public string Key => Entry != null ? Entry.Definition.Key : Choice.Definition.Key;
    }

    /// <summary>Fonction toujours active : plus d'option dans le panneau, aucune raison de vouloir la couper.</summary>
    internal sealed class AlwaysOn
    {
        public bool Value => true;
    }

    internal static class Settings
    {
        public const string CatPlayers = "PLAYERS";
        public const string CatChat = "CHAT";
        public const string CatGame = "GAME";
        public const string CatMisc = "MISCELLANEOUS";
        public static readonly string[] Categories = { CatPlayers, CatChat, CatGame, CatMisc };

        public static ConfigEntry<bool> PlayerNumbers;
        // Toujours actives : la fiche du clic droit (notes, tags), l'onglet NOTES, le filtre du chat,
        // le redimensionnement du chat et le bouton d'export de fin de partie.
        public static readonly AlwaysOn PlayerNotes = new AlwaysOn();
        public static readonly AlwaysOn PlayerTags = new AlwaysOn();
        public static readonly AlwaysOn GlobalNotes = new AlwaysOn();
        public static readonly AlwaysOn ChatFilter = new AlwaysOn();
        public static readonly AlwaysOn ChatResize = new AlwaysOn();
        public static readonly AlwaysOn ChatExport = new AlwaysOn();

        public static ConfigEntry<bool> NodePips;
        public static ConfigEntry<bool> ChatTimestamps;
        public static ConfigEntry<bool> TimestampSeconds;
        public static ConfigEntry<int> ChatTextSize;
        public static ConfigEntry<float> ChatWidth;
        public static ConfigEntry<float> ChatHeight;
        public static ConfigEntry<bool> GameTimer;
        public static ConfigEntry<bool> GameModeBadge;
        public static ConfigEntry<bool> DetailedVotes;
        public static ConfigEntry<bool> ModPauseMenu;
        public static ConfigEntry<bool> HammerIcon;
        public static ConfigEntry<bool> CountryFlags;
        public static ConfigEntry<bool> AuthFix;
        public static ConfigEntry<KeyCode> ScreenshotKey;

        public static readonly List<FeatureToggle> Toggles = new List<FeatureToggle>();

        public static event Action Changed;

        public static void Bind(ConfigFile cfg)
        {
            PlayerNumbers = Add(cfg, CatPlayers, "Players", "Numbers", true, "PLAYER NUMBERS", "\"1. Name\", counted from the first proposer, counter-clockwise");
            HammerIcon = Add(cfg, CatPlayers, "Players", "Hammer", true, "HAMMER ICON", "Hammer on the player who makes the last proposal of the node if nobody passes");
            CountryFlags = Add(cfg, CatPlayers, "Players", "CountryFlags", true, "COUNTRY FLAGS", "Flag from each player's public Steam profile, in lobbies and in custom games (hidden when names are anonymous)");
            NodePips = Add(cfg, CatPlayers, "Nodes", "TeamPips", true, "NODE TEAM PIPS", "Colored pips next to each finished node showing who was on it");

            ChatTimestamps = Add(cfg, CatChat, "Chat", "Timestamps", true, "CHAT TIMESTAMPS", "Shows the time of each chat message");
            TimestampSeconds = Add(cfg, CatChat, "Chat", "TimestampSeconds", false, "  WITH SECONDS", "Timestamps as HH:MM:SS instead of HH:MM");
            ChatTextSize = AddSlider(cfg, CatChat, "Chat", "TextSize", 100, 80, 200, 5, "%", "CHAT TEXT SIZE", "Size of the chat messages");

            GameTimer = Add(cfg, CatGame, "Game", "Timer", true, "GAME TIMER", "Total game duration");
            GameModeBadge = Add(cfg, CatGame, "Game", "ModeBadge", true, "GAME MODE", "Shows the game mode at the top of the screen (DEFAULT, BLIND HACKERS, MAINFRAME, PAYLOAD, ALPHAS)");
            DetailedVotes = Add(cfg, CatGame, "Game", "DetailedVoteHistory", true, "DETAILED VOTE HISTORY", "VOTE HISTORY tab: every proposal of every node (who proposed, the team, the votes), not only the team that went. Off: the game's table.");

            AuthFix = Add(cfg, CatMisc, "Network", "LoginFix", true, "LOGIN FIX", "Waits for Steam to validate your login ticket before sending it, and retries more. Helps when stuck on Authorizing.");

            // Pas dans le panneau, seulement dans le fichier de config.
            ModPauseMenu = Hidden(cfg, "Game", "PauseMenu", true, "Escape in game opens the mod panel, with the sound sliders, instead of the game's menu.");

            ChatWidth = cfg.Bind("Chat", "Width", 0f, "Chat width chosen by dragging (0 = original size).");
            ChatHeight = cfg.Bind("Chat", "Height", 0f, "Chat height chosen by dragging (0 = original size).");
            ScreenshotKey = cfg.Bind("Debug", "ScreenshotKey", KeyCode.F11, "Saves a screenshot to BepInEx/config/QualityOfLife/screenshots (to share layout issues).");
        }

        private static ConfigEntry<bool> Add(ConfigFile cfg, string category, string section, string key, bool def, string label, string hint)
        {
            var e = cfg.Bind(section, key, def, hint);
            e.SettingChanged += (s, a) => Changed?.Invoke();
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, Entry = e });
            return e;
        }

        private static ConfigEntry<bool> Hidden(ConfigFile cfg, string section, string key, bool def, string description)
        {
            var e = cfg.Bind(section, key, def, description);
            e.SettingChanged += (s, a) => Changed?.Invoke();
            return e;
        }

        private static ConfigEntry<int> AddSlider(ConfigFile cfg, string category, string section, string key, int def, int min, int max, int step, string suffix, string label, string hint)
        {
            var e = cfg.Bind(section, key, def, new ConfigDescription(hint, new AcceptableValueRange<int>(min, max)));
            e.SettingChanged += (s, a) => Changed?.Invoke();
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, Choice = e, IsSlider = true, Min = min, Max = max, Step = step, Suffix = suffix });
            return e;
        }

        private static ConfigEntry<int> AddChoice(ConfigFile cfg, string category, string section, string key, int def, int[] values, string suffix, string label, string hint)
        {
            var e = cfg.Bind(section, key, def, new ConfigDescription(hint, new AcceptableValueList<int>(values)));
            e.SettingChanged += (s, a) => Changed?.Invoke();
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, Choice = e, Values = values, Suffix = suffix });
            return e;
        }
    }
}
