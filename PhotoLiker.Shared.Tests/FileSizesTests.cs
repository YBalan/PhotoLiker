using System.Globalization;

namespace PhotoLiker.Shared.Tests;

public class FileSizesTests
{
    [Theory]
    [InlineData(500 * 1024, "500 KB")]
    [InlineData(88_800_000, "84.7 MB")]
    [InlineData(3L << 30, "3 GB")]
    [InlineData(0, "0 KB")]
    [InlineData((1L << 20) - 1, "1024 KB")]
    [InlineData(1L << 20, "1 MB")]
    [InlineData(1L << 30, "1 GB")]
    [InlineData((3L << 30) + (512L << 20), "3.5 GB")]
    public void ASize_IsWrittenInTheUnitThatFits(long bytes, string expected) =>
        Assert.Equal(expected, FileSizes.Text(bytes));

    [Fact]
    public void TheDecimals_AreWrittenWithAPoint_WhateverTheLanguageOfTheComputer()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("uk-UA"); // a comma for the decimals
            Assert.Equal("84.7 MB", FileSizes.Text(88_800_000));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
