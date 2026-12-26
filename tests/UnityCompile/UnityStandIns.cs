// Stand-ins for the few Unity classes this package uses, only for the compile check in CI.
// They have the same names and signatures as in the Unity documentation, and do nothing.
using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine.SceneManagement
{
    public struct Scene { public string name { get { return ""; } } }
    public static class SceneManager { public static Scene GetActiveScene() { return new Scene(); } }
}

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object target) { }
        public static void DontDestroyOnLoad(Object target) { }
    }

    public class Component : Object
    {
        public GameObject gameObject { get { return null; } }
        public Transform transform { get { return null; } }
    }

    public class Transform : Component
    {
        public Transform root { get { return null; } }
    }

    public class GameObject : Object
    {
        public GameObject(string name) { }
        public T AddComponent<T>() where T : Component { return null; }
    }

    public class Coroutine { }

    public class MonoBehaviour : Component
    {
        public Coroutine StartCoroutine(IEnumerator routine) { return null; }
    }

    public class AsyncOperation { }
    public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float time) { } }
    public sealed class DisallowMultipleComponent : Attribute { }
    public sealed class AddComponentMenu : Attribute { public AddComponentMenu(string menuName) { } }
    public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string tooltip) { } }

    public static class Application
    {
        public static bool isPlaying { get { return true; } }
        public static string persistentDataPath { get { return ""; } }
        public static string version { get { return ""; } }
        public static string unityVersion { get { return ""; } }
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public static event LogCallback logMessageReceivedThreaded { add { } remove { } }
        public static event Action quitting { add { } remove { } }
    }

    public enum LogType { Error, Assert, Warning, Log, Exception }

    public static class Debug
    {
        public static bool isDebugBuild { get { return false; } }
        public static void Log(object message) { }
        public static void LogWarning(object message) { }
        public static void LogError(object message) { }
    }

    public static class Time { public static float realtimeSinceStartup { get { return 0; } } }
    public static class SystemInfo { public static string operatingSystem { get { return ""; } } }
    public static class Screen { public static int width { get { return 0; } } public static int height { get { return 0; } } }
    public struct Rect { public Rect(float x, float y, float width, float height) { } }

    public static class Mathf
    {
        public static float Min(float a, float b) { return a < b ? a : b; }
    }

    public class GUILayoutOption { }

    public static class GUILayout
    {
        public static void BeginArea(Rect screenRect) { }
        public static void EndArea() { }
        public static void Label(string text, params GUILayoutOption[] options) { }
        public static bool Button(string text, params GUILayoutOption[] options) { return false; }
    }

    public static class PlayerPrefs
    {
        public static string GetString(string key, string defaultValue) { return defaultValue; }
        public static void SetString(string key, string value) { }
        public static int GetInt(string key) { return 0; }
        public static void SetInt(string key, int value) { }
        public static bool HasKey(string key) { return false; }
        public static void DeleteKey(string key) { }
        public static void Save() { }
    }
}

namespace UnityEngine.Networking
{
    public class DownloadHandler { public string text { get { return ""; } } }
    public class DownloadHandlerBuffer : DownloadHandler { }
    public class UploadHandler { }
    public class UploadHandlerRaw : UploadHandler { public UploadHandlerRaw(byte[] data) { } }
    public class UnityWebRequestAsyncOperation : AsyncOperation { }

    public class UnityWebRequest : IDisposable
    {
        public enum Result { InProgress, Success, ConnectionError, ProtocolError, DataProcessingError }
        public UnityWebRequest(string url, string method) { }
        public int timeout { get; set; }
        public DownloadHandler downloadHandler { get; set; }
        public UploadHandler uploadHandler { get; set; }
        public Result result { get { return Result.Success; } }
        public long responseCode { get { return 0; } }
        public void SetRequestHeader(string name, string value) { }
        public string GetResponseHeader(string name) { return null; }
        public UnityWebRequestAsyncOperation SendWebRequest() { return null; }
        public void Dispose() { }
    }
}

namespace AOT
{
    public sealed class MonoPInvokeCallbackAttribute : Attribute { public MonoPInvokeCallbackAttribute(Type type) { } }
}
