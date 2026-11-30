namespace PhotoLiker.Shared.Tests;

public class AtomicFileTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void TheTextIsWritten_AndNothingIsLeftBesideIt()
    {
        var file = _folder.File("a.txt");

        AtomicFile.Write(file, "hello");

        Assert.Equal("hello", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void AFileThatIsThere_IsReplacedWhole()
    {
        var file = _folder.File("a.txt");
        File.WriteAllText(file, "a much longer text than the new one");

        AtomicFile.Write(file, "new");

        Assert.Equal("new", File.ReadAllText(file));
    }

    [Fact]
    public void AFolderThatIsNotThere_IsMadeOnlyWhenAskedFor()
    {
        var file = Path.Combine(_folder.Path, "sub", "deeper", "a.txt");

        Assert.ThrowsAny<IOException>(() => AtomicFile.Write(file, "x"));
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "sub")));

        AtomicFile.Write(file, "x", createFolder: true);
        Assert.Equal("x", File.ReadAllText(file));
    }

    [Fact]
    public void AWriterThatFails_LeavesTheOldFileAndNoTemporaryOne()
    {
        var file = _folder.File("a.bin");
        File.WriteAllText(file, "old");

        var thrown = Assert.Throws<InvalidOperationException>(() => AtomicFile.Write(file, temporary =>
        {
            File.WriteAllText(temporary, "half of the n");
            throw new InvalidOperationException("the disk is full");
        }));

        Assert.Equal("the disk is full", thrown.Message);
        Assert.Equal("old", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void TheWriter_IsGivenTheNameWithTheSuffixAdded()
    {
        var file = _folder.File("book.epub");
        string? given = null;

        AtomicFile.Write(file, temporary =>
        {
            given = temporary;
            File.WriteAllBytes(temporary, [1, 2, 3]);
        }, suffix: ".part");

        Assert.Equal(file + ".part", given);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(file));
        Assert.False(File.Exists(given));
    }

    [Fact]
    public void ATargetThatCanNotBeReplaced_IsAFailureAndLeavesNothingBehind()
    {
        var file = _folder.File("a.txt");
        Directory.CreateDirectory(file); // a folder where the file should go: no move can put a file there

        Assert.ThrowsAny<Exception>(() => AtomicFile.Write(file, "x"));

        Assert.False(File.Exists(file + AtomicFile.TemporarySuffix));
    }

    [Fact]
    public void TryDelete_RemovesAFile_AndIgnoresOneThatIsNotThere()
    {
        var file = _folder.File("gone.tmp");
        File.WriteAllText(file, "x");

        AtomicFile.TryDelete(file);
        AtomicFile.TryDelete(file);

        Assert.False(File.Exists(file));
    }

    [Fact]
    public void TryDelete_IgnoresAFileThatIsOpen()
    {
        var file = _folder.File("held.tmp");
        using var held = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);

        AtomicFile.TryDelete(file);

        Assert.True(File.Exists(file));
    }
}
