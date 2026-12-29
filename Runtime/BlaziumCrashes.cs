using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Blazium.Games
{
    // Configure once at startup on the main thread, then apply the player's current
    // answer via SetConsent. Call Review from a menu, never from the play loop.
    // A project must explicitly confirm the current player is eligible each time.
    public static class BlaziumCrashes
    {
        private static WindowsCrashReview current;

        public static bool Enable(string gameUid, string buildId, Func<bool> isAdultOutsideClass)
        {
            Disable();
#if UNITY_2021_3_OR_NEWER && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (isAdultOutsideClass == null || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture !=
                System.Runtime.InteropServices.Architecture.X64) return false;
            Guid game, build;
            if (!Guid.TryParseExact(gameUid, "D", out game) || !Guid.TryParseExact(buildId, "D", out build) ||
                game == Guid.Empty || build == Guid.Empty) return false;
            string folder = UnityEngine.Application.persistentDataPath;
            if (string.IsNullOrEmpty(folder) || !Path.IsPathRooted(folder)) return false;
            current = new WindowsCrashReview(game.ToString(), build.ToString(), UnityEngine.Application.version,
                UnityEngine.Application.unityVersion, folder,
                () => UnityEngine.Windows.CrashReporting.crashReportFolder,
                isAdultOutsideClass, () => DateTime.UtcNow, new BlaziumUnityTransport(), UnityEngine.Debug.isDebugBuild);
            return true;
#else
            return false;
#endif
        }

        public static void Disable()
        {
            if (current != null) current.Stop();
            current = null;
        }

        // Also call this before switching local players without a Blazium logout.
        // The next player must enable review and supply a fresh answer.
        public static void ChangePlayer()
        {
            if (current != null) current.EndPlayer();
            current = null;
        }

        public static BlaziumCrashQuestion Review()
        {
            return current == null ? null : current.Review();
        }

        internal static void Consent(string choices, string result)
        {
            if (current != null) current.Answer(choices, result);
        }

        internal static void Use(WindowsCrashReview review)
        {
            Disable();
            current = review;
        }
    }

    // A question is single-use. Present the optional checkboxes initially clear.
    // Closing the window without sending should call Decline().
    public sealed class BlaziumCrashQuestion
    {
        public const string Title = "The game crashed last time";
        public const string Details = "Do you want to send this one report to the developers? It includes the game and build versions, your system type and the time of the crash. If you decline, nothing is sent.";
        public const string Attachment = "Include a smaller memory dump. It can contain personal information. If the privacy checks fail, only the report details will be sent.";
        public const string Silence = "Don’t ask me again";
        public const string SendLabel = "Send this report";
        public const string DeclineLabel = "Don’t send";

        public bool Reminder { get; private set; }
        public string Message { get { return (Reminder ? "You chose not to send crash reports. " : "") + Details; } }
        public bool IncludeDump { get; set; }
        // Only the reminder after a refusal offers this setting.
        public bool DoNotAskAgain { get; set; }
        internal readonly string Folder;
        internal readonly DateTime When;
        private readonly WindowsCrashReview owner;

        internal BlaziumCrashQuestion(WindowsCrashReview owner, string folder, DateTime when, bool reminder)
        {
            this.owner = owner;
            Folder = folder;
            When = when;
            Reminder = reminder;
        }

        public void Decline() { owner.Decline(this); }

        // A game runs this as a coroutine after the player presses Send.
        // The callback distinguishes a submitted report from an included attachment.
        public IEnumerator Send(Action<bool, bool> completed = null)
        {
            return owner.Send(this, IncludeDump, DoNotAskAgain, completed);
        }
    }

    internal sealed class WindowsCrashReview
    {
        private readonly string game, build, version, engine, record;
        private readonly bool debug;
        private readonly Func<string> root;
        private readonly Func<bool> eligible;
        private readonly Func<DateTime> clock;
        private readonly IBlaziumSapiTransport transport;
        private readonly DateTime started;
        private DateTime cutoff, quietUntil;
        private bool muted, answered, accepted, disabled, reviewed;
        private BlaziumCrashQuestion pending;
        private int generation;
        private Action abort;
        private byte[] attachment;

        internal WindowsCrashReview(string game, string build, string version, string engine, string folder,
            Func<string> crashRoot, Func<bool> allowed, Func<DateTime> clock, IBlaziumSapiTransport transport, bool debug)
        {
            this.game = game;
            this.build = build;
            this.version = SafeVersion(version);
            this.engine = SafeVersion(engine);
            this.root = crashRoot;
            this.eligible = allowed;
            this.clock = clock;
            this.transport = transport;
            this.debug = debug;
            started = clock();
            record = Path.Combine(folder, "blazium-crashes-" + game + ".txt");
        }

        private static string SafeVersion(string s)
        {
            return s != null && Regex.IsMatch(s, @"\A[0-9][0-9.]{0,34}(?:[abfp][0-9]{1,6})?\z") ? s : "";
        }

        private bool Allowed()
        {
            try { return !disabled && eligible != null && eligible(); }
            catch (Exception) { return false; }
        }

        private void Cancel()
        {
            generation++;
            pending = null;
            var stop = abort;
            abort = null;
            try { stop?.Invoke(); }
            catch (ObjectDisposedException) { }
            finally
            {
                if (attachment != null) Array.Clear(attachment, 0, attachment.Length);
                attachment = null;
            }
        }

        internal void Stop()
        {
            disabled = true;
            Cancel();
        }

        internal void EndPlayer()
        {
            Stop();
            if (!answered)
            {
                // A sign-out or ineligible player can precede the first answer of
                // this run. Preserve an existing preference, never enumerate Unity.
                bool sameBuild;
                if (!Load(out accepted, out sameBuild)) return;
            }
            cutoff = clock();
            Save(true); // Already disabled even when the settings directory is unavailable.
        }

        private static bool Success(string result)
        {
            var fields = new Dictionary<string, string>();
            string ok;
            return BlaziumEventSender.Split(result ?? "", fields, true) &&
                fields.TryGetValue("ok", out ok) && ok == "true";
        }

        internal void Answer(string json, string result)
        {
            string value = (json ?? "").Trim();
            if (value == "true") return; // This only enables usage.
            if (value != "false")
            {
                var fields = new Dictionary<string, string>();
                if (!BlaziumEventSender.Split(value, fields, true)) { EndPlayer(); return; }
                if (!fields.TryGetValue("crashes", out value)) return;
            }
            if ((value != "false" && value != "true") || !Success(result) || !Allowed())
            {
                EndPlayer();
                return;
            }
            bool next = value == "true";
            if (answered && next == accepted && next) return;
            Cancel();
            if (!answered)
            {
                bool prior, sameBuild;
                bool known = Load(out prior, out sameBuild);
                if (!known && File.Exists(record))
                {
                    // A damaged or future-dated record may contain a refusal.
                    // Do not overwrite it or silently drop a mute.
                    Stop();
                    return;
                }
                if (known && next == prior)
                {
                    answered = true;
                    accepted = next;
                    // The crash folder is shared across versions. On every build
                    // transition drop older candidates but keep reminder settings.
                    if (!sameBuild)
                    {
                        cutoff = clock();
                        if (!Save()) Stop();
                    }
                    return;
                }
            }
            // The first choice excludes older crashes. A later change invalidates
            // pending questions, including ones from the previous consent period.
            if (!answered || next != accepted)
            {
                muted = false;
                quietUntil = DateTime.MinValue;
            }
            accepted = next;
            answered = true;
            cutoff = clock();
            if (!Save()) Stop();
        }

        private static bool Link(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }

        private bool Load(out bool choice, out bool sameBuild)
        {
            sameBuild = choice = false;
            try
            {
                if (!File.Exists(record) || Link(record) || new FileInfo(record).Length > 120) return false;
                string[] a = File.ReadAllText(record).Split('|');
                long at, until;
                Guid previous;
                if (a.Length != 5 || !Guid.TryParseExact(a[0], "D", out previous) ||
                    !long.TryParse(a[1], out at) || !long.TryParse(a[2], out until) ||
                    at <= 0 || at > started.Ticks || until < 0 || until > DateTime.MaxValue.Ticks ||
                    (a[3] != "1" && a[3] != "0") || (a[4] != "1" && a[4] != "0")) return false;
                cutoff = new DateTime(at, DateTimeKind.Utc);
                quietUntil = new DateTime(until, DateTimeKind.Utc);
                muted = a[3] == "1";
                choice = a[4] == "1";
                sameBuild = previous.ToString() == build;
                return true;
            }
            catch (Exception) { return false; }
        }

        // A failed write must never result in an unacknowledged prompt or upload.
        // Persist only the last build, timestamps and flags. No report queue.
        private bool Save(bool invalidate = false)
        {
            try
            {
                if (Link(Path.GetDirectoryName(record)) || (File.Exists(record) && Link(record))) return false;
                string value = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4}",
                    invalidate ? Guid.Empty.ToString() : build, cutoff.Ticks, quietUntil.Ticks, muted ? 1 : 0, accepted ? 1 : 0);
                File.WriteAllText(record, value);
                return File.ReadAllText(record) == value;
            }
            catch (Exception) { return false; }
        }

        internal BlaziumCrashQuestion Review()
        {
            if (!answered || reviewed || muted || !Allowed() || clock() < quietUntil || cutoff >= started) return null;
            reviewed = true;
            try
            {
                string folder = root();
                if (string.IsNullOrEmpty(folder) || !Path.IsPathRooted(folder) ||
                    !Directory.Exists(folder) || Link(folder)) return null;
                DateTime latest = cutoff;
                string selected = null;
                foreach (string candidate in Directory.EnumerateDirectories(folder))
                {
                    // Only folder metadata is examined before this crash's decision.
                    if (Link(candidate)) continue;
                    DateTime time = Directory.GetCreationTimeUtc(candidate);
                    if (time > latest && time < started)
                    {
                        selected = candidate;
                        latest = time;
                    }
                }
                if (selected == null) return null;
                cutoff = started;
                if (!Save() || !Allowed()) return null;
                pending = new BlaziumCrashQuestion(this, selected, latest, !accepted);
                return pending;
            }
            catch (Exception) { return null; }
        }

        internal void Decline(BlaziumCrashQuestion question)
        {
            if (pending != question) return;
            Cancel();
            if (question.Reminder)
            {
                muted = question.DoNotAskAgain;
                quietUntil = clock().AddDays(7);
                if (!Save()) Stop();
            }
        }

        private byte[] Minimized(BlaziumCrashQuestion q)
        {
            byte[] raw = null;
            try
            {
                string folder = root();
                if (!string.Equals(Path.GetDirectoryName(q.Folder), Path.GetFullPath(folder).TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase) || Link(q.Folder) || Link(folder) ||
                    Directory.GetCreationTimeUtc(q.Folder) != q.When) return null;
                string file = Path.Combine(q.Folder, "crash.dmp");
                if (!File.Exists(file) || Link(file)) return null;
                using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (input.Length < 32 || input.Length > BlaziumCrashDump.Limit) return null;
                    raw = new byte[(int)input.Length];
                    int n = 0;
                    while (n < raw.Length)
                    {
                        int count = input.Read(raw, n, raw.Length - n);
                        if (count <= 0) return null;
                        n += count;
                    }
                }
                return BlaziumCrashDump.Minimize(raw, Environment.UserName, Environment.MachineName);
            }
            catch (Exception) { return null; }
            finally { if (raw != null) Array.Clear(raw, 0, raw.Length); }
        }

        private static string Time(DateTime t) { return t.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture); }

        private static string UploadUrl(BlaziumSapiResult response, string build, int bytes)
        {
            var reply = new Dictionary<string, string>();
            var files = new Dictionary<string, string>();
            var dump = new Dictionary<string, string>();
            string uploads, field, url, size;
            long limit;
            if (!BlaziumEventSender.Split(response.Body, reply, true) || !reply.TryGetValue("uploads", out uploads) ||
                !reply.ContainsKey("build_id") || reply["build_id"] != "\"" + build + "\"" ||
                reply.ContainsKey("uploads_refused") || !BlaziumEventSender.Split(uploads, files, true) ||
                !files.TryGetValue("dump", out field) || !BlaziumEventSender.Split(field, dump, true) ||
                !dump.TryGetValue("url", out url) || !dump.TryGetValue("max_bytes", out size) ||
                !long.TryParse(size, out limit) || limit < bytes || !dump.ContainsKey("method") ||
                dump["method"] != "\"PUT\"" || !dump.ContainsKey("kind") || dump["kind"] != "\"dump\"" ||
                !Regex.IsMatch(url, "\\A\"https://uploader\\.blazium\\.online/api/v1/public/crash/[a-f0-9]{48}\"\\z")) return null;
            return url.Substring(1, url.Length - 2);
        }

        private IEnumerator Transfer(BlaziumSapiRequest request, BlaziumSapiResult response, int id)
        {
            var routine = transport.Send(request, response);
            try
            {
                while (generation == id && Allowed() && routine.MoveNext()) yield return routine.Current;
            }
            finally
            {
                (routine as IDisposable)?.Dispose();
                if (id == generation) abort = null;
            }
        }

        internal IEnumerator Send(BlaziumCrashQuestion q, bool include, bool silence, Action<bool,bool> complete)
        {
            if (pending != q) { complete?.Invoke(false, false); yield break; }
            if (!Allowed()) { EndPlayer(); complete?.Invoke(false, false); yield break; }
            pending = null;
            if (silence && q.Reminder)
            {
                muted = true;
                if (!Save()) { Stop(); complete?.Invoke(false, false); yield break; }
            }
            int id = generation;
            bool sent = false, uploaded = false;
            try
            {
                if (include) attachment = Minimized(q);
                var req = new BlaziumSapiRequest {
                    Url = BlaziumPlayerSession.DefaultApiBase + "/public/crashes", NoRedirect = true,
                    Body = "{\"id\":\"" + Guid.NewGuid().ToString() + "\",\"os\":\"windows\",\"arch\":\"x86_64\"," +
                        "\"anonymous\":true,\"app_version\":\"" + version + "\",\"engine_version\":\"Unity " + engine +
                        "\",\"crashed_at\":\"" + Time(q.When) + "\",\"sent_at\":\"" + Time(clock()) +
                        "\",\"reads_upload_refusals\":true,\"has_log\":false,\"debug_build\":" + (debug ? "true" : "false") +
                        ",\"has_dump\":" + (attachment == null ? "false" : "true") + "}",
                    OnAbortReady = callback => { if (generation == id) abort = callback; }
                };
                req.Headers["Content-Type"] = "application/json";
                req.Headers["X-App-Id"] = game;
                req.Headers["X-Build-Id"] = build;
                var report = new BlaziumSapiResult();
                yield return Transfer(req, report, id);
                if (generation == id && Allowed() && (report.Status == 201 || report.Status == 200) &&
                    Success(report.Body))
                {
                    sent = true;
                    string url = attachment == null ? null : UploadUrl(report, build, attachment.Length);
                    if (url != null)
                    {
                        var upload = new BlaziumSapiRequest { Url = url, Method = "PUT", NoRedirect = true,
                            Data = attachment, OnAbortReady = req.OnAbortReady };
                        upload.Headers["Content-Type"] = "application/octet-stream";
                        var reply = new BlaziumSapiResult();
                        yield return Transfer(upload, reply, id);
                        uploaded = generation == id && reply.Status >= 200 && reply.Status < 300;
                    }
                }
            }
            finally { if (id == generation) Cancel(); }
            complete?.Invoke(sent, uploaded);
        }
    }
}
