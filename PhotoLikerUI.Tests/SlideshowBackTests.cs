using LibVLCSharp.Shared;
using PhotoLiker.Core;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoLikerUI.Tests;

/// <summary>
/// Backspace and the Back button of a remote in the slideshow: what was on the screens before, the very photos or video in the order they were shown, also in the random mode, where Left shows the neighbour
/// in the list. The timer is not waited for (its step is called), and no video engine is used: the engine the screens ask for never arrives, so a video stays on the screen until the test ends it. Nothing here
/// depends on how fast the computer is, or on its player, sound device or screen.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class SlideshowBackTests : IDisposable
{
    private static readonly Rectangle ScreenBounds = new(0, 0, 640, 360);
    private static readonly Rectangle SecondScreenBounds = new(640, 0, 640, 360);

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private List<PhotoFile> Photos(int count) => [.. Enumerable.Range(0, count).Select(i => Photo($"photo{i:00}.jpg", i))];

    private PhotoFile Photo(string name, int shade = 0)
    {
        var path = _folder.File(name);
        using var bitmap = new Bitmap(160, 100);
        using (var g = Graphics.FromImage(bitmap))
            g.Clear(Color.FromArgb(40 + shade * 37 % 200, 40 + shade * 59 % 200, 40 + shade * 83 % 200));
        bitmap.Save(path, ImageFormat.Jpeg);
        return new PhotoFile(path, string.Empty);
    }

    private PhotoFile Video(string name = "clip.mp4") => new(_folder.File(name), string.Empty); // there is no such file: no player is made

    private static SlideshowSession Session(List<PhotoFile> items, SlideshowMode mode = SlideshowMode.OneByOne, int screens = 1)
    {
        var session = new SlideshowSession(items, 0, mode, 30, SlideshowWatermark.None, screens == 1 ? [ScreenBounds] : [ScreenBounds, SecondScreenBounds], 0, SlideshowEffect.None,
            new SlideshowVideoOptions(Mute: true, SlideshowVideoPart.FullVideo, 0, _ => new SlideshowVideoFacts(Found: null, LengthMs: 6_000, Taken: null)));
        var never = new TaskCompletionSource<LibVLC>().Task;
        foreach (var screen in session.Screens)
            screen.VideoEngine = () => never;
        return session;
    }

    private static void Show(SlideshowSession session, Func<SlideshowScreen, Task> body) =>
        Ui.Run(() => new Form(), async host =>
        {
            host.BeginInvoke(() => session.Run(host));
            Assert.True(await Ui.Until(() => session.Screens.All(screen => screen.HasPhoto), 30000), "the first photos are shown");
            try
            {
                await body(session.Screens[0]);
            }
            finally
            {
                session.HandleKey(Keys.Escape);
            }
        });

    private static async Task Shows(SlideshowSession session, string? path, string because) =>
        Assert.True(await Ui.Until(() => session.ShownPaths[0] == path && session.LastShownPath == path, 15000), $"{because}: {Path.GetFileName(session.LastShownPath)}, not {Path.GetFileName(path)}");

    /// <summary>The timer's step, and the photo it brought.</summary>
    private static async Task<string> Tick(SlideshowSession session)
    {
        var before = session.ShownPaths[0];
        session.AdvanceByTimer();
        Assert.True(await Ui.Until(() => session.ShownPaths[0] != before, 15000), "the timer changed the photo");
        return session.ShownPaths[0]!;
    }

    [Fact]
    public void Backspace_InTheRandomMode_ShowsExactlyWhatWasShownBefore_LatestFirst_AndPausesTheShow()
    {
        var photos = Photos(12);
        using var session = Session(photos, SlideshowMode.Random);

        Show(session, async screen =>
        {
            var shown = new List<string> { session.ShownPaths[0]! };
            for (var i = 0; i < 7; i++)
                shown.Add(await Tick(session));

            for (var i = shown.Count - 2; i >= 0; i--)
            {
                Assert.True(session.HandleKey(Keys.Back), "the show takes the key");
                await Shows(session, shown[i], $"back to the photo number {i}");
                Assert.Equal(shown[i], screen.CurrentPath);
                Assert.True(screen.IsPaused, "browsing pauses the show, as Left does");
            }

            session.HandleKey(Keys.Back);
            Assert.Equal(SlideshowStrings.NothingBefore, screen.Notice);
            Assert.Equal(shown[0], session.ShownPaths[0]);
        });
    }

    [Fact]
    public void Backspace_IsNotLeft_AndAfterGoingOnItReturnsToThePhotoItWentOnFrom()
    {
        var photos = Photos(5);
        using var session = Session(photos);

        Show(session, async screen =>
        {
            session.HandleKey(Keys.Left); // the neighbour in the list: the last photo
            await Shows(session, photos[4].OriginalFilePath, "Left shows the neighbour");
            session.HandleKey(Keys.Back);
            await Shows(session, photos[0].OriginalFilePath, "Backspace shows what was there before");

            session.HandleKey(Keys.Space);
            await Tick(session);
            await Tick(session);
            await Shows(session, photos[2].OriginalFilePath, "one by one");
            session.HandleKey(Keys.Back);
            await Shows(session, photos[1].OriginalFilePath, "back");

            session.HandleKey(Keys.Space);
            Assert.False(screen.IsPaused);
            await Tick(session);
            await Shows(session, photos[2].OriginalFilePath, "Space goes on from the photo that was gone back to");
            session.HandleKey(Keys.Back);
            await Shows(session, photos[1].OriginalFilePath, "and Backspace returns there");
            session.HandleKey(Keys.Back);
            await Shows(session, photos[0].OriginalFilePath, "and further");
        });
    }

    [Fact]
    public void AHeldBackspace_GoesBackAPhotoAtATime_AndQuickPressesAllCount()
    {
        var photos = Photos(30);
        using var session = Session(photos, SlideshowMode.Random);

        Show(session, async screen =>
        {
            var shown = new List<string> { session.ShownPaths[0]! };
            for (var i = 0; i < 20; i++)
                shown.Add(await Tick(session));

            // Many repeats in one turn of the message loop: no photo can arrive meanwhile, so it stops at the first one that is not ready, and does not run to the start
            for (var i = 0; i < 40; i++)
                session.HandleKey(Keys.Back, repeat: true);
            Assert.True(await Ui.Until(() => !session.IsGoingBack, 15000), "the photo it waits for arrives");
            var at = shown.IndexOf(session.ShownPaths[0]!);
            Assert.InRange(at, shown.Count - 10, shown.Count - 2);

            // Presses of their own are all counted, whether their photos are there yet or not
            session.HandleKey(Keys.Back);
            session.HandleKey(Keys.Back);
            session.HandleKey(Keys.Back);
            await Shows(session, shown[at - 3], "three presses, three photos back");
        });
    }

    [Fact]
    public void Backspace_GoesBackThroughVideosToo_AndAVideoGoneBackToIsFollowedByWhatCameAfterIt()
    {
        var a = Photo("a.jpg", 1);
        var clip = Video();
        var b = Photo("b.jpg", 2);
        var c = Photo("c.jpg", 3);
        using var session = Session([a, clip, b, c]);

        Show(session, async screen =>
        {
            session.AdvanceByTimer(); // the video comes between a and b
            Assert.Equal(clip.OriginalFilePath, session.LastShownPath);
            session.HandleKey(Keys.Back); // while it plays: what was before it
            await Shows(session, a.OriginalFilePath, "the photo before the video");
            Assert.False(screen.IsPlayingVideo);

            session.HandleKey(Keys.Space);
            session.AdvanceByTimer();
            screen.FinishVideoNow();
            await Shows(session, b.OriginalFilePath, "after the video comes b");
            await Tick(session);
            await Shows(session, c.OriginalFilePath, "and c");

            session.HandleKey(Keys.Back);
            await Shows(session, b.OriginalFilePath, "back to b");
            session.HandleKey(Keys.Back);
            Assert.Equal(clip.OriginalFilePath, session.LastShownPath); // the video again
            Assert.True(screen.IsPlayingVideo);
            Assert.True(screen.IsPaused, "paused, as after Left: Space plays it");

            screen.FinishVideoNow();
            await Shows(session, b.OriginalFilePath, "after the video what came after it the first time");

            session.HandleKey(Keys.Back);
            Assert.Equal(clip.OriginalFilePath, session.LastShownPath);
            session.HandleKey(Keys.Back);
            await Shows(session, a.OriginalFilePath, "and from the video further back");
            Assert.False(screen.IsPlayingVideo);
        });
    }

    [Fact]
    public void Right_DuringAVideoThatWasGoneBackTo_SkipsToWhatCameAfterIt()
    {
        var a = Photo("a.jpg", 1);
        var clip = Video();
        var b = Photo("b.jpg", 2);
        using var session = Session([a, clip, b]);

        Show(session, async screen =>
        {
            session.AdvanceByTimer();
            screen.FinishVideoNow();
            await Shows(session, b.OriginalFilePath, "b");

            session.HandleKey(Keys.Back);
            Assert.Equal(clip.OriginalFilePath, session.LastShownPath);
            session.HandleKey(Keys.Right);
            await Shows(session, b.OriginalFilePath, "the video is skipped");
        });
    }

    [Fact]
    public void AVideoTheShowBeganWith_CanBeGoneBackTo()
    {
        var clip = Video();
        var a = Photo("a.jpg", 1);
        var b = Photo("b.jpg", 2);
        using var session = Session([clip, a, b]);

        Show(session, async screen =>
        {
            screen.FinishVideoNow();
            await Shows(session, a.OriginalFilePath, "the photo after the video");
            session.HandleKey(Keys.Back);
            Assert.Equal(clip.OriginalFilePath, session.LastShownPath);
            screen.FinishVideoNow();
            await Shows(session, a.OriginalFilePath, "and on to the photo again");
        });
    }

    [Fact]
    public void AShowOfVideosOnly_GoesBackThroughThem()
    {
        var one = Video("one.mp4");
        var two = Video("two.mp4");
        var three = Video("three.mp4");

        // No window is shown and nothing is waited for
        Ui.Run(() => new Form(), _ =>
        {
            using var session = Session([one, two, three]);
            var screen = session.Screens[0];
            session.Begin();
            screen.FinishVideoNow();
            screen.FinishVideoNow();
            Assert.Equal(three.OriginalFilePath, session.LastShownPath);

            session.HandleKey(Keys.Back);
            Assert.Equal(two.OriginalFilePath, session.LastShownPath);
            session.HandleKey(Keys.Back);
            Assert.Equal(one.OriginalFilePath, session.LastShownPath);
            session.HandleKey(Keys.Back);
            Assert.Equal(SlideshowStrings.NothingBefore, screen.Notice);
            Assert.Equal(one.OriginalFilePath, session.LastShownPath);
            session.HandleKey(Keys.Escape);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void WithTwoScreens_BackspaceBringsBackBothOfThem_AlsoTheOneBesideAVideo()
    {
        var a = Photo("a.jpg", 1);
        var b = Photo("b.jpg", 2);
        var clip = Video();
        var c = Photo("c.jpg", 3);
        var d = Photo("d.jpg", 4);
        using var session = Session([a, b, clip, c, d], screens: 2);
        string?[] Row(params PhotoFile[] row) => [.. row.Select(photo => photo.OriginalFilePath)];

        Show(session, async screen =>
        {
            Assert.Equal(Row(a, b), session.ShownPaths);

            session.AdvanceByTimer();
            screen.FinishVideoNow();
            Assert.True(await Ui.Until(() => session.ShownPaths.SequenceEqual(Row(c, d)), 15000), "the next row");

            session.HandleKey(Keys.Back); // the video, with the second screen as it was beside it
            Assert.True(await Ui.Until(() => session.ShownPaths.SequenceEqual(Row(a, b)), 15000), "the row that was beside the video");
            Assert.Equal(b.OriginalFilePath, session.Screens[1].CurrentPath);

            session.HandleKey(Keys.Back);
            Assert.True(await Ui.Until(() => !screen.IsPlayingVideo && screen.CurrentPath == a.OriginalFilePath, 15000), "the row before the video");
            Assert.Equal(Row(a, b), session.ShownPaths);
        });
    }

    [Fact]
    public void AfterTheCollageWasChanged_BackspaceGoesToThePageThatHasThePhoto_AndNeverToTheOneThatIsShown()
    {
        var photos = Photos(6);
        using var session = Session(photos);

        Show(session, async screen =>
        {
            session.HandleKey(Keys.Right);
            await Shows(session, photos[1].OriginalFilePath, "the second photo");
            session.HandleKey(Keys.D2); // the first two photos are one page now
            Assert.True(await Ui.Until(() => screen.CurrentPath == FrameKeys.PageKey(photos[0].OriginalFilePath, 2), 15000), "the page of two");

            session.HandleKey(Keys.Right);
            Assert.True(await Ui.Until(() => screen.CurrentPath == FrameKeys.PageKey(photos[2].OriginalFilePath, 2), 15000), "the next page");
            session.HandleKey(Keys.Back);
            Assert.True(await Ui.Until(() => screen.CurrentPath == FrameKeys.PageKey(photos[0].OriginalFilePath, 2), 15000), "back to the first page");

            session.HandleKey(Keys.Back); // both photos that were shown before are on this page
            Assert.Equal(SlideshowStrings.NothingBefore, screen.Notice);
            Assert.Equal(FrameKeys.PageKey(photos[0].OriginalFilePath, 2), screen.CurrentPath);
        });
    }

    [Fact]
    public void APhotoThatCanNotBeReadAnyMore_IsPassedOver()
    {
        var photos = Photos(20);
        using var session = Session(photos, SlideshowMode.Random);

        Show(session, async screen =>
        {
            var shown = new List<string> { session.ShownPaths[0]! };
            for (var i = 0; i < 5; i++)
                shown.Add(await Tick(session));

            File.Delete(shown[^2]);
            session.HandleKey(Keys.L); // another look: the photos that are ready are made again, from their files
            session.HandleKey(Keys.Back);
            await Shows(session, shown[^3], "the photo before the one that is gone");
        });
    }

    [Fact]
    public void TheBackButtonOfARemote_GoesBack_AndOnePressThatComesTwoWaysCountsOnce()
    {
        var photos = Photos(6);
        using var session = Session(photos);

        Show(session, async screen =>
        {
            for (var i = 0; i < 4; i++)
                await Tick(session);

            session.BackPressWindow = TimeSpan.FromHours(1); // the two ways of one press come together, however slow the computer is
            Assert.True(session.HandleKey(Keys.BrowserBack), "the show takes the button");
            Assert.True(session.HandleAppCommand(1), "the same press, as the application command it can come as too, is taken");
            await Shows(session, photos[3].OriginalFilePath, "one photo back, not two");
            Assert.True(screen.IsPaused);

            Assert.True(session.HandleAppCommand(1));
            Assert.True(session.HandleAppCommand(1), "two presses that come the same way are two presses, however quick");
            await Shows(session, photos[1].OriginalFilePath, "two photos back");

            session.BackPressWindow = TimeSpan.Zero; // a press that comes the other way later is another press
            Assert.True(session.HandleKey(Keys.BrowserBack));
            await Shows(session, photos[0].OriginalFilePath, "one more");
        });
    }

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [Fact]
    public void BackspaceAndTheBackCommand_ReachTheShowThroughItsWindow()
    {
        const int wmKeyDown = 0x0100;
        var photos = Photos(4);
        using var session = Session(photos);

        Show(session, async screen =>
        {
            await Tick(session);
            await Tick(session);

            PostMessage(screen.Handle, wmKeyDown, (IntPtr)Keys.Back, IntPtr.Zero);
            await Shows(session, photos[1].OriginalFilePath, "Backspace pressed in the window");

            PostMessage(screen.Handle, MediaKeys.WmAppCommand, screen.Handle, (IntPtr)(1 << 16)); // APPCOMMAND_BROWSER_BACKWARD
            await Shows(session, photos[0].OriginalFilePath, "the Back command sent to the window");
        });
    }
}
