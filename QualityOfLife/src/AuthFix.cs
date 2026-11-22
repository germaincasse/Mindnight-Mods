using System.Collections;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets;
using Mindnight.Packets.Clientbound;
using Steamworks;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Blocage classique sur "Authorizing..." : le jeu demande un ticket Steam et l'envoie aussitot au serveur,
    /// sans attendre que Steam l'ait valide (callback GetAuthSessionTicketResponse_t). Le serveur le refuse
    /// (AuthFailed), le jeu reessaie 2 fois a 1,5 s d'intervalle avec un nouveau ticket, puis abandonne derriere
    /// l'ecran de demarrage. Correctif : retenir le paquet d'authentification jusqu'a la validation Steam,
    /// et autoriser plus de tentatives. Le contenu du paquet (ticket, version du client) n'est pas modifie.
    /// </summary>
    internal static class AuthFix
    {
        public const int MaxAttempts = 6;

        private static Callback<GetAuthSessionTicketResponse_t> callback;
        private static int responses;
        private static EResult lastResult;
        private static bool bypass;
        public static int Fails;

        private static void EnsureCallback()
        {
            if (callback != null) return;
            callback = Callback<GetAuthSessionTicketResponse_t>.Create(r =>
            {
                responses++;
                lastResult = r.m_eResult;
            });
        }

        /// <summary>Appele depuis NetworkManager.Send : vrai si le paquet est retenu (envoye plus tard).</summary>
        public static bool Intercept(IPacket msg)
        {
            if (bypass || !(msg is AuthorizationRequestPacket) || !Settings.AuthFix.Value) return false;
            if (Plugin.Instance == null) return false;
            try
            {
                EnsureCallback();
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("Auth fix: Steam callback unavailable (" + e.Message + "), sending as usual.");
                return false;
            }
            Plugin.Instance.StartCoroutine(SendWhenTicketReady(msg, responses));
            return true;
        }

        private static bool warnedOffline;

        private static IEnumerator SendWhenTicketReady(IPacket msg, int baseline)
        {
            // Cas frequent : le client Steam est deconnecte de ses serveurs (ex. "Session Replaced" quand le compte
            // s'est connecte sur un autre appareil). Il lance les jeux mais ne peut plus valider aucun ticket.
            bool loggedOn = true;
            try { loggedOn = SteamUser.BLoggedOn(); } catch { }
            if (!loggedOn && !warnedOffline)
            {
                warnedOffline = true;
                Plugin.Log.LogWarning("Steam client is not logged on to Steam servers: login tickets cannot be validated.");
                Toast.Show("Steam is offline on this PC (account used elsewhere?). Reconnect Steam, then restart the game.", 30f);
            }

            float waited = 0f;
            while (responses <= baseline && waited < 6f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            // Petite marge : le backend Steam peut mettre un instant a propager le ticket.
            yield return new WaitForSecondsRealtime(0.75f);
            bool ok = responses > baseline;
            Plugin.Log.LogInfo(ok
                ? $"Auth fix: Steam validated the ticket after {waited:0.0}s ({lastResult}), sending authorization."
                : "Auth fix: no Steam ticket confirmation after 6s, sending authorization anyway.");
            if (NetworkManager.Instance == null || NetworkManager.Instance.CurrentState != NetworkState.Connected) yield break;
            bypass = true;
            try
            {
                NetworkManager.Instance.Send(msg);
            }
            finally
            {
                bypass = false;
            }
        }
    }

    [HarmonyPatch(typeof(ConnectingScreen), "OnAuthFailed")]
    internal static class Patch_AuthFailed
    {
        private static void Prefix(ConnectingScreen __instance)
        {
            AuthFix.Fails++;
            Plugin.Log.LogWarning($"Server refused the login (attempt {AuthFix.Fails}).");
            // Le jeu abandonne a 3 echecs : on remet son compteur a zero tant qu'on n'a pas atteint notre limite.
            if (Settings.AuthFix.Value && AuthFix.Fails < AuthFix.MaxAttempts)
                Traverse.Create(__instance).Field("retries").SetValue(0);
        }
    }

    [HarmonyPatch(typeof(ConnectingScreen), "OnAuthResponse")]
    internal static class Patch_AuthResponse
    {
        private static void Postfix()
        {
            Plugin.Log.LogInfo($"Logged in (after {AuthFix.Fails} refused attempt(s)).");
            AuthFix.Fails = 0;
        }
    }
}
