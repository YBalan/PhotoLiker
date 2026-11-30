namespace PhotoLiker.Shared.Tests;

public class TriangleFilterTests
{
    [Theory]
    [InlineData(100, 100)]
    [InlineData(100, 37)]
    [InlineData(4000, 1024)]
    [InlineData(37, 100)]
    [InlineData(5, 1)]
    [InlineData(1, 5)]
    public void EveryOutputPosition_HasWeightsThatAddUpToOne_InsideTheInput(int input, int output)
    {
        var coefficients = TriangleFilter.Coefficients(input, output);

        Assert.Equal(output, coefficients.Length);
        foreach (var (start, weights) in coefficients)
        {
            Assert.InRange(start, 0, input - 1);
            Assert.InRange(start + weights.Length, 1, input);
            Assert.Equal(1.0, weights.Sum(w => (double)w), 4);
            Assert.All(weights, w => Assert.InRange(w, 0f, 1f));
        }
    }

    [Fact]
    public void ThePictureOfTheSameSize_IsTakenPointForPoint()
    {
        var coefficients = TriangleFilter.Coefficients(10, 10);

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(i, coefficients[i].Start);
            Assert.Equal(1f, coefficients[i].Weights[0]); // the point itself, whole
            Assert.All(coefficients[i].Weights.Skip(1), w => Assert.Equal(0f, w)); // and the next one, which is a whole point away, not at all
        }
    }

    [Fact]
    public void ShrinkingByTwo_WidensTheFilterOverThreePoints()
    {
        // the first of two output points of four: centred on 1.0 and two points either side wide, so 0, 1 and 2 are read with the weights .75, .75 and .25 made to add up to one
        var (start, weights) = TriangleFilter.Coefficients(4, 2)[0];

        Assert.Equal(0, start);
        Assert.Equal(3, weights.Length);
        Assert.Equal(0.75 / 1.75, weights[0], 4);
        Assert.Equal(0.75 / 1.75, weights[1], 4);
        Assert.Equal(0.25 / 1.75, weights[2], 4);
    }

    [Fact]
    public void MakingItLarger_BlendsTwoNeighbours()
    {
        var coefficients = TriangleFilter.Coefficients(2, 4);

        Assert.All(coefficients, c => Assert.InRange(c.Weights.Length, 1, 2));
        Assert.Equal(0, coefficients[0].Start);
        Assert.Equal(1, coefficients[3].Start + coefficients[3].Weights.Length - 1);
    }
}
