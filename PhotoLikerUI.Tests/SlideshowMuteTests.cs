using PhotoLiker.Core;
using PhotoLiker.Video;
using System.Drawing.Imaging;

namespace PhotoLikerUI.Tests;

/// <summary>
/// Ctrl+M in the slideshow: it turns the sound of the videos off and on without pausing the show, a video that plays without its sound says so over its picture (in the top right corner, under "Paused"
/// when the show is paused too), and the sound of the other programs, which is turned down while a video is heard, comes back when the video is muted. Most of it needs no video engine (the show is
/// given a video in its list, or the screen is given one to show and is looked at before the engine could answer); what the real player does is looked at only where the engine is.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class SlideshowMuteTests : IDisposable
{
    private static readonly Rectangle ScreenBounds = new(0, 0, 640, 360);

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static bool CanPlay => TestFfmpeg.Path is not null && VlcEngine.Find() is not null;

    private string Photo(string name)
    {
        var path = _folder.File(name);
        using var bitmap = new Bitmap(64, 48);
        bitmap.Save(path, ImageFormat.Jpeg);
        return path;
    }

    private static SlideshowVideoOptions Options(bool mute, int lowerOtherAudio = 0, Func<float, IDisposable?>? duck = null) =>
        new(mute, SlideshowVideoPart.FullVideo, lowerOtherAudio, _ => new SlideshowVideoFacts(Found: null, LengthMs: 6_000, Taken: null), duck);

    /// <summary>A show of these files (photos and videos, as the list has them), one by one, with a long time for each photo so that the timer does not move it during a test.</summary>
    private static SlideshowSession Session(IEnumerable<string> files, SlideshowVideoOptions? video = null) =>
        new([.. files.Select(file => new PhotoFile(file, string.Empty))], 0, SlideshowMode.OneByOne, 30, SlideshowWatermark.None, [ScreenBounds], 0, SlideshowEffect.None, video);

    private static void Show(SlideshowSession session, Func<SlideshowScreen, Task> body, int seconds = 120) =>
        Ui.Run(() => new Form(), async host =>
        {
            host.BeginInvoke(() => session.Run(host));
            Assert.True(await Ui.Until(() => session.Screens.Count == 1 && session.Screens[0].HasPhoto, 30000), "the first photo is shown");
            try
            {
                await body(session.Screens[0]);
            }
            finally
            {
                session.HandleKey(Keys.Escape);
            }
        }, seconds);

    private static Label? MutedMark(SlideshowScreen screen) => Ui.Controls<Label>(screen).FirstOrDefault(label => label.Name == SlideshowScreen.MutedName && label.Visible);

    private static Label? PausedMark(SlideshowScreen screen) => Ui.Controls<Label>(screen).FirstOrDefault(label => label.Text == SlideshowStrings.Paused && label.Visible);

    private sealed class Ducked(Action released) : IDisposable
    {
        public void Dispose() => released();
    }

    // ── the key ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CtrlM_TurnsTheSoundOfTheVideosOffAndOn_AndTheShowIsNotPaused(bool mutedAtFirst)
    {
        using var session = Session([Photo("a.jpg"), _folder.File("clip.mp4")], Options(mute: mutedAtFirst)); // the video comes after the photo: it is not played in this test

        Show(session, screen =>
        {
            Assert.Equal(mutedAtFirst, session.VideoMuted); // as the row MuteVideo says

            Assert.True(session.HandleKey(Keys.Control | Keys.M), "the show takes the key");
            Assert.Equal(!mutedAtFirst, session.VideoMuted);
            Assert.False(screen.IsPaused, "it does not pause the show");
            Assert.Equal(mutedAtFirst ? SlideshowStrings.SoundOn : SlideshowStrings.SoundOff, screen.Notice); // the person is told how the sound is now

            session.HandleKey(Keys.Control | Keys.M, repeat: true);
            Assert.Equal(!mutedAtFirst, session.VideoMuted); // a held key counts once

            session.HandleKey(Keys.Control | Keys.M);
            Assert.Equal(mutedAtFirst, session.VideoMuted);
            Assert.False(screen.IsPaused);
            Assert.Equal(mutedAtFirst ? SlideshowStrings.SoundOff : SlideshowStrings.SoundOn, screen.Notice);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void TheMuteButtonOfARemote_MutesTheVideosOnly_ItIsTaken_SoWindowsDoesNotMuteTheComputer_WhileTheVolumeButtonsGoOnToWindows()
    {
        using var session = Session([Photo("a.jpg"), _folder.File("clip.mp4")], Options(mute: false));

        // The commands are given to the session, not sent to the window: should the show ever let a Mute go on to Windows again, a test that sent it would mute the sound of the computer it runs on
        Show(session, async screen =>
        {
            Assert.True(session.HandleKey(Keys.VolumeMute), "the show takes the button: Windows never gets it, so the computer is not muted");
            Assert.True(session.VideoMuted, "the videos are muted");
            Assert.False(screen.IsPaused, "the show is not paused");
            Assert.Equal(SlideshowStrings.SoundOff, screen.Notice);

            Assert.True(session.HandleAppCommand(8)); // the same press, as the application command it can come as too, is taken and is not another press
            Assert.True(session.VideoMuted);

            await Task.Delay(400); // a press that follows that long after is another press
            Assert.True(session.HandleAppCommand(8), "a remote sends it as an application command, and it is taken too");
            Assert.False(session.VideoMuted, "the videos have their sound again");
            Assert.Equal(SlideshowStrings.SoundOn, screen.Notice);

            await Task.Delay(400);
            Assert.True(session.HandleKey(Keys.VolumeMute, repeat: true), "a held button is taken, and counts once");
            Assert.False(session.VideoMuted);

            await Task.Delay(400);
            Assert.False(session.HandleKey(Keys.VolumeUp), "the volume buttons are the computer's");
            Assert.False(session.HandleKey(Keys.VolumeDown));
            Assert.False(session.HandleAppCommand(9));
            Assert.False(session.HandleAppCommand(10));
            Assert.False(session.VideoMuted, "the volume buttons leave the videos as they are");
            Assert.False(screen.IsPaused);
        });
    }

    [Fact]
    public void ForAShowWithoutVideos_TheMuteButtonIsNotTaken_SoItStillMutesTheComputer_AndTheShowSaysNothing()
    {
        using var session = Session([Photo("a.jpg")]);

        Show(session, screen =>
        {
            Assert.False(session.HandleKey(Keys.VolumeMute));
            Assert.False(session.HandleAppCommand(8));
            Assert.Null(session.VideoMuted);
            Assert.Null(screen.Notice); // the computer is muted by Windows, and there is nothing in the show to say about it
            Assert.False(screen.IsPaused);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void ThePlainMKey_IsStillTheCollage_AndCtrlShiftM_IsNotTheShows_SoNeitherMutesTheVideos()
    {
        using var session = Session([Photo("a.jpg"), _folder.File("clip.mp4")], Options(mute: false));

        Show(session, screen =>
        {
            session.HandleKey(Keys.M);
            Assert.False(session.VideoMuted);
            Assert.False(screen.IsPaused, "M changes how the show looks and does not pause it");

            session.HandleKey(Keys.Control | Keys.Shift | Keys.M); // the key of Manuscript in the main window: a key like the others here
            Assert.False(session.VideoMuted);
            Assert.True(screen.IsPaused, "so it pauses");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void ForAShowWithoutVideos_CtrlMChangesNothing_VideoMutedIsUnknown_AndTheShowIsNotPaused()
    {
        using var session = Session([Photo("a.jpg")]);

        Show(session, screen =>
        {
            Assert.Null(session.VideoMuted);
            Assert.True(session.HandleKey(Keys.Control | Keys.M));
            Assert.Null(session.VideoMuted); // there is nothing to mute: the setting is not touched by this show
            Assert.Equal(SlideshowStrings.NoVideosToMute, screen.Notice);
            Assert.False(screen.IsPaused);
            return Task.CompletedTask;
        });
    }

    // ── what is written over the video ──────────────────────────────────────

    [Fact]
    public void AVideoThatPlaysWithoutItsSound_SaysSoInTheTopRightCorner_AndOneWithItsSoundDoesNot()
    {
        using var session = Session([Photo("a.jpg")]);

        // The engine answers on another thread, so nothing below waits: it is all looked at in one turn of the message loop, before the video could be played, or fail to be
        Show(session, screen =>
        {
            VideoSegment[] whole = [new(0, null)];
            var margin = screen.ClientSize.Height / 40;

            screen.ShowVideo(_folder.File("none.mp4"), whole, mute: false, taken: null);
            Assert.Null(MutedMark(screen));
            Assert.False(screen.IsVideoMuted);

            screen.SetMuted(true);
            var mark = MutedMark(screen);
            Assert.NotNull(mark);
            Assert.True(screen.IsVideoMuted);
            Assert.Equal(SlideshowStrings.Muted, mark.Text);
            Assert.True(new Rectangle(Point.Empty, screen.ClientSize).Contains(mark.Bounds), "it is inside the screen");
            Assert.True(mark.Left > screen.ClientSize.Width / 2 && mark.Top < screen.ClientSize.Height / 4, "in the top right corner");
            Assert.InRange(mark.Top, 0, margin + 2);
            Assert.True(mark.Right <= screen.ClientSize.Width - margin + 2, "with the same margin the other labels have");

            screen.SetMuted(false);
            Assert.Null(MutedMark(screen));
            Assert.False(screen.IsVideoMuted);

            screen.SetMuted(true);
            Assert.NotNull(MutedMark(screen));

            screen.StopVideo(); // a photo takes the screen back: a photo has no sound, so nothing is said
            Assert.Null(MutedMark(screen));
            Assert.False(screen.IsVideoMuted);

            screen.ShowVideo(_folder.File("none.mp4"), whole, mute: true, taken: null); // a video that is muted from its first moment says so at once
            Assert.NotNull(MutedMark(screen));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void WhenTheShowIsPausedToo_MutedIsWrittenUnderPaused_AndComesBackUpWhenItGoesOn()
    {
        using var session = Session([Photo("a.jpg")]);

        Show(session, screen =>
        {
            screen.ShowVideo(_folder.File("none.mp4"), [new VideoSegment(0, null)], mute: true, taken: null);
            var alone = MutedMark(screen)!.Top;
            Assert.Null(PausedMark(screen));

            screen.SetPaused(true);
            var paused = PausedMark(screen);
            var muted = MutedMark(screen);
            Assert.NotNull(paused);
            Assert.NotNull(muted);
            Assert.True(muted.Top >= paused.Bottom, $"under Paused, not over it: {muted.Bounds} and {paused.Bounds}");
            Assert.InRange(muted.Right, paused.Right - 2, paused.Right + 2); // one under the other, on the same edge

            screen.SetPaused(false);
            Assert.Null(PausedMark(screen));
            Assert.Equal(alone, MutedMark(screen)!.Top);
            return Task.CompletedTask;
        });
    }

    // ── the real player ─────────────────────────────────────────────────────

    [Fact]
    public void WithTheRealPlayer_CtrlMMutesAndUnmutesTheVideoThatPlays_AndTheOthersSoundComesBackWhenItIsMuted()
    {
        if (!CanPlay) return;

        using var _ = TestFfmpeg.Use();
        var path = TestFfmpeg.MakeMp4WithSilentTrack(_folder.Path, "quiet.mp4", seconds: 6); // a sound track with nothing in it: the player has a sound to turn off, and there is nothing to hear
        var lowered = 0;
        var released = 0;
        using var session = Session([path], Options(mute: true, lowerOtherAudio: 50, duck: _ => { lowered++; return new Ducked(() => released++); }));

        Ui.Run(() => new Form(), async host =>
        {
            host.BeginInvoke(() => session.Run(host));
            // The screen has the video as soon as it is told to show it, but the player is made when the engine has started (the first start of it can take ten seconds): wait for the player
            Assert.True(await Ui.Until(() => session.Screens.Count == 1 && session.Screens[0].PlayerMute is not null, 40000), "the video plays");
            var screen = session.Screens[0];
            try
            {
                Assert.True(screen.IsVideoMuted);
                Assert.NotNull(MutedMark(screen));
                Assert.Equal(0, lowered); // the video is muted: the others are left as they are

                // VLC can tell whether it is muted only on a computer that has a sound output: on one that has none (the machine that runs the tests on GitHub) it says "not muted" whatever it was told.
                // The video was started muted, so a player that does not say so can not be asked, and what it says about its sound is left out below; all the rest is looked at on every machine
                var playerCanTell = await Ui.Until(() => screen.PlayerMute == true, 5000);

                session.HandleKey(Keys.Control | Keys.M); // sound on
                Assert.False(session.VideoMuted);
                Assert.False(screen.IsVideoMuted);
                Assert.Null(MutedMark(screen));
                Assert.Equal(1, lowered); // the others make way for a video that is heard, at once
                Assert.Equal(0, released);
                if (playerCanTell)
                    Assert.True(await Ui.Until(() => screen.PlayerMute == false, 3000), "the player is not muted");

                session.HandleKey(Keys.Control | Keys.M); // sound off
                Assert.True(session.VideoMuted);
                Assert.NotNull(MutedMark(screen));
                Assert.Equal(1, released); // and come back at once
                if (playerCanTell)
                    Assert.True(await Ui.Until(() => screen.PlayerMute == true, 3000), "the player is muted");
                Assert.False(screen.IsPaused, "the show was never paused");
            }
            finally
            {
                session.HandleKey(Keys.Escape);
            }
        }, seconds: 90);
    }
}
