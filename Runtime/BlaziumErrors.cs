using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Blazium.Games
{
    // Reports C# exceptions that nothing in the game caught, to the Errors page of the game.
    // Off until the game calls Enable. Nothing is kept or sent before the player accepted "errors" with
    // BlaziumAnalytics.SetConsent. Nothing is written to disk, and a report has no id of the player,
    // the device or the installation.
    // It does not catch native crashes, and it does nothing in the editor and in a browser.
    public static class BlaziumErrors
    {
        internal const int MaxWaiting = 50;   // different errors in one request
        internal const int MaxInRun = 200;    // different errors in one run of the game
        internal const int MaxFrames = 32;
        internal const int MaxBatchChars = 60 * 1024; // at most 4 bytes for each, and the service reads 256 KiB
        private const int SendAfterSeconds = 5;
        private const int SendEverySeconds = 30;

        private sealed class Waiting
        {
            public string Json; // everything but the count, first_in_run and the time
            public long Count;
            public bool First;
            public long Time;
        }

        private static readonly Regex typeName = new Regex("^[A-Za-z][A-Za-z0-9_.:]{0,63}$");
        // "Game.Player.Update () (at Assets/Player.cs:42)" and "at Game.Player.Update () [0x0001] in Assets/Player.cs:42"
        private static readonly Regex place = new Regex(@"(?:\(at |\bin )(?<file>[^()<>]+?):(?:line )?(?<line>\d+)\)?\s*$");
        private static readonly object gate = new object(); // exceptions also come from other threads

        private static Dictionary<string, Waiting> waiting = new Dictionary<string, Waiting>();
        private static readonly HashSet<string> seen = new HashSet<string>();
        private static IBlaziumSapiTransport transport;
        private static string url = string.Empty;
        private static string game = string.Empty;
        private static string build = string.Empty;
        private static string head = string.Empty;
        private static bool enabled;
        private static bool accepted;
        private static bool refused;
        private static bool sending;
        private static bool halted;
        private static string batch = string.Empty; // sent again with the same id, so that it counts once
        private static long nextSend;
        private static int failures;

        // Call it once at the start of the game, after BlaziumAnalytics.Configure or with the two ids.
        public static string Enable(string gameUid = "", string buildId = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Fail("NOT_SUPPORTED", "exceptions are not reported from a browser game");
#elif UNITY_EDITOR
            return BlaziumWebHost.Fail("NOT_SUPPORTED", "exceptions are not reported from the editor");
#elif UNITY_2021_3_OR_NEWER
            Dictionary<string, string> device = BlaziumUnityDevice.Fields();
            string answer = Start(gameUid, buildId, BlaziumPlayerSession.DefaultApiBase, new BlaziumUnityTransport(), device["os"], device["arch"], device["engine_version"], UnityEngine.Debug.isDebugBuild);
            if (BlaziumWebHost.Ok(answer))
            {
                UnityEngine.Application.logMessageReceivedThreaded -= OnLog;
                UnityEngine.Application.logMessageReceivedThreaded += OnLog;
            }
            return answer;
#else
            return BlaziumWebHost.Fail("NOT_SUPPORTED", "exceptions are reported from Unity 2021.3 or newer");
#endif
        }

        // Stops the reports and forgets what waits.
        public static void Disable()
        {
#if UNITY_2021_3_OR_NEWER
            UnityEngine.Application.logMessageReceivedThreaded -= OnLog;
#endif
            lock (gate)
            {
                enabled = false;
                Forget();
            }
        }

#if UNITY_2021_3_OR_NEWER
        private static void OnLog(string message, string stack, UnityEngine.LogType kind)
        {
            if (kind == UnityEngine.LogType.Exception)
            {
                Add(message, stack);
            }
        }
#endif

        internal static string Start(string gameUid, string buildId, string apiBase, IBlaziumSapiTransport http, string os, string arch, string engine, bool debugBuild)
        {
            string g = (string.IsNullOrEmpty(gameUid) ? BlaziumTestMode.GameUid : gameUid) ?? string.Empty;
            string b = (string.IsNullOrEmpty(buildId) ? BlaziumTestMode.BuildId : buildId) ?? string.Empty;
            g = g.Trim();
            b = b.Trim();
            if (g.Length == 0 || b.Length == 0)
            {
                return BlaziumWebHost.BadRequest("the game uid and the build id are needed");
            }
            lock (gate)
            {
                game = g;
                build = b;
                url = apiBase + "/public/errors";
                transport = http;
                head = "\"os\":" + S(os) + ",\"arch\":" + S(arch) + ",\"channel\":\"stable\",\"engine_version\":" + S(engine) + (debugBuild ? ",\"debug_build\":true" : string.Empty);
                enabled = true;
            }
            return "{\"ok\":true}";
        }

        internal static void Reset()
        {
            lock (gate)
            {
                enabled = accepted = refused = sending = halted = false;
                Forget();
                seen.Clear();
                failures = 0;
            }
        }

        // The choice that the player gave to BlaziumAnalytics.SetConsent. Only a clear yes to "errors" counts.
        internal static void Consent(string choicesJson, string answer)
        {
            string raw = (choicesJson ?? string.Empty).Trim();
            string errors = raw == "false" ? raw : BlaziumWebHost.IsObject(raw) ? BlaziumJson.Field(raw, "errors") : string.Empty;
            lock (gate)
            {
                if (errors == "false")
                {
                    refused = true;
                    accepted = false;
                    Forget();
                }
                else if (errors == "true" && BlaziumJson.Field(answer, "code") != "BAD_REQUEST")
                {
                    accepted = true;
                    refused = false;
                }
            }
        }

        internal static void Forget()
        {
            lock (gate)
            {
                waiting = new Dictionary<string, Waiting>();
                batch = string.Empty;
                nextSend = 0;
            }
        }

        internal static void Add(string message, string stack)
        {
            lock (gate)
            {
                if (!enabled || halted || !Allowed)
                {
                    return;
                }
                string type;
                string text;
                Split(message, out type, out text);
                string frames = Frames(stack);
                string key = type + frames;
                long now = BlaziumEventSender.Now();
                Waiting known;
                if (waiting.TryGetValue(key, out known))
                {
                    known.Count = Math.Min(known.Count + 1, 1000000);
                    known.Time = now;
                    return;
                }
                bool first = !seen.Contains(key);
                if (waiting.Count >= MaxWaiting || (first && seen.Count >= MaxInRun))
                {
                    return;
                }
                seen.Add(key);
                known = new Waiting();
                known.Json = "\"type\":" + S(type) + ",\"message\":" + S(text) + (frames.Length > 0 ? ",\"stack\":[" + frames + "]" : ",\"function\":\"(no stack trace)\"");
                known.Count = 1;
                known.First = first;
                known.Time = now;
                waiting[key] = known;
                if (nextSend == 0)
                {
                    nextSend = BlaziumEventSender.Running() + SendAfterSeconds;
                }
            }
        }

        // The choice of this run, or a yes from an earlier start where the package keeps it.
        private static bool Allowed
        {
            get { return !refused && (accepted || BlaziumAnalytics.SavedErrorsChoice); }
        }

        internal static void Tick(bool now = false)
        {
            lock (gate)
            {
                if (!enabled || sending || halted || !Allowed || (batch.Length == 0 && waiting.Count == 0))
                {
                    return;
                }
                long time = BlaziumEventSender.Running();
                if (time < nextSend && !(now && failures == 0))
                {
                    return;
                }
                if (batch.Length == 0)
                {
                    batch = Batch();
                }
                sending = true;
                nextSend = time + SendEverySeconds;
            }
            BlaziumApi.Pump(Send(batch));
        }

        private static IEnumerator Send(string body)
        {
            BlaziumSapiResult result = new BlaziumSapiResult();
            try
            {
                BlaziumSapiRequest request = new BlaziumSapiRequest();
                request.Url = url;
                request.Headers["Content-Type"] = "application/json";
                request.Headers["X-App-Id"] = game;
                request.Headers["X-Build-Id"] = build;
                request.Body = body;
                yield return transport.Send(request, result);
            }
            finally
            {
                Done(body, result);
            }
        }

        private static void Done(string body, BlaziumSapiResult result)
        {
            lock (gate)
            {
                sending = false;
                // The sign-in page of a hotel network also answers 200, but without a count.
                bool read = result.Status >= 200 && result.Status < 300 && BlaziumJson.Field(result.Body, "count").Length > 0;
                if (!read && (result.Status < 400 || result.Status == 408 || result.Status == 429 || result.Status >= 500))
                {
                    int seconds;
                    failures++;
                    if (!int.TryParse((result.RetryAfter ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds <= 0)
                    {
                        seconds = Math.Min(600, SendEverySeconds << Math.Min(failures, 5));
                    }
                    nextSend = BlaziumEventSender.Running() + Math.Min(seconds, 24 * 3600);
                    return;
                }
                failures = 0;
                // The player may have refused in the meantime, and then something else waits.
                if (batch == body)
                {
                    batch = string.Empty;
                }
                // An unknown game or build, or reports that are off. Nothing more is sent in this run.
                if (result.Status == 401 || result.Status == 403 || result.Status == 404)
                {
                    halted = true;
                    Forget();
                }
            }
        }

        private static string Batch()
        {
            StringBuilder body = new StringBuilder("{\"id\":\"" + BlaziumEventSender.NewId() + "\"," + head + ",\"errors\":[");
            Dictionary<string, Waiting> rest = new Dictionary<string, Waiting>();
            int count = 0;
            foreach (KeyValuePair<string, Waiting> error in waiting)
            {
                if (count > 0 && body.Length + error.Value.Json.Length > MaxBatchChars)
                {
                    rest[error.Key] = error.Value;
                    continue;
                }
                body.Append(count++ > 0 ? ",{" : "{").Append(error.Value.Json);
                body.Append(",\"count\":").Append(error.Value.Count.ToString(CultureInfo.InvariantCulture));
                body.Append(",\"first_in_run\":").Append(error.Value.First ? "true" : "false");
                body.Append(",\"time\":").Append(error.Value.Time.ToString(CultureInfo.InvariantCulture)).Append('}');
            }
            waiting = rest;
            return body.Append("]}").ToString();
        }

        // Unity writes "NullReferenceException: Object reference not set ...".
        internal static void Split(string message, out string type, out string text)
        {
            message = message ?? string.Empty;
            int colon = message.IndexOf(": ", StringComparison.Ordinal);
            type = (colon < 0 ? message : message.Substring(0, colon)).Trim();
            text = colon < 0 ? string.Empty : message.Substring(colon + 2);
            if (!typeName.IsMatch(type))
            {
                type = "Exception";
                text = message;
            }
            text = BlaziumEventSender.Cut(text.Trim(), 500);
        }

        // The frames as JSON, the newest call first. A file outside the project is left out, because its
        // path can hold the name of a person.
        internal static string Frames(string stack)
        {
            StringBuilder frames = new StringBuilder();
            int count = 0;
            foreach (string raw in (stack ?? string.Empty).Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("at ", StringComparison.Ordinal))
                {
                    line = line.Substring(3);
                }
                int open = line.IndexOf('(');
                if (open <= 0 || line.StartsWith("---", StringComparison.Ordinal) || line.StartsWith("Rethrow as ", StringComparison.Ordinal))
                {
                    continue;
                }
                string function = line.Substring(0, open).Trim();
                string file = string.Empty;
                string number = "0";
                Match found = place.Match(line);
                if (found.Success)
                {
                    file = InProject(found.Groups["file"].Value);
                    number = found.Groups["line"].Value;
                }
                int n;
                if (file.Length == 0 || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out n))
                {
                    n = 0;
                }
                frames.Append(count > 0 ? ",{" : "{");
                if (file.Length > 0)
                {
                    frames.Append("\"file\":" + S(BlaziumEventSender.Cut(file, 255)) + ",\"line\":" + n.ToString(CultureInfo.InvariantCulture) + ",");
                }
                frames.Append("\"function\":" + S(BlaziumEventSender.Cut(function, 128)) + ",\"language\":\"C#\"}");
                if (++count == MaxFrames)
                {
                    break;
                }
            }
            return frames.ToString();
        }

        private static string InProject(string path)
        {
            path = path.Trim().Replace('\\', '/');
            foreach (string folder in new[] { "Assets/", "Packages/", "Library/PackageCache/" })
            {
                int at = path.StartsWith(folder, StringComparison.Ordinal) ? 0 : path.LastIndexOf("/" + folder, StringComparison.Ordinal) + 1;
                if (at > 0 || path.StartsWith(folder, StringComparison.Ordinal))
                {
                    return "res://" + path.Substring(at);
                }
            }
            return string.Empty;
        }

        private static string S(string value)
        {
            return "\"" + BlaziumWebHost.Q(value) + "\"";
        }
    }
}
