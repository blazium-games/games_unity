using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Blazium.Games
{
    // Sends analytics events on platforms without the Blazium library: Android, iOS, tvOS and macOS.
    // Same rules as the library: every event but session_alive is on disk before it is sent, a failed batch is sent again,
    // and a refusal deletes what waits together with the random install id. Use it from the main thread.
    internal sealed partial class BlaziumEventSender
    {
        internal const string SdkVersion = "2.6.0"; // the release writes its own version here

        internal const int MaxEventBytes = 4096;
        internal const int MaxFields = 32;
        internal const int MaxBatch = 100;
        internal const int MaxRequestBytes = 256 * 1024;
        internal const long MaxAge = 7 * 24 * 3600;
        private const int SendAtEvents = 50;
        private const int SendEverySeconds = 30;
        private const int NewSessionAfterSeconds = 1800;
        private const int AliveEverySeconds = 60;
        internal const int MaxText = 999;
        // A line of the queue whose play session the player agreed to. Only the event inside it is sent, and a
        // field of the game can never look like it.
        private const string AgreedLine = "{\"agreed\":";
        private const string NoConsent = "{\"ok\":true,\"queued\":false,\"reason\":\"consent_required\"}";

        internal static int MaxQueueBytes = 5 * 1024 * 1024;
        internal static Func<long> Now = delegate { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; };
        private static readonly Stopwatch running = Stopwatch.StartNew();
        // Does not jump when the player changes the date.
        internal static Func<long> Running = delegate { return running.ElapsedMilliseconds / 1000; };

        private sealed class Entry
        {
            public string Name;
            public string Id;
            public string Json;
            public int Bytes; // on disk
            public bool Agreed; // the player agreed to a record of this play session

            public string Line { get { return Agreed ? AgreedLine + Json + "}" : Json; } }
        }

        private readonly string game;
        private readonly string build;
        private readonly string dir;
        private readonly bool requireConsent;
        private readonly bool debugBuild;
        private readonly string apiBase;
        private readonly IBlaziumSapiTransport transport;
        private readonly Dictionary<string, string> device;
        private readonly Action<string> warn;

        private bool decided;
        private bool crashes = true;
        private bool errors = true;
        private bool performance = true;
        private bool usage = true;
        private bool usageAnswered; // the player chose it, and not a setting of the game
        private int consentText; // the number of the words that the player read before the yes to usage

        private string installId = string.Empty;
        private string sessionId = string.Empty;
        private bool sessionActive;
        private long sessionStarted;
        private bool sessionAgreed; // of the running session
        private int sessionErrors;
        private long nextAlive;
        private string scene = string.Empty;
        private long lastSaved;
        private long pausedAt;
        private bool booted;
        private long sessionCount;
        private long playedSeconds;
        private string openSession = string.Empty; // of an earlier run that did not end
        private long openStarted;
        private long openSeen;
        private bool openAgreed;
        private readonly Dictionary<string, long> attempts = new Dictionary<string, long>();
        // Install ids whose data the service must still delete.
        private readonly List<string> toDelete = new List<string>();

        private readonly Dictionary<string, string> globals = new Dictionary<string, string>();
        private readonly Dictionary<string, string> groups = new Dictionary<string, string>();

        private List<Entry> queue = new List<Entry>();
        private int queueBytes;
        private bool sending;
        private long lastSend;
        private long nextTry;
        private int failures;
        private int batchLimit = MaxBatch;
        private string halted = string.Empty;

        internal BlaziumEventSender(string gameUid, string buildId, string folder, bool requireConsent, bool debugBuild, string apiBase,
            IBlaziumSapiTransport transport, Dictionary<string, string> device, Action<string> warn)
        {
            game = gameUid;
            build = buildId;
            dir = Path.Combine(folder, "blazium-events", Safe(gameUid));
            this.requireConsent = requireConsent;
            this.debugBuild = debugBuild;
            this.apiBase = apiBase;
            this.transport = transport;
            this.device = device;
            this.warn = warn;
            Load();
            LoadConfig();
            lastSend = Running();
        }

        internal int Waiting { get { return queue.Count; } }
        internal string InstallId { get { return installId; } }
        // The play session, only when the player said yes to usage events.
        internal bool SessionAgreed { get { return usage && usageAnswered; } }
        internal string AgreedSession { get { return SessionAgreed && sessionActive ? sessionId : string.Empty; } }

        private bool UsageAllowed { get { return usage && (decided || !requireConsent); } }
        private bool PlaySessionsAgreed { get { return SessionAgreed && consentText >= BlaziumAnalytics.PlaySessionText; } }
        private bool AliveDue
        {
            get { return sessionActive && pausedAt == 0 && sessionAgreed && PlaySessionsAgreed && Running() >= nextAlive; }
        }
        internal bool ErrorsAccepted { get { return errors && decided; } }
        internal bool PerformanceAccepted { get { return performance && decided; } }
        private bool ErrorsAllowed { get { return errors && (decided || !requireConsent); } }

        internal string Record(string name, string fieldsJson)
        {
            if (!ValidName(name))
            {
                return Bad("event names start with a-z and use a-z, 0-9, _, . and -, at most 64 characters");
            }
            Dictionary<string, string> fields = new Dictionary<string, string>();
            if (!BlaziumWebHost.NoFields(fieldsJson) && !Split(fieldsJson, fields))
            {
                return Bad("fields must be a JSON object of simple values");
            }
            string refused = Check(name, fields);
            if (refused.Length > 0)
            {
                return Bad(refused);
            }
            if (!(name == "error_event" ? ErrorsAllowed : UsageAllowed))
            {
                return NoConsent;
            }
            string level;
            if (UsageAllowed && name.StartsWith("level_", StringComparison.Ordinal) && fields.TryGetValue("level", out level) && !fields.ContainsKey("attempt"))
            {
                long attempt;
                attempts.TryGetValue(level, out attempt);
                if (name == "level_start")
                {
                    attempts[level] = ++attempt;
                    SaveState();
                }
                if (attempt > 0)
                {
                    fields["attempt"] = N(attempt);
                }
            }
            return Add(name, fields, string.Empty, 0, true);
        }

        internal string StartSession()
        {
            if (!UsageAllowed)
            {
                return NoConsent;
            }
            if (sessionActive)
            {
                return "{\"ok\":true,\"session_id\":\"" + sessionId + "\",\"already_active\":true}";
            }
            EnsureInstallId();
            RecoverSession();
            sessionId = NewId();
            sessionActive = true;
            sessionStarted = Now();
            sessionAgreed = PlaySessionsAgreed;
            sessionErrors = 0;
            nextAlive = Running() + AliveEverySeconds;
            pausedAt = 0;
            sessionCount++;
            SaveState();
            Dictionary<string, string> fields = new Dictionary<string, string>();
            fields["session_count"] = N(sessionCount);
            string answer = Add("session_start", fields, sessionId, 0, false);
            if (!booted)
            {
                booted = true;
                Add("boot_ok", new Dictionary<string, string>(), sessionId, 0, false);
            }
            return answer;
        }

        internal string EndSession()
        {
            if (!UsageAllowed)
            {
                return NoConsent;
            }
            return sessionActive ? EndSessionAt(Now()) : "{\"ok\":true,\"queued\":false,\"reason\":\"no_session\"}";
        }

        private string EndSessionAt(long at)
        {
            long seconds = Seconds(sessionStarted, at);
            playedSeconds += seconds;
            sessionActive = false;
            SaveState();
            return Add("session_end", SessionEnd(seconds, "clean"), sessionId, at, false, sessionAgreed);
        }

        // Call it when the app goes to the background. The rest may never run again, so everything is on disk.
        internal void Pause()
        {
            if (sessionActive && pausedAt == 0)
            {
                pausedAt = Now();
                SaveState();
            }
            Flush();
        }

        // After 30 minutes away a new session begins, and the old one ended when the app was left.
        internal void Resume()
        {
            long left = pausedAt;
            pausedAt = 0;
            if (left > 0 && sessionActive && UsageAllowed && Now() - left >= NewSessionAfterSeconds)
            {
                EndSessionAt(left);
                StartSession();
            }
        }

        // Call it each frame. It sends when enough waits or enough time has passed.
        internal void Tick()
        {
            ConfigTick();
            long now = Running();
            if (sessionActive && pausedAt == 0 && now - lastSaved >= 60)
            {
                SaveState();
            }
            if (sending || now < nextTry)
            {
                return;
            }
            if (toDelete.Count > 0 || (halted.Length == 0 && (AliveDue || (queue.Count > 0 && (queue.Count >= SendAtEvents || now - lastSend >= SendEverySeconds)))))
            {
                BlaziumApi.Pump(Send());
            }
        }

        internal string Flush()
        {
            if (halted.Length > 0)
            {
                return BlaziumWebHost.Fail("REPORTING_OFF", halted);
            }
            int waiting = queue.Count;
            if (!sending && waiting > 0 && Running() >= nextTry)
            {
                BlaziumApi.Pump(Send());
            }
            return "{\"ok\":true,\"queued\":" + waiting.ToString(CultureInfo.InvariantCulture) + "}";
        }

        internal string SetGlobalFields(string fieldsJson)
        {
            string raw = (fieldsJson ?? string.Empty).Trim();
            if (raw.Length == 0 || raw == "null" || raw == "{}")
            {
                globals.Clear();
                return "{\"ok\":true,\"count\":0}";
            }
            Dictionary<string, string> fields = new Dictionary<string, string>();
            if (!Split(raw, fields))
            {
                return Bad("fields must be a JSON object of simple values");
            }
            foreach (KeyValuePair<string, string> field in fields)
            {
                if (field.Value == "null" || field.Value == "\"\"")
                {
                    globals.Remove(field.Key);
                }
                else
                {
                    globals[field.Key] = field.Value;
                }
            }
            return "{\"ok\":true,\"count\":" + globals.Count.ToString(CultureInfo.InvariantCulture) + "}";
        }

        internal string SetPlayerGroup(string group, string value)
        {
            if (string.IsNullOrEmpty(group) || group.Length > 64)
            {
                return Bad("group must be 1 to 64 characters");
            }
            if (string.IsNullOrEmpty(value))
            {
                groups.Remove(group);
            }
            else
            {
                groups[group] = Text(Cut(value, 64));
            }
            return "{\"ok\":true}";
        }

        // The scene that the sign of life of a play session names.
        internal void SetScene(string name)
        {
            scene = name;
        }

        // text is the number of the approved words that the player read. 0 means that nobody knows them.
        internal string SetConsent(string choicesJson, int text = 0)
        {
            string raw = (choicesJson ?? string.Empty).Trim();
            Dictionary<string, string> choices = new Dictionary<string, string>();
            if (raw == "true")
            {
                choices["usage"] = "true";
            }
            else if (raw == "false")
            {
                choices["crashes"] = choices["errors"] = choices["performance"] = choices["usage"] = "false";
            }
            else if (raw.Length == 0 || !Split(raw, choices))
            {
                return Bad("choices must be true, false or a JSON object");
            }
            foreach (KeyValuePair<string, string> choice in choices)
            {
                if (choice.Key != "crashes" && choice.Key != "errors" && choice.Key != "performance" && choice.Key != "usage")
                {
                    return Bad("unknown consent choice; use crashes, errors, performance and usage");
                }
                if (choice.Value != "true" && choice.Value != "false")
                {
                    return Bad("consent choices must be booleans");
                }
            }
            string answer;
            choices.TryGetValue("usage", out answer);
            if (text != 0 && answer == null)
            {
                return Bad("an answer to a text needs the choice usage");
            }
            // The running session ends under the answer it began with, and a new one starts below.
            bool renew = sessionActive && text >= BlaziumAnalytics.PlaySessionText && answer == "true" && !PlaySessionsAgreed;
            if (renew)
            {
                EndSessionAt(Now());
            }
            if (answer != null)
            {
                // The same yes again, without a text, keeps the one that the player read.
                if (answer != "true" || !SessionAgreed)
                {
                    consentText = 0;
                }
                if (answer == "true" && text != 0)
                {
                    consentText = text;
                }
                usageAnswered = true;
            }
            if (!decided && requireConsent)
            {
                // Only what the player was asked about is allowed.
                crashes = errors = performance = usage = false;
            }
            Take(choices);
            decided = true;
            bool saved = Write("consent.json", Consent().TrimEnd('}') + ",\"usage_answered\":" + B(usageAnswered) + ",\"text\":" + N(consentText) + "}");
            if (!usage)
            {
                Forget();
            }
            else if (!errors)
            {
                Drop(delegate(Entry entry) { return entry.Name == "error_event"; });
            }
            if (!errors)
            {
                sessionErrors = 0;
            }
            if (usage)
            {
                EnsureInstallId();
            }
            if (renew)
            {
                StartSession();
            }
            if (!saved)
            {
                return BlaziumWebHost.Fail("NOT_SAVED", "the choice applies now but could not be saved for the next start");
            }
            return "{\"ok\":true,\"consent\":" + Consent() + ",\"has_install_id\":" + (installId.Length > 0 ? "true" : "false") + "}";
        }

        internal string ResetInstallId()
        {
            bool renew = sessionActive && sessionAgreed && PlaySessionsAgreed;
            Forget();
            if (UsageAllowed)
            {
                EnsureInstallId();
            }
            if (renew)
            {
                StartSession(); // a play session belongs to one installation
            }
            return "{\"ok\":true,\"has_install_id\":" + (installId.Length > 0 ? "true" : "false") + "}";
        }

        // Deletes everything here at once and asks the service to delete its part, again after a restart if needed.
        internal string DeleteMyData()
        {
            string id = installId;
            Forget();
            if (id.Length == 0)
            {
                return "{\"ok\":true,\"deleted_local\":true}";
            }
            toDelete.Add(id);
            SaveState();
            if (!sending)
            {
                BlaziumApi.Pump(Send());
            }
            return "{\"ok\":true,\"deleted_local\":true,\"remote_requested\":true}";
        }

        private void Forget()
        {
            ForgetTests();
            queue.Clear();
            queueBytes = 0;
            installId = string.Empty;
            sessionId = string.Empty;
            sessionActive = false;
            sessionAgreed = false;
            sessionStarted = 0;
            pausedAt = 0;
            sessionCount = 0;
            playedSeconds = 0;
            openSession = string.Empty;
            attempts.Clear();
            Delete("events.jsonl");
            if (toDelete.Count > 0)
            {
                SaveState();
            }
            else
            {
                Delete("state.json");
            }
        }

        private void RecoverSession()
        {
            if (openSession.Length == 0)
            {
                return;
            }
            string id = openSession;
            openSession = string.Empty;
            long now = Now();
            long seen = Math.Max(now - MaxAge + 24 * 3600, Math.Min(now, openSeen));
            long seconds = Seconds(openStarted, openSeen);
            playedSeconds += seconds;
            Add("session_end", SessionEnd(seconds, "recovered"), id, seen, false, openAgreed);
        }

        private Dictionary<string, string> SessionEnd(long seconds, string ending)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>();
            fields["seconds"] = N(seconds);
            fields["total_playtime_seconds"] = N(playedSeconds);
            fields["ending"] = Text(ending);
            return fields;
        }

        private string Add(string name, Dictionary<string, string> fields, string session, long at, bool withGlobals, bool ofAgreed = false)
        {
            if (halted.Length > 0)
            {
                return "{\"ok\":true,\"queued\":false,\"reason\":\"reporting_paused\"}";
            }
            if (UsageAllowed)
            {
                EnsureInstallId();
            }
            if (session.Length == 0)
            {
                if (sessionId.Length == 0)
                {
                    sessionId = NewId();
                }
                session = sessionId;
            }
            string id = NewId();
            List<string> pairs = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            Put(pairs, seen, "event", Text(name));
            Put(pairs, seen, "event_id", Text(id));
            Put(pairs, seen, "session_id", Text(session));
            Put(pairs, seen, "client_time", N(at > 0 ? at : Now()));
            Put(pairs, seen, "anonymous", "true");
            seen.Add("install_id");
            seen.Add("device_uid");
            if (UsageAllowed)
            {
                pairs.Add("\"install_id\":\"" + installId + "\"");
            }
            Put(pairs, seen, "build_id", Text(Cut(build, 64)));
            PutTests(pairs, seen);
            foreach (KeyValuePair<string, string> field in device)
            {
                Put(pairs, seen, field.Key, Text(field.Value));
            }
            int own = 0;
            foreach (KeyValuePair<string, string> field in fields)
            {
                own += field.Value != "null" && !seen.Contains(field.Key) ? 1 : 0;
            }
            if (pairs.Count + own > MaxFields)
            {
                return Bad("an event takes at most " + (MaxFields - pairs.Count) + " fields of your own");
            }
            foreach (KeyValuePair<string, string> field in fields)
            {
                if (field.Value != "null")
                {
                    Put(pairs, seen, field.Key, field.Value);
                }
            }
            if (withGlobals)
            {
                foreach (Dictionary<string, string> extra in new[] { globals, groups })
                {
                    foreach (KeyValuePair<string, string> field in extra)
                    {
                        if (pairs.Count < MaxFields)
                        {
                            Put(pairs, seen, field.Key, field.Value);
                        }
                    }
                }
            }
            Entry entry = new Entry();
            entry.Name = name;
            entry.Id = id;
            entry.Json = "{" + string.Join(",", pairs.ToArray()) + "}";
            if (Encoding.UTF8.GetByteCount(entry.Json) > MaxEventBytes)
            {
                return BlaziumWebHost.Fail("TOO_LARGE", "event is larger than 4 KiB");
            }
            entry.Agreed = (ofAgreed || (sessionActive && sessionAgreed)) && PlaySessionsAgreed;
            entry.Bytes = Encoding.UTF8.GetByteCount(entry.Line);
            if (entry.Agreed && name == "error_event")
            {
                sessionErrors++;
            }
            queue.Add(entry);
            queueBytes += entry.Bytes + 1;
            if (queueBytes > MaxQueueBytes)
            {
                MakeRoom();
                SaveQueue();
            }
            else
            {
                Append("events.jsonl", entry.Line + "\n");
            }
            return "{\"ok\":true,\"event_id\":\"" + id + "\",\"session_id\":\"" + session + "\",\"queued\":true,\"queue_size\":" + queue.Count.ToString(CultureInfo.InvariantCulture) + "}";
        }

        // Your own events go first, then those of the built-in calls, then sessions and purchases. Oldest first.
        private void MakeRoom()
        {
            int limit = MaxQueueBytes - MaxQueueBytes / 10; // so that the file is not written again for each event
            for (int tier = 1; tier <= 3 && queueBytes > limit; tier++)
            {
                int now = tier;
                Drop(delegate(Entry entry) { return queueBytes > limit && Tier(entry.Name) == now; }, false);
            }
        }

        private static int Tier(string name)
        {
            switch (name)
            {
                case "session_start": case "boot_ok": case "first_input": case "session_end": case "quit": case "crash": case "purchase":
                    return 3;
                case "level_start": case "level_complete": case "level_fail": case "currency_earned": case "currency_spent":
                case "item_acquired": case "item_used": case "match_start": case "match_end": case "tutorial_step": case "ad_event": case "error_event":
                    return 2;
                default:
                    return 1;
            }
        }

        private void Drop(Predicate<Entry> which, bool save = true)
        {
            List<Entry> kept = new List<Entry>(queue.Count);
            foreach (Entry entry in queue)
            {
                if (which(entry))
                {
                    queueBytes -= entry.Bytes + 1;
                }
                else
                {
                    kept.Add(entry);
                }
            }
            queue = kept;
            if (save)
            {
                SaveQueue();
            }
        }

        private IEnumerator Send()
        {
            if (sending)
            {
                yield break;
            }
            sending = true;
            try
            {
                while (toDelete.Count > 0)
                {
                    BlaziumSapiResult deleted = new BlaziumSapiResult();
                    yield return transport.Send(Request("/public/telemetry/delete", "{\"install_id\":\"" + toDelete[0] + "\"}"), deleted);
                    if (deleted.Status == 0 || deleted.Status == 429 || deleted.Status >= 500)
                    {
                        Wait(deleted);
                        yield break;
                    }
                    if (deleted.Status >= 300)
                    {
                        warn("The service did not delete the analytics of this player: HTTP " + deleted.Status + ".");
                    }
                    toDelete.RemoveAt(0);
                    SaveState();
                }
                while ((queue.Count > 0 || AliveDue) && halted.Length == 0)
                {
                    HashSet<string> sent = new HashSet<string>();
                    List<string> names = new List<string>();
                    BlaziumSapiRequest request = Request("/public/events", Batch(sent, names));
                    if (sent.Count == 0)
                    {
                        nextAlive = Running() + AliveEverySeconds; // a lost sign of life is not sent again
                    }
                    BlaziumSapiResult result = new BlaziumSapiResult();
                    yield return transport.Send(request, result);
                    lastSend = Running();
                    string code = BlaziumJson.Field(result.Body, "code");
                    // The sign-in page of a hotel network also answers 200, but without a count.
                    if (result.Status >= 200 && result.Status < 300 && BlaziumJson.Field(result.Body, "count").Length > 0)
                    {
                        failures = 0;
                        nextTry = 0;
                        batchLimit = MaxBatch;
                        foreach (string message in BlaziumJson.Strings(result.Body, "message"))
                        {
                            warn(message);
                        }
                        Drop(delegate(Entry entry) { return sent.Contains(entry.Id); });
                    }
                    else if (result.Status == 403 && (code == "4030" || code == "4033"))
                    {
                        // An unknown game or build, or reporting is off. Nothing more is sent in this run.
                        string message = BlaziumJson.Field(result.Body, "message");
                        halted = message.Length > 0 ? message : "The service does not accept events of this game or build.";
                        warn(halted);
                    }
                    else if (result.Status == 400 || result.Status == 413)
                    {
                        if (sent.Count > 1)
                        {
                            batchLimit = Math.Max(1, sent.Count / 2); // find the event that is wrong
                            continue;
                        }
                        string message = BlaziumJson.Field(result.Body, "message");
                        if (sent.Count == 0)
                        {
                            warn("session_alive was refused. " + message);
                            continue;
                        }
                        warn((names.Count > 0 ? names[0] : "event") + " was refused and dropped. " + message);
                        batchLimit = MaxBatch;
                        Drop(delegate(Entry entry) { return sent.Contains(entry.Id); });
                    }
                    else
                    {
                        Wait(result);
                        yield break;
                    }
                }
            }
            finally
            {
                sending = false;
            }
        }

        private void Wait(BlaziumSapiResult result)
        {
            failures++;
            int seconds;
            if (!int.TryParse((result.RetryAfter ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds <= 0)
            {
                seconds = Math.Min(300, 1 << Math.Min(failures, 9));
                byte[] random = Random(1);
                seconds += seconds * random[0] / 1024; // up to a quarter more, so that devices do not come back together
            }
            nextTry = Running() + Math.Min(seconds, 24 * 3600);
        }

        private BlaziumSapiRequest Request(string path, string body)
        {
            BlaziumSapiRequest request = new BlaziumSapiRequest();
            request.Url = apiBase + path;
            request.Headers["Content-Type"] = "application/json";
            request.Headers["X-App-Id"] = game;
            request.Headers["X-Build-Id"] = build;
            request.Body = body;
            return request;
        }

        private string Batch(HashSet<string> ids, List<string> names)
        {
            StringBuilder body = new StringBuilder("{");
            foreach (string key in new[] { "os", "arch" })
            {
                body.Append("\"" + key + "\":" + Text(device[key]) + ",");
            }
            body.Append("\"channel\":" + Text(device["channel"]) + ",\"sent_at\":" + N(Now()) + ",\"partial\":true");
            if (debugBuild)
            {
                body.Append(",\"debug_build\":true");
            }
            // Agreed play sessions and other events never share a request.
            bool agreed = queue.Count == 0 || queue[0].Agreed;
            if (agreed)
            {
                body.Append(",\"sessions_agreed\":true");
            }
            body.Append(",\"events\":[");
            if (queue.Count == 0)
            {
                return body.Append(Alive()).Append("]}").ToString();
            }
            int bytes = 512;
            foreach (Entry entry in queue)
            {
                if (entry.Agreed != agreed)
                {
                    continue;
                }
                if (ids.Count >= batchLimit || (ids.Count > 0 && bytes + entry.Bytes + 1 > MaxRequestBytes))
                {
                    break;
                }
                if (ids.Count > 0)
                {
                    body.Append(',');
                }
                body.Append(entry.Json);
                bytes += entry.Bytes + 1;
                ids.Add(entry.Id);
                names.Add(entry.Name);
            }
            return body.Append("]}").ToString();
        }

        // Made only when it is sent and never stored. It names no installation.
        private string Alive()
        {
            List<string> fields = new List<string>();
            if (scene.Length > 0)
            {
                fields.Add("\"scene\":" + Text(scene));
            }
            if (ErrorsAllowed)
            {
                fields.Add("\"errors\":" + N(sessionErrors));
            }
            return "{\"event\":\"session_alive\",\"session_id\":\"" + sessionId + "\",\"client_time\":" + N(Now()) + ",\"properties\":{" + string.Join(",", fields.ToArray()) + "}}";
        }

        // Empty when the event may be stored, else what is wrong with it.
        private static string Check(string name, Dictionary<string, string> fields)
        {
            switch (name)
            {
                case "session_alive":
                    return "session_alive is sent by the package itself";
                case "level_start": case "level_complete": case "level_fail":
                    return Has(fields, "level") ? string.Empty : name + " needs a level of 1 to 128 characters";
                case "item_acquired": case "item_used":
                    return Has(fields, "item_id") ? string.Empty : name + " needs an item_id of 1 to 128 characters";
                case "currency_earned": case "currency_spent":
                    double amount;
                    string value;
                    if (!Has(fields, "currency"))
                    {
                        return name + " needs a currency";
                    }
                    return fields.TryGetValue("amount", out value) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out amount) && amount > 0
                        && !double.IsInfinity(amount) ? string.Empty : name + " needs an amount above 0";
                case "purchase":
                    long cents;
                    string money;
                    if (!fields.TryGetValue("currency", out money) || money.Length != 5 || !Upper(money[1]) || !Upper(money[2]) || !Upper(money[3]))
                    {
                        return "purchase needs a currency of 3 capital letters, such as USD";
                    }
                    if (!fields.TryGetValue("amount", out money) || !long.TryParse(money, NumberStyles.None, CultureInfo.InvariantCulture, out cents))
                    {
                        return "purchase needs an amount in cents, 0 or more";
                    }
                    return Has(fields, "item_id") ? string.Empty : "purchase needs an item_id of 1 to 128 characters";
                case "ad_event":
                    if (!OneOf(fields, "action", "request", "loaded", "shown", "clicked", "reward_received", "failed_show"))
                    {
                        return "ad_event.action must be request, loaded, shown, clicked, reward_received or failed_show";
                    }
                    return OneOf(fields, "ad_type", "video", "rewarded_video", "playable", "interstitial", "offer_wall", "banner", "app_open") ? string.Empty
                        : "ad_event.ad_type must be video, rewarded_video, playable, interstitial, offer_wall, banner or app_open";
                case "error_event":
                    if (!OneOf(fields, "severity", "debug", "info", "warning", "error", "critical"))
                    {
                        return "error_event.severity must be debug, info, warning, error or critical";
                    }
                    return fields.ContainsKey("message") && fields["message"].Length > 2 ? string.Empty : "error_event needs a message";
                default:
                    return string.Empty;
            }
        }

        private static bool Has(Dictionary<string, string> fields, string key)
        {
            string value;
            return fields.TryGetValue(key, out value) && value.Length > 2 && value.Length <= 130 && value[0] == '"';
        }

        private static bool OneOf(Dictionary<string, string> fields, string key, params string[] allowed)
        {
            string value;
            return fields.TryGetValue(key, out value) && value.Length > 2 && Array.IndexOf(allowed, value.Substring(1, value.Length - 2)) >= 0;
        }

        private static bool Upper(char c)
        {
            return c >= 'A' && c <= 'Z';
        }

        private static bool ValidName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 64 || name[0] < 'a' || name[0] > 'z')
            {
                return false;
            }
            foreach (char c in name)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-'))
                {
                    return false;
                }
            }
            return true;
        }

        // Splits a JSON object into its keys and the raw text of each value. The first of two equal keys stays.
        internal static bool Split(string json, Dictionary<string, string> fields, bool rejectDuplicates = false)
        {
            json = (json ?? string.Empty).Trim();
            if (!BlaziumWebHost.IsObject(json))
            {
                return false;
            }
            int i = 1;
            int end = json.Length - 1;
            Space(json, ref i);
            while (i < end)
            {
                int start = i;
                if (json[i] != '"' || !Skip(json, ref i))
                {
                    return false;
                }
                string key = BlaziumJson.Field("{\"k\":" + json.Substring(start, i - start) + "}", "k");
                Space(json, ref i);
                if (key.Length == 0 || key.Length > 256 || i >= end || json[i] != ':')
                {
                    return false;
                }
                i++;
                Space(json, ref i);
                start = i;
                if (i >= end || !Skip(json, ref i))
                {
                    return false;
                }
                if (!fields.ContainsKey(key))
                {
                    fields[key] = json.Substring(start, i - start);
                }
                else if (rejectDuplicates) return false;
                Space(json, ref i);
                if (i < end)
                {
                    if (json[i] != ',')
                    {
                        return false;
                    }
                    i++;
                    Space(json, ref i);
                    if (i >= end)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static void Space(string json, ref int i)
        {
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t' || json[i] == '\r' || json[i] == '\n'))
            {
                i++;
            }
        }

        private static bool Skip(string json, ref int i)
        {
            char first = json[i];
            if (first == '"')
            {
                for (i++; i < json.Length; i++)
                {
                    if (json[i] == '\\')
                    {
                        i++;
                    }
                    else if (json[i] == '"')
                    {
                        i++;
                        return true;
                    }
                    else if (json[i] < ' ')
                    {
                        return false;
                    }
                }
                return false;
            }
            int start = i;
            if (first == '{' || first == '[')
            {
                int depth = 0;
                while (i < json.Length)
                {
                    char c = json[i];
                    if (c == '"')
                    {
                        if (!Skip(json, ref i))
                        {
                            return false;
                        }
                        continue;
                    }
                    depth += c == '{' || c == '[' ? 1 : c == '}' || c == ']' ? -1 : 0;
                    i++;
                    if (depth == 0)
                    {
                        return true;
                    }
                }
                return false;
            }
            while (i < json.Length && ",}] \t\r\n".IndexOf(json[i]) < 0)
            {
                i++;
            }
            string word = json.Substring(start, i - start);
            double number;
            return word == "true" || word == "false" || word == "null"
                || (word.Length > 0 && (word[0] == '-' || char.IsDigit(word[0])) && double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out number));
        }

        private static void Put(List<string> pairs, HashSet<string> seen, string key, string raw)
        {
            if (seen.Add(key))
            {
                pairs.Add(Text(key) + ":" + raw);
            }
        }

        private void EnsureInstallId()
        {
            if (installId.Length == 0)
            {
                installId = NewId();
                configPlayer++;
                configNext = 0; // now the player can be in a test
                SaveState();
            }
        }

        private void Take(Dictionary<string, string> choices)
        {
            string value;
            crashes = choices.TryGetValue("crashes", out value) ? value == "true" : crashes;
            errors = choices.TryGetValue("errors", out value) ? value == "true" : errors;
            performance = choices.TryGetValue("performance", out value) ? value == "true" : performance;
            usage = choices.TryGetValue("usage", out value) ? value == "true" : usage;
        }

        private string Consent()
        {
            return "{\"crashes\":" + B(crashes) + ",\"errors\":" + B(errors) + ",\"performance\":" + B(performance) + ",\"usage\":" + B(usage) + "}";
        }

        private void Load()
        {
            Dictionary<string, string> choices = new Dictionary<string, string>();
            string saved = Read("consent.json");
            if (saved.Length > 0 && Split(saved, choices))
            {
                decided = true;
                // A saved choice only authorizes the categories it contains.
                crashes = errors = performance = usage = false;
                Take(choices);
                // Older versions did not keep who chose. Where the default is no, only the player can have said yes.
                string answered;
                usageAnswered = choices.TryGetValue("usage_answered", out answered) ? answered == "true" : requireConsent;
                long text = usage && usageAnswered ? L(choices, "text") : 0;
                consentText = text > 0 && text <= MaxText ? (int)text : 0;
            }
            Dictionary<string, string> state = new Dictionary<string, string>();
            Split(Read("state.json"), state);
            Dictionary<string, string> ids = new Dictionary<string, string>();
            if (state.ContainsKey("delete") && Split(state["delete"], ids))
            {
                toDelete.AddRange(ids.Keys);
            }
            if (!UsageAllowed && !ErrorsAllowed)
            {
                Forget();
                return;
            }
            if (UsageAllowed)
            {
                installId = Id(state, "install_id");
                sessionCount = L(state, "session_count");
                playedSeconds = L(state, "played_seconds");
                openSession = Id(state, "session_id");
                openStarted = L(state, "session_started");
                openSeen = L(state, "session_seen");
                string agreed;
                openAgreed = state.TryGetValue("session_agreed", out agreed) && agreed == "true";
                Dictionary<string, string> levels = new Dictionary<string, string>();
                if (state.ContainsKey("attempts") && Split(state["attempts"], levels))
                {
                    foreach (string level in levels.Keys)
                    {
                        attempts[Text(level)] = L(levels, level);
                    }
                }
            }
            long oldest = Now() - MaxAge;
            bool changed = false;
            foreach (string stored in Read("events.jsonl").Split('\n'))
            {
                if (stored.Length == 0)
                {
                    continue;
                }
                bool agreed = stored.StartsWith(AgreedLine, StringComparison.Ordinal) && stored.EndsWith("}}", StringComparison.Ordinal);
                string line = agreed ? stored.Substring(AgreedLine.Length, stored.Length - AgreedLine.Length - 1) : stored;
                Dictionary<string, string> fields = new Dictionary<string, string>();
                // The last line is cut off when the game was killed while it wrote.
                if (!Split(line, fields) || Id(fields, "event_id").Length == 0 || L(fields, "client_time") < oldest)
                {
                    changed = true;
                    continue;
                }
                Entry entry = new Entry();
                entry.Name = BlaziumJson.Field(line, "event");
                // The choice may have reached disk just before queue pruning was interrupted.
                if ((agreed && !UsageAllowed) || (entry.Name == "error_event" ? !ErrorsAllowed : !UsageAllowed))
                {
                    changed = true;
                    continue;
                }
                entry.Id = Id(fields, "event_id");
                entry.Json = line;
                entry.Agreed = agreed;
                entry.Bytes = Encoding.UTF8.GetByteCount(stored);
                queue.Add(entry);
                queueBytes += entry.Bytes + 1;
            }
            if (changed)
            {
                SaveQueue();
            }
        }

        private void SaveState()
        {
            lastSaved = Running();
            StringBuilder json = new StringBuilder("{\"install_id\":\"" + installId + "\"");
            json.Append(",\"session_count\":" + N(sessionCount) + ",\"played_seconds\":" + N(playedSeconds));
            if (sessionActive)
            {
                json.Append(",\"session_id\":\"" + sessionId + "\",\"session_started\":" + N(sessionStarted) + ",\"session_seen\":" + N(pausedAt > 0 ? pausedAt : Now()) + ",\"session_agreed\":" + B(sessionAgreed));
            }
            else if (openSession.Length > 0)
            {
                json.Append(",\"session_id\":\"" + openSession + "\",\"session_started\":" + N(openStarted) + ",\"session_seen\":" + N(openSeen) + ",\"session_agreed\":" + B(openAgreed));
            }
            json.Append(",\"attempts\":{");
            string comma = string.Empty;
            foreach (KeyValuePair<string, long> level in attempts)
            {
                json.Append(comma + level.Key + ":" + N(level.Value));
                comma = ",";
            }
            json.Append("},\"delete\":{");
            comma = string.Empty;
            foreach (string id in toDelete)
            {
                json.Append(comma + "\"" + id + "\":1");
                comma = ",";
            }
            Write("state.json", json.Append("}}").ToString());
        }

        private void SaveQueue()
        {
            if (queue.Count == 0)
            {
                Delete("events.jsonl");
                return;
            }
            StringBuilder lines = new StringBuilder();
            foreach (Entry entry in queue)
            {
                lines.Append(entry.Line).Append('\n');
            }
            Write("events.jsonl", lines.ToString());
        }

        private string Read(string name)
        {
            try
            {
                string path = Path.Combine(dir, name);
                if (!File.Exists(path))
                {
                    path += ".new"; // the game was killed between the two steps of Write
                }
                return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private bool Write(string name, string text)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, name);
                File.WriteAllText(path + ".new", text);
                File.Delete(path);
                File.Move(path + ".new", path);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Append(string name, string text)
        {
            try
            {
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, name), text);
            }
            catch (Exception)
            {
                // The event stays in memory and is sent from there.
            }
        }

        private void Delete(string name)
        {
            try
            {
                File.Delete(Path.Combine(dir, name));
                File.Delete(Path.Combine(dir, name + ".new"));
            }
            catch (Exception)
            {
            }
        }

        private static string Id(Dictionary<string, string> fields, string key)
        {
            string value;
            if (!fields.TryGetValue(key, out value) || value.Length != 34)
            {
                return string.Empty;
            }
            return value.Substring(1, 32);
        }

        private static long L(Dictionary<string, string> fields, string key)
        {
            string value;
            long number;
            return fields.TryGetValue(key, out value) && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? number : 0;
        }

        private static long Seconds(long from, long to)
        {
            return from > 0 ? Math.Max(0, Math.Min(86400, to - from)) : 0;
        }

        internal static string NewId()
        {
            StringBuilder hex = new StringBuilder(32);
            foreach (byte b in Random(16))
            {
                hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }
            return hex.ToString();
        }

        private static byte[] Random(int count)
        {
            byte[] bytes = new byte[count];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            {
                random.GetBytes(bytes);
            }
            return bytes;
        }

        private static string Safe(string value)
        {
            StringBuilder name = new StringBuilder();
            foreach (char c in value ?? string.Empty)
            {
                name.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' ? c : '_');
            }
            return name.Length == 0 ? "game" : name.ToString();
        }

        internal static string Cut(string value, int length)
        {
            value = value ?? string.Empty;
            if (value.Length <= length)
            {
                return value;
            }
            // Not between the two halves of an emoji.
            return value.Substring(0, char.IsHighSurrogate(value[length - 1]) ? length - 1 : length);
        }

        private static string Text(string value)
        {
            return "\"" + BlaziumWebHost.Q(value) + "\"";
        }

        private static string N(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string B(bool value)
        {
            return value ? "true" : "false";
        }

        private static string Bad(string message)
        {
            return BlaziumWebHost.Fail("BAD_REQUEST", message);
        }
    }
}
