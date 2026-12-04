using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>
    /// The strip under the buttons of the script that shows the lines in the time of the video, one block each (lines that lie over each other are above each other, a speaker has a colour), with the place of the player
    /// as a red line. A block is picked by a click, moved by dragging it (the lines that are picked move together), and has its start or end changed by dragging its edge; a click on an empty place asks for the video to
    /// be moved there; the wheel zooms, and a drag on an empty place moves the strip along the time. What it does to the lines is told by its events: the window makes the changes (and keeps the lines, the grid and the
    /// file the same), so the strip itself only reads the lines.
    /// </summary>
    internal sealed class TimelineStrip : Control
    {
        private const int RulerHeight = 16;
        private const int DragPixels = 3;
        private const double OverhangSeconds = 0.02;

        /// <summary>The colour of a voice that fits the time of its line.</summary>
        internal static readonly Color FitsColor = Color.FromArgb(52, 168, 83);

        /// <summary>The colour of a voice that is said a little faster to fit.</summary>
        internal static readonly Color SpedUpColor = Color.FromArgb(205, 150, 20);

        /// <summary>The colour of a voice that is too long for its time, and of the part of it that sticks out.</summary>
        internal static readonly Color RunsOnColor = Color.FromArgb(214, 72, 60);

        // The colours of the speakers, one after the other (the number of the speaker, round)
        private static readonly Color[] Palette =
        [
            Color.FromArgb(66, 133, 244), Color.FromArgb(52, 168, 83), Color.FromArgb(171, 71, 188), Color.FromArgb(0, 150, 170),
            Color.FromArgb(230, 124, 24), Color.FromArgb(122, 135, 200), Color.FromArgb(200, 90, 130), Color.FromArgb(130, 150, 60),
        ];

        private readonly TimelineModel _model = new();
        private IReadOnlyList<TimelineBlock> _blocks = [];
        private IReadOnlySet<int> _selected = new HashSet<int>();
        private IReadOnlyList<VoiceFitInfo>? _voice;
        private long _playheadMs;

        private enum Gesture
        {
            None,
            Block,
            Empty,
        }

        private Gesture _gesture;
        private Point _down;
        private bool _moved;
        private TimelineHit _pressed;
        private List<int> _dragged = [];
        private Dictionary<int, (double Start, double End)> _origin = [];
        private double _panStart;

        public TimelineStrip()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = 66;
            MinimumSize = new Size(100, 48);
        }

        /// <summary>The geometry of the strip (a test reads it, and sets the width it has).</summary>
        internal TimelineModel Model => _model;

        /// <summary>Whether the dark colours are used.</summary>
        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Dark { get; set; }

        /// <summary>The blocks, as they were laid out when the strip was last shown or asked about.</summary>
        internal IReadOnlyList<TimelineBlock> Blocks => _blocks;

        /// <summary>A line was clicked: its place, and whether it is added to (or taken from) the lines that are picked (the Ctrl key) and not the only one.</summary>
        public event Action<int, bool>? LinePicked;

        /// <summary>A block began to be dragged: the places of the lines that move with it.</summary>
        public event Action<IReadOnlyList<int>>? DragStarted;

        /// <summary>Blocks are dragged: where each of the lines that move is now (the places of the lines, with their new start and end).</summary>
        public event Action<IReadOnlyList<(int Index, double Start, double End)>>? LinesDragged;

        /// <summary>The block that was dragged was let go.</summary>
        public event Action? DragFinished;

        /// <summary>An empty place was clicked: the time of it (seconds), where the video is asked to go.</summary>
        public event Action<double>? SeekRequested;

        /// <summary>
        /// The lines (the ones of the script), how long the video is (0 when that is not known), and how the voice of each line goes with its time (null when the voices are not known): the voice of each line is drawn
        /// along the bottom of its block where it really is on the track, and when the voice goes on after the end of the video, the strip does too, and the place after the video is marked.
        /// </summary>
        public void SetLines(IReadOnlyList<ScriptLine> lines, double videoSeconds, IReadOnlyList<VoiceFitInfo>? voice = null)
        {
            _voice = voice is not null && voice.Count == lines.Count && voice.Any(v => v.Fit != LineFit.NoVoice) ? voice : null;
            _model.SetLines(lines, videoSeconds, _voice is null ? 0 : _voice.Where(v => v.Fit != LineFit.NoVoice).Max(v => v.End));
            Invalidate();
        }

        /// <summary>The places of the lines that are picked (they are drawn with a frame).</summary>
        public void SetSelected(IEnumerable<int> places)
        {
            _selected = new HashSet<int>(places);
            Invalidate();
        }

        /// <summary>Where the player is (milliseconds): the red line. The strip moves along when the place is not in it.</summary>
        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public long PlayheadMs
        {
            get => _playheadMs;
            set
            {
                if (value == _playheadMs)
                    return;

                _playheadMs = value;
                if (_gesture == Gesture.None && (value / 1000.0 < _model.ViewStart || value / 1000.0 > _model.ViewStart + _model.ViewSpan))
                    _model.Reveal(value / 1000.0);
                Invalidate();
            }
        }

        private double? Playhead => _playheadMs > 0 ? _playheadMs / 1000.0 : null;

        private int LaneHeight => Math.Max(14, (Height - RulerHeight - 2) / _model.LaneCount(_blocks));

        /// <summary>The colour of a speaker's blocks.</summary>
        internal static Color ColorOf(int speaker) => Palette[((speaker % Palette.Length) + Palette.Length) % Palette.Length];

        /// <summary>The colour of the voice of a line by how it goes with its time (none for a line that has no voice).</summary>
        internal static Color VoiceColorOf(LineFit fit) => fit switch
        {
            LineFit.SpedUp => SpedUpColor,
            LineFit.RunsOn => RunsOnColor,
            LineFit.Fits => FitsColor,
            _ => Color.Empty,
        };

        /// <summary>Where the voice of a line is drawn: the band along the bottom of its row (where the voice is over before the next line, and where it goes on after it) and, past the next line or the end of the video, what sticks out.</summary>
        internal readonly record struct VoiceBar(int Index, LineFit Fit, RectangleF Band, RectangleF? Overhang, RectangleF Lane);

        /// <summary>The voice bars as they are drawn now (a test reads them). Empty when the voices are not known.</summary>
        internal IReadOnlyList<VoiceBar> VoiceBars()
        {
            Relayout();
            return VoiceBarsOf(_blocks);
        }

        private List<VoiceBar> VoiceBarsOf(IReadOnlyList<TimelineBlock> blocks)
        {
            var bars = new List<VoiceBar>();
            if (_voice is null)
                return bars;

            var laneHeight = LaneHeight;
            var band = Math.Clamp(laneHeight / 4, 5, 9);
            foreach (var block in blocks)
            {
                var info = _voice[block.Index];
                if (info.Fit == LineFit.NoVoice)
                    continue;

                var top = RulerHeight + 1 + block.Lane * laneHeight + 1;
                var lane = new RectangleF(0, top, Width, laneHeight - 2);
                var y = top + laneHeight - 2 - band;

                // What is over before the next line begins (or the video is over) is in time; what goes on after it sticks out
                var limit = info.NextStart ?? (_model.VideoSeconds > 0 ? _model.VideoSeconds : double.PositiveInfinity);
                var fitsUntil = Math.Min(info.End, Math.Max(limit, info.Start));
                var left = (float)_model.ToX(info.Start);
                var middle = (float)_model.ToX(fitsUntil);
                var right = (float)_model.ToX(info.End);
                var main = new RectangleF(left, y, Math.Max(2, middle - left), band);
                RectangleF? over = info.End > limit + OverhangSeconds ? new RectangleF(Math.Min(middle, right - 2), y, Math.Max(2, right - middle), band) : null;
                bars.Add(new VoiceBar(block.Index, info.Fit, main, over, lane));
            }

            return bars;
        }

        private void Relayout()
        {
            _model.Width = Math.Max(1, ClientSize.Width);
            _blocks = _model.Layout();
        }

        // ── The mouse ───────────────────────────────────────────────────────

        /// <summary>The lane of the track that a height is on.</summary>
        private int LaneAt(int y) => Math.Clamp((y - RulerHeight - 1) / LaneHeight, 0, _model.LaneCount(_blocks) - 1);

        /// <summary>What is at a place of the strip.</summary>
        internal TimelineHit HitAt(Point place)
        {
            Relayout();
            return place.Y < RulerHeight ? new TimelineHit(-1, TimelinePart.None) : _model.HitTest(place.X, LaneAt(place.Y), _blocks);
        }

        /// <summary>The mouse button was pressed at a place (a test calls this, as the mouse does).</summary>
        internal void PressAt(Point place, bool control = false)
        {
            Relayout();
            _down = place;
            _moved = false;
            _pressed = HitAt(place);
            _origin = [];
            _dragged = [];
            if (_pressed.Index >= 0)
            {
                if (control)
                {
                    LinePicked?.Invoke(_pressed.Index, true);
                    _gesture = Gesture.None;
                    return;
                }

                if (!_selected.Contains(_pressed.Index))
                {
                    _selected = new HashSet<int> { _pressed.Index };
                    LinePicked?.Invoke(_pressed.Index, false);
                }

                _dragged = _pressed.Part == TimelinePart.Body && _selected.Contains(_pressed.Index) ? [.. _selected.Order()] : [_pressed.Index];
                foreach (var index in _dragged)
                    _origin[index] = (_model.Lines[index].Start, _model.Lines[index].End);
                _gesture = Gesture.Block;
            }
            else
            {
                _gesture = Gesture.Empty;
                _panStart = _model.ViewStart;
            }
        }

        /// <summary>The mouse moved to a place (a test calls this).</summary>
        internal void MoveTo(Point place)
        {
            if (_gesture == Gesture.None)
            {
                Cursor = HitAt(place).Part switch { TimelinePart.StartEdge or TimelinePart.EndEdge => Cursors.SizeWE, TimelinePart.Body => Cursors.Hand, _ => Cursors.Default };
                return;
            }

            if (!_moved && Math.Abs(place.X - _down.X) < DragPixels && Math.Abs(place.Y - _down.Y) < DragPixels)
                return;

            if (_gesture == Gesture.Empty)
            {
                _moved = true;
                _model.SetViewStart(_panStart - (place.X - _down.X) / (double)Math.Max(1, _model.Width) * _model.ViewSpan);
                Invalidate();
                return;
            }

            if (!_moved)
            {
                _moved = true;
                DragStarted?.Invoke(_dragged);
            }

            var by = _model.ToTime(place.X) - _model.ToTime(_down.X);
            var start = _origin[_pressed.Index];
            var changes = new List<(int, double, double)>();
            switch (_pressed.Part)
            {
                case TimelinePart.StartEdge:
                    changes.Add((_pressed.Index, _model.StartAt(start.Start + by, start.End, _dragged, Playhead), start.End));
                    break;
                case TimelinePart.EndEdge:
                    changes.Add((_pressed.Index, start.Start, _model.EndAt(start.End + by, start.Start, _dragged, Playhead)));
                    break;
                default:
                    // All that move keep their places to each other: the one that is held snaps, and the others go the same way (none before the start of the video)
                    var snapped = _model.Moved(start.Start, start.End, by, _dragged, Playhead);
                    var shift = Math.Max(snapped.Start - start.Start, -_origin.Values.Min(o => o.Start));
                    foreach (var index in _dragged)
                        changes.Add((index, _origin[index].Start + shift, _origin[index].End + shift));
                    break;
            }

            LinesDragged?.Invoke(changes);
            Invalidate();
        }

        /// <summary>The mouse button was let go at a place (a test calls this).</summary>
        internal void ReleaseAt(Point place)
        {
            var gesture = _gesture;
            _gesture = Gesture.None;
            if (gesture == Gesture.Block && _moved)
                DragFinished?.Invoke();
            else if (gesture == Gesture.Empty && !_moved)
                SeekRequested?.Invoke(Math.Max(0, _model.ToTime(place.X)));
        }

        /// <summary>The wheel was turned at a place: a step in is a smaller window on the time, round that place.</summary>
        internal void WheelAt(Point place, int delta)
        {
            Relayout();
            _model.ZoomAt(_model.ToTime(place.X), delta > 0 ? 0.75 : 1 / 0.75);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                Capture = true;
                PressAt(e.Location, (ModifierKeys & Keys.Control) != 0);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            MoveTo(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                Capture = false;
                ReleaseAt(e.Location);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            WheelAt(e.Location, e.Delta);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (HitAt(e.Location).Index < 0)
            {
                _model.ShowAll();
                Invalidate();
            }
        }

        // ── Drawing ─────────────────────────────────────────────────────────

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Relayout();
            var graphics = e.Graphics;
            var back = Dark ? ThemeManager.DarkBackAlt : ThemeManager.LightBackAlt;
            var fore = Dark ? ThemeManager.DarkFore : ThemeManager.LightFore;
            var border = Dark ? ThemeManager.DarkBorder : ThemeManager.LightBorder;
            graphics.Clear(back);

            var tag = VideoEndTag(graphics);
            DrawScale(graphics, fore, border, tag);
            DrawAfterTheVideo(graphics, tag);
            var laneHeight = LaneHeight;
            foreach (var block in _blocks)
            {
                var left = (float)_model.ToX(block.Start);
                var right = (float)_model.ToX(block.End);
                if (right < 0 || left > Width)
                    continue;

                var rectangle = new RectangleF(Math.Max(-2, left), RulerHeight + 1 + block.Lane * laneHeight + 1, Math.Max(3, Math.Min(Width + 2, right) - Math.Max(-2, left)), laneHeight - 2);
                var line = _model.Lines[block.Index];
                var picked = _selected.Contains(block.Index);
                var color = ColorOf(line.Speaker);
                using (var fill = new SolidBrush(Color.FromArgb(picked ? 255 : 190, color)))
                    graphics.FillRectangle(fill, rectangle);
                using (var frame = new Pen(picked ? (Dark ? Color.White : Color.Black) : ControlPaint.Dark(color), picked ? 2f : 1f))
                    graphics.DrawRectangle(frame, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);

                var words = string.IsNullOrWhiteSpace(line.ToSay) ? string.Empty : line.ToSay.Trim();
                if (words.Length > 0 && rectangle.Width > 16)
                {
                    TextRenderer.DrawText(graphics, words, Font, Rectangle.Round(new RectangleF(rectangle.X + 2, rectangle.Y, rectangle.Width - 3, rectangle.Height)), Color.White,
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.Left);
                }
            }

            DrawVoice(graphics);

            if (_playheadMs > 0)
            {
                var x = (float)_model.ToX(_playheadMs / 1000.0);
                if (x >= 0 && x <= Width)
                {
                    using var pen = new Pen(Color.FromArgb(225, 40, 40), 2f);
                    graphics.DrawLine(pen, x, 0, x, Height);
                    using var head = new SolidBrush(Color.FromArgb(225, 40, 40));
                    graphics.FillPolygon(head, [new PointF(x - 4, 0), new PointF(x + 4, 0), new PointF(x, 6)]);
                }
            }

            using var edge = new Pen(border);
            graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        }

        // Where the tag that says the video ends is (null when the video does not end in the strip, or nothing goes on after it): on the side of the line that has room for it
        private RectangleF? VideoEndTag(Graphics graphics)
        {
            var end = _model.VideoSeconds;
            if (end <= 0 || _model.Duration <= end + OverhangSeconds)
                return null;

            var x = (float)_model.ToX(end);
            if (x < 0 || x >= Width)
                return null;

            var text = VoiceOverStrings.TimelineVideoEnd;
            using var small = SmallFont();
            var size = TextRenderer.MeasureText(graphics, text, small, new Size(int.MaxValue, RulerHeight), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            var left = x + 2 + size.Width + 4 <= Width ? x + 2 : x - 2 - size.Width - 4;
            return new RectangleF(Math.Max(0, left), 0, size.Width + 4, RulerHeight - 1);
        }

        private Font SmallFont() => Font.Size > 8 ? new Font(Font.FontFamily, Font.Size - 1) : (Font)Font.Clone();

        // The time after the end of the video, when the voice (or a line) goes on into it: hatched in red, with a mark where the picture ends
        private void DrawAfterTheVideo(Graphics graphics, RectangleF? tag)
        {
            var end = _model.VideoSeconds;
            if (end <= 0 || _model.Duration <= end + OverhangSeconds)
                return;

            var x = (float)_model.ToX(end);
            if (x >= Width)
                return;

            var left = Math.Max(0, x);
            using (var hatch = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.WideUpwardDiagonal, Color.FromArgb(120, RunsOnColor), Color.FromArgb(28, RunsOnColor)))
                graphics.FillRectangle(hatch, left, RulerHeight + 1, Width - left, Height - RulerHeight - 2);

            if (x < 0)
                return;

            using (var pen = new Pen(RunsOnColor, 2f))
                graphics.DrawLine(pen, x, 0, x, Height);

            if (tag is { } place)
            {
                using var small = SmallFont();
                using (var fill = new SolidBrush(RunsOnColor))
                    graphics.FillRectangle(fill, place);
                TextRenderer.DrawText(graphics, VoiceOverStrings.TimelineVideoEnd, small, new Point((int)place.X + 2, 0), Color.White, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        // How the voice of each line goes with its time: a bar along the bottom of the row where the voice really is, and what sticks out past the next line (or the end of the video) is taller and red
        private void DrawVoice(Graphics graphics)
        {
            foreach (var bar in VoiceBarsOf(_blocks))
            {
                var color = VoiceColorOf(bar.Fit);
                if (bar.Band.Right < 0 || bar.Band.Left > Width)
                    continue;

                using (var fill = new SolidBrush(color))
                    graphics.FillRectangle(fill, bar.Band);
                using (var frame = new Pen(ControlPaint.Dark(color)))
                    graphics.DrawRectangle(frame, bar.Band.X, bar.Band.Y, bar.Band.Width, bar.Band.Height);

                if (bar.Overhang is { } over)
                {
                    // Up from the bar to the top of the row, so that it is seen at once where the voice goes past what it may
                    var tall = new RectangleF(over.X, bar.Lane.Y, over.Width, bar.Lane.Height);
                    using (var wash = new SolidBrush(Color.FromArgb(70, RunsOnColor)))
                        graphics.FillRectangle(wash, tall);
                    using (var fill = new SolidBrush(RunsOnColor))
                        graphics.FillRectangle(fill, over);
                    using var frame = new Pen(ControlPaint.Dark(RunsOnColor), 1.5f);
                    graphics.DrawRectangle(frame, tall.X, tall.Y, tall.Width, tall.Height);
                }
            }
        }

        // The marks of the time and their numbers along the top (a number that would run under the tag that says where the video ends is left out)
        private void DrawScale(Graphics graphics, Color fore, Color border, RectangleF? keepClear)
        {
            using var line = new Pen(border);
            graphics.DrawLine(line, 0, RulerHeight, Width, RulerHeight);
            var step = _model.MarkStep(64);
            var first = Math.Floor(_model.ViewStart / step) * step;
            var small = Font.Size > 8 ? new Font(Font.FontFamily, Font.Size - 1) : Font;
            try
            {
                for (var t = first; t <= _model.ViewStart + _model.ViewSpan + step; t += step)
                {
                    var x = (float)_model.ToX(t);
                    if (x < 0 || x > Width)
                        continue;

                    graphics.DrawLine(line, x, RulerHeight - 4, x, RulerHeight);
                    var text = step >= 1 ? Transcript.Format(t)[..^4] : Transcript.Format(t)[..^1]; // 1:05, or 1:05.20 when the marks are close
                    var size = TextRenderer.MeasureText(graphics, text, small, new Size(int.MaxValue, RulerHeight), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    if (keepClear is { } avoid && new RectangleF(x, 0, size.Width + 4, RulerHeight).IntersectsWith(avoid))
                        continue;

                    TextRenderer.DrawText(graphics, text, small, new Point((int)x + 2, 0), fore, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
            finally
            {
                if (!ReferenceEquals(small, Font))
                    small.Dispose();
            }
        }
    }
}
