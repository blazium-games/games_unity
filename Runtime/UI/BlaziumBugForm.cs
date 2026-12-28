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
        public string DetailsText = "Send technical details (scene, time, engine, operating system and its version, window size, language, last log lines)";
        [Tooltip("Shown instead of the text above when Open gets a text of the game.")]
        public string DetailsNoteText = "Send technical details (scene, time, engine, operating system and its version, window size, language, last log lines, and a note from the game)";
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
        private static long logStart = -1;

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
        private RectTransform scrollTrack;
        private bool showingEmptyHint;
        private LayoutElement messageRow;
        private InputField message;
        private string typed = string.Empty;
        private int fieldLeft = -1;
        private bool leaveField;
        private Toggle sendPicture;
        private Toggle sendDetails;
        private Text status;
        private Button send;
        private Button cancel;
        private BlaziumFormLayout layout;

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
            scroll.scrollSensitivity = 24f;

            Label(column, TitleText, TextSize + 6);
            BuildMessage(column);
            sendPicture = null;
            if (picture != null)
            {
                RectTransform holder = Child(column, "Picture");
                holder.gameObject.AddComponent<LayoutElement>().preferredHeight = BlaziumFormLayout.PictureHeight;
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

            showingEmptyHint = false;
            status = Label(panel, string.Empty, TextSize);
            status.resizeTextForBestFit = true;
            status.resizeTextMinSize = 10;
            status.resizeTextMaxSize = TextSize;
            cancel = PushButton(CancelText, Close);
            send = PushButton(SendText, Send);

            BuildScrollBar(scroll);
            Link();
            layout = new BlaziumFormLayout();
            Fit();
            Select(message);
        }

        // Keep the indicator in the panel margin so it never covers a label.
        // ScrollRect shows it only when there is content outside the viewport.
        private void BuildScrollBar(ScrollRect scroll)
        {
            scrollTrack = Child(panel, "Scroll");
            scrollTrack.gameObject.AddComponent<Image>().color = FieldColor;
            RectTransform thumb = Child(scrollTrack, "Handle");
            Stretch(thumb, 0f, 0f, 0f, 0f);
            Image handle = thumb.gameObject.AddComponent<Image>();
            handle.color = new Color(TextColor.r, TextColor.g, TextColor.b, 0.72f);
            Scrollbar bar = scrollTrack.gameObject.AddComponent<Scrollbar>();
            bar.targetGraphic = handle;
            bar.handleRect = thumb;
            bar.direction = Scrollbar.Direction.BottomToTop;
            // A pointer press selects the track. Keep Back and keyboard navigation inside the form.
            Relay(scrollTrack.gameObject);
            Go(bar, sendDetails, send, sendDetails, send);
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private void BuildMessage(RectTransform parent)
        {
            RectTransform box = Child(parent, "Message");
            messageRow = box.gameObject.AddComponent<LayoutElement>();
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
                    if (showingEmptyHint && !string.IsNullOrWhiteSpace(now))
                    {
                        status.text = string.Empty;
                        showingEmptyHint = false;
                    }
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

        private Button PushButton(string text, UnityEngine.Events.UnityAction action)
        {
            RectTransform box = Child(panel, text);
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

        // The size of the panel follows the window. See BlaziumFormLayout.
        private void Fit()
        {
            if (!layout.Fit(Screen.width, Screen.height, Screen.dpi, Application.isMobilePlatform, picture != null))
            {
                return;
            }
            root.GetComponent<CanvasScaler>().scaleFactor = layout.Unit;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(layout.PanelWidth, layout.PanelHeight);
            Place();
        }

        // The status and the buttons stay in view. In a low window they share one row, so that the fields have room.
        private void Place()
        {
            float side = layout.Side;
            float top = side + layout.ButtonHeight;
            Stretch(fields, side, side, side, layout.Bottom);
            scrollTrack.anchorMin = new Vector2(1f, 0f);
            scrollTrack.anchorMax = Vector2.one;
            scrollTrack.offsetMin = new Vector2(-side * 0.75f, layout.Bottom);
            scrollTrack.offsetMax = new Vector2(-side * 0.25f, -side);
            messageRow.preferredHeight = layout.MessageHeight;
            float left = layout.Low ? 0.44f : 0f;
            float middle = layout.Low ? 0.72f : 0.5f;
            Box(cancel, left, middle, layout.Low ? 6f : side, 6f);
            Box(send, middle, 1f, 6f, side);
            RectTransform line = status.rectTransform;
            if (!fields.gameObject.activeSelf)
            {
                Stretch(line, side, side, side, top + (layout.Low ? 8f : 12f)); // the last answer has the panel for itself
                return;
            }
            line.anchorMin = Vector2.zero;
            line.anchorMax = new Vector2(layout.Low ? left : 1f, 0f);
            line.offsetMin = new Vector2(side, layout.Low ? side : top + 12f);
            line.offsetMax = new Vector2(layout.Low ? 0f : -side, layout.Low ? top : top + 68f);
        }

        private void Box(Button button, float left, float right, float before, float after)
        {
            RectTransform box = (RectTransform)button.transform;
            box.anchorMin = new Vector2(left, 0f);
            box.anchorMax = new Vector2(right, 0f);
            box.offsetMin = new Vector2(before, layout.Side);
            box.offsetMax = new Vector2(-after, layout.Side + layout.ButtonHeight);
        }

        // On a small screen the fields scroll to the control that the keyboard or gamepad is on.
        private void FollowSelection()
        {
            GameObject now = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (!layout.Follow(now) || now == null || !now.transform.IsChildOf(column))
            {
                return;
            }
            Canvas.ForceUpdateCanvases();
            RectTransform control = (RectTransform)now.transform;
            float top = -column.InverseTransformPoint(control.TransformPoint(new Vector3(0f, control.rect.yMax))).y;
            float bottom = -column.InverseTransformPoint(control.TransformPoint(new Vector3(0f, control.rect.yMin))).y;
            column.anchoredPosition = new Vector2(0f, layout.Scroll(column.anchoredPosition.y, top, bottom));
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
            showingEmptyHint = string.IsNullOrWhiteSpace(message.text);
            if (showingEmptyHint)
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
            scrollTrack.gameObject.SetActive(false);
            Place();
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
            string log = BlaziumLogText.End(Application.consoleLogPath, logStart, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.MachineName, Environment.UserName, Environment.UserDomainName, SystemInfo.graphicsDeviceName, SystemInfo.processorType);
            if (log.Length > 0)
            {
                text.Append("\n\n").Append(log);
            }
            return text.ToString();
        }

        // Marks in the log where the game starts. See BlaziumLogText.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void MarkGameStart()
        {
            logStart = -1;
            string path = Application.consoleLogPath;
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    logStart = new FileInfo(path).Length;
                    Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", BlaziumLogText.GameStart);
                }
            }
            catch (Exception)
            {
                logStart = -1; // then no log is sent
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
