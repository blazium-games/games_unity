using System;

namespace Blazium.Games
{
    public static class BlaziumGameServer
    {
        public static BlaziumInitResult Init(ushort gamePort, string version, out string error)
        {
            if (BlaziumWebHost.Active)
            {
                error = "NOT_SUPPORTED: a dedicated server is not available in the browser";
                return BlaziumInitResult.FailedGeneric;
            }
            if (BlaziumSession.Current == BlaziumSession.Kind.Client)
            {
                error = "Do not call client init and dedicated-server init in the same process.";
                return BlaziumInitResult.FailedGeneric;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            error = "NOT_SUPPORTED: a dedicated server is not available in the browser";
            return BlaziumInitResult.FailedGeneric;
#else
            byte[] err = new byte[BlaziumNative.ErrMsgBytes];
            BlaziumInitResult result;
            try
            {
                result = BlaziumNative.BlaziumGameServer_InitFlat(gamePort, BlaziumNative.Utf8(version), err);
            }
            catch (DllNotFoundException)
            {
                error = "blazium_api64.dll or libblazium_api.so is missing";
                return BlaziumInitResult.FailedGeneric;
            }
            error = BlaziumNative.DecodeError(err);
            if (result == BlaziumInitResult.OK)
            {
                BlaziumSession.Current = BlaziumSession.Kind.Server;
            }
            return result;
#endif
        }

        public static void Shutdown()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return;
#else
            if (BlaziumWebHost.Active)
            {
                return;
            }
            if (BlaziumSession.Current != BlaziumSession.Kind.Server)
            {
                return;
            }
            BlaziumNative.BlaziumGameServer_Shutdown();
            BlaziumSession.Current = BlaziumSession.Kind.None;
#endif
        }

        public static void RunCallbacks()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return;
#else
            if (BlaziumWebHost.Active)
            {
                return;
            }
            if (BlaziumSession.Current != BlaziumSession.Kind.Server)
            {
                return;
            }
            BlaziumNative.BlaziumGameServer_RunCallbacks();
#endif
        }

        public static bool LogOn()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            if (BlaziumWebHost.Active)
            {
                return false;
            }
            return BlaziumNative.ServerLogOn();
#endif
        }

        public static void LogOff()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return;
#else
            if (BlaziumWebHost.Active)
            {
                return;
            }
            BlaziumNative.BlaziumGameServer_LogOff();
#endif
        }

        public static bool IsLoggedOn()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            if (BlaziumWebHost.Active)
            {
                return false;
            }
            return BlaziumNative.ServerLoggedOn();
#endif
        }

        public static string ServerId()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return string.Empty;
#else
            if (BlaziumWebHost.Active)
            {
                return string.Empty;
            }
            return BlaziumNative.ServerId();
#endif
        }

        public static string UnlockAchievement(string serverKey, string userUid, string slug)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("server_unlock_achievement");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("server_unlock_achievement");
            }
#if !UNITY_SERVER
            return "";
#else
            return BlaziumNative.ServerUnlockAchievement(serverKey, userUid, slug);
#endif
#endif
        }

        public static string SetStat(string serverKey, string userUid, string slug, long value)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("server_set_stat");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("server_set_stat");
            }
#if !UNITY_SERVER
            return "";
#else
            return BlaziumNative.ServerSetStat(serverKey, userUid, slug, value);
#endif
#endif
        }

        public static string RecordEvent(string serverKey, string userUid, string name)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("server_record_event");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("server_record_event");
            }
#if !UNITY_SERVER
            return "";
#else
            return BlaziumNative.ServerRecordEvent(serverKey, userUid, name);
#endif
#endif
        }

        public static string Progress(string serverKey, string userUid)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return BlaziumWebHost.Unsupported("server_progress");
#else
            if (BlaziumWebHost.Active)
            {
                return BlaziumWebHost.Unsupported("server_progress");
            }
#if !UNITY_SERVER
            return "";
#else
            return BlaziumNative.ServerProgressRead(serverKey, userUid);
#endif
#endif
        }
    }
}
