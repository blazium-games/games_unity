using System;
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

    public static class BlaziumWebHost
    {
        // Set by the game when it ships as a Discord activity. 17 to 20 digits.
        public static string DiscordApplicationId = string.Empty;

        public static event Action<string, string> HostEvent;

        private static IBlaziumWebHost current;
        private static readonly Dictionary<string, CachedToken> tokens = new Dictionary<string, CachedToken>();
        private static readonly List<Pending> pending = new List<Pending>();

        private const int MaxPending = 32;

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
            launch = null;
        }

        internal static void Reset()
        {
            current = null;
            DiscordApplicationId = string.Empty;
            ForgetTokens();
            pending.Clear();
            launch = null;
            HostEvent = null;
            BlaziumSession.Current = BlaziumSession.Kind.None;
        }

        internal static void PushEvent(string name, string json)
        {
            if (pending.Count >= MaxPending)
            {
                pending.RemoveAt(0);
            }
            Pending item = new Pending();
            item.Name = name ?? string.Empty;
            item.Json = string.IsNullOrEmpty(json) ? "{}" : json;
            pending.Add(item);
        }

        // Drained from BlaziumApi.RunCallbacks, which BlaziumTick calls each frame.
        internal static void RunCallbacks()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            EnsureListen();
#endif
            Action<string, string> handler = HostEvent;
            if (handler == null || pending.Count == 0)
            {
                return;
            }
            Pending[] batch = pending.ToArray();
            pending.Clear();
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
            return ToInit(Ready(), out error);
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

        internal static string AuthState()
        {
            return Call("auth.getState", "{}");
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

        internal static string SapiCall(string logic, string method, string body, bool anonymous, string idempotencyKey, string channel)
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
            return Call("sapi.call", sb.ToString());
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

        internal static string FieldsUnsupported()
        {
            return Fail("NOT_SUPPORTED", "event fields are not available in the desktop library");
        }

        private static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        // One object and nothing after it. The page parses the JSON itself.
        private static bool IsObject(string json)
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

        private static long Now()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        private static string Fail(string code, string message)
        {
            return "{\"ok\":false,\"code\":\"" + Esc(code) + "\",\"error\":\"" + Esc(message) + "\"}";
        }

        private static string Esc(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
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

        private static bool listening;
        private static HostEventFn pinned;

        [DllImport("__Internal")]
        private static extern int BlaziumWeb_HasHost();

        [DllImport("__Internal")]
        private static extern string BlaziumWeb_Call(string method, string paramsJson);

        [DllImport("__Internal")]
        private static extern string BlaziumWeb_Token(string url, string audience);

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

        private sealed class JsBlaziumWebHost : IBlaziumWebHost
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
