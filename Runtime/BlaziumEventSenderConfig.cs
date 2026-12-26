using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Blazium.Games
{
    // Remote config where the package has to ask itself. Same rules as the library: it works after a "no" too,
    // but only a player who agreed gets a share key and can be in a test. The install id is never sent with it.
    internal sealed partial class BlaziumEventSender
    {
        private const int ConfigEverySeconds = 300;
        private const int MaxConfigBytes = 512 * 1024;
        private const int MaxTests = 5;

        private string configValues = "{}";
        private string configVersion = string.Empty;
        private string configEtag = string.Empty;
        private int configRevision;
        private readonly Dictionary<string, string> tests = new Dictionary<string, string>();
        private bool configWanted;
        private bool configSending;
        private long configNext;
        private int configPlayer; // moves on with the install id, so a late answer is not used for another one

        internal string FetchConfig()
        {
            configWanted = true;
            configNext = 0;
            ConfigTick();
            return "{\"ok\":true,\"fetching\":" + (configSending ? "true" : "false") + "}";
        }

        internal string ConfigState()
        {
            return "{\"ok\":true,\"revision\":" + N(configRevision) + ",\"version\":" + Text(configVersion) + ",\"experiments\":" + Tests() + ",\"values\":" + configValues + "}";
        }

        private void ConfigTick()
        {
            if (configWanted && !configSending && Running() >= configNext)
            {
                configNext = Running() + ConfigEverySeconds;
                BlaziumApi.Pump(AskConfig());
            }
        }

        private IEnumerator AskConfig()
        {
            configSending = true;
            try
            {
                int player = configPlayer;
                BlaziumSapiRequest request = new BlaziumSapiRequest();
                request.Method = "GET";
                request.TimeoutSeconds = 5;
                StringBuilder url = new StringBuilder(apiBase + "/public/config?app_id=" + Uri.EscapeDataString(game) + "&build_id=" + Uri.EscapeDataString(build));
                foreach (string key in new[] { "platform", "channel", "language" })
                {
                    string value;
                    if (device.TryGetValue(key, out value) && !string.IsNullOrEmpty(value))
                    {
                        url.Append("&" + key + "=" + Uri.EscapeDataString(value));
                    }
                }
                if (UsageAllowed)
                {
                    url.Append("&new_player=" + B(sessionCount <= 1));
                    if (installId.Length > 0)
                    {
                        url.Append("&rollout_key=" + ShareKey());
                    }
                }
                request.Url = url.ToString();
                request.Headers["Accept"] = "application/json";
                request.Headers["X-App-Id"] = game;
                request.Headers["X-Build-Id"] = build;
                if (configEtag.Length > 0)
                {
                    request.Headers["If-None-Match"] = configEtag;
                }
                BlaziumSapiResult result = new BlaziumSapiResult();
                yield return transport.Send(request, result);
                if (player != configPlayer)
                {
                    configNext = 0; // ask again for the player as it is now
                }
                else if (result.Status == 200)
                {
                    TakeConfig(result);
                }
            }
            finally
            {
                configSending = false;
            }
        }

        private void TakeConfig(BlaziumSapiResult result)
        {
            Dictionary<string, string> answer = new Dictionary<string, string>();
            if (result.Body.Length > MaxConfigBytes || !Split(result.Body, answer))
            {
                return;
            }
            string data;
            if (!answer.ContainsKey("values") && answer.TryGetValue("data", out data))
            {
                answer.Clear();
                Split(data, answer);
            }
            string values;
            if (!answer.TryGetValue("values", out values) || !BlaziumWebHost.IsObject(values))
            {
                return; // such as the sign-in page of a hotel network
            }
            string before = configVersion + Tests() + configValues;
            configValues = values;
            configVersion = Word(answer, "version");
            configEtag = result.Etag ?? string.Empty;
            tests.Clear();
            string list;
            if (UsageAllowed && installId.Length > 0 && answer.TryGetValue("experiments", out list))
            {
                TakeTests(list);
            }
            if (configRevision == 0 || before != configVersion + Tests() + configValues)
            {
                configRevision++;
            }
            SaveConfig();
        }

        // A list of {experiment_id, experiment_variant}, or the object that SaveConfig writes.
        private void TakeTests(string json)
        {
            Dictionary<string, string> saved = new Dictionary<string, string>();
            if (json.StartsWith("{", StringComparison.Ordinal))
            {
                Split(json, saved);
                foreach (string id in saved.Keys)
                {
                    AddTest(id, Word(saved, id));
                }
                return;
            }
            int i = 1;
            Space(json, ref i);
            while (i < json.Length && json[i] == '{')
            {
                int start = i;
                if (!Skip(json, ref i))
                {
                    return;
                }
                Dictionary<string, string> test = new Dictionary<string, string>();
                if (Split(json.Substring(start, i - start), test))
                {
                    AddTest(Word(test, "experiment_id"), Word(test, "experiment_variant"));
                }
                while (i < json.Length && (json[i] == ',' || char.IsWhiteSpace(json[i])))
                {
                    i++;
                }
            }
        }

        private void AddTest(string id, string name)
        {
            if (id.Length > 0 && id.Length <= 64 && name.Length > 0 && name.Length <= 64 && tests.Count < MaxTests)
            {
                tests[id] = name;
            }
        }

        // The version of a test belongs to the install id that got it.
        private void ForgetTests()
        {
            configPlayer++;
            configNext = 0;
            if (tests.Count > 0)
            {
                tests.Clear();
                configEtag = string.Empty;
                configRevision++;
                SaveConfig();
            }
        }

        private void PutTests(List<string> pairs, HashSet<string> seen)
        {
            if (configVersion.Length > 0)
            {
                Put(pairs, seen, "config_version", Text(configVersion));
            }
            if (tests.Count > 0 && UsageAllowed)
            {
                Put(pairs, seen, "experiments", Tests());
            }
        }

        private string Tests()
        {
            List<string> pairs = new List<string>();
            foreach (KeyValuePair<string, string> test in tests)
            {
                pairs.Add(Text(test.Key) + ":" + Text(test.Value));
            }
            return "{" + string.Join(",", pairs.ToArray()) + "}";
        }

        private void LoadConfig()
        {
            Dictionary<string, string> saved = new Dictionary<string, string>();
            string values;
            if (!Split(Read("remote_config.json"), saved) || !saved.TryGetValue("values", out values) || !BlaziumWebHost.IsObject(values))
            {
                return;
            }
            configValues = values;
            configVersion = Word(saved, "version");
            configEtag = Word(saved, "etag");
            configRevision = 1;
            string list;
            if (UsageAllowed && installId.Length > 0 && saved.TryGetValue("experiments", out list))
            {
                TakeTests(list);
            }
        }

        private void SaveConfig()
        {
            Write("remote_config.json", "{\"version\":" + Text(configVersion) + ",\"etag\":" + Text(configEtag) + ",\"experiments\":" + Tests() + ",\"values\":" + configValues + "}");
        }

        private string ShareKey()
        {
            using (SHA256 sha = SHA256.Create())
            {
                StringBuilder hex = new StringBuilder(64);
                foreach (byte b in sha.ComputeHash(Encoding.UTF8.GetBytes("rc:v1:" + game + ":" + installId)))
                {
                    hex.Append(b.ToString("x2"));
                }
                return hex.ToString();
            }
        }

        private static string Word(Dictionary<string, string> fields, string key)
        {
            string raw;
            return fields.TryGetValue(key, out raw) ? BlaziumJson.Field("{\"v\":" + raw + "}", "v") : string.Empty;
        }
    }
}
