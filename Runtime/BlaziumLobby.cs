namespace Blazium.Games
{
    public static class BlaziumLobby
    {
        // On the web this asks the play origin for a lobby token. It does not open a lobby socket.
        public static string CreateLobby(string lobbyType)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RequestToken("lobby");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RequestToken("lobby");
            }
            return BlaziumNative.CreateLobby(lobbyType);
#endif
        }

        public static string JoinLobby(string lobbyId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RequestToken("lobby");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RequestToken("lobby");
            }
            return BlaziumNative.JoinLobby(lobbyId);
#endif
        }

        // On the web, list and subscribe read the same lobby.config payload.
        public static string LobbyStatus(string lobbyId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.LobbyConfig(lobbyId);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.LobbyConfig(lobbyId);
            }
            return BlaziumNative.LobbyStatus(lobbyId);
#endif
        }

        public static string FetchIce(string sessionId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.IceServers(sessionId);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.IceServers(sessionId);
            }
            return BlaziumNative.FetchIce(sessionId);
#endif
        }

        public static string LobbySeat()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("lobby.config", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("lobby.config", "{}");
            }
            return BlaziumNative.LobbySeat();
#endif
        }

        public static string LeaveLobby()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.ForgetLobby();
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.ForgetLobby();
            }
            return BlaziumNative.LeaveLobby();
#endif
        }
    }
}
