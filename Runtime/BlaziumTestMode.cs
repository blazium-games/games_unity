using System;
using System.Collections;
using System.Collections.Generic;

namespace Blazium.Games
{
    // On by default in the Unity editor. RecordEvent and RecordStandardEvents then send the event at once,
    // marked as a test so it never counts as a player, and print what the service says about it.
    // Players' builds are not affected.
    public static class BlaziumTestMode
    {
#if UNITY_EDITOR
        public static bool Enabled = true;
#else
        public static bool Enabled = false;
#endif
        // The game and a registered build of it. Without a GameUid, the signed-in game or
        // BlaziumApi.ConnectGameUid is used. RecordStandardEvents fills an empty BuildId.
        public static string GameUid = string.Empty;
        public static string BuildId = string.Empty;

        // Receives each line, and true when something must be corrected. Without it, lines go to the Console.
        public static Action<string, bool> Log;

        // Null uses UnityWebRequest.
        public static IBlaziumSapiTransport Transport;

        internal static string ApiBase = BlaziumPlayerSession.DefaultApiBase;
        private static bool explained;

        internal static void Reset()
        {
            Enabled = false;
            GameUid = string.Empty;
            BuildId = string.Empty;
            Log = null;
            Transport = null;
            explained = false;
        }

        // The answer to the game, or null when the event has to go the normal way.
        internal static string Record(string name, string fieldsJson, string buildId = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return null; // the page sends the events
#else
            if (!Enabled)
            {
                return null;
            }
            string fields = BlaziumWebHost.NoFields(fieldsJson) ? "{}" : fieldsJson.Trim();
            if (!BlaziumWebHost.IsObject(fields))
            {
                Print((name ?? string.Empty) + ": refused. The fields must be a JSON object, such as {\"score\":1200}.", true);
                return BlaziumWebHost.Fail("BAD_REQUEST", "fields must be a JSON object");
            }
            IBlaziumSapiTransport transport = Transport;
#if UNITY_2021_3_OR_NEWER
            if (BlaziumApi.RunConnect == null && !UnityEngine.Application.isPlaying)
            {
                return null;
            }
            if (transport == null)
            {
                transport = new BlaziumUnityTransport();
            }
#endif
            string game = Game();
            if (string.IsNullOrEmpty(buildId))
            {
                buildId = BuildId;
            }
            else if (string.IsNullOrEmpty(BuildId))
            {
                BuildId = buildId; // for the events that follow
            }
            string build = (buildId ?? string.Empty).Trim();
            if (transport == null || game.Length == 0 || build.Length == 0)
            {
                if (!explained)
                {
                    explained = true;
                    Print("Test mode cannot check events yet. Set BlaziumTestMode.GameUid and BlaziumTestMode.BuildId, or turn it off with BlaziumTestMode.Enabled = false.", true);
                }
                return null;
            }
            BlaziumSapiRequest request = new BlaziumSapiRequest();
            request.Url = ApiBase + "/public/events";
            request.Headers["Content-Type"] = "application/json";
            request.Headers["X-App-Id"] = game;
            request.Headers["X-Build-Id"] = build;
            request.Body = "{\"editor_test\":true,\"partial\":true,\"events\":[{\"event\":\"" + BlaziumWebHost.Q(name) + "\",\"anonymous\":true,\"properties\":" + fields + "}]}";
            BlaziumApi.Pump(Send(transport, request, name ?? string.Empty));
            return "{\"ok\":true,\"data\":{\"test\":true}}";
#endif
        }

        private static string Game()
        {
            string uid = (GameUid ?? string.Empty).Trim();
            if (uid.Length == 0)
            {
                uid = (BlaziumApi.ConnectGameUid ?? string.Empty).Trim();
            }
            if (uid.Length == 0 && BlaziumSession.Current == BlaziumSession.Kind.Client)
            {
                uid = BlaziumUser.GameUid() ?? string.Empty;
            }
            return uid;
        }

        private static IEnumerator Send(IBlaziumSapiTransport transport, BlaziumSapiRequest request, string name)
        {
            BlaziumSapiResult result = new BlaziumSapiResult();
            yield return transport.Send(request, result);
            Explain(name, result);
        }

        private static void Explain(string name, BlaziumSapiResult result)
        {
            if (result.Status == 0)
            {
                Print(name + ": not sent. The service could not be reached.", true);
                return;
            }
            List<string> messages = BlaziumJson.Strings(result.Body, "message");
            bool stored = result.Status == 202 && BlaziumJson.Field(result.Body, "count") == "1";
            if (stored && messages.Count == 0)
            {
                Print(name + ": accepted.", false);
                return;
            }
            if (messages.Count == 0)
            {
                messages.Add("The service answered " + result.Status + ".");
            }
            foreach (string message in messages)
            {
                Print(name + (stored ? ": accepted, but " : ": refused. ") + message, true);
            }
        }

        private static void Print(string line, bool problem)
        {
            line = "[Blazium test] " + line;
            if (Log != null)
            {
                Log(line, problem);
                return;
            }
#if UNITY_2021_3_OR_NEWER
            if (problem)
            {
                UnityEngine.Debug.LogWarning(line);
            }
            else
            {
                UnityEngine.Debug.Log(line);
            }
#endif
        }
    }
}
