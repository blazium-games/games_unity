namespace Blazium.Games
{
    public static class BlaziumUser
    {
        public static bool IsLoggedOn()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.SignedIn();
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.SignedIn();
            }
            return BlaziumNative.UserLoggedOn();
#endif
        }

        public static string UserUid()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthField("user_id");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthField("user_id");
            }
            return BlaziumNative.UserUid();
#endif
        }

        public static string DisplayName()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthField("display_name");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthField("display_name");
            }
            return BlaziumNative.DisplayName();
#endif
        }

        public static string AvatarUrl()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthField("avatar_url");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthField("avatar_url");
            }
            return BlaziumNative.AvatarUrl();
#endif
        }

        public static string Username()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthField("username");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthField("username");
            }
            return BlaziumNative.Username();
#endif
        }

        public static string GameUid()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthField("game_uid");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthField("game_uid");
            }
            return BlaziumNative.GameUid();
#endif
        }

        public static string SignInWithSteamTicket(string ticket)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("sign_in_with_steam_ticket");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("sign_in_with_steam_ticket");
            }
            return BlaziumNative.SignInWithSteamTicket(ticket);
#endif
        }

        public static string SteamId()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("steam_id");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("steam_id");
            }
            return BlaziumNative.SteamId();
#endif
        }

        public static string SteamExpires()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("steam_expires");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("steam_expires");
            }
            return BlaziumNative.SteamExpires();
#endif
        }

        // A screenshot that cannot be sent does not stop the report. The answer then has
        // "screenshot_missing" with the reason.
        public static string ReportBug(string message, string clientVersion, string osName, string arch, string logText, string buildId = "", string screenshotPath = "")
        {
            bool web = BlaziumWebHost.Active;
#if UNITY_WEBGL && !UNITY_EDITOR
            web = true;
#endif
            string missing;
            string picture = BlaziumScreenshot.Check(screenshotPath, web, out missing);
            logText = BlaziumLogText.CleanNames(logText);
            string json = "{\"message\":\"" + BlaziumWebHost.Q(message) + "\",\"client_version\":\"" + BlaziumWebHost.Q(clientVersion) + "\",\"os\":\"" + BlaziumWebHost.Q(osName) + "\",\"arch\":\"" + BlaziumWebHost.Q(arch) + "\",\"log\":\"" + BlaziumWebHost.Q(logText) + "\",\"build_id\":\"" + BlaziumWebHost.Q(buildId) + "\"" + (web && picture.Length > 0 ? ",\"screenshot\":\"" + picture + "\"" : string.Empty) + "}";
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumScreenshot.Note(BlaziumWebHost.Player("bugs.report", json), missing);
#else
            if (web)
            {
                return BlaziumScreenshot.Note(BlaziumWebHost.Player("bugs.report", json), missing);
            }
            return BlaziumScreenshot.Note(BlaziumNative.ReportBug(message, clientVersion, osName, arch, logText, buildId, picture), missing);
#endif
        }

        public static string BugNotices()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("bugs.notices", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("bugs.notices", "{}");
            }
            return BlaziumNative.BugNotices();
#endif
        }

        public static string AckBugNotices(string uidsJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("bugs.ack", string.IsNullOrEmpty(uidsJson) ? "{}" : uidsJson);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("bugs.ack", string.IsNullOrEmpty(uidsJson) ? "{}" : uidsJson);
            }
            return BlaziumNative.AckBugNotices(uidsJson);
#endif
        }

        public static string Ownership(string edition = "", string listingUid = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("player.ownership", "{\"edition\":\"" + BlaziumWebHost.Q(edition) + "\",\"listing\":\"" + BlaziumWebHost.Q(listingUid) + "\"}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("player.ownership", "{\"edition\":\"" + BlaziumWebHost.Q(edition) + "\",\"listing\":\"" + BlaziumWebHost.Q(listingUid) + "\"}");
            }
            return BlaziumNative.Ownership(edition, listingUid);
#endif
        }

        public static string UnlockAchievement(string slug)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("player.achievement", "{\"slug\":\"" + BlaziumWebHost.Q(slug) + "\"}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("player.achievement", "{\"slug\":\"" + BlaziumWebHost.Q(slug) + "\"}");
            }
            return BlaziumNative.UnlockAchievement(slug);
#endif
        }

        public static string SetStat(string slug, long value)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("player.stat", "{\"slug\":\"" + BlaziumWebHost.Q(slug) + "\",\"value\":" + value.ToString() + "}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("player.stat", "{\"slug\":\"" + BlaziumWebHost.Q(slug) + "\",\"value\":" + value.ToString() + "}");
            }
            return BlaziumNative.SetStat(slug, value);
#endif
        }

        public static string RecordEvent(string name)
        {
            return RecordEvent(name, string.Empty);
        }

        // fieldsJson is a JSON object, such as {"score":1200}. The service takes at most 4 KiB.
        public static string RecordEvent(string name, string fieldsJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordEvent(name, fieldsJson);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordEvent(name, fieldsJson);
            }
            string tested = BlaziumTestMode.Record(name, fieldsJson);
            if (tested != null)
            {
                return tested;
            }
            if (!BlaziumWebHost.NoFields(fieldsJson))
            {
                return BlaziumNative.TrackEvent(name, fieldsJson);
            }
            return BlaziumNative.RecordEvent(name);
#endif
        }

        // Records session_start for this build. In the browser it is anonymous, deviceUid is not sent,
        // and calling again in the same run repeats the same event, which the service stores once.
        public static string RecordStandardEvents(string buildId, string deviceUid = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RecordLaunch(buildId);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RecordLaunch(buildId);
            }
            return BlaziumTestMode.Record("session_start", string.Empty, buildId) ?? (BlaziumAnalytics.WithoutLibrary ? BlaziumAnalytics.StartSession() : BlaziumNative.RecordStandardEvents(buildId, deviceUid));
#endif
        }

        public static string Progress()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("player.progress", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("player.progress", "{}");
            }
            return BlaziumNative.Progress();
#endif
        }

        public static string SetPresence(string status)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.SetPresence(status);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.SetPresence(status);
            }
            return BlaziumNative.SetPresence(status);
#endif
        }

        public static string PatchNotices()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("patches.notices", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("patches.notices", "{}");
            }
            return BlaziumNative.PatchNotices();
#endif
        }

        public static string AckPatchNotices(string uidsJson)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("patches.ack", string.IsNullOrEmpty(uidsJson) ? "{}" : uidsJson);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("patches.ack", string.IsNullOrEmpty(uidsJson) ? "{}" : uidsJson);
            }
            return BlaziumNative.AckPatchNotices(uidsJson);
#endif
        }

        public static string TransferItem(string itemIdsJson, long itemdefId, long count, string direction, string requestId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("player.transfer", "{\"item_ids\":" + (string.IsNullOrEmpty(itemIdsJson) ? "[]" : itemIdsJson) + ",\"itemdef_id\":" + itemdefId.ToString() + ",\"count\":" + count.ToString() + ",\"direction\":\"" + BlaziumWebHost.Q(direction) + "\",\"request_id\":\"" + BlaziumWebHost.Q(requestId) + "\"}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("player.transfer", "{\"item_ids\":" + (string.IsNullOrEmpty(itemIdsJson) ? "[]" : itemIdsJson) + ",\"itemdef_id\":" + itemdefId.ToString() + ",\"count\":" + count.ToString() + ",\"direction\":\"" + BlaziumWebHost.Q(direction) + "\",\"request_id\":\"" + BlaziumWebHost.Q(requestId) + "\"}");
            }
            return BlaziumNative.TransferItem(itemIdsJson, itemdefId, count, direction, requestId);
#endif
        }

        public static string SocketItem(string parentId, string childId, long index, string requestId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("socket_item");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("socket_item");
            }
            return BlaziumNative.SocketItem(parentId, childId, index, requestId);
#endif
        }

        public static string UnsocketItem(string childId, string requestId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("unsocket_item");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("unsocket_item");
            }
            return BlaziumNative.UnsocketItem(childId, requestId);
#endif
        }

        public static string SetItemStats(string itemId, string statsJson, string requestId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("set_item_stats");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("set_item_stats");
            }
            return BlaziumNative.SetItemStats(itemId, statsJson, requestId);
#endif
        }

        public static string UseItem(string itemId, string requestId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("use_item");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("use_item");
            }
            return BlaziumNative.UseItem(itemId, requestId);
#endif
        }
    }
}
