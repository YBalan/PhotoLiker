namespace PhotoLiker.Shared.Tests;

public class FileNamesTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void AFreeName_IsKeptAsItIs()
    {
        var path = _folder.File("photo.jpg");

        Assert.Equal(path, FileNames.FirstFree(path));
    }

    [Fact]
    public void ATakenName_GetsTheNumberTwoBeforeTheExtension()
    {
        var path = _folder.File("photo.jpg");
        File.WriteAllText(path, "x");

        Assert.Equal(_folder.File("photo (2).jpg"), FileNames.FirstFree(path));
    }

    [Fact]
    public void TheNumbersAreTriedInOrder_AndAGapIsFilled()
    {
        var path = _folder.File("photo.jpg");
        File.WriteAllText(path, "x");
        File.WriteAllText(_folder.File("photo (2).jpg"), "x");
        File.WriteAllText(_folder.File("photo (3).jpg"), "x");
        File.WriteAllText(_folder.File("photo (5).jpg"), "x");

        Assert.Equal(_folder.File("photo (4).jpg"), FileNames.FirstFree(path));
    }

    [Fact]
    public void ANameWithoutAnExtension_IsNumberedAtTheEnd()
    {
        var path = _folder.File("notes");
        File.WriteAllText(path, "x");

        Assert.Equal(_folder.File("notes (2)"), FileNames.FirstFree(path));
    }

    [Fact]
    public void AFolderOfThatName_DoesNotCountAsAFile()
    {
        var path = _folder.File("photo.jpg");
        Directory.CreateDirectory(path);

        Assert.Equal(path, FileNames.FirstFree(path));
    }
}
