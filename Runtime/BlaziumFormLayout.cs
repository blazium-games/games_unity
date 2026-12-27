using System;

namespace Blazium.Games
{
    // The sizes of BlaziumBugForm, without Unity so that they can be tested. Everything but the window is in units:
    // one pixel on a small desktop window, a 160th of an inch on a phone.
    internal sealed class BlaziumFormLayout
    {
        private const float MinWidth = 320f;
        private const float MinHeight = 180f;
        private const float RoomyFields = 160f; // below this the status and the buttons share one row

        internal const float PictureHeight = 128f;
        internal float Unit = 1f; // pixels
        internal float PanelWidth;
        internal float PanelHeight;
        internal bool Low;
        internal float Side; // around the fields and the buttons
        internal float ButtonHeight;
        internal float Bottom; // below the fields
        internal float MessageHeight;

        private float width = -1f;
        private float height = -1f;
        private object followed;

        internal float FieldsHeight { get { return PanelHeight - Side - Bottom; } }

        // True when the window has another size than before. dpi is 0 when nobody knows it.
        internal bool Fit(float windowWidth, float windowHeight, float dpi, bool phone, bool picture)
        {
            if (windowWidth == width && windowHeight == height)
            {
                return false;
            }
            width = windowWidth;
            height = windowHeight;
            followed = null; // the control with the focus can be out of view now
            // A phone gets larger units, so that a finger fits.
            Unit = Math.Max(1f, phone && dpi > 0f ? dpi / 160f : Math.Min(width, height) / 900f);
            Unit = Math.Max(0.5f, Math.Min(Unit, Math.Min(width / MinWidth, height / MinHeight)));
            float full = picture ? 600f : 430f;
            PanelWidth = Math.Min(560f, width / Unit - 24f);
            // Narrow panels wrap the technical details over several more lines.
            // Use spare height before asking the player to scroll.
            if (PanelWidth < 560f)
            {
                full += 64f;
            }
            PanelHeight = Math.Min(full, height / Unit - 24f);
            Side = 16f;
            ButtonHeight = 48f;
            Bottom = 140f;
            Low = FieldsHeight < RoomyFields;
            if (Low)
            {
                PanelHeight = Math.Min(full, height / Unit - 12f);
                Side = 8f;
                ButtonHeight = 44f;
                Bottom = 60f;
            }
            MessageHeight = Math.Min(120f, FieldsHeight);
            return true;
        }

        // True when the fields have to scroll to this control: the focus moved, or the window changed under it.
        internal bool Follow(object control)
        {
            if (ReferenceEquals(control, followed))
            {
                return false;
            }
            followed = control;
            return control != null;
        }

        // How far the fields are scrolled so that a control from top to bottom is in view. A control that is
        // higher than the view shows its top.
        internal float Scroll(float now, float top, float bottom)
        {
            return Math.Max(0f, Math.Min(top, Math.Max(now, bottom - FieldsHeight)));
        }
    }
}
