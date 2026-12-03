using System.ComponentModel;

namespace PhotoLikerUI
{
    /// <summary>
    /// A text box of several lines with a hint (the grey words shown while it is empty) that is wrapped at the words, as many lines as the box has room for. The <see cref="TextBox.PlaceholderText"/> of a text box is one line,
    /// cut with "..." where the box ends, which is no use for a hint of a sentence or two: this box leaves that one empty and draws its own.
    /// </summary>
    internal sealed class WrappedPlaceholderTextBox : TextBox
    {
        private const int WmPaint = 0x000F;
        private string _hint = string.Empty;

        /// <summary>The words shown, wrapped, while the box has no text (also while it has the focus: they go when the first letter is typed).</summary>
        [Localizable(true)]
        [DefaultValue("")]
        public string Hint
        {
            get => _hint;
            set
            {
                _hint = value ?? string.Empty;
                Invalidate();
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmPaint && TextLength == 0 && _hint.Length > 0 && Multiline && IsHandleCreated)
                DrawHint();
        }

        // Over what the box has painted: the same place the typed words would begin at, in a colour between the words and the background (grey for black on white, light grey for white on dark)
        private void DrawHint()
        {
            var area = ClientRectangle;
            area.X += 3;
            area.Width -= 5;
            if (area.Width <= 0 || area.Height <= 0)
                return;

            var colour = Color.FromArgb(
                (ForeColor.R * 5 + BackColor.R * 6) / 11,
                (ForeColor.G * 5 + BackColor.G * 6) / 11,
                (ForeColor.B * 5 + BackColor.B * 6) / 11);
            using var graphics = CreateGraphics();
            TextRenderer.DrawText(graphics, _hint, Font, area, colour, BackColor,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        }
    }
}
