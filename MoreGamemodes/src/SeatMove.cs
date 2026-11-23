using System.Collections;
using System.Collections.Generic;
using Mindnight;
using Mindnight.Packets.Serverbound;
using UnityEngine;
using UnityEngine.UI;

namespace MoreGamemodes
{
    /// <summary>
    /// Easter egg : le joueur qui s'appelle Plimpton deplace son siege en jeu (personnage, nom, icones, bulle de chat)
    /// avec Ctrl+Maj+clic gauche, pour tout le monde. Le point clique part dans un message code invisible ; chaque mod
    /// fait glisser le siege de l'envoyeur jusqu'a ce point. Un bouton a sa place d'origine (que lui seul voit) l'y
    /// ramene, pour tout le monde aussi. Rien n'est garde d'une partie a l'autre.
    /// </summary>
    internal static class SeatMove
    {
        public const string Prefix = "[MG] ";
        private const string Owner = "Plimpton";
        private const float Duration = 0.9f;
        private const float MinInterval = 0.5f;

        private enum Kind : byte { Move = 1, Back = 2 }
        private static readonly Codec codec = new Codec(Prefix, "REDACTED", (byte)Kind.Back);

        private sealed class Seat
        {
            public Vector3 Home, BubbleHome;
            public Transform Bubble;
            public Coroutine Tween;
        }

        private static readonly Dictionary<int, Seat> seats = new Dictionary<int, Seat>();
        private static PlayManager seatsFor;
        private static GameObject backButton;
        private static float lastSend = -10f;

        private static bool IsOwner(PlayManager pm) =>
            pm.localGuy != null && string.Equals(pm.localGuy.Username, Owner, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Ctrl+Maj+clic gauche : envoie la position cliquee (dans le repere des sieges, de 0 a 1).</summary>
        public static void Tick()
        {
            if (!Input.GetMouseButtonDown(0)) return;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            var pm = PlayManager.Instance;
            if (!ctrl || !shift || pm == null || pm.PlayerParent == null || !IsOwner(pm)) return;
            if (Time.unscaledTime - lastSend < MinInterval) return;
            var parent = pm.PlayerParent;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, Input.mousePosition, CameraOf(parent), out var local)) return;
            var r = parent.rect;
            int x = Mathf.RoundToInt(Mathf.Clamp01((local.x - r.xMin) / r.width) * 65535f);
            int y = Mathf.RoundToInt(Mathf.Clamp01((local.y - r.yMin) / r.height) * 65535f);
            lastSend = Time.unscaledTime;
            Plugin.Instance.StartCoroutine(ChatOut.Send(codec.Encode((byte)Kind.Move, (byte)(x & 0xFF), (byte)(x >> 8), (byte)(y & 0xFF), (byte)(y >> 8))));
        }

        /// <summary>Test (commande "seat X Y" de QualityOfLife) : comme un Ctrl+Maj+clic a ce point (0 a 1 sur chaque axe).</summary>
        internal static void DebugSend(float nx, float ny)
        {
            int x = Mathf.RoundToInt(Mathf.Clamp01(nx) * 65535f), y = Mathf.RoundToInt(Mathf.Clamp01(ny) * 65535f);
            Plugin.Instance.StartCoroutine(ChatOut.Send(codec.Encode((byte)Kind.Move, (byte)(x & 0xFF), (byte)(x >> 8), (byte)(y & 0xFF), (byte)(y >> 8))));
        }

        private static void SendBack()
        {
            if (Time.unscaledTime - lastSend < MinInterval) return;
            lastSend = Time.unscaledTime;
            Plugin.Instance.StartCoroutine(ChatOut.Send(codec.Encode((byte)Kind.Back, 0, 0)));
        }

        /// <summary>Message code recu (de n'importe quel joueur, soi compris) : son siege glisse.</summary>
        public static void OnChat(ReceiveChatPacket packet)
        {
            if (packet?.Message == null || !codec.Decode(packet.Message, out byte k, out byte d0, out byte d1, out byte d2, out byte d3)) return;
            var pm = PlayManager.Instance;
            if (pm == null || pm.PlayerParent == null || pm.GuyArray == null || packet.Slot < 0 || packet.Slot >= pm.GuyArray.Length) return;
            var guy = pm.GuyArray[packet.Slot];
            if (guy == null) return;
            var seat = SeatOf(pm, guy);
            Vector3 target = seat.Home;
            bool moved = (Kind)k == Kind.Move;
            if (moved)
            {
                var r = pm.PlayerParent.rect;
                var local = new Vector2(r.xMin + (d0 | (d1 << 8)) / 65535f * r.width, r.yMin + (d2 | (d3 << 8)) / 65535f * r.height);
                target = pm.PlayerParent.TransformPoint(local);
                target.z = seat.Home.z;
            }
            if (seat.Tween != null) Plugin.Instance.StopCoroutine(seat.Tween);
            seat.Tween = Plugin.Instance.StartCoroutine(Slide(pm, guy, seat, target));
            if (guy == pm.localGuy) ShowBackButton(pm, seat, moved);
        }

        private static Seat SeatOf(PlayManager pm, Guy guy)
        {
            if (seatsFor != pm)
            {
                seats.Clear();
                if (backButton != null) Object.Destroy(backButton);
                backButton = null;
                seatsFor = pm;
            }
            if (seats.TryGetValue(guy.Slot, out var seat)) return seat;
            seat = new Seat { Home = guy.transform.position };
            var bubbles = pm.ChatBubbles;
            if (bubbles != null && guy.Spawn >= 0 && guy.Spawn < bubbles.Length && bubbles[guy.Spawn] != null)
            {
                seat.Bubble = bubbles[guy.Spawn].transform;
                seat.BubbleHome = seat.Bubble.position;
            }
            seats[guy.Slot] = seat;
            return seat;
        }

        /// <summary>Glissement progressif (acceleration puis freinage) ; la bulle de chat suit le personnage.</summary>
        private static IEnumerator Slide(PlayManager pm, Guy guy, Seat seat, Vector3 target)
        {
            Vector3 from = guy.transform.position;
            float t = 0f;
            while (t < 1f)
            {
                if (PlayManager.Instance != pm || guy == null) yield break;
                t = Mathf.Min(1f, t + Time.deltaTime / Duration);
                Place(guy, seat, Vector3.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t)));
                yield return null;
            }
            seat.Tween = null;
        }

        private static void Place(Guy guy, Seat seat, Vector3 pos)
        {
            guy.transform.position = pos;
            if (seat.Bubble != null) seat.Bubble.position = seat.BubbleHome + (pos - seat.Home);
        }

        /// <summary>Bouton a la place d'origine, visible seulement par le joueur deplace, tant qu'il n'y est pas revenu.</summary>
        private static void ShowBackButton(PlayManager pm, Seat seat, bool show)
        {
            if (backButton == null)
            {
                if (!show) return;
                backButton = new GameObject("MgSeatBack", typeof(RectTransform), typeof(Image), typeof(Button));
                backButton.transform.SetParent(pm.PlayerParent, false);
                var img = backButton.GetComponent<Image>();
                img.color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
                var rt = (RectTransform)backButton.transform;
                rt.sizeDelta = new Vector2(130f, 40f);
                rt.pivot = new Vector2(0.5f, 0f);
                var btn = backButton.GetComponent<Button>();
                var colors = btn.colors;
                colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f, 1f);
                btn.colors = colors;
                btn.onClick.AddListener(SendBack);
                var src = pm.ui != null ? pm.ui.txtHackersInSystem : null;
                var label = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(backButton.transform, false);
                var lrt = label.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = lrt.offsetMax = Vector2.zero;
                if (src != null) label.font = src.font;
                label.fontSize = 26;
                label.alignment = TextAnchor.MiddleCenter;
                label.color = Color.white;
                label.text = "RESET";
                label.raycastTarget = false;
                var tip = backButton.AddComponent<TooltipTrigger>();
                tip.tooltipString = "Back to your seat (for everyone)";
            }
            backButton.transform.position = seat.Home;
            // pas retourne avec le decor : lisible quel que soit le cote
            var s = backButton.transform.parent.lossyScale;
            backButton.transform.localScale = new Vector3(s.x < 0f ? -1f : 1f, 1f, 1f);
            backButton.transform.SetAsLastSibling();
            backButton.SetActive(show);
        }

        private static Camera CameraOf(RectTransform rt)
        {
            var c = rt.GetComponentInParent<Canvas>();
            if (c == null) return null;
            c = c.rootCanvas;
            return c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        }
    }
}
