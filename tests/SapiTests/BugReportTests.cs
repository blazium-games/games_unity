using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    internal static class BugReportTests
    {
        private const string Game = PlayerSessionTests.Game;
        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 0xFF };
        private static readonly string folder = Path.Combine(Path.GetTempPath(), "blazium-bug-tests-" + Guid.NewGuid().ToString("N"));
        private static FakeTransport service;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            Func<long> now = BlaziumBugReports.Now;
            BlaziumApi.RunConnect = Program.Run;
            BlaziumWebHost.Reset();
            try
            {
                Guest();
                PlayerAndSecondTry();
                KeptAndSentLater();
                Limits();
                PlaySession();
                Page();
            }
            finally
            {
                BlaziumWebHost.Reset();
                BlaziumAnalytics.Use(null);
                BlaziumBugReports.Use(null, string.Empty);
                BlaziumBugReports.Now = now;
                BlaziumApi.RunConnect = before;
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        private static void Start(string build = "build-7", BlaziumPlayerSession session = null)
        {
            service = new FakeTransport();
            BlaziumBugReports.Use(service, folder);
            BlaziumBugReports.Configure(Game, build, session);
        }

        private static BlaziumPlayerSession Player(string user)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            service.Replies.Enqueue(FakeTransport.Reply(200, "{\"data\":{\"user_uid\":\"" + user + "\"}}"));
            BlaziumPlayerSession session = new BlaziumPlayerSession(service, Game);
            Program.Run(session.Restore(PlayerSessionTests.Jwt(user, now, now + 3 * 3600, "bug")));
            Program.Check(session.LoggedOn && session.UserUid == user, "bug: " + user + " is signed in");
            service.Sent.Clear();
            return session;
        }

        private static BlaziumBugResult Send(string text, int status, string body, byte[] picture = null, string log = "")
        {
            service.Replies.Clear();
            service.Sent.Clear();
            service.Replies.Enqueue(FakeTransport.Reply(status, body));
            BlaziumBugResult result = new BlaziumBugResult();
            Program.Run(BlaziumBugReports.Send(new BlaziumBugReport { Message = text, ClientVersion = "1.2", Os = "windows", Arch = "x86_64", Log = log, Screenshot = picture }, result));
            return result;
        }

        private static string Body(int at = 0)
        {
            return Encoding.Latin1.GetString(service.Sent[at].Data);
        }

        private static string Key(int at = 0)
        {
            return service.Sent[at].Headers["Idempotency-Key"];
        }

        private static void Guest()
        {
            BlaziumBugReports.Use(service = new FakeTransport(), folder);
            Program.Check(Send("m", 201, "{}").Error.Contains("Configure") && service.Sent.Count == 0, "bug: nothing is sent before Configure");
            Start(string.Empty);
            Program.Check(Send("m", 201, "{}").Error.Contains("build id") && service.Sent.Count == 0, "bug: a guest needs a build id");
            Start();
            Program.Check(Send("  ", 201, "{}").State == BlaziumBugState.Failed && service.Sent.Count == 0, "bug: an empty message is not sent");
            BlaziumBugResult sent = Send("Door \"stuck\"\nhere", 201, "{\"data\":{\"bug_uid\":\"bug-1\"}}", Png, "the log");
            Program.Check(sent.State == BlaziumBugState.Sent && sent.BugUid == "bug-1" && sent.ScreenshotMissing.Length == 0, "bug: a guest's report is stored");
            Dictionary<string, string> headers = service.Sent[0].Headers;
            Program.Check(service.Sent[0].Url.EndsWith("/api/v1/public/bugs") && !headers.ContainsKey("Authorization") && headers["X-App-Id"] == Game && headers["X-Build-Id"] == "build-7", "bug: a guest uses the public route");
            string body = Body();
            Program.Check(body.Contains("name=\"message\"\r\n\r\nDoor \"stuck\"\nhere\r\n") && body.Contains("name=\"log\"\r\n\r\nthe log\r\n") && body.Contains("name=\"os\"\r\n\r\nwindows\r\n"), "bug: the parts are there");
            Program.Check(body.Contains("Content-Type: image/png\r\n\r\n" + Encoding.Latin1.GetString(Png) + "\r\n--") && body.EndsWith("--\r\n"), "bug: the picture is whole");
            Program.Check(!body.Contains("session_id"), "bug: no play session without a yes");
            sent = Send("m", 201, "{\"data\":{\"bug_uid\":\"bug-2\"}}", Encoding.ASCII.GetBytes("not a picture"));
            Program.Check(sent.State == BlaziumBugState.Sent && sent.ScreenshotMissing.Length > 0 && !Body().Contains("screenshot"), "bug: a picture that cannot be sent is left out and named");
            byte[] big = new byte[BlaziumBugReports.MaxSmallPicture + 1];
            Png.CopyTo(big, 0);
            Program.Check(Send("m", 201, "{\"data\":{\"bug_uid\":\"bug-3\"}}", big).ScreenshotMissing.Length > 0, "bug: a guest's picture has 2 MiB");
            Send("m", 201, "{\"data\":{\"bug_uid\":\"bug-4\"}}", null, "first line\n" + new string('y', BlaziumBugReports.MaxLog - 20) + "\nlast line");
            Program.Check(Body().Contains("last line") && !Body().Contains("first line"), "bug: the end of a long log is sent");
            Send("m", 201, "{\"data\":{\"bug_uid\":\"bug-5\"}}", null, "started with --password hunter2 --level 3");
            Program.Check(Body().Contains("started with --password ... --level 3") && !Body().Contains("hunter2"), "bug: a log of the game is cleaned");
        }

        private static void PlayerAndSecondTry()
        {
            Start();
            BlaziumPlayerSession session = Player("u-1");
            BlaziumBugReports.Configure(Game, "build-7", session);
            string token = session.Export();
            BlaziumBugResult refused = Send("Stuck", 403, "{\"error\":{\"code\":4033,\"message\":\"Reports are off for this account\"}}", null, "token " + token);
            Program.Check(refused.State == BlaziumBugState.Failed && refused.Error == "Reports are off for this account", "bug: a refused account sees why: " + refused.Error);
            Program.Check(service.Sent.Count == 1 && service.Sent[0].Url.EndsWith("/games/" + Game + "/bugs") && BlaziumBugReports.Waiting == 0, "bug: it is not sent again as a guest and not kept");
            Program.Check(service.Sent[0].Headers["Authorization"] == "Bearer " + token && !Body().Contains(token), "bug: the token is only in the header");
            string key = Key();
            Send("Stuck", 422, "{\"error\":{\"message\":\"no\"}}");
            Program.Check(Key() == key, "bug: a second try keeps the id");
            Send("Stuck", 201, "{\"data\":{\"bug_uid\":\"bug-1\"}}");
            Program.Check(Key() == key, "bug: a third try keeps the id");
            Send("Stuck", 422, "{}");
            Program.Check(Key() != key, "bug: a stored report is done");
            key = Key();
            BlaziumBugReports.Configure(Game, "build-7", Player("u-2"));
            Send("Stuck", 422, "{}");
            Program.Check(Key() != key, "bug: another player has another report");
            Program.Check(Send("Stuck", 401, "{}").State == BlaziumBugState.Failed && BlaziumBugReports.Waiting == 0, "bug: an ended sign-in is told");
        }

        private static void KeptAndSentLater()
        {
            Start();
            BlaziumPlayerSession session = Player("u-1");
            BlaziumBugReports.Configure(Game, "build-7", session);
            string token = session.Export();
            BlaziumBugResult kept = Send("offline \"x\"\n\u00e9", 0, string.Empty, Png);
            string key = Key();
            Program.Check(kept.State == BlaziumBugState.Saved && BlaziumBugReports.Waiting == 1, "bug: kept without a connection");
            string file = File.ReadAllText(Directory.GetFiles(folder, "*.json")[0]);
            Program.Check(!file.Contains(token) && !file.Contains("u-1"), "bug: no token and no name on the device");
            Send("other", 422, "{}");
            Program.Check(BlaziumBugReports.Waiting == 1, "bug: a refused report does not send the rest");

            // The next start: nobody, then somebody else, then the same player.
            Start();
            BlaziumBugReports.Tick();
            Program.Check(service.Sent.Count == 0, "bug: a player's report does not go out as a guest's");
            BlaziumBugReports.Configure(Game, "build-7", Player("u-2"));
            BlaziumBugReports.Tick();
            Program.Check(service.Sent.Count == 0 && BlaziumBugReports.Waiting == 1, "bug: or for another player");
            session = Player("u-1");
            BlaziumBugReports.Configure(Game, "build-7", session);
            service.Replies.Enqueue(FakeTransport.Reply(503, "{}"));
            BlaziumBugReports.Tick();
            Program.Check(service.Sent.Count == 1 && BlaziumBugReports.Waiting == 1, "bug: a fault on the service keeps it");
            BlaziumBugReports.Tick();
            Program.Check(service.Sent.Count == 1, "bug: it is not tried each frame");
            service.Sent.Clear();
            service.Replies.Enqueue(FakeTransport.Reply(201, "{\"data\":{\"bug_uid\":\"bug-4\"}}"));
            service.Replies.Enqueue(FakeTransport.Reply(201, "{\"data\":{\"bug_uid\":\"bug-5\"}}"));
            BlaziumBugResult sent = new BlaziumBugResult();
            Program.Run(BlaziumBugReports.Send(new BlaziumBugReport { Message = "online" }, sent));
            Program.Check(sent.State == BlaziumBugState.Sent && sent.BugUid == "bug-4" && service.Sent.Count == 2 && BlaziumBugReports.Waiting == 0, "bug: a report that went through sends the rest");
            Program.Check(Key(1) == key && Body(1).Contains("offline \"x\"\n") && Body(1).Contains(Encoding.Latin1.GetString(Png)), "bug: with its first id, its text and its picture");
        }

        private static void Limits()
        {
            Start();
            for (int i = 0; i < BlaziumBugReports.MaxWaiting; i++)
            {
                Send("report " + i, 503, "{}");
            }
            BlaziumBugResult full = Send("one more", 503, "{}");
            string key = Key();
            Program.Check(full.State == BlaziumBugState.Failed && BlaziumBugReports.Waiting == BlaziumBugReports.MaxWaiting, "bug: five reports wait at most");
            Send("one more", 422, "{}");
            Program.Check(Key() == key, "bug: a report that found no room keeps its id");
            BlaziumBugReports.Now = delegate { return DateTimeOffset.UtcNow.ToUnixTimeSeconds() + BlaziumBugReports.MaxAge + 60; };
            service.Sent.Clear();
            Program.Run(BlaziumBugReports.SendSaved());
            Program.Check(service.Sent.Count == 0 && BlaziumBugReports.Waiting == 0, "bug: after seven days they are deleted");
            BlaziumBugReports.Now = delegate { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); };
            Send("a", 503, "{}");
            File.WriteAllText(Path.Combine(folder, new string('a', 32) + ".json"), "{\"time\":");
            service.Sent.Clear();
            service.Replies.Enqueue(FakeTransport.Reply(403, "{\"error\":{\"message\":\"no\"}}"));
            Program.Run(BlaziumBugReports.SendSaved());
            Program.Check(service.Sent.Count == 1 && BlaziumBugReports.Waiting == 0, "bug: a refused and a damaged one are deleted");
            Send("b", 503, "{}");
            BlaziumBugReports.ClearSaved();
            Program.Check(BlaziumBugReports.Waiting == 0, "bug: the game can delete them");
        }

        private static void PlaySession()
        {
            Start();
            BlaziumEventSender events = new BlaziumEventSender(Game, "build-7", folder, true, false, "https://api.test", new FakeTransport(), new Dictionary<string, string>(), delegate { });
            BlaziumAnalytics.Use(events);
            events.StartSession();
            Send("a", 503, "{}");
            Program.Check(!Body().Contains("session_id"), "bug: no play session before the player was asked");
            events.SetConsent("{\"usage\":true}");
            events.StartSession();
            Send("b", 503, "{}");
            Program.Check(Body().Contains("name=\"session_id\"\r\n\r\n" + events.AgreedSession) && Body().Contains("name=\"session_agreed\"\r\n\r\ntrue") && BlaziumBugReports.Waiting == 2, "bug: the play session after a yes");
            service.Replies.Clear();
            service.Sent.Clear();
            Program.Run(BlaziumBugReports.SendSaved());
            Program.Check(service.Sent.Count == 2 && !Body(0).Contains("session_id") && !Body(1).Contains("session_id"), "bug: a report that waited names no play session");
            events.SetConsent("{\"usage\":false}");
            Send("c", 201, "{}");
            Program.Check(!Body().Contains("session_id") && !Body().Contains("session_agreed"), "bug: nor does one after a no");
            BlaziumBugReports.ClearSaved();
            BlaziumAnalytics.Use(null);
        }

        private static void Page()
        {
            Start();
            FakeWebHost page = new FakeWebHost();
            BlaziumWebHost.Install(page);
            BlaziumBugResult result = Send("In the browser", 500, "{}", Png);
            Program.Check(result.State == BlaziumBugState.Sent && service.Sent.Count == 0 && page.Calls[page.Calls.Count - 1] == "bugs.report", "bug: a browser game reports through the page");
            JsonElement sent = JsonDocument.Parse(page.CallParams[page.CallParams.Count - 1]).RootElement;
            Program.Check(sent.GetProperty("report_id").GetString().Length == 32 && sent.GetProperty("build_id").GetString() == "build-7" && sent.GetProperty("screenshot").GetString().StartsWith("data:image/png;base64,"), "bug: with an id, the build and the picture");
            page.Present = false;
            result = Send("In the browser", 500, "{}");
            Program.Check(result.State == BlaziumBugState.Failed && result.Error.Length > 0 && BlaziumBugReports.Waiting == 0, "bug: nothing is kept in a browser");
            BlaziumWebHost.Reset();
        }
    }
}
