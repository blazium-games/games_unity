// Stand-ins for the Unity classes of the bug report form, only for the compile check in CI.
using System;
using System.Collections;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace UnityEngine
{
    public enum SystemLanguage { English }
    public enum RenderTextureFormat { ARGB32 }
    public enum TextureFormat { RGB24 }
    public enum RenderMode { ScreenSpaceOverlay }
    public enum TextAnchor { MiddleLeft, MiddleCenter }
    public class RectOffset { public RectOffset(int left, int right, int top, int bottom) { } }
    public enum VerticalWrapMode { Truncate, Overflow }

    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string header) { } }
    public class WaitForEndOfFrame { }
    public class Font : Object { }
    public static class Resources { public static T GetBuiltinResource<T>(string path) where T : Object { return null; } }

    public struct Vector2
    {
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float x;
        public float y;
        public static Vector2 zero { get { return new Vector2(0, 0); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object other) { return other is Vector2 && (Vector2)other == this; }
        public override int GetHashCode() { return 0; }
    }

    public struct Vector3
    {
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0; }
        public float x;
        public float y;
        public float z;
    }

    public struct Color
    {
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public float r;
        public float g;
        public float b;
        public float a;
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static Color clear { get { return new Color(0, 0, 0, 0); } }
        public static Color operator *(Color a, float b) { return a; }
    }

    public class RectTransform : Transform
    {
        public Vector2 anchorMin { get; set; }
        public Vector2 anchorMax { get; set; }
        public Vector2 pivot { get; set; }
        public Vector2 offsetMin { get; set; }
        public Vector2 offsetMax { get; set; }
        public Vector2 sizeDelta { get; set; }
        public Vector2 anchoredPosition { get; set; }
        public Rect rect { get { return new Rect(); } }
    }

    public class Texture : Object { public virtual int width { get { return 0; } } public virtual int height { get { return 0; } } }

    public class Texture2D : Texture
    {
        public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain) { }
        public void ReadPixels(Rect source, int destX, int destY) { }
        public void Apply() { }
    }

    public class RenderTexture : Texture
    {
        public static RenderTexture active { get; set; }
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer, RenderTextureFormat format) { return null; }
        public static void ReleaseTemporary(RenderTexture temp) { }
    }

    public static class Graphics { public static void Blit(Texture source, RenderTexture dest) { } }
    public static class ScreenCapture { public static Texture2D CaptureScreenshotAsTexture() { return null; } }
    public static class ImageConversion { public static byte[] EncodeToJPG(this Texture2D tex, int quality) { return null; } }

    public sealed class Canvas : Behaviour
    {
        public RenderMode renderMode { get; set; }
        public int sortingOrder { get; set; }
        public static void ForceUpdateCanvases() { }
    }
}

namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public delegate void UnityAction<T>(T value);
    public class UnityEvent { public void AddListener(UnityAction call) { } }
    public class UnityEvent<T> { public void AddListener(UnityAction<T> call) { } }
}

namespace UnityEngine.EventSystems
{
    public class BaseEventData { }
    public interface ICancelHandler { void OnCancel(BaseEventData eventData); }
    public class StandaloneInputModule : MonoBehaviour { }
    public class EventSystem : MonoBehaviour
    {
        public static EventSystem current { get; set; }
        public GameObject currentSelectedGameObject { get { return null; } }
        public void SetSelectedGameObject(GameObject selected) { }
    }
}

namespace UnityEngine.InputSystem.UI
{
    public class InputSystemUIInputModule : MonoBehaviour { public void AssignDefaultActions() { } }
}

namespace UnityEngine.UI
{
    public class Graphic : MonoBehaviour
    {
        public Color color { get; set; }
        public bool raycastTarget { get; set; }
        public RectTransform rectTransform { get { return null; } }
    }
    public class Image : Graphic { }
    public class RawImage : Graphic { public Texture texture { get; set; } }
    public class Text : Graphic
    {
        public Font font { get; set; }
        public int fontSize { get; set; }
        public string text { get; set; }
        public TextAnchor alignment { get; set; }
        public bool supportRichText { get; set; }
        public VerticalWrapMode verticalOverflow { get; set; }
        public bool resizeTextForBestFit { get; set; }
        public int resizeTextMinSize { get; set; }
        public int resizeTextMaxSize { get; set; }
    }
    public struct ColorBlock
    {
        public static ColorBlock defaultColorBlock;
        public Color normalColor { get; set; }
        public Color highlightedColor { get; set; }
        public Color selectedColor { get; set; }
        public Color pressedColor { get; set; }
        public Color disabledColor { get; set; }
        public float fadeDuration { get; set; }
    }
    public struct Navigation
    {
        public enum Mode { Explicit = 4 }
        public Mode mode { get; set; }
        public Selectable selectOnUp { get; set; }
        public Selectable selectOnDown { get; set; }
        public Selectable selectOnLeft { get; set; }
        public Selectable selectOnRight { get; set; }
    }
    public class Selectable : MonoBehaviour
    {
        public bool interactable { get; set; }
        public Graphic targetGraphic { get; set; }
        public ColorBlock colors { get; set; }
        public Navigation navigation { get; set; }
    }
    public class Button : Selectable
    {
        public class ButtonClickedEvent : UnityEvent { }
        public ButtonClickedEvent onClick { get; set; }
    }
    public class Toggle : Selectable
    {
        public ToggleGroup group { get; set; }
        public void SetIsOnWithoutNotify(bool value) { isOn = value; }
        public class ToggleEvent : UnityEvent<bool> { }
        public ToggleEvent onValueChanged;
        public Graphic graphic;
        public bool isOn { get; set; }
    }
    public class ToggleGroup : MonoBehaviour { }
    public class InputField : Selectable
    {
        public delegate char OnValidateInput(string text, int charIndex, char addedChar);
        public class OnChangeEvent : UnityEvent<string> { }
        public class EndEditEvent : UnityEvent<string> { }
        public enum LineType { SingleLine, MultiLineSubmit, MultiLineNewline }
        public OnValidateInput onValidateInput { get; set; }
        public OnChangeEvent onValueChanged { get; set; }
        public EndEditEvent onEndEdit { get; set; }
        public LineType lineType { get; set; }
        public int characterLimit { get; set; }
        public bool customCaretColor { get; set; }
        public Color caretColor { get; set; }
        public Text textComponent { get; set; }
        public Graphic placeholder { get; set; }
        public string text { get; set; }
        public bool wasCanceled { get { return false; } }
        public void DeactivateInputField() { }
    }
    public class CanvasScaler : MonoBehaviour { public float scaleFactor { get; set; } }
    public class GraphicRaycaster : MonoBehaviour { }
    public class RectMask2D : MonoBehaviour { }
    public class LayoutElement : MonoBehaviour
    {
        public float minWidth { get; set; }
        public float minHeight { get; set; }
        public float preferredWidth { get; set; }
        public float preferredHeight { get; set; }
        public float flexibleWidth { get; set; }
    }
    public class VerticalLayoutGroup : HorizontalOrVerticalLayoutGroup { }
    public class HorizontalLayoutGroup : HorizontalOrVerticalLayoutGroup { }
    public abstract class HorizontalOrVerticalLayoutGroup : MonoBehaviour
    {
        public RectOffset padding { get; set; }
        public TextAnchor childAlignment { get; set; }
        public float spacing { get; set; }
        public bool childControlWidth { get; set; }
        public bool childControlHeight { get; set; }
        public bool childForceExpandWidth { get; set; }
        public bool childForceExpandHeight { get; set; }
    }
    public class ContentSizeFitter : MonoBehaviour
    {
        public enum FitMode { Unconstrained, MinSize, PreferredSize }
        public FitMode verticalFit { get; set; }
    }
    public class Scrollbar : Selectable
    {
        public enum Direction { BottomToTop }
        public RectTransform handleRect { get; set; }
        public Direction direction { get; set; }
    }
    public class ScrollRect : MonoBehaviour
    {
        public enum MovementType { Unrestricted, Elastic, Clamped }
        public enum ScrollbarVisibility { AutoHide }
        public Scrollbar verticalScrollbar { get; set; }
        public ScrollbarVisibility verticalScrollbarVisibility { get; set; }
        public float scrollSensitivity { get; set; }
        public RectTransform viewport { get; set; }
        public RectTransform content { get; set; }
        public bool horizontal { get; set; }
        public MovementType movementType { get; set; }
    }
    public class AspectRatioFitter : MonoBehaviour
    {
        public enum AspectMode { None, WidthControlsHeight, HeightControlsWidth, FitInParent }
        public AspectMode aspectMode { get; set; }
        public float aspectRatio { get; set; }
    }
}
