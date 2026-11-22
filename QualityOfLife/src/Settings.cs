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

        public string Key => Entry != null ? Entry.Definition.Key : Choice.Definition.Key;
    }

    internal static class Settings
    {
        public const string CatPlayers = "PLAYERS";
        public const string CatChat = "CHAT";
        public const string CatGame = "GAME";
        public static readonly string[] Categories = { CatPlayers, CatChat, CatGame };

        public static ConfigEntry<bool> PlayerNumbers;
        public static ConfigEntry<bool> PlayerNotes;
        public static ConfigEntry<bool> PlayerTags;
        public static ConfigEntry<bool> GlobalNotes;
        public static ConfigEntry<bool> NodePips;
        public static ConfigEntry<bool> ChatTimestamps;
        public static ConfigEntry<bool> TimestampSeconds;
        public static ConfigEntry<bool> ChatFilter;
        public static ConfigEntry<bool> ChatExport;
        public static ConfigEntry<bool> ChatResize;
        public static ConfigEntry<int> ChatTextSize;
        public static ConfigEntry<float> ChatWidth;
        public static ConfigEntry<float> ChatHeight;
        public static ConfigEntry<bool> GameTimer;
        public static ConfigEntry<bool> HammerIcon;
        public static ConfigEntry<bool> CountryFlags;
        public static ConfigEntry<bool> AuthFix;
        public static ConfigEntry<KeyCode> PanelKey;
        public static ConfigEntry<KeyCode> ScreenshotKey;

        public static readonly List<FeatureToggle> Toggles = new List<FeatureToggle>();

        public static event Action Changed;

        public static void Bind(ConfigFile cfg)
        {
            PlayerNumbers = Add(cfg, CatPlayers, "Players", "Numbers", true, "PLAYER NUMBERS", "\"1 - Name\", counted from the first proposer, counter-clockwise");
            PlayerNotes = Add(cfg, CatPlayers, "Players", "Notes", true, "PLAYER NOTES", "Right-click a player to write notes about them");
            PlayerTags = Add(cfg, CatPlayers, "Players", "Tags", true, "SUSPICION TAGS", "Right-click a player to tag them (trust, unsure, suspect, hacker)");
            HammerIcon = Add(cfg, CatPlayers, "Players", "Hammer", true, "HAMMER ICON", "Hammer on the player who makes the last proposal of the node if nobody passes");
            CountryFlags = Add(cfg, CatPlayers, "Players", "CountryFlags", true, "COUNTRY FLAGS", "Each player's flag from their public Steam profile, in custom lobbies and in game");
            NodePips = Add(cfg, CatPlayers, "Nodes", "TeamPips", true, "NODE TEAM PIPS", "Colored pips next to each finished node showing who was on it");

            GlobalNotes = Add(cfg, CatChat, "Chat", "NotesTab", true, "NOTES TAB", "A NOTES tab next to CHAT for your global notes");
            ChatTimestamps = Add(cfg, CatChat, "Chat", "Timestamps", true, "CHAT TIMESTAMPS", "Shows the time of each chat message");
            TimestampSeconds = Add(cfg, CatChat, "Chat", "TimestampSeconds", false, "  WITH SECONDS", "Timestamps as HH:MM:SS instead of HH:MM");
            ChatFilter = Add(cfg, CatChat, "Chat", "Filter", true, "CHAT FILTER", "Isolate the messages of a single player");
            ChatResize = Add(cfg, CatChat, "Chat", "Resize", true, "CHAT RESIZE", "Drag the icon above the chat to make it bigger (the original size is the minimum)");
            ChatTextSize = AddChoice(cfg, CatChat, "Chat", "TextSize", 100, new[] { 100, 115, 130, 150 }, "%", "CHAT TEXT SIZE", "Bigger text for the chat messages (click to change)");
            ChatExport = Add(cfg, CatChat, "Chat", "ExportButton", true, "CHAT EXPORT", "Export button at the end of the game (chat, nodes, notes)");

            GameTimer = Add(cfg, CatGame, "Game", "Timer", true, "GAME TIMER", "Total game duration, kept across reconnections");
            AuthFix = Add(cfg, CatGame, "Network", "LoginFix", true, "LOGIN FIX", "Waits for Steam to validate your login ticket before sending it, and retries more. Helps when stuck on Authorizing.");

            ChatWidth = cfg.Bind("Chat", "Width", 0f, "Chat width chosen by dragging (0 = original size).");
            ChatHeight = cfg.Bind("Chat", "Height", 0f, "Chat height chosen by dragging (0 = original size).");
            PanelKey = cfg.Bind("General", "PanelKey", KeyCode.F8, "Key that opens the QualityOfLife settings panel anywhere.");
            ScreenshotKey = cfg.Bind("Debug", "ScreenshotKey", KeyCode.F11, "Saves a screenshot to BepInEx/config/QualityOfLife/screenshots (to share layout issues).");
        }

        private static ConfigEntry<bool> Add(ConfigFile cfg, string category, string section, string key, bool def, string label, string hint)
        {
            var e = cfg.Bind(section, key, def, hint);
            e.SettingChanged += (s, a) => Changed?.Invoke();
            Toggles.Add(new FeatureToggle { Label = label, Hint = hint, Category = category, Entry = e });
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
