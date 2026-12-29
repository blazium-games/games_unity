using System.Globalization;

namespace Blazium.Games
{
    // Analytics events of the game. In a WebGL build they go through the page's analytics, which keeps
    // the player's choice, and never through the signed-in player.event call, which does not ask for it.
    // The page has one choice for all categories: usage. This package keeps a refusal of error events in the
    // browser. Where the browser blocks that, it counts for the run, so a WebGL build calls SetConsent at each start.
    // In the editor, test mode sends the events as tests.
    public static class BlaziumAnalytics
    {
        private static bool? webErrorsRefused;
        // Keeps the refusal in the browser: 1 saves it, 0 removes it and -1 reads it. Tests supply a fake.
        internal static System.Func<int, int> WebErrorsStore = BlaziumWebHost.StoreErrorsRefused;
        private static bool testSession;
        private static BlaziumEventSender sender;
        private static bool sessionWanted;
        // Windows and Linux: what the player answered in this run, and the session of the library.
        private static bool libraryUsage;
        private static string librarySession = string.Empty;
        private static bool oldLibraryNoted;
        private static string scene = string.Empty;
        private static bool sceneTold = true;
        private static bool webUsage; // a yes to usage in this run of a browser game

        // The words that a player has to read before a yes to play sessions, and their number for SetConsentForText.
        // Show them as they are. Without a Blazium sign-in in your game you can leave out the last sentence.
        public const int PlaySessionText = 2;
        public const string PlaySessionWords = "Send play sessions, launch health, and gameplay events with a random ID for this installation. "
            + "Crash reports you send get the same ID, so a crash can be matched to its play session. "
            + "If you are signed in, the game can also count your launch for its store page.";

        // Android, iOS, tvOS and macOS have no Blazium library. There this package sends the events itself,
        // after Configure and the player's choice.
#if (UNITY_ANDROID || UNITY_IOS || UNITY_TVOS || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
        internal static bool WithoutLibrary = true;
#else
        internal static bool WithoutLibrary = false;
#endif

        // The game and the build of these events. Needed on Android, iOS, tvOS and macOS, and in the editor for test mode.
        // Windows and Linux read game.blaze and a browser game gets both from the page.
        // With requireConsent nothing is stored or sent before SetConsent. It counts only where the library is missing;
        // on Windows and Linux use require_consent in game.blaze.
        public static string Configure(string gameUid, string buildId, bool requireConsent = true)
        {
            string game = (gameUid ?? string.Empty).Trim();
            string build = (buildId ?? string.Empty).Trim();
            if (game.Length == 0 || build.Length == 0)
            {
                return BlaziumWebHost.BadRequest("the game uid and the build id are needed");
            }
            if (string.IsNullOrEmpty(BlaziumTestMode.GameUid))
            {
                BlaziumTestMode.GameUid = game;
            }
            if (string.IsNullOrEmpty(BlaziumTestMode.BuildId))
            {
                BlaziumTestMode.BuildId = build;
            }
#if UNITY_2021_3_OR_NEWER
            if (WithoutLibrary && sender == null)
            {
                sender = new BlaziumEventSender(game, build, UnityEngine.Application.persistentDataPath, requireConsent, UnityEngine.Debug.isDebugBuild,
                    BlaziumPlayerSession.DefaultApiBase, new BlaziumUnityTransport(), BlaziumUnityDevice.Fields(), UnityEngine.Debug.LogWarning);
            }
#endif
            return "{\"ok\":true}";
        }

        internal static void Use(BlaziumEventSender events)
        {
            sender = events;
            WithoutLibrary = events != null;
            sessionWanted = false;
            LibraryStarted();
        }

        // After BlaziumApi.Init. The library knows nothing of an earlier Init.
        internal static void LibraryStarted()
        {
            libraryUsage = false;
            librarySession = string.Empty;
            sceneTold = scene.Length == 0;
        }

        // The play session for a bug report, only after the player's own yes to usage events.
        internal static bool SessionAgreed { get { return sender != null ? sender.SessionAgreed : libraryUsage; } }
        internal static string AgreedSession { get { return sender != null ? sender.AgreedSession : libraryUsage ? librarySession : string.Empty; } }

        // The scene for the sign of life of an agreed play session. It is no event.
        internal static void SetScene(string name)
        {
            scene = BlaziumEventSender.Cut(name, 80); // the service takes 255 bytes
            sceneTold = false;
        }

        private static void TellScene()
        {
            if (sceneTold || (Web && !webUsage))
            {
                return;
            }
            if (Web)
            {
                BlaziumWebHost.Player("analytics.setScene", "{\"scene\":\"" + BlaziumWebHost.Q(scene) + "\"}");
                sceneTold = true;
            }
            else if (sender != null)
            {
                sender.SetScene(scene);
                sceneTold = true;
            }
            else if (!WithoutLibrary)
            {
                string answer = BlaziumNative.SetScene(scene);
                sceneTold = answer == null || BlaziumWebHost.Ok(answer); // null: an older library
            }
        }

        private static string StartLibrarySession()
        {
            string answer = BlaziumNative.StartSession();
            librarySession = BlaziumJson.Field(answer, "session_id");
            return answer;
        }

#if UNITY_2021_3_OR_NEWER
        private static UnityEngine.SceneManagement.Scene shown;
#endif

        // BlaziumTick calls it each frame.
        internal static void Tick()
        {
            LookAtScene();
            TellScene();
            if (sender != null)
            {
                sender.Tick();
            }
            BlaziumErrors.Tick();
            BlaziumMetrics.Tick();
            BlaziumBugReports.Tick();
            BlaziumRemoteConfig.Tick();
        }

        private static void LookAtScene()
        {
#if UNITY_2021_3_OR_NEWER
            UnityEngine.SceneManagement.Scene active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (active != shown)
            {
                shown = active;
                SetScene(active.name);
            }
#endif
        }

        // Somebody signed in or out.
        internal static void PlayerChanged()
        {
            if (sender != null)
            {
                sender.SyncPlayer();
            }
        }

        internal static string FetchConfig()
        {
            return sender == null ? NotConfigured() : sender.FetchConfig();
        }

        internal static string ConfigState()
        {
            return sender == null ? NotConfigured() : sender.ConfigState();
        }

        // The package keeps the choice only where it sends the events itself.
        internal static bool SavedErrorsChoice
        {
            get { return sender != null && sender.ErrorsAccepted; }
        }

        internal static bool SavedPerformanceChoice
        {
            get { return sender != null && sender.PerformanceAccepted; }
        }

        // The random id of this installation. Empty without the player's yes to usage, and where the library keeps it.
        internal static string InstallId
        {
            get { return sender == null ? string.Empty : sender.InstallId; }
        }

        // The app goes to the background or comes back. Browser games do this in the page.
        internal static void Paused(bool paused)
        {
            if (paused)
            {
                BlaziumErrors.Tick(true);
                BlaziumMetrics.Paused();
            }
            if (sender == null)
            {
                if (paused && !Web && !WithoutLibrary && !BlaziumTestMode.Enabled)
                {
                    BlaziumNative.FlushEvents();
                }
            }
            else if (paused)
            {
                sender.Pause();
            }
            else
            {
                sender.Resume();
            }
        }

        // Null when the library has to take the event.
        private static string Record(string name, string fieldsJson)
        {
            if (Web)
            {
                return WebTrack(name, fieldsJson);
            }
            string tested = BlaziumTestMode.Record(name, fieldsJson);
            if (tested != null || !WithoutLibrary)
            {
                return tested;
            }
            return sender == null ? NotConfigured() : sender.Record(name, fieldsJson);
        }

        private static string NotConfigured()
        {
            return BlaziumWebHost.Fail("NOT_CONFIGURED", "call BlaziumAnalytics.Configure with the game uid and the build id first");
        }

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
            return Record(name, fieldsJson) ?? BlaziumNative.TrackEvent(name, fieldsJson);
        }

        public static string LevelStart(string level, string fieldsJson = "")
        {
            return Record("level_start", Merge("\"level\":" + S(level), fieldsJson)) ?? BlaziumNative.LevelStart(level, fieldsJson);
        }

        public static string LevelComplete(string level, string fieldsJson = "")
        {
            return Record("level_complete", Merge("\"level\":" + S(level), fieldsJson)) ?? BlaziumNative.LevelComplete(level, fieldsJson);
        }

        public static string LevelFail(string level, string fieldsJson = "")
        {
            return Record("level_fail", Merge("\"level\":" + S(level), fieldsJson)) ?? BlaziumNative.LevelFail(level, fieldsJson);
        }

        public static string CurrencyEarned(string currency, double amount, string fieldsJson = "")
        {
            return Record("currency_earned", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson)) ?? BlaziumNative.CurrencyEarned(currency, amount, fieldsJson);
        }

        public static string CurrencySpent(string currency, double amount, string fieldsJson = "")
        {
            return Record("currency_spent", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amount.ToString("R", CultureInfo.InvariantCulture), fieldsJson)) ?? BlaziumNative.CurrencySpent(currency, amount, fieldsJson);
        }

        public static string ItemAcquired(string itemId, string fieldsJson = "")
        {
            return Record("item_acquired", Merge("\"item_id\":" + S(itemId), fieldsJson)) ?? BlaziumNative.ItemAcquired(itemId, fieldsJson);
        }

        public static string ItemUsed(string itemId, string fieldsJson = "")
        {
            return Record("item_used", Merge("\"item_id\":" + S(itemId), fieldsJson)) ?? BlaziumNative.ItemUsed(itemId, fieldsJson);
        }

        public static string Purchase(string currency, long amountCents, string itemId, string fieldsJson = "")
        {
            return Record("purchase", Merge("\"currency\":" + S(currency) + ",\"amount\":" + amountCents.ToString(CultureInfo.InvariantCulture) + ",\"item_id\":" + S(itemId), fieldsJson)) ?? BlaziumNative.Purchase(currency, amountCents, itemId, fieldsJson);
        }

        public static string AdEvent(string action, string adType, string fieldsJson = "")
        {
            return Record("ad_event", Merge("\"action\":" + S(action) + ",\"ad_type\":" + S(adType), fieldsJson)) ?? BlaziumNative.AdEvent(action, adType, fieldsJson);
        }

        public static string ErrorEvent(string severity, string message, string fieldsJson = "")
        {
            return Record("error_event", Merge("\"severity\":" + S(severity) + ",\"message\":" + S(message), fieldsJson)) ?? BlaziumNative.ErrorEvent(severity, message, fieldsJson);
        }

        public static string Screen(string screenName, string fieldsJson = "")
        {
            return Record("ui_action", Merge("\"name\":\"screen_view\",\"screen\":" + S(screenName), fieldsJson)) ?? BlaziumNative.Screen(screenName, fieldsJson);
        }

        // At most 3 fields that are added to every event. An empty object removes them.
        public static string SetGlobalFields(string fieldsJson)
        {
            if (WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.SetGlobalFields(fieldsJson);
            }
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
            if (WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.SetPlayerGroup(group, value);
            }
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
            sessionWanted = tested == null; // without the player's choice it starts later, in SetConsent
            if (tested == null && WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.StartSession();
            }
            return tested ?? StartLibrarySession();
        }

        public static string EndSession()
        {
            if (Web)
            {
                return BlaziumWebHost.Player("analytics.endSession", "{}");
            }
            sessionWanted = false;
            if (!testSession && WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.EndSession();
            }
            librarySession = string.Empty;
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
            return Answered(choicesJson, 0);
        }

        // SetConsent for a window that shows PlaySessionWords. text is their number, PlaySessionText, and the
        // choices must name usage. Only a yes here is a yes to play sessions: the service then keeps a record of
        // each run with its scene, length and ending. SetConsent never does that, because nobody knows which
        // words the player read. An older library takes it like SetConsent, and so
        // does a browser page that allows no play sessions, such as one of a class project.
        public static string SetConsentForText(string choicesJson, int text)
        {
            if (text < 1 || text > BlaziumEventSender.MaxText)
            {
                return BlaziumWebHost.BadRequest("text is the number of the words that the player read, 1 to 999");
            }
            string raw = (choicesJson ?? string.Empty).Trim();
            if (raw != "true" && raw != "false" && !(BlaziumWebHost.IsObject(raw) && BlaziumJson.Field(raw, "usage").Length > 0))
            {
                return BlaziumWebHost.BadRequest("an answer to a text needs the choice usage");
            }
            return Answered(choicesJson, text);
        }

        private static string Answered(string choicesJson, int text)
        {
            string answer = Choose(choicesJson, text);
            BlaziumCrashes.Consent(choicesJson, answer);
            BlaziumErrors.Consent(choicesJson, answer);
            BlaziumMetrics.Consent(choicesJson, answer);
            return answer;
        }

        private static string ChooseInLibrary(string choicesJson, int text)
        {
            string saved = text == 0 ? BlaziumNative.SetConsent(choicesJson) : BlaziumNative.SetConsentForText(choicesJson, text);
            if (saved == null)
            {
                if (!oldLibraryNoted)
                {
                    oldLibraryNoted = true;
                    Note("[Blazium] This game has a library older than SDK 2.4.11, so it sends no play sessions. Events work as before.");
                }
                saved = BlaziumNative.SetConsent(choicesJson);
            }
            string raw = (choicesJson ?? string.Empty).Trim();
            string usage = BlaziumWebHost.IsObject(raw) ? BlaziumJson.Field(raw, "usage") : raw;
            if (usage == "false")
            {
                libraryUsage = false;
                librarySession = string.Empty;
            }
            else if (usage == "true" && BlaziumJson.Field(saved, "consent").Length > 0)
            {
                libraryUsage = true;
            }
            if (sessionWanted)
            {
                StartLibrarySession(); // it names the running one, also when the answer began a new one
            }
            return saved;
        }

        private static void Note(string line)
        {
#if UNITY_2021_3_OR_NEWER
            UnityEngine.Debug.LogWarning(line);
#endif
        }

        private static string Choose(string choicesJson, int text)
        {
            if (WithoutLibrary)
            {
                if (sender == null)
                {
                    return NotConfigured();
                }
                string answer = sender.SetConsent(choicesJson, text);
                if (sessionWanted)
                {
                    sender.StartSession();
                }
                return answer;
            }
            if (!Web)
            {
                return ChooseInLibrary(choicesJson, text);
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
                    RefuseWebErrors(errors == "false");
                }
                if (usage != "true" && usage != "false")
                {
                    return string.IsNullOrEmpty(usage) ? "{\"ok\":true}" : BlaziumWebHost.BadRequest("consent choices must be booleans");
                }
            }
            else
            {
                RefuseWebErrors(choices == "false");
            }
            webUsage = usage == "true";
            string saved = BlaziumWebHost.Player("analytics.setConsent", "{\"analytics\":" + usage + "}");
            if (webUsage && text != 0)
            {
                // The page decides whether this game and this player may have play sessions. It takes the scene
                // only now or while a session runs. The yes above stays when it refuses.
                LookAtScene();
                BlaziumWebHost.Player("analytics.setConsentFromWindow", "{\"text_version\":" + text + ",\"usage\":true,\"scene\":\"" + BlaziumWebHost.Q(scene) + "\"}");
                sceneTold = true;
            }
            return saved;
        }

        public static string FlushEvents()
        {
            if (WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.Flush();
            }
            return Web ? BlaziumWebHost.Player("analytics.flush", "{}") : BlaziumNative.FlushEvents();
        }

        public static string ResetInstallId()
        {
            if (WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.ResetInstallId();
            }
            librarySession = string.Empty; // the library ends it
            return Web ? BlaziumWebHost.Player("analytics.resetInstallId", "{}") : BlaziumNative.ResetInstallId();
        }

        public static string DeleteMyData()
        {
            BlaziumErrors.Forget();
            BlaziumMetrics.Forget();
            if (WithoutLibrary)
            {
                return sender == null ? NotConfigured() : sender.DeleteMyData();
            }
            librarySession = string.Empty;
            return Web ? BlaziumWebHost.Player("analytics.deleteMyData", "{}") : BlaziumNative.DeleteMyData();
        }

        private static void RefuseWebErrors(bool refused)
        {
            webErrorsRefused = refused;
            WebErrorsStore(refused ? 1 : 0);
        }

        // As after a reload of the page. For tests.
        internal static void ReloadWebChoice()
        {
            webErrorsRefused = null;
            webUsage = false;
        }

        private static string WebTrack(string name, string fieldsJson)
        {
            if (webErrorsRefused == null)
            {
                webErrorsRefused = WebErrorsStore(-1) == 1;
            }
            if (webErrorsRefused == true && name == "error_event")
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
