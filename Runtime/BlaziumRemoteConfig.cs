using System;
using System.Collections.Generic;
using System.Globalization;

namespace Blazium.Games
{
    // Settings that you change on blazium.games without a new build, and the version of an A/B test.
    // Call Fetch once at the start and read a value where you need it. Each read has a fallback, so the
    // game never waits and also runs without network. BlaziumTick has to be in the scene.
    public static class BlaziumRemoteConfig
    {
        // The values changed. Raised on the main thread, from BlaziumTick.
        public static event Action Updated;

        private static readonly Dictionary<string, string> values = new Dictionary<string, string>();
        private static string version = string.Empty;
        private static string revision = string.Empty;
        private static long nextLook;
        private static bool webAsked;
        private static bool changed;

        // The published version of the values. Empty before the first answer.
        public static string Version
        {
            get
            {
                Look(false);
                return version;
            }
        }

        // Asks in the background and returns at once. After that the values are asked for again every five minutes.
        // It works without analytics consent, but then the player is in no A/B test.
        public static string Fetch()
        {
            nextLook = 0;
            if (BlaziumAnalytics.WithoutLibrary)
            {
                return BlaziumAnalytics.FetchConfig();
            }
            if (!BlaziumWebHost.Active)
            {
                return BlaziumNative.FetchRemoteConfig();
            }
            string answer = BlaziumWebHost.Player(webAsked ? "config.refresh" : "config.configure", "{}");
            webAsked = true;
            FromPage(answer);
            return answer;
        }

        public static string GetString(string name, string fallback = "")
        {
            string raw = Raw(name);
            return raw.Length > 1 && raw[0] == '"' ? BlaziumJson.Field("{\"v\":" + raw + "}", "v") : fallback;
        }

        public static double GetNumber(string name, double fallback = 0)
        {
            double number;
            return double.TryParse(Raw(name), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : fallback;
        }

        public static bool GetBool(string name, bool fallback = false)
        {
            string raw = Raw(name);
            return raw == "true" || (raw != "false" && fallback);
        }

        // The JSON text of an object or a list, for a JSON reader of your choice.
        public static string GetJson(string name, string fallback = "{}")
        {
            string raw = Raw(name);
            return raw.Length > 1 && (raw[0] == '{' || raw[0] == '[') ? raw : fallback;
        }

        private static string Raw(string name)
        {
            Look(false);
            string raw;
            return values.TryGetValue(name ?? string.Empty, out raw) ? raw : string.Empty;
        }

        internal static void Tick()
        {
            Look(true);
            if (changed)
            {
                changed = false;
                Action updated = Updated;
                if (updated != null)
                {
                    updated();
                }
            }
        }

        // Once a second is enough, because an answer comes every few minutes.
        private static void Look(bool tick)
        {
            long now = BlaziumEventSender.Running();
            if (now < nextLook || BlaziumWebHost.Active || (!tick && revision.Length > 0))
            {
                return;
            }
            nextLook = now + 1;
            string state = BlaziumAnalytics.WithoutLibrary ? BlaziumAnalytics.ConfigState() : BlaziumNative.RemoteConfig();
            string seen = BlaziumJson.Field(state, "revision");
            if (seen.Length > 0 && seen != "0" && seen != revision)
            {
                revision = seen;
                Take(state);
            }
        }

        // The page answers later, and tells about each change with config.updated.
        internal static void FromPage(string json)
        {
            if (Take(json))
            {
                revision = "page";
            }
        }

        private static bool Take(string json)
        {
            Dictionary<string, string> outer = new Dictionary<string, string>();
            if (!BlaziumEventSender.Split(json, outer))
            {
                return false;
            }
            foreach (string wrapper in new[] { "data", "result" })
            {
                if (!outer.ContainsKey("values") && outer.ContainsKey(wrapper))
                {
                    string inside = outer[wrapper];
                    outer.Clear();
                    BlaziumEventSender.Split(inside, outer);
                }
            }
            Dictionary<string, string> fresh = new Dictionary<string, string>();
            if (!outer.ContainsKey("values") || !BlaziumEventSender.Split(outer["values"], fresh))
            {
                return false;
            }
            string number = outer.ContainsKey("version") ? BlaziumJson.Field("{\"v\":" + outer["version"] + "}", "v") : string.Empty;
            bool same = number == version && fresh.Count == values.Count;
            foreach (KeyValuePair<string, string> value in fresh)
            {
                string old;
                same = same && values.TryGetValue(value.Key, out old) && old == value.Value;
            }
            if (same)
            {
                return true;
            }
            version = number;
            values.Clear();
            foreach (KeyValuePair<string, string> value in fresh)
            {
                values[value.Key] = value.Value;
            }
            changed = true;
            return true;
        }

        // The next read or tick takes what is known now.
        internal static void LookAgain()
        {
            if (revision != "page")
            {
                revision = string.Empty;
                nextLook = 0;
            }
        }

        internal static void Reset()
        {
            values.Clear();
            version = string.Empty;
            revision = string.Empty;
            nextLook = 0;
            webAsked = false;
            changed = false;
        }
    }
}
