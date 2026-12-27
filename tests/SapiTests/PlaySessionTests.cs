using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    // Play sessions of the sender for Android, iOS, tvOS and macOS. The clock and the service are made up.
    internal static class PlaySessionTests
    {
        private const string Yes = "{\"usage\":true,\"errors\":true}";
        private const string Mark = "\"sessions_agreed\":true";
        private static string folder;
        private static FakeTransport service;
        private static long clock = 1798070400;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            Func<long> now = BlaziumEventSender.Now;
            Func<long> running = BlaziumEventSender.Running;
            BlaziumApi.RunConnect = TestModeTests.Finish;
            BlaziumEventSender.Now = delegate { return clock; };
            BlaziumEventSender.Running = delegate { return clock; };
            folder = Path.Combine(Path.GetTempPath(), "blazium-plays-" + Guid.NewGuid().ToString("N"));
            try
            {
                Answers();
                Alive();
                NewAnswer();
                Killed();
                Facade();
            }
            finally
            {
                BlaziumAnalytics.Use(null);
                BlaziumApi.RunConnect = before;
                BlaziumEventSender.Now = now;
                BlaziumEventSender.Running = running;
                Clean();
            }
        }

        private static void Clean()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        private static BlaziumEventSender Start(bool requireConsent = true)
        {
            service = new FakeTransport();
            for (int i = 0; i < 20; i++)
            {
                service.Replies.Enqueue(FakeTransport.Reply(202, "{\"ok\":true,\"count\":1,\"rejected\":[]}"));
            }
            Dictionary<string, string> device = new Dictionary<string, string>();
            device["os"] = "android";
            device["arch"] = "arm64";
            device["channel"] = "stable";
            return new BlaziumEventSender("game-1", "build-1", folder, requireConsent, false, "https://api.test", service, device, delegate { });
        }

        private static BlaziumEventSender Fresh(bool requireConsent = true)
        {
            Clean();
            return Start(requireConsent);
        }

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, "play session: " + what);
        }

        private static string Sent()
        {
            string all = string.Empty;
            foreach (BlaziumSapiRequest request in service.Sent)
            {
                all += request.Body + "\n";
            }
            service.Sent.Clear();
            return all;
        }

        private static void Answers()
        {
            BlaziumEventSender sender = Fresh();
            sender.StartSession();
            clock += 200;
            sender.Tick();
            Check(service.Sent.Count == 0 && !Directory.Exists(folder), "nothing without an answer");
            Check(sender.SetConsent("{\"errors\":true}", 2).Contains("BAD_REQUEST"), "an answer to a text names usage");

            sender.SetConsent(Yes);
            sender.StartSession();
            clock += 200;
            sender.Tick();
            string sent = Sent();
            Check(sent.Contains("session_start") && !sent.Contains("agreed") && !sent.Contains("session_alive"), "a plain yes is no yes to play sessions: " + sent);

            sender.SetConsent(Yes, 1);
            clock += 200;
            sender.Tick();
            Check(!Sent().Contains("agreed"), "nor is a yes to the older text");

            sender = Fresh();
            sender.SetConsent("false", 2);
            sender.StartSession();
            clock += 200;
            sender.Tick();
            sender.Flush();
            Check(service.Sent.Count == 0 && sender.Waiting == 0, "nothing after a no");

            // A setting of the game is not the answer of the player.
            sender = Fresh(false);
            sender.SetConsent("{\"errors\":true}");
            sender.StartSession();
            Check(!sender.SessionAgreed && sender.AgreedSession.Length == 0, "an answer about errors is no yes to usage");
            sender = Start(false);
            Check(!sender.SessionAgreed, "also after a restart");
        }

        private static void Alive()
        {
            BlaziumEventSender sender = Fresh();
            sender.SetConsent(Yes, 2);
            sender.SetScene("Harbor");
            sender.StartSession();
            sender.Record("error_event", "{\"severity\":\"error\",\"message\":\"x\"}");
            sender.Record("shot", "{\"agreed\":true,\"sessions_agreed\":true}");
            sender.Flush();
            string sent = Sent();
            Check(sent.Contains(Mark + ",\"events\"") && !sent.Contains("session_alive"), "the first request carries the mark: " + sent);
            clock += 59;
            sender.Tick();
            Check(service.Sent.Count == 0, "no sign of life before a minute");
            clock += 1;
            sender.Tick();
            sent = Sent();
            Check(sent.Contains(Mark) && sent.Contains("\"event\":\"session_alive\",\"session_id\":\"" + sender.AgreedSession + "\"")
                && sent.Contains("\"properties\":{\"scene\":\"Harbor\",\"errors\":1}") && !sent.Contains("install_id"), "a sign of life each minute: " + sent);
            Check(sender.Waiting == 0 && !File.Exists(Path.Combine(folder, "blazium-events", "game-1", "events.jsonl")), "it is never stored");

            service.Replies.Clear();
            service.Replies.Enqueue(FakeTransport.Reply(0, ""));
            clock += 60;
            sender.Tick();
            clock += 10;
            sender.Tick();
            Check(service.Sent.Count == 1, "a lost one is not sent again");
            sender.Pause();
            Sent();
            clock += 300;
            sender.Tick();
            Check(service.Sent.Count == 0, "none while the player is away");
            Check(sender.Record("session_alive", "").Contains("BAD_REQUEST"), "the game cannot send it");

            sender = Fresh();
            sender.SetConsent("{\"usage\":true}", 2);
            sender.StartSession();
            clock += 60;
            sender.Tick();
            Check(Sent().Contains("\"properties\":{}}"), "no number of errors without a yes to errors");
            service.Replies.Clear();
            service.Replies.Enqueue(FakeTransport.Reply(400, "{\"message\":\"no\"}"));
            clock += 60;
            sender.Tick();
            Check(service.Sent.Count == 1, "a refused sign of life does not repeat");
        }

        private static void NewAnswer()
        {
            BlaziumEventSender sender = Fresh();
            sender.SetConsent(Yes);
            sender.StartSession();
            string first = sender.AgreedSession;
            sender.Record("level_1", "");
            sender.SetConsent(Yes, 2);
            string second = sender.AgreedSession;
            sender.Record("level_2", "");
            Check(first.Length == 32 && second.Length == 32 && first != second, "the new yes begins a new session");
            sender = Start(); // the marks survive a restart
            sender.Flush();
            Check(service.Sent.Count == 2, "agreed and other events go in separate requests: " + service.Sent.Count);
            string old = service.Sent[0].Body;
            string agreed = service.Sent[1].Body;
            Check(!old.Contains("agreed") && old.Contains("level_1") && old.Contains("session_end") && !old.Contains(second), "the old session ends under its old answer: " + old);
            Check(agreed.Contains(Mark) && agreed.Contains("level_2") && !agreed.Contains(first) && !agreed.Contains("{\"agreed\""), "the mark itself is not sent: " + agreed);

            sender = Fresh();
            sender.SetConsent(Yes, 2);
            sender.StartSession();
            first = sender.AgreedSession;
            sender.SetConsent(Yes);
            Check(sender.AgreedSession == first, "the same yes again changes nothing");
            sender.Flush();
            sender.Record("level_3", "");
            Sent();
            sender.Flush();
            Check(Sent().Contains(Mark), "and keeps the words that the player read");
            sender.ResetInstallId();
            Check(sender.AgreedSession.Length == 32 && sender.AgreedSession != first, "a new installation gets a new session");
            sender.SetConsent("{\"usage\":false}");
            sender.SetConsent(Yes);
            sender.StartSession();
            sender.Flush();
            Check(!Sent().Contains("agreed"), "a plain yes after a no is a plain yes");
        }

        private static void Killed()
        {
            BlaziumEventSender sender = Fresh();
            sender.SetConsent(Yes, 2);
            sender.StartSession();
            string id = sender.AgreedSession;
            sender.Flush();
            sender = Start();
            sender.StartSession();
            sender.Flush();
            string sent = Sent();
            Check(sent.Contains(Mark) && sent.Contains("\"recovered\"") && sent.Contains(id) && service.Sent.Count == 0, "a killed run that was agreed: " + sent);

            sender = Fresh();
            sender.SetConsent(Yes);
            sender.StartSession();
            id = sender.AgreedSession;
            sender.Flush();
            sender = Start();
            sender.SetConsent(Yes, 2);
            sender.StartSession();
            sender.Flush();
            Check(service.Sent.Count == 2 && service.Sent[0].Body.Contains(id) && !service.Sent[0].Body.Contains("agreed") && !service.Sent[1].Body.Contains(id), "a killed run under the older answer is no play session");
        }

        private static void Facade()
        {
            BlaziumEventSender sender = Fresh();
            BlaziumAnalytics.Use(sender);
            BlaziumAnalytics.StartSession();
            Check(BlaziumAnalytics.SetConsentForText(Yes, 0).Contains("BAD_REQUEST") && BlaziumAnalytics.SetConsentForText("{\"errors\":true}", 2).Contains("BAD_REQUEST") && !sender.SessionAgreed, "a number and usage are needed");
            BlaziumAnalytics.SetScene("Canyon");
            BlaziumAnalytics.Tick();
            BlaziumAnalytics.SetConsentForText(Yes, BlaziumAnalytics.PlaySessionText);
            Check(BlaziumAnalytics.AgreedSession.Length == 32, "the session starts with the yes");
            clock += 60;
            BlaziumAnalytics.Tick();
            Check(Sent().Contains("\"scene\":\"Canyon\""), "the scene of the game goes along");
            BlaziumAnalytics.EndSession();
            BlaziumAnalytics.FlushEvents();
            string sent = Sent();
            Check(sent.Contains(Mark) && sent.Contains("\"clean\""), "a clean end is part of the play session: " + sent);

            FakeWebHost page = new FakeWebHost();
            BlaziumAnalytics.Use(null);
            BlaziumWebHost.Install(page);
            BlaziumAnalytics.ReloadWebChoice();
            BlaziumAnalytics.SetScene("Menu");
            BlaziumAnalytics.Tick();
            Check(page.Calls.Count == 0, "browser: the page hears no scene before an answer");
            BlaziumAnalytics.SetConsent(Yes);
            Check(Last(page) == "analytics.setConsent {\"analytics\":true}" && page.Calls.Count == 1, "browser: a plain yes is no yes to play sessions: " + Last(page));
            BlaziumAnalytics.SetScene("Dock \"A\"\n");
            BlaziumAnalytics.SetConsentForText(Yes, 2);
            Check(page.Calls.Count == 3 && page.Calls[1] == "analytics.setConsent" && Last(page) == "analytics.setConsentFromWindow {\"text_version\":2,\"usage\":true,\"scene\":\"Dock \\\"A\\\"\\n\"}", "browser: the page gets the yes, then the answer to the words with the scene: " + Last(page));
            BlaziumAnalytics.Tick();
            Check(page.Calls.Count == 3, "browser: the same scene is told once");
            BlaziumAnalytics.SetScene("Canyon");
            BlaziumAnalytics.Tick();
            Check(page.Calls.Count == 4 && Last(page) == "analytics.setScene {\"scene\":\"Canyon\"}", "browser: a new scene goes along: " + Last(page));
            BlaziumAnalytics.SetConsentForText("{\"usage\":false,\"errors\":true}", 2);
            BlaziumAnalytics.SetScene("Harbor");
            BlaziumAnalytics.Tick();
            Check(page.Calls.Count == 5 && Last(page) == "analytics.setConsent {\"analytics\":false}", "browser: a no is a no, and no scene follows: " + Last(page));
            BlaziumWebHost.Reset();
            BlaziumAnalytics.ReloadWebChoice();
            BlaziumAnalytics.SetScene(string.Empty);
        }

        private static string Last(FakeWebHost page)
        {
            return page.Calls[page.Calls.Count - 1] + " " + page.CallParams[page.CallParams.Count - 1];
        }
    }
}
