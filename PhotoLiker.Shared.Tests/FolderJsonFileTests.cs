using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhotoLiker.Shared.Tests;

public class FolderJsonFileTests : IDisposable
{
    private const string FileName = "photo-liker-sample.json";

    public sealed class Sample
    {
        public int Version { get; set; }

        public string? Output { get; set; }

        public string[]? Files { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    // The paths go into the file relative to the folder and come out full again, as the callers of this do with StoredPaths
    private static void Store(Sample sample, string baseFolder)
    {
        sample.Version = 5;
        sample.Output = sample.Output is null ? null : Path.GetRelativePath(baseFolder, sample.Output);
        sample.Files = sample.Files?.Select(f => Path.GetRelativePath(baseFolder, f)).ToArray();
    }

    private static void Resolve(Sample sample, string baseFolder)
    {
        sample.Output = sample.Output is null ? null : Path.GetFullPath(Path.Combine(baseFolder, sample.Output));
        sample.Files = sample.Files?.Select(f => Path.GetFullPath(Path.Combine(baseFolder, f))).ToArray();
    }

    [Fact]
    public void WhatIsSaved_IsLoadedWithFullPathsAgain_AndTheFileHasRelativeOnes()
    {
        var sample = new Sample { Output = _folder.File("out"), Files = [_folder.File("a.jpg"), _folder.File(Path.Combine("sub", "b.jpg"))] };

        Assert.True(FolderJsonFile.TrySave(_folder.Path, FileName, sample, Options, Store, out var error));
        Assert.Null(error);

        var text = File.ReadAllText(_folder.File(FileName));
        Assert.DoesNotContain(_folder.Path.Replace("\\", "\\\\"), text);
        Assert.Contains("a.jpg", text);

        var loaded = FolderJsonFile.TryLoad<Sample>(_folder.Path, FileName, Resolve);
        Assert.NotNull(loaded);
        Assert.Equal(5, loaded.Version);
        Assert.Equal(_folder.File("out"), loaded.Output);
        Assert.Equal([_folder.File("a.jpg"), _folder.File(Path.Combine("sub", "b.jpg"))], loaded.Files!);
    }

    [Fact]
    public void TheObjectThatWasGiven_IsNotChanged()
    {
        var sample = new Sample { Version = 1, Output = _folder.File("out") };

        FolderJsonFile.TrySave(_folder.Path, FileName, sample, Options, Store, out _);

        Assert.Equal(1, sample.Version);
        Assert.Equal(_folder.File("out"), sample.Output);
    }

    [Fact]
    public void NothingIsWrittenForAFolderThatIsNotThere_AndTheErrorSaysSo()
    {
        var gone = Path.Combine(_folder.Path, "gone");

        Assert.False(FolderJsonFile.TrySave(gone, FileName, new Sample(), Options, Store, out var error));

        Assert.Equal($"The folder is not there: {gone}", error);
        Assert.False(Directory.Exists(gone));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankFolder_IsNotThere(string? folder)
    {
        Assert.False(FolderJsonFile.TrySave(folder!, FileName, new Sample(), Options, Store, out var error));
        Assert.NotNull(error);
        Assert.Null(FolderJsonFile.TryLoad<Sample>(folder!, FileName, Resolve));
    }

    [Fact]
    public void AFolderWithoutTheFile_GivesNull()
    {
        Assert.Null(FolderJsonFile.TryLoad<Sample>(_folder.Path, FileName, Resolve));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ this is not json")]
    [InlineData("{\"Version\": \"five\"}")]
    public void AFileThatCanNotBeRead_IsNoFile(string text)
    {
        File.WriteAllText(_folder.File(FileName), text);

        Assert.Null(FolderJsonFile.TryLoad<Sample>(_folder.Path, FileName, Resolve));
    }

    [Fact]
    public void AResolverThatFails_IsNoFile_NotAnException()
    {
        File.WriteAllText(_folder.File(FileName), "{\"Version\": 1}");

        Assert.Null(FolderJsonFile.TryLoad<Sample>(_folder.Path, FileName, (_, _) => throw new ArgumentException("a path with a bad character")));
    }

    [Fact]
    public void AStorerThatFails_IsAnErrorAndLeavesTheOldFile()
    {
        var file = _folder.File(FileName);
        File.WriteAllText(file, "{\"Version\": 1}");

        Assert.False(FolderJsonFile.TrySave(_folder.Path, FileName, new Sample(), Options, (_, _) => throw new ArgumentException("no"), out var error));

        Assert.Equal("no", error);
        Assert.Equal("{\"Version\": 1}", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void ANullIsLeftOutOfTheFile_WhenTheOptionsSayTo()
    {
        FolderJsonFile.TrySave(_folder.Path, FileName, new Sample(), Options, Store, out _);

        var text = File.ReadAllText(_folder.File(FileName));
        Assert.DoesNotContain("Output", text);
        Assert.DoesNotContain("Files", text);
    }
}
