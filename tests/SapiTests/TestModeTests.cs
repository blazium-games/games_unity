using System;
using System.Collections;
using System.Collections.Generic;
using Blazium.Games;

namespace Blazium.Games.Tests
{
    internal static class TestModeTests
    {
        private static readonly List<string> lines = new List<string>();
        private static int problems;

        internal static void Run()
        {
            Action<IEnumerator> before = BlaziumApi.RunConnect;
            FakeTransport service = new FakeTransport();
            BlaziumApi.RunConnect = Finish;
            try
            {
                Program.Check(!BlaziumTestMode.Enabled, "test mode is off outside the editor");
                BlaziumTestMode.Transport = service;
                BlaziumTestMode.GameUid = "game-1";
                BlaziumTestMode.BuildId = "build-1";
                Program.Check(BlaziumTestMode.Record("level_1", "") == null && service.Sent.Count == 0, "a player's build does not use it");

                BlaziumTestMode.Enabled = true;
                BlaziumTestMode.Log = delegate (string line, bool problem) { lines.Add(line); problems += problem ? 1 : 0; };
                string answer = Record(service, 202, "{\"ok\":true,\"count\":1,\"rejected\":[],\"results\":[{\"index\":0,\"event\":\"level_1\",\"ok\":true}]}", "level_1", "{\"note\":\"a \\\"b\\\" \u00e9\"}");
                Program.Check(answer == "{\"ok\":true,\"data\":{\"test\":true}}", "the game gets an answer at once");
                BlaziumSapiRequest sent = service.Sent[0];
                Program.Check(sent.Method == "POST" && sent.Url == "https://api.blazium.online/api/v1/public/events", "sent to the public route");
                Program.Check(sent.Headers["X-App-Id"] == "game-1" && sent.Headers["X-Build-Id"] == "build-1", "names the game and the build");
                Program.Check(sent.Body == "{\"editor_test\":true,\"partial\":true,\"events\":[{\"event\":\"level_1\",\"anonymous\":true,\"properties\":{\"note\":\"a \\\"b\\\" \u00e9\"}}]}", "marked as a test: " + sent.Body);
                Program.Check(problems == 0 && Last() == "[Blazium test] level_1: accepted.", "an accepted event is printed");

                Record(service, 202, "{\"ok\":true,\"count\":1,\"rejected\":[],\"results\":[{\"index\":0,\"event\":\"level_complete\",\"ok\":true,\"warnings\":[{\"field\":\"scroe\",\"reason\":\"unknown field\",\"message\":\"level_complete has no field scroe. Did you mean score?\"}]}]}", "level_complete", "{\"scroe\":1}");
                Program.Check(problems == 1 && Last() == "[Blazium test] level_complete: accepted, but level_complete has no field scroe. Did you mean score?", "a misspelled field is printed: " + Last());

                int count = lines.Count;
                Record(service, 202, "{\"ok\":true,\"count\":0,\"rejected\":[{\"code\":4158,\"index\":0,\"message\":\"unknown event\"}],\"results\":[{\"index\":0,\"ok\":false,\"message\":\"unknown event\"}]}", "boss_killed", null);
                Program.Check(lines.Count == count + 1 && Last() == "[Blazium test] boss_killed: refused. unknown event", "a refused event is printed once");

                Record(service, 403, "{\"success\":false,\"error\":{\"code\":4030,\"message\":\"Unknown build id for this app\"}}", "level_1", "");
                Program.Check(Last() == "[Blazium test] level_1: refused. Unknown build id for this app", "a wrong build is printed");
                Record(service, 502, "<html>", "level_1", "");
                Program.Check(Last() == "[Blazium test] level_1: refused. The service answered 502.", "an answer that is not JSON is printed");
                Record(service, 0, "", "level_1", "");
                Program.Check(Last() == "[Blazium test] level_1: not sent. The service could not be reached.", "no network is printed");

                count = service.Sent.Count;
                Program.Check(BlaziumUser.RecordEvent("level_1", "[1]").Contains("BAD_REQUEST") && service.Sent.Count == count, "fields must be an object");

                BlaziumAnalytics.Purchase("USD", 499, "sword", "{\"store\":\"steam\"}");
                sent = service.Sent[service.Sent.Count - 1];
                Program.Check(service.Sent.Count == count + 1 && sent.Body == "{\"editor_test\":true,\"partial\":true,\"events\":[{\"event\":\"purchase\",\"anonymous\":true,\"properties\":{\"currency\":\"USD\",\"amount\":499,\"item_id\":\"sword\",\"store\":\"steam\"}}]}", "a typed call is a test too: " + sent.Body);
                BlaziumAnalytics.StartSession();
                Program.Check(service.Sent.Count == count + 2 && service.Sent[count + 1].Body.Contains("\"session_start\""), "a session starts as a test");
                Program.Check(BlaziumAnalytics.EndSession().Contains("\"test\":true") && service.Sent.Count == count + 2, "and its end does not reach the library");

                BlaziumTestMode.BuildId = "";
                BlaziumUser.RecordStandardEvents("build-2");
                sent = service.Sent[service.Sent.Count - 1];
                Program.Check(sent.Headers["X-Build-Id"] == "build-2" && sent.Body.Contains("\"session_start\""), "RecordStandardEvents names the build");

                BlaziumUser.RecordStandardEvents("build-3");
                Program.Check(service.Sent[service.Sent.Count - 1].Headers["X-Build-Id"] == "build-3", "and a later call can name another build");
                BlaziumUser.RecordEvent("level_1");
                Program.Check(service.Sent[service.Sent.Count - 1].Headers["X-Build-Id"] == "build-2", "the first build is kept for the other events");

                BlaziumTestMode.BuildId = "";
                BlaziumTestMode.Enabled = false;
                Program.Check(BlaziumTestMode.Record("session_start", "", "build-4") == null && BlaziumTestMode.BuildId == "", "nothing is kept while it is off");
                BlaziumTestMode.Enabled = true;
                BlaziumTestMode.BuildId = "build-1";
                Record(service, 202, "{\n \"count\": 1,\n \"message\":\n\t\"look here\"}", "level_1", "");
                Program.Check(Last() == "[Blazium test] level_1: accepted, but look here", "an answer with line breaks is read");
                BlaziumTestMode.BuildId = "";
                count = lines.Count;
                Program.Check(BlaziumTestMode.Record("level_1", "") == null && BlaziumTestMode.Record("level_1", "") == null, "without ids the event goes the normal way");
                Program.Check(lines.Count == count + 1 && Last().Contains("BlaziumTestMode.BuildId"), "and that is said once");
            }
            finally
            {
                BlaziumTestMode.Reset();
                BlaziumApi.RunConnect = before;
            }
        }

        private static string Record(FakeTransport service, int status, string body, string name, string fields)
        {
            service.Replies.Enqueue(FakeTransport.Reply(status, body));
            return BlaziumUser.RecordEvent(name, fields);
        }

        private static string Last()
        {
            return lines[lines.Count - 1];
        }

        internal static void Finish(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                IEnumerator inner = routine.Current as IEnumerator;
                if (inner != null)
                {
                    Finish(inner);
                }
            }
        }
    }
}
