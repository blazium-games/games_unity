using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    // The game's own metrics, with a made-up service and clock.
    // Set BLAZIUM_METRICS_OUT to a file to keep one request for a check against the service.
    internal static class MetricTests
    {
        private const string Accepted = "{\"ok\":true,\"count\":3,\"inserted\":3,\"rejected\":[]}";
        private static FakeTransport service;
        private static List<string> log;
        private static string folder;
        private static long clock;
        private static long uptime;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            Func<long> now = BlaziumEventSender.Now;
            Func<long> running = BlaziumEventSender.Running;
            BlaziumApi.RunConnect = TestModeTests.Finish;
            clock = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BLAZIUM_METRICS_OUT")) ? 1798070400 : DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3000;
            BlaziumEventSender.Now = delegate { return clock; };
            BlaziumEventSender.Running = delegate { return uptime; };
            folder = Path.Combine(Path.GetTempPath(), "blazium-metrics-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                Buckets();
                Windows();
                Refused();
                Consent();
                Retries();
                Restart();
                Limits();
                Facade();
            }
            finally
            {
                BlaziumMetrics.Reset();
                BlaziumAnalytics.Use(null);
                BlaziumApi.RunConnect = before;
                BlaziumEventSender.Now = now;
                BlaziumEventSender.Running = running;
                Directory.Delete(folder, true);
            }
        }

        private static string Saved
        {
            get { return Path.Combine(folder, "blazium-metrics.txt"); }
        }

        private static void Fresh(bool agreed, string build = "build-1", bool keep = false)
        {
            BlaziumMetrics.Reset();
            if (!keep)
            {
                File.Delete(Saved);
            }
            service = new FakeTransport();
            log = new List<string>();
            uptime = 100;
            BlaziumMetrics.Start("game-1", build, "https://api.test", service, folder, "windows", "x86_64", false, false, log.Add);
            if (agreed)
            {
                BlaziumMetrics.Consent("{\"performance\":true}", "{\"ok\":true}");
            }
        }

        private static void Later(int seconds = 300)
        {
            uptime += seconds;
            clock += seconds;
            BlaziumMetrics.Tick();
        }

        private static int CountOf(string text, string part)
        {
            return text.Split(new[] { part }, StringSplitOptions.None).Length - 1;
        }

        private static void Check(bool ok, string what)
        {
            Program.Check(ok, "metrics: " + what);
        }

        private static void Buckets()
        {
            Check(BlaziumMetrics.Bucket(0) == 0 && BlaziumMetrics.Bucket(1) == 80 && BlaziumMetrics.Bucket(12) == 109 && BlaziumMetrics.Bucket(21) == 116 && BlaziumMetrics.Bucket(2e12) == 401, "buckets");
            for (int i = 1; i <= 400; i++)
            {
                double bound = Math.Pow(2, (i - 80) / 8.0);
                Check(BlaziumMetrics.Bucket(bound) == i && BlaziumMetrics.Bucket(bound * 1.0001) == i + 1, "bound of bucket " + i);
            }
        }

        private static void Windows()
        {
            Fresh(true);
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            Check(BlaziumMetrics.SetAttributes("{\"difficulty\":\"hard\",\"level\":1}"), "attributes for every value");
            for (int i = 0; i < 3; i++)
            {
                Check(BlaziumMetrics.Count("shots", 2, "count", "{ \"level\" : 7 }"), "count");
            }
            BlaziumMetrics.Gauge("enemies", -4);
            BlaziumMetrics.Gauge("enemies", 10.5);
            foreach (double value in new double[] { 12, 15, 18, 21 })
            {
                BlaziumMetrics.Distribution("load_time", value, "ms");
            }
            Later(299);
            Check(service.Sent.Count == 0, "added up for 5 minutes");
            Later(1);
            Check(service.Sent.Count == 1, "one request");
            BlaziumSapiRequest sent = service.Sent[0];
            Check(sent.Url == "https://api.test/public/metrics" && sent.Method == "POST" && sent.Headers["X-App-Id"] == "game-1" && sent.Headers["X-Build-Id"] == "build-1", "address and headers");
            Check(sent.Body.StartsWith("{\"os\":\"windows\",\"arch\":\"x86_64\",\"channel\":\"stable\",\"windows\":[{\"id\":\"", StringComparison.Ordinal), "head: " + sent.Body);
            string time = ",\"start\":" + (clock - 300) + ",\"end\":" + clock;
            Check(sent.Body.Contains("\"name\":\"shots\",\"type\":\"counter\",\"unit\":\"count\",\"scene\":\"\",\"attributes\":{\"difficulty\":\"hard\",\"level\":7}" + time + ",\"count\":3,\"sum\":6,\"min\":2,\"max\":2}"), "counter: " + sent.Body);
            Check(sent.Body.Contains("\"attributes\":{\"difficulty\":\"hard\",\"level\":1}" + time + ",\"count\":2,\"sum\":6.5,\"min\":-4,\"max\":10.5}"), "gauge");
            Check(sent.Body.Contains(",\"count\":4,\"sum\":66,\"min\":12,\"max\":21,\"buckets\":[[109,1],[112,1],[114,1],[116,1]]}"), "distribution");
            string file = Environment.GetEnvironmentVariable("BLAZIUM_METRICS_OUT");
            if (!string.IsNullOrEmpty(file))
            {
                File.WriteAllText(file, sent.Body);
            }
            Later();
            Check(service.Sent.Count == 1 && !File.Exists(Saved), "nothing more to send");
        }

        private static void Refused()
        {
            Fresh(true);
            Check(!BlaziumMetrics.Count("Shots") && !BlaziumMetrics.Count("a\n") && !BlaziumMetrics.Count(null), "name");
            Check(!BlaziumMetrics.Gauge("a", 1, "") && !BlaziumMetrics.Gauge("a", double.NaN) && !BlaziumMetrics.Gauge("a", double.NegativeInfinity), "unit and value");
            Check(!BlaziumMetrics.Count("a", -1) && !BlaziumMetrics.Distribution("a", -1, "ms"), "below zero");
            foreach (string bad in new[] { "[]", "{\"Bad Key\":1}", "{\"k\":[]}", "{\"k\":null}", "{\"k\":abc}", "{\"k\":01}", "{\"k\":1e999}", "{\"k\":1", "{\"a\":1,\"b\":1,\"c\":1,\"d\":1,\"e\":1,\"f\":1,\"g\":1,\"h\":1,\"i\":1}" })
            {
                Check(!BlaziumMetrics.Gauge("a", 1, "count", bad), "attributes " + bad);
            }
            Check(BlaziumMetrics.Gauge("a", 1) && !BlaziumMetrics.Count("a") && !BlaziumMetrics.Gauge("a", 1, "ms"), "a metric keeps its kind and unit");
            int lines = log.Count;
            BlaziumMetrics.Count("Shots");
            Check(lines > 0 && log.Count == lines && log[0].Contains("Shots"), "each reason is said once");
            Check(BlaziumMetrics.Gauge("b", 1, "count", "{\"k\":\"a \\\"b\\\" \\u00e4\"}"), "text with marks");
            Later();
            Check(service.Sent[0].Body.Contains("{\"k\":\"a \\\"b\\\" "), "text is written again: " + service.Sent[0].Body);
        }

        private static void Consent()
        {
            BlaziumMetrics.Reset();
            Check(!BlaziumMetrics.Count("a"), "nothing before Enable");
            Check(!BlaziumWebHost.Ok(BlaziumMetrics.Start("", "", "https://api.test", new FakeTransport(), folder, "windows", "x86_64", false, false, null)), "ids are needed");
            Fresh(false);
            Check(!BlaziumMetrics.Count("a"), "nothing before the choice");
            BlaziumMetrics.Consent("true", "{\"ok\":true}");
            BlaziumMetrics.Consent("{\"usage\":true}", "{\"ok\":true}");
            BlaziumMetrics.Consent("{\"performance\":true,\"x\":1}", "{\"ok\":false,\"code\":\"BAD_REQUEST\"}");
            Check(!BlaziumMetrics.Count("a"), "only a clear yes to performance counts");
            BlaziumMetrics.Consent("{\"performance\":true}", "{\"ok\":true}");
            Check(BlaziumMetrics.Count("a"), "counted after the yes");
            BlaziumMetrics.Save();
            Check(File.Exists(Saved), "saved when the game closes");
            BlaziumMetrics.Consent("false", "{\"ok\":true}");
            Check(!File.Exists(Saved) && !BlaziumMetrics.Count("a"), "a refusal deletes the file");
            BlaziumMetrics.Consent("{\"performance\":true}", "{\"ok\":true}");
            Later();
            Check(service.Sent.Count == 0, "and what waits");
        }

        private static void Retries()
        {
            Fresh(true);
            service.Replies.Enqueue(FakeTransport.Reply(503, "{}"));
            service.Replies.Enqueue(FakeTransport.Reply(200, "<html>sign in to the hotel</html>"));
            service.Replies.Enqueue(FakeTransport.Reply(429, "{}", "900"));
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            BlaziumMetrics.Count("a");
            Later();
            Later(30);
            Check(service.Sent.Count == 1, "it waits longer after a failure");
            Later(30);
            Later(120);
            Check(service.Sent.Count == 3, "sent again: " + service.Sent.Count);
            Later(899);
            Check(service.Sent.Count == 3, "Retry-After is kept");
            Later(1);
            Check(service.Sent.Count == 4 && service.Sent[3].Body == service.Sent[0].Body, "the same windows again, so that they count once");
            Later(3000);
            Check(service.Sent.Count == 4, "and then no more");

            service.Replies.Enqueue(FakeTransport.Reply(400, "{\"message\":\"no\"}"));
            BlaziumMetrics.Count("a");
            Later();
            Later();
            Check(service.Sent.Count == 5, "a refused request is dropped");
            service.Replies.Enqueue(FakeTransport.Reply(403, "{\"code\":4033}"));
            BlaziumMetrics.Count("a");
            Later();
            Check(service.Sent.Count == 6 && !BlaziumMetrics.Count("a") && !File.Exists(Saved), "a school project stops the metrics");
        }

        private static void Restart()
        {
            Fresh(true);
            BlaziumMetrics.Count("a");
            BlaziumMetrics.Save();
            string id = BlaziumJson.Field(File.ReadAllText(Saved).Split('\t')[3], "id");
            Fresh(false, "build-2", true);
            Later();
            Check(service.Sent.Count == 0 && File.Exists(Saved), "the file waits for the choice");
            BlaziumMetrics.Consent("{\"performance\":true}", "{\"ok\":true}");
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
            BlaziumMetrics.Count("a");
            Later();
            Later(1);
            Check(service.Sent.Count == 2 && service.Sent[0].Headers["X-Build-Id"] == "build-1" && service.Sent[0].Body.Contains(id), "the windows of the last run go with their own build and id");
            Check(service.Sent[1].Headers["X-Build-Id"] == "build-2" && !service.Sent[1].Body.Contains(id), "then those of this run");

            BlaziumMetrics.Count("a");
            BlaziumMetrics.Save();
            clock += 8 * 24 * 3600;
            Fresh(true, "build-1", true);
            Later();
            Check(service.Sent.Count == 0, "windows older than 7 days are dropped");
            File.WriteAllText(Saved, "broken\nx\ty\tz\t{}\n");
            Fresh(true, "build-1", true);
            BlaziumMetrics.Count("a");
            Later();
            Check(service.Sent.Count == 1, "a broken file is ignored");
        }

        private static void Limits()
        {
            Fresh(true);
            for (int i = 0; i < 250; i++)
            {
                BlaziumMetrics.Gauge("a", i, "count", "{\"n\":" + i + "}");
            }
            for (int round = 0; round < 7; round++)
            {
                BlaziumMetrics.Save();
                for (int i = 0; i < 200; i++)
                {
                    BlaziumMetrics.Gauge("a", i, "count", "{\"n\":" + i + "}");
                }
            }
            service.Replies.Clear();
            int windows = 0;
            for (int i = 0; i < 20; i++)
            {
                service.Replies.Enqueue(FakeTransport.Reply(202, Accepted));
                Later(i == 0 ? 300 : 1);
            }
            foreach (BlaziumSapiRequest request in service.Sent)
            {
                int count = CountOf(request.Body, "\"id\":");
                Check(count <= BlaziumMetrics.MaxBatch && request.Body.Length < 512 * 1024, "size of a request");
                windows += count;
            }
            Check(windows == BlaziumMetrics.MaxWaiting, "at most 1000 windows wait: " + windows);
        }

        // The game asks once, with BlaziumAnalytics.SetConsent.
        private static void Facade()
        {
            Dictionary<string, string> device = new Dictionary<string, string>();
            device["os"] = "android";
            device["arch"] = "arm64";
            device["channel"] = "stable";
            Fresh(false);
            BlaziumAnalytics.Use(new BlaziumEventSender("game-1", "build-1", folder, true, false, "https://api.test", new FakeTransport(), device, delegate { }));
            Check(!BlaziumMetrics.Count("a"), "the package asks for consent");
            BlaziumAnalytics.SetConsent(crashes: false, errors: false, performance: true, usage: false);
            Check(BlaziumMetrics.Count("a"), "SetConsent allows the metrics");
            BlaziumAnalytics.Paused(true);
            Check(service.Sent.Count == 1 && !service.Sent[0].Body.Contains("install_id"), "sent when the player leaves the app, without an id");

            Fresh(false); // the next start on the same device
            BlaziumAnalytics.Use(new BlaziumEventSender("game-1", "build-1", folder, true, false, "https://api.test", new FakeTransport(), device, delegate { }));
            Check(BlaziumMetrics.Count("a"), "the saved choice counts at the next start");
            BlaziumAnalytics.SetConsent(crashes: false, errors: false, performance: true, usage: true);
            BlaziumAnalytics.LevelStart("one");
            BlaziumMetrics.Flush();
            Check(service.Sent.Count == 1 && BlaziumJson.Field(service.Sent[0].Body, "install_id").Length == 32, "the id of the installation with a yes to usage: " + service.Sent[0].Body);
            BlaziumMetrics.Count("a");
            BlaziumMetrics.Save();
            BlaziumAnalytics.DeleteMyData();
            Check(!File.Exists(Saved), "DeleteMyData deletes what waits");
        }
    }
}
