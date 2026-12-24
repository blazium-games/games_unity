using System.Globalization;

namespace Blazium.Games
{
    public static class BlaziumAnalytics
    {
        public static string TrackEvent(string name, string fieldsJson = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent(name, fieldsJson);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent(name, fieldsJson);
            }
            return BlaziumNative.TrackEvent(name, fieldsJson);
#endif
        }

        public static string LevelStart(string level, string fieldsJson = "")
        {
            string merged = MergeObject("\"level\":\"" + BlaziumWebHost.Q(level) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("level_start", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("level_start", merged);
            }
            return BlaziumNative.LevelStart(level, fieldsJson);
#endif
        }

        public static string LevelComplete(string level, string fieldsJson = "")
        {
            string merged = MergeObject("\"level\":\"" + BlaziumWebHost.Q(level) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("level_complete", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("level_complete", merged);
            }
            return BlaziumNative.LevelComplete(level, fieldsJson);
#endif
        }

        public static string LevelFail(string level, string fieldsJson = "")
        {
            string merged = MergeObject("\"level\":\"" + BlaziumWebHost.Q(level) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("level_fail", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("level_fail", merged);
            }
            return BlaziumNative.LevelFail(level, fieldsJson);
#endif
        }

        public static string CurrencyEarned(string currency, double amount, string fieldsJson = "")
        {
            string merged = MergeObject("\"currency\":\"" + BlaziumWebHost.Q(currency) + "\",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("currency_earned", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("currency_earned", merged);
            }
            return BlaziumNative.CurrencyEarned(currency, amount, fieldsJson);
#endif
        }

        public static string CurrencySpent(string currency, double amount, string fieldsJson = "")
        {
            string merged = MergeObject("\"currency\":\"" + BlaziumWebHost.Q(currency) + "\",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("currency_spent", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("currency_spent", merged);
            }
            return BlaziumNative.CurrencySpent(currency, amount, fieldsJson);
#endif
        }

        public static string ItemAcquired(string itemId, string fieldsJson = "")
        {
            string merged = MergeObject("\"item_id\":\"" + BlaziumWebHost.Q(itemId) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("item_acquired", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("item_acquired", merged);
            }
            return BlaziumNative.ItemAcquired(itemId, fieldsJson);
#endif
        }

        public static string ItemUsed(string itemId, string fieldsJson = "")
        {
            string merged = MergeObject("\"item_id\":\"" + BlaziumWebHost.Q(itemId) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("item_used", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("item_used", merged);
            }
            return BlaziumNative.ItemUsed(itemId, fieldsJson);
#endif
        }

        public static string Purchase(string currency, long amountCents, string itemId, string fieldsJson = "")
        {
            string merged = MergeObject("\"currency\":\"" + BlaziumWebHost.Q(currency) + "\",\"amount_cents\":" + amountCents.ToString(CultureInfo.InvariantCulture) + ",\"item_id\":\"" + BlaziumWebHost.Q(itemId) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("purchase", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("purchase", merged);
            }
            return BlaziumNative.Purchase(currency, amountCents, itemId, fieldsJson);
#endif
        }

        public static string AdEvent(string action, string adType, string fieldsJson = "")
        {
            string merged = MergeObject("\"action\":\"" + BlaziumWebHost.Q(action) + "\",\"ad_type\":\"" + BlaziumWebHost.Q(adType) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("ad_event", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("ad_event", merged);
            }
            return BlaziumNative.AdEvent(action, adType, fieldsJson);
#endif
        }

        public static string ErrorEvent(string severity, string message, string fieldsJson = "")
        {
            string merged = MergeObject("\"severity\":\"" + BlaziumWebHost.Q(severity) + "\",\"message\":\"" + BlaziumWebHost.Q(message) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("error_event", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("error_event", merged);
            }
            return BlaziumNative.ErrorEvent(severity, message, fieldsJson);
#endif
        }

        public static string Screen(string screenName, string fieldsJson = "")
        {
            string merged = MergeObject("\"name\":\"screen_view\",\"screen\":\"" + BlaziumWebHost.Q(screenName) + "\"", fieldsJson);
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent("ui_action", merged);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent("ui_action", merged);
            }
            return BlaziumNative.Screen(screenName, fieldsJson);
#endif
        }

        public static string SetGlobalFields(string fieldsJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.setGlobalFields", string.IsNullOrEmpty(fieldsJson) ? "{}" : fieldsJson);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.setGlobalFields", string.IsNullOrEmpty(fieldsJson) ? "{}" : fieldsJson);
            }
            return BlaziumNative.SetGlobalFields(fieldsJson);
#endif
        }

        public static string SetPlayerGroup(string group, string value)
        {
            string payload = "{\"group\":\"" + BlaziumWebHost.Q(group) + "\",\"value\":\"" + BlaziumWebHost.Q(value) + "\"}";
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.setPlayerGroup", payload);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.setPlayerGroup", payload);
            }
            return BlaziumNative.SetPlayerGroup(group, value);
#endif
        }

        public static string StartSession()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.startSession", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.startSession", "{}");
            }
            return BlaziumNative.StartSession();
#endif
        }

        public static string EndSession()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.endSession", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.endSession", "{}");
            }
            return BlaziumNative.EndSession();
#endif
        }

        public static string SetConsent(bool crashes, bool errors, bool performance, bool usage)
        {
            string json = "{\"crashes\":" + (crashes ? "true" : "false")
                + ",\"errors\":" + (errors ? "true" : "false")
                + ",\"performance\":" + (performance ? "true" : "false")
                + ",\"usage\":" + (usage ? "true" : "false") + "}";
            return SetConsent(json);
        }

        public static string SetConsent(string choicesJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.setConsent", string.IsNullOrEmpty(choicesJson) ? "{}" : choicesJson);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.setConsent", string.IsNullOrEmpty(choicesJson) ? "{}" : choicesJson);
            }
            return BlaziumNative.SetConsent(choicesJson);
#endif
        }

        public static string FlushEvents()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.flush", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.flush", "{}");
            }
            return BlaziumNative.FlushEvents();
#endif
        }

        public static string ResetInstallId()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.resetInstallId", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.resetInstallId", "{}");
            }
            return BlaziumNative.ResetInstallId();
#endif
        }

        public static string DeleteMyData()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("analytics.deleteMyData", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("analytics.deleteMyData", "{}");
            }
            return BlaziumNative.DeleteMyData();
#endif
        }

        private static string MergeObject(string requiredPairs, string fieldsJson)
        {
            if (BlaziumWebHost.NoFields(fieldsJson))
            {
                return "{" + requiredPairs + "}";
            }
            string trimmed = fieldsJson.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '{' && trimmed[trimmed.Length - 1] == '}')
            {
                string inner = trimmed.Substring(1, trimmed.Length - 2).Trim();
                if (inner.Length == 0)
                {
                    return "{" + requiredPairs + "}";
                }
                return "{" + requiredPairs + "," + inner + "}";
            }
            // Leave malformed fieldsJson unmerged so BlaziumWebHost.RecordEvent rejects it with BAD_REQUEST.
            return trimmed;
        }
    }
}
