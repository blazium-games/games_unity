using Blazium.Games;

namespace Blazium.Games.Tests
{
    // The sizes of the bug report form on real screens, and what happens to the control with the focus.
    internal static class FormLayoutTests
    {
        internal static void Run()
        {
            // width, height, dpi, phone
            Screen(1280, 540, 480, true, true);
            Screen(1280, 720, 320, true, false);
            Screen(960, 540, 240, true, false);
            Screen(800, 480, 240, true, true);
            Screen(1136, 640, 326, true, true);
            Screen(1920, 1080, 480, true, false);
            Screen(1080, 1920, 480, true, false);
            Screen(2532, 1170, 460, true, false);
            Screen(1280, 540, 0, true, false);
            Screen(1920, 1080, 96, false, false);
            Screen(800, 300, 96, false, true);
            Screen(320, 180, 96, false, true);
            Screen(390, 800, 96, false, false);
            NarrowWindow();
            Focus();
        }

        private static void Screen(float width, float height, float dpi, bool phone, bool low)
        {
            foreach (bool picture in new[] { true, false })
            {
                string on = "form " + width + "x" + height + " at " + dpi + " dpi" + (picture ? " with a picture: " : ": ");
                BlaziumFormLayout form = new BlaziumFormLayout();
                Program.Check(form.Fit(width, height, dpi, phone, picture), on + "fits at the start");
                Program.Check(form.Low == low, on + "low is " + form.Low);
                Program.Check(form.FieldsHeight >= 100f, on + "the fields have " + form.FieldsHeight);
                Program.Check(form.MessageHeight >= 100f && form.MessageHeight <= form.FieldsHeight, on + "the text field has " + form.MessageHeight + " of " + form.FieldsHeight);
                Program.Check(form.PanelWidth >= 290f && form.PanelWidth * form.Unit <= width && form.PanelHeight * form.Unit <= height, on + "the panel stays in the window");
                Program.Check(form.ButtonHeight >= 44f && form.Side + form.ButtonHeight <= form.Bottom, on + "the buttons are below the fields");
                Program.Check(!phone || dpi == 0f || form.Unit >= dpi / 160f * 0.8f, on + "a finger fits, unit " + form.Unit);
            }
        }

        private static void NarrowWindow()
        {
            BlaziumFormLayout form = new BlaziumFormLayout();
            form.Fit(390, 800, 96, false, true);
            // Title, message, preview, two checkboxes, and four 12-unit gaps.
            // At this width the default text with a game note uses four lines.
            float rows = 28f + form.MessageHeight + BlaziumFormLayout.PictureHeight + 44f + (4f * 21f + 8f) + 48f;
            Program.Check(form.FieldsHeight >= rows, "form: the full note fits at 390 by 800");
            form.Fit(800, 450, 96, false, true);
            Program.Check(form.Scroll(0f, rows - 92f, rows) > 0f, "form: short windows can scroll to the note");
            form.Fit(960, 720, 96, false, true);
            Program.Check(form.PanelHeight == 600f && form.FieldsHeight >= rows - 21f, "form: three desktop lines fit without a scrollbar");
        }

        private static void Focus()
        {
            object field = new object();
            object box = new object();
            BlaziumFormLayout form = new BlaziumFormLayout();
            form.Fit(1080, 1920, 480, true, true);
            Program.Check(form.Follow(field) && !form.Follow(field), "form: it scrolls once to the control with the focus");
            Program.Check(form.Scroll(0f, 330f, 374f) == 0f, "form: a control in view stays where it is");
            Program.Check(!form.Fit(1080, 1920, 480, true, true) && !form.Follow(field), "form: nothing moves in the same window");
            Program.Check(form.Fit(1280, 540, 480, true, true) && form.Follow(field) && !form.Follow(field), "form: after a turn it scrolls to the same control again");
            Program.Check(form.Scroll(0f, 330f, 374f) == 374f - form.FieldsHeight, "form: the control is in view again");
            Program.Check(form.Scroll(300f, 30f, 130f + form.FieldsHeight) == 30f, "form: a control that is too high shows its top");
            Program.Check(form.Follow(box) && !form.Follow(null) && form.Follow(box), "form: the next control, and no control");
        }
    }
}
