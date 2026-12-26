using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    // Remote config on Android, iOS, tvOS and macOS with a made-up service, and in a browser with a made-up page.
    internal static class RemoteConfigTests
    {
        private const string Answer = "{\"success\":true,\"data\":{\"version\":\"3\",\"channel\":\"stable\",\"values\":{\"gold\":50,\"price\":1.5,\"name\":\"a \\\"b\\\"\",\"hard\":true,\"waves\":[1,2]},"
            + "\"experiments\":[{\"experiment_id\":\"prices\",\"experiment_variant\":\"cheap\"},{\"experiment_id\":\"\"}]}}";
        private static FakeTransport service;
        private static string folder;
        private static long uptime = 1000;
        private static int updates;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            Func<long> running = BlaziumEventSender.Running;
            BlaziumApi.RunConnect = TestModeTests.Finish;
            BlaziumEventSender.Running = delegate { return uptime; };
            folder = Path.Combine(Path.GetTempPath(), "blazium-config-" + Guid.NewGuid().ToString("N"));
            BlaziumRemoteConfig.Updated += Count;
            try
            {
                Phone();
                Page();
            }
            finally
            {
                BlaziumRemoteConfig.Updated -= Count;
                BlaziumRemoteConfig.Reset();
                BlaziumWebHost.Reset();
                BlaziumAnalytics.Use(null);
                BlaziumApi.RunConnect = before;
                BlaziumEventSender.Running = running;
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        private static void Count()
        {
            updates++;
        }

        private static BlaziumEventSender Start()
        {
            service = new FakeTransport();
            Dictionary<string, string> device = new Dictionary<string, string>();
            foreach (string field in new[] { "platform=android", "os=android", "arch=arm64", "channel=stable", "language=de-DE" })
            {
                device[field.Split('=')[0]] = field.Split('=')[1];
            }
            BlaziumEventSender sender = new BlaziumEventSender("game-1", "build-1", folder, true, false, "https://api.test", service, device, delegate { });
            BlaziumAnalytics.Use(sender);
            BlaziumRemoteConfig.Reset();
            return sender;
        }

        private static void Reply(int status, string body)
        {
            BlaziumSapiResult reply = FakeTransport.Reply(status, body);
            reply.Etag = status == 200 ? "\"v3\"" : string.Empty;
            service.Replies.Enqueue(reply);
        }

        private static string LastUrl()
        {
            return service.Sent[service.Sent.Count - 1].Url;
        }

        private static string Saved()
        {
            return File.ReadAllText(Path.Combine(folder, "blazium-events", "game-1", "remote_config.json"));
        }

        private static void Phone()
        {
            BlaziumEventSender sender = Start();
            Check(BlaziumRemoteConfig.GetNumber("gold", 7) == 7 && BlaziumRemoteConfig.GetString("name", "x") == "x" && BlaziumRemoteConfig.GetBool("hard", true), "the fallback counts before an answer");

            // Before the choice: values, but no share key and no test.
            Reply(200, Answer);
            BlaziumRemoteConfig.Fetch();
            Check(service.Sent[0].Method == "GET" && LastUrl() == "https://api.test/public/config?app_id=game-1&build_id=build-1&platform=android&channel=stable&language=de-DE", "the question: " + LastUrl());
            BlaziumAnalytics.Tick();
            Check(updates == 1 && BlaziumRemoteConfig.Version == "3", "the game is told once");
            Check(BlaziumRemoteConfig.GetNumber("gold") == 50 && BlaziumRemoteConfig.GetNumber("price") == 1.5 && BlaziumRemoteConfig.GetString("name") == "a \"b\"" && BlaziumRemoteConfig.GetBool("hard") && BlaziumRemoteConfig.GetJson("waves") == "[1,2]", "typed values");
            Check(BlaziumRemoteConfig.GetNumber("name", 4) == 4 && BlaziumRemoteConfig.GetString("gold", "x") == "x" && !BlaziumRemoteConfig.GetBool("gold") && BlaziumRemoteConfig.GetJson("gold") == "{}", "another type gives the fallback");
            Check(sender.ConfigState().Contains("\"experiments\":{}") && sender.InstallId.Length == 0, "no test before the choice");

            // A yes asks again, now with a share key and never with the install id.
            BlaziumAnalytics.SetConsent(true, true, true, true);
            Reply(200, Answer);
            BlaziumAnalytics.Tick();
            Check(service.Sent.Count == 2 && LastUrl().Contains("&new_player=true&rollout_key=") && !LastUrl().Contains(sender.InstallId), "the player gets a share key: " + LastUrl());
            Check(service.Sent[1].Headers["If-None-Match"] == "\"v3\"", "the version is asked for");
            BlaziumAnalytics.TrackEvent("bought", "{\"experiments\":\"own\"}");
            Reply(202, "{\"ok\":true,\"count\":1,\"rejected\":[]}");
            BlaziumAnalytics.FlushEvents();
            string body = service.Sent[2].Body;
            Check(body.Contains("\"experiments\":{\"prices\":\"cheap\"}") && body.Contains("\"config_version\":\"3\"") && !body.Contains("own"), "an event names the test: " + body);

            // Every five minutes. An unchanged or failed answer keeps the values.
            BlaziumAnalytics.Tick();
            Check(service.Sent.Count == 3, "not asked again at once");
            foreach (int status in new[] { 304, 500, 0 })
            {
                uptime += 300;
                Reply(status, string.Empty);
                BlaziumAnalytics.Tick();
            }
            Check(service.Sent.Count == 6 && BlaziumRemoteConfig.GetNumber("gold") == 50 && sender.ConfigState().Contains("cheap"), "the values stay");

            // A start without network.
            string id = sender.InstallId;
            sender = Start();
            Check(BlaziumRemoteConfig.GetNumber("gold") == 50 && sender.ConfigState().Contains("\"prices\":\"cheap\"") && !Saved().Contains(id), "the last answer is used at the next start");

            // A new id and a refusal end the test, here and in the file.
            BlaziumAnalytics.ResetInstallId();
            Check(sender.ConfigState().Contains("\"experiments\":{}") && !Saved().Contains("cheap"), "a new id ends the test");
            Reply(200, Answer);
            BlaziumRemoteConfig.Fetch();
            Check(sender.ConfigState().Contains("cheap"), "the new id gets its own version");
            BlaziumAnalytics.SetConsent(false, false, false, false);
            Check(sender.ConfigState().Contains("\"experiments\":{}") && !Saved().Contains("cheap") && Saved().Contains("\"gold\":50"), "a refusal ends the test and keeps the values");
            Reply(200, "<html>hotel</html>");
            BlaziumRemoteConfig.Fetch();
            Check(!LastUrl().Contains("rollout_key") && !LastUrl().Contains("new_player") && BlaziumRemoteConfig.GetNumber("gold") == 50, "nothing about the player after a refusal");
        }

        private static void Page()
        {
            BlaziumAnalytics.Use(null);
            BlaziumRemoteConfig.Reset();
            updates = 0;
            LateWebHost page = new LateWebHost();
            BlaziumWebHost.Install(page);
            BlaziumRemoteConfig.Fetch();
            page.Answer("config.configure", "{\"ok\":true,\"data\":{\"version\":\"\",\"values\":{}}}");
            BlaziumAnalytics.Tick();
            Check(updates == 0 && BlaziumRemoteConfig.GetNumber("gold", 7) == 7, "the page has no values yet");
            BlaziumWebHost.PushEvent("config.updated", "{\"version\":\"4\",\"channel\":\"stable\",\"values\":{\"gold\":60}}");
            BlaziumAnalytics.Tick();
            Check(updates == 1 && BlaziumRemoteConfig.GetNumber("gold") == 60 && BlaziumRemoteConfig.Version == "4", "the page tells about new values");
            BlaziumRemoteConfig.Fetch();
            page.Answer("config.refresh", "{\"ok\":false,\"error\":{\"code\":\"OFFLINE\"}}");
            Check(BlaziumRemoteConfig.GetNumber("gold") == 60, "a failed answer keeps them");
        }

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, "config: " + what);
        }
    }
}
