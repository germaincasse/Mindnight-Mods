using System;
using System.Collections.Generic;
using Mindnight;

namespace QualityOfLife
{
    /// <summary>Point d'entree commun des fonctionnalites (attache en debut de partie, rafraichit quand une option change).</summary>
    internal static class Features
    {
        private static readonly HashSet<string> reported = new HashSet<string>();

        public static void OnGameInit(PlayManager pm)
        {
            Safe("tournament", () => Tournament.OnGameInit(pm));
            Safe("players", () => PlayersFeature.Attach(pm));
            Safe("hammer", () => Hammer.Attach(pm));
            Safe("flags", () => CountryFlags.AttachGame(pm));
            Safe("chat", () => ChatFeature.Attach(pm));
            Safe("chat resize", () => ChatResize.Attach(pm));
            Safe("vote history", () => VoteHistoryView.Attach(pm));
            Safe("nodes", NodePips.Refresh);
            Safe("timer", () => GameTimer.Attach(pm));
            Safe("time limit", () => TimeLimit.Attach(pm));
            Safe("game mode", () => GameModeBadge.Attach(pm));
            Safe("pause menu button", () => MenuButtons.InjectPauseMenu(pm)); // utile si MOD PAUSE MENU est desactive
        }

        public static void OnGameEnd()
        {
            Safe("export", ExportFeature.OnGameEnd);
            Safe("hammer end", Hammer.OnGameEnd);
            Safe("node pips end", NodePips.Refresh); // noms complets et chefs d'equipe
        }

        public static void OnGameExit()
        {
            Safe("exit", () =>
            {
                NotesPopup.Close();
                ChatFeature.Detach();
                ChatResize.Detach();
                VoteHistoryView.Detach();
                GameTimer.Detach();
                TimeLimit.Detach();
                GameModeBadge.Detach();
                ExportFeature.Detach();
                PlayersFeature.Detach();
                Hammer.Detach();
                CountryFlags.Detach();
                Tournament.OnGameExit();
            });
        }

        public static void RefreshAll()
        {
            Safe("refresh players", PlayersFeature.Refresh);
            Safe("refresh hammer", Hammer.Refresh);
            Safe("refresh flags", CountryFlags.Refresh);
            Safe("refresh chat", ChatFeature.Refresh);
            Safe("refresh chat size", ChatResize.Refresh);
            Safe("refresh vote history", VoteHistoryView.Refresh);
            Safe("refresh nodes", NodePips.Refresh);
            Safe("refresh export", ExportFeature.Refresh);
            Safe("refresh popup", NotesPopup.Refresh);
            Safe("refresh panel", SettingsPanel.RefreshChecks);
            Safe("refresh favorites", FavoriteSkins.RefreshStars);
        }

        public static void Tick()
        {
            Safe("timer tick", GameTimer.Tick, once: true);
            Safe("random favorite tick", FavoriteSkins.Tick, once: true);
            Safe("mod versions", ModVersions.Tick, once: true);
            Safe("time limit tick", TimeLimit.Tick, once: true);
            Safe("game mode tick", GameModeBadge.Tick, once: true);
            Safe("vote history tick", VoteHistoryView.Tick, once: true);
            Safe("esc", InputGuard.HandleEscape, once: true);
            Safe("mini-game", MiniGame.Tick, once: true);
            Safe("sound fix", SoundFix.Tick, once: true);
            Safe("perf stats", PerfStats.Tick, once: true);
            Safe("pause menu", PauseMenu.Tick, once: true);
            Safe("popup tick", NotesPopup.Tick, once: true);
            Safe("hammer tick", Hammer.Tick, once: true);
            Safe("sandbox", Sandbox.Tick, once: true);
            Safe("badge", ModBadge.Tick, once: true);
            Safe("flags tick", CountryFlags.Tick, once: true);
        }

        public static void Safe(string what, Action a, bool once = false)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                if (once && !reported.Add(what)) return;
                Plugin.Log.LogError($"[{what}] {e}");
            }
        }
    }
}
