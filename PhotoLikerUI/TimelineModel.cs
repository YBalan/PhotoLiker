using PhotoLiker.VoiceOver;

namespace PhotoLikerUI
{
    /// <summary>One line of the script as a block of the timeline: where it is in the order, where it starts and ends, and which row of the strip it is on (lines that lie over each other are on rows above each other).</summary>
    internal readonly record struct TimelineBlock(int Index, double Start, double End, int Lane);

    /// <summary>Which part of a block a place is on: its body, or the edge where it starts or ends.</summary>
    internal enum TimelinePart
    {
        None,
        Body,
        StartEdge,
        EndEdge,
    }

    /// <summary>What is under a place of the timeline.</summary>
    internal readonly record struct TimelineHit(int Index, TimelinePart Part);

    /// <summary>
    /// The geometry of the timeline strip, apart from the drawing: how the time of the video maps to the pixels (and the window on it that is shown: where it starts and how long it is, which is changed by
    /// zooming and panning), on which row each line is drawn, what is under a place, and where a block that is dragged snaps to. The lines are the ones of the script itself (not copies), so what the strip shows is what they are now.
    /// </summary>
    internal sealed class TimelineModel
    {
        /// <summary>The most rows the lines are drawn on (lines that lie over each other are above each other).</summary>
        public const int MaximumLanes = 4;

        /// <summary>The least the window on the time is, in seconds (zoomed in as far as it goes).</summary>
        public const double MinimumSpan = 0.5;

        /// <summary>How close to the edge of a block a place is for it to be the edge, in pixels (a narrow block gives its edges a third each at most).</summary>
        public const int EdgePixels = 6;

        /// <summary>How near (in pixels) a dragged time must come to another time for it to snap there.</summary>
        public const int SnapPixels = 7;

        private IReadOnlyList<ScriptLine> _lines = [];
        private double _duration = 10;
        private double _end = 10;
        private double _videoSeconds;
        private double _viewStart;
        private double _viewSpan = 10;

        /// <summary>The width of the strip, in pixels.</summary>
        public int Width { get; set; } = 400;

        /// <summary>How long the whole of the time is, in seconds (the length of the video, or where the last line ends or the voice is over when that is later).</summary>
        public double Duration => _duration;

        /// <summary>How long the video is, in seconds (0 when that is not known): where the picture ends, whatever the lines and the voice do after it.</summary>
        public double VideoSeconds => _videoSeconds;

        /// <summary>The time at the left edge of the strip.</summary>
        public double ViewStart => _viewStart;

        /// <summary>How much of the time the strip shows.</summary>
        public double ViewSpan => _viewSpan;

        /// <summary>The lines the strip shows.</summary>
        public IReadOnlyList<ScriptLine> Lines => _lines;

        /// <summary>
        /// The lines (the ones of the script), how long the video is (0 when that is not known), and when the voice of the last line is over (0 when the voices are not known: when it is after the end of the video, the strip
        /// goes on to show it). The window on the time stays where it was when it still fits.
        /// </summary>
        public void SetLines(IReadOnlyList<ScriptLine> lines, double videoSeconds, double voiceEnd = 0)
        {
            _lines = lines;
            var last = lines.Count == 0 ? 0 : lines.Max(l => l.End);
            var wasAll = _viewStart <= 0 && _viewSpan >= _duration - 1e-9;
            _end = Math.Max(MinimumSpan, Math.Max(videoSeconds, last));
            if (lines.Count == 0 && videoSeconds <= 0)
                _end = 10;
            _videoSeconds = Math.Max(0, videoSeconds);
            _duration = Math.Max(_end, voiceEnd);

            if (wasAll)
            {
                ShowAll();
                return;
            }

            _viewSpan = Math.Clamp(_viewSpan, Math.Min(MinimumSpan, _duration), _duration);
            _viewStart = Math.Clamp(_viewStart, 0, Math.Max(0, _duration - _viewSpan));
        }

        /// <summary>Shows the whole of the time.</summary>
        public void ShowAll()
        {
            _viewStart = 0;
            _viewSpan = _duration;
        }

        public double ToX(double seconds) => (seconds - _viewStart) / _viewSpan * Width;

        public double ToTime(double x) => _viewStart + x / Math.Max(1, Width) * _viewSpan;

        /// <summary>Zooms in (a factor under 1) or out (over 1) round a time, which stays where it is on the strip.</summary>
        public void ZoomAt(double anchor, double factor)
        {
            var share = (anchor - _viewStart) / _viewSpan;
            _viewSpan = Math.Clamp(_viewSpan * factor, Math.Min(MinimumSpan, _duration), _duration);
            _viewStart = Math.Clamp(anchor - share * _viewSpan, 0, Math.Max(0, _duration - _viewSpan));
        }

        /// <summary>Moves the window on the time by some seconds (later when it is more than nothing).</summary>
        public void Pan(double seconds) => _viewStart = Math.Clamp(_viewStart + seconds, 0, Math.Max(0, _duration - _viewSpan));

        /// <summary>Puts the left edge of the window at a time (as far as the time allows).</summary>
        public void SetViewStart(double seconds) => _viewStart = Math.Clamp(seconds, 0, Math.Max(0, _duration - _viewSpan));

        /// <summary>Moves the window so that a time is in it (when it is not already).</summary>
        public void Reveal(double seconds)
        {
            if (seconds < _viewStart)
                _viewStart = Math.Max(0, seconds - _viewSpan * 0.1);
            else if (seconds > _viewStart + _viewSpan)
                _viewStart = Math.Min(Math.Max(0, _duration - _viewSpan), seconds - _viewSpan * 0.9);
        }

        /// <summary>
        /// The blocks, with the row of each: a line goes on the first row where the line before it has ended (a line that starts before the others on a row have ended goes on a row of its own, up to
        /// <see cref="MaximumLanes"/>; past those they share the last row).
        /// </summary>
        public IReadOnlyList<TimelineBlock> Layout()
        {
            var ends = new List<double>();
            var blocks = new List<TimelineBlock>(_lines.Count);
            foreach (var index in Enumerable.Range(0, _lines.Count).OrderBy(i => _lines[i].Start).ThenBy(i => i))
            {
                var line = _lines[index];
                var lane = ends.FindIndex(end => end <= line.Start + 1e-9);
                if (lane < 0)
                {
                    if (ends.Count < MaximumLanes)
                    {
                        ends.Add(line.End);
                        lane = ends.Count - 1;
                    }
                    else
                    {
                        lane = MaximumLanes - 1;
                        ends[lane] = Math.Max(ends[lane], line.End);
                    }
                }
                else
                {
                    ends[lane] = line.End;
                }

                blocks.Add(new TimelineBlock(index, line.Start, line.End, lane));
            }

            return [.. blocks.OrderBy(b => b.Index)];
        }

        /// <summary>How many rows the lines are drawn on (at least one).</summary>
        public int LaneCount(IReadOnlyList<TimelineBlock> blocks) => Math.Max(1, blocks.Count == 0 ? 1 : blocks.Max(b => b.Lane) + 1);

        /// <summary>What is at a place of the track (x in pixels; y is the row it is on, counted from the top of the track, 0 for the first), and the part of the block it is.</summary>
        public TimelineHit HitTest(double x, int lane, IReadOnlyList<TimelineBlock> blocks)
        {
            // The block that is nearest to the front (the one that starts last) wins when blocks lie over each other on a row of the last lane
            for (var i = blocks.Count - 1; i >= 0; i--)
            {
                var block = blocks[i];
                if (block.Lane != lane)
                    continue;

                var (left, right) = (ToX(block.Start), ToX(block.End));
                if (x < left - 1 || x > right + 1)
                    continue;

                var edge = Math.Min(EdgePixels, Math.Max(2, (right - left) / 3));
                var part = x <= left + edge ? TimelinePart.StartEdge : x >= right - edge ? TimelinePart.EndEdge : TimelinePart.Body;
                return new TimelineHit(block.Index, part);
            }

            return new TimelineHit(-1, TimelinePart.None);
        }

        /// <summary>The time that a time that is dragged snaps to: the start or end of another line, the start or end of the video, or the place of the player, when one is near enough on the strip (else the time itself).</summary>
        public double Snap(double seconds, IReadOnlyCollection<int> except, double? playhead = null)
        {
            var near = SnapPixels / Math.Max(1, (double)Width) * _viewSpan;
            var best = seconds;
            var distance = near;
            void Try(double candidate)
            {
                var d = Math.Abs(candidate - seconds);
                if (d <= distance)
                {
                    best = candidate;
                    distance = d;
                }
            }

            Try(0);
            Try(_end); // the end of the video or of the lines, not where the voice ends: that is not a place to put a line
            if (playhead is { } at)
                Try(at);
            for (var i = 0; i < _lines.Count; i++)
            {
                if (except.Contains(i))
                    continue;

                Try(_lines[i].Start);
                Try(_lines[i].End);
            }

            return best;
        }

        /// <summary>Where a block goes when it is moved as it is (its length stays): the start is not before the start of the video, and either end snaps.</summary>
        public (double Start, double End) Moved(double start, double end, double by, IReadOnlyCollection<int> except, double? playhead = null)
        {
            var length = end - start;
            var moved = Math.Max(0, start + by);
            // Either end snaps to what is near it: the one that moves the least
            var (byStart, byEnd) = (Snap(moved, except, playhead) - moved, Snap(moved + length, except, playhead) - (moved + length));
            var shift = byStart != 0 && (byEnd == 0 || Math.Abs(byStart) <= Math.Abs(byEnd)) ? byStart : byEnd;
            var begin = Math.Max(0, moved + shift);
            return (begin, begin + length);
        }

        /// <summary>Where the start of a block goes when it is dragged to a time: not before the start of the video, and at least <see cref="ScriptEditor.MinimumSeconds"/> before its end.</summary>
        public double StartAt(double seconds, double end, IReadOnlyCollection<int> except, double? playhead = null) =>
            Math.Clamp(Snap(seconds, except, playhead), 0, end - ScriptEditor.MinimumSeconds);

        /// <summary>Where the end of a block goes when it is dragged to a time: at least <see cref="ScriptEditor.MinimumSeconds"/> after its start.</summary>
        public double EndAt(double seconds, double start, IReadOnlyCollection<int> except, double? playhead = null) =>
            Math.Max(Snap(seconds, except, playhead), start + ScriptEditor.MinimumSeconds);

        /// <summary>The step between the marks of the time scale: the least of the usual steps that leaves them at least <paramref name="minimumPixels"/> apart.</summary>
        public double MarkStep(int minimumPixels)
        {
            var perSecond = Width / _viewSpan;
            foreach (var step in new[] { 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200 })
            {
                if (step * perSecond >= minimumPixels)
                    return step;
            }

            return 7200;
        }
    }
}
