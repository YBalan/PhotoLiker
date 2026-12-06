namespace PhotoLikerUI.Tests;

/// <summary>The pictures on the buttons of the tools of the lines in Computer voice (see <see cref="AppIcons"/>): drawn at the size asked for, not empty, and seen on a dark button as well as on a light one.</summary>
public sealed class LineToolIconTests
{
    private static readonly (string Name, Func<Bitmap> Icon)[] Icons =
    [
        ("LineAdd", AppIcons.LineAdd),
        ("LineSplit", AppIcons.LineSplit),
        ("LineMerge", AppIcons.LineMerge),
        ("LineDelete", AppIcons.LineDelete),
        ("LineClear", AppIcons.LineClear),
        ("LineUndo", AppIcons.LineUndo),
        ("SubtitlesFile", AppIcons.SubtitlesFile),
        ("SubtitlesFromVideo", AppIcons.SubtitlesFromVideo),
        ("PasteText", AppIcons.PasteText),
        ("LineTimes", AppIcons.LineTimes),
        ("FitToVoice", AppIcons.FitToVoice),
        ("MarkAdd", AppIcons.MarkAdd),
        ("MarkStart", AppIcons.MarkStart),
        ("MarkEnd", AppIcons.MarkEnd),
        ("RecordingsFolder", AppIcons.RecordingsFolder),
        ("PlayFinished", AppIcons.PlayFinished),
    ];

    private static readonly Color DarkButton = Color.FromArgb(51, 51, 55);
    private static readonly Color LightButton = Color.FromArgb(232, 232, 232);

    private static List<Color> Drawn(Bitmap bitmap)
    {
        var drawn = new List<Color>();
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A > 128)
                    drawn.Add(pixel);
            }
        return drawn;
    }

    private static int Distance(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    public void EveryPicture_IsDrawnAtTheSizeAskedFor_AndHasSomethingOnIt(int size)
    {
        foreach (var (name, icon) in Icons)
        {
            using var bitmap = AppIcons.Sized(size, icon);

            Assert.True(bitmap.Width == size && bitmap.Height == size, $"{name} at {size}");
            Assert.True(Drawn(bitmap).Count > size * size / 6, $"{name} at {size} has something on it");
        }
    }

    [Fact]
    public void EveryPicture_ShowsOnADarkButton_AndOnALightOne()
    {
        foreach (var (name, icon) in Icons)
        {
            using var bitmap = icon();
            var drawn = Drawn(bitmap);

            // A part of what is drawn stands out from the button it is on, whichever of the two it is (the pale bars have a blue rim; the red, green and blue are bright enough for the dark one)
            Assert.True(drawn.Count(c => Distance(c, DarkButton) >= 70) >= 25, $"{name} on a dark button");
            Assert.True(drawn.Count(c => Distance(c, LightButton) >= 70) >= 25, $"{name} on a light button");
        }
    }

    [Fact]
    public void EveryPicture_IsDrawnAtTheNormalSizeAgain_AfterOneWasMadeBigger()
    {
        foreach (var (name, icon) in Icons)
        {
            using (AppIcons.Sized(48, icon))
            {
            }

            using var normal = icon();
            Assert.True(normal.Width == 16, name);
        }
    }

    [Fact]
    public void NoTwoPicturesAreAlike()
    {
        var seen = new HashSet<string>();
        foreach (var (name, icon) in Icons)
        {
            using var bitmap = icon();
            using var stream = new MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            Assert.True(seen.Add(Convert.ToBase64String(stream.ToArray())), $"{name} is the same as an earlier picture");
        }
    }
}
