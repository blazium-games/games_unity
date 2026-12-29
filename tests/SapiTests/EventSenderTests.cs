using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    // The sender for Android, iOS, tvOS and macOS, with a real folder and a made-up service and clock.
    internal static class EventSenderTests
    {
        private const string Accepted = "{\"ok\":true,\"count\":1,\"rejected\":[]}";
        private static readonly List<string> warnings = new List<string>();
        private static string folder;
        private static FakeTransport service;
        private static long clock;
        private static long uptime;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            Func<long> now = BlaziumEventSender.Now;
            Func<long> running = BlaziumEventSender.Running;
            int room = BlaziumEventSender.MaxQueueBytes;
            BlaziumApi.RunConnect = TestModeTests.Finish;
            BlaziumEventSender.Now = delegate { return clock; };
            BlaziumEventSender.Running = delegate { return uptime; };
            folder = Path.Combine(Path.GetTempPath(), "blazium-sender-" + Guid.NewGuid().ToString("N"));
            try
            {
                Consent();
                Event();
                Refused();
                Sessions();
                Retries();
                BadEvents();
                Room();
                Deletion();
                Facade();
            }
            finally
            {
                BlaziumAnalytics.Use(null);
                BlaziumApi.RunConnect = before;
                BlaziumEventSender.Now = now;
                BlaziumEventSender.Running = running;
                BlaziumEventSender.MaxQueueBytes = room;
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // The next start of the game on the same device.
        private static BlaziumEventSender Start(bool requireConsent = true)
        {
            service = new FakeTransport();
            Dictionary<string, string> device = new Dictionary<string, string>();
            device["app_version"] = "1.2.0";
            device["platform"] = "android";
            device["os"] = "android";
            device["arch"] = "arm64";
            device["channel"] = "stable";
            device["sdk_name"] = "unity-sdk";
            return new BlaziumEventSender("game-1", "build-1", folder, requireConsent, false, "https://api.test", service, device, delegate(string line) { warnings.Add(line); });
        }

        private static BlaziumEventSender Fresh(bool agreed = true)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
            warnings.Clear();
            clock = 1798070400;
            uptime = 100;
            BlaziumEventSender sender = Start();
            if (agreed)
            {
                sender.SetConsent("{\"usage\":true,\"errors\":true}");
            }
            return sender;
        }

        private static void Consent()
        {
            BlaziumEventSender sender = Fresh(false);
            sender.StartSession();
            string answer = sender.Record("level_start", "{\"level\":\"w1\"}");
            uptime += 60;
            sender.Tick();
            sender.Flush();
            sender.Pause();
            Check(answer.Contains("consent_required") && service.Sent.Count == 0 && !Directory.Exists(folder) && sender.InstallId.Length == 0, "nothing is stored or sent before the choice");
            Check(sender.SetConsent("{\"everything\":true}").Contains("BAD_REQUEST") && sender.SetConsent("[]").Contains("BAD_REQUEST") && !Directory.Exists(folder), "an unknown choice is refused");

            Check(sender.SetConsent("{\"usage\":true}").Contains("\"has_install_id\":true") && sender.InstallId.Length == 32, "the install id comes with the choice");
            Check(sender.Record("error_event", "{\"severity\":\"error\",\"message\":\"x\"}").Contains("consent_required"), "what was not asked is not allowed");
            sender.Record("level_1", "");
            string id = sender.InstallId;
            sender = Start();
            Check(sender.InstallId == id && sender.Waiting == 1, "choice, id and waiting events survive a restart");

            sender.SetConsent("false");
            Check(sender.Waiting == 0 && sender.InstallId.Length == 0 && sender.Record("level_1", "").Contains("consent_required"), "a refusal deletes them");
            Check(Files() == "consent.json", "only the choice is left: " + Files());
            sender = Start(false);
            Check(sender.Record("level_1", "").Contains("consent_required"), "a refusal holds without the setting too");

            string dir = Path.Combine(folder, "blazium-events", "game-1");
            string choice = Path.Combine(dir, "consent.json");
            string queue = Path.Combine(dir, "events.jsonl");
            sender = Fresh();
            sender.Record("level_1", "");
            sender.Record("error_event", "{\"severity\":\"error\",\"message\":\"fixture\"}");
            string original = File.ReadAllText(queue);
            sender.SetConsent("{\"errors\":false}");
            // The process stopped after saving the choice but before pruning the queue.
            File.WriteAllText(queue, original);
            sender = Start();
            Check(sender.Waiting == 1 && File.ReadAllText(queue).Contains("level_1") && !File.ReadAllText(queue).Contains("error_event"),
                "restart removes only the declined errors");
            File.WriteAllText(choice, "{\"errors\":true,\"usage\":false}");
            File.WriteAllText(queue, original);
            sender = Start();
            Check(sender.Waiting == 1 && !File.ReadAllText(queue).Contains("level_1") && File.ReadAllText(queue).Contains("error_event"),
                "restart removes declined usage");
            File.WriteAllText(choice, "{\"usage\":false}");
            sender = Start();
            Check(!sender.ErrorsAccepted && !sender.PerformanceAccepted && sender.Waiting == 0, "partial choice does not grant missing permissions");
            File.WriteAllText(choice, "{\"errors\":false}");
            sender = Start();
            Check(sender.Record("level_1", "").Contains("consent_required"), "missing usage grants nothing");

            Fresh(false);
            sender = Start(false);
            Check(sender.Record("level_1", "").Contains("\"queued\":true"), "without the setting events go before a choice");
            sender = Start();
            Check(sender.Waiting == 0 && Files().Length == 0, "and are deleted when the setting is turned on");
        }

        private static void Event()
        {
            BlaziumEventSender sender = Fresh();
            sender.SetGlobalFields("{\"difficulty\":\"hard\",\"score\":9}");
            sender.SetPlayerGroup("team", "red\t");
            sender.Record("level_start", "{\"level\":\"w1-3\"}");
            sender.Record("level_start", "{\"level\":\"w1-3\"}");
            sender = Start();
            sender.SetGlobalFields("{\"difficulty\":\"hard\",\"score\":9}");
            sender.SetPlayerGroup("team", "red\t");
            sender.Record("level_complete", "{ \"level\" : \"w1-3\", \"score\":120, \"install_id\":\"mine\", \"note\":\"a \\\"b\\\", \u00e9\" }");
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            clock += 7;
            sender.Flush();
            BlaziumSapiRequest sent = service.Sent[0];
            Check(sent.Method == "POST" && sent.Url == "https://api.test/public/events" && sent.Headers["X-App-Id"] == "game-1" && sent.Headers["X-Build-Id"] == "build-1", "the request names game and build");
            Check(sent.Body.StartsWith("{\"os\":\"android\",\"arch\":\"arm64\",\"channel\":\"stable\",\"sent_at\":1798070407,\"partial\":true,\"events\":[", StringComparison.Ordinal), "the batch: " + sent.Body);
            string last = sent.Body.Substring(sent.Body.LastIndexOf("{\"event\"", StringComparison.Ordinal));
            Check(last.Contains("\"event\":\"level_complete\"") && last.Contains("\"client_time\":1798070400") && last.Contains("\"install_id\":\"" + sender.InstallId + "\"") && !last.Contains("mine"), "the envelope cannot be replaced: " + last);
            Check(last.Contains("\"score\":120") && !last.Contains("\"score\":9") && last.Contains("\"difficulty\":\"hard\"") && last.Contains("\"team\":\"red\\u0009\""), "own fields win over global fields");
            Check(last.Contains("\"attempt\":2") && last.Contains("\"note\":\"a \\\"b\\\", \u00e9\""), "attempts are counted between runs");
            Check(sender.Waiting == 0 && !File.Exists(Path.Combine(folder, "blazium-events", "game-1", "events.jsonl")), "an accepted batch is gone");
        }

        private static void Refused()
        {
            BlaziumEventSender sender = Fresh();
            foreach (string[] bad in new[]
            {
                new[] { "Level", "" }, new[] { "level_1", "[1]" }, new[] { "level_1", "{\"a\":b}" }, new[] { "level_1", "{\"a\":1,}" }, new[] { "level_1", "{a:1}" },
                new[] { "level_start", "" }, new[] { "currency_earned", "{\"currency\":\"gold\",\"amount\":0}" }, new[] { "currency_spent", "{\"currency\":\"gold\",\"amount\":NaN}" },
                new[] { "purchase", "{\"currency\":\"usd\",\"amount\":1,\"item_id\":\"a\"}" }, new[] { "purchase", "{\"currency\":\"USD\",\"amount\":4.99,\"item_id\":\"a\"}" },
                new[] { "ad_event", "{\"action\":\"seen\",\"ad_type\":\"video\"}" }, new[] { "error_event", "{\"severity\":\"bad\",\"message\":\"x\"}" },
            })
            {
                Check(sender.Record(bad[0], bad[1]).Contains("BAD_REQUEST"), "refused here: " + bad[0] + " " + bad[1]);
            }
            Check(sender.Record("level_1", "{\"text\":\"" + new string('x', 4100) + "\"}").Contains("TOO_LARGE"), "an event above 4 KiB is refused");
            string fields = "{";
            for (int i = 0; i < 25; i++)
            {
                fields += (i > 0 ? "," : "") + "\"f" + i + "\":1";
            }
            Check(sender.Record("level_1", fields + "}").Contains("BAD_REQUEST"), "too many fields are refused, not cut off");
            Check(sender.Waiting == 0, "nothing of it waits");
            Check(sender.Record("purchase", "{\"currency\":\"USD\",\"amount\":499,\"item_id\":\"sword\"}").Contains("\"queued\":true"), "a right purchase waits");
        }

        private static void Sessions()
        {
            BlaziumEventSender sender = Fresh();
            sender.StartSession();
            Check(sender.StartSession().Contains("already_active") && sender.Waiting == 2, "a session starts once, with boot_ok");
            clock += 600;
            uptime += 600;
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            sender.Pause();
            Check(service.Sent.Count == 1 && sender.Waiting == 0, "leaving the app sends what waits");
            clock += 1799;
            sender.Resume();
            Check(sender.Waiting == 0, "a short break keeps the session");
            sender.Pause();
            clock += 1800;
            sender.Resume();
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            sender.Flush();
            string body = service.Sent[1].Body;
            Check(body.Contains("\"seconds\":2399") && body.Contains("\"ending\":\"clean\"") && body.Contains("\"session_count\":2"), "a long break ends it when the app was left: " + body);

            clock += 90;
            uptime += 60;
            sender.Tick();
            sender = Start();
            clock += 5000;
            sender.StartSession();
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            sender.Flush();
            body = service.Sent[0].Body;
            Check(body.Contains("\"seconds\":90") && body.Contains("\"ending\":\"recovered\"") && body.Contains("\"total_playtime_seconds\":2489") && body.Contains("\"session_count\":3"), "a killed game ends its session at the next start: " + body);
            clock += 5;
            Check(sender.EndSession().Contains("\"queued\":true") && sender.EndSession().Contains("no_session"), "a session ends once");
            sender = Start();
            sender.StartSession();
            Check(sender.Waiting == 3, "and is not ended again after a restart");
        }

        private static void Retries()
        {
            BlaziumEventSender sender = Fresh();
            sender.Record("level_1", "");
            sender.Tick();
            Check(service.Sent.Count == 0, "one event waits for others");
            uptime += 30;
            service.Replies.Enqueue(FakeTransport.Reply(0, ""));
            sender.Tick();
            sender.Tick();
            Check(service.Sent.Count == 1 && sender.Waiting == 1, "without network it stays and waits");
            uptime += 3;
            service.Replies.Enqueue(FakeTransport.Reply(200, "<html>Welcome to our hotel</html>"));
            sender.Flush();
            Check(service.Sent.Count == 2 && sender.Waiting == 1, "a sign-in page of a network is no answer");
            uptime += 6;
            service.Replies.Enqueue(FakeTransport.Reply(429, "{}", "120"));
            sender.Flush();
            uptime += 119;
            sender.Flush();
            sender.Tick();
            Check(service.Sent.Count == 3, "it waits as long as the service asks");
            uptime += 1;
            service.Replies.Enqueue(FakeTransport.Reply(202, "{\"ok\":true,\"count\":0,\"rejected\":[{\"index\":0,\"code\":4158,\"message\":\"unknown event\"}]}"));
            sender.Flush();
            Check(service.Sent.Count == 4 && Id(service.Sent[0]) == Id(service.Sent[3]) && sender.Waiting == 0 && warnings.Contains("unknown event"), "the same event goes again, and a refusal is said");

            for (int i = 0; i < 120; i++)
            {
                sender.Record("level_1", "");
            }
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            sender.Tick();
            Check(service.Sent.Count == 6 && Count(service.Sent[4]) == 100 && Count(service.Sent[5]) == 20, "50 events go at once, 100 in a request");

            sender.Record("level_1", "");
            sender = Start();
            Check(sender.Waiting == 1, "it is on disk");
            File.AppendAllText(Path.Combine(folder, "blazium-events", "game-1", "events.jsonl"), "{\"event\":\"level_2\",\"ev");
            Check(Start().Waiting == 1, "half a line is left out");
            clock += 7 * 24 * 3600 + 1;
            Check(Start().Waiting == 0, "after 7 days it is deleted");
        }

        private static void BadEvents()
        {
            BlaziumEventSender sender = Fresh();
            for (int i = 0; i < 4; i++)
            {
                sender.Record("level_" + i, "");
            }
            foreach (int status in new[] { 400, 202, 400, 202 })
            {
                service.Replies.Enqueue(FakeTransport.Reply(status, status == 202 ? Accepted : "{\"error\":{\"code\":4000,\"message\":\"no\"}}"));
            }
            // 4 refused, 2 accepted, 2 refused, 1 accepted, then the wrong one alone.
            service.Replies.Enqueue(FakeTransport.Reply(400, "{\"error\":{\"code\":4000,\"message\":\"no\"}}"));
            sender.Flush();
            Check(service.Sent.Count == 5 && sender.Waiting == 0 && warnings.Count == 1 && warnings[0].StartsWith("level_3 was refused", StringComparison.Ordinal), "one wrong event does not take the others with it");

            sender.Record("level_1", "");
            service.Replies.Enqueue(FakeTransport.Reply(403, "{\"success\":false,\"error\":{\"code\":4030,\"message\":\"Unknown build id for this app\"}}"));
            sender.Flush();
            uptime += 1000;
            sender.Tick();
            Check(service.Sent.Count == 6 && sender.Waiting == 1 && sender.Flush().Contains("Unknown build id"), "an unknown build stops sending");
        }

        private static void Room()
        {
            BlaziumEventSender sender = Fresh();
            BlaziumEventSender.MaxQueueBytes = 20000;
            sender.Record("purchase", "{\"currency\":\"USD\",\"amount\":499,\"item_id\":\"sword\"}");
            sender.Record("level_start", "{\"level\":\"w1\"}");
            for (int i = 0; i < 200; i++)
            {
                sender.Record("custom", "");
            }
            string file = File.ReadAllText(Path.Combine(folder, "blazium-events", "game-1", "events.jsonl"));
            Check(file.Length <= 20000 && file.Contains("\"purchase\"") && file.Contains("\"level_start\"") && Start().Waiting == sender.Waiting, "a full file loses its oldest own events first");
        }

        private static void Deletion()
        {
            BlaziumEventSender sender = Fresh();
            sender.StartSession();
            string id = sender.InstallId;
            service.Replies.Enqueue(FakeTransport.Reply(0, ""));
            Check(sender.DeleteMyData().Contains("\"deleted_local\":true") && sender.Waiting == 0 && sender.InstallId.Length == 0, "the data here is deleted at once");
            Check(service.Sent[0].Url == "https://api.test/public/telemetry/delete" && service.Sent[0].Body == "{\"install_id\":\"" + id + "\"}", "the service is asked");
            sender = Start();
            service.Replies.Enqueue(FakeTransport.Reply(200, "{\"ok\":true}"));
            sender.Tick();
            Check(service.Sent.Count == 1 && service.Sent[0].Body.Contains(id), "again after a restart when it could not be reached");
            Check(!TickSends(Start()), "and only until it answered");

            sender = Fresh();
            id = sender.InstallId;
            sender.Record("level_1", "");
            sender.ResetInstallId();
            Check(sender.Waiting == 0 && sender.InstallId.Length == 32 && sender.InstallId != id && service.Sent.Count == 0, "a reset gives a new id");
        }

        private static bool TickSends(BlaziumEventSender sender)
        {
            sender.Tick();
            return service.Sent.Count > 0;
        }

        private static void Facade()
        {
            BlaziumEventSender sender = Fresh(false);
            BlaziumAnalytics.Use(null);
            BlaziumAnalytics.WithoutLibrary = true;
            Check(BlaziumAnalytics.LevelStart("w1").Contains("NOT_CONFIGURED") && BlaziumAnalytics.SetConsent("true").Contains("NOT_CONFIGURED"), "without the ids each call says so");
            Check(BlaziumAnalytics.Configure("", "build-1").Contains("BAD_REQUEST"), "both ids are needed");
            BlaziumAnalytics.Use(sender);
            Check(BlaziumAnalytics.StartSession().Contains("consent_required"), "no session before the choice");
            BlaziumAnalytics.SetConsent(false, true, false, true);
            Check(sender.Waiting == 2, "it starts with the choice");
            BlaziumAnalytics.LevelStart("w\n1");
            BlaziumAnalytics.CurrencyEarned("gold", 0.1);
            BlaziumAnalytics.Purchase("USD", 499, "sword", "{\"store\":\"steam\"}");
            BlaziumAnalytics.AdEvent("shown", "banner");
            BlaziumAnalytics.ErrorEvent("warning", "low memory");
            BlaziumAnalytics.Screen("shop");
            BlaziumAnalytics.EndSession();
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            BlaziumAnalytics.FlushEvents();
            string body = service.Sent[0].Body;
            Check(Count(service.Sent[0]) == 9 && body.Contains("\"level\":\"w\\n1\"") && body.Contains("\"amount\":0.1") && body.Contains("\"store\":\"steam\"") && body.Contains("\"screen\":\"shop\"") && body.Contains("\"session_end\""), "each call reaches the sender: " + body);
            Check(BlaziumUser.RecordStandardEvents("build-1").Contains("\"queued\":true"), "the standard events start a session");
        }

        private static int Count(BlaziumSapiRequest request)
        {
            return request.Body.Split(new[] { "\"event_id\"" }, StringSplitOptions.None).Length - 1;
        }

        private static string Id(BlaziumSapiRequest request)
        {
            return BlaziumJson.Field(request.Body, "event_id");
        }

        private static string Files()
        {
            string dir = Path.Combine(folder, "blazium-events", "game-1");
            if (!Directory.Exists(dir))
            {
                return string.Empty;
            }
            List<string> names = new List<string>();
            foreach (string path in Directory.GetFiles(dir))
            {
                names.Add(Path.GetFileName(path));
            }
            return string.Join(",", names.ToArray());
        }

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, "sender: " + what);
        }
    }
}
