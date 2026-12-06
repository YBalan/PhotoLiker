using PhotoLiker.Search;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using PhotoLiker.Effects.Gpu;
using System.Globalization;
using LibVLCSharp.Shared;
using LibVLCSharp.WinForms;

namespace PhotoLikerUI
{
    /// <summary>
    /// How <see cref="SlideshowScreen.ShowFrame"/> puts a photo on a screen: with no effect at all (the default of the struct), or taking the place of the last
    /// photo by <see cref="Transition"/> for <see cref="TransitionSeconds"/>, and/or moving slowly for <see cref="MotionSeconds"/>. <see cref="StartedAt"/> is a
    /// <see cref="Stopwatch"/> time, the same for all the screens of one change so that they move together. With <see cref="Parallax"/> a photo that has its depth
    /// moves by it (see <see cref="SlideshowEffect.Parallax"/>); one that has none drifts and zooms like a Ken Burns photo.
    /// </summary>
    internal readonly record struct SlideshowShowPlan(
        SlideshowTransition Transition, double TransitionSeconds, bool Motion, double MotionSeconds, long StartedAt, bool Parallax = false, bool Dolly = false, bool Tilt = false);

    /// <summary>
    /// The window of the slideshow on one screen: black, with the photo on it as large as the screen lets it be and the year or the date and time it was taken
    /// in the bottom right corner (see <see cref="SlideshowWatermark"/>). It only shows what <see cref="SlideshowSession"/> gives it, and passes every key to it.
    /// It has frames of its own (<see cref="Frames"/>) because they are made for the size of this screen, and screens differ.
    ///
    /// A photo stands still, and is then drawn as it is (a copy of the pixels, as quick as it gets). While an effect lasts (see <see cref="SlideshowEffect"/>) the
    /// picture is put together by <see cref="FrameCompositor"/> at every tick of a timer, from the time that has passed rather than the ticks that came, so
    /// a computer that can not keep up shows fewer steps and not a longer effect.
    /// </summary>
    internal sealed class SlideshowScreen : Form
    {
        private const float WatermarkHeightDivisor = 40f; // the text is this much of the height of the screen
        private const float MinWatermarkFontPixels = 14f;
        private const int WatermarkBackgroundAlpha = 150;
        private const int AnimationIntervalMs = 10;       // Windows rounds it up to about 16: 60 steps a second at most
        private const int NoticeMs = 1800;                // how long the name of a new effect stays in the corner
        private const int VideoWatchMs = 100;             // how often it is looked at whether a stretch of a video is over
        private const int VideoStartTimeoutMs = 15_000;   // a video that has not begun to play by then is given up
        private const int VideoSettleMs = 400;            // after a stretch is started the player still says what it said before: not believed for this long
        private const float CaptionHeightDivisor = 30f;   // the caption's letters are this much of the height of the screen
        private const float MinCaptionFontPixels = 16f;
        private const int CaptionMaxLines = 4;            // a longer caption is cut with "…"
        internal const string CaptionName = "SlideshowCaption"; // the name of the label that writes it (the tests look for it)
        internal const string MutedName = "SlideshowMuted";     // the name of the label that says that the video is muted (the tests look for it)

        private readonly SlideshowSession _session;
        private readonly SlideshowWatermark _watermark;
        private readonly Font _watermarkFont;
        private readonly Font _faceFont;                   // the names on the boxes round the faces
        private readonly System.Windows.Forms.Timer _animation = new() { Interval = AnimationIntervalMs };
        private readonly System.Windows.Forms.Timer _noticeTimer = new() { Interval = NoticeMs };
        private readonly CompositeLayer[] _layers = new CompositeLayer[2];
        private readonly SlideshowFrame?[] _layerFrames = new SlideshowFrame?[2]; // the frames of _layers while an effect is put together, for the boxes round the faces
        private bool _showFaces;                           // the boxes with the names on the faces are on (the F key)
        private bool _showNames;                           // the line of names in the bottom left corner is on (the N key)
        private bool _aimWanted;                           // the effect keeps the faces in view while a photo drifts: they are worked out along with the frames
        private string? _notice;                           // a few words in the top left corner (the effect that was just chosen), for a moment
        private PhotoOnScreen? _current;                           // what is on the screen; its frame belongs to Frames
        private PhotoOnScreen? _outgoing;                          // while one photo takes the place of another: the one that goes; also belongs to Frames
        private SlideshowTransition _transition;
        private long _transitionStartedAt;
        private double _transitionSeconds;
        private PixelCanvas? _canvas;                      // what the effects are put together on, the size of the screen
        private uint[]? _mixFrom;                          // the screen as it is for the photo that goes and for the one that comes, while a change that is worked out pixel by pixel lasts (see TransitionMixer)
        private uint[]? _mixTo;
        private readonly CompositeLayer[] _single = new CompositeLayer[1];
        private string? _message = SlideshowStrings.Loading;

        // A video on this screen: a player over the whole window (see ShowVideo)
        private readonly System.Windows.Forms.Timer _videoWatch = new() { Interval = VideoWatchMs };
        private VideoView? _videoView;
        private MediaPlayer? _videoPlayer;
        private LibVLC? _videoEngine;                      // the one the player was made with (it belongs to VideoPlayerPanel and is not disposed here)
        private Label? _videoMark;                         // the date of the video, in the corner, as a photo has it
        private bool _captionsOn;                          // the words said in a video are written over it (the C key)
        private Label? _captionMark;                       // what is said in the video just now, at the bottom (see ShowVideo); hidden when nothing is said or captions are off
        private Font? _captionFont;
        private Label? _pausedMark;                        // "Paused" over the video (the window can not draw over a player, which is a window of its own)
        private Label? _mutedMark;                         // "Muted" over the video while it plays without its sound, under "Paused" if that is there too
        private bool _paused;                              // the show is paused: this screen says so, and holds its video
        private IndexingMark? _indexingMark;               // what the indexing that runs behind the show says, at the top, over a photo and over a video alike; null until there is something to say
        private Font? _indexingFont;
        private VideoRun? _video;                          // what is playing; null when nothing is
        private int _videoGeneration;                      // changes with every video and when one is stopped, so that what a video that has been replaced does is ignored

        /// <param name="facesOf">Says who is in a photo, for the boxes and the names (see <see cref="SetPeopleShown"/>); null when there is no one to ask. Asked on the threads that make the frames, and on this window's thread for a frame that was not asked yet.</param>
        public SlideshowScreen(
            SlideshowSession session, Rectangle bounds, SlideshowWatermark watermark, long frameBytes, int minFrames, int parallelLoads,
            Func<string, IReadOnlyList<FaceLabel>>? facesOf = null, Func<uint[], int, int, DepthMap?>? depthOf = null, SlideshowGpu? gpu = null)
        {
            _session = session;
            _watermark = watermark;
            _gpu = gpu;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            ForeColor = Color.Gray;
            Text = "PhotoLiker";
            DoubleBuffered = true;

            _watermarkFont = new Font(Font.FontFamily, Math.Max(MinWatermarkFontPixels, bounds.Height / WatermarkHeightDivisor), FontStyle.Bold, GraphicsUnit.Pixel);
            _faceFont = new Font(Font.FontFamily, SlideFaceMarks.FontPixels(bounds.Height), FontStyle.Bold, GraphicsUnit.Pixel);
            _animation.Tick += (_, _) => OnAnimationTick();
            _noticeTimer.Tick += (_, _) => HideNotice();
            _videoWatch.Tick += (_, _) => OnVideoWatch();
            Frames = new SlideshowFrames(bounds.Size, frameBytes, minFrames, parallelLoads, facesOf, depthOf);
            Frames.SetGpu(gpu, warm: false);
        }

        /// <summary>The graphics chip of the show: it draws the steps that are heavy for the processor (see <see cref="WorthTheGpu"/>); null when the show has none.</summary>
        private readonly SlideshowGpu? _gpu;

        /// <summary>
        /// Turns the boxes with the names on the faces, and the line of names in the corner, on or off (the F and N keys). With either on the people of every photo are worked out
        /// along with its frame, so a photo is shown with them as quickly as without; the photo that is shown is painted again at once.
        /// </summary>
        internal void SetPeopleShown(bool faces, bool names)
        {
            _showFaces = faces;
            _showNames = names;
            Frames.SetPeopleShown(faces || names || _aimWanted);
            Invalidate();
        }

        /// <summary>
        /// Says whether the photos drift with their faces in view (see <see cref="KenBurnsPath.Aimed"/>): the people of every photo are then worked out along with its frame (a few milliseconds on a thread of the
        /// pool), so that the photo is put on the screen with its movement as quickly as without. Nothing is drawn for it.
        /// </summary>
        internal void SetFacesWantedForMotion(bool wanted)
        {
            _aimWanted = wanted;
            Frames.SetPeopleShown(_showFaces || _showNames || wanted);
        }

        /// <summary>The photos made ready for this screen.</summary>
        public SlideshowFrames Frames { get; }

        /// <summary>Whether a photo (or a video) is on this screen yet.</summary>
        public bool HasPhoto => _current is not null || _videoView is { Visible: true };

        /// <summary>The key (see <see cref="FrameKeys"/>) of the frame that is on the screen now; null when none is. <see cref="Frames"/> must not let go of it: it is being painted, whatever the show thinks it shows.</summary>
        public string? CurrentPath => _current?.Frame.Path;

        /// <summary>The file of the photo that is leaving the screen while an effect lasts; null when none is. <see cref="Frames"/> must not let go of it before.</summary>
        public string? OutgoingPath => _outgoing?.Frame.Path;

        /// <summary>Whether an effect is under way: the photo is changing or moving.</summary>
        internal bool IsAnimating => _animation.Enabled;

        /// <summary>Puts a photo on the screen, in place of the one that is there, as <paramref name="plan"/> says.</summary>
        public void ShowFrame(SlideshowFrame frame, SlideshowShowPlan plan = default)
        {
            if (_videoView is { Visible: true })
                StopVideo(); // a photo takes the place of the video

            var previous = _current;
            _message = null;
            _outgoing = null;
            _transition = SlideshowTransition.None;

            if (previous is not null && !ReferenceEquals(previous.Frame, frame) && plan.Transition != SlideshowTransition.None && plan.TransitionSeconds > 0)
            {
                _outgoing = previous; // it goes on moving as it did while it leaves
                _transition = plan.Transition;
                _transitionStartedAt = plan.StartedAt;
                _transitionSeconds = plan.TransitionSeconds;
            }

            var (path, parallax) = MotionFor(frame, plan);
            _current = new PhotoOnScreen(frame, path, parallax, plan.StartedAt, plan.MotionSeconds);

            if (_outgoing is not null || path is not null || parallax is not null)
                _animation.Start();
            else
                _animation.Stop();

            Invalidate();
        }

        /// <summary>
        /// How a photo moves while it stays, if the plan says it does: by its depth (the Parallax effect, when the frame has it), else the drift and zoom of Ken Burns, which keeps the faces the
        /// index found in the photo in view (a photo with none drifts at random).
        /// </summary>
        internal static (KenBurnsPath? Path, IDepthPath? Parallax) MotionFor(SlideshowFrame frame, SlideshowShowPlan plan)
        {
            if (!plan.Motion || plan.MotionSeconds <= 0)
                return (null, null);

            // A photo in a border does not move by its depth (the depth is that of the photo, which is a part of the frame, and the card would move with it): it drifts like a Ken Burns one
            if (plan.Parallax && frame.Depth is not null && !frame.HasBorder)
                return (null, plan.Dolly ? DollyPath.Random(Random.Shared.NextDouble) : ParallaxPath.Random(Random.Shared.NextDouble));

            var path = KenBurnsPath.Aimed(frame.FaceRegions, Random.Shared.NextDouble);
            return (plan.Tilt ? path.WithTilt(KenBurnsPath.RandomTilt(Random.Shared.NextDouble)) : path, null);
        }

        /// <summary>
        /// Starts the slow movement of the photo that is on the screen if it has none: the effect was changed to one that moves the photos while the photo stays.
        /// A photo that is moving already goes on as it is, whatever the plan says; one that is not moving is not made to.
        /// </summary>
        public void StartMotion(SlideshowShowPlan plan)
        {
            if (_current is not { HasMotion: false } current || !plan.Motion || plan.MotionSeconds <= 0)
                return;

            var (path, parallax) = MotionFor(current.Frame, plan);
            _current = new PhotoOnScreen(current.Frame, path, parallax, plan.StartedAt, plan.MotionSeconds);
            _animation.Start();
            Invalidate();
        }

        /// <summary>The few words in the top left corner now (what the last key chose), null when there are none: for the tests.</summary>
        internal string? Notice => _notice;

        /// <summary>Writes a few words in the top left corner for a moment (what the Up and Down keys chose); a new one takes the place of the last.</summary>
        public void ShowNotice(string text)
        {
            _notice = text;
            _noticeTimer.Stop();
            _noticeTimer.Start();
            Invalidate();
        }

        private void HideNotice()
        {
            _noticeTimer.Stop();
            _notice = null;
            Invalidate();
        }

        /// <summary>
        /// The show was paused, or goes on: "Paused" is written in the top right corner as long as it stands, and a video that plays is held (and plays on from the place it was held at).
        /// A photo is not touched: it stays as it is, and a change that is under way finishes.
        /// </summary>
        internal void SetPaused(bool paused)
        {
            if (_paused == paused)
                return;

            _paused = paused;
            if (_video is { } run && _videoPlayer is { } player)
            {
                if (!paused)
                    run.StartedAt = Stopwatch.GetTimestamp(); // the time it stood is not time of a start that takes too long
                try
                {
                    player.SetPause(paused);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // the player is going away
                }
            }

            UpdatePausedMark();
            UpdateMutedMark(); // it sits under "Paused" while that is there
            Invalidate();
        }

        /// <summary>Whether the show is paused as far as this screen knows.</summary>
        internal bool IsPaused => _paused;

        /// <summary>
        /// Writes how far the indexing that runs behind the show is, in a bar of its own at the top, in the middle (the corners have the date, the names, the notice and "Paused"); null takes
        /// it away. It is a window of its own, a child of this one, so that a photo that is painted again fifty times a second by an effect does not have to paint it too, and so that it is
        /// over a video as well.
        /// </summary>
        internal void SetIndexing(SlideshowIndexing? state)
        {
            if (state is null)
            {
                _indexingMark?.Clear();
                return;
            }

            if (_indexingMark is null)
            {
                _indexingFont = new Font(_watermarkFont.FontFamily, _watermarkFont.Size * 0.75f, FontStyle.Bold, GraphicsUnit.Pixel); // smaller than the date: it is news, not the picture's
                _indexingMark = new IndexingMark(_indexingFont);
                _indexingMark.SizeChanged += (_, _) => PlaceIndexingMark();
                Controls.Add(_indexingMark);
            }

            _indexingMark.SetState(state);
            PlaceIndexingMark();
            _indexingMark.Visible = true;
            _indexingMark.BringToFront();
        }

        /// <summary>Whether the indexing bar is on this screen now.</summary>
        internal bool IndexingShown => _indexingMark is { Visible: true };

        private void PlaceIndexingMark()
        {
            if (_indexingMark is { } mark)
                mark.Location = new Point((ClientSize.Width - mark.Width) / 2, ClientSize.Height / 40);
        }

        /// <summary>A line of text with a thin bar under it that says how far something is, as a control, so that it can lie over a video (a window of its own that a painting of this window can not cover).</summary>
        private sealed class IndexingMark : Control
        {
            private static readonly Color Back = Color.FromArgb(24, 24, 24);
            private static readonly Color Track = Color.FromArgb(80, 80, 80);
            private string _text = string.Empty;
            private double? _fraction;
            private int _widest;

            public IndexingMark(Font font)
            {
                Font = font;
                ForeColor = Color.White;
                BackColor = Back;
                TabStop = false;
                Visible = false;
                SetStyle(ControlStyles.Selectable, false); // it never takes the keys
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            private int Pad => Font.Height / 3;
            private int BarHeight => Math.Max(4, Font.Height / 4);

            public void SetState(SlideshowIndexing state)
            {
                _text = state.Text;
                _fraction = state.Fraction;
                var text = TextRenderer.MeasureText(_text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                _widest = Math.Max(_widest, text.Width + Pad * 2); // never narrower than it has been, so the bar does not tremble as the digits change
                Size = new Size(_widest, text.Height + Pad * 2 + BarHeight);
                Invalidate();
            }

            /// <summary>Takes it away, and forgets how wide it was.</summary>
            public void Clear()
            {
                Visible = false;
                _widest = 0;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Back);
                var textArea = new Rectangle(0, 0, Width, Height - BarHeight);
                TextRenderer.DrawText(g, _text, Font, textArea, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

                var bar = new Rectangle(0, Height - BarHeight, Width, BarHeight);
                using (var track = new SolidBrush(Track))
                    g.FillRectangle(track, bar);
                if (_fraction is { } done)
                {
                    using var fill = new SolidBrush(Color.LimeGreen); // the colour of a named face's box
                    g.FillRectangle(fill, bar.X, bar.Y, (int)Math.Round(bar.Width * Math.Clamp(done, 0, 1)), bar.Height);
                }
            }
        }

        /// <summary>Says something in the middle of an empty screen.</summary>
        public void ShowMessage(string text)
        {
            _message = text;
            Invalidate();
        }

        // ── a video ────────────────────────────────────────────────────────

        /// <summary>Where the player's engine comes from. The tests give one that never arrives, so that a video stays on the screen until they end it, whatever engine and sound device the computer has.</summary>
        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<Task<LibVLC>> VideoEngine { get; set; } = VideoPlayerPanel.EngineAsync;

        /// <summary>Raised once for each video that was shown, when its last stretch is over, or when it could not be played; not for one that was stopped or replaced.</summary>
        internal event Action<SlideshowScreen>? VideoFinished;

        /// <summary>Whether a video is playing on this screen (it has not finished and has not been stopped).</summary>
        internal bool IsPlayingVideo => _video is not null;

        /// <summary>
        /// Plays a video over the whole screen, in place of the photo that is there (no effect: the video just begins), each of <paramref name="segments"/> after the other, then raises
        /// <see cref="VideoFinished"/>. <paramref name="taken"/> is written in the corner as a photo's is. A photo shown after it (see <see cref="ShowFrame"/>) takes the screen back.
        /// With <paramref name="speech"/> (what is said in the video, as the index read it) the words are written over the picture, at the bottom, as captions while they are said.
        /// </summary>
        internal async void ShowVideo(string path, IReadOnlyList<VideoSegment> segments, bool mute, DateTime? taken, IReadOnlyList<PhotoLiker.Video.SpeechSegment>? speech = null)
        {
            var generation = ++_videoGeneration;
            _animation.Stop();
            _current = null;
            _outgoing = null;
            _transition = SlideshowTransition.None;
            _message = null;
            _video = new VideoRun(path, segments.Count > 0 ? segments : [new VideoSegment(0, null)], mute, speech is { Count: > 0 } ? speech : null);

            EnsureVideoView();
            _videoView!.Visible = true;
            ShowVideoMark(taken);
            ShowCaption(null);
            UpdatePausedMark();
            UpdateMutedMark();
            Invalidate();

            try
            {
                var engine = await VideoEngine();
                if (generation != _videoGeneration || IsDisposed)
                    return; // another video, a photo, or the end of the show came while the engine started

                _videoEngine = engine;
                StartSegment(engine);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                FinishVideo(generation); // the engine is not there, or the file will not play: on to the next
            }
        }

        /// <summary>Stops what plays and shows nothing of it; no <see cref="VideoFinished"/> follows.</summary>
        internal void StopVideo()
        {
            _videoGeneration++;
            _videoWatch.Stop();
            _video = null;

            if (_videoPlayer is { } player)
                _ = Task.Run(() => { try { player.Stop(); } catch (Exception ex) when (ex is not OutOfMemoryException) { /* it is going away */ } });
            if (_videoView is { } view)
                view.Visible = false;
            if (_videoMark is { } mark)
                mark.Visible = false;
            ShowCaption(null);
            UpdatePausedMark();
            UpdateMutedMark();
        }

        private void EnsureVideoView()
        {
            if (_videoView is not null)
                return;

            _captionFont = new Font(_watermarkFont.FontFamily, Math.Max(MinCaptionFontPixels, Bounds.Height / CaptionHeightDivisor), FontStyle.Bold, GraphicsUnit.Pixel);
            _captionMark = new Label
            {
                Name = CaptionName, AutoSize = false, BackColor = Color.Black, ForeColor = Color.White, Font = _captionFont, Visible = false, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true,
                Padding = new Padding(_captionFont.Height / 3, _captionFont.Height / 8, _captionFont.Height / 3, _captionFont.Height / 8),
            };
            Controls.Add(_captionMark);
            _videoMark = new Label
            {
                AutoSize = true, BackColor = Color.Black, ForeColor = Color.White, Font = _watermarkFont, Visible = false, UseMnemonic = false,
            };
            _pausedMark = new Label
            {
                AutoSize = true, BackColor = Color.Black, ForeColor = Color.White, Font = _watermarkFont, Visible = false, UseMnemonic = false,
            };
            _mutedMark = new Label
            {
                Name = MutedName, AutoSize = true, BackColor = Color.Black, ForeColor = Color.White, Font = _watermarkFont, Visible = false, UseMnemonic = false,
            };
            _videoView = new VideoView { Dock = DockStyle.Fill, BackColor = Color.Black, TabStop = false, Visible = false };
            Controls.Add(_videoMark);
            Controls.Add(_pausedMark);
            Controls.Add(_mutedMark);
            Controls.Add(_videoView);
            Controls.SetChildIndex(_videoMark, 0); // over the video, which is a window of its own
            Controls.SetChildIndex(_captionMark, 0);
            Controls.SetChildIndex(_pausedMark, 0);
            Controls.SetChildIndex(_mutedMark, 0);
            _indexingMark?.BringToFront();
        }

        /// <summary>"Paused" over a video, in the top right corner, while the show is paused (a photo has it drawn on the window, see <see cref="OnPaint"/>).</summary>
        private void UpdatePausedMark()
        {
            if (_pausedMark is not { } mark)
                return;

            if (!_paused || _videoView is not { Visible: true })
            {
                mark.Visible = false;
                return;
            }

            mark.Text = SlideshowStrings.Paused;
            var size = mark.PreferredSize;
            var margin = ClientSize.Height / 40;
            mark.Location = new Point(ClientSize.Width - margin - size.Width, margin);
            mark.Visible = true;
            mark.BringToFront();
        }

        /// <summary>
        /// "Muted" over a video, in the top right corner (under "Paused" when the show is paused too), for as long as the video that is on the screen plays without its sound, whether
        /// the row MuteVideo says so or Ctrl+M did. A photo has no sound to be without, so it has no mark. Call it after <see cref="UpdatePausedMark"/>, which it goes by.
        /// </summary>
        private void UpdateMutedMark()
        {
            if (_mutedMark is not { } mark)
                return;

            if (_video is not { Mute: true } || _videoView is not { Visible: true })
            {
                mark.Visible = false;
                return;
            }

            mark.Text = SlideshowStrings.Muted;
            var size = mark.PreferredSize;
            var margin = ClientSize.Height / 40;
            var top = _pausedMark is { Visible: true } paused ? paused.Top + paused.PreferredSize.Height + margin / 2 : margin;
            mark.Location = new Point(ClientSize.Width - margin - size.Width, top);
            mark.Visible = true;
            mark.BringToFront();
            _indexingMark?.BringToFront();
        }

        /// <summary>
        /// The video that is playing goes quiet, or loud, at once (and so do the stretches of it that follow), and says so in the corner; the next video is made with <see cref="ShowVideo"/>'s own
        /// <c>mute</c>. Nothing plays: nothing to do.
        /// </summary>
        internal void SetMuted(bool muted)
        {
            if (_video is not { } run)
                return;

            run.Mute = muted;
            if (_videoPlayer is { } player)
            {
                try
                {
                    player.Mute = muted;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // the player is going away
                }
            }

            UpdateMutedMark();
        }

        /// <summary>Whether the video that is on the screen plays without its sound; for the tests.</summary>
        internal bool IsVideoMuted => _video is { Mute: true };

        /// <summary>What the player says about its sound (null: there is no player yet); for the tests.</summary>
        internal bool? PlayerMute => _videoPlayer?.Mute;

        private void ShowVideoMark(DateTime? taken)
        {
            if (_videoMark is not { } mark)
                return;

            var text = Slideshow.WatermarkText(_watermark, taken);
            if (text is null)
            {
                mark.Visible = false;
                return;
            }

            mark.Text = text;
            var size = mark.PreferredSize;
            var margin = ClientSize.Height / 40;
            mark.Location = new Point(ClientSize.Width - margin - size.Width, ClientSize.Height - margin - size.Height);
            mark.Visible = true;
            mark.BringToFront();
        }

        /// <summary>
        /// Writes <paramref name="text"/> over the video as a caption, centred at the bottom above the date (up to four lines, the width of two thirds of the screen at most); null hides it.
        /// What is on the screen already is not touched when the text is the same, so a caption that is looked at every 100 ms does not flicker.
        /// </summary>
        private void ShowCaption(string? text)
        {
            if (_captionMark is not { } label)
                return;

            if (string.IsNullOrEmpty(text) || _videoView is not { Visible: true })
            {
                label.Visible = false;
                label.Text = string.Empty;
                return;
            }

            if (label.Visible && label.Text == text)
                return;

            var margin = ClientSize.Height / 40;
            var maxWidth = ClientSize.Width * 2 / 3;
            label.Text = text;
            var size = label.GetPreferredSize(new Size(maxWidth, 0));
            var lineHeight = TextRenderer.MeasureText("Ag", label.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
            var height = Math.Min(size.Height, lineHeight * CaptionMaxLines + lineHeight / 2);
            var width = Math.Min(maxWidth, size.Width);

            // Above the line the date is written on (it is in the corner, but a long caption reaches under it)
            var dateHeight = _videoMark is { Visible: true } mark ? mark.Height : 0;
            var bottom = ClientSize.Height - margin - (dateHeight > 0 ? dateHeight + margin / 2 : 0);
            label.SetBounds((ClientSize.Width - width) / 2, bottom - height, width, height);
            label.Visible = true;
            label.BringToFront();
            _indexingMark?.BringToFront();
        }

        /// <summary>
        /// Whether the words said in a video are written over it (the C key, and the setting the show began with). Turned off, the caption that is there goes; turned on, the words
        /// of the place the video is at are written at once (a paused video does not move on to bring them).
        /// </summary>
        internal void SetCaptionsShown(bool shown)
        {
            if (_captionsOn == shown)
                return;

            _captionsOn = shown;
            if (_video is { } run && _videoPlayer is { } player)
                UpdateCaption(run, player, player.State);
            else
                ShowCaption(null);
        }

        /// <summary>
        /// Writes the caption of the place the video is at, or takes it away: captions that are off, a video with no speech read, and the moments after a stretch has just begun (the player
        /// still says the time of the one before, see <see cref="VideoSettleMs"/>) have none. A caption that is the same is left as it is.
        /// </summary>
        private void UpdateCaption(VideoRun run, MediaPlayer player, VLCState state)
        {
            if (!_captionsOn || run.Speech is null)
            {
                ShowCaption(null);
                return;
            }

            if (run.StartedAt == 0)
                return; // the first stretch has not been started yet (the engine is starting): the player is the last video's

            var sinceStart = (Stopwatch.GetTimestamp() - run.StartedAt) * 1000.0 / Stopwatch.Frequency;
            if (sinceStart > VideoSettleMs && state is VLCState.Playing or VLCState.Paused)
                ShowCaption(PhotoLiker.Video.SpeechCaptions.At(run.Speech, player.Time));
        }

        private void StartSegment(LibVLC engine)
        {
            if (_video is not { } run)
                return;

            ShowCaption(null); // the words of the stretch before are not those of this one
            var segment = run.Segments[run.Index];
            if (_videoPlayer is null)
            {
                _videoPlayer = new MediaPlayer(engine) { EnableKeyInput = false, EnableMouseInput = false };
                _videoView!.MediaPlayer = _videoPlayer;
            }

            using var media = new Media(engine, run.Path, FromType.FromPath);
            if (segment.StartMs > 0)
                media.AddOption(":start-time=" + Seconds(segment.StartMs));
            if (segment.EndMs is { } end)
                media.AddOption(":stop-time=" + Seconds(end));

            _videoPlayer.Mute = run.Mute;
            run.StartedAt = Stopwatch.GetTimestamp();
            run.SawPlaying = false;
            if (!_videoPlayer.Play(media))
                throw new InvalidOperationException(run.Path);

            _videoWatch.Start();
        }

        private static string Seconds(long ms) => (ms / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>Is the stretch over? The player says it has ended or stopped, or the time has come to its end (it does not always say so at the end it was told).</summary>
        private void OnVideoWatch()
        {
            if (_video is not { } run || _videoPlayer is not { } player)
            {
                _videoWatch.Stop();
                return;
            }

            var state = player.State;
            UpdateCaption(run, player, state);

            // A paused show waits: the video is held (one that began while it is paused is held as soon as it plays), and nothing is judged over
            if (_paused)
            {
                if (state is VLCState.Playing or VLCState.Paused)
                    run.SawPlaying = true;
                if (state == VLCState.Playing)
                    player.SetPause(true);
                return;
            }

            if (state == VLCState.Playing)
                run.SawPlaying = true;

            var sinceStart = (Stopwatch.GetTimestamp() - run.StartedAt) * 1000.0 / Stopwatch.Frequency;
            var segment = run.Segments[run.Index];
            var settled = sinceStart > VideoSettleMs;
            var over = state == VLCState.Error
                || (settled && state == VLCState.Ended)
                || (settled && state == VLCState.Stopped && run.SawPlaying)
                || (run.SawPlaying && segment.EndMs is { } end && player.Time >= end)
                || (!run.SawPlaying && sinceStart > VideoStartTimeoutMs);
            if (!over)
                return;

            if (state != VLCState.Error && run.SawPlaying && run.Index + 1 < run.Segments.Count)
            {
                run.Index++;
                try
                {
                    StartSegment(_videoEngine!);
                    return;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // the next stretch cannot be played: the video is over
                }
            }

            FinishVideo(_videoGeneration);
        }

        /// <summary>The video that is on the screen is over now, as if it had played to its end: for the tests, which have no video engine to wait for.</summary>
        internal void FinishVideoNow() => FinishVideo(_videoGeneration);

        private void FinishVideo(int generation)
        {
            if (generation != _videoGeneration || _video is null)
                return;

            _videoWatch.Stop();
            _video = null;
            ShowCaption(null);
            if (_videoPlayer is { } player)
                _ = Task.Run(() => { try { player.Stop(); } catch (Exception ex) when (ex is not OutOfMemoryException) { /* it is going away */ } });

            VideoFinished?.Invoke(this);
        }

        /// <summary>The video that is playing: where, the stretches of it, which one is on, whether it is silent, and how its stretch is going.</summary>
        private sealed class VideoRun(string path, IReadOnlyList<VideoSegment> segments, bool mute, IReadOnlyList<PhotoLiker.Video.SpeechSegment>? speech)
        {
            public string Path { get; } = path;
            public IReadOnlyList<VideoSegment> Segments { get; } = segments;
            public bool Mute { get; set; } = mute; // Ctrl+M changes it while the video plays
            /// <summary>What is said in the video, for the captions; null when there are none to write (they are off, or the speech was not read).</summary>
            public IReadOnlyList<PhotoLiker.Video.SpeechSegment>? Speech { get; } = speech;
            public int Index { get; set; }
            public long StartedAt { get; set; }
            public bool SawPlaying { get; set; }
        }

        // ── effects ────────────────────────────────────────────────────────

        private void OnAnimationTick()
        {
            var now = Stopwatch.GetTimestamp();
            if (_outgoing is not null && TransitionProgress(now) >= 1)
            {
                _outgoing = null;
                _transition = SlideshowTransition.None;
            }

            Invalidate(); // this is the last picture of the effect if it is over: the paint after this finds it so

            if (_outgoing is null && _current?.IsMoving(now) != true)
                _animation.Stop();
        }

        /// <summary>How far the change of photo has come, 0 to 1 (1 when there is none).</summary>
        private double TransitionProgress(long now) =>
            _outgoing is null ? 1 : Math.Clamp(PhotoOnScreen.SecondsBetween(_transitionStartedAt, now) / _transitionSeconds, 0, 1);

        // ── keys ───────────────────────────────────────────────────────────

        private const long KeyWasDownBit = 0x40000000; // bit 30 of the LParam of a key message: the key was already down, so this is a repeat of a held key

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
            _session.HandleKey(keyData, repeat: (msg.LParam.ToInt64() & KeyWasDownBit) != 0) || base.ProcessCmdKey(ref msg, keyData);

        private const int WmSysCommand = 0x0112;
        /// <summary>The system command that starts the screen saver; the low four bits of the wParam are the system's own.</summary>
        private const int ScScreenSave = 0xF140;

        /// <summary>
        /// The buttons of a remote control (Play, Pause, Mute) mostly come as application commands, not as keys; the volume, track and (in a show without videos) mute ones are left to the system on purpose.
        /// The screen saver is refused: <see cref="KeepAwake"/> holds the display and the computer, but the screen saver is a request of its own.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmSysCommand && (m.WParam.ToInt64() & 0xFFF0) == ScScreenSave)
            {
                m.Result = 0; // taken: the slideshow is being looked at
                return;
            }

            if (m.Msg == MediaKeys.WmAppCommand && _session.HandleAppCommand(MediaKeys.AppCommandOf(m.LParam.ToInt64())))
            {
                m.Result = 1; // taken
                return;
            }

            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _videoGeneration++;
            _videoWatch.Stop();
            _animation.Stop();
            _noticeTimer.Stop();
            base.OnFormClosed(e);
            _session.ScreenClosed(this); // the others go with it
        }

        // ── painting ───────────────────────────────────────────────────────

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;

            if (_current is { } current)
            {
                var now = Stopwatch.GetTimestamp();
                var motion = current.MotionAt(now);

                if (_outgoing is null && motion.IsPlain && !current.HasParallax)
                {
                    DrawPlain(g, current.Frame);
                    DrawWatermark(g, current.Frame.Taken, 1);
                    DrawPeople(g, current.Frame, 1);
                    DrawFaces(g, current.Frame, PlainPlace(current.Frame), 1);
                }
                else
                {
                    DrawComposed(g, now, current, motion);
                }
            }
            else if (_message is not null)
            {
                TextRenderer.DrawText(g, _message, Font, ClientRectangle, ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }

            if (_notice is not null)
                DrawLabel(g, _notice, LabelPlace.TopLeft, 1);

            if (_paused)
                DrawLabel(g, SlideshowStrings.Paused, LabelPlace.TopRight, 1);
        }

        /// <summary>Where <see cref="DrawPlain"/> puts a frame: its middle, and no magnification.</summary>
        private SlidePlace PlainPlace(SlideshowFrame frame) =>
            new((ClientSize.Width - frame.Width) / 2 + frame.Width / 2f, (ClientSize.Height - frame.Height) / 2 + frame.Height / 2f, 1f);

        /// <summary>
        /// The boxes with the names on the faces of a photo, if they are turned on (the F key), at the place the photo has on the screen now. <paramref name="opacity"/> is how much
        /// of it shows while it dissolves into another.
        /// </summary>
        private void DrawFaces(Graphics g, SlideshowFrame frame, SlidePlace place, double opacity)
        {
            if (_showFaces)
                SlideFaces.Draw(g, frame.Faces, place, frame.Width, frame.Height, ClientRectangle, _faceFont, opacity, frame.Inner);
        }

        /// <summary>A photo standing still: the pixels of the frame, copied, with no smoothing: the frame was made for this screen.</summary>
        private void DrawPlain(Graphics g, SlideshowFrame frame)
        {
            var image = frame.Image;
            var bounds = new Rectangle((ClientSize.Width - image.Width) / 2, (ClientSize.Height - image.Height) / 2, image.Width, image.Height);

            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, bounds);
            g.CompositingMode = CompositingMode.SourceOver;
        }

        /// <summary>An effect at this moment: the pictures put together on a canvas of the size of the screen, which is then copied on it.</summary>
        private void DrawComposed(Graphics g, long now, PhotoOnScreen current, SlideshowLayer currentMotion)
        {
            var width = ClientSize.Width;
            var height = ClientSize.Height;

            var count = 0;
            var progress = TransitionProgress(now);
            if (_outgoing is { } outgoing)
            {
                var (leaving, coming) = SlideshowEffects.Transition(_transition, progress);
                var comingWeight = WeightOf(coming.Alpha);

                // What dissolves is the whole screen, the black around a photo too: the shares of the two add up to all. What slides is not over one another
                var leavingWeight = SlideshowEffects.IsSliding(_transition) ? WeightOf(leaving.Alpha) : FrameCompositor.FullWeight - comingWeight;
                _layerFrames[count] = outgoing.Frame;
                _layers[count++] = LayerOf(outgoing, now, outgoing.MotionAt(now), leaving, leavingWeight, width, height);
                _layerFrames[count] = current.Frame;
                _layers[count++] = LayerOf(current, now, currentMotion, coming, comingWeight, width, height);
            }
            else
            {
                _layerFrames[count] = current.Frame;
                _layers[count++] = LayerOf(current, now, currentMotion, SlideshowLayer.Plain, FrameCompositor.FullWeight, width, height);
            }

            if (!TryDrawOnTheGpu(g, count, progress, width, height))
            {
                if (_canvas is null || _canvas.Width != width || _canvas.Height != height)
                {
                    _canvas?.Dispose();
                    _canvas = new PixelCanvas(width, height);
                }

                if (count == 2 && SlideshowEffects.UsesMixer(_transition))
                    ComposeMixed(width, height, progress);
                else
                    FrameCompositor.Compose(_canvas.Pixels, width, height, _layers.AsSpan(0, count));

                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_canvas.Image, new Rectangle(0, 0, width, height));
                g.CompositingMode = CompositingMode.SourceOver;
            }

            // The boxes go with their photos: each at the place its layer has, as faint as the photo is (not on a photo that is turned: the boxes are not)
            for (var layer = 0; layer < count; layer++)
            {
                var placed = _layers[layer];
                if (placed.Rotation == 0)
                    DrawFaces(g, _layerFrames[layer]!, new SlidePlace((float)placed.CenterX, (float)placed.CenterY, (float)placed.Scale), placed.Weight / (double)FrameCompositor.FullWeight);
                _layerFrames[layer] = null; // a frame that is let go of meanwhile is not held on to here
            }

            DrawWatermarks(g, progress);
        }

        /// <summary>
        /// Whether this step is one for the graphics chip: the processor needs 15 to 115 ms (on a 4K screen) for a step that turns a photo, moves one by its depth, or is a Ripple, a Cube or a BlurDissolve, and the chip
        /// 20 to 30 with the picture read back; the other steps the processor does in 2 to 20 ms, which the read back would not beat (see <see cref="GpuRenderer"/>).
        /// </summary>
        private bool WorthTheGpu(int count)
        {
            if (count == 2 && SlideshowEffects.UsesMixer(_transition) && SlideshowEffects.IsHeavy(_transition))
                return true;

            for (var layer = 0; layer < count; layer++)
            {
                if (_layers[layer].Rotation != 0 || _layers[layer].Depth is not null)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Draws the step on the graphics chip when it is one for it and the chip works (see <see cref="WorthTheGpu"/>, <see cref="SlideshowGpu"/>): the picture it makes is copied on the window as the processor's would be.
        /// A step that fails turns the chip off for the rest of the show and is done by the processor, so nothing is seen of it.
        /// </summary>
        private bool TryDrawOnTheGpu(Graphics g, int count, double progress, int width, int height)
        {
            if (_gpu?.Renderer is not { } renderer || !WorthTheGpu(count))
                return false;

            try
            {
                renderer.Render(width, height, _layers.AsSpan(0, count), _transition, progress, (pixels, pitch) =>
                {
                    using var image = new Bitmap(width, height, pitch, PixelFormat.Format32bppPArgb, pixels);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(image, new Rectangle(0, 0, width, height));
                    g.CompositingMode = CompositingMode.SourceOver;
                });
                _gpu.Counted();
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _gpu.Failed(ex);
                return false;
            }
        }

        /// <summary>
        /// A change that is worked out pixel by pixel (see <see cref="TransitionMixer"/>): the screen as it is for the photo that goes and for the one that comes (each as it moves, on its card, with its black round it) is put
        /// together on its own, and the canvas is made of the two. <c>_layers</c> holds the two layers (the weights they have are those of a dissolve, which the boxes round the faces follow).
        /// </summary>
        private void ComposeMixed(int width, int height, double progress)
        {
            var length = width * height;
            if (_mixFrom is null || _mixFrom.Length != length)
            {
                _mixFrom = GC.AllocateUninitializedArray<uint>(length);
                _mixTo = GC.AllocateUninitializedArray<uint>(length);
            }

            _single[0] = _layers[0] with { Weight = FrameCompositor.FullWeight };
            FrameCompositor.Compose(_mixFrom, width, height, _single);
            _single[0] = _layers[1] with { Weight = FrameCompositor.FullWeight };
            FrameCompositor.Compose(_mixTo!, width, height, _single);
            TransitionMixer.Mix(_canvas!.Pixels, _mixFrom, _mixTo!, width, height, _transition, progress);
        }

        private static int WeightOf(double alpha) => Math.Clamp((int)Math.Round(alpha * FrameCompositor.FullWeight), 0, FrameCompositor.FullWeight);

        /// <summary>
        /// Where a photo goes at this moment (see the other <see cref="LayerOf(SlideshowFrame, SlideshowLayer, SlideshowLayer, int, int, int)"/>); a photo that moves by its depth stays in the middle of
        /// the screen (moved by the change only), and what it shows is moved and magnified inside it.
        /// </summary>
        private static CompositeLayer LayerOf(PhotoOnScreen photo, long now, SlideshowLayer motion, SlideshowLayer change, int weight, int width, int height)
        {
            var frame = photo.Frame;
            if (photo.ParallaxAt(now, frame.Width, frame.Height) is not { } view || frame.Depth is not { } depth)
                return LayerOf(frame, motion, change, weight, width, height);

            return new CompositeLayer(
                frame.Pixels, frame.Width, frame.Height,
                width / 2.0 + Math.Round(change.OffsetX * width), height / 2.0 + Math.Round(change.OffsetY * height),
                view.Zoom * change.Scale, weight,
                new DepthShift(depth.Values, depth.Width, depth.Height, view.ShiftX, view.ShiftY, ParallaxPath.Focus, view.Radial));
        }

        /// <summary>Where a picture goes at this moment: the middle of the screen, moved by its own movement (a fraction of the picture) and by the change (a fraction of the screen, whole pixels).</summary>
        internal static CompositeLayer LayerOf(SlideshowFrame frame, SlideshowLayer motion, SlideshowLayer change, int weight, int width, int height) =>
            new(frame.Pixels, frame.Width, frame.Height,
                width / 2.0 + motion.OffsetX * frame.Width + Math.Round(change.OffsetX * width),
                height / 2.0 + motion.OffsetY * frame.Height + Math.Round(change.OffsetY * height),
                motion.Scale * change.Scale,
                weight, null, motion.Rotation);

        /// <summary>
        /// The writing of the photos: while one photo takes the place of the other the old date fades out in the first half of the change and the new one fades in in
        /// the second, so two dates are never written over each other. A date that is the same for both is not touched.
        /// </summary>
        private void DrawWatermarks(Graphics g, double progress)
        {
            if (_current is not { } current)
                return;

            if (_outgoing is not { } outgoing)
            {
                DrawWatermark(g, current.Frame.Taken, 1);
                DrawPeople(g, current.Frame, 1);
                return;
            }

            var before = Slideshow.WatermarkText(_watermark, outgoing.Frame.Taken);
            var after = Slideshow.WatermarkText(_watermark, current.Frame.Taken);
            if (string.Equals(before, after, StringComparison.Ordinal))
            {
                DrawWatermark(g, current.Frame.Taken, 1);
            }
            else
            {
                DrawWatermark(g, outgoing.Frame.Taken, Math.Max(0, 1 - 2 * progress));
                DrawWatermark(g, current.Frame.Taken, Math.Max(0, 2 * progress - 1));
            }

            // The names the same way: the same people on both photos stay as they are
            if (!_showNames || string.Equals(outgoing.Frame.Names, current.Frame.Names, StringComparison.Ordinal))
            {
                DrawPeople(g, current.Frame, 1);
            }
            else
            {
                DrawPeople(g, outgoing.Frame, Math.Max(0, 1 - 2 * progress));
                DrawPeople(g, current.Frame, Math.Max(0, 2 * progress - 1));
            }
        }

        /// <summary>Writes the year or the date and time in the bottom right corner of the screen, white on a dark band so that it reads on any photo; <paramref name="opacity"/> 1 is as it is, less lets the photo through.</summary>
        private void DrawWatermark(Graphics g, DateTime? taken, double opacity)
        {
            if (Slideshow.WatermarkText(_watermark, taken) is { } text)
                DrawLabel(g, text, LabelPlace.BottomRight, opacity);
        }

        /// <summary>
        /// Writes the names of the people in the photo in the bottom left corner, in the same band as the date has on the other side. They take the width the date leaves
        /// (a long list goes on to another line, and the band grows upwards), so the two never run into each other, even on a screen that is taller than wide.
        /// </summary>
        private void DrawPeople(Graphics g, SlideshowFrame frame, double opacity)
        {
            if (!_showNames || frame.Names is not { } people)
                return;

            var format = StringFormat.GenericTypographic;
            var pad = _watermarkFont.Size / 3f;
            var margin = ClientSize.Height / 40f;
            var reserved = 0f;
            if (Slideshow.WatermarkText(_watermark, frame.Taken) is { } date)
                reserved = g.MeasureString(date, _watermarkFont, PointF.Empty, format).Width + pad * 2 + margin;

            var width = Math.Max(ClientSize.Width * 0.3f, ClientSize.Width - margin * 3 - reserved) - pad * 2;
            DrawLabel(g, people, LabelPlace.BottomLeft, opacity, width);
        }

        private enum LabelPlace { BottomRight, BottomLeft, TopLeft, TopRight }

        /// <summary>
        /// Text, white on a dark band: in the bottom right corner (the watermark), the bottom left one (the names), the top left one (the notice) or the top right one (paused); <paramref name="opacity"/> 1 is as it is, less
        /// lets what is behind through. Text wider than <paramref name="maxWidth"/> (when given) is wrapped.
        /// </summary>
        private void DrawLabel(Graphics g, string text, LabelPlace place, double opacity, float maxWidth = 0)
        {
            if (opacity <= 0)
                return;

            var format = StringFormat.GenericTypographic; // shared instance, must not be disposed
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var size = maxWidth > 0 ? g.MeasureString(text, _watermarkFont, new SizeF(maxWidth, ClientSize.Height), format) : g.MeasureString(text, _watermarkFont, PointF.Empty, format);
            var pad = _watermarkFont.Size / 3f;
            var margin = ClientSize.Height / 40f;

            var box = place switch
            {
                LabelPlace.BottomRight => new RectangleF(ClientSize.Width - margin - size.Width - pad * 2, ClientSize.Height - margin - size.Height - pad * 2, size.Width + pad * 2, size.Height + pad * 2),
                LabelPlace.BottomLeft => new RectangleF(margin, ClientSize.Height - margin - size.Height - pad * 2, size.Width + pad * 2, size.Height + pad * 2),
                LabelPlace.TopRight => new RectangleF(ClientSize.Width - margin - size.Width - pad * 2, margin, size.Width + pad * 2, size.Height + pad * 2),
                _ => new RectangleF(margin, margin, size.Width + pad * 2, size.Height + pad * 2),
            };

            using var background = new SolidBrush(Color.FromArgb((int)Math.Round(WatermarkBackgroundAlpha * Math.Min(1, opacity)), Color.Black));
            using var ink = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(1, opacity)), Color.White));
            g.FillRectangle(background, box);

            if (maxWidth > 0)
                g.DrawString(text, _watermarkFont, ink, new RectangleF(box.Left + pad, box.Top + pad, maxWidth, size.Height + pad), format); // wrapped where it was measured
            else
                g.DrawString(text, _watermarkFont, ink, box.Left + pad, box.Top + pad, format);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animation.Dispose();
                _noticeTimer.Dispose();
                _videoWatch.Dispose();
                _indexingFont?.Dispose();
                _captionFont?.Dispose();
                if (_videoView is not null)
                    _videoView.MediaPlayer = null;
                if (_videoPlayer is { } player)
                {
                    try { player.Stop(); } catch (Exception ex) when (ex is not OutOfMemoryException) { /* the engine is going away */ }
                    player.Dispose();
                    _videoPlayer = null;
                }
                Frames.Dispose(); // the frames on the screen go with it
                _current = null;
                _outgoing = null;
                _canvas?.Dispose();
                _canvas = null;
                _mixFrom = null;
                _mixTo = null;
                _watermarkFont.Dispose();
                _faceFont.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>A photo on the screen: its frame, and how it moves while it stays (if it does) from the time it came.</summary>
        private sealed class PhotoOnScreen(SlideshowFrame frame, KenBurnsPath? path, IDepthPath? parallax, long startedAt, double motionSeconds)
        {
            public SlideshowFrame Frame { get; } = frame;

            public static double SecondsBetween(long from, long to) => (to - from) / (double)Stopwatch.Frequency;

            private double Progress(long now) => (path is null && parallax is null) || motionSeconds <= 0 ? 1 : Math.Clamp(SecondsBetween(startedAt, now) / motionSeconds, 0, 1);

            /// <summary>Whether it moves at all (it may be done moving).</summary>
            public bool HasMotion => path is not null || parallax is not null;

            /// <summary>Whether it moves by its depth: it is then never drawn as a plain copy of its pixels, not even when it is done moving (it stays as it ended).</summary>
            public bool HasParallax => parallax is not null;

            /// <summary>Whether it is still moving; a photo that has reached the end of its movement stays as it is.</summary>
            public bool IsMoving(long now) => HasMotion && Progress(now) < 1;

            /// <summary>Where the camera of a photo that moves by its depth is at this moment; null for a photo that does not.</summary>
            public ParallaxView? ParallaxAt(long now, double width, double height) => parallax is { } p ? p.At(Progress(now), width, height) : null;

            /// <summary>How it is magnified and where it lies at this moment (offsets are fractions of the picture).</summary>
            public SlideshowLayer MotionAt(long now) => path is { } p ? p.At(Progress(now)) : SlideshowLayer.Plain;
        }
    }
}
