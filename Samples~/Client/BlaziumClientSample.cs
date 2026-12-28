using UnityEngine;

namespace Blazium.Games.Samples
{
    // One-shot client check. A shipping scene uses BlaziumTick and does not shut down in Start.
    public sealed class BlaziumClientSample : MonoBehaviour
    {
        private System.Collections.IEnumerator Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Register level_complete for the game first. The page answers later, through HostReply.
            gameObject.AddComponent<BlaziumTick>();
            BlaziumWebHost.HostReply += (method, json) => Debug.Log(method + " " + json);
            BlaziumUser.RecordEvent("level_complete", "{\"score\":1200}");
#endif
            string error;
            BlaziumInitResult result = BlaziumApi.Init(out error);
            if (result != BlaziumInitResult.OK)
            {
                Debug.LogError("Blazium init failed: " + (int)result + " " + error);
                yield break;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            // The page may need a moment before it knows who is signed in.
            for (float until = Time.realtimeSinceStartup + 10f; BlaziumApi.LoginState().Contains("TIMEOUT") && Time.realtimeSinceStartup < until;)
            {
                yield return null;
            }
#endif
            if (!BlaziumUser.IsLoggedOn())
            {
                BlaziumApi.Shutdown();
                Debug.LogError("Blazium init returned OK without a logged-on user");
                yield break;
            }
            BlaziumApi.RunCallbacks();
            Debug.Log("logged_on uid=" + BlaziumUser.UserUid()
                + " name=" + BlaziumUser.DisplayName()
                + " user=" + BlaziumUser.Username()
                + " game=" + BlaziumUser.GameUid());
            // Empty: the lobby type that is set for the game. The lobby server refuses any other type.
            Debug.Log(BlaziumLobby.CreateLobby(""));
            Debug.Log(BlaziumUser.ReportBug("player fell through the floor", "1.0.0", "Windows", "x64", "", "build-1", ""));
            BlaziumApi.Shutdown();
        }
    }
}
