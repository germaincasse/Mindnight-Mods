using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace QualityOfLife
{
    [Serializable]
    public class PlayerData
    {
        public int Slot;
        public string Name = "";
        public int Color;
        public int Number;
        public int Tag;
        // Tag Alpha / Beta (mode Alphas du mod More Gamemodes) : 0 aucun, 1 Alpha, 2 Beta. Cumulable avec Tag.
        public int Align;
        public string Notes = "";
        // Position de sa fiche (clic droit) une fois deplacee a la souris : coin haut gauche, unites de l'overlay
        public bool PopupPlaced;
        public int PopupX;
        public int PopupY;
    }

    [Serializable]
    public class ChatLineData
    {
        public long UtcTicks;
        public bool TimeKnown;
        public int Slot = -1;
        public string From = "";
        public string Message = "";
    }

    /// <summary>Etat local d'une partie : survit a une deconnexion / reconnexion.</summary>
    [Serializable]
    public class SessionData
    {
        public string Key = "";
        public string Map = "";
        public long CreatedUtcTicks;
        public long StartUtcTicks;
        public bool StartApprox;
        public long EndUtcTicks;
        public bool Ended;
        public string Result = "";
        public string GlobalNotes = "";
        public int Bans; // fonctions interdites par l'hote (Tournament), gardees pour une reconnexion
        public int BanMods; // mods interdits par l'hote
        public List<PlayerData> Players = new List<PlayerData>();
        public List<ChatLineData> Chat = new List<ChatLineData>();

        public PlayerData Player(int slot)
        {
            foreach (var p in Players)
                if (p.Slot == slot) return p;
            var np = new PlayerData { Slot = slot };
            Players.Add(np);
            return np;
        }
    }

    /// <summary>Sauvegarde de la session courante dans BepInEx/config/QualityOfLife/session.json.</summary>
    internal static class Store
    {
        public static SessionData Current;

        private static bool dirty;
        private static float nextSave;

        private static string FilePath => Path.Combine(Plugin.DataDir, "session.json");

        public static void MarkDirty() => dirty = true;

        public static void Tick()
        {
            if (dirty && Time.unscaledTime >= nextSave) SaveNow();
        }

        public static void SaveNow()
        {
            if (Current == null || !dirty) return;
            dirty = false;
            nextSave = Time.unscaledTime + 3f;
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, MiniJson.Write(ToJson(Current)), new System.Text.UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Session save failed: " + e.Message);
            }
        }

        public static SessionData LoadLast()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                return FromJson(MiniJson.Read(File.ReadAllText(FilePath)) as Dictionary<string, object>);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Session load failed: " + e.Message);
                return null;
            }
        }

        // ------------------------------------------------------------------ (de)serialisation

        private static Dictionary<string, object> ToJson(SessionData s)
        {
            var players = new List<object>();
            foreach (var p in s.Players)
                players.Add(new Dictionary<string, object>
                {
                    ["Slot"] = p.Slot, ["Name"] = p.Name, ["Color"] = p.Color,
                    ["Number"] = p.Number, ["Tag"] = p.Tag, ["Notes"] = p.Notes,
                    ["PopupPlaced"] = p.PopupPlaced, ["PopupX"] = p.PopupX, ["PopupY"] = p.PopupY,
                });
            var chat = new List<object>();
            foreach (var c in s.Chat)
                chat.Add(new Dictionary<string, object>
                {
                    ["UtcTicks"] = c.UtcTicks, ["TimeKnown"] = c.TimeKnown, ["Slot"] = c.Slot,
                    ["From"] = c.From, ["Message"] = c.Message,
                });
            return new Dictionary<string, object>
            {
                ["Version"] = 1,
                ["Key"] = s.Key, ["Map"] = s.Map,
                ["CreatedUtcTicks"] = s.CreatedUtcTicks, ["StartUtcTicks"] = s.StartUtcTicks, ["StartApprox"] = s.StartApprox,
                ["EndUtcTicks"] = s.EndUtcTicks, ["Ended"] = s.Ended, ["Result"] = s.Result,
                ["GlobalNotes"] = s.GlobalNotes,
                ["Bans"] = (long)s.Bans,
                ["BanMods"] = (long)s.BanMods,
                ["Players"] = players,
                ["Chat"] = chat,
            };
        }

        private static SessionData FromJson(Dictionary<string, object> o)
        {
            if (o == null) return null;
            var s = new SessionData
            {
                Key = MiniJson.Str(o, "Key"),
                Map = MiniJson.Str(o, "Map"),
                CreatedUtcTicks = MiniJson.Long(o, "CreatedUtcTicks"),
                StartUtcTicks = MiniJson.Long(o, "StartUtcTicks"),
                StartApprox = MiniJson.Bool(o, "StartApprox"),
                EndUtcTicks = MiniJson.Long(o, "EndUtcTicks"),
                Ended = MiniJson.Bool(o, "Ended"),
                Result = MiniJson.Str(o, "Result"),
                GlobalNotes = MiniJson.Str(o, "GlobalNotes"),
                Bans = (int)MiniJson.Long(o, "Bans"),
                BanMods = (int)MiniJson.Long(o, "BanMods"),
            };
            foreach (var item in MiniJson.List(o, "Players"))
            {
                if (!(item is Dictionary<string, object> p)) continue;
                s.Players.Add(new PlayerData
                {
                    Slot = MiniJson.Int(p, "Slot"), Name = MiniJson.Str(p, "Name"), Color = MiniJson.Int(p, "Color"),
                    Number = MiniJson.Int(p, "Number"), Tag = MiniJson.Int(p, "Tag"), Notes = MiniJson.Str(p, "Notes"),
                    PopupPlaced = MiniJson.Bool(p, "PopupPlaced"), PopupX = MiniJson.Int(p, "PopupX"), PopupY = MiniJson.Int(p, "PopupY"),
                });
            }
            foreach (var item in MiniJson.List(o, "Chat"))
            {
                if (!(item is Dictionary<string, object> c)) continue;
                s.Chat.Add(new ChatLineData
                {
                    UtcTicks = MiniJson.Long(c, "UtcTicks"), TimeKnown = MiniJson.Bool(c, "TimeKnown"), Slot = MiniJson.Int(c, "Slot"),
                    From = MiniJson.Str(c, "From"), Message = MiniJson.Str(c, "Message"),
                });
            }
            return s;
        }
    }
}
