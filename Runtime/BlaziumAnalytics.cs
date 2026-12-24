using System.Globalization;

namespace Blazium.Games
{
    // Analytics events of the game. In a WebGL build they go through the page's analytics, which keeps
    // the player's choice, and never through the signed-in player.event call, which does not ask for it.
    // The page has one choice for all categories: usage. A refusal of error events is kept for this run,
    // so a WebGL build calls SetConsent again at each start. In the editor, test mode sends the events as tests.
    public static class BlaziumAnalytics
    {
        private static bool webErrorsRefused;
        private static bool testSession;

        private static bool Web
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return BlaziumWebHost.Active;
#endif
            }
        }

        public static string TrackEvent(string name, string fieldsJson = "")
        {
            return Web ? WebTrack(name, fieldsJson) : BlaziumTestMode.Record(name, fieldsJson) ?? BlaziumNative.TrackEvent(name, fieldsJson);
        }

        public static string LevelStart(string level, string fieldsJson = "")
        {
            return Web ? WebTrack("level_start", Merge("\"level\":" + S(level), fieldsJson)) : BlaziumTestMode.Record("level_start", Merge("\"level\":" + S(level), fieldsJson)) ?? BlaziumNative.LevelStart(level, fieldsJson);
        }

        public static string LevelComplete(string level, string fieldsJson = "")
        {
            return Web ? WebTrack("level_complete", Merge("\"level\":" + S(level), fieldsJson)) : BlaziumTestMode.Record("level_complete", Merge("\"level\":" + S(level), fieldsJson)) ?? BlaziumNative.LevelComplete(level, fieldsJson);
        }

        public static string LevelFail(string level, string fieldsJson = "")
        {
            return Web ? WebTrack("level_fail", Merge("\"level\":" + S(level), fieldsJson)) : BlaziumTestMode.Record("level_fail", Merge("\"level\":" + S(level), fieldsJson)) ?? BlaziumNative.LevelFail(level, fieldsJson);
        }

        public static string CurrencyEarned(string currency, double amount, string fieldsJson = "")
        {
            return Web ? WebTrack("currency_earned", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson)) : BlaziumTestMode.Record("currency_earned", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson)) ?? BlaziumNative.CurrencyEarned(currency, amount, fieldsJson);
        }

        public static string CurrencySpent(string currency, double amount, string fieldsJson = "")
        {
            return Web ? WebTrack("currency_spent", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson)) : BlaziumTestMode.Record("currency_spent", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson)) ?? BlaziumNative.CurrencySpent(currency, amount, fieldsJson);
        }

        public static string ItemAcquired(string itemId, string fieldsJson = "")
        {
            return Web ? WebTrack("item_acquired", Merge("\"item_id\":" + S(itemId), fieldsJson)) : BlaziumTestMode.Record("item_acquired", Merge("\"item_id\":" + S(itemId), fieldsJson)) ?? BlaziumNative.ItemAcquired(itemId, fieldsJson);
        }

        public static string ItemUsed(string itemId, string fieldsJson = "")
        {
            return Web ? WebTrack("item_used", Merge("\"item_id\":" + S(itemId), fieldsJson)) : BlaziumTestMode.Record("item_used", Merge("\"item_id\":" + S(itemId), fieldsJson)) ?? BlaziumNative.ItemUsed(itemId, fieldsJson);
        }

        public static string Purchase(string currency, long amountCents, string itemId, string fieldsJson = "")
        {
            return Web ? WebTrack("purchase", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amountCents.ToString(CultureInfo.InvariantCulture) + ",\"item_id\":" + S(itemId), fieldsJson)) : BlaziumTestMode.Record("purchase", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amountCents.ToString(CultureInfo.InvariantCulture) + ",\"item_id\":" + S(itemId), fieldsJson)) ?? BlaziumNative.Purchase(currency, amountCents, itemId, fieldsJson);
        }

        public static string AdEvent(string action, string adType, string fieldsJson = "")
        {
            return Web ? WebTrack("ad_event", Merge("\"action\":" + S(action) + ",\"ad_type\":" + S(adType), fieldsJson)) : BlaziumTestMode.Record("ad_event", Merge("\"action\":" + S(action) + ",\"ad_type\":" + S(adType), fieldsJson)) ?? BlaziumNative.AdEvent(action, adType, fieldsJson);
        }

        public static string ErrorEvent(string severity, string message, string fieldsJson = "")
        {
            return Web ? WebTrack("error_event", Merge("\"severity\":" + S(severity) + ",\"message\":" + S(message), fieldsJson)) : BlaziumTestMode.Record("error_event", Merge("\"severity\":" + S(severity) + ",\"message\":" + S(message), fieldsJson)) ?? BlaziumNative.ErrorEvent(severity, message, fieldsJson);
        }

        public static string Screen(string screenName, string fieldsJson = "")
        {
            return Web ? WebTrack("ui_action", Merge("\"name\":\"screen_view\",\"screen\":" + S(screenName), fieldsJson)) : BlaziumTestMode.Record("ui_action", Merge("\"name\":\"screen_view\",\"screen\":" + S(screenName), fieldsJson)) ?? BlaziumNative.Screen(screenName, fieldsJson);
        }

        // At most 3 fields that are added to every event. An empty object removes them.
        public static string SetGlobalFields(string fieldsJson)
        {
            if (!Web)
            {
                return BlaziumNative.SetGlobalFields(fieldsJson);
            }
            string fields = (fieldsJson ?? string.Empty).Trim();
            if (fields.Length == 0 || fields == "{}" || fields == "null")
            {
                return BlaziumWebHost.Player("analytics.setGlobalFields", "{\"clear\":true}");
            }
            if (!BlaziumWebHost.IsObject(fields))
            {
                return BlaziumWebHost.BadRequest("fields must be a JSON object");
            }
            return BlaziumWebHost.Player("analytics.setGlobalFields", "{\"fields\":" + fields + "}");
        }

        // The page knows one group per player, so there only the value is used.
        public static string SetPlayerGroup(string group, string value)
        {
            return Web ? BlaziumWebHost.Player("analytics.setPlayerGroup", "{\"group\":" + S(value) + "}") : BlaziumNative.SetPlayerGroup(group, value);
        }

        public static string StartSession()
        {
            if (Web)
            {
                return BlaziumWebHost.Player("analytics.startSession", "{}");
            }
            string tested = BlaziumTestMode.Record("session_start", string.Empty);
            testSession = tested != null;
            return tested ?? BlaziumNative.StartSession();
        }

        public static string EndSession()
        {
            if (Web)
            {
                return BlaziumWebHost.Player("analytics.endSession", "{}");
            }
            // The library does not know a session that test mode started.
            return testSession ? "{\"ok\":true,\"data\":{\"test\":true}}" : BlaziumNative.EndSession();
        }

        public static string SetConsent(bool crashes, bool errors, bool performance, bool usage)
        {
            return SetConsent("{\"crashes\":" + B(crashes) + ",\"errors\":" + B(errors) + ",\"performance\":" + B(performance) + ",\"usage\":" + B(usage) + "}");
        }

        // An object with any of crashes, errors, performance and usage. "false" refuses everything.
        public static string SetConsent(string choicesJson)
        {
            if (!Web)
            {
                return BlaziumNative.SetConsent(choicesJson);
            }
            string choices = (choicesJson ?? string.Empty).Trim();
            string usage = choices;
            if (choices != "true" && choices != "false")
            {
                if (!BlaziumWebHost.IsObject(choices))
                {
                    return BlaziumWebHost.BadRequest("choices must be true, false or a JSON object");
                }
                string errors = BlaziumJson.Field(choices, "errors");
                usage = BlaziumJson.Field(choices, "usage");
                if (errors == "true" || errors == "false")
                {
                    webErrorsRefused = errors == "false";
                }
                if (usage != "true" && usage != "false")
                {
                    return string.IsNullOrEmpty(usage) ? "{\"ok\":true}" : BlaziumWebHost.BadRequest("consent choices must be booleans");
                }
            }
            else
            {
                webErrorsRefused = choices == "false";
            }
            return BlaziumWebHost.Player("analytics.setConsent", "{\"analytics\":" + usage + "}");
        }

        public static string FlushEvents()
        {
            return Web ? BlaziumWebHost.Player("analytics.flush", "{}") : BlaziumNative.FlushEvents();
        }

        public static string ResetInstallId()
        {
            return Web ? BlaziumWebHost.Player("analytics.resetInstallId", "{}") : BlaziumNative.ResetInstallId();
        }

        public static string DeleteMyData()
        {
            return Web ? BlaziumWebHost.Player("analytics.deleteMyData", "{}") : BlaziumNative.DeleteMyData();
        }

        private static string WebTrack(string name, string fieldsJson)
        {
            if (webErrorsRefused && name == "error_event")
            {
                return "{\"ok\":true,\"queued\":false,\"reason\":\"consent_required\"}";
            }
            string fields = BlaziumWebHost.NoFields(fieldsJson) ? "{}" : fieldsJson.Trim();
            if (!BlaziumWebHost.IsObject(fields))
            {
                return BlaziumWebHost.BadRequest("fields must be a JSON object");
            }
            return BlaziumWebHost.Player("analytics.track", "{\"name\":" + S(name) + ",\"fields\":" + fields + "}");
        }

        private static string S(string value)
        {
            return "\"" + BlaziumWebHost.Q(value) + "\"";
        }

        private static string B(bool value)
        {
            return value ? "true" : "false";
        }

        // Fields that are not an object are passed on, so that WebTrack refuses them.
        private static string Merge(string required, string fieldsJson)
        {
            string fields = BlaziumWebHost.NoFields(fieldsJson) ? "{}" : fieldsJson.Trim();
            if (!BlaziumWebHost.IsObject(fields))
            {
                return fields;
            }
            string inner = fields.Substring(1, fields.Length - 2).Trim();
            return "{" + required + (inner.Length == 0 ? string.Empty : "," + inner) + "}";
        }
    }
}
