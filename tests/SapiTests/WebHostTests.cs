using System.Collections.Generic;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    internal sealed class FakeWebHost : IBlaziumWebHost
    {
        public bool Present = true;
        public string Origin = "https://game.play.blazium.online";
        public bool Discord;
        public string AppId = string.Empty;
        public readonly List<string> Calls = new List<string>();
        public readonly List<string> CallParams = new List<string>();
        public readonly List<string> TokenUrls = new List<string>();
        public readonly List<string> TokenAudiences = new List<string>();

        public bool HasHost()
        {
            return Present;
        }

        public string Call(string method, string paramsJson)
        {
            Calls.Add(method ?? string.Empty);
            CallParams.Add(paramsJson ?? string.Empty);
            if (method == "auth.getState")
            {
                return "{\"ok\":true,\"data\":{\"signed_in\":true,\"guest\":false,\"user_id\":\"u-1\",\"display_name\":\"Ada\",\"username\":\"ada\",\"game_uid\":\"game-1\"}}";
            }
            if (method == "sapi.call")
            {
                return "{\"ok\":true,\"data\":{\"score\":10}}";
            }
            return "{\"ok\":true,\"data\":{}}";
        }

        public string PostToken(string url, string audience)
        {
            TokenUrls.Add(url ?? string.Empty);
            TokenAudiences.Add(audience ?? string.Empty);
            return "{\"ok\":true,\"token\":\"scoped-" + audience + "\",\"audience\":\"" + audience + "\",\"expires_in\":600,\"game_uid\":\"game-1\"}";
        }

        public string PageOrigin()
        {
            return Origin;
        }

        public bool IsDiscordEmbed()
        {
            return Discord;
        }

        public string DiscordApplicationId()
        {
            return AppId;
        }
    }

    internal static class WebHostTests
    {
        public static void Run()
        {
            FakeWebHost host = new FakeWebHost();
            BlaziumWebHost.Install(host);
            try
            {
                Calls(host);
                Tokens(host);
                Guest(host);
                Refused(host);
                Events(host);
            }
            finally
            {
                BlaziumWebHost.Reset();
            }
        }

        private static void Calls(FakeWebHost host)
        {
            BlaziumApi.StartLogin();
            Saw(host, "auth.promptSignIn", "start login");

            Program.Check(BlaziumUser.IsLoggedOn() && BlaziumUser.UserUid() == "u-1", "signed in user");
            Program.Check(BlaziumUser.DisplayName() == "Ada" && BlaziumUser.Username() == "ada" && BlaziumUser.GameUid() == "game-1", "user fields");
            Saw(host, "auth.getState", "user fields read auth.getState");

            BlaziumUser.SetPresence("playing");
            Program.Check(host.CallParams.Count > 0 && host.CallParams[host.CallParams.Count - 1].Contains("playing"), "presence status");
            Saw(host, "social.setPresence", "presence");

            string error;
            BlaziumInitResult ready = BlaziumApi.Init(out error);
            Program.Check(ready == BlaziumInitResult.OK && error.Length == 0, "init ready");
            Saw(host, "lifecycle.ready", "init");
            BlaziumApi.Shutdown();
            Saw(host, "lifecycle.gameplayStop", "shutdown");

            BlaziumWebHost.ListLobbies();
            Saw(host, "lobby.config", "list lobbies");
            BlaziumWebHost.SubscribeLobbies();
            Saw(host, "lobby.config", "subscribe lobbies");
            BlaziumLobby.LobbyStatus("room-1");
            Program.Check(host.CallParams.Count > 0 && host.CallParams[host.CallParams.Count - 1].Contains("room-1"), "lobby status id");
            Saw(host, "lobby.config", "lobby status");

            BlaziumLobby.FetchIce("sess-1");
            Program.Check(host.CallParams.Count > 0 && host.CallParams[host.CallParams.Count - 1].Contains("sess-1"), "ice session");
            Saw(host, "lobby.iceServers", "ice");

            BlaziumLobby.LeaveLobby();
            Saw(host, "lobby.forget", "leave");

            BlaziumWebHost.GameplayStart("play");
            Saw(host, "lifecycle.gameplayStart", "gameplay start");
            BlaziumWebHost.ServerNow();
            Saw(host, "time.now", "server now");

            FakeTransport transport = new FakeTransport();
            FakeTokens tokens = new FakeTokens();
            BlaziumSapi sapi = new BlaziumSapi(transport, tokens);
            sapi.GameUid = PlayerSessionTests.Game;
            BlaziumSapiResult result = new BlaziumSapiResult();
            Program.Run(sapi.Call("score_submit", "POST", "{\"score\":10}", result));
            Program.Check(result.Success && result.Status == 200, "sapi result");
            Program.Check(tokens.Asked == 0 && transport.Sent.Count == 0, "sapi.call does not mint or post itself");
            Program.Check(host.CallParams.Count > 0 && host.CallParams[host.CallParams.Count - 1].Contains("score_submit"), "sapi logic");
            Saw(host, "sapi.call", "sapi invoke");
        }

        private static void Tokens(FakeWebHost host)
        {
            BlaziumWebHost.ForgetTokens();
            host.TokenUrls.Clear();
            host.TokenAudiences.Clear();
            BlaziumTokenReply created = BlaziumTokenReply.Parse(BlaziumLobby.CreateLobby("public"));
            Program.Check(created.Ok && created.Audience == "lobby" && created.Token == "scoped-lobby", "create lobby token");
            Program.Check(host.TokenAudiences.Count == 1 && host.TokenAudiences[0] == "lobby", "create posts lobby");
            Program.Check(host.TokenUrls.Count == 1 && host.TokenUrls[0] == "https://game.play.blazium.online/blazium/token", "token stays on the play origin");
            Program.Check(!host.Calls.Contains("lobby.token"), "create does not call lobby.token");

            BlaziumLobby.JoinLobby("room-9");
            Program.Check(host.TokenAudiences.Count == 1, "join reuses the cached lobby token");
            BlaziumWebHost.ForgetTokens();
            BlaziumLobby.JoinLobby("room-9");
            Program.Check(host.TokenAudiences.Count == 2 && host.TokenAudiences[1] == "lobby", "join posts lobby");

            BlaziumWebHost.ForgetTokens();
            int posts = host.TokenUrls.Count;
            BlaziumApi.RequestToken("sapi");
            BlaziumApi.RequestToken("sapi");
            Program.Check(host.TokenAudiences[host.TokenAudiences.Count - 1] == "sapi" && host.TokenUrls.Count == posts + 1, "sapi token is cached");

            posts = host.TokenUrls.Count;
            Program.Check(BlaziumApi.RequestToken("admin").Contains("bad_audience"), "admin audience");
            Program.Check(BlaziumApi.RequestToken("server").Contains("bad_audience"), "server audience");
            Program.Check(host.TokenUrls.Count == posts, "bad audience does not post");

            host.Origin = "http://127.0.0.1:8000";
            host.Discord = false;
            host.AppId = string.Empty;
            BlaziumWebHost.ForgetTokens();
            posts = host.TokenUrls.Count;
            Program.Check(BlaziumApi.RequestToken("sapi").Contains("NO_HOST"), "http origin");
            Program.Check(host.TokenUrls.Count == posts, "http origin does not post");

            host.Discord = true;
            host.AppId = "12345678901234567";
            BlaziumWebHost.ForgetTokens();
            BlaziumApi.RequestToken("lobby");
            Program.Check(host.TokenUrls[host.TokenUrls.Count - 1] == "https://12345678901234567.discordsays.com/.proxy/blazium/token", "discord proxy");

            host.Origin = "https://99999999999999999.discordsays.com";
            host.AppId = "12345678901234567";
            BlaziumWebHost.ForgetTokens();
            posts = host.TokenUrls.Count;
            Program.Check(BlaziumApi.RequestToken("sapi").Contains("NO_HOST"), "discord id must match the page");
            Program.Check(host.TokenUrls.Count == posts, "mismatched discord id does not post");

            host.Origin = "https://game.play.blazium.online";
            host.Discord = false;
            host.AppId = string.Empty;
            host.Present = false;
            BlaziumWebHost.ForgetTokens();
            Program.Check(BlaziumApi.RequestToken("sapi").Contains("NO_HOST"), "missing host token");
            Program.Check(BlaziumApi.StartLogin().Contains("NO_HOST"), "missing host login");
            string error;
            Program.Check(BlaziumApi.Init(out error) == BlaziumInitResult.NoHost, "missing host init");
            host.Present = true;
        }

        private static void Guest(FakeWebHost host)
        {
            host.Calls.Clear();
            BlaziumWebHost.ForgetTokens();
            FakeTransport transport = new FakeTransport();
            BlaziumPlayerSession session = new BlaziumPlayerSession(transport, PlayerSessionTests.Game);
            BlaziumTokenReply reply = new BlaziumTokenReply();
            Program.Run(session.Get("sapi", reply));
            Program.Check(reply.Ok && reply.Token == "scoped-sapi" && !session.LoggedOn, "guest token without a desktop session");
            Program.Check(transport.Sent.Count == 0, "guest get does not call the api");
            Program.Run(session.Get("server", reply));
            Program.Check(!reply.Ok && reply.Code == "bad_audience", "guest server audience");
            Program.Run(session.Get("admin", reply));
            Program.Check(!reply.Ok && reply.Code == "bad_audience", "guest admin audience");

            host.Calls.Clear();
            Program.Run(session.SignIn());
            Program.Check(host.Calls.Contains("auth.promptSignIn"), "session sign-in");
            Program.Check(session.LoggedOn && session.Export().Length == 0, "host sign-in keeps no desktop session");
            Program.Check(transport.Sent.Count == 0, "sign-in stays off the login service");

            BlaziumPlayerSession restored = new BlaziumPlayerSession(transport, PlayerSessionTests.Game);
            host.Calls.Clear();
            Program.Run(restored.Restore());
            Program.Check(host.Calls.Count == 1 && host.Calls[0] == "auth.getState", "restore reads auth.getState");
            Program.Check(restored.LoggedOn && restored.UserUid == "u-1" && restored.Export().Length == 0, "restore has no desktop session");
            Program.Run(restored.Restore("saved-token"));
            Program.Check(host.Calls[host.Calls.Count - 1] == "auth.getState", "restore(saved) reads auth.getState");

            Program.Run(session.Logout());
            Program.Check(!session.LoggedOn && host.Calls.Contains("auth.logout"), "logout ends the play session");
            BlaziumChatAccess chat = new BlaziumChatAccess();
            Program.Run(session.GetChatAccess(chat));
            Program.Check(chat.Ok && host.Calls.Contains("chat.token"), "chat token uses the host");
        }

        private static void Refused(FakeWebHost host)
        {
            int calls = host.Calls.Count;
            Program.Check(BlaziumUser.SignInWithSteamTicket("ticket").Contains("NOT_SUPPORTED"), "steam");
            Program.Check(BlaziumUser.SocketItem("p", "c", 0, "r").Contains("NOT_SUPPORTED"), "socket item");
            Program.Check(BlaziumApi.ExportSession().Contains("NOT_SUPPORTED"), "export session");
            Program.Check(BlaziumApi.VerifyPlayer("key", "token").Contains("NOT_SUPPORTED"), "verify player");
            Program.Check(host.Calls.Count == calls, "refused calls do not reach the host");
            Program.Check(BlaziumUser.UnlockAchievement("win").Contains("\"ok\":true"), "achievement");
            Program.Check(host.Calls[host.Calls.Count - 1] == "player.achievement", "achievement method");
            Program.Check(BlaziumUser.ReportBug("m", "1", "web", "wasm", "").Contains("\"ok\":true"), "bug");
            Program.Check(host.Calls[host.Calls.Count - 1] == "bugs.report", "bug method");
            Program.Check(BlaziumUser.Ownership().Contains("\"ok\":true"), "ownership");
            Program.Check(BlaziumUser.Progress().Contains("\"ok\":true"), "progress");
            Program.Check(BlaziumUser.PatchNotices().Contains("\"ok\":true"), "patch notices");
            Program.Check(BlaziumUser.TransferItem("[]", 1, 1, "in", "r").Contains("\"ok\":true"), "items");
            Program.Check(BlaziumApi.Logout().Contains("\"ok\":true"), "api logout");
            Program.Check(host.Calls[host.Calls.Count - 1] == "auth.logout", "api logout method");
            Program.Check(BlaziumLobby.LobbySeat().Contains("\"ok\":true"), "lobby seat");
            Program.Check(host.Calls[host.Calls.Count - 1] == "lobby.config", "lobby seat reads config");

            string error;
            BlaziumInitResult server = BlaziumGameServer.Init(7777, "1.0", out error);
            Program.Check(server == BlaziumInitResult.FailedGeneric && error.Contains("NOT_SUPPORTED"), "dedicated server");
            BlaziumGameServer.LogOff();
            BlaziumGameServer.RunCallbacks();
            BlaziumGameServer.Shutdown();

            FakeTransport transport = new FakeTransport();
            BlaziumPlayerProof proof = new BlaziumPlayerProof();
            Program.Run(BlaziumPlayerVerifier.Verify(transport, "key", "token", proof));
            Program.Check(proof.Code == "NOT_SUPPORTED" && transport.Sent.Count == 0, "verifier");
        }

        private static void Events(FakeWebHost host)
        {
            string seen = string.Empty;
            BlaziumWebHost.HostEvent += delegate (string name, string json) { seen = name + json; };
            BlaziumWebHost.PushEvent("auth.changed", "{\"signed_in\":true}");
            BlaziumApi.RunCallbacks();
            Program.Check(seen == "auth.changed{\"signed_in\":true}", "tick drains host events");
            host.Calls.Clear();
        }

        private static void Saw(FakeWebHost host, string method, string what)
        {
            string got = host.Calls.Count > 0 ? host.Calls[host.Calls.Count - 1] : string.Empty;
            Program.Check(got == method, what + " called " + got);
            host.Calls.Clear();
            host.CallParams.Clear();
        }
    }
}
