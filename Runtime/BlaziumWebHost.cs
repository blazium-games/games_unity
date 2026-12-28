using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Blazium.Games
{
    // The page host (window.Blazium) and POST /blazium/token. Tests supply a fake.
    // A desktop build leaves Current null and keeps using the native library.
    public interface IBlaziumWebHost
    {
        bool HasHost();
        string Call(string method, string paramsJson);
        string PostToken(string url, string audience);
        string PageOrigin();
        bool IsDiscordEmbed();
        string DiscordApplicationId();
    }

    // A host whose answer comes after the call returned. It reports each one to BlaziumWebHost.Complete.
    internal interface IBlaziumLateHost
    {
        void Begin(int id, string method, string paramsJson);
        // The auth.getState answer the page can give at once, or empty when it does not know yet.
        string KnownAuth();
    }

    internal sealed class BlaziumWebReply
    {
        public string Method = string.Empty;
        public string Json = string.Empty;
        public bool Done;
        public bool Announce;
        public int Epoch;
    }

    public static class BlaziumWebHost
    {
        // Set by the game when it ships as a Discord activity. 17 to 20 digits.
        public static string DiscordApplicationId = string.Empty;

        public static event Action<string, string> HostEvent;

        // The JSON identifies the chat request. The player remains in the lobby.
        public static event Action<string> LobbyChatRejected;

        // The page answers after a call has returned, so the call returns TIMEOUT. The answer comes here
        // with the page's method name, such as "player.event". It is raised from BlaziumApi.RunCallbacks.
        public static event Action<string, string> HostReply;

        private static IBlaziumWebHost current;
        private static readonly Dictionary<string, CachedToken> tokens = new Dictionary<string, CachedToken>();
        private static readonly List<Pending> pending = new List<Pending>();
        private static readonly List<Pending> replies = new List<Pending>();
        private static readonly Dictionary<int, BlaziumWebReply> waiting = new Dictionary<int, BlaziumWebReply>();
        private static int nextCall;
        // Moves on when the sign-in changes, so an older answer cannot bring the old player back.
        private static int authEpoch;
        private static long authAskedAt;
        private static string authJson = string.Empty;

        private const int MaxPending = 32;
        private const int MaxReplies = 256;
        private const int MaxWaitSeconds = 60;
        private static readonly string NotYet = Fail("TIMEOUT", "the page has not answered yet");

        // Request id, event id, session id and time of this run's session_start.
        private static string[] launch;

        private sealed class CachedToken
        {
            public string Json;
            public long Until;
        }

        private struct Pending
        {
            public string Name;
            public string Json;
        }

        internal static bool Active
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return current != null;
#endif
            }
        }

        internal static void Install(IBlaziumWebHost host)
        {
            current = host;
            ForgetTokens();
            pending.Clear();
            ForgetReplies();
            launch = null;
        }

        internal static void Reset()
        {
            current = null;
            DiscordApplicationId = string.Empty;
            ForgetTokens();
            pending.Clear();
            launch = null;
            ForgetReplies();
            HostEvent = null;
            LobbyChatRejected = null;
            HostReply = null;
            BlaziumSession.Current = BlaziumSession.Kind.None;
        }

        private static void ForgetReplies()
        {
            replies.Clear();
            waiting.Clear();
            DropAuth();
        }

        private static void DropAuth()
        {
            authEpoch++;
            authAskedAt = 0;
            authJson = string.Empty;
        }

        internal static void PushEvent(string name, string json)
        {
            if (name == "auth.changed")
            {
                DropAuth();
                ForgetTokens(); // they belong to the player from before
            }
            if (name == "config.updated")
            {
                BlaziumRemoteConfig.FromPage(json);
            }
            Push(pending, MaxPending, name, json);
        }

        private static void Push(List<Pending> queue, int max, string name, string json)
        {
            if (queue.Count >= max)
            {
                queue.RemoveAt(0);
            }
            Pending item = new Pending();
            item.Name = name ?? string.Empty;
            item.Json = string.IsNullOrEmpty(json) ? "{}" : json;
            queue.Add(item);
        }

        // Drained from BlaziumApi.RunCallbacks, which BlaziumTick calls each frame.
        internal static void RunCallbacks()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            EnsureListen();
#endif
            var hostEvent = HostEvent;
            var rejected = LobbyChatRejected;
            if (rejected == null)
            {
                Drain(pending, hostEvent);
            }
            else if (hostEvent == null)
            {
                // Keep unrelated events for a listener registered on a later tick.
                var batch = pending.FindAll(item => item.Name == "lobby.chat_rejected");
                pending.RemoveAll(item => item.Name == "lobby.chat_rejected");
                foreach (var item in batch)
                {
                    rejected(item.Json);
                }
            }
            else
            {
                Drain(pending, (name, json) =>
                {
                    if (name == "lobby.chat_rejected")
                    {
                        rejected(json);
                    }
                    hostEvent(name, json);
                });
            }
            Drain(replies, HostReply);
        }

        private static void Drain(List<Pending> queue, Action<string, string> handler)
        {
            if (handler == null || queue.Count == 0)
            {
                return;
            }
            Pending[] batch = queue.ToArray();
            queue.Clear();
            for (int i = 0; i < batch.Length; i++)
            {
                handler(batch[i].Name, batch[i].Json);
            }
        }

        internal static BlaziumInitResult Init(out string error)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            EnsureListen();
#endif
            string raw = Ready();
            if (ReferenceEquals(raw, NotYet))
            {
                // The page is there and was told. Ask who is signed in now, so the answer is there early.
                AuthState();
                raw = "{\"ok\":true}";
            }
            return ToInit(raw, out error);
        }

        internal static void ShutdownClient()
        {
            if (BlaziumSession.Current == BlaziumSession.Kind.Client)
            {
                GameplayStop();
            }
            BlaziumSession.Current = BlaziumSession.Kind.None;
        }

        internal static string Ready()
        {
            return Call("lifecycle.ready", "{}");
        }

        internal static string GameplayStop()
        {
            return Call("lifecycle.gameplayStop", "{}");
        }

        public static string GameplayStart(string mode)
        {
            return HostOnly("lifecycle.gameplayStart", "{\"mode\":\"" + Esc(mode) + "\"}");
        }

        public static string ServerNow()
        {
            return HostOnly("time.now", "{}");
        }

        internal static string PromptSignIn()
        {
            return Call("auth.promptSignIn", "{}");
        }

        // The last state the page gave. Each call asks again, one question at a time.
        internal static string AuthState()
        {
            IBlaziumWebHost host = Host();
            IBlaziumLateHost late = host as IBlaziumLateHost;
            if (late == null || !host.HasHost())
            {
                return Call("auth.getState", "{}");
            }
            if (Now() - authAskedAt > MaxWaitSeconds)
            {
                authAskedAt = Now();
                Begin(late, "auth.getState", "{}");
            }
            if (authJson.Length > 0)
            {
                return authJson;
            }
            string known = late.KnownAuth();
            return string.IsNullOrEmpty(known) ? NotYet : known;
        }

        internal static bool SignedIn()
        {
            return BlaziumJson.Field(AuthState(), "signed_in") == "true";
        }

        internal static string AuthField(string key)
        {
            string raw = AuthState();
            if (!Ok(raw))
            {
                return string.Empty;
            }
            return BlaziumJson.Field(raw, key);
        }

        internal static string SetPresence(string status)
        {
            return Call("social.setPresence", "{\"status\":\"" + Esc(status) + "\"}");
        }

        // list and subscribe both read the play session's lobby settings.
        public static string ListLobbies()
        {
            return HostOnly("lobby.config", "{}");
        }

        public static string SubscribeLobbies()
        {
            return HostOnly("lobby.config", "{\"subscribe\":true}");
        }

        internal static string LobbyConfig(string lobbyId)
        {
            return Call("lobby.config", "{\"lobby_id\":\"" + Esc(lobbyId) + "\"}");
        }

        internal static string ForgetLobby()
        {
            return Call("lobby.forget", "{}");
        }

        internal static string IceServers(string sessionId)
        {
            return Call("lobby.iceServers", "{\"session_id\":\"" + Esc(sessionId) + "\"}");
        }

        internal static string SapiParams(string logic, string method, string body, bool anonymous, string idempotencyKey, string channel)
        {
            string verb = string.IsNullOrEmpty(method) ? "POST" : method;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"logic\":\"").Append(Esc(logic)).Append('"');
            sb.Append(",\"method\":\"").Append(Esc(verb)).Append('"');
            if (!string.IsNullOrEmpty(body))
            {
                string trimmed = body.Trim();
                bool json = trimmed.Length > 0 && (trimmed[0] == '{' || trimmed[0] == '[');
                if (string.Equals(verb, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(",\"query\":\"").Append(Esc(body)).Append('"');
                }
                else if (json)
                {
                    sb.Append(",\"body\":").Append(trimmed);
                }
                else
                {
                    sb.Append(",\"body\":\"").Append(Esc(body)).Append('"');
                }
            }
            if (anonymous)
            {
                sb.Append(",\"anonymous\":true");
            }
            if (!string.IsNullOrEmpty(idempotencyKey))
            {
                sb.Append(",\"idempotency_key\":\"").Append(Esc(idempotencyKey)).Append('"');
            }
            if (!string.IsNullOrEmpty(channel))
            {
                sb.Append(",\"channel\":\"").Append(Esc(channel)).Append('"');
            }
            sb.Append('}');
            return sb.ToString();
        }

        internal static void ApplySapi(string json, BlaziumSapiResult result)
        {
            result.Success = false;
            result.Status = 0;
            result.Body = json ?? string.Empty;
            result.RequestId = string.Empty;
            result.RetryAfter = string.Empty;
            result.ErrorKey = string.Empty;
            result.Message = string.Empty;
            if (Ok(json))
            {
                result.Success = true;
                result.Status = 200;
                return;
            }
            result.ErrorKey = BlaziumJson.Field(json, "code");
            if (result.ErrorKey.Length == 0)
            {
                result.ErrorKey = "refused";
            }
            result.Message = BlaziumJson.Field(json, "message");
            if (result.Message.Length == 0)
            {
                string err = BlaziumJson.Field(json, "error");
                if (err.Length > 0 && err[0] != '{')
                {
                    result.Message = err;
                }
            }
        }

        // sapi and lobby only. admin and server are bad_audience. The play origin posts the cookie.
        internal static string RequestToken(string audience)
        {
            string want = (audience ?? string.Empty).Trim().ToLowerInvariant();
            if (want != "sapi" && want != "lobby")
            {
                return Fail("bad_audience", "audience must be sapi or lobby");
            }
            IBlaziumWebHost host = Host();
            if (host == null || !host.HasHost())
            {
                return Fail("NO_HOST", "window.Blazium is not available");
            }
            string url = TokenUrl(host);
            if (url.Length == 0)
            {
                return Fail("NO_HOST", "the play origin is not https");
            }
            CachedToken held;
            if (tokens.TryGetValue(want, out held) && Now() < held.Until)
            {
                return held.Json;
            }
            string raw = host.PostToken(url, want);
            if (string.IsNullOrEmpty(raw))
            {
                return Fail("NETWORK", "the token request failed");
            }
            Remember(want, raw);
            return raw;
        }

        internal static void ForgetTokens()
        {
            tokens.Clear();
        }

        internal static string Unsupported(string name)
        {
            return Fail("NOT_SUPPORTED", name + " is not available in the browser");
        }

        internal static string Player(string method, string paramsJson)
        {
            return HostOnly(method, string.IsNullOrEmpty(paramsJson) ? "{}" : paramsJson);
        }

        internal static string RecordEvent(string name, string fieldsJson)
        {
            string json = "{\"event\":\"" + Esc(name) + "\"";
            if (!NoFields(fieldsJson))
            {
                string fields = fieldsJson.Trim();
                if (!IsObject(fields))
                {
                    return Fail("BAD_REQUEST", "fields must be a JSON object");
                }
                json += ",\"fields\":" + fields;
            }
            return Player("player.event", json + "}");
        }

        // The page accepts launch events only as an anonymous partial batch for the build it is running.
        // The ids are kept for the run, so a repeated call cannot count one launch twice.
        internal static string RecordLaunch(string buildId)
        {
            string build = (buildId ?? string.Empty).Trim();
            if (build.Length == 0)
            {
                return Fail("BAD_REQUEST", "build_id is required");
            }
            if (launch == null)
            {
                launch = new string[] { NewId(), NewId(), NewId(), Now().ToString(CultureInfo.InvariantCulture) };
            }
            string id = Esc(build);
            return Player("player.events", "{\"launch_batch\":true,\"partial\":true,\"request_id\":\"" + launch[0] + "\",\"build_id\":\"" + id
                + "\",\"events\":[{\"event\":\"session_start\",\"build_id\":\"" + id + "\",\"event_id\":\"" + launch[1]
                + "\",\"session_id\":\"" + launch[2] + "\",\"client_time\":" + launch[3] + "}]}");
        }

        internal static bool NoFields(string fieldsJson)
        {
            return string.IsNullOrEmpty(fieldsJson) || fieldsJson.Trim().Length == 0;
        }

        internal static string BadRequest(string message)
        {
            return Fail("BAD_REQUEST", message);
        }

        internal static string FieldsUnsupported()
        {
            return Fail("NOT_SUPPORTED", "the desktop library is older than SDK 2.4.0 or Blazium is not initialized");
        }

        private static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        // One object and nothing after it. The page parses the JSON itself.
        internal static bool IsObject(string json)
        {
            if (json.Length == 0 || json[0] != '{')
            {
                return false;
            }
            int depth = 0;
            bool quoted = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (quoted)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == '"')
                    {
                        quoted = false;
                    }
                }
                else if (c == '"')
                {
                    quoted = true;
                }
                else if (c == '{' || c == '[')
                {
                    depth++;
                }
                else if (c == '}' || c == ']')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return c == '}' && i == json.Length - 1;
                    }
                }
            }
            return false;
        }

        internal static string Q(string value)
        {
            return Esc(value ?? string.Empty);
        }

        internal static bool Ok(string json)
        {
            return BlaziumJson.Field(json, "ok") == "true";
        }

        private static BlaziumWebReply Begin(IBlaziumLateHost late, string method, string paramsJson)
        {
            BlaziumWebReply reply = new BlaziumWebReply();
            reply.Method = method;
            reply.Epoch = authEpoch;
            int id = ++nextCall;
            waiting[id] = reply;
            late.Begin(id, method, string.IsNullOrEmpty(paramsJson) ? "{}" : paramsJson);
            return reply;
        }

        internal static void Complete(int id, string json)
        {
            BlaziumWebReply reply;
            if (!waiting.TryGetValue(id, out reply))
            {
                return;
            }
            waiting.Remove(id);
            reply.Json = string.IsNullOrEmpty(json) ? Fail("SERVER_ERROR", "the page sent an empty answer") : json;
            reply.Done = true;
            if (reply.Method == "auth.getState")
            {
                if (reply.Epoch == authEpoch)
                {
                    authAskedAt = 0;
                    authJson = reply.Json;
                }
            }
            else if (reply.Method.StartsWith("config.", StringComparison.Ordinal))
            {
                BlaziumRemoteConfig.FromPage(reply.Json);
            }
            else if (reply.Method == "auth.logout" && Ok(reply.Json))
            {
                DropAuth();
            }
            if (reply.Announce)
            {
                Push(replies, MaxReplies, reply.Method, reply.Json);
            }
        }

        // For coroutines: waits for the page's answer. The answer does not go to HostReply.
        internal static IEnumerator Ask(string method, string paramsJson, BlaziumWebReply result)
        {
            IBlaziumWebHost host = Host();
            IBlaziumLateHost late = host as IBlaziumLateHost;
            if (late == null || !host.HasHost())
            {
                result.Json = Call(method, paramsJson);
                yield break;
            }
            BlaziumWebReply reply = Begin(late, method, paramsJson);
            int id = nextCall;
            long until = Now() + MaxWaitSeconds;
            while (!reply.Done && Now() < until)
            {
                yield return null;
            }
            waiting.Remove(id);
            result.Json = reply.Done ? reply.Json : NotYet;
        }

        private static string HostOnly(string method, string paramsJson)
        {
            if (!Active)
            {
                return Fail("NOT_SUPPORTED", method + " is a browser host call");
            }
            return Call(method, paramsJson);
        }

        private static string Call(string method, string paramsJson)
        {
            IBlaziumWebHost host = Host();
            if (host == null || !host.HasHost())
            {
                return Fail("NO_HOST", "window.Blazium is not available");
            }
            IBlaziumLateHost late = host as IBlaziumLateHost;
            if (late != null)
            {
                BlaziumWebReply reply = Begin(late, method, paramsJson);
                reply.Announce = !reply.Done;
                return reply.Done ? reply.Json : NotYet;
            }
            string raw = host.Call(method, string.IsNullOrEmpty(paramsJson) ? "{}" : paramsJson);
            if (string.IsNullOrEmpty(raw))
            {
                return Fail("NO_HOST", "window.Blazium is not available");
            }
            return raw;
        }

        // Discord activity: https://{app_id}.discordsays.com/.proxy/blazium/token.
        // Otherwise the page origin plus /blazium/token, and only for https.
        internal static string TokenUrl(IBlaziumWebHost host)
        {
            if (host == null)
            {
                return string.Empty;
            }
            string origin = OriginOnly(host.PageOrigin() ?? string.Empty);
            string id = Digits(host.DiscordApplicationId());
            if (id.Length > 0 && host.IsDiscordEmbed())
            {
                string label = DiscordHostLabel(origin);
                if (label.Length > 0 && label != id)
                {
                    return string.Empty;
                }
                return "https://" + id + ".discordsays.com/.proxy/blazium/token";
            }
            if (!origin.StartsWith("https://", StringComparison.Ordinal))
            {
                return string.Empty;
            }
            return origin + "/blazium/token";
        }

        private static BlaziumInitResult ToInit(string json, out string error)
        {
            if (Ok(json))
            {
                error = string.Empty;
                BlaziumSession.Current = BlaziumSession.Kind.Client;
                return BlaziumInitResult.OK;
            }
            string code = BlaziumJson.Field(json, "code");
            error = BlaziumJson.Field(json, "message");
            if (error.Length == 0)
            {
                string err = BlaziumJson.Field(json, "error");
                error = (err.Length > 0 && err[0] != '{') ? err : code;
            }
            if (code == "NO_HOST")
            {
                return BlaziumInitResult.NoHost;
            }
            return BlaziumInitResult.FailedGeneric;
        }

        private static void Remember(string audience, string json)
        {
            if (!Ok(json) || BlaziumJson.Field(json, "token").Length == 0)
            {
                return;
            }
            int expires;
            int.TryParse(BlaziumJson.Field(json, "expires_in"), out expires);
            int margin = expires > 120 ? 60 : expires / 2;
            CachedToken entry = new CachedToken();
            entry.Json = json;
            entry.Until = Now() + Math.Max(0, expires - margin);
            tokens[audience] = entry;
        }

        private static IBlaziumWebHost Host()
        {
            if (current != null)
            {
                return current;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            return JsBlaziumWebHost.Instance;
#else
            return null;
#endif
        }

        // See BlaziumWeb_ErrorsRefused in Blazium.jslib.
        internal static int StoreErrorsRefused(int value)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWeb_ErrorsRefused(value);
#else
            return value == 1 ? 1 : 0;
#endif
        }

        private static long Now()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        internal static string Fail(string code, string message)
        {
            return "{\"ok\":false,\"code\":\"" + Esc(code) + "\",\"error\":\"" + Esc(message) + "\"}";
        }

        private static string Esc(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            value = value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\0", string.Empty);
            for (char c = '\u0001'; c < ' '; c++)
            {
                value = value.Replace(c.ToString(), "\\u" + ((int)c).ToString("x4"));
            }
            return value;
        }

        private static string Digits(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            string id = value.Trim();
            if (id.Length < 17 || id.Length > 20)
            {
                return string.Empty;
            }
            for (int i = 0; i < id.Length; i++)
            {
                if (id[i] < '0' || id[i] > '9')
                {
                    return string.Empty;
                }
            }
            return id;
        }

        private static string OriginOnly(string origin)
        {
            int scheme = origin.IndexOf("://", StringComparison.Ordinal);
            if (scheme < 0)
            {
                return origin;
            }
            int slash = origin.IndexOf('/', scheme + 3);
            if (slash >= 0)
            {
                return origin.Substring(0, slash);
            }
            return origin;
        }

        private static string DiscordHostLabel(string origin)
        {
            int scheme = origin.IndexOf("://", StringComparison.Ordinal);
            if (scheme < 0)
            {
                return string.Empty;
            }
            string rest = origin.Substring(scheme + 3);
            int slash = rest.IndexOf('/');
            if (slash >= 0)
            {
                rest = rest.Substring(0, slash);
            }
            int colon = rest.IndexOf(':');
            if (colon >= 0)
            {
                rest = rest.Substring(0, colon);
            }
            const string suffix = ".discordsays.com";
            if (rest.Length <= suffix.Length || !rest.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
            return Digits(rest.Substring(0, rest.Length - suffix.Length));
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void HostEventFn(string name, string json);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void HostReplyFn(int id, string json);

        private static readonly HostReplyFn pinnedReply = OnHostReply;
        private static bool listening;
        private static HostEventFn pinned;

        [DllImport("__Internal")]
        private static extern int BlaziumWeb_HasHost();

        [DllImport("__Internal")]
        private static extern string BlaziumWeb_Call(string method, string paramsJson);

        [DllImport("__Internal")]
        private static extern void BlaziumWeb_Begin(int id, string method, string paramsJson, HostReplyFn callback);

        [DllImport("__Internal")]
        private static extern string BlaziumWeb_KnownAuth();

        [DllImport("__Internal")]
        private static extern string BlaziumWeb_Token(string url, string audience);

        [DllImport("__Internal")]
        private static extern int BlaziumWeb_ErrorsRefused(int value);

        [DllImport("__Internal")]
        private static extern string BlaziumWeb_Origin();

        [DllImport("__Internal")]
        private static extern int BlaziumWeb_IsDiscordEmbed();

        [DllImport("__Internal")]
        private static extern void BlaziumWeb_Listen(HostEventFn callback);

        [AOT.MonoPInvokeCallback(typeof(HostEventFn))]
        private static void OnHostEvent(string name, string json)
        {
            PushEvent(name, json);
        }

        [AOT.MonoPInvokeCallback(typeof(HostReplyFn))]
        private static void OnHostReply(int id, string json)
        {
            Complete(id, json);
        }

        private static void EnsureListen()
        {
            if (listening)
            {
                return;
            }
            listening = true;
            pinned = OnHostEvent;
            try
            {
                BlaziumWeb_Listen(pinned);
            }
            catch (Exception)
            {
                listening = false;
                pinned = null;
            }
        }

        private sealed class JsBlaziumWebHost : IBlaziumWebHost, IBlaziumLateHost
        {
            internal static readonly JsBlaziumWebHost Instance = new JsBlaziumWebHost();

            public bool HasHost()
            {
                try
                {
                    return BlaziumWeb_HasHost() != 0;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            public string Call(string method, string paramsJson)
            {
                return BlaziumWeb_Call(method, paramsJson ?? "{}");
            }

            public void Begin(int id, string method, string paramsJson)
            {
                BlaziumWeb_Begin(id, method, paramsJson ?? "{}", pinnedReply);
            }

            public string KnownAuth()
            {
                return BlaziumWeb_KnownAuth();
            }

            public string PostToken(string url, string audience)
            {
                return BlaziumWeb_Token(url, audience ?? string.Empty);
            }

            public string PageOrigin()
            {
                try
                {
                    return BlaziumWeb_Origin() ?? string.Empty;
                }
                catch (Exception)
                {
                    return string.Empty;
                }
            }

            public bool IsDiscordEmbed()
            {
                try
                {
                    return BlaziumWeb_IsDiscordEmbed() != 0;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            public string DiscordApplicationId()
            {
                return BlaziumWebHost.DiscordApplicationId ?? string.Empty;
            }
        }
#endif
    }
}
