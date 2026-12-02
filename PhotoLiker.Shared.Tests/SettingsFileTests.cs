namespace PhotoLiker.Shared.Tests;

public class SettingsFileTests : IDisposable
{
    public enum Mode { Plain, Fancy }

    public sealed class Sample
    {
        public int Amount { get; set; } = 7;

        public Mode Mode { get; set; } = Mode.Plain;
    }

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static Sample Clamped(Sample sample) => new() { Amount = Math.Clamp(sample.Amount, 0, 10), Mode = sample.Mode };

    [Fact]
    public void WhatIsSaved_IsLoadedAgain_WithTheEnumAsItsName()
    {
        var file = _folder.File("s.json");

        Assert.True(SettingsFile.Save(file, new Sample { Amount = 3, Mode = Mode.Fancy }));

        Assert.Contains("\"Fancy\"", File.ReadAllText(file));
        var loaded = SettingsFile.Load<Sample>(file, Clamped);
        Assert.Equal(3, loaded.Amount);
        Assert.Equal(Mode.Fancy, loaded.Mode);
    }

    [Fact]
    public void AMissingFile_GivesTheDefaults()
    {
        var loaded = SettingsFile.Load<Sample>(_folder.File("none.json"), Clamped);

        Assert.Equal(7, loaded.Amount);
        Assert.Equal(Mode.Plain, loaded.Mode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("{\"Amount\": \"many\"}")]
    [InlineData("{\"Mode\": \"Unknown\"}")]
    [InlineData("null")]
    public void AFileThatIsNotReadable_GivesTheDefaults(string text)
    {
        var file = _folder.File("s.json");
        File.WriteAllText(file, text);

        var loaded = SettingsFile.Load<Sample>(file, Clamped);

        Assert.Equal(7, loaded.Amount);
        Assert.Equal(Mode.Plain, loaded.Mode);
    }

    [Fact]
    public void WhatIsLoaded_GoesThroughTheNormalizer()
    {
        var file = _folder.File("s.json");
        File.WriteAllText(file, "{\"Amount\": 500}");

        Assert.Equal(10, SettingsFile.Load<Sample>(file, Clamped).Amount);
    }

    [Fact]
    public void ASettingsFile_IsMadeWithItsFolder()
    {
        var file = Path.Combine(_folder.Path, "new", "folder", "s.json");

        Assert.True(SettingsFile.Save(file, new Sample()));

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void AFileThatCanNotBeWritten_IsFalse_NotAnException()
    {
        var file = _folder.File("s.json");
        Directory.CreateDirectory(file); // a folder is where the file should be

        Assert.False(SettingsFile.Save(file, new Sample()));
        Assert.False(File.Exists(file + AtomicFile.TemporarySuffix));
    }

    [Fact]
    public void SavingTwice_LeavesOneFile()
    {
        var file = _folder.File("s.json");

        SettingsFile.Save(file, new Sample { Amount = 1 });
        SettingsFile.Save(file, new Sample { Amount = 2 });

        Assert.Equal([file], Directory.GetFiles(_folder.Path));
        Assert.Equal(2, SettingsFile.Load<Sample>(file, Clamped).Amount);
    }
}
