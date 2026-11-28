using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Clientbound;
using Mindnight.UI.Chat;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GameToggleButton = Mindnight.UI.Controls.ToggleButton;
using GameToggleGroup = Mindnight.UI.Controls.ToggleGroup;

namespace QualityOfLife
{
    /// <summary>Marque une ligne du chat en jeu avec ses metadonnees (emetteur, heure, texte d'origine).</summary>
    public class QolChatLine : MonoBehaviour
    {
        public ChatLineData Data;
        public string Original;
        public float BaseSize;
    }

    /// <summary>Horodatage, filtre par joueur et onglet NOTES du chat en jeu.</summary>
    internal static class ChatFeature
    {
        public const int AllSlots = -2;

        /// <summary>Fond d'un bouton choisi du filtre.</summary>
        public static readonly Color FilterOn = Theme.Hex("#6A6A6A");

        public static int PendingSlot = -1;

        // joueurs dont on lit les messages (aucun : tout le chat)
        private static readonly HashSet<int> filter = new HashSet<int>();

        private static readonly AccessTools.FieldRef<ChatLog, RectTransform> ContentRef = AccessTools.FieldRefAccess<ChatLog, RectTransform>("ChatContent");
        private static readonly AccessTools.FieldRef<ChatLog, ScrollRect> ScrollRef = AccessTools.FieldRefAccess<ChatLog, ScrollRect>("ScrollRect");

        private static ChatLog log;
        private static RectTransform content;
        private static ScrollRect scroll;

        // relecture de l'historique envoye par le serveur a la reconnexion
        private static Queue<int> replayQueue;
        private static List<ChatLineData> replayOld;
        private static int replayCursor;

        // filtre
        private static RectTransform filterRow;
        private static readonly Dictionary<int, Image> filterBgs = new Dictionary<int, Image>();
        private static float scrollTopOriginal;
        private static bool scrollShifted;
        private const float FilterRowHeight = 26f;

        // onglet notes
        private static GameToggleGroup group;
        private static GameToggleButton notesTab;
        private static QolInputField notesInput;
        private static GameObject notesPanel;
        private static CanvasGroup notesPanelGroup;
        private static bool loadingNotes;

        public static void Attach(PlayManager pm)
        {
            log = pm.ui.ChatControl.chatLog;
            content = ContentRef(log);
            scroll = ScrollRef(log);
            filter.Clear();
            scrollShifted = false;
            MakeLinesFollowWidth();
            BuildFilterRow();
            BuildNotesTab(pm);
            Refresh();
        }

        public static void Detach()
        {
            log = null;
            content = null;
            scroll = null;
            filterRow = null;
            filterBgs.Clear();
            group = null;
            notesTab = null;
            notesInput = null;
            replayQueue = null;
            replayOld = null;
            filter.Clear();
        }

        // ------------------------------------------------------------------ capture des messages

        public static void BeginReplay(MatchUpdatePacket packet)
        {
            if (!Game.Active || packet?.Chat == null) return;
            replayQueue = new Queue<int>(packet.Chat.Select(m => m.ChatMessageType == ChatMessageType.PlayerMessage ? m.PlayerSlot : -1));
            replayOld = Game.S.Chat;
            replayCursor = 0;
            Game.S.Chat = new List<ChatLineData>();
        }

        public static void EndReplay()
        {
            // Si le serveur n'a renvoye aucun message, on garde l'historique local.
            if (replayOld != null && Game.S != null && Game.S.Chat.Count == 0 && replayOld.Count > 0)
                Game.S.Chat = replayOld;
            replayQueue = null;
            replayOld = null;
        }

        public static void OnPrint(ChatLog chatLog, string from, string message, RectTransform rt)
        {
            if (!Game.Active || rt == null || chatLog != log || chatLog.Channel != ChatChannel.Ingame) return;

            int slot = PendingSlot;
            if (replayQueue != null) slot = replayQueue.Count > 0 ? replayQueue.Dequeue() : -1;

            var data = new ChatLineData { Slot = slot, From = from ?? "", Message = message ?? "" };
            if (replayQueue != null)
            {
                var old = FindOld(data);
                if (old != null)
                {
                    data.UtcTicks = old.UtcTicks;
                    data.TimeKnown = old.TimeKnown;
                }
            }
            else
            {
                data.UtcTicks = DateTime.UtcNow.Ticks;
                data.TimeKnown = true;
            }
            Game.S.Chat.Add(data);
            Store.MarkDirty();

            FitLineWidth(rt);
            var tmp = rt.GetComponent<TextMeshProUGUI>();
            var line = rt.gameObject.AddComponent<QolChatLine>();
            line.Data = data;
            line.Original = tmp != null ? tmp.text : data.From + data.Message;
            line.BaseSize = tmp != null ? tmp.fontSize : 0f;
            ApplyStamp(line);
            ApplySize(line);
            rt.gameObject.SetActive(IsVisible(line));
        }

        // ------------------------------------------------------------------ largeur des lignes

        private static bool loggedLineLayout;

        /// <summary>
        /// Le jeu donne aux lignes du chat une largeur fixe (celle du chat d'origine). On laisse la liste
        /// imposer sa largeur a chaque ligne, pour qu'elles suivent le chat quand on l'agrandit.
        /// </summary>
        private static void MakeLinesFollowWidth()
        {
            if (content == null) return;
            var vlg = content.GetComponent<VerticalLayoutGroup>();
            if (vlg == null) return;
            vlg.childControlWidth = true;
            vlg.childForceExpandWidth = true;
            // La liste doit garder la largeur du chat (et non s'elargir a la ligne la plus longue).
            var listFitter = content.GetComponent<ContentSizeFitter>();
            if (listFitter != null) listFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            // Le jeu laisse une largeur figee sur la liste : on la recolle aux bords de la zone visible.
            content.anchorMin = new Vector2(0f, content.anchorMin.y);
            content.anchorMax = new Vector2(1f, content.anchorMax.y);
            content.sizeDelta = new Vector2(0f, content.sizeDelta.y);
            content.anchoredPosition = new Vector2(0f, content.anchoredPosition.y);
            Plugin.Log.LogInfo($"Chat list: padding {vlg.padding.left}/{vlg.padding.right}, width {content.rect.width:0}");
            foreach (Transform ch in content) FitLineWidth(ch as RectTransform);
        }

        private static void FitLineWidth(RectTransform rt)
        {
            if (rt == null) return;
            if (!loggedLineLayout)
            {
                loggedLineLayout = true;
                var names = new List<string>();
                foreach (var c in rt.GetComponents<Component>()) names.Add(c.GetType().Name);
                Plugin.Log.LogInfo($"Chat line layout: [{string.Join(", ", names.ToArray())}] width {rt.rect.width:0}");
            }
            var fitter = rt.GetComponent<ContentSizeFitter>();
            if (fitter != null && fitter.horizontalFit != ContentSizeFitter.FitMode.Unconstrained)
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            var le = rt.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.preferredWidth = -1f;
                le.minWidth = -1f;
            }
        }

        private static ChatLineData FindOld(ChatLineData d)
        {
            if (replayOld == null) return null;
            for (int i = replayCursor; i < replayOld.Count; i++)
            {
                var o = replayOld[i];
                if (o.Slot == d.Slot && o.From == d.From && o.Message == d.Message)
                {
                    replayCursor = i + 1;
                    return o;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------ horodatage

        private static void ApplyStamp(QolChatLine line)
        {
            var tmp = line.GetComponent<TextMeshProUGUI>();
            if (tmp == null) return;
            tmp.text = Settings.ChatTimestamps.Value ? Stamp(line.Data) + line.Original : line.Original;
        }

        private static string Stamp(ChatLineData d)
        {
            bool sec = Settings.TimestampSeconds.Value;
            string t = d.TimeKnown
                ? new DateTime(d.UtcTicks, DateTimeKind.Utc).ToLocalTime().ToString(sec ? "HH:mm:ss" : "HH:mm")
                : (sec ? "--:--:--" : "--:--");
            return "<color=#7A7A7A>[" + t + "]</color> ";
        }

        private static void ApplySize(QolChatLine line)
        {
            if (line.BaseSize <= 0f) return;
            var tmp = line.GetComponent<TextMeshProUGUI>();
            if (tmp == null) return;
            float size = line.BaseSize * Settings.ChatTextSize.Value / 100f;
            if (!Mathf.Approximately(tmp.fontSize, size)) tmp.fontSize = size;
        }

        // ------------------------------------------------------------------ filtre

        private static bool IsVisible(QolChatLine l) =>
            !Settings.ChatFilter.Value || filter.Count == 0 || (l.Data != null && filter.Contains(l.Data.Slot));

        /// <summary>Ne lit-on que les messages de ce joueur ?</summary>
        public static bool IsOnly(int slot) => filter.Count == 1 && filter.Contains(slot);

        /// <summary>Fiche d'un joueur : ses messages seulement, ou tout le chat s'il etait deja seul.</summary>
        public static void SetFilter(int slot)
        {
            bool all = IsOnly(slot);
            filter.Clear();
            if (!all) filter.Add(slot);
            OnFilterChanged();
        }

        /// <summary>
        /// Boutons au-dessus du chat : ALL montre tout, un numero ajoute ou retire ce joueur (depuis ALL, lui seul ; le
        /// dernier retire ramene tout le chat). On peut ainsi lire une discussion a deux ou trois.
        /// </summary>
        private static void OnFilterClick(int slot)
        {
            if (slot == AllSlots) filter.Clear();
            else if (!filter.Remove(slot)) filter.Add(slot);
            OnFilterChanged();
        }

        private static void OnFilterChanged()
        {
            ApplyAll();
            UpdateFilterButtons();
            NotesPopup.Refresh();
        }

        private static void BuildFilterRow()
        {
            filterBgs.Clear();
            if (log == null || scroll == null) return;
            var srt = (RectTransform)scroll.transform;
            scrollTopOriginal = srt.offsetMax.y;

            filterRow = UIKit.Rect("QolFilterRow", log.transform);
            filterRow.anchorMin = new Vector2(0, 1);
            filterRow.anchorMax = new Vector2(1, 1);
            filterRow.pivot = new Vector2(0.5f, 1);
            filterRow.offsetMin = new Vector2(8, -6 - FilterRowHeight + 4);
            filterRow.offsetMax = new Vector2(-8, -6);
            var hl = filterRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 3;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = true;

            AddFilterButton(AllSlots, "ALL", Theme.White, 44);
            foreach (var g in Game.GuysByNumber())
            {
                var guy = g;
                AddFilterButton(guy.Slot, Game.Number(guy.Slot).ToString(), Game.ColorOf(guy), 30);
            }
            UpdateFilterButtons();
        }

        private static void AddFilterButton(int slot, string label, Color fg, float width)
        {
            var b = UIKit.FlatButton(filterRow, "Filter_" + label, label, 18, Theme.TabIdle, fg, () => OnFilterClick(slot));
            var le = b.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            filterBgs[slot] = (Image)b.targetGraphic;
        }

        private static void UpdateFilterButtons()
        {
            foreach (var kv in filterBgs)
            {
                if (kv.Value == null) continue;
                bool on = kv.Key == AllSlots ? filter.Count == 0 : filter.Contains(kv.Key);
                kv.Value.color = on ? FilterOn : Theme.TabIdle;
            }
        }

        private static void ApplyAll()
        {
            if (content == null) return;
            foreach (Transform ch in content)
            {
                var l = ch.GetComponent<QolChatLine>();
                if (l == null) continue;
                ApplyStamp(l);
                ApplySize(l);
                bool vis = IsVisible(l);
                if (ch.gameObject.activeSelf != vis) ch.gameObject.SetActive(vis);
            }
            ScrollToBottom();
        }

        public static void ScrollToBottomPublic() => ScrollToBottom();

        private static void ScrollToBottom()
        {
            if (scroll == null) return;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 0f;
        }

        // ------------------------------------------------------------------ onglet NOTES

        private static void BuildNotesTab(PlayManager pm)
        {
            group = pm.ui.ChatControl.GetComponent<GameToggleGroup>();
            if (group == null || group.Buttons == null || group.Buttons.Length == 0
                || group.Contents == null || group.Contents.Length != group.Buttons.Length)
            {
                Plugin.Log.LogWarning("Chat tabs not found, NOTES tab disabled.");
                group = null;
                return;
            }

            var last = group.Buttons[group.Buttons.Length - 1];
            var lastRt = (RectTransform)last.transform;
            var go = UnityEngine.Object.Instantiate(last.gameObject, last.transform.parent, false);
            go.name = "QolNotesButton";
            notesTab = go.GetComponent<GameToggleButton>();
            notesTab.BindActiveObject = null; // le clone pointerait encore sur le panneau VOTE HISTORY
            var rt = (RectTransform)go.transform;
            float chatWidth = ((RectTransform)pm.ui.ChatControl.transform).rect.width;
            float remaining = chatWidth - (lastRt.anchoredPosition.x + lastRt.rect.width * (1f - lastRt.pivot.x));
            rt.sizeDelta = new Vector2(Mathf.Clamp(remaining, 80f, lastRt.rect.width), lastRt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(lastRt.anchoredPosition.x + lastRt.rect.width * (1f - lastRt.pivot.x) + rt.sizeDelta.x * rt.pivot.x, lastRt.anchoredPosition.y);

            var label = go.GetComponentInChildren<Text>();
            if (label != null) label.text = "NOTES";
            var tt = go.GetComponent<TooltipTrigger>();
            if (tt != null) tt.tooltipString = "Your private notes for this game. Only you can see them.";

            var btn = notesTab.Button;
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener(() =>
            {
                // Si l'etat du bouton s'est desynchronise (marque actif alors que le panneau est cache),
                // le groupe ignorerait le clic : on le remet a zero avant de basculer.
                bool shown = notesPanel != null && notesPanel.activeInHierarchy && notesPanelGroup != null && notesPanelGroup.alpha > 0.5f;
                if (!shown) notesTab.Toggled = false;
                group.OnToggleButton(notesTab);
                FocusNotes();
            });
            notesTab.Toggled = false;

            var contentParent = group.Contents[0].transform.parent;
            var panel = UIKit.Rect("QolNotesPanel", contentParent).Stretch();
            var cg = panel.gameObject.AddComponent<CanvasGroup>();
            notesPanel = panel.gameObject;
            notesPanelGroup = cg;
            var bgSprite = Theme.GameSprite("chatbackground");
            var bg = UIKit.Image(panel, "Background", bgSprite, bgSprite != null ? Color.white : Theme.InputBg, true);
            bg.rectTransform.Stretch();
            notesInput = UIKit.Input(panel, "NotesInput", "Global notes for this game...", Settings.NotesFontSize, true);
            notesInput.GetComponent<RectTransform>().Stretch(8, 10, 8, 10);
            loadingNotes = true;
            notesInput.text = Game.S.GlobalNotes ?? "";
            loadingNotes = false;
            notesInput.onValueChanged.AddListener(v =>
            {
                if (loadingNotes || !Game.Active) return;
                Game.S.GlobalNotes = v;
                Store.MarkDirty();
            });
            panel.gameObject.SetActive(false);
            Plugin.Instance.StartCoroutine(PrewarmNotes());

            group.Buttons = group.Buttons.Concat(new[] { notesTab }).ToArray();
            group.Contents = group.Contents.Concat(new[] { cg }).ToArray();
        }

        /// <summary>
        /// Le premier affichage de l'onglet NOTES coute une image d'environ 100 ms (texte et champ de saisie prepares
        /// au premier rendu). On l'affiche une fois, invisible, peu apres le debut de la partie, pour que le vrai
        /// premier clic soit fluide.
        /// </summary>
        private static System.Collections.IEnumerator PrewarmNotes()
        {
            yield return new WaitForSeconds(1.5f);
            if (notesPanel == null || notesPanelGroup == null || notesPanel.activeSelf) yield break;
            float alpha = notesPanelGroup.alpha;
            bool raycasts = notesPanelGroup.blocksRaycasts, interactable = notesPanelGroup.interactable;
            notesPanelGroup.alpha = 0f;
            notesPanelGroup.blocksRaycasts = false;
            notesPanelGroup.interactable = false;
            notesPanel.SetActive(true);
            yield return null;
            yield return null;
            if (notesPanel == null || notesPanelGroup == null) yield break;
            // si le joueur a ouvert l'onglet entre-temps, on ne touche a rien
            if (notesTab != null && notesTab.Toggled) yield break;
            notesPanel.SetActive(false);
            notesPanelGroup.alpha = alpha;
            notesPanelGroup.blocksRaycasts = raycasts;
            notesPanelGroup.interactable = interactable;
        }

        private static void FocusNotes()
        {
            if (notesInput != null) Plugin.Instance.StartCoroutine(FocusNotesWhenReady());
        }

        // L'onglet apparait en fondu : le champ n'accepte le focus qu'une fois le CanvasGroup interactif.
        private static System.Collections.IEnumerator FocusNotesWhenReady()
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
            {
                if (notesInput == null) yield break;
                if (notesInput.isActiveAndEnabled && notesInput.IsInteractable())
                {
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    if (es != null) es.SetSelectedGameObject(notesInput.gameObject);
                    notesInput.ActivateInputField();
                    // L'activation selectionne tout le texte : on replace le curseur a la fin pour ne rien ecraser.
                    yield return null;
                    yield return null;
                    if (notesInput != null && notesInput.isFocused) notesInput.MoveTextEnd(false);
                    yield break;
                }
                yield return null;
            }
        }

        // ------------------------------------------------------------------ application des options

        public static void Refresh()
        {
            UIKit.SetFontSize(notesInput, Settings.NotesFontSize); // taille du texte du chat
            if (log == null) return;

            bool filterOn = Settings.ChatFilter.Value;
            if (!filterOn) filter.Clear();
            if (filterRow != null) filterRow.gameObject.SetActive(filterOn);
            if (scroll != null && filterOn != scrollShifted)
            {
                var srt = (RectTransform)scroll.transform;
                srt.offsetMax = new Vector2(srt.offsetMax.x, filterOn ? scrollTopOriginal - FilterRowHeight : scrollTopOriginal);
                scrollShifted = filterOn;
            }
            UpdateFilterButtons();

            if (notesTab != null)
            {
                bool tabOn = Settings.GlobalNotes.Value;
                if (!tabOn && notesTab.Toggled) group.GoToPage(0);
                notesTab.gameObject.SetActive(tabOn);
            }

            ApplyAll();
        }
    }
}
