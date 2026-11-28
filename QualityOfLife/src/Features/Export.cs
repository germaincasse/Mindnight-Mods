using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Bouton d'export en fin de partie + ecriture du fichier texte.</summary>
    internal static class ExportFeature
    {
        private static Button endButton;

        public static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MINDNIGHT QualityOfLife");

        public static void OnGameEnd()
        {
            if (!Game.Active || endButton != null) return;
            var cont = Game.PM.ui.btnContinueToEndScreen;
            if (cont == null) return;
            var crt = (RectTransform)cont.transform;
            endButton = MenuButtons.CloneButton(cont, crt.parent, "QolExportButton", "EXPORT CHAT", Export);
            var rt = (RectTransform)endButton.transform;
            rt.pivot = new Vector2(1f, crt.pivot.y);
            float contLeft = crt.anchoredPosition.x - crt.sizeDelta.x * crt.pivot.x;
            rt.anchoredPosition = new Vector2(contLeft - 16f, crt.anchoredPosition.y);
            rt.sizeDelta = new Vector2(250f, crt.sizeDelta.y);
            Refresh();
        }

        public static void Detach()
        {
            endButton = null;
            folderButton = null;
        }

        public static void Refresh()
        {
            if (endButton != null) endButton.gameObject.SetActive(Settings.ChatExport.Value);
            if (folderButton != null) folderButton.gameObject.SetActive(Settings.ChatExport.Value && lastExport != null);
        }

        public static void Export()
        {
            try
            {
                string path = ExportWriter.Write();
                lastExport = path;
                Toast.Show("Game exported.", 5f);
                Plugin.Log.LogInfo("Exported game log: " + path);
                ShowFolderButton();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError(e);
                Toast.Show("Export failed: " + e.Message, 7f);
            }
        }

        private static Button folderButton;
        private static string lastExport;

        /// <summary>Apres un export : bouton "OPEN FOLDER" juste au-dessus du bouton d'export.</summary>
        private static void ShowFolderButton()
        {
            if (endButton == null || !Game.Active) return;
            if (folderButton == null)
            {
                var cont = Game.PM.ui.btnContinueToEndScreen;
                if (cont == null) return;
                var ert = (RectTransform)endButton.transform;
                folderButton = MenuButtons.CloneButton(cont, ert.parent, "QolExportFolder", "OPEN FOLDER", OpenFolder);
                var rt = (RectTransform)folderButton.transform;
                rt.anchorMin = ert.anchorMin;
                rt.anchorMax = ert.anchorMax;
                rt.pivot = ert.pivot;
                rt.sizeDelta = ert.sizeDelta;
                rt.anchoredPosition = ert.anchoredPosition + new Vector2(0f, ert.sizeDelta.y + 10f);
            }
            folderButton.gameObject.SetActive(true);
        }

        /// <summary>Ouvre le dossier des exports (sous Windows, avec le dernier fichier selectionne).</summary>
        private static void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if (Application.platform == RuntimePlatform.WindowsPlayer && lastExport != null && File.Exists(lastExport))
                    System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + lastExport + "\"");
                else Application.OpenURL(new Uri(Folder).AbsoluteUri);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError(e);
                Toast.Show("Could not open the folder: " + e.Message, 7f);
            }
        }

    }

    internal static class ExportWriter
    {
        // (une ancienne version pouvait y laisser un emoji du serveur : "X3" remplace par un sprite, ":emoji_...:" ici)
        private static readonly Regex CodedMessage = new Regex(@"^\[(ALPHAS|PAYLOAD|MG|QOL)\]\s+([0-9A-Z]{16,70}|(?=.*:emoji_)(?:[0-9A-Z]|:emoji_\w+:){8,})$");

        public static string Write()
        {
            var s = Game.S;
            if (s == null) throw new InvalidOperationException("no game to export");
            var pm = Game.Active ? Game.PM : null;
            var sb = new StringBuilder();

            DateTime startLocal = new DateTime(s.StartUtcTicks != 0 ? s.StartUtcTicks : s.CreatedUtcTicks, DateTimeKind.Utc).ToLocalTime();
            string duration = GameTimer.Elapsed(out bool approx);

            sb.AppendLine($"MINDNIGHT game log, exported by {ModInfo.Name} {ModInfo.Version} (by {ModInfo.Author})");
            sb.AppendLine(new string('=', 64));
            sb.AppendLine($"Date     : {startLocal:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"Map      : {s.Map}");
            sb.AppendLine($"Duration : {duration}{(approx ? " (approx., started from a reconnection)" : "")}");
            if (!string.IsNullOrEmpty(s.Result)) sb.AppendLine($"Result   : {s.Result}");
            if (pm != null && pm.localGuy != null) sb.AppendLine($"You      : {Game.PlainLabel(pm.localGuy)}");
            sb.AppendLine();

            // ---- joueurs
            var roles = new Dictionary<int, string>();
            if (pm?.gameEndPacket?.Roles != null)
                foreach (var r in pm.gameEndPacket.Roles) roles[r.Slot] = r.Role.ToString().ToUpperInvariant();

            sb.AppendLine("PLAYERS");
            foreach (var p in s.Players.OrderBy(x => x.Number))
            {
                string role = roles.TryGetValue(p.Slot, out var rr) ? rr : "";
                string tags = Traits.Describe(p);
                string tag = tags.Length > 0 ? "tags: " + tags : "";
                sb.AppendLine($"  {p.Number,2}. {p.Name,-22} {role,-9} {tag}".TrimEnd());
            }
            sb.AppendLine();

            // ---- noeuds
            var hist = pm?.GameSession?.MatchHistory;
            if (hist != null)
            {
                sb.AppendLine("NODES");
                foreach (var node in hist.NodeHistory)
                {
                    string state = node.State == NodeState.Secured ? "SECURED" : node.State == NodeState.Hacked ? $"HACKED ({node.NumHacks} hack{(node.NumHacks > 1 ? "s" : "")})" : node.State.ToString().ToUpperInvariant();
                    sb.AppendLine($"  Node {node.NodeNumber}: {state}");
                    int k = 1;
                    foreach (var prop in node.ProposeHistoryList)
                    {
                        string team = Names(prop.ProposedPlayers);
                        string votes = prop.IsCompleted
                            ? $" | for: {Names(prop.AgreedGuys)} | against: {Names(prop.RefusedGuys)}"
                            : "";
                        sb.AppendLine($"    #{k++} by {Game.PlainLabel(prop.Proposer)}: [{team}]{votes}");
                    }
                }
                sb.AppendLine();
            }

            // ---- chat
            sb.AppendLine("CHAT");
            foreach (var line in s.Chat)
            {
                // messages codes du mod More Game Modes ("[ALPHAS] XXXX..."), illisibles : pas dans l'export
                if (CodedMessage.IsMatch(Strip(line.Message).Trim())) continue;
                string clock = line.TimeKnown ? new DateTime(line.UtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss") : "--:--:--";
                string rel = line.TimeKnown && s.StartUtcTicks != 0 && line.UtcTicks >= s.StartUtcTicks
                    ? "+" + GameTimer.Format(TimeSpan.FromTicks(line.UtcTicks - s.StartUtcTicks))
                    : "";
                string who = line.Slot >= 0 ? NumberedFrom(line) : Strip(line.From);
                sb.AppendLine($"  [{clock}] {rel,-8} {who}{Strip(line.Message)}");
            }
            sb.AppendLine();

            // ---- notes
            sb.AppendLine("NOTES");
            if (!string.IsNullOrEmpty(s.GlobalNotes))
            {
                sb.AppendLine("  Global:");
                foreach (var l in s.GlobalNotes.Split('\n')) sb.AppendLine("    " + l.TrimEnd('\r'));
            }
            foreach (var p in s.Players.OrderBy(x => x.Number))
            {
                string tags = Traits.Describe(p);
                if (string.IsNullOrEmpty(p.Notes) && tags.Length == 0) continue;
                sb.AppendLine($"  {p.Number}. {p.Name}{(tags.Length > 0 ? " [" + tags + "]" : "")}:");
                if (!string.IsNullOrEmpty(p.Notes))
                    foreach (var l in p.Notes.Split('\n')) sb.AppendLine("    " + l.TrimEnd('\r'));
            }

            Directory.CreateDirectory(ExportFeature.Folder);
            string baseName = $"{startLocal:yyyy-MM-dd_HH-mm}_{Sanitize(s.Map)}";
            string path = Path.Combine(ExportFeature.Folder, baseName + ".txt");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(ExportFeature.Folder, $"{baseName}_{i}.txt");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        private static string NumberedFrom(ChatLineData line)
        {
            var p = Game.S.Players.FirstOrDefault(x => x.Slot == line.Slot);
            return p != null ? $"{p.Number}. {p.Name}: " : Strip(line.From);
        }

        private static string Names(List<Guy> guys)
        {
            if (guys == null || guys.Count == 0) return "-";
            return string.Join(", ", guys.Select(Game.PlainLabel).ToArray());
        }

        public static string Strip(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Regex.Replace(s, "<sprite name=\"?([^\">]+)\"?>", ":$1:");
            s = Regex.Replace(s, "</?[a-zA-Z#][^<>]*>", "");
            return s;
        }

        private static string Sanitize(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}
