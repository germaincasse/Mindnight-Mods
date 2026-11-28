using System;
using System.Collections.Generic;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Clientbound;
using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Temps de partie limite d'un lobby custom, choisi par l'hote sous le bouton CREATE GAME et annonce aux autres dans le
    /// message code de Tournament. Rien n'arrete la partie : le chrono le montre (GameTimer), un texte previent a 5 minutes,
    /// a 1 minute et a la fin du temps, et le chat dit a la fin de la partie si le temps a ete respecte. Tout est local,
    /// mesure sur l'horloge du PC depuis le debut de la partie.
    /// </summary>
    internal static class TimeLimit
    {
        private static readonly int[] Presets = { 0, 15, 30, 60, 120, 180 };
        private const int DefaultCustom = 90;
        private const string LobbyTip = "Time limit of the games of this lobby, set by the host. Nothing stops the game when the time runs out: the game timer warns everyone who has the mod, and the chat says at the end if the game finished in time.";

        /// <summary>Limite du lobby actuel, en minutes (0 : aucune).</summary>
        public static int LobbyMinutes { get; private set; }

        /// <summary>Passes interdites dans les parties du lobby actuel (option PASSING de l'hote).</summary>
        public static bool LobbyNoPassing { get; private set; }

        // Dans le message code de l'hote, les options tiennent sur 16 bits : minutes sur 12, puis un drapeau par option.
        private const int MinutesMask = 0x0FFF, NoPassingFlag = 0x1000;

        /// <summary>Options du lobby, empaquetees pour le message code.</summary>
        public static int LobbyPacked => LobbyMinutes | (LobbyNoPassing ? NoPassingFlag : 0);

        /// <summary>Options de la partie en cours, empaquetees.</summary>
        public static int ActivePacked => Minutes | (Game.Active && Game.S.NoPassing ? NoPassingFlag : 0);

        public static int MinutesOf(int packed) => packed & MinutesMask;

        /// <summary>Limite de la partie en cours, en minutes (0 : aucune).</summary>
        public static int Minutes => Game.Active ? Game.S.TimeLimit : 0;

        // nextLobbyId : lobby ou le groupe se retrouve apres la partie, donne par le serveur a la fin
        private static string lobbyId, nextLobbyId;
        private static bool host;
        private static bool custom; // l'hote a choisi "Custom" dans la liste

        private static RectTransform row, fields;
        private static Dropdown list;
        private static QolInputField hours, minutes;

        // ------------------------------------------------------------------ lobby

        /// <summary>
        /// Mise a jour du lobby. Un nouveau lobby n'a pas de limite ; celle d'un lobby est gardee d'une partie a l'autre
        /// tant qu'on reste dans le meme groupe (meme lobby, ou celui que le serveur a donne a la fin de la partie).
        /// </summary>
        public static void OnLobbyReset(CustomGameScreen screen, string id, bool isHost)
        {
            if (id != lobbyId)
            {
                if (string.IsNullOrEmpty(nextLobbyId) || id != nextLobbyId) Clear();
                lobbyId = id;
            }
            nextLobbyId = null;
            host = isHost;
            Build(screen);
            Refresh();
        }

        public static void OnLeaveLobby()
        {
            lobbyId = nextLobbyId = null;
            Clear();
        }

        private static void Clear()
        {
            LobbyMinutes = 0;
            LobbyNoPassing = false;
            custom = false;
        }

        /// <summary>L'hote du lobby a annonce ses options.</summary>
        public static void OnAnnounced(int packed)
        {
            LobbyMinutes = packed & MinutesMask;
            LobbyNoPassing = LobbyColumn.PassingEnabled && (packed & NoPassingFlag) != 0;
            custom = false;
            Refresh();
            LobbyColumn.Refresh();
        }

        /// <summary>L'hote change l'option PASSING.</summary>
        public static void SetNoPassing(bool value)
        {
            if (!host || value == LobbyNoPassing || !LobbyColumn.PassingEnabled) return;
            LobbyNoPassing = value;
            Tournament.ScheduleLobbySend();
        }

        public static bool IsHost => host;

        private static void Set(int value)
        {
            if (value == LobbyMinutes) return;
            LobbyMinutes = value;
            Tournament.ScheduleLobbySend();
        }

        /// <summary>"1 h 30 min"</summary>
        public static string Format(int value)
        {
            if (value <= 0) return "No limit";
            int h = value / 60, m = value % 60;
            return h == 0 ? m + " min" : m == 0 ? h + " h" : h + " h " + m + " min";
        }

        /// <summary>Ligne sous CREATE GAME : une liste copiee de celles du lobby, et deux champs pour un temps au choix.</summary>
        private static void Build(CustomGameScreen screen)
        {
            if (row != null) return;
            var model = Traverse.Create(screen).Field("drpNames").GetValue<Dropdown>();
            if (model == null)
            {
                Plugin.Log.LogWarning("Lobby option lists not found, no time limit option.");
                return;
            }
            // le message "To create a custom game you need..." descend pour laisser la place
            var info = Traverse.Create(screen).Field("txtCreateGameInfo").GetValue<Text>();
            if (info != null) info.rectTransform.anchoredPosition = new Vector2(0f, -482f);

            var middle = new Vector2(0.5f, 0.5f);
            row = UIKit.Rect("QolTimeLimit", screen.transform).Place(middle, middle, new Vector2(0f, -426f), new Vector2(380f, 32f));
            Line(row, 8f, TextAnchor.MiddleCenter);
            Word(row, "Time limit", 82f, TextAnchor.MiddleRight);

            var go = UnityEngine.Object.Instantiate(model.gameObject, row, false);
            go.name = "QolTimeLimitList";
            list = go.GetComponent<Dropdown>();
            list.onValueChanged = new Dropdown.DropdownEvent();
            if (list.captionText != null)
            {
                list.captionText.fontSize = 20;
                list.captionText.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            if (list.itemText != null) list.itemText.fontSize = 20;
            // assez haute pour tout montrer sans defiler (lignes de 36) ; le jeu la reduit si elle est trop grande
            if (list.template != null) list.template.sizeDelta = new Vector2(list.template.sizeDelta.x, (Presets.Length + 1) * 36f + 4f);
            list.onValueChanged.AddListener(OnPick);
            Size(go, 126f);
            UIKit.Tooltip(go, LobbyTip);

            fields = UIKit.Rect("Custom", row);
            Line(fields, 5f, TextAnchor.MiddleLeft);
            Size(fields.gameObject, 136f);
            hours = Field("Hours", 23);
            Word(fields, "h", 10f, TextAnchor.MiddleLeft);
            minutes = Field("Minutes", 59);
            Word(fields, "min", 32f, TextAnchor.MiddleLeft);
            fields.gameObject.SetActive(false);
        }

        private static void Line(RectTransform rt, float spacing, TextAnchor align)
        {
            var hl = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = spacing;
            hl.childAlignment = align;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
        }

        private static void Size(GameObject go, float width)
        {
            var le = go.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = width;
            le.minHeight = le.preferredHeight = 32f;
        }

        private static void Word(RectTransform parent, string text, float width, TextAnchor align)
        {
            var t = UIKit.Text(parent, "Text", text, 20, Theme.Hex("#A7A9AC"), align);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Size(t.gameObject, width);
        }

        private static QolInputField Field(string name, int max)
        {
            var f = UIKit.Input(fields, name, "0", 20, false);
            f.SelectAllOnFocus = true;
            f.characterLimit = 2;
            f.onValidateInput = (text, index, c) => c >= '0' && c <= '9' ? c : '\0';
            f.onValueChanged.AddListener(v => OnFields());
            f.onEndEdit.AddListener(v =>
            {
                if (Parse(f, 99) > max) f.SetTextWithoutNotify(max.ToString());
                OnFields();
                Refresh();
            });
            Size(f.gameObject, 38f);
            return f;
        }

        private static int Parse(InputField f, int max) => int.TryParse(f.text, out int v) ? Mathf.Clamp(v, 0, max) : 0;

        private static void OnPick(int index)
        {
            if (!host) return;
            custom = index >= Presets.Length;
            if (!custom) Set(Presets[index]);
            else if (LobbyMinutes == 0) Set(DefaultCustom);
            Refresh();
        }

        private static void OnFields()
        {
            if (host && custom) Set(Parse(hours, 23) * 60 + Parse(minutes, 59));
        }

        private static void Refresh()
        {
            if (row == null || list == null) return;
            var names = new List<string>();
            int index = 0;
            if (host)
            {
                foreach (int p in Presets) names.Add(Format(p));
                names.Add("Custom");
                int preset = Array.IndexOf(Presets, LobbyMinutes);
                if (preset < 0) custom = true; // hote remplace : le nouveau reprend un temps hors liste
                index = custom ? Presets.Length : preset;
            }
            else names.Add(Format(LobbyMinutes)); // les autres joueurs ne voient que le choix de l'hote
            if (!Same(list.options, names))
            {
                list.ClearOptions();
                list.AddOptions(names);
            }
            list.SetValueWithoutNotify(index);
            list.RefreshShownValue();
            list.interactable = host;

            bool edit = host && custom;
            if (fields.gameObject.activeSelf != edit) fields.gameObject.SetActive(edit);
            if (!edit) return;
            if (!hours.isFocused) hours.SetTextWithoutNotify((LobbyMinutes / 60).ToString());
            if (!minutes.isFocused) minutes.SetTextWithoutNotify((LobbyMinutes % 60).ToString("00"));
        }

        private static bool Same(List<Dropdown.OptionData> options, List<string> names)
        {
            if (options.Count != names.Count) return false;
            for (int i = 0; i < names.Count; i++) if (options[i].text != names[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ partie

        private static Text warning;
        private static float warnUntil;
        private static double lastLeft = double.NaN;

        /// <summary>Debut de partie : la limite du lobby (ou celle gardee, en cas de reconnexion).</summary>
        public static void OnGameInit(bool customGame)
        {
            if (Game.S == null || Game.Restored) return;
            SetActive(customGame && !Sandbox.Active ? LobbyPacked : 0);
        }

        /// <summary>Options de la partie en cours (message code de l'hote, qui couvre ceux qui ont rate l'annonce du lobby).</summary>
        public static void SetActive(int packed)
        {
            if (!Game.Active) return;
            int value = packed & MinutesMask;
            bool noPassing = LobbyColumn.PassingEnabled && (packed & NoPassingFlag) != 0; // option PASSING retiree pour l'instant
            if (Game.S.TimeLimit == value && Game.S.NoPassing == noPassing) return;
            Game.S.TimeLimit = value;
            Game.S.NoPassing = noPassing;
            Store.MarkDirty();
            Plugin.Log.LogInfo("Time limit: " + Format(value) + (noPassing ? ", passing disabled." : "."));
        }

        /// <summary>Texte d'avertissement au milieu de l'ecran, au-dessus de l'endroit des propositions et derriere elles.</summary>
        public static void Attach(PlayManager pm)
        {
            warning = null;
            lastLeft = double.NaN;
            var parent = pm?.ui?.topDashboard != null ? pm.ui.topDashboard.transform.parent : null;
            if (parent == null) return;
            warning = UIKit.Text(parent, "QolTimeWarning", "", 28, Theme.Hacker, TextAnchor.MiddleCenter);
            var middle = new Vector2(0.5f, 0.5f);
            warning.rectTransform.Place(middle, middle, new Vector2(0f, 215f), new Vector2(500f, 36f));
            var shadow = warning.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(2f, -2f);
            warning.transform.SetAsFirstSibling();
            warning.gameObject.SetActive(false);
        }

        public static void Detach() => warning = null;

        /// <summary>Secondes restantes (negatif : temps depasse). Faux s'il n'y a pas de limite ou pas encore de debut.</summary>
        public static bool Left(out double left)
        {
            left = 0;
            if (Minutes <= 0 || !GameTimer.Seconds(out double elapsed)) return false;
            left = Minutes * 60.0 - elapsed;
            return true;
        }

        public static void Tick()
        {
            if (warning == null) return;
            if (!Left(out double left) || Game.S.Ended)
            {
                lastLeft = double.NaN;
                if (warning.gameObject.activeSelf) warning.gameObject.SetActive(false);
                return;
            }
            Warn(300, left, "5 minutes remaining!");
            Warn(60, left, "1 minute remaining!");
            Warn(0, left, "No time remaining!");
            lastLeft = left;

            float rest = warnUntil - Time.unscaledTime;
            if (warning.gameObject.activeSelf != rest > 0f) warning.gameObject.SetActive(rest > 0f);
            if (rest > 0f) warning.canvasRenderer.SetAlpha(Mathf.Clamp01(rest));
        }

        /// <summary>Une seule fois, quand le temps restant passe ce seuil (pas apres coup, a une reconnexion).</summary>
        private static void Warn(double seconds, double left, string text)
        {
            if (!(lastLeft > seconds) || left > seconds || left < seconds - 5) return;
            warning.text = text;
            warnUntil = Time.unscaledTime + 6f;
        }

        /// <summary>Fin de la partie : temps joue et limite respectee ou non, dans le chat (message local).</summary>
        public static void OnGameEnd(GameEndPacket packet)
        {
            string next = packet?.AfterGameLobby;
            nextLobbyId = string.IsNullOrEmpty(next) || next == "no-lobby" ? null : next;
            if (Minutes <= 0 || !GameTimer.Seconds(out double seconds)) return;
            int over = (int)Math.Floor(seconds) - Minutes * 60; // a la seconde affichee par le chrono
            var chat = Game.PM != null && Game.PM.ui != null ? Game.PM.ui.ChatControl : null;
            if (chat == null) return;
            string played = GameTimer.Elapsed(out bool approx), limit = GameTimer.Format(TimeSpan.FromMinutes(Minutes));
            string color = over <= 0 ? "#3DD13D" : "#ED1C25";
            string text = $"Game time: <color={color}>{(approx ? "~" : "")}{played}</color> / {limit}. "
                + (over <= 0 ? "Finished within the time limit." : "Time limit exceeded by " + GameTimer.Format(TimeSpan.FromSeconds(over)) + ".");
            chat.SystemMessage(text);
        }
    }

    [HarmonyPatch(typeof(CustomGameScreen), "OnLeaveLobby")]
    internal static class Patch_TimeLimitLeave
    {
        private static void Postfix() => Features.Safe("time limit leave", TimeLimit.OnLeaveLobby);
    }
}
