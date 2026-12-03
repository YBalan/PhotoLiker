namespace PhotoLikerUI.Tests;

/// <summary>The line under the picture of the player (what is said just now): the picture must not change its size each time the line comes and goes, or it jumps with every sentence.</summary>
[Collection(WindowsCollection.Name)]
public sealed class VideoPlayerCaptionTests
{
    private static Form Window()
    {
        var form = new Form { ClientSize = new Size(640, 420) };
        form.Controls.Add(new VideoPlayerPanel { Dock = DockStyle.Fill });
        return form;
    }

    // The picture is what fills the panel above the line and the bar
    private static Control PictureOf(VideoPlayerPanel panel) => panel.Controls.Cast<Control>().Single(c => c.Dock == DockStyle.Fill);

    [Fact]
    public void WithTheRoomKept_ThePictureStaysTheSameSize_WhileTheCaptionComesAndGoes()
    {
        Ui.Run(Window, async form =>
        {
            var panel = Ui.Controls<VideoPlayerPanel>(form).Single();
            var picture = PictureOf(panel);
            panel.KeepCaptionRoom = true;
            await Task.Delay(100);
            var size = picture.Size;

            foreach (var said in new[] { "Hello there.", null, "Another sentence.", "", "Hello there." })
            {
                panel.SetCaption(said);
                await Task.Delay(60);
                Assert.Equal(size, picture.Size);
            }

            // The line is there for what is said, and empty when nothing is
            panel.SetCaption(null);
            Assert.Equal(string.Empty, Ui.Controls<Label>(panel).Single(l => l.Dock == DockStyle.Bottom && l.Height == 26).Text);
        });
    }

    [Fact]
    public void WithTheRoomNotKept_ThePictureTakesTheRoomOfTheLine_OnlyWhileSomethingIsSaid()
    {
        Ui.Run(Window, async form =>
        {
            var panel = Ui.Controls<VideoPlayerPanel>(form).Single();
            var picture = PictureOf(panel);
            await Task.Delay(100);
            var full = picture.Height;

            // A video with no captions is shown without the line, as it always was
            panel.SetCaption("Hello there.");
            await Task.Delay(100);
            Assert.True(picture.Height < full, "the line takes its room from the picture while it shows something");

            panel.SetCaption(null);
            await Task.Delay(100);
            Assert.Equal(full, picture.Height);

            // Keeping the room when the line is empty, and giving it back
            panel.KeepCaptionRoom = true;
            await Task.Delay(100);
            Assert.True(picture.Height < full);
            panel.KeepCaptionRoom = false;
            await Task.Delay(100);
            Assert.Equal(full, picture.Height);
        });
    }
}
