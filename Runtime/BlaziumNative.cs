#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Blazium.Games
{
    // P/Invoke names match games_sdk public/blazium/blazium_api_flat.h.
    internal static class BlaziumNative
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || BLAZIUM_WINDOWS
        private const string Library = "blazium_api64";
#else
        private const string Library = "blazium_api";
#endif

        internal const int ErrMsgBytes = 1024;

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern BlaziumInitResult BlaziumAPI_InitFlat(byte[] errMsg);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void BlaziumAPI_Shutdown();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void BlaziumAPI_RunCallbacks();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int BlaziumAPI_IBlaziumUser_BLoggedOn();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_IBlaziumUser_GetUserUid();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_IBlaziumUser_GetDisplayName();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_IBlaziumUser_GetAvatarUrl();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_IBlaziumUser_GetUsername();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_IBlaziumUser_GetGameUid();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern BlaziumInitResult BlaziumGameServer_InitFlat(ushort gamePort, byte[] version, byte[] errMsg);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void BlaziumGameServer_Shutdown();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void BlaziumGameServer_RunCallbacks();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int BlaziumGameServer_LogOn();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void BlaziumGameServer_LogOff();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int BlaziumGameServer_BLoggedOn();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumGameServer_GetServerId();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_CreateLobby(byte[] lobbyType);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_JoinLobby(byte[] lobbyId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LobbyStatus(byte[] lobbyId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_FetchIce(byte[] sessionId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LobbySeat();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LeaveLobby();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_RequestToken(byte[] audience);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern void BlaziumAPI_ForgetTokens();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_StartLogin();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LoginState();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_CancelLogin();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_Logout();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ExportSession();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_RestoreSession(byte[] token);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumGameServer_VerifyPlayer(byte[] serverKey, byte[] token);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SignInWithSteamTicket(byte[] ticket);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_GetSteamId();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_GetSteamExpires();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ReportBug(byte[] message, byte[] clientVersion, byte[] osName, byte[] arch, byte[] logText);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ReportInGameBug(byte[] message, byte[] clientVersion, byte[] osName, byte[] arch, byte[] logText, byte[] buildId, byte[] screenshotPath);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_BugNotices();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_AckBugNotices(byte[] uidsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_Ownership(byte[] edition, byte[] listingUid);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_UnlockAchievement(byte[] slug);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetStat(byte[] slug, long value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_RecordEvent(byte[] name);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_RecordStandardEvents(byte[] buildId, byte[] deviceUid);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_Progress();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetPresence(byte[] status);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_PatchNotices();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_AckPatchNotices(byte[] uidsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_TransferItem(byte[] itemIdsJson, long itemdefId, long count, byte[] direction, byte[] requestId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SocketItem(byte[] parentId, byte[] childId, long index, byte[] requestId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_UnsocketItem(byte[] childId, byte[] requestId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetItemStats(byte[] itemId, byte[] statsJson, byte[] requestId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_UseItem(byte[] itemId, byte[] requestId);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumGameServer_UnlockAchievement(byte[] serverKey, byte[] userUid, byte[] slug);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumGameServer_SetStat(byte[] serverKey, byte[] userUid, byte[] slug, long value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumGameServer_RecordEvent(byte[] serverKey, byte[] userUid, byte[] name);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ServerProgressRead(byte[] serverKey, byte[] userUid);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_TrackEvent(byte[] name, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LevelStart(byte[] level, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LevelComplete(byte[] level, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_LevelFail(byte[] level, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_CurrencyEarned(byte[] currency, double amount, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_CurrencySpent(byte[] currency, double amount, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ItemAcquired(byte[] itemId, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ItemUsed(byte[] itemId, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_Purchase(byte[] currency, long amountCents, byte[] itemId, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_AdEvent(byte[] action, byte[] adType, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ErrorEvent(byte[] severity, byte[] message, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_Screen(byte[] screenName, byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetGlobalFields(byte[] fieldsJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetPlayerGroup(byte[] group, byte[] value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_StartSession();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_EndSession();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetConsent(byte[] choicesJson);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_FlushEvents();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_ResetInstallId();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_DeleteMyData();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_FetchRemoteConfig();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_RemoteConfig();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetConsentForText(byte[] choicesJson, int text);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetScene(byte[] sceneName);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr BlaziumAPI_SetUserDir(byte[] path);

        private static bool Live(BlaziumSession.Kind kind)
        {
            return BlaziumSession.Current == kind;
        }

        internal static bool LibraryPresent()
        {
            try
            {
                BlaziumAPI_IBlaziumUser_BLoggedOn();
                return true;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        internal static bool UserLoggedOn()
        {
            if (!Live(BlaziumSession.Kind.Client))
            {
                return false;
            }
            return BlaziumAPI_IBlaziumUser_BLoggedOn() != 0;
        }

        internal static string UserUid()
        {
            if (!Live(BlaziumSession.Kind.Client))
            {
                return string.Empty;
            }
            return ClientString(() => Copy(BlaziumAPI_IBlaziumUser_GetUserUid()));
        }

        internal static string DisplayName()
        {
            return ClientString(() => Copy(BlaziumAPI_IBlaziumUser_GetDisplayName()));
        }

        internal static string AvatarUrl()
        {
            return ClientString(() => Copy(BlaziumAPI_IBlaziumUser_GetAvatarUrl()));
        }

        internal static string Username()
        {
            return ClientString(() => Copy(BlaziumAPI_IBlaziumUser_GetUsername()));
        }

        internal static string GameUid()
        {
            return ClientString(() => Copy(BlaziumAPI_IBlaziumUser_GetGameUid()));
        }

        internal static bool ServerLogOn()
        {
            if (!Live(BlaziumSession.Kind.Server))
            {
                return false;
            }
            return BlaziumGameServer_LogOn() != 0;
        }

        internal static bool ServerLoggedOn()
        {
            if (!Live(BlaziumSession.Kind.Server))
            {
                return false;
            }
            return BlaziumGameServer_BLoggedOn() != 0;
        }

        internal static string ServerId()
        {
            return ServerString(() => Copy(BlaziumGameServer_GetServerId()));
        }

        internal static string CreateLobby(string lobbyType)
        {
            return ClientString(() => Copy(BlaziumAPI_CreateLobby(Utf8(lobbyType))));
        }

        internal static string JoinLobby(string lobbyId)
        {
            return ClientString(() => Copy(BlaziumAPI_JoinLobby(Utf8(lobbyId))));
        }

        internal static string LobbyStatus(string lobbyId)
        {
            return ClientString(() => Copy(BlaziumAPI_LobbyStatus(Utf8(lobbyId))));
        }

        internal static string FetchIce(string sessionId)
        {
            return ClientString(() => Copy(BlaziumAPI_FetchIce(Utf8(sessionId))));
        }

        internal static string LobbySeat()
        {
            return ClientString(() => Copy(BlaziumAPI_LobbySeat()));
        }

        internal static string LeaveLobby()
        {
            return ClientString(() => Copy(BlaziumAPI_LeaveLobby()));
        }

        internal static string SignInWithSteamTicket(string ticket)
        {
            return ClientString(() => Copy(BlaziumAPI_SignInWithSteamTicket(Utf8(ticket))));
        }

        // Asks the host for a short-lived token ("sapi" or "lobby"). A library older than SDK 2.1 has no such export.
        internal static string RequestToken(string audience)
        {
            if (!Live(BlaziumSession.Kind.Client))
            {
                return string.Empty;
            }
            try
            {
                return Copy(BlaziumAPI_RequestToken(Utf8(audience)));
            }
            catch (EntryPointNotFoundException)
            {
                return "{\"ok\":false,\"code\":\"sdk_too_old\",\"error\":\"the Blazium library is older than SDK 2.1; update blazium_api64.dll or libblazium_api.so\"}";
            }
        }

        internal static void ForgetTokens()
        {
            if (!Live(BlaziumSession.Kind.Client))
            {
                return;
            }
            try
            {
                BlaziumAPI_ForgetTokens();
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        private const string SdkTooOld = "{\"ok\":false,\"code\":\"sdk_too_old\",\"error\":\"the Blazium library is older than SDK 2.2; update blazium_api64.dll or libblazium_api.so\"}";

        // Sign-in without a launcher: the library runs it when game.blaze says "mode": "standalone".
        internal static string StartLogin()
        {
            return Live(BlaziumSession.Kind.Client) ? Guarded(delegate { return Copy(BlaziumAPI_StartLogin()); }) : string.Empty;
        }

        internal static string LoginState()
        {
            return Live(BlaziumSession.Kind.Client) ? Guarded(delegate { return Copy(BlaziumAPI_LoginState()); }) : string.Empty;
        }

        internal static string CancelLogin()
        {
            return Live(BlaziumSession.Kind.Client) ? Guarded(delegate { return Copy(BlaziumAPI_CancelLogin()); }) : string.Empty;
        }

        internal static string Logout()
        {
            return Live(BlaziumSession.Kind.Client) ? Guarded(delegate { return Copy(BlaziumAPI_Logout()); }) : string.Empty;
        }

        internal static string ExportSession()
        {
            return Live(BlaziumSession.Kind.Client) ? Guarded(delegate { return Copy(BlaziumAPI_ExportSession()); }) : string.Empty;
        }

        internal static string RestoreSession(string token)
        {
            return Live(BlaziumSession.Kind.Client) ? Guarded(delegate { return Copy(BlaziumAPI_RestoreSession(Utf8(token))); }) : string.Empty;
        }

        // Needs a server key and no host, so it works before (and without) an init.
        internal static string VerifyPlayer(string serverKey, string token)
        {
            return Guarded(delegate { return Copy(BlaziumGameServer_VerifyPlayer(Utf8(serverKey), Utf8(token))); });
        }

        private static string Guarded(Func<string> call)
        {
            try
            {
                return call();
            }
            catch (EntryPointNotFoundException)
            {
                return SdkTooOld;
            }
        }

        internal static string SteamId()
        {
            return ClientString(() => Copy(BlaziumAPI_GetSteamId()));
        }

        internal static string SteamExpires()
        {
            return ClientString(() => Copy(BlaziumAPI_GetSteamExpires()));
        }

        internal static string ReportBug(string message, string clientVersion, string osName, string arch, string logText, string buildId, string screenshotPath)
        {
            return ClientString(() => Copy(BlaziumAPI_ReportInGameBug(Utf8(message), Utf8(clientVersion), Utf8(osName), Utf8(arch), Utf8(logText), Utf8(buildId), Utf8(screenshotPath))));
        }

        internal static string BugNotices()
        {
            return ClientString(() => Copy(BlaziumAPI_BugNotices()));
        }

        internal static string AckBugNotices(string uidsJson)
        {
            return ClientString(() => Copy(BlaziumAPI_AckBugNotices(Utf8(uidsJson))));
        }

        internal static string Ownership(string edition, string listingUid)
        {
            return ClientString(() => Copy(BlaziumAPI_Ownership(Utf8(edition), Utf8(listingUid))));
        }

        internal static string UnlockAchievement(string slug)
        {
            return ClientString(() => Copy(BlaziumAPI_UnlockAchievement(Utf8(slug))));
        }

        internal static string SetStat(string slug, long value)
        {
            return ClientString(() => Copy(BlaziumAPI_SetStat(Utf8(slug), value)));
        }

        internal static string RecordEvent(string name)
        {
            return ClientString(() => Copy(BlaziumAPI_RecordEvent(Utf8(name))));
        }

        internal static string RecordStandardEvents(string buildId, string deviceUid)
        {
            return ClientString(() => Copy(BlaziumAPI_RecordStandardEvents(Utf8(buildId), Utf8(deviceUid))));
        }

        internal static string Progress()
        {
            return ClientString(() => Copy(BlaziumAPI_Progress()));
        }

        internal static string SetPresence(string status)
        {
            return ClientString(() => Copy(BlaziumAPI_SetPresence(Utf8(status))));
        }

        internal static string PatchNotices()
        {
            return ClientString(() => Copy(BlaziumAPI_PatchNotices()));
        }

        internal static string AckPatchNotices(string uidsJson)
        {
            return ClientString(() => Copy(BlaziumAPI_AckPatchNotices(Utf8(uidsJson))));
        }

        internal static string TransferItem(string itemIdsJson, long itemdefId, long count, string direction, string requestId)
        {
            return ClientString(() => Copy(BlaziumAPI_TransferItem(Utf8(itemIdsJson), itemdefId, count, Utf8(direction), Utf8(requestId))));
        }

        internal static string SocketItem(string parentId, string childId, long index, string requestId)
        {
            return ClientString(() => Copy(BlaziumAPI_SocketItem(Utf8(parentId), Utf8(childId), index, Utf8(requestId))));
        }

        internal static string UnsocketItem(string childId, string requestId)
        {
            return ClientString(() => Copy(BlaziumAPI_UnsocketItem(Utf8(childId), Utf8(requestId))));
        }

        internal static string SetItemStats(string itemId, string statsJson, string requestId)
        {
            return ClientString(() => Copy(BlaziumAPI_SetItemStats(Utf8(itemId), Utf8(statsJson), Utf8(requestId))));
        }

        internal static string UseItem(string itemId, string requestId)
        {
            return ClientString(() => Copy(BlaziumAPI_UseItem(Utf8(itemId), Utf8(requestId))));
        }

        internal static string ServerUnlockAchievement(string serverKey, string userUid, string slug)
        {
            return ServerString(() => Copy(BlaziumGameServer_UnlockAchievement(Utf8(serverKey), Utf8(userUid), Utf8(slug))));
        }

        internal static string ServerSetStat(string serverKey, string userUid, string slug, long value)
        {
            return ServerString(() => Copy(BlaziumGameServer_SetStat(Utf8(serverKey), Utf8(userUid), Utf8(slug), value)));
        }

        internal static string ServerRecordEvent(string serverKey, string userUid, string name)
        {
            return ServerString(() => Copy(BlaziumGameServer_RecordEvent(Utf8(serverKey), Utf8(userUid), Utf8(name))));
        }

        internal static string ServerProgressRead(string serverKey, string userUid)
        {
            return ServerString(() => Copy(BlaziumAPI_ServerProgressRead(Utf8(serverKey), Utf8(userUid))));
        }

        internal static string TrackEvent(string name, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_TrackEvent(Utf8(name), Utf8(fieldsJson))));
        }

        internal static string LevelStart(string level, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_LevelStart(Utf8(level), Utf8(fieldsJson))));
        }

        internal static string LevelComplete(string level, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_LevelComplete(Utf8(level), Utf8(fieldsJson))));
        }

        internal static string LevelFail(string level, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_LevelFail(Utf8(level), Utf8(fieldsJson))));
        }

        internal static string CurrencyEarned(string currency, double amount, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_CurrencyEarned(Utf8(currency), amount, Utf8(fieldsJson))));
        }

        internal static string CurrencySpent(string currency, double amount, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_CurrencySpent(Utf8(currency), amount, Utf8(fieldsJson))));
        }

        internal static string ItemAcquired(string itemId, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_ItemAcquired(Utf8(itemId), Utf8(fieldsJson))));
        }

        internal static string ItemUsed(string itemId, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_ItemUsed(Utf8(itemId), Utf8(fieldsJson))));
        }

        internal static string Purchase(string currency, long amountCents, string itemId, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_Purchase(Utf8(currency), amountCents, Utf8(itemId), Utf8(fieldsJson))));
        }

        internal static string AdEvent(string action, string adType, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_AdEvent(Utf8(action), Utf8(adType), Utf8(fieldsJson))));
        }

        internal static string ErrorEvent(string severity, string message, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_ErrorEvent(Utf8(severity), Utf8(message), Utf8(fieldsJson))));
        }

        internal static string Screen(string screenName, string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_Screen(Utf8(screenName), Utf8(fieldsJson))));
        }

        internal static string SetGlobalFields(string fieldsJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_SetGlobalFields(Utf8(fieldsJson))));
        }

        internal static string SetPlayerGroup(string group, string value)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_SetPlayerGroup(Utf8(group), Utf8(value))));
        }

        internal static string StartSession()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_StartSession()));
        }

        internal static string EndSession()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_EndSession()));
        }

        internal static string SetConsent(string choicesJson)
        {
            return AnalyticsString(() => Copy(BlaziumAPI_SetConsent(Utf8(choicesJson))));
        }

        internal static string FlushEvents()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_FlushEvents()));
        }

        internal static string ResetInstallId()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_ResetInstallId()));
        }

        internal static string DeleteMyData()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_DeleteMyData()));
        }

        internal static string FetchRemoteConfig()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_FetchRemoteConfig()));
        }

        internal static string RemoteConfig()
        {
            return AnalyticsString(() => Copy(BlaziumAPI_RemoteConfig()));
        }

        // null when the library is older than SDK 2.4.11 and does not have the call.
        internal static string SetConsentForText(string choicesJson, int text)
        {
            return Newer(() => Copy(BlaziumAPI_SetConsentForText(Utf8(choicesJson), text)));
        }

        internal static string SetScene(string name)
        {
            return Newer(() => Copy(BlaziumAPI_SetScene(Utf8(name))));
        }

        internal static string SetUserDir(string path)
        {
            return Newer(() => Copy(BlaziumAPI_SetUserDir(Utf8(path))));
        }

        private static string Newer(Func<string> call)
        {
            return AnalyticsString(delegate
            {
                try
                {
                    return call();
                }
                catch (EntryPointNotFoundException)
                {
                    return null;
                }
            });
        }

        private static string AnalyticsString(Func<string> call)
        {
            if (!Live(BlaziumSession.Kind.Client))
            {
                return BlaziumWebHost.FieldsUnsupported();
            }
            try
            {
                return call();
            }
            catch (EntryPointNotFoundException)
            {
                return BlaziumWebHost.FieldsUnsupported();
            }
            catch (DllNotFoundException)
            {
                return BlaziumWebHost.FieldsUnsupported();
            }
        }

        internal static string DecodeError(byte[] buf)
        {
            if (buf == null || buf.Length == 0)
            {
                return string.Empty;
            }
            int len = 0;
            while (len < buf.Length && buf[len] != 0)
            {
                len++;
            }
            if (len == 0)
            {
                return string.Empty;
            }
            return Encoding.UTF8.GetString(buf, 0, len);
        }

        private static string ClientString(Func<string> call)
        {
            if (!Live(BlaziumSession.Kind.Client))
            {
                return string.Empty;
            }
            return call();
        }

        private static string ServerString(Func<string> call)
        {
            if (!Live(BlaziumSession.Kind.Server))
            {
                return string.Empty;
            }
            return call();
        }

        private static string Copy(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero)
            {
                return string.Empty;
            }
            const int maxBytes = 1 << 20;
            int len = 0;
            while (len < maxBytes && Marshal.ReadByte(ptr, len) != 0)
            {
                len++;
            }
            if (len >= maxBytes)
            {
                return string.Empty;
            }
            if (len == 0)
            {
                return string.Empty;
            }
            byte[] bytes = new byte[len];
            Marshal.Copy(ptr, bytes, 0, len);
            return Encoding.UTF8.GetString(bytes);
        }

        internal static byte[] Utf8(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return new byte[] { 0 };
            }
            byte[] raw = Encoding.UTF8.GetBytes(value);
            byte[] terminated = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, terminated, 0, raw.Length);
            return terminated;
        }
    }
}
#else
namespace Blazium.Games
{
    // A browser build has no library. BlaziumAnalytics asks the page and never gets here.
    internal static class BlaziumNative
    {
        internal static string TrackEvent(string name, string fieldsJson) { return BlaziumWebHost.Unsupported("TrackEvent"); }
        internal static string LevelStart(string level, string fieldsJson) { return BlaziumWebHost.Unsupported("LevelStart"); }
        internal static string LevelComplete(string level, string fieldsJson) { return BlaziumWebHost.Unsupported("LevelComplete"); }
        internal static string LevelFail(string level, string fieldsJson) { return BlaziumWebHost.Unsupported("LevelFail"); }
        internal static string CurrencyEarned(string currency, double amount, string fieldsJson) { return BlaziumWebHost.Unsupported("CurrencyEarned"); }
        internal static string CurrencySpent(string currency, double amount, string fieldsJson) { return BlaziumWebHost.Unsupported("CurrencySpent"); }
        internal static string ItemAcquired(string itemId, string fieldsJson) { return BlaziumWebHost.Unsupported("ItemAcquired"); }
        internal static string ItemUsed(string itemId, string fieldsJson) { return BlaziumWebHost.Unsupported("ItemUsed"); }
        internal static string Purchase(string currency, long amountCents, string itemId, string fieldsJson) { return BlaziumWebHost.Unsupported("Purchase"); }
        internal static string AdEvent(string action, string adType, string fieldsJson) { return BlaziumWebHost.Unsupported("AdEvent"); }
        internal static string ErrorEvent(string severity, string message, string fieldsJson) { return BlaziumWebHost.Unsupported("ErrorEvent"); }
        internal static string Screen(string screenName, string fieldsJson) { return BlaziumWebHost.Unsupported("Screen"); }
        internal static string SetGlobalFields(string fieldsJson) { return BlaziumWebHost.Unsupported("SetGlobalFields"); }
        internal static string SetPlayerGroup(string group, string value) { return BlaziumWebHost.Unsupported("SetPlayerGroup"); }
        internal static string StartSession() { return BlaziumWebHost.Unsupported("StartSession"); }
        internal static string EndSession() { return BlaziumWebHost.Unsupported("EndSession"); }
        internal static string SetConsent(string choicesJson) { return BlaziumWebHost.Unsupported("SetConsent"); }
        internal static string FlushEvents() { return BlaziumWebHost.Unsupported("FlushEvents"); }
        internal static string ResetInstallId() { return BlaziumWebHost.Unsupported("ResetInstallId"); }
        internal static string DeleteMyData() { return BlaziumWebHost.Unsupported("DeleteMyData"); }
        internal static string FetchRemoteConfig() { return BlaziumWebHost.Unsupported("FetchRemoteConfig"); }
        internal static string RemoteConfig() { return BlaziumWebHost.Unsupported("RemoteConfig"); }
        internal static string SetConsentForText(string choicesJson, int text) { return null; }
        internal static string SetScene(string name) { return null; }
    }
}
#endif
