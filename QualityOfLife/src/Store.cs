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
        // Opinion (une seule, voir Tags) et traits (un bit par trait, voir Traits)
        public int Tag;
        public int Traits;
        // Tag Alpha / Beta (mode Alphas du mod More Game Modes) : 0 aucun, 1 Alpha, 2 Beta. Cumulable avec Tag.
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

    /// <summary>
    /// Etat local d'UNE partie (notes, opinions, traits, chrono...). Il ne passe jamais d'une partie a une autre : il survit
    /// seulement a une deconnexion, le temps de revenir dans la meme partie.
    /// </summary>
    [Serializable]
    public class SessionData
    {
        /// <summary>Partie de test : rien n'est ecrit sur le disque.</summary>
        public bool Offline;
        /// <summary>Numero de la partie sur le serveur (vide : inconnu, donc jamais reprise).</summary>
        public string MatchId = "";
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
        public int TimeLimit; // limite de temps de l'hote, en minutes (0 : aucune)
        public bool NoPassing; // passes interdites par l'hote
        public List<PlayerData> Players = new List<PlayerData>();
        public List<ChatLineData> Chat = new List<ChatLineData>();

        /// <summary>
        /// Est-ce l'etat de cette partie-la, qu'on rejoint apres une deconnexion ? Il faut le meme numero de partie du
        /// serveur ET les memes joueurs aux memes places sur la meme carte, une partie pas finie, et moins de 6 heures.
        /// </summary>
        public bool IsSameGame(string matchId, string key, DateTime utcNow)
        {
            if (Offline || Ended || string.IsNullOrEmpty(matchId) || MatchId != matchId || Key != key) return false;
            double hours = (utcNow - new DateTime(CreatedUtcTicks, DateTimeKind.Utc)).TotalHours;
            return hours >= 0 && hours < 6;
        }

        public PlayerData Player(int slot)
        {
            foreach (var p in Players)
                if (p.Slot == slot) return p;
            var np = new PlayerData { Slot = slot };
            Players.Add(np);
            return np;
        }
    }

    /// <summary>
    /// Sauvegarde de la partie en cours dans BepInEx/config/QualityOfLife/session.json, pour une reconnexion. Le fichier est
    /// efface des que la partie est finie ou abandonnee.
    /// </summary>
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
            if (Current.Offline) return;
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

        /// <summary>
        /// Sortie d'une partie : il n'en reste rien en memoire. Sur le disque, finie elle est effacee ; sinon elle reste
        /// (deja sauvegardee), pour une reconnexion.
        /// </summary>
        public static void Close()
        {
            if (Current != null && !Current.Offline && Current.Ended) DeleteFile();
            dirty = false;
            Current = null;
        }

        /// <summary>Lancement du jeu : un reste de partie finie ou trop ancienne est efface.</summary>
        public static void DropOld()
        {
            if (!File.Exists(FilePath)) return;
            var last = LoadLast();
            if (last == null || string.IsNullOrEmpty(last.MatchId) || !last.IsSameGame(last.MatchId, last.Key, DateTime.UtcNow)) DeleteFile();
        }

        public static void DeleteFile()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Session not deleted: " + e.Message);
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
                    ["Number"] = p.Number, ["Tag"] = p.Tag, ["Traits"] = p.Traits, ["Align"] = p.Align, ["Notes"] = p.Notes,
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
                ["MatchId"] = s.MatchId, ["Key"] = s.Key, ["Map"] = s.Map,
                ["CreatedUtcTicks"] = s.CreatedUtcTicks, ["StartUtcTicks"] = s.StartUtcTicks, ["StartApprox"] = s.StartApprox,
                ["EndUtcTicks"] = s.EndUtcTicks, ["Ended"] = s.Ended, ["Result"] = s.Result,
                ["GlobalNotes"] = s.GlobalNotes,
                ["Bans"] = (long)s.Bans,
                ["BanMods"] = (long)s.BanMods,
                ["TimeLimit"] = (long)s.TimeLimit,
                ["NoPassing"] = s.NoPassing,
                ["Players"] = players,
                ["Chat"] = chat,
            };
        }

        private static SessionData FromJson(Dictionary<string, object> o)
        {
            if (o == null) return null;
            var s = new SessionData
            {
                MatchId = MiniJson.Str(o, "MatchId"),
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
                TimeLimit = (int)MiniJson.Long(o, "TimeLimit"),
                NoPassing = MiniJson.Bool(o, "NoPassing"),
            };
            foreach (var item in MiniJson.List(o, "Players"))
            {
                if (!(item is Dictionary<string, object> p)) continue;
                s.Players.Add(new PlayerData
                {
                    Slot = MiniJson.Int(p, "Slot"), Name = MiniJson.Str(p, "Name"), Color = MiniJson.Int(p, "Color"),
                    Number = MiniJson.Int(p, "Number"), Tag = MiniJson.Int(p, "Tag"), Traits = MiniJson.Int(p, "Traits"),
                    Align = MiniJson.Int(p, "Align"), Notes = MiniJson.Str(p, "Notes"),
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
