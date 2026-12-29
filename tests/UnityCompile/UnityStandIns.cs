// Stand-ins for the few Unity classes this package uses, only for the compile check in CI.
// They have the same names and signatures as in the Unity documentation, and do nothing.
using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public string name { get { return ""; } }
        public static bool operator ==(Scene a, Scene b) { return true; }
        public static bool operator !=(Scene a, Scene b) { return false; }
        public override bool Equals(object other) { return true; }
        public override int GetHashCode() { return 0; }
    }
    public static class SceneManager { public static Scene GetActiveScene() { return new Scene(); } }
}

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object target) { }
        public static void DontDestroyOnLoad(Object target) { }
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !ReferenceEquals(a, b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return 0; }
    }

    public class Component : Object
    {
        public GameObject gameObject { get { return null; } }
        public Transform transform { get { return null; } }
        public T GetComponent<T>() { return default(T); }
        public T GetComponentInChildren<T>() { return default(T); }
    }

    public class Transform : Component
    {
        public Transform root { get { return null; } }
        public void SetParent(Transform parent, bool worldPositionStays) { }
        public bool IsChildOf(Transform parent) { return false; }
        public Vector3 TransformPoint(Vector3 position) { return position; }
        public Vector3 InverseTransformPoint(Vector3 position) { return position; }
    }

    public class GameObject : Object
    {
        public GameObject(string name) { }
        public GameObject(string name, params Type[] components) { }
        public Transform transform { get { return null; } }
        public T GetComponent<T>() { return default(T); }
        public bool activeSelf { get { return true; } }
        public void SetActive(bool value) { }
        public T AddComponent<T>() where T : Component { return null; }
    }

    public class Coroutine { }

    public class Behaviour : Component { public bool isActiveAndEnabled { get { return true; } } }

    public class MonoBehaviour : Behaviour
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
        public static string consoleLogPath { get { return ""; } }
        public static bool isMobilePlatform { get { return false; } }
        public static SystemLanguage systemLanguage { get { return SystemLanguage.English; } }
        public static string version { get { return ""; } }
        public static string unityVersion { get { return ""; } }
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public static event LogCallback logMessageReceivedThreaded { add { } remove { } }
        public static event Action quitting { add { } remove { } }
    }

    public enum LogOption { None, NoStacktrace }
    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
    public enum LogType { Error, Assert, Warning, Log, Exception }

    public static class Debug
    {
        public static bool isDebugBuild { get { return false; } }
        public static void Log(object message) { }
        public static void LogFormat(LogType type, LogOption option, Object context, string format, params object[] args) { }
        public static void LogWarning(object message) { }
        public static void LogError(object message) { }
    }

    public static class Time { public static float realtimeSinceStartup { get { return 0; } } public static float timeScale { get; set; } public static int frameCount { get { return 0; } } }
    public static class SystemInfo
    {
        public static string operatingSystem { get { return ""; } }
        public static string processorType { get { return ""; } }
        public static string graphicsDeviceName { get { return ""; } }
        public static string graphicsDeviceVersion { get { return ""; } }
    }
    public static class Screen { public static int width { get { return 0; } } public static int height { get { return 0; } } public static float dpi { get { return 0; } } }
    public struct Rect
    {
        public Rect(float x, float y, float width, float height) { }
        public float height { get { return 0; } }
        public float yMin { get { return 0; } }
        public float yMax { get { return 0; } }
    }

    public static class Mathf
    {
        public static float Min(float a, float b) { return a < b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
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
        public int redirectLimit { get; set; }
        public void Abort() { }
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

namespace UnityEngine.Windows
{
    public static class CrashReporting
    {
        public static string crashReportFolder { get { return ""; } }
    }
}

namespace AOT
{
    public sealed class MonoPInvokeCallbackAttribute : Attribute { public MonoPInvokeCallbackAttribute(Type type) { } }
}
