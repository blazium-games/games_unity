using UnityEngine;

namespace Blazium.Games.Samples
{
    // Asks the player once, then sends a level. Add this and a BlaziumAnalyticsSession, with your game uid
    // and build id, to an object in an empty scene and press Play. In the editor the Console shows the answers.
    public sealed class BlaziumAnalyticsSample : MonoBehaviour
    {
        private const string Key = "analytics_allowed";
        private float started;

        private void Start()
        {
            if (PlayerPrefs.HasKey(Key))
            {
                Choose(PlayerPrefs.GetInt(Key) == 1); // a browser game needs the choice at each start
            }
            BlaziumAnalytics.Screen("level_select");
        }

        // Call this from your settings menu too, so that players can change their mind.
        private static void Choose(bool allowed)
        {
            PlayerPrefs.SetInt(Key, allowed ? 1 : 0);
            PlayerPrefs.Save();
            BlaziumAnalytics.SetConsent(allowed ? "{\"usage\":true,\"errors\":true}" : "false");
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(20, 20, Mathf.Min(420, Screen.width - 40), Screen.height - 40));
            if (!PlayerPrefs.HasKey(Key))
            {
                GUILayout.Label("May we record how you play, such as the levels you finish? We do not record your name. The game works the same if you say no.");
                if (GUILayout.Button("Yes, record it"))
                {
                    Choose(true);
                }
                if (GUILayout.Button("No"))
                {
                    Choose(false);
                }
            }
            if (GUILayout.Button("Start level 1"))
            {
                started = Time.realtimeSinceStartup;
                Debug.Log(BlaziumAnalytics.LevelStart("level-1"));
            }
            if (started > 0 && GUILayout.Button("Finish level 1"))
            {
                int seconds = (int)(Time.realtimeSinceStartup - started);
                Debug.Log(BlaziumAnalytics.LevelComplete("level-1", "{\"score\":120,\"seconds\":" + seconds + "}"));
                started = 0;
            }
            if (PlayerPrefs.HasKey(Key) && GUILayout.Button("Delete my data"))
            {
                Debug.Log(BlaziumAnalytics.DeleteMyData());
            }
            GUILayout.EndArea();
        }
    }
}
