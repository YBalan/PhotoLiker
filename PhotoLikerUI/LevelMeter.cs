namespace PhotoLikerUI
{
    /// <summary>
    /// A bar that shows how loud the voice is that a microphone hears, so that a microphone that is off (a bar that never moves) is seen before a whole talk was recorded into silence. The level is a number from 0 to 1
    /// (the loudest sample), drawn on a scale of decibels (a quiet voice is about -40 dB, which a straight scale would show as nothing); a louder level comes up at once, a quieter one comes down slowly.
    /// </summary>
    internal sealed class LevelMeter : Control
    {
        /// <summary>The quietest level that is drawn (dB): below it the bar is empty.</summary>
        internal const double FloorDb = -60;

        private double _shown;

        public LevelMeter()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Size = new Size(120, 12);
        }

        /// <summary>How much of the bar is full now, from 0 to 1 (what is drawn).</summary>
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public double Fill => _shown;

        /// <summary>Gives the loudest sample since the last time (0 to 1; 0 for silence).</summary>
        public void Push(double level)
        {
            var wanted = FillOf(level);
            _shown = wanted >= _shown ? wanted : Math.Max(wanted, _shown - 0.08);
            Invalidate();
        }

        /// <summary>The bar empties.</summary>
        public void Clear()
        {
            _shown = 0;
            Invalidate();
        }

        /// <summary>How full the bar is for a level (0 to 1): the level in decibels, from <see cref="FloorDb"/> (empty) to 0 (full).</summary>
        internal static double FillOf(double level) => level <= 0 ? 0 : Math.Clamp((20 * Math.Log10(level) - FloorDb) / -FloorDb, 0, 1);

        protected override void OnPaint(PaintEventArgs e)
        {
            var track = ClientRectangle;
            track.Width -= 1;
            track.Height -= 1;
            using (var back = new SolidBrush(Color.FromArgb(40, ForeColor)))
                e.Graphics.FillRectangle(back, track);

            var width = (int)Math.Round(track.Width * _shown);
            if (width > 0)
            {
                // Green while it is a good loudness, amber when it is high, red when the voice is about to be cut off
                var colour = _shown > 0.95 ? Color.FromArgb(220, 70, 60) : _shown > 0.82 ? Color.FromArgb(230, 170, 40) : Color.FromArgb(60, 180, 90);
                using var brush = new SolidBrush(colour);
                e.Graphics.FillRectangle(brush, track.X, track.Y, width, track.Height);
            }

            using var pen = new Pen(Color.FromArgb(110, ForeColor));
            e.Graphics.DrawRectangle(pen, track);
        }
    }
}
