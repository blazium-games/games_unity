using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    // Reports of C# exceptions, with a made-up service and clock.
    internal static class ErrorReportTests
    {
        private const string Stack = "Harbor.Player.Update () (at Assets/Scripts/Player.cs:42)\nHarbor.Game.Loop () (at Assets/Scripts/Game.cs:7)\n";
        private const string Accepted = "{\"ok\":true,\"count\":1,\"stored\":1,\"rejected\":[]}";
        private static FakeTransport service;
        private static long clock;
        private static long uptime;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            Func<long> now = BlaziumEventSender.Now;
            Func<long> running = BlaziumEventSender.Running;
            BlaziumApi.RunConnect = TestModeTests.Finish;
            BlaziumEventSender.Now = delegate { return clock; };
            BlaziumEventSender.Running = delegate { return uptime; };
            try
            {
                Consent();
                Report();
                Retries();
                Limits();
                Parsing();
                Facade();
            }
            finally
            {
                BlaziumErrors.Reset();
                BlaziumAnalytics.Use(null);
                BlaziumApi.RunConnect = before;
                BlaziumEventSender.Now = now;
                BlaziumEventSender.Running = running;
            }
        }

        private static void Fresh(bool agreed)
        {
            BlaziumErrors.Reset();
            service = new FakeTransport();
            clock = 1798070400;
            uptime = 100;
            BlaziumErrors.Start("game-1", "build-1", "https://api.test", service, "windows", "x86_64", "Unity 2022.3.1f1", false);
            if (agreed)
            {
                BlaziumErrors.Consent("{\"errors\":true}", "{\"ok\":true}");
            }
        }

        private static void Later(int seconds = 60)
        {
            uptime += seconds;
            clock += seconds;
            BlaziumErrors.Tick();
        }

        private static string Id(string body)
        {
            return BlaziumJson.Field(body, "id");
        }

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, "errors: " + what);
        }

        private static void Consent()
        {
            BlaziumErrors.Reset();
            BlaziumErrors.Add("Exception: early", Stack);
            Check(!BlaziumWebHost.Ok(BlaziumErrors.Start("", "", "https://api.test", new FakeTransport(), "windows", "x86_64", "Unity", false)), "ids are needed");

            Fresh(false);
            BlaziumErrors.Add("Exception: first", Stack);
            Later();
            Check(service.Sent.Count == 0, "nothing is sent before the choice");
            BlaziumErrors.Consent("true", "{\"ok\":true}");
            BlaziumErrors.Consent("{\"usage\":true}", "{\"ok\":true}");
            BlaziumErrors.Consent("{\"errors\":true,\"x\":1}", "{\"ok\":false,\"code\":\"BAD_REQUEST\"}");
            Later();
            Check(service.Sent.Count == 0, "only a clear yes to errors counts");
            BlaziumErrors.Consent("{\"errors\":true}", "{\"ok\":true}");
            Later();
            Check(service.Sent.Count == 0, "what happened before the yes was not kept");
            BlaziumErrors.Add("Exception: first", Stack);
            Later();
            Check(service.Sent.Count == 1, "sent after the yes");

            Fresh(true);
            BlaziumErrors.Add("Exception: first", Stack);
            BlaziumErrors.Consent("false", "{\"ok\":true}");
            BlaziumErrors.Consent("{\"errors\":true}", "{\"ok\":true}");
            Later();
            Check(service.Sent.Count == 0, "a refusal deletes what waits");

        }

        private static void Report()
        {
            Fresh(true);
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            BlaziumErrors.Add("NullReferenceException: Object \"door\" is missing", Stack);
            BlaziumErrors.Tick();
            Check(service.Sent.Count == 0, "it waits a moment for more of the same");
            BlaziumErrors.Add("NullReferenceException: Object \"gate\" is missing", Stack);
            Later(5);
            Check(service.Sent.Count == 1, "one request");
            BlaziumSapiRequest sent = service.Sent[0];
            Check(sent.Url == "https://api.test/public/errors" && sent.Method == "POST", "address");
            Check(sent.Headers["X-App-Id"] == "game-1" && sent.Headers["X-Build-Id"] == "build-1", "headers");
            Check(Id(sent.Body).Length == 32, "id");
            string rest = "\"os\":\"windows\",\"arch\":\"x86_64\",\"channel\":\"stable\",\"engine_version\":\"Unity 2022.3.1f1\",\"errors\":[{\"type\":\"NullReferenceException\",\"message\":\"Object \\\"door\\\" is missing\",\"stack\":["
                + "{\"file\":\"res://Assets/Scripts/Player.cs\",\"line\":42,\"function\":\"Harbor.Player.Update\",\"language\":\"C#\"},"
                + "{\"file\":\"res://Assets/Scripts/Game.cs\",\"line\":7,\"function\":\"Harbor.Game.Loop\",\"language\":\"C#\"}],\"count\":2,\"first_in_run\":true,\"time\":1798070400}]}";
            Check(sent.Body.EndsWith(rest, StringComparison.Ordinal), "body: " + sent.Body);
            // The engine, the crash window and the service test against the same file.
            // It is published at https://docs.blazium.games/schemas/report-format-v1.json
            string folder = AppContext.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "tests", "report-format-v1.json")))
            {
                folder = Path.GetDirectoryName(folder);
            }
            Check(folder != null, "the shared report format is there");
            JsonNode shared = null;
            foreach (JsonNode report in JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "tests", "report-format-v1.json")))["reports"].AsArray())
            {
                if ((string)report["id"] == "unity_errors")
                {
                    shared = report["body"];
                }
            }
            JsonNode body = JsonNode.Parse(sent.Body);
            shared["id"] = (string)body["id"];
            Check(JsonNode.DeepEquals(shared, body), "the shared report format");
            BlaziumErrors.Add("NullReferenceException: again", Stack);
            Later(10);
            Check(service.Sent.Count == 1, "at most one request in 30 seconds");
            Later(30);
            Check(service.Sent.Count == 2 && service.Sent[1].Body.Contains("\"count\":1,\"first_in_run\":false"), "first_in_run only once");
            Check(Id(service.Sent[1].Body) != Id(sent.Body), "a new id for each batch");
            Later(600);
            Check(service.Sent.Count == 2, "nothing more to send");
        }

        private static void Retries()
        {
            Fresh(true);
            service.Replies.Enqueue(FakeTransport.Reply(503, "{}"));
            service.Replies.Enqueue(FakeTransport.Reply(200, "<html>sign in to the hotel</html>"));
            service.Replies.Enqueue(FakeTransport.Reply(429, "{}", "300"));
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            BlaziumErrors.Add("Exception: a", Stack);
            Later(5);
            BlaziumErrors.Add("Exception: a", Stack);
            Later(30);
            Check(service.Sent.Count == 1, "it waits longer after a failure");
            Later(600);
            Later(600);
            Check(service.Sent.Count == 3, "sent again: " + service.Sent.Count);
            Later(299);
            Check(service.Sent.Count == 3, "Retry-After is kept");
            Later(1);
            Check(service.Sent.Count == 4 && service.Sent[3].Body == service.Sent[0].Body, "the same batch again, so that it counts once");
            Later(30);
            Check(service.Sent.Count == 5 && service.Sent[4].Body.Contains("\"count\":1"), "what came in the meantime follows");

            Fresh(true);
            service.Replies.Enqueue(FakeTransport.Reply(400, "{\"code\":4002}"));
            BlaziumErrors.Add("Exception: a", Stack);
            Later();
            Later();
            Check(service.Sent.Count == 1, "a refused batch is dropped");
            service.Replies.Enqueue(FakeTransport.Reply(403, "{\"code\":4030}"));
            BlaziumErrors.Add("Exception: a", Stack);
            Later();
            BlaziumErrors.Add("Exception: b", Stack);
            Later();
            Check(service.Sent.Count == 2, "an unknown game stops the reports");

            Fresh(true);
            BlaziumErrors.Add("Exception: a", Stack);
            BlaziumErrors.Tick(true);
            Check(service.Sent.Count == 1, "sent at once when the player leaves the app");
        }

        private static void Limits()
        {
            Fresh(true);
            for (int i = 0; i < 80; i++)
            {
                BlaziumErrors.Add("Exception: x", "Deep.F" + i + " () (at Assets/" + new string('a', 300) + ".cs:1)\n" + string.Concat(System.Linq.Enumerable.Repeat("Deep." + new string('b', 200) + " () (at Assets/" + new string('c', 300) + ".cs:1)\n", 40)));
            }
            service.Replies.Clear();
            for (int i = 0; i < 40; i++)
            {
                service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
                Later();
            }
            int errors = 0;
            foreach (BlaziumSapiRequest request in service.Sent)
            {
                Check(request.Body.Length < 256 * 1024, "size of a request");
                errors += request.Body.Split(new[] { "\"count\":" }, StringSplitOptions.None).Length - 1;
            }
            Check(errors == BlaziumErrors.MaxWaiting, "at most 50 different errors wait: " + errors);
            string frames = BlaziumErrors.Frames(string.Concat(System.Linq.Enumerable.Repeat("A.B ()\n", 100)));
            Check(frames.Split('}').Length - 1 == BlaziumErrors.MaxFrames, "at most 32 frames");
        }

        private static void Parsing()
        {
            Check(BlaziumErrors.Frames("  at Harbor.Player.Update () [0x00012] in E:\\work\\Kim\\harbor\\Assets\\Player.cs:9") == "{\"file\":\"res://Assets/Player.cs\",\"line\":9,\"function\":\"Harbor.Player.Update\",\"language\":\"C#\"}", "a full path keeps only the part in the project");
            Check(!BlaziumErrors.Frames("Lib.Run () (at E:/work/Kim/lib/Run.cs:3)").Contains("Kim"), "a file outside the project is left out");
            Check(BlaziumErrors.Frames("Harbor.Player.Update () (at <0f3c>:0)") == "{\"function\":\"Harbor.Player.Update\",\"language\":\"C#\"}", "a release build has no file");
            Check(BlaziumErrors.Frames("Ui.Menu.Open () (at ./Library/PackageCache/com.unity.ugui@1.0.0/Menu.cs:5)").Contains("res://Library/PackageCache/com.unity.ugui@1.0.0/Menu.cs"), "a package");
            Check(BlaziumErrors.Frames("Rethrow as TypeInitializationException: x (y)\n--- End of stack trace ---\n\n").Length == 0, "lines that are no call");
            Check(BlaziumErrors.Frames("UnityEngine.Debug:LogException(Exception)") == "{\"function\":\"UnityEngine.Debug:LogException\",\"language\":\"C#\"}", "a call without a space");
            string type;
            string text;
            BlaziumErrors.Split("something without a type", out type, out text);
            Check(type == "Exception" && text == "something without a type", "no type");
            BlaziumErrors.Split("KeyNotFoundException: The key: x", out type, out text);
            Check(type == "KeyNotFoundException" && text == "The key: x", "type and text");
            BlaziumErrors.Split(null, out type, out text);
            Check(type == "Exception" && text.Length == 0, "no message");
            Fresh(true);
            BlaziumErrors.Add("Exception: a", "");
            Later();
            Check(service.Sent.Count == 1 && service.Sent[0].Body.Contains("\"function\":\"(no stack trace)\""), "without a stack");
        }

        // The game asks once, with BlaziumAnalytics.SetConsent.
        private static void Facade()
        {
            string folder = Path.Combine(Path.GetTempPath(), "blazium-errors-" + Guid.NewGuid().ToString("N"));
            try
            {
                Dictionary<string, string> device = new Dictionary<string, string>();
                device["os"] = "android";
                device["arch"] = "arm64";
                device["channel"] = "stable";
                Fresh(false);
                BlaziumAnalytics.Use(new BlaziumEventSender("game-1", "build-1", folder, true, false, "https://api.test", new FakeTransport(), device, delegate { }));
                BlaziumErrors.Add("Exception: a", Stack);
                uptime += 60;
                BlaziumAnalytics.Tick();
                Check(service.Sent.Count == 0, "the package asks for consent");
                BlaziumAnalytics.SetConsent(crashes: false, errors: true, performance: false, usage: false);
                BlaziumErrors.Add("Exception: a", Stack);
                uptime += 60;
                BlaziumAnalytics.Tick();
                Check(service.Sent.Count == 1, "SetConsent allows the reports");

                Fresh(false); // the next start on the same device
                BlaziumAnalytics.Use(new BlaziumEventSender("game-1", "build-1", folder, true, false, "https://api.test", new FakeTransport(), device, delegate { }));
                BlaziumErrors.Add("Exception: a", Stack);
                BlaziumAnalytics.Paused(true);
                Check(service.Sent.Count == 1, "the saved choice counts at the next start");
                BlaziumErrors.Add("Exception: a", Stack);
                BlaziumAnalytics.DeleteMyData();
                uptime += 60;
                BlaziumAnalytics.Tick();
                Check(service.Sent.Count == 1, "DeleteMyData deletes what waits");
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
