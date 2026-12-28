using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
using System.Text;

[assembly: InternalsVisibleTo("BlaziumGames.UI")]

namespace Blazium.Games
{
    public enum BlaziumBugState
    {
        // The service stored it. BugUid is its number.
        Sent,
        // The service could not be reached. The report waits on this device and is sent later.
        Saved,
        // Nothing was stored. Error says why. Sending the same text again is the same report.
        Failed,
    }

    // What the player wrote and agreed to send. Leave out what the player did not agree to.
    public sealed class BlaziumBugReport
    {
        public string Message = string.Empty;
        public string Log = string.Empty;
        public string ClientVersion = string.Empty;
        public string Os = string.Empty;
        public string Arch = string.Empty;
        // PNG, JPEG or WebP. Up to 32 MiB for a signed-in player, 2 MiB for a guest or in a browser.
        public byte[] Screenshot;
    }

    public sealed class BlaziumBugResult
    {
        public BlaziumBugState State = BlaziumBugState.Failed;
        public string BugUid = string.Empty;
        public string Error = string.Empty;
        // Why the picture was left out. The rest was sent without it. Empty when nothing is missing.
        public string ScreenshotMissing = string.Empty;
    }

    // Sends bug reports and keeps those that could not be sent. BlaziumBugForm is a ready form for it.
    // Nothing is sent unless the game calls Send, or a report from Send still waits on the device.
    public static class BlaziumBugReports
    {
        internal const int MaxWaiting = 5;
        internal const long MaxAge = 7 * 24 * 3600;
        internal const int MaxMessage = 4000;
        internal const int MaxLog = 512 * 1024;
        internal const int MaxPicture = 32 * 1024 * 1024;
        internal const int MaxSmallPicture = 2 * 1024 * 1024;

        private const string TooLarge = "the picture is too large";

        // Seconds since the epoch. A test replaces it.
        internal static Func<long> Now = delegate { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); };

        private static string game = string.Empty;
        private static string build = string.Empty;
        private static string apiBase = BlaziumPlayerSession.DefaultApiBase;
        private static string folder = string.Empty;
        private static BlaziumPlayerSession session;
        private static IBlaziumSapiTransport transport;

        private static bool sendingSaved;
        private static string lastOwner;
        private static long lastLook;
        // The report that was tried last and is neither stored nor kept.
        private static string triedText = string.Empty;
        private static string triedOwner = string.Empty;
        private static string triedKey = string.Empty;

        private sealed class Row
        {
            public string Key;
            public string Owner; // "" is a guest
            public string Build;
            public string PlaySession = string.Empty; // not in a report that waits on the device
            public BlaziumBugReport Report;
        }

        private sealed class Sender
        {
            public string Owner = string.Empty;
            public string Token = string.Empty;
            public bool Session; // BlaziumPlayerSession holds the token
            public bool Launcher = false; // the launcher sends and shows no token
        }

        // The game and the build of the reports. session is the sign-in of a game without the launcher.
        // A report of a guest needs a build id that the service knows.
        public static string Configure(string gameUid, string buildId, BlaziumPlayerSession playerSession = null)
        {
            string g = (gameUid ?? string.Empty).Trim();
            if (g.Length == 0)
            {
                return BlaziumWebHost.BadRequest("the game uid is needed");
            }
            game = g;
            build = (buildId ?? string.Empty).Trim();
            session = playerSession;
            lastOwner = null;
#if UNITY_2021_3_OR_NEWER
            transport = transport ?? new BlaziumUnityTransport();
            folder = Path.Combine(UnityEngine.Application.persistentDataPath, "blazium_bug_reports");
#endif
            return "{\"ok\":true}";
        }

        internal static void Use(IBlaziumSapiTransport http, string directory)
        {
            transport = http;
            folder = directory;
            session = null;
            game = build = triedText = triedOwner = triedKey = string.Empty;
            lastOwner = null;
            lastLook = 0;
            sendingSaved = false;
        }

        // Sends one report. It ends with Sent, Saved or Failed. Run it as a coroutine.
        public static IEnumerator Send(BlaziumBugReport report, BlaziumBugResult result)
        {
            result.State = BlaziumBugState.Failed;
            result.BugUid = result.Error = result.ScreenshotMissing = string.Empty;
            string text = (report.Message ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                result.Error = "write a message first";
                yield break;
            }
            bool web = BlaziumWebHost.Active;
            if (!web && (game.Length == 0 || transport == null))
            {
                result.Error = "call BlaziumBugReports.Configure first";
                yield break;
            }
            Sender sender = web ? new Sender() : Who();
            if (!web && sender.Owner.Length == 0 && build.Length == 0)
            {
                result.Error = "sign in or set a build id before reporting a bug";
                yield break;
            }
            // The same text sent again after an error keeps its id, so the developer gets one ticket.
            if (triedText != text || triedOwner != sender.Owner || triedKey.Length == 0)
            {
                triedText = text;
                triedOwner = sender.Owner;
                triedKey = Guid.NewGuid().ToString("N");
            }
            Row row = new Row();
            row.Key = triedKey;
            row.Owner = sender.Owner;
            row.Build = build;
            row.PlaySession = web ? string.Empty : BlaziumAnalytics.AgreedSession;
            row.Report = new BlaziumBugReport
            {
                Message = Cut(text, MaxMessage),
                Log = Log(report.Log, sender.Token),
                ClientVersion = report.ClientVersion ?? string.Empty,
                Os = report.Os ?? string.Empty,
                Arch = report.Arch ?? string.Empty,
                Screenshot = Picture(report.Screenshot, web || sender.Owner.Length == 0 ? MaxSmallPicture : MaxPicture, result),
            };
            if (web)
            {
                yield return SendByPage(row, result);
            }
#if !UNITY_WEBGL || UNITY_EDITOR
            else if (sender.Launcher)
            {
                SendByLauncher(row, result);
            }
#endif
            else
            {
                yield return SendOverHttps(row, sender, result, false);
            }
            if (result.State != BlaziumBugState.Failed && triedKey == row.Key)
            {
                triedText = triedOwner = triedKey = string.Empty;
            }
            if (result.State == BlaziumBugState.Sent && !web)
            {
                BlaziumApi.Pump(SendSaved()); // on its own, so that a closed form does not stop it
            }
        }

        // Sends the reports that wait on this device. BlaziumTick and BlaziumBugForm do it at the start and
        // when somebody signs in. A player's report is only sent for that player.
        public static IEnumerator SendSaved()
        {
            if (sendingSaved || BlaziumWebHost.Active || game.Length == 0 || transport == null)
            {
                yield break;
            }
            sendingSaved = true;
            foreach (string file in Files())
            {
                Row row = Read(file);
                if (row == null)
                {
                    Delete(file);
                    continue;
                }
                Sender sender = Who();
                if (row.Owner.Length > 0 && (row.Owner != sender.Owner || sender.Launcher))
                {
                    continue;
                }
                BlaziumBugResult ignored = new BlaziumBugResult();
                yield return SendOverHttps(row, row.Owner.Length > 0 ? sender : new Sender(), ignored, true);
                if (ignored.State != BlaziumBugState.Saved)
                {
                    Delete(file);
                }
            }
            sendingSaved = false;
        }

        // Deletes the reports that wait on this device.
        public static void ClearSaved()
        {
            foreach (string file in Files())
            {
                Delete(file);
            }
        }

        // How many reports wait on this device.
        public static int Waiting { get { return Files().Length; } }

        internal static void Tick()
        {
            if (BlaziumWebHost.Active || sendingSaved || game.Length == 0 || transport == null)
            {
                return;
            }
            long now = Now();
            if (lastOwner != null && now - lastLook < 5 && now >= lastLook)
            {
                return;
            }
            lastLook = now;
            if (Files().Length == 0)
            {
                lastOwner = null;
                return;
            }
            string owner = Who().Owner;
            if (owner != lastOwner)
            {
                lastOwner = owner;
                BlaziumApi.Pump(SendSaved());
            }
        }

        private static Sender Who()
        {
            Sender sender = new Sender();
            if (session != null && session.LoggedOn && session.GameUid == game)
            {
                sender.Session = true;
                sender.Token = session.Export();
                sender.Owner = Hash(session.UserUid);
                return sender;
            }
#if !UNITY_WEBGL || UNITY_EDITOR
            if (BlaziumSession.Current == BlaziumSession.Kind.Client && BlaziumNative.UserLoggedOn())
            {
                // Empty when the launcher holds the sign-in. The library has it when the game runs without one.
                sender.Token = BlaziumNative.ExportSession() ?? string.Empty;
                sender.Launcher = sender.Token.Length == 0 || sender.Token[0] == '{';
                sender.Owner = Hash(BlaziumNative.UserUid());
            }
#endif
            return sender;
        }

        private static IEnumerator SendByPage(Row row, BlaziumBugResult result)
        {
            BlaziumBugReport report = row.Report;
            string json = "{\"message\":" + S(report.Message) + ",\"client_version\":" + S(report.ClientVersion) + ",\"os\":" + S(report.Os) + ",\"arch\":" + S(report.Arch)
                + ",\"log\":" + S(report.Log) + ",\"build_id\":" + S(row.Build) + ",\"report_id\":" + S(row.Key)
                + (report.Screenshot != null ? ",\"screenshot\":\"data:image/" + BlaziumScreenshot.Type(report.Screenshot) + ";base64," + Convert.ToBase64String(report.Screenshot) + "\"" : string.Empty) + "}";
            BlaziumWebReply answer = new BlaziumWebReply();
            yield return BlaziumWebHost.Ask("bugs.report", json, answer);
            Take(answer.Json, result);
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        // Only a newer launcher knows the id that the library gives a report, and nobody can tell which one runs.
        // So a report that it could not send is not kept: it could become two tickets.
        private static void SendByLauncher(Row row, BlaziumBugResult result)
        {
            BlaziumBugReport report = row.Report;
            string path = string.Empty;
            try
            {
                if (report.Screenshot != null)
                {
                    Directory.CreateDirectory(folder);
                    path = Path.Combine(folder, "picture." + BlaziumScreenshot.Type(report.Screenshot));
                    File.WriteAllBytes(path, report.Screenshot);
                }
            }
            catch (Exception)
            {
                Delete(path);
                path = string.Empty;
                result.ScreenshotMissing = "the picture could not be written";
            }
            string answer = BlaziumNative.ReportBug(report.Message, report.ClientVersion, report.Os, report.Arch, report.Log, row.Build, path);
            if (path.Length > 0)
            {
                Delete(path);
                // The launcher checks the picture before it sends anything.
                if (!BlaziumWebHost.Ok(answer) && BlaziumJson.Field(answer, "error").StartsWith("Screenshot ", StringComparison.Ordinal))
                {
                    result.ScreenshotMissing = BlaziumJson.Field(answer, "error");
                    answer = BlaziumNative.ReportBug(report.Message, report.ClientVersion, report.Os, report.Arch, report.Log, row.Build, string.Empty);
                }
            }
            Take(answer, result);
        }
#endif

        private static void Take(string answer, BlaziumBugResult result)
        {
            if (BlaziumWebHost.Ok(answer))
            {
                result.State = BlaziumBugState.Sent;
                result.BugUid = BlaziumJson.Field(answer, "bug_uid");
                return;
            }
            result.Error = First(BlaziumJson.Field(answer, "error"), BlaziumJson.Field(answer, "message"), BlaziumJson.Field(answer, "code"), "the report could not be sent");
        }

        // An account that may not send reports is refused here. Its report is never sent again as a guest's.
        private static IEnumerator SendOverHttps(Row row, Sender sender, BlaziumBugResult result, bool saved)
        {
            string boundary = "blazium-" + Guid.NewGuid().ToString("N");
            BlaziumSapiRequest request = new BlaziumSapiRequest();
            request.TimeoutSeconds = 120;
            request.Url = apiBase + (row.Owner.Length > 0 ? "/games/" + Uri.EscapeDataString(game) + "/bugs" : "/public/bugs");
            request.Data = Form(row, boundary);
            request.Headers["Accept"] = "application/json";
            request.Headers["Content-Type"] = "multipart/form-data; boundary=" + boundary;
            request.Headers["X-App-Id"] = game;
            request.Headers["Idempotency-Key"] = row.Key;
            if (row.Build.Length > 0)
            {
                request.Headers["X-Build-Id"] = row.Build;
            }
            BlaziumSapiResult answer = new BlaziumSapiResult();
            if (row.Owner.Length == 0)
            {
                yield return transport.Send(request, answer);
            }
            else if (sender.Session)
            {
                yield return session.SendAs(row.Owner, Hash, request, answer);
            }
            else
            {
                request.Headers["Authorization"] = "Bearer " + sender.Token;
                yield return transport.Send(request, answer);
            }
            string uid = BlaziumJson.Field(answer.Body, "bug_uid");
            if (answer.Status >= 200 && answer.Status < 300 && uid.Length > 0)
            {
                result.State = BlaziumBugState.Sent;
                result.BugUid = uid;
                yield break;
            }
            // No answer or a fault on the service. The same id makes a second try safe.
            bool later = answer.Status == 0 || answer.Status >= 500 || (answer.Status >= 200 && answer.Status < 300);
            if (saved ? later || answer.Status == 401 || answer.Status == 429 : later && Save(row, result))
            {
                result.State = BlaziumBugState.Saved;
                yield break;
            }
            result.Error = First(BlaziumJson.Field(answer.Body, "message"), BlaziumJson.Field(answer.Body, "error"),
                answer.Status == 0 ? "the service could not be reached" : "the report was refused (" + answer.Status.ToString(CultureInfo.InvariantCulture) + ")");
        }

        private static byte[] Form(Row row, string boundary)
        {
            using (MemoryStream body = new MemoryStream())
            {
                Part(body, boundary, "message", row.Report.Message);
                Part(body, boundary, "client_version", row.Report.ClientVersion);
                Part(body, boundary, "os", row.Report.Os);
                Part(body, boundary, "arch", row.Report.Arch);
                Part(body, boundary, "log", row.Report.Log);
                // The player may have said no since the report was written.
                string playSession = BlaziumAnalytics.SessionAgreed ? row.PlaySession : string.Empty;
                Part(body, boundary, "session_id", playSession);
                Part(body, boundary, "session_agreed", playSession.Length > 0 ? "true" : string.Empty);
                byte[] picture = row.Report.Screenshot;
                if (picture != null)
                {
                    string type = BlaziumScreenshot.Type(picture);
                    Write(body, "--" + boundary + "\r\nContent-Disposition: form-data; name=\"screenshot\"; filename=\"screenshot." + type + "\"\r\nContent-Type: image/" + type + "\r\n\r\n");
                    body.Write(picture, 0, picture.Length);
                    Write(body, "\r\n");
                }
                Write(body, "--" + boundary + "--\r\n");
                return body.ToArray();
            }
        }

        private static void Part(MemoryStream body, string boundary, string name, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                Write(body, "--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + name + "\"\r\n\r\n" + value + "\r\n");
            }
        }

        private static void Write(MemoryStream body, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            body.Write(bytes, 0, bytes.Length);
        }

        private static byte[] Picture(byte[] picture, int limit, BlaziumBugResult result)
        {
            if (picture == null || picture.Length == 0)
            {
                return null;
            }
            if (picture.Length > limit)
            {
                result.ScreenshotMissing = TooLarge;
                return null;
            }
            if (BlaziumScreenshot.Type(picture).Length == 0)
            {
                result.ScreenshotMissing = "the picture is not a PNG, JPEG or WebP";
                return null;
            }
            return picture;
        }

        // The end of a log is what explains a bug, so the start is cut.
        private static string Log(string text, string token)
        {
            string log = text ?? string.Empty;
            if (token.Length > 0)
            {
                log = log.Replace(token, "[removed]");
            }
            log = BlaziumLogText.CleanNames(log);
            byte[] bytes = Encoding.UTF8.GetBytes(log);
            if (bytes.Length <= MaxLog)
            {
                return log;
            }
            int line = Array.IndexOf(bytes, (byte)'\n', bytes.Length - MaxLog);
            return line < 0 ? string.Empty : Encoding.UTF8.GetString(bytes, line + 1, bytes.Length - line - 1);
        }

        private static bool Save(Row row, BlaziumBugResult result)
        {
            string file = Path.Combine(folder, row.Key + ".json");
            if (!File.Exists(file) && Files().Length >= MaxWaiting)
            {
                return false;
            }
            byte[] picture = row.Report.Screenshot;
            if (picture != null && picture.Length > MaxSmallPicture)
            {
                picture = null;
                result.ScreenshotMissing = TooLarge;
            }
            string json = "{\"time\":" + Now().ToString(CultureInfo.InvariantCulture) + ",\"game\":" + S(game) + ",\"owner\":" + S(row.Owner) + ",\"build\":" + S(row.Build)
                + ",\"message\":" + S(row.Report.Message) + ",\"client_version\":" + S(row.Report.ClientVersion)
                + ",\"os\":" + S(row.Report.Os) + ",\"arch\":" + S(row.Report.Arch) + ",\"log\":" + S(row.Report.Log)
                + ",\"screenshot\":\"" + (picture != null ? Convert.ToBase64String(picture) : string.Empty) + "\"}";
            string part = file + ".part";
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(part, json, new UTF8Encoding(false));
                Delete(file);
                File.Move(part, file);
                return true;
            }
            catch (Exception)
            {
                Delete(part);
                return false;
            }
        }

        // null when the file is too old, damaged or of another game.
        private static Row Read(string file)
        {
            try
            {
                string json = File.ReadAllText(file, Encoding.UTF8);
                long time;
                if (!BlaziumWebHost.IsObject(json) || !long.TryParse(BlaziumJson.Field(json, "time"), NumberStyles.Integer, CultureInfo.InvariantCulture, out time)
                    || Now() - time > MaxAge || BlaziumJson.Field(json, "game") != game)
                {
                    return null;
                }
                Row row = new Row();
                row.Key = Path.GetFileNameWithoutExtension(file);
                row.Owner = BlaziumJson.Field(json, "owner");
                row.Build = BlaziumJson.Field(json, "build");
                row.Report = new BlaziumBugReport
                {
                    Message = BlaziumJson.Field(json, "message"),
                    ClientVersion = BlaziumJson.Field(json, "client_version"),
                    Os = BlaziumJson.Field(json, "os"),
                    Arch = BlaziumJson.Field(json, "arch"),
                    Log = BlaziumJson.Field(json, "log"),
                };
                string picture = BlaziumJson.Field(json, "screenshot");
                if (picture.Length > 0)
                {
                    row.Report.Screenshot = Convert.FromBase64String(picture);
                }
                return row.Key.Length == 32 && row.Report.Message.Length > 0 ? row : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string[] Files()
        {
            try
            {
                return folder.Length > 0 && Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : new string[0];
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        private static void Delete(string file)
        {
            try
            {
                if (file.Length > 0)
                {
                    File.Delete(file);
                }
            }
            catch (Exception)
            {
            }
        }

        // Names the account without writing who it is to the device.
        private static string Hash(string user)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("login:" + user))).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string Cut(string text, int max)
        {
            if (text.Length <= max)
            {
                return text;
            }
            return text.Substring(0, char.IsHighSurrogate(text[max - 1]) ? max - 1 : max);
        }

        private static string First(params string[] texts)
        {
            foreach (string text in texts)
            {
                if (!string.IsNullOrEmpty(text) && text[0] != '{')
                {
                    return text;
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
