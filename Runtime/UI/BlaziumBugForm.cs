#if UNITY_2021_3_OR_NEWER
using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && BLAZIUM_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem.UI;
#endif

namespace Blazium.Games
{
    // A ready "Report a bug" form. Put it on one object of the first scene, enter the two ids and call Open().
    // It takes a picture of the game before it opens and shows it. The picture and the technical details are
    // only sent when the player ticks them, and nothing is sent before the player presses Send.
    // It needs the packages Unity UI, Screen Capture and Image Conversion, which a new project has.
    [DisallowMultipleComponent]
    [AddComponentMenu("Blazium/Bug Report Form")]
    public sealed class BlaziumBugForm : MonoBehaviour
    {
        [Tooltip("The game uid, from the game's page on blazium.games.")]
        public string GameUid = string.Empty;
        [Tooltip("The id of this build. A player who is not signed in can only report a build that the service knows.")]
        public string BuildId = string.Empty;
        [Tooltip("Stops the game time while the form is open.")]
        public bool PauseGame = true;

        [Header("Look")]
        public Font TextFont;
        public int TextSize = 18;
        public Color PanelColor = new Color(0.13f, 0.14f, 0.17f, 1f);
        public Color FieldColor = new Color(0.22f, 0.24f, 0.29f, 1f);
        public Color TextColor = Color.white;
        [Tooltip("The control that the keyboard or gamepad is on.")]
        public Color SelectedColor = new Color(0.16f, 0.42f, 0.78f, 1f);

        [Header("Texts")]
        public string TitleText = "Report a bug";
        public string HintText = "What happened, and what did you expect?";
        public string PictureText = "Send this picture";
        public string DetailsText = "Send technical details (scene, time, engine, system, window size, language, last log lines)";
        [Tooltip("Shown instead of the text above when Open gets a text of the game.")]
        public string DetailsNoteText = "Send technical details (scene, time, engine, system, window size, language, last log lines, and a note from the game)";
        public string SendText = "Send";
        public string CancelText = "Cancel";
        public string CloseText = "Close";
        public string SendingText = "Sending...";
        public string SentText = "Thank you. The report was sent.";
        public string SavedText = "There is no connection. The report is kept on this device and is sent later.";
        public string NoPictureText = "The picture could not be sent. The report was sent without it.";

        // Translates each text above. Without it they are shown as they are.
        public Func<string, string> Translate;
        // Set it when the player signs in through BlaziumPlayerSession instead of the Blazium library.
        public BlaziumPlayerSession Session
        {
            get { return session; }
            set
            {
                session = value;
                if (GameUid.Trim().Length > 0)
                {
                    BlaziumBugReports.Configure(GameUid, BuildId, session);
                }
            }
        }
        public event Action Closed;
        // The answer for each report that the player sent with this form.
        public event Action<BlaziumBugResult> Answered;

        public bool IsOpen { get { return opening || root != null; } }

        private const int MaxPictureSide = 1600;
        private const int LogTail = 64 * 1024;

        private BlaziumPlayerSession session;
        private bool opening;
        private int generation; // moves on when the form closes, so an old answer changes nothing
        private bool busy;
        private float timeScale = 1f;
        private string extra = string.Empty;
        private Texture2D picture;
        private byte[] pictureBytes;
        private GameObject root;
        private GameObject madeEvents;
        private GameObject before;
        private RectTransform panel;
        private RectTransform fields;
        private RectTransform column;
        private GameObject followed;
        private InputField message;
        private string typed = string.Empty;
        private int fieldLeft = -1;
        private bool leaveField;
        private Toggle sendPicture;
        private Toggle sendDetails;
        private Text status;
        private Button send;
        private Button cancel;
        private Vector2 fitted;

        private void Start()
        {
            Session = session;
        }

        private void Update()
        {
            BlaziumBugReports.Tick();
            if (root == null)
            {
                return;
            }
            Fit();
            FollowSelection();
            if (leaveField)
            {
                leaveField = false;
                message.DeactivateInputField();
                Select(sendPicture != null ? (Selectable)sendPicture : sendDetails);
            }
        }

        private void OnDestroy()
        {
            Close();
        }

        // extraDetails is text of your own, such as the last checkpoint. It is only sent when the player
        // agrees to the technical details. The checkbox then shows DetailsNoteText.
        public void Open(string extraDetails = "")
        {
            if (IsOpen || !isActiveAndEnabled)
            {
                return;
            }
            extra = extraDetails ?? string.Empty;
            opening = true;
            StartCoroutine(TakePictureAndOpen(generation));
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }
            generation++;
            bool shown = root != null;
            opening = false;
            busy = false;
            if (picture != null)
            {
                Destroy(picture);
            }
            picture = null;
            pictureBytes = null;
            typed = string.Empty;
            if (!shown)
            {
                return;
            }
            Destroy(root);
            root = null;
            if (madeEvents != null)
            {
                Destroy(madeEvents);
                madeEvents = null;
            }
            else if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(before);
            }
            before = null;
            if (PauseGame)
            {
                Time.timeScale = timeScale;
            }
            if (Closed != null)
            {
                Closed();
            }
        }

        private void OnDisable()
        {
            Close();
        }

        private IEnumerator TakePictureAndOpen(int mine)
        {
            yield return new WaitForEndOfFrame();
            if (mine != generation)
            {
                yield break;
            }
            try
            {
                TakePicture();
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Blazium] The bug report form has no picture: " + error.Message);
                picture = null;
                pictureBytes = null;
            }
            opening = false;
            timeScale = Time.timeScale;
            if (PauseGame)
            {
                Time.timeScale = 0f;
            }
            Build();
        }

        // Small enough for the report of a guest (2 MiB).
        private void TakePicture()
        {
            Texture2D full = ScreenCapture.CaptureScreenshotAsTexture();
            if (full == null)
            {
                return;
            }
            float scale = Mathf.Min(1f, MaxPictureSide / (float)Mathf.Max(full.width, full.height));
            int width = Mathf.Max(1, (int)(full.width * scale));
            int height = Mathf.Max(1, (int)(full.height * scale));
            RenderTexture small = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            RenderTexture active = RenderTexture.active;
            try
            {
                Graphics.Blit(full, small);
                RenderTexture.active = small;
                picture = new Texture2D(width, height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                picture.Apply();
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(small);
                Destroy(full);
            }
            pictureBytes = picture.EncodeToJPG(80);
        }

        // ---- the form ----------------------------------------------------------------------------------

        private void Build()
        {
            if (TextFont == null)
            {
#if UNITY_2022_2_OR_NEWER
                TextFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
                TextFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
            }
            root = new GameObject("Blazium Bug Report", typeof(RectTransform));
            DontDestroyOnLoad(root); // this object can be part of another canvas, so the form has no parent
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            root.AddComponent<CanvasScaler>();
            root.AddComponent<GraphicRaycaster>();
            UseEvents();

            RectTransform shade = Child(root.transform, "Shade");
            Stretch(shade, 0f, 0f, 0f, 0f);
            shade.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f); // also keeps clicks off the game

            panel = Child(root.transform, "Panel");
            panel.gameObject.AddComponent<Image>().color = PanelColor;

            // The status and the buttons stay in view on a small screen. Only the fields scroll.
            fields = Child(panel, "Fields");
            Stretch(fields, 16f, 16f, 16f, 140f);
            fields.gameObject.AddComponent<RectMask2D>();
            fields.gameObject.AddComponent<Image>().color = Color.clear;
            column = Child(fields, "Column");
            column.anchorMin = new Vector2(0f, 1f);
            column.anchorMax = new Vector2(1f, 1f);
            column.pivot = new Vector2(0.5f, 1f);
            column.offsetMin = column.offsetMax = Vector2.zero;
            VerticalLayoutGroup rows = column.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = 12f;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandHeight = false;
            column.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect scroll = fields.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = fields;
            scroll.content = column;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            Label(column, TitleText, TextSize + 6);
            BuildMessage(column);
            sendPicture = null;
            if (picture != null)
            {
                RectTransform holder = Child(column, "Picture");
                holder.gameObject.AddComponent<LayoutElement>().preferredHeight = 140f;
                RectTransform view = Child(holder, "Image");
                Stretch(view, 0f, 0f, 0f, 0f);
                RawImage image = view.gameObject.AddComponent<RawImage>();
                image.texture = picture;
                image.color = new Color(1f, 1f, 1f, 0.25f);
                AspectRatioFitter ratio = view.gameObject.AddComponent<AspectRatioFitter>();
                ratio.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                ratio.aspectRatio = picture.width / (float)picture.height;
                sendPicture = Check(column, PictureText);
                sendPicture.onValueChanged.AddListener(delegate (bool on) { image.color = new Color(1f, 1f, 1f, on ? 1f : 0.25f); });
            }
            sendDetails = Check(column, extra.Length > 0 ? DetailsNoteText : DetailsText);

            status = Label(panel, string.Empty, TextSize);
            RectTransform line = status.rectTransform;
            line.anchorMin = Vector2.zero;
            line.anchorMax = new Vector2(1f, 0f);
            line.offsetMin = new Vector2(16f, 76f);
            line.offsetMax = new Vector2(-16f, 132f);
            status.resizeTextForBestFit = true;
            status.resizeTextMinSize = 10;
            status.resizeTextMaxSize = TextSize;
            cancel = PushButton(CancelText, 0f, Close);
            send = PushButton(SendText, 0.5f, Send);

            Link();
            fitted = Vector2.zero;
            followed = null;
            Fit();
            Select(message);
        }

        private void BuildMessage(RectTransform parent)
        {
            RectTransform box = Child(parent, "Message");
            box.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
            Image back = box.gameObject.AddComponent<Image>();
            back.color = Color.white;
            Text hint = Label(box, HintText, TextSize);
            Stretch(hint.rectTransform, 8f, 8f, 8f, 8f);
            hint.color = new Color(TextColor.r, TextColor.g, TextColor.b, 0.6f);
            Text text = Label(box, string.Empty, TextSize);
            Stretch(text.rectTransform, 8f, 8f, 8f, 8f);
            text.supportRichText = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            message = box.gameObject.AddComponent<InputField>();
            message.targetGraphic = back;
            message.colors = Colors(FieldColor);
            message.textComponent = text;
            message.placeholder = hint;
            message.lineType = InputField.LineType.MultiLineNewline;
            message.characterLimit = 4000;
            message.customCaretColor = true;
            message.caretColor = TextColor;
            message.onValidateInput = delegate (string all, int at, char added)
            {
                if (added != '\t')
                {
                    return added;
                }
                leaveField = true; // Tab goes to the next control
                return '\0';
            };
            // Escape puts the old text back. What the player wrote must stay.
            message.onValueChanged.AddListener(delegate (string now)
            {
                if (!message.wasCanceled)
                {
                    typed = now;
                }
            });
            message.onEndEdit.AddListener(delegate
            {
                fieldLeft = Time.frameCount;
                if (message.wasCanceled && message.text != typed)
                {
                    message.text = typed;
                }
            });
            Relay(box.gameObject);
        }

        private Toggle Check(RectTransform parent, string text)
        {
            RectTransform row = Child(parent, "Choice");
            row.gameObject.AddComponent<LayoutElement>().minHeight = 44f;
            HorizontalLayoutGroup parts = row.gameObject.AddComponent<HorizontalLayoutGroup>(); // as high as the text needs
            parts.spacing = 12f;
            parts.padding = new RectOffset(0, 0, 4, 4);
            parts.childAlignment = TextAnchor.MiddleLeft;
            parts.childControlWidth = parts.childControlHeight = true;
            parts.childForceExpandWidth = parts.childForceExpandHeight = false;
            row.gameObject.AddComponent<Image>().color = Color.clear; // the whole row can be pressed
            RectTransform box = Child(row, "Box");
            LayoutElement square = box.gameObject.AddComponent<LayoutElement>();
            square.minWidth = square.preferredWidth = square.minHeight = square.preferredHeight = 28f;
            Image back = box.gameObject.AddComponent<Image>();
            back.color = Color.white;
            RectTransform mark = Child(box, "Mark");
            Stretch(mark, 6f, 6f, 6f, 6f);
            Image tick = mark.gameObject.AddComponent<Image>();
            tick.color = TextColor;
            Text label = Label(row, text, TextSize);
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            label.alignment = TextAnchor.MiddleLeft;
            Toggle toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = back;
            toggle.colors = Colors(FieldColor);
            toggle.graphic = tick;
            toggle.isOn = false;
            Relay(row.gameObject);
            return toggle;
        }

        private Button PushButton(string text, float left, UnityEngine.Events.UnityAction action)
        {
            RectTransform box = Child(panel, text);
            box.anchorMin = new Vector2(left, 0f);
            box.anchorMax = new Vector2(left + 0.5f, 0f);
            box.offsetMin = new Vector2(left > 0f ? 6f : 16f, 16f);
            box.offsetMax = new Vector2(left > 0f ? -16f : -6f, 64f);
            Image back = box.gameObject.AddComponent<Image>();
            back.color = Color.white;
            Text label = Label(box, text, TextSize);
            Stretch(label.rectTransform, 4f, 4f, 4f, 4f);
            label.alignment = TextAnchor.MiddleCenter;
            Button button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = back;
            button.colors = Colors(FieldColor);
            button.onClick.AddListener(action);
            Relay(box.gameObject);
            return button;
        }

        private Text Label(RectTransform parent, string text, int size)
        {
            Text label = Child(parent, "Text").gameObject.AddComponent<Text>();
            label.font = TextFont;
            label.fontSize = size;
            label.color = TextColor;
            label.text = Tr(text);
            label.raycastTarget = false;
            return label;
        }

        private ColorBlock Colors(Color normal)
        {
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = normal;
            colors.highlightedColor = colors.selectedColor = SelectedColor;
            colors.pressedColor = SelectedColor * 0.8f;
            colors.disabledColor = normal * 0.6f;
            colors.fadeDuration = 0f; // the game time may stand still
            return colors;
        }

        // Up and down for the keyboard and the gamepad, without leaving the form.
        private void Link()
        {
            Selectable first = sendPicture != null ? (Selectable)sendPicture : sendDetails;
            Go(message, null, first, null, null);
            if (sendPicture != null)
            {
                Go(sendPicture, message, sendDetails, null, null);
            }
            Go(sendDetails, sendPicture != null ? (Selectable)sendPicture : message, send, null, null);
            Go(cancel, sendDetails, null, null, send);
            Go(send, sendDetails, null, cancel, null);
        }

        private static void Go(Selectable from, Selectable up, Selectable down, Selectable left, Selectable right)
        {
            Navigation way = new Navigation();
            way.mode = Navigation.Mode.Explicit;
            way.selectOnUp = up;
            way.selectOnDown = down;
            way.selectOnLeft = left;
            way.selectOnRight = right;
            from.navigation = way;
        }

        private static RectTransform Child(Transform parent, string name)
        {
            GameObject made = new GameObject(name, typeof(RectTransform));
            RectTransform rect = (RectTransform)made.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private void Relay(GameObject target)
        {
            BlaziumBugFormCancel relay = target.AddComponent<BlaziumBugFormCancel>();
            relay.Form = this;
        }

        // Escape or the gamepad's back button. In the text field the first press only ends the writing.
        internal void Cancelled()
        {
            if (Time.frameCount != fieldLeft)
            {
                Close();
            }
        }

        // The size of the panel follows the window. A phone gets larger units, so that a finger fits.
        private void Fit()
        {
            float unit = Application.isMobilePlatform && Screen.dpi > 0f ? Mathf.Max(1f, Screen.dpi / 160f) : Mathf.Max(1f, Mathf.Min(Screen.width, Screen.height) / 900f);
            unit = Mathf.Max(0.5f, Mathf.Min(unit, Screen.width / 320f));
            Vector2 now = new Vector2(Screen.width, Screen.height);
            if (now == fitted)
            {
                return;
            }
            fitted = now;
            root.GetComponent<CanvasScaler>().scaleFactor = unit;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(Mathf.Min(560f, now.x / unit - 24f), Mathf.Min(picture != null ? 600f : 430f, now.y / unit - 24f));
        }

        // On a small screen the fields scroll to the control that the keyboard or gamepad is on.
        private void FollowSelection()
        {
            GameObject now = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (now == followed)
            {
                return;
            }
            followed = now;
            if (now == null || !now.transform.IsChildOf(column))
            {
                return;
            }
            Canvas.ForceUpdateCanvases();
            RectTransform control = (RectTransform)now.transform;
            float top = -column.InverseTransformPoint(control.TransformPoint(new Vector3(0f, control.rect.yMax))).y;
            float bottom = -column.InverseTransformPoint(control.TransformPoint(new Vector3(0f, control.rect.yMin))).y;
            float at = column.anchoredPosition.y;
            at = Mathf.Min(top, Mathf.Max(at, bottom - fields.rect.height));
            column.anchoredPosition = new Vector2(0f, Mathf.Max(0f, at));
        }

        private void UseEvents()
        {
            EventSystem events = EventSystem.current;
            if (events != null)
            {
                before = events.currentSelectedGameObject;
                return;
            }
            madeEvents = new GameObject("Blazium Bug Report Events");
            DontDestroyOnLoad(madeEvents);
            madeEvents.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM && BLAZIUM_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            madeEvents.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
#else
            madeEvents.AddComponent<StandaloneInputModule>();
#endif
        }

        private static void Select(Selectable control)
        {
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(control.gameObject);
            }
        }

        private string Tr(string text)
        {
            return Translate != null && text.Length > 0 ? Translate(text) ?? text : text;
        }

        // ---- sending -----------------------------------------------------------------------------------

        private void Send()
        {
            if (busy)
            {
                return;
            }
            if (message.text.Trim().Length == 0)
            {
                status.text = Tr(HintText);
                Select(message);
                return;
            }
            busy = true;
            send.interactable = false;
            status.text = Tr(SendingText);
            BlaziumBugReport report = new BlaziumBugReport();
            report.Message = message.text;
            report.ClientVersion = Application.version;
#if UNITY_WEBGL && !UNITY_EDITOR
            report.Os = "web";
            report.Arch = "wasm32";
#else
            report.Os = BlaziumUnityDevice.Fields()["os"];
            report.Arch = BlaziumUnityDevice.Fields()["arch"];
#endif
            report.Log = sendDetails.isOn ? Details() : string.Empty;
            report.Screenshot = sendPicture != null && sendPicture.isOn ? pictureBytes : null;
            // It goes on when the form is closed or the scene changes.
            BlaziumApi.Pump(SendAndShow(report, generation));
        }

        private IEnumerator SendAndShow(BlaziumBugReport report, int mine)
        {
            yield return null; // shows "Sending..." before a call that can take a moment
            BlaziumBugResult result = new BlaziumBugResult();
            yield return BlaziumBugReports.Send(report, result);
            if (this == null)
            {
                yield break;
            }
            if (mine == generation && root != null)
            {
                Show(result);
            }
            if (Answered != null)
            {
                Answered(result);
            }
        }

        private void Show(BlaziumBugResult result)
        {
            busy = false;
            if (result.State == BlaziumBugState.Failed)
            {
                send.interactable = true;
                status.text = result.Error;
                Select(send);
                return;
            }
            string text = Tr(result.State == BlaziumBugState.Sent ? SentText : SavedText);
            status.text = result.ScreenshotMissing.Length > 0 ? text + "\n" + Tr(NoPictureText) : text;
            fields.gameObject.SetActive(false);
            Stretch(status.rectTransform, 16f, 16f, 16f, 76f);
            send.gameObject.SetActive(false);
            cancel.GetComponentInChildren<Text>().text = Tr(CloseText);
            Go(cancel, null, null, null, null);
            Select(cancel);
        }

        private string Details()
        {
            StringBuilder text = new StringBuilder();
            text.Append("scene: ").Append(SceneManager.GetActiveScene().name);
            text.Append("\ntime: ").Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("Z");
            text.Append("\nengine: Unity ").Append(Application.unityVersion);
            text.Append("\nsystem: ").Append(SystemInfo.operatingSystem);
            text.Append("\nwindow: ").Append(Screen.width).Append(" x ").Append(Screen.height);
            text.Append("\nlanguage: ").Append(Application.systemLanguage);
            if (extra.Length > 0)
            {
                text.Append("\n\n").Append(extra);
            }
            string log = LogEnd(Application.consoleLogPath);
            if (log.Length > 0)
            {
                text.Append("\n\n").Append(log);
            }
            return text.ToString();
        }

        // The end of the player's own log file, without the name of the home folder. Phones have no such file.
        private static string LogEnd(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }
            try
            {
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0L, file.Length - LogTail);
                    file.Seek(start, SeekOrigin.Begin);
                    byte[] bytes = new byte[LogTail];
                    int count = 0;
                    int read;
                    while (count < bytes.Length && (read = file.Read(bytes, count, bytes.Length - count)) > 0)
                    {
                        count += read;
                    }
                    int from = start > 0 ? Array.IndexOf(bytes, (byte)'\n', 0, count) + 1 : 0;
                    string text = Encoding.UTF8.GetString(bytes, from, count - from);
                    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    return home.Length > 3 ? text.Replace(home, "~").Replace(home.Replace('\\', '/'), "~") : text;
                }
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }

    // Unity tells only the selected control about Escape and the gamepad's back button.
    internal sealed class BlaziumBugFormCancel : MonoBehaviour, ICancelHandler
    {
        internal BlaziumBugForm Form;

        public void OnCancel(BaseEventData data)
        {
            Form.Cancelled();
        }
    }
}
#endif
