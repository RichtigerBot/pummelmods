using System;
using ZP.Net;

namespace HostTools
{
    /// <summary>Host announcements in the game chat, visible to everyone (other players need no mod). Texts are in the language of the host.</summary>
    internal static class Chat
    {
        /// <summary>Only show in the own chat (e.g. hints for the host), nothing goes over the network.</summary>
        public static void Local(string text)
        {
            try
            {
                NetSystem.OnChatMessageRecieved(NetSystem.MyPlayer, Announcements.Format(text));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Chat (local): " + e);
            }
        }

        public static void Announce(string text)
        {
            Plugin.Log.LogInfo("Announcement: " + text);
            try
            {
                if (!NetSystem.IsConnected)
                    return;
                string msg = Announcements.Format(text);
                // Like ChatBox when sending yourself: not over the network in local games.
                if (!(NetSystem.IsServer && NetGameServer.IsLocal))
                    NetSystem.SendLobbyChatMessage(msg); // host → RelayLobbyChatMessage to everyone except itself
                NetSystem.OnChatMessageRecieved(NetSystem.MyPlayer, msg); // show locally
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Chat: " + e);
            }
        }
    }
}
