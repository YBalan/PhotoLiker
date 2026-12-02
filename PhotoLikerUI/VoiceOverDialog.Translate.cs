using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace PhotoLikerUI
{
    /// <summary>The picture on the Translate buttons of the Computer voice window.</summary>
    internal sealed partial class VoiceOverDialog
    {
        /// <summary>
        /// The picture of a translation, 16 by 16 like the sparkle of the AI buttons: a speech bubble with a letter of the Latin alphabet over a speech bubble with a character of another one, in two colours
        /// (lighter on the dark theme).
        /// </summary>
        internal static Bitmap TranslatePicture(bool dark)
        {
            var bitmap = new Bitmap(16, 16);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var first = dark ? Color.FromArgb(120, 175, 255) : Color.FromArgb(40, 100, 215);
            var second = dark ? Color.FromArgb(110, 215, 160) : Color.FromArgb(25, 145, 85);
            var ink = dark ? Color.FromArgb(25, 28, 36) : Color.White;

            Bubble(graphics, first, new RectangleF(0.5f, 0.5f, 9.5f, 8.5f));
            Bubble(graphics, second, new RectangleF(6f, 7f, 9.5f, 8.5f));

            using var brush = new SolidBrush(ink);
            using var latin = new Font("Segoe UI", 6.2f, FontStyle.Bold, GraphicsUnit.Point);
            using var other = new Font("Microsoft YaHei UI", 6f, FontStyle.Bold, GraphicsUnit.Point);
            using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            graphics.DrawString("A", latin, brush, new RectangleF(0.5f, 0.2f, 9.5f, 8.5f), centre);
            graphics.DrawString("\u6587", other, brush, new RectangleF(6f, 6.7f, 9.5f, 8.5f), centre);
            return bitmap;
        }

        // A rounded box (the bubble of a speech)
        private static void Bubble(Graphics graphics, Color colour, RectangleF box)
        {
            const float radius = 2.2f;
            using var path = new GraphicsPath();
            path.AddArc(box.Left, box.Top, radius * 2, radius * 2, 180, 90);
            path.AddArc(box.Right - radius * 2, box.Top, radius * 2, radius * 2, 270, 90);
            path.AddArc(box.Right - radius * 2, box.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
            path.AddArc(box.Left, box.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
            path.CloseFigure();
            using var brush = new SolidBrush(colour);
            graphics.FillPath(brush, path);
        }
    }
}
