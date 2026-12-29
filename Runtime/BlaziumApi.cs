using System;
using System.Collections;

namespace Blazium.Games
{
    public static class BlaziumApi
    {
        // Set before StartLogin when the native library is not on the device. ConnectTransport sends the
        // HTTPS sign-in. RunConnect pumps the coroutine; a Unity player uses the built-in runner.
        public static string ConnectGameUid = "";
        public static IBlaziumSapiTransport ConnectTransport;
        public static Action<IEnumerator> RunConnect;
        internal static BlaziumPlayerSession ConnectSession;
        internal static bool LibraryMissing;
        public static BlaziumInitResult Init(out string error)
        {
            if (BlaziumSession.Current == BlaziumSession.Kind.Server)
            {
                error = "Do not call client init and dedicated-server init in the same process.";
                return BlaziumInitResult.FailedGeneric;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Init(out error);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Init(out error);
            }
            byte[] err = new byte[BlaziumNative.ErrMsgBytes];
            BlaziumInitResult result;
            try
            {
                result = BlaziumNative.BlaziumAPI_InitFlat(err);
            }
            catch (DllNotFoundException)
            {
                LibraryMissing = true;
                error = "blazium_api64.dll or libblazium_api.so is missing";
                return BlaziumInitResult.FailedGeneric;
            }
            error = BlaziumNative.DecodeError(err);
            if (result == BlaziumInitResult.OK)
            {
                BlaziumSession.Current = BlaziumSession.Kind.Client;
                BlaziumAnalytics.LibraryStarted();
#if UNITY_2021_3_OR_NEWER
                // The launcher takes the picture of a bug report only from here or from the temporary folder.
                BlaziumNative.SetUserDir(UnityEngine.Application.persistentDataPath);
#endif
            }
            return result;
#endif
        }

        public static void Shutdown()
        {
            BlaziumCrashes.Disable();
#if UNITY_WEBGL && !UNITY_EDITOR
            BlaziumWebHost.ShutdownClient();
#else
            if (BlaziumWebHost.Active)
            {
                BlaziumWebHost.ShutdownClient();
                return;
            }
            if (BlaziumSession.Current != BlaziumSession.Kind.Client)
            {
                return;
            }
            BlaziumNative.BlaziumAPI_Shutdown();
            BlaziumSession.Current = BlaziumSession.Kind.None;
#endif
        }

        public static void RunCallbacks()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            BlaziumWebHost.RunCallbacks();
#else
            if (BlaziumWebHost.Active)
            {
                BlaziumWebHost.RunCallbacks();
                return;
            }
            if (BlaziumSession.Current != BlaziumSession.Kind.Client)
            {
                return;
            }
            BlaziumNative.BlaziumAPI_RunCallbacks();
#endif
        }

        // Asks the host for a short-lived token for this game. audience is "sapi" or "lobby".
        // Returns JSON: {"ok":true,"token":"...","audience":"sapi","game_uid":"...","expires_at":"...","expires_in":600}
        // or {"ok":false,"code":"...","error":"..."}. The package never creates a token: the host asks blazium.games.
        // The library caches it until a minute before it expires, except a "server" token, which works once. Treat the token as a secret.
        // A WebGL player posts that request to the play origin instead of the desktop library.
        public static string RequestToken(string audience)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.RequestToken(audience);
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.RequestToken(audience);
            }
            return BlaziumNative.RequestToken(audience);
#endif
        }

        // Drops cached tokens, so the next RequestToken asks again. Call it after a 401.
        public static void ForgetTokens()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            BlaziumWebHost.ForgetTokens();
#else
            if (BlaziumWebHost.Active)
            {
                BlaziumWebHost.ForgetTokens();
                return;
            }
            BlaziumNative.ForgetTokens();
#endif
        }

        // ---- Sign-in without a launcher, through the native library --------------------------------
        // For a game whose game.blaze says "mode": "standalone" (SDK 2.2). Init succeeds with nobody
        // signed in. Call StartLogin, then poll LoginState: it carries state, login_url, user_code,
        // verification_url, gate and error. Show login_url as a link or QR code, or the short code on a
        // console. A game that cannot ship the native library signs in with BlaziumPlayerSession instead.
        // On the web player, StartLogin asks the page host with auth.promptSignIn.
        public static string StartLogin()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.PromptSignIn();
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.PromptSignIn();
            }
            if (LibraryMissing || !BlaziumNative.LibraryPresent())
            {
                LibraryMissing = true;
                return BeginConnect();
            }
            return BlaziumNative.StartLogin();
#endif
        }

        public static string LoginState()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthState();
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthState();
            }
            if (LibraryMissing && ConnectSession != null)
            {
                return ConnectState();
            }
            return BlaziumNative.LoginState();
#endif
        }

        public static string CancelLogin()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("cancel_login");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("cancel_login");
            }
            if (LibraryMissing && ConnectSession != null)
            {
                ConnectSession.Cancel();
                return "{\"ok\":true,\"state\":\"cancelled\"}";
            }
            return BlaziumNative.CancelLogin();
#endif
        }

        // Ends the session and forgets any saved copy. The browser host ends the play session.
        public static string Logout()
        {
            BlaziumCrashes.ChangePlayer();
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Player("auth.logout", "{}");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Player("auth.logout", "{}");
            }
            if (LibraryMissing && ConnectSession != null)
            {
                Pump(ConnectSession.Logout());
                return "{\"ok\":true}";
            }
            return BlaziumNative.Logout();
#endif
        }

        // The session token, for a platform secure store. Treat it as a password.
        public static string ExportSession()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("export_session");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("export_session");
            }
            if (LibraryMissing && ConnectSession != null)
            {
                return ConnectSession.Export();
            }
            return BlaziumNative.ExportSession();
#endif
        }

        public static string RestoreSession(string token)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.AuthState();
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.AuthState();
            }
            if (LibraryMissing && ConnectTransport != null)
            {
                if (ConnectSession == null)
                {
                    ConnectSession = new BlaziumPlayerSession(ConnectTransport, ConnectGameUid);
                }
                Pump(ConnectSession.Restore(token ?? string.Empty));
                return ConnectSession.LoggedOn ? "{\"ok\":true}" : "{\"ok\":false,\"code\":\"not_logged_on\"}";
            }
            return BlaziumNative.RestoreSession(token);
#endif
        }

        // A dedicated server or backend asks who a player is, from the "server" token the player's game
        // sent it. Needs the game's server key. Returns {"ok":true,"user_uid":"..."} or {"ok":false,...}.
        // A browser game cannot verify a player.
        public static string VerifyPlayer(string serverKey, string playerToken)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("VerifyPlayer");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("VerifyPlayer");
            }
            return BlaziumNative.VerifyPlayer(serverKey, playerToken);
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        static string BeginConnect()
        {
            if (string.IsNullOrEmpty(ConnectGameUid) || ConnectTransport == null)
            {
                return "{\"ok\":false,\"code\":\"game_uid_required\",\"error\":\"set BlaziumApi.ConnectGameUid and ConnectTransport before StartLogin\"}";
            }
            if (ConnectSession == null || ConnectSession.GameUid != ConnectGameUid)
            {
                ConnectSession = new BlaziumPlayerSession(ConnectTransport, ConnectGameUid);
            }
            Pump(ConnectSession.SignIn());
            return ConnectState();
        }

        static string ConnectState()
        {
            BlaziumPlayerSession session = ConnectSession;
            if (session == null)
            {
                return "{\"ok\":false,\"code\":\"not_logged_on\"}";
            }
            return "{\"ok\":true,\"state\":\"" + session.State.ToString().ToLowerInvariant() + "\",\"login_url\":\"" + BlaziumWebHost.Q(session.LoginUrl) + "\",\"user_code\":\"" + BlaziumWebHost.Q(session.UserCode) + "\",\"verification_url\":\"" + BlaziumWebHost.Q(session.VerificationUrl) + "\"}";
        }

#endif

        internal static void Pump(IEnumerator routine)
        {
            if (routine == null)
            {
                return;
            }
            if (RunConnect != null)
            {
                RunConnect(routine);
                return;
            }
#if UNITY_2021_3_OR_NEWER
            BlaziumConnectRunner.Run(routine);
#endif
        }
    }
}

#if UNITY_2021_3_OR_NEWER
namespace Blazium.Games
{
    sealed class BlaziumConnectRunner : UnityEngine.MonoBehaviour
    {
        public static void Run(System.Collections.IEnumerator routine)
        {
            UnityEngine.GameObject host = new UnityEngine.GameObject("BlaziumConnect");
            UnityEngine.Object.DontDestroyOnLoad(host);
            BlaziumConnectRunner runner = host.AddComponent<BlaziumConnectRunner>();
            runner.StartCoroutine(runner.Finish(routine));
        }

        private System.Collections.IEnumerator Finish(System.Collections.IEnumerator routine)
        {
            yield return routine;
            Destroy(gameObject);
        }
    }
}
#endif
