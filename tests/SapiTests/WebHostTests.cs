using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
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

    // Answers after the call returned, as the page does.
    internal sealed class LateWebHost : IBlaziumWebHost, IBlaziumLateHost
    {
        public readonly List<string> Methods = new List<string>();
        public readonly List<int> Ids = new List<int>();
        public string Known = string.Empty;
        public string Now = string.Empty;

        public bool HasHost() { return true; }
        public string Call(string method, string paramsJson) { throw new InvalidOperationException("a late host has no direct answer"); }
        public string PostToken(string url, string audience) { return string.Empty; }
        public string PageOrigin() { return "https://game.play.blazium.online"; }
        public bool IsDiscordEmbed() { return false; }
        public string DiscordApplicationId() { return string.Empty; }
        public string KnownAuth() { return Known; }

        public void Begin(int id, string method, string paramsJson)
        {
            Methods.Add(method);
            Ids.Add(id);
            if (Now.Length > 0)
            {
                BlaziumWebHost.Complete(id, Now);
            }
        }

        public void Answer(string method, string json)
        {
            int at = Methods.LastIndexOf(method);
            Program.Check(at >= 0, method + " was asked");
            BlaziumWebHost.Complete(Ids[at], json);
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
                GameEvents(host);
                LateAnswers();
                SignInFinishes();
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
            string shot = System.IO.Path.GetTempFileName();
            System.IO.File.WriteAllBytes(shot, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1 });
            Program.Check(!BlaziumUser.ReportBug("m", "1", "web", "wasm", "", "", shot).Contains("screenshot_missing"), "bug with a picture");
            Program.Check(host.CallParams[host.CallParams.Count - 1].Contains("\"screenshot\":\"data:image/png;base64,iVBORw0KGgoB\""), "the page gets the picture");
            System.IO.File.WriteAllText(shot, "not a picture");
            string noted = BlaziumUser.ReportBug("m", "1", "web", "wasm", "", "", shot);
            Program.Check(noted.StartsWith("{\"screenshot_missing\":\"the file is not a PNG, JPEG or WebP\",") && noted.Contains("\"ok\":true"), "the game is told the picture was left out");
            Program.Check(!host.CallParams[host.CallParams.Count - 1].Contains("screenshot"), "and the report is still sent");
            System.IO.File.Delete(shot);
            Program.Check(BlaziumUser.ReportBug("m", "1", "web", "wasm", "", "", shot).Contains("the file could not be read"), "a missing file is not silent");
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

        // Parsed the way the page and the service read it.
        private static JsonElement Sent(FakeWebHost host, string method)
        {
            Program.Check(host.Calls.Count > 0 && host.Calls[host.Calls.Count - 1] == method, method + " was called");
            return JsonDocument.Parse(host.CallParams[host.CallParams.Count - 1]).RootElement;
        }

        private static bool Hex32(string value)
        {
            return Regex.IsMatch(value ?? string.Empty, "^[0-9a-f]{32}$");
        }

        private static void GameEvents(FakeWebHost host)
        {
            JsonElement none;
            BlaziumUser.RecordEvent("level_1");
            JsonElement sent = Sent(host, "player.event");
            Program.Check(sent.TryGetProperty("event", out none) && none.GetString() == "level_1", "event name uses the event key");
            Program.Check(!sent.TryGetProperty("name", out none) && !sent.TryGetProperty("fields", out none), "event without fields");

            BlaziumUser.RecordEvent("level_complete", " {\"score\":1200,\"note\":\"a \\\"}\\\" b\"} ");
            sent = Sent(host, "player.event");
            Program.Check(sent.GetProperty("event").GetString() == "level_complete", "event with fields name");
            Program.Check(sent.GetProperty("fields").GetProperty("score").GetInt32() == 1200, "event score");
            Program.Check(sent.GetProperty("fields").GetProperty("note").GetString() == "a \"}\" b", "event text field");

            int calls = host.Calls.Count;
            foreach (string bad in new string[] { "[1]", "12", "{\"a\":1", "{},\"kind\":\"stat\"", "{}{}" })
            {
                Program.Check(BlaziumUser.RecordEvent("level_complete", bad).Contains("BAD_REQUEST"), "refused fields " + bad);
            }
            Program.Check(BlaziumUser.RecordStandardEvents(" ").Contains("BAD_REQUEST"), "launch needs a build");
            Program.Check(host.Calls.Count == calls, "refused events do not reach the host");

            BlaziumUser.RecordStandardEvents("bld_1");
            string first = host.CallParams[host.CallParams.Count - 1];
            sent = Sent(host, "player.events");
            Program.Check(sent.GetProperty("launch_batch").GetBoolean() && sent.GetProperty("partial").GetBoolean(), "launch batch is partial");
            Program.Check(sent.GetProperty("build_id").GetString() == "bld_1" && sent.GetProperty("request_id").GetString().Length > 0, "launch batch ids");
            Program.Check(!first.Contains("device_uid") && !first.Contains("unity"), "launch batch has no device id");
            JsonElement events = sent.GetProperty("events");
            Program.Check(events.GetArrayLength() == 1, "one launch event");
            JsonElement start = events[0];
            string eventId = start.GetProperty("event_id").GetString();
            string sessionId = start.GetProperty("session_id").GetString();
            Program.Check(start.GetProperty("event").GetString() == "session_start" && start.GetProperty("build_id").GetString() == "bld_1", "launch event");
            Program.Check(Hex32(eventId) && Hex32(sessionId) && eventId != sessionId, "launch event ids");
            Program.Check(Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - start.GetProperty("client_time").GetInt64()) < 60, "launch event time");

            BlaziumUser.RecordStandardEvents("bld_2");
            Program.Check(host.CallParams[host.CallParams.Count - 1] == first.Replace("bld_1", "bld_2"), "another build id keeps the ids of the run");
            BlaziumUser.RecordStandardEvents("bld_1", "device-1");
            Program.Check(host.CallParams[host.CallParams.Count - 1] == first, "a repeated launch call sends the same event");
            BlaziumWebHost.Install(host);
            BlaziumUser.RecordStandardEvents("bld_1");
            Program.Check(host.CallParams[host.CallParams.Count - 1] != first, "a new run has new ids");

            BlaziumWebHost.Reset();
            Program.Check(BlaziumUser.RecordEvent("level_complete", "{\"score\":1}").Contains("NOT_SUPPORTED"), "uninitialized desktop refuses fields instead of dropping them");
            object device = typeof(BlaziumUser).GetMethod("RecordStandardEvents").GetParameters()[1].DefaultValue;
            Program.Check((string)device == string.Empty, "no default device id");
            BlaziumWebHost.Install(host);
            host.Calls.Clear();
            host.CallParams.Clear();

            // The page asks for consent only for its own analytics calls, not for player.event.
            BlaziumAnalytics.TrackEvent("boss", "{\"phase\":2}");
            sent = Sent(host, "analytics.track");
            Program.Check(sent.GetProperty("name").GetString() == "boss" && sent.GetProperty("fields").GetProperty("phase").GetInt32() == 2, "track event");
            BlaziumAnalytics.LevelComplete("w1-3", "{\"score\":120,\"seconds\":48}");
            sent = Sent(host, "analytics.track");
            Program.Check(sent.GetProperty("name").GetString() == "level_complete", "typed level_complete event");
            Program.Check(sent.GetProperty("fields").GetProperty("level").GetString() == "w1-3", "typed level field");
            Program.Check(sent.GetProperty("fields").GetProperty("score").GetInt32() == 120, "typed extra score field");

            BlaziumAnalytics.Purchase("USD", 499, "starter_pack", "{\"store\":\"blazium\"}");
            sent = Sent(host, "analytics.track");
            Program.Check(sent.GetProperty("name").GetString() == "purchase", "typed purchase event");
            Program.Check(sent.GetProperty("fields").GetProperty("amount").GetInt64() == 499, "purchase amount in cents");

            BlaziumAnalytics.Screen("inventory");
            sent = Sent(host, "analytics.track");
            Program.Check(sent.GetProperty("name").GetString() == "ui_action", "screen maps to ui_action");
            Program.Check(sent.GetProperty("fields").GetProperty("screen").GetString() == "inventory", "screen field");

            // The page reads only "analytics"; without it a yes counts as a refusal.
            BlaziumAnalytics.SetConsent(true, true, true, true);
            Program.Check(Sent(host, "analytics.setConsent").GetProperty("analytics").GetBoolean(), "consent given");
            BlaziumAnalytics.SetConsent(true, true, true, false);
            Program.Check(!Sent(host, "analytics.setConsent").GetProperty("analytics").GetBoolean(), "usage refused");
            BlaziumAnalytics.SetConsent("false");
            Program.Check(!Sent(host, "analytics.setConsent").GetProperty("analytics").GetBoolean(), "everything refused");
            int saved = 0;
            BlaziumAnalytics.WebErrorsStore = value => { saved = value < 0 ? saved : value; return saved; };
            BlaziumAnalytics.SetConsent(true, false, true, true);
            calls = host.Calls.Count;
            Program.Check(BlaziumAnalytics.ErrorEvent("error", "x").Contains("consent_required"), "error events refused");
            BlaziumAnalytics.ReloadWebChoice();
            Program.Check(BlaziumAnalytics.ErrorEvent("error", "x").Contains("consent_required"), "error events stay refused after a reload");
            BlaziumAnalytics.SetConsent("{\"usage\":1}");
            BlaziumAnalytics.ReloadWebChoice();
            Program.Check(BlaziumAnalytics.ErrorEvent("error", "x").Contains("consent_required"), "a wrong choice does not remove the refusal");
            Program.Check(BlaziumAnalytics.SetConsent("{\"usage\":1}").Contains("BAD_REQUEST"), "a choice is a boolean");
            Program.Check(BlaziumAnalytics.SetConsent("yes").Contains("BAD_REQUEST"), "choices are an object");
            Program.Check(BlaziumAnalytics.LevelStart("w1", "[1]").Contains("BAD_REQUEST"), "refused typed fields");
            Program.Check(host.Calls.Count == calls, "refused calls do not reach the page");
            BlaziumAnalytics.SetConsent("true");
            BlaziumAnalytics.ReloadWebChoice();
            BlaziumAnalytics.ErrorEvent("error", "x");
            Program.Check(Sent(host, "analytics.track").GetProperty("name").GetString() == "error_event", "error events allowed");
            BlaziumAnalytics.WebErrorsStore = BlaziumWebHost.StoreErrorsRefused;

            BlaziumAnalytics.SetGlobalFields("{\"mode\":\"coop\"}");
            Program.Check(Sent(host, "analytics.setGlobalFields").GetProperty("fields").GetProperty("mode").GetString() == "coop", "global fields");
            BlaziumAnalytics.SetGlobalFields("");
            Program.Check(Sent(host, "analytics.setGlobalFields").GetProperty("clear").GetBoolean(), "global fields removed");
            BlaziumAnalytics.SetPlayerGroup("experiment", "variant_a");
            Program.Check(Sent(host, "analytics.setPlayerGroup").GetProperty("group").GetString() == "variant_a", "player group value");
            BlaziumAnalytics.FlushEvents();
            Saw(host, "analytics.flush", "flush events");
            host.Calls.Clear();
            host.CallParams.Clear();
        }

        private static void LateAnswers()
        {
            const string signedIn = "{\"ok\":true,\"data\":{\"signed_in\":true,\"user_id\":\"u-1\",\"display_name\":\"Ada\",\"game_uid\":\"game-1\"}}";
            const string signedOut = "{\"ok\":true,\"data\":{\"signed_in\":false,\"guest\":true}}";
            LateWebHost page = new LateWebHost();
            BlaziumWebHost.Install(page);
            List<string> got = new List<string>();
            BlaziumWebHost.HostReply += delegate (string method, string json) { got.Add(method + json); };

            string error;
            Program.Check(BlaziumApi.Init(out error) == BlaziumInitResult.OK && error.Length == 0, "init while the page has not answered");
            Program.Check(!BlaziumUser.IsLoggedOn() && BlaziumApi.LoginState().Contains("TIMEOUT"), "nobody is known before the first answer");
            Program.Check(page.Methods.FindAll(delegate (string m) { return m == "auth.getState"; }).Count == 1, "one state question at a time");
            page.Answer("lifecycle.ready", "{\"ok\":true,\"data\":{}}");
            page.Answer("auth.getState", signedIn);
            Program.Check(BlaziumUser.IsLoggedOn() && BlaziumUser.UserUid() == "u-1" && BlaziumUser.DisplayName() == "Ada", "the late state is used");
            page.Answer("auth.getState", signedOut);
            Program.Check(!BlaziumUser.IsLoggedOn(), "a newer state replaces it");

            Program.Check(BlaziumUser.RecordEvent("level_1").Contains("TIMEOUT"), "event returns before the answer");
            page.Answer("player.event", "{\"ok\":true,\"data\":{\"recorded\":true}}");
            page.Answer("player.event", "{\"ok\":false}");
            Program.Check(got.Count == 0, "replies wait for RunCallbacks");
            BlaziumApi.RunCallbacks();
            Program.Check(got.Count == 2 && got[0].StartsWith("lifecycle.ready") && got[1] == "player.event{\"ok\":true,\"data\":{\"recorded\":true}}", "each reply is raised once");

            page.Known = signedIn;
            BlaziumWebHost.PushEvent("auth.changed", "{\"signed_in\":true}");
            Program.Check(BlaziumUser.IsLoggedOn(), "a changed sign-in drops the old state");
            page.Answer("auth.getState", signedIn);
            Program.Check(BlaziumApi.Logout().Contains("TIMEOUT"), "logout returns before the answer");
            page.Known = signedOut;
            page.Answer("auth.logout", "{\"ok\":true,\"data\":{}}");
            Program.Check(!BlaziumUser.IsLoggedOn(), "logout drops the old state");
            int before = page.Ids[page.Methods.IndexOf("auth.getState", page.Methods.LastIndexOf("auth.logout") - 1)];
            BlaziumWebHost.PushEvent("auth.changed", "{}");
            BlaziumWebHost.Complete(before, signedIn);
            Program.Check(!BlaziumUser.IsLoggedOn(), "an answer from before the change is ignored");

            got.Clear();
            BlaziumWebHost.RunCallbacks();
            got.Clear();
            BlaziumPlayerSession session = new BlaziumPlayerSession(new FakeTransport(), PlayerSessionTests.Game);
            System.Collections.IEnumerator restore = session.Restore();
            Program.Check(restore.MoveNext(), "restore starts");
            System.Collections.IEnumerator read = (System.Collections.IEnumerator)restore.Current;
            Program.Check(read.MoveNext(), "restore asks");
            System.Collections.IEnumerator ask = (System.Collections.IEnumerator)read.Current;
            Program.Check(ask.MoveNext() && ask.MoveNext() && !session.LoggedOn, "restore waits for the page");
            page.Answer("auth.getState", signedIn);
            Program.Check(!ask.MoveNext() && !read.MoveNext() && session.LoggedOn && session.UserUid == "u-1", "restore uses the late answer");

            BlaziumSapi sapi = new BlaziumSapi(new FakeTransport(), new FakeTokens());
            sapi.GameUid = PlayerSessionTests.Game;
            BlaziumSapiResult result = new BlaziumSapiResult();
            System.Collections.IEnumerator call = sapi.Call("score_submit", "POST", "{}", result);
            Program.Check(call.MoveNext(), "sapi starts");
            ask = (System.Collections.IEnumerator)call.Current;
            Program.Check(ask.MoveNext(), "sapi waits for the page");
            page.Answer("sapi.call", "{\"ok\":true,\"data\":{\"score\":10}}");
            Program.Check(!ask.MoveNext() && !call.MoveNext() && result.Success, "sapi uses the late answer");
            BlaziumWebHost.RunCallbacks();
            Program.Check(got.Count == 0, "a coroutine's answer is not raised as a reply");

            page.Now = "{\"ok\":true,\"data\":{\"recorded\":true}}";
            Program.Check(BlaziumUser.RecordEvent("level_1").Contains("recorded"), "an answer during the call is returned");
            BlaziumWebHost.RunCallbacks();
            Program.Check(got.Count == 0, "a returned answer is not raised again");
        }

        // Runs until the sign-in waits for the player again. False when the sign-in has ended.
        private static bool Step(Stack<System.Collections.IEnumerator> routine, FakeTransport transport)
        {
            int waits = transport.Waits.Count;
            while (routine.Count > 0)
            {
                if (!routine.Peek().MoveNext())
                {
                    routine.Pop();
                    if (transport.Waits.Count > waits)
                    {
                        return true;
                    }
                    continue;
                }
                System.Collections.IEnumerator inner = routine.Peek().Current as System.Collections.IEnumerator;
                if (inner != null)
                {
                    routine.Push(inner);
                }
            }
            return false;
        }

        // The page answers auth.promptSignIn when its sign-in opens, not when the player is done.
        private static void SignInFinishes()
        {
            const string signedIn = "{\"ok\":true,\"data\":{\"signed_in\":true,\"user_id\":\"u-2\",\"display_name\":\"Bea\"}}";
            const string signedOut = "{\"ok\":true,\"data\":{\"signed_in\":false,\"guest\":true}}";
            LateWebHost page = new LateWebHost();
            BlaziumWebHost.Install(page);
            page.Known = page.Now = signedOut;
            FakeTransport transport = new FakeTransport();
            BlaziumPlayerSession session = new BlaziumPlayerSession(transport, PlayerSessionTests.Game);
            int completes = 0;
            session.Changed += delegate { completes += session.State == BlaziumSignInState.Complete ? 1 : 0; };
            Stack<System.Collections.IEnumerator> signIn = new Stack<System.Collections.IEnumerator>();
            signIn.Push(session.SignIn());
            Program.Check(Step(signIn, transport) && session.State == BlaziumSignInState.Waiting, "sign-in waits for the player");
            Program.Check(Step(signIn, transport) && session.State == BlaziumSignInState.Waiting && !session.LoggedOn, "sign-in keeps waiting");
            Program.Run(session.SignIn());
            Program.Check(page.Methods.FindAll(delegate (string m) { return m == "auth.promptSignIn"; }).Count == 1, "asking again opens no second prompt");

            page.Known = page.Now = signedIn;
            BlaziumWebHost.PushEvent("auth.changed", "{\"signed_in\":true}");
            Program.Check(!Step(signIn, transport), "sign-in ends when the player is done");
            Program.Check(session.State == BlaziumSignInState.Complete && session.LoggedOn && session.UserUid == "u-2" && session.DisplayName == "Bea", "the player is signed in");
            Program.Check(completes == 1, "complete is raised once");

            page.Known = page.Now = signedOut;
            BlaziumWebHost.PushEvent("auth.changed", "{\"signed_in\":false}");
            session = new BlaziumPlayerSession(transport, PlayerSessionTests.Game);
            signIn.Push(session.SignIn());
            Program.Check(Step(signIn, transport) && session.State == BlaziumSignInState.Waiting, "a second sign-in waits");
            session.Cancel();
            page.Known = page.Now = signedIn;
            BlaziumWebHost.PushEvent("auth.changed", "{\"signed_in\":true}");
            Program.Check(!Step(signIn, transport) && session.State == BlaziumSignInState.Cancelled, "a cancelled sign-in stays cancelled");

            FakeWebHost host = new FakeWebHost();
            BlaziumWebHost.Install(host);
            BlaziumApi.RequestToken("lobby");
            BlaziumWebHost.PushEvent("auth.changed", "{\"signed_in\":true}");
            BlaziumApi.RequestToken("lobby");
            Program.Check(host.TokenUrls.Count == 2, "a changed sign-in drops the guest's tokens");
        }

        private static void Events(FakeWebHost host)
        {
            const string rejection = "{\"request_id\":\"32\",\"code\":\"CHAT_REJECTED\",\"message\":\"Chat disabled\"}";
            int count = 0;
            System.Action<string> refused = json =>
            {
                count++;
                Program.Check(json == rejection, "chat refusal keeps the server detail");
            };
            BlaziumWebHost.LobbyChatRejected += refused;
            BlaziumWebHost.PushEvent("lobby.message", "{}");
            BlaziumWebHost.PushEvent("lobby.chat_rejected", rejection);
            Program.Check(count == 0, "chat callback waits for the tick");
            BlaziumApi.RunCallbacks();
            Program.Check(count == 1, "chat callback works without a generic listener");
            string seen = string.Empty;
            BlaziumWebHost.HostEvent += delegate (string name, string json) { seen = name + json; };
            BlaziumApi.RunCallbacks();
            Program.Check(seen == "lobby.message{}" && count == 1, "late listener still gets unrelated events");
            BlaziumWebHost.PushEvent("lobby.message", "{\"ok\":false}");
            BlaziumWebHost.PushEvent("lobby.chat_rejected", rejection);
            BlaziumApi.RunCallbacks();
            Program.Check(count == 2 && seen == "lobby.chat_rejected" + rejection, "legacy listener keeps its events");
            BlaziumWebHost.LobbyChatRejected -= refused;
            BlaziumWebHost.PushEvent("lobby.chat_rejected", rejection);
            BlaziumApi.RunCallbacks();
            Program.Check(count == 2, "removed chat callback stays removed");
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
