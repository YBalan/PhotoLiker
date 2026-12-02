namespace PhotoLiker.Shared.Tests;

public class FileRetryTests
{
    private static readonly int FileExists = unchecked((int)0x80070050);

    [Fact]
    public void AnActionThatWorks_RunsOnce()
    {
        var runs = 0;

        FileRetry.Run(() => runs++, delayMilliseconds: 1);

        Assert.Equal(1, runs);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void AFailureThatPasses_IsTriedAgain(Type failure)
    {
        var runs = 0;

        FileRetry.Run(() =>
        {
            if (++runs < 3)
                throw (Exception)Activator.CreateInstance(failure)!;
        }, delayMilliseconds: 1);

        Assert.Equal(3, runs);
    }

    [Fact]
    public void AFailureThatStays_IsThrownAfterTheLastAttempt()
    {
        var runs = 0;

        var thrown = Assert.Throws<IOException>(() => FileRetry.Run(() =>
        {
            runs++;
            throw new IOException("the last one " + runs);
        }, attempts: 4, delayMilliseconds: 1));

        Assert.Equal(4, runs);
        Assert.Equal("the last one 4", thrown.Message);
    }

    [Fact]
    public void AFileThatIsThereAlready_IsNotTriedAgain()
    {
        var runs = 0;

        Assert.Throws<IOException>(() => FileRetry.Run(() =>
        {
            runs++;
            throw new IOException("exists", FileExists);
        }, delayMilliseconds: 1));

        Assert.Equal(1, runs);
    }

    [Fact]
    public void AnAnswerOfGiveUp_StopsTheTrying()
    {
        var runs = 0;

        Assert.Throws<IOException>(() => FileRetry.Run(() =>
        {
            runs++;
            throw new IOException("read-only");
        }, delayMilliseconds: 1, giveUp: ex => ex.Message == "read-only"));

        Assert.Equal(1, runs);
    }

    [Fact]
    public void AnotherKindOfFailure_IsNotTriedAgain()
    {
        var runs = 0;

        Assert.Throws<InvalidOperationException>(() => FileRetry.Run(() =>
        {
            runs++;
            throw new InvalidOperationException();
        }, delayMilliseconds: 1));

        Assert.Equal(1, runs);
    }

    [Fact]
    public void TheWaitGrowsWithEveryAttempt()
    {
        var started = DateTime.UtcNow;

        Assert.Throws<IOException>(() => FileRetry.Run(() => throw new IOException(), attempts: 3, delayMilliseconds: 60));

        // waits of 60 ms and 120 ms between three attempts (a timer can be early by a few milliseconds)
        Assert.True(DateTime.UtcNow - started >= TimeSpan.FromMilliseconds(160));
    }

    [Fact]
    public void IsPermanent_IsTheErrorForAFileThatIsThere()
    {
        Assert.True(FileRetry.IsPermanent(new IOException("exists", FileExists)));
        Assert.False(FileRetry.IsPermanent(new IOException("busy")));
        Assert.False(FileRetry.IsPermanent(new UnauthorizedAccessException()));
    }
}
