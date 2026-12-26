using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Blazium.Games
{
    // Numbers that the game measures itself, such as shots fired or a loading time. They are added up on the
    // device and sent every 5 minutes, and the Metrics page of the game compares them between builds.
    // Off until the game calls Enable. Nothing is kept or sent before the player accepted "performance" with
    // BlaziumAnalytics.SetConsent. It does nothing in a browser.
    public static class BlaziumMetrics
    {
        internal const int WindowSeconds = 300;
        internal const int MaxSeries = 200;
        internal const int MaxWaiting = 1000;
        internal const int MaxBatch = 200;
        internal const int MaxBatchChars = 120 * 1024; // at most 4 bytes for each, and the service reads 512 KiB
        private const int MaxWindowSeconds = 3600;
        private const int MaxAge = 7 * 24 * 3600;
        private const int MaxAttributes = 8;
        private const double MaxValue = 1e15;
        private const long MaxSamples = 1000000000;
        private const int RetrySeconds = 30;

        private sealed class Series
        {
            public string Head; // everything but the numbers
            public string Type;
            public long Start;
            public long Count;
            public double Sum;
            public double Min;
            public double Max;
            public SortedDictionary<int, long> Buckets = new SortedDictionary<int, long>();
        }

        private sealed class Window
        {
            public string Build;
            public long Saved;
            public string Json;
        }

        private static readonly Regex nameRule = new Regex(@"^[a-z][a-z0-9_.]{0,63}\z");
        private static readonly Regex unitRule = new Regex(@"^[a-z0-9%/_]{1,24}\z");
        private static readonly Regex keyRule = new Regex(@"^[a-z][a-z0-9_]{0,31}\z");
        private static readonly Regex numberRule = new Regex(@"^-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?\z");
        private static readonly object gate = new object(); // values can come from other threads

        private static Dictionary<string, Series> open = new Dictionary<string, Series>();
        private static List<Window> waiting = new List<Window>();
        private static readonly Dictionary<string, string> kinds = new Dictionary<string, string>();
        private static readonly HashSet<string> warned = new HashSet<string>();
        private static SortedDictionary<string, string> shared = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private static IBlaziumSapiTransport transport;
        private static Action<string> warn;
        private static string folder = string.Empty;
        private static string url = string.Empty;
        private static string game = string.Empty;
        private static string build = string.Empty;
        private static string head = string.Empty;
        private static string session = string.Empty;
        private static string scene = string.Empty;
        private static bool enabled;
        private static bool loaded;
        private static bool accepted;
        private static bool refused;
        private static bool sending;
        private static bool halted;
        private static long windowEnd;
        private static long nextSend;
        private static int failures;

        // Call it once at the start of the game, after BlaziumAnalytics.Configure or with the two ids.
        public static string Enable(string gameUid = "", string buildId = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Fail("NOT_SUPPORTED", "metrics are not sent from a browser game");
#elif UNITY_2021_3_OR_NEWER
            Dictionary<string, string> device = BlaziumUnityDevice.Fields();
#if UNITY_EDITOR
            bool editor = true;
#else
            bool editor = false;
#endif
            string answer = Start(gameUid, buildId, BlaziumPlayerSession.DefaultApiBase, new BlaziumUnityTransport(), UnityEngine.Application.persistentDataPath, device["os"], device["arch"], editor, UnityEngine.Debug.isDebugBuild, UnityEngine.Debug.LogWarning);
            if (BlaziumWebHost.Ok(answer))
            {
                UnityEngine.Application.quitting -= Save;
                UnityEngine.Application.quitting += Save;
            }
            return answer;
#else
            return BlaziumWebHost.Fail("NOT_SUPPORTED", "metrics are sent from Unity 2021.3 or newer");
#endif
        }

        // Stops the metrics and deletes what waits.
        public static void Disable()
        {
#if UNITY_2021_3_OR_NEWER
            UnityEngine.Application.quitting -= Save;
#endif
            lock (gate)
            {
                Forget();
                enabled = false;
            }
        }

        // Adds to a number that only goes up, such as shots fired.
        // False when the value is not counted, for example without the player's yes.
        public static bool Count(string name, double value = 1, string unit = "count", string attributesJson = "")
        {
            return Add(name, "counter", value, unit, attributesJson);
        }

        // Records a level that goes up and down, such as enemies alive.
        public static bool Gauge(string name, double value, string unit = "count", string attributesJson = "")
        {
            return Add(name, "gauge", value, unit, attributesJson);
        }

        // Records a value you want percentiles of, such as a loading time in "ms".
        public static bool Distribution(string name, double value, string unit, string attributesJson = "")
        {
            return Add(name, "distribution", value, unit, attributesJson);
        }

        // Attributes for every value from now on, such as {"difficulty":"hard"}. Use a few fixed values and nothing
        // about a person. An attribute of the value itself wins. An empty object removes them.
        public static bool SetAttributes(string attributesJson)
        {
            SortedDictionary<string, string> labels = new SortedDictionary<string, string>(StringComparer.Ordinal);
            string problem = Read(attributesJson, labels);
            if (problem.Length == 0 && labels.Count > MaxAttributes)
            {
                problem = "there are more than 8 attributes";
            }
            lock (gate)
            {
                if (problem.Length > 0)
                {
                    Warn(problem);
                    return false;
                }
                shared = labels;
            }
            return true;
        }

        // Sends what was measured until now, without waiting for the end of the 5 minutes.
        public static void Flush()
        {
            lock (gate)
            {
                windowEnd = 0;
            }
            Tick(true);
        }

        internal static string Start(string gameUid, string buildId, string apiBase, IBlaziumSapiTransport http, string path, string os, string arch, bool editor, bool debugBuild, Action<string> log)
        {
            string g = ((string.IsNullOrEmpty(gameUid) ? BlaziumTestMode.GameUid : gameUid) ?? string.Empty).Trim();
            string b = ((string.IsNullOrEmpty(buildId) ? BlaziumTestMode.BuildId : buildId) ?? string.Empty).Trim();
            if (g.Length == 0 || b.Length == 0)
            {
                return BlaziumWebHost.BadRequest("the game uid and the build id are needed");
            }
            lock (gate)
            {
                game = g;
                build = b;
                url = apiBase + "/public/metrics";
                transport = http;
                folder = path;
                warn = log;
                session = BlaziumEventSender.NewId();
                head = "\"os\":" + S(os) + ",\"arch\":" + S(arch) + ",\"channel\":\"stable\"" + (editor ? ",\"editor\":true" : string.Empty) + (debugBuild ? ",\"debug_build\":true" : string.Empty);
                windowEnd = BlaziumEventSender.Running() + WindowSeconds;
                enabled = true;
                if (refused)
                {
                    Forget();
                }
            }
            return "{\"ok\":true}";
        }

        internal static void Reset()
        {
            lock (gate)
            {
                enabled = loaded = accepted = refused = sending = halted = false;
                open.Clear();
                waiting.Clear();
                kinds.Clear();
                warned.Clear();
                shared.Clear();
                scene = string.Empty;
                nextSend = 0;
                failures = 0;
            }
        }

        // The choice that the player gave to BlaziumAnalytics.SetConsent. Only a clear yes to "performance" counts.
        internal static void Consent(string choicesJson, string answer)
        {
            string raw = (choicesJson ?? string.Empty).Trim();
            string choice = raw == "false" ? raw : BlaziumWebHost.IsObject(raw) ? BlaziumJson.Field(raw, "performance") : string.Empty;
            lock (gate)
            {
                if (choice == "false")
                {
                    refused = true;
                    accepted = false;
                    Forget();
                }
                else if (choice == "true" && BlaziumJson.Field(answer, "code") != "BAD_REQUEST")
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
                open.Clear();
                waiting = new List<Window>();
                Delete();
            }
        }

        // The choice of this run, or a yes from an earlier start where the package keeps it.
        private static bool Allowed
        {
            get { return !refused && !halted && (accepted || BlaziumAnalytics.SavedPerformanceChoice); }
        }

        private static bool Add(string name, string type, double value, string unit, string attributesJson)
        {
            lock (gate)
            {
                if (!enabled || !Allowed)
                {
                    return false;
                }
                name = name ?? string.Empty;
                unit = unit ?? string.Empty;
                SortedDictionary<string, string> labels = new SortedDictionary<string, string>(shared, StringComparer.Ordinal);
                string kind = type + " in " + unit;
                string known;
                string problem;
                if (!nameRule.IsMatch(name))
                {
                    problem = "a name starts with a letter and has only a-z, 0-9, dots and _";
                }
                else if (!unitRule.IsMatch(unit))
                {
                    problem = "a unit has 1 to 24 characters such as ms, bytes or count";
                }
                else if (double.IsNaN(value) || Math.Abs(value) > MaxValue)
                {
                    problem = "the value is not an ordinary number";
                }
                else if (type != "gauge" && value < 0)
                {
                    problem = "only Gauge takes a value below zero";
                }
                else if (kinds.TryGetValue(name, out known) && known != kind)
                {
                    problem = "it is already a " + known + ", so it cannot be a " + kind;
                }
                else
                {
                    problem = Read(attributesJson, labels);
                }
                if (problem.Length == 0 && labels.Count > MaxAttributes)
                {
                    problem = "there are more than 8 attributes";
                }
                if (problem.Length > 0)
                {
                    Warn(name + ": " + problem);
                    return false;
                }
                StringBuilder attributes = new StringBuilder("{");
                foreach (KeyValuePair<string, string> label in labels)
                {
                    attributes.Append(attributes.Length > 1 ? "," : string.Empty).Append(S(label.Key)).Append(':').Append(label.Value);
                }
                string about = "\"name\":" + S(name) + ",\"type\":" + S(type) + ",\"unit\":" + S(unit) + ",\"scene\":" + S(scene) + ",\"attributes\":" + attributes + "}";
                Series row;
                if (!open.TryGetValue(about, out row))
                {
                    if (open.Count >= MaxSeries)
                    {
                        Warn(name + ": there are too many different attribute values, so some are left out");
                        return false;
                    }
                    row = new Series();
                    row.Head = about;
                    row.Type = type;
                    row.Start = BlaziumEventSender.Now();
                    row.Min = row.Max = value;
                    open[about] = row;
                }
                kinds[name] = kind;
                if (row.Count >= MaxSamples || Math.Abs(row.Sum + value) > MaxValue)
                {
                    return false;
                }
                row.Count++;
                row.Sum += value;
                row.Min = Math.Min(row.Min, value);
                row.Max = Math.Max(row.Max, value);
                if (type == "distribution")
                {
                    int bucket = Bucket(value);
                    long count;
                    row.Buckets.TryGetValue(bucket, out count);
                    row.Buckets[bucket] = count + 1;
                }
                return true;
            }
        }

        // The service uses the same buckets for every game, so that windows can be added together.
        internal static int Bucket(double value)
        {
            if (value <= Math.Pow(2, -10))
            {
                return 0;
            }
            if (value > Math.Pow(2, 40))
            {
                return 401;
            }
            int i = Math.Max(1, Math.Min(400, (int)Math.Ceiling(8 * Math.Log(value, 2)) + 80));
            // The logarithm can round a value on a bound to the wrong side.
            if (value <= Math.Pow(2, (i - 81) / 8.0))
            {
                return i - 1;
            }
            return value > Math.Pow(2, (i - 80) / 8.0) ? i + 1 : i;
        }

        private static string Read(string attributesJson, SortedDictionary<string, string> labels)
        {
            if (BlaziumWebHost.NoFields(attributesJson))
            {
                return string.Empty;
            }
            Dictionary<string, string> fields = new Dictionary<string, string>();
            if (!BlaziumEventSender.Split(attributesJson, fields))
            {
                return "attributes must be a JSON object";
            }
            foreach (KeyValuePair<string, string> field in fields)
            {
                if (!keyRule.IsMatch(field.Key))
                {
                    return "an attribute name starts with a letter and has only a-z, 0-9 and _";
                }
                // Written again, because one wrong character would spoil the whole request.
                string value = field.Value;
                double number;
                if (value[0] == '"')
                {
                    value = S(BlaziumJson.Field("{\"v\":" + value + "}", "v"));
                }
                else if (value != "true" && value != "false" && !(numberRule.IsMatch(value) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !double.IsInfinity(number)))
                {
                    return "an attribute is text, a number, true or false";
                }
                labels[field.Key] = value;
            }
            return string.Empty;
        }

        // Says each problem once, because a value can come in every frame.
        private static void Warn(string text)
        {
            if (warn != null && warned.Count < 50 && warned.Add(text))
            {
                warn("[Blazium] Metric " + text + ".");
            }
        }

        // Turns what was added up so far into windows that wait to be sent.
        private static void Close()
        {
            windowEnd = BlaziumEventSender.Running() + WindowSeconds;
            long now = BlaziumEventSender.Now();
            foreach (Series row in open.Values)
            {
                if (row.Count == 0)
                {
                    continue;
                }
                StringBuilder json = new StringBuilder("{\"id\":\"" + BlaziumEventSender.NewId() + "\",\"session_id\":\"" + session + "\"," + row.Head);
                // The clock can jump, and a computer can sleep.
                json.Append(",\"start\":").Append(N(row.Start)).Append(",\"end\":").Append(N(Math.Max(row.Start, Math.Min(now, row.Start + MaxWindowSeconds))));
                json.Append(",\"count\":").Append(N(row.Count)).Append(",\"sum\":").Append(D(row.Sum)).Append(",\"min\":").Append(D(row.Min)).Append(",\"max\":").Append(D(row.Max));
                if (row.Type == "distribution")
                {
                    json.Append(",\"buckets\":[");
                    string comma = string.Empty;
                    foreach (KeyValuePair<int, long> bucket in row.Buckets)
                    {
                        json.Append(comma).Append('[').Append(N(bucket.Key)).Append(',').Append(N(bucket.Value)).Append(']');
                        comma = ",";
                    }
                    json.Append(']');
                }
                Window window = new Window();
                window.Build = build;
                window.Saved = now;
                window.Json = json.Append('}').ToString();
                waiting.Add(window);
            }
            open.Clear();
            Trim();
        }

        private static void Trim()
        {
            if (waiting.Count > MaxWaiting)
            {
                waiting.RemoveRange(0, waiting.Count - MaxWaiting);
            }
        }

        // BlaziumAnalytics.Tick calls it each frame.
        internal static void Tick(bool now = false)
        {
            string body;
            string sentBuild;
            List<Window> batch;
            lock (gate)
            {
                if (!enabled || !Allowed)
                {
                    return;
                }
#if UNITY_2021_3_OR_NEWER
                scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? string.Empty;
#endif
                Load();
                long time = BlaziumEventSender.Running();
                if (time >= windowEnd)
                {
                    bool any = open.Count > 0;
                    Close();
                    if (any)
                    {
                        Write();
                    }
                }
                if (sending || waiting.Count == 0 || (time < nextSend && !(now && failures == 0)))
                {
                    return;
                }
                batch = new List<Window>();
                sentBuild = waiting[0].Build;
                string install = BlaziumAnalytics.InstallId;
                StringBuilder json = new StringBuilder("{" + head + (install.Length > 0 ? ",\"install_id\":\"" + install + "\"" : string.Empty) + ",\"windows\":[");
                foreach (Window window in waiting)
                {
                    if (window.Build != sentBuild || batch.Count >= MaxBatch || (batch.Count > 0 && json.Length + window.Json.Length > MaxBatchChars))
                    {
                        continue;
                    }
                    json.Append(batch.Count > 0 ? "," : string.Empty).Append(window.Json);
                    batch.Add(window);
                }
                body = json.Append("]}").ToString();
                sending = true;
            }
            BlaziumApi.Pump(Send(body, sentBuild, batch));
        }

        // The app goes to the background: some systems end it there without a word.
        internal static void Paused()
        {
            lock (gate)
            {
                windowEnd = 0;
            }
            Tick(true);
        }

        internal static void Save()
        {
            lock (gate)
            {
                if (enabled && Allowed)
                {
                    Load();
                    Close();
                    Write();
                }
            }
        }

        private static IEnumerator Send(string body, string sentBuild, List<Window> batch)
        {
            BlaziumSapiResult result = new BlaziumSapiResult();
            try
            {
                BlaziumSapiRequest request = new BlaziumSapiRequest();
                request.Url = url;
                request.Headers["Content-Type"] = "application/json";
                request.Headers["X-App-Id"] = game;
                request.Headers["X-Build-Id"] = sentBuild;
                request.Body = body;
                yield return transport.Send(request, result);
            }
            finally
            {
                Done(batch, result);
            }
        }

        private static void Done(List<Window> batch, BlaziumSapiResult result)
        {
            lock (gate)
            {
                sending = false;
                // The sign-in page of a hotel network also answers 200, but without a count.
                bool read = result.Status >= 200 && result.Status < 300 && BlaziumJson.Field(result.Body, "count").Length > 0;
                if (!read && (result.Status < 400 || result.Status == 408 || result.Status == 425 || result.Status == 429 || result.Status >= 500))
                {
                    int seconds;
                    failures++;
                    if (!int.TryParse((result.RetryAfter ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds <= 0)
                    {
                        seconds = Math.Min(1800, RetrySeconds << Math.Min(failures, 6));
                    }
                    nextSend = BlaziumEventSender.Running() + Math.Min(seconds, 24 * 3600);
                    return;
                }
                failures = 0;
                nextSend = BlaziumEventSender.Running() + 1;
                // School projects and the sessions of children are never measured. Nothing more is sent in this run.
                if (result.Status == 403)
                {
                    halted = true;
                    Forget();
                    return;
                }
                HashSet<Window> sent = new HashSet<Window>(batch);
                waiting.RemoveAll(sent.Contains);
                Write();
                if (!read)
                {
                    Warn("batch was refused with " + N(result.Status) + ": " + BlaziumJson.Field(result.Body, "message"));
                }
            }
        }

        // One line for each window: game, build, time and the window. They are read again only after the player's yes.
        private static string File
        {
            get { return folder.Length == 0 ? string.Empty : Path.Combine(folder, "blazium-metrics.txt"); }
        }

        private static void Load()
        {
            if (loaded)
            {
                return;
            }
            loaded = true;
            try
            {
                if (File.Length == 0 || !System.IO.File.Exists(File))
                {
                    return;
                }
                long oldest = BlaziumEventSender.Now() - MaxAge;
                List<Window> old = new List<Window>();
                foreach (string line in System.IO.File.ReadAllLines(File))
                {
                    string[] part = line.Split('\t');
                    long saved;
                    if (part.Length == 4 && part[0] == game && long.TryParse(part[2], NumberStyles.None, CultureInfo.InvariantCulture, out saved) && saved > oldest && part[1].Length > 0 && BlaziumWebHost.IsObject(part[3]))
                    {
                        Window window = new Window();
                        window.Build = part[1];
                        window.Saved = saved;
                        window.Json = part[3];
                        old.Add(window);
                    }
                }
                waiting.InsertRange(0, old);
                Trim();
            }
            catch (Exception)
            {
                // Without the file only the windows of an earlier run are missing.
            }
        }

        private static void Write()
        {
            if (waiting.Count == 0)
            {
                Delete();
                return;
            }
            StringBuilder text = new StringBuilder();
            foreach (Window window in waiting)
            {
                text.Append(game).Append('\t').Append(window.Build).Append('\t').Append(N(window.Saved)).Append('\t').Append(window.Json).Append('\n');
            }
            try
            {
                if (File.Length > 0)
                {
                    System.IO.File.WriteAllText(File, text.ToString());
                }
            }
            catch (Exception)
            {
                // A full disk: the windows stay in memory.
            }
        }

        private static void Delete()
        {
            try
            {
                if (File.Length > 0)
                {
                    System.IO.File.Delete(File);
                }
            }
            catch (Exception)
            {
                Warn("file could not be deleted");
            }
        }

        private static string S(string value)
        {
            return "\"" + BlaziumWebHost.Q(value) + "\"";
        }

        private static string N(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string D(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
