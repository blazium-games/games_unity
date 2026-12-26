#if UNITY_2021_3_OR_NEWER
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Blazium.Games
{
    // Put this on one object of the first scene. It starts the analytics session, sends what waits when the
    // player leaves the app, starts a new session after 30 minutes away, and ends the session on quit.
    // In a browser the page does all of this.
    [DisallowMultipleComponent]
    [AddComponentMenu("Blazium/Analytics Session")]
    public sealed class BlaziumAnalyticsSession : MonoBehaviour
    {
        [Tooltip("The game uid, from the game's page on blazium.games.")]
        public string GameUid = string.Empty;
        [Tooltip("The id of this build. Change it for each release.")]
        public string BuildId = string.Empty;
        [Tooltip("Store and send nothing before BlaziumAnalytics.SetConsent. For Android, iOS, tvOS and macOS. On Windows and Linux use require_consent in game.blaze.")]
        public bool RequireConsent = true;

        private static BlaziumAnalyticsSession current;
#if !UNITY_WEBGL || UNITY_EDITOR
        private int tries = 60;
        private float nextTry;
#endif

        private void Awake()
        {
            if (current != null)
            {
                Destroy(this);
                return;
            }
            current = this;
            DontDestroyOnLoad(transform.root.gameObject);
            string answer = BlaziumAnalytics.Configure(GameUid, BuildId, RequireConsent);
            if (!BlaziumWebHost.Ok(answer) && BlaziumAnalytics.WithoutLibrary)
            {
                Debug.LogError("[Blazium] Analytics sends nothing: " + BlaziumJson.Field(answer, "error") + ".");
            }
        }

        private void Update()
        {
            BlaziumAnalytics.Tick();
#if !UNITY_WEBGL || UNITY_EDITOR
            // The library takes the session only after BlaziumApi.Init.
            if (tries > 0 && Time.realtimeSinceStartup >= nextTry)
            {
                nextTry = Time.realtimeSinceStartup + 1f;
                tries = BlaziumWebHost.Ok(BlaziumAnalytics.StartSession()) ? 0 : tries - 1;
            }
#endif
        }

        private void OnApplicationPause(bool paused)
        {
            if (current == this)
            {
                BlaziumAnalytics.Paused(paused);
            }
        }

        private void OnApplicationQuit()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (current == this && tries == 0)
            {
                BlaziumAnalytics.EndSession();
            }
#endif
        }
    }

    // What an event says about the device: no serial number, advertising id or other id of the device.
    internal static class BlaziumUnityDevice
    {
        internal static Dictionary<string, string> Fields()
        {
#if UNITY_ANDROID
            string os = "android";
#elif UNITY_IOS || UNITY_TVOS
            string os = "ios";
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            string os = "windows";
#elif UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            string os = "linux";
#else
            string os = "macos";
#endif
            string arch;
            switch (RuntimeInformation.ProcessArchitecture)
            {
                case Architecture.Arm64: arch = "arm64"; break;
                case Architecture.Arm: arch = "arm32"; break;
                case Architecture.X86: arch = "x86"; break;
                default: arch = "x86_64"; break;
            }
            Dictionary<string, string> fields = new Dictionary<string, string>();
            fields["app_version"] = BlaziumEventSender.Cut(Application.version, 64);
            fields["platform"] = os;
            fields["os"] = os;
            fields["arch"] = arch;
            fields["channel"] = "stable";
            fields["os_version"] = BlaziumEventSender.Cut(SystemInfo.operatingSystem, 64);
            fields["sdk_name"] = "unity-sdk";
            fields["sdk_version"] = BlaziumEventSender.SdkVersion;
            fields["engine_version"] = BlaziumEventSender.Cut("Unity " + Application.unityVersion, 64);
            string language = CultureInfo.CurrentCulture.Name;
            if (!string.IsNullOrEmpty(language) && language.Length <= 16)
            {
                fields["language"] = language;
            }
            return fields;
        }
    }
}
#endif
