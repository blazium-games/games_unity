#if UNITY_2021_3_OR_NEWER
using UnityEngine;
using UnityEngine.UI;

namespace Blazium.Games
{
    // Put this on the active menu controller, not the initially hidden Panel.
    // Connect its fields in the Inspector and call Open() from the menu.
    // Wire any back or close shortcut to Decline().
    [DisallowMultipleComponent]
    public sealed class BlaziumCrashForm : MonoBehaviour
    {
        public GameObject Panel;
        public Text Heading, Message, DumpLabel, MuteLabel, SendLabel, DeclineLabel;
        public Toggle IncludeDump, Mute;
        public Button SendButton, DeclineButton;
        private BlaziumCrashQuestion question;
        private bool ready;

        private bool Independent()
        {
            Text[] labels = { Heading, Message, DumpLabel, MuteLabel, SendLabel, DeclineLabel };
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] == null) return false;
                for (int j = 0; j < i; j++) if (labels[i] == labels[j]) return false;
            }
            return IncludeDump != null && Mute != null && IncludeDump != Mute &&
                IncludeDump.gameObject != Mute.gameObject &&
                IncludeDump.group == null && Mute.group == null && SendButton != null &&
                DeclineButton != null && SendButton != DeclineButton && SendButton.gameObject != DeclineButton.gameObject;
        }

        private void Awake()
        {
            if (Panel == null || Panel == gameObject || !Independent()) return;
            Panel.SetActive(false);
            SendButton.onClick.AddListener(Send);
            DeclineButton.onClick.AddListener(Decline);
            ready = true;
        }

        public bool Open()
        {
            if (!ready || !isActiveAndEnabled || question != null || !Independent()) return false;
            IncludeDump.SetIsOnWithoutNotify(false);
            Mute.SetIsOnWithoutNotify(false);
            if (IncludeDump.isOn || Mute.isOn) return false;
            question = BlaziumCrashes.Review();
            if (question == null) return false;
            Heading.text = BlaziumCrashQuestion.Title;
            Message.text = question.Message;
            DumpLabel.text = BlaziumCrashQuestion.Attachment;
            MuteLabel.text = BlaziumCrashQuestion.Silence;
            SendLabel.text = BlaziumCrashQuestion.SendLabel;
            DeclineLabel.text = BlaziumCrashQuestion.DeclineLabel;
            Mute.gameObject.SetActive(question.Reminder);
            Panel.SetActive(true);
            if (!Independent() || IncludeDump.isOn || Mute.isOn)
            {
                DeclineWithoutSelection();
                return false;
            }
            return true;
        }

        private BlaziumCrashQuestion Close()
        {
            var selected = question;
            question = null;
            selected.DoNotAskAgain = selected.Reminder && Mute.isOn;
            selected.IncludeDump = IncludeDump.isOn;
            Panel.SetActive(false);
            return selected;
        }

        private void Send()
        {
            if (!Independent()) { DeclineWithoutSelection(); return; }
            if (question != null) StartCoroutine(Close().Send());
        }

        public void Decline()
        {
            if (!Independent()) { DeclineWithoutSelection(); return; }
            if (question != null) Close().Decline();
        }

        private void DeclineWithoutSelection()
        {
            if (question != null)
            {
                question.Decline();
                question = null;
                if (Panel != null) Panel.SetActive(false);
            }
        }

        private void OnDisable()
        {
            if (question != null && Panel != null) Decline();
            else DeclineWithoutSelection();
        }
    }
}
#endif
