using Ballast.Core.Visualization;

namespace Ballast.Core.Tests;

public class SquarifiedLayoutTests
{
    private const double Epsilon = 1e-6;

    [Fact]
    public void SingleItem_FillsBounds()
    {
        var rects = SquarifiedLayout.Layout([1.0], 0, 0, 300, 200);
        Assert.Equal(new TreemapRect(0, 0, 300, 200), rects[0]);
    }

    [Fact]
    public void EmptyInput_ReturnsEmpty()
    {
        Assert.Empty(SquarifiedLayout.Layout([], 0, 0, 300, 200));
    }

    [Fact]
    public void EqualWeights_FormASquareGrid()
    {
        // Four equal weights in a square viewport: the optimal 2×2 grid of squares.
        var rects = SquarifiedLayout.Layout([1, 1, 1, 1], 0, 0, 200, 200);
        Assert.All(rects, r =>
        {
            Assert.Equal(100, r.Width, Epsilon);
            Assert.Equal(100, r.Height, Epsilon);
        });
    }

    [Fact]
    public void Areas_AreProportionalToWeights()
    {
        var rects = SquarifiedLayout.Layout([60, 30, 10], 0, 0, 300, 200);
        var total = rects.Sum(r => r.Width * r.Height);
        Assert.Equal(300 * 200, total, Epsilon);
        Assert.Equal(0.6 * total, rects[0].Width * rects[0].Height, Epsilon);
        Assert.Equal(0.3 * total, rects[1].Width * rects[1].Height, Epsilon);
        Assert.Equal(0.1 * total, rects[2].Width * rects[2].Height, Epsilon);
    }

    [Fact]
    public void ZeroWeights_GetEmptyRects_AndDoNotDistortLayout()
    {
        var rects = SquarifiedLayout.Layout([50, 0, 50], 0, 0, 100, 100);
        Assert.True(rects[1].IsEmpty);
        Assert.Equal(5000, rects[0].Width * rects[0].Height, Epsilon);
        Assert.Equal(5000, rects[2].Width * rects[2].Height, Epsilon);
        Assert.Equal(100 * 100, rects[0].Width * rects[0].Height + rects[2].Width * rects[2].Height, Epsilon);
    }

    [Fact]
    public void AllZeroWeights_YieldEmptyRects()
    {
        var rects = SquarifiedLayout.Layout([0, 0], 0, 0, 100, 100);
        Assert.All(rects, r => Assert.True(r.IsEmpty));
    }

    [Fact]
    public void MixedWeights_CoverBounds_WithoutOverlap_InsideBounds()
    {
        // A skewed, realistic weight distribution.
        double[] weights = [5000, 2500, 1200, 900, 400, 250, 120, 60, 30, 10, 5, 2, 1];
        var rects = SquarifiedLayout.Layout(weights, 10, 20, 800, 600);

        var total = rects.Sum(r => r.Width * r.Height);
        Assert.Equal(800 * 600, total, 1e-3);

        for (var i = 0; i < rects.Length; i++)
        {
            Assert.True(rects[i].X >= 10 - Epsilon, $"tile {i} left of bounds");
            Assert.True(rects[i].Y >= 20 - Epsilon, $"tile {i} above bounds");
            Assert.True(rects[i].Right <= 810 + Epsilon, $"tile {i} right of bounds");
            Assert.True(rects[i].Bottom <= 620 + Epsilon, $"tile {i} below bounds");
            Assert.True(weights[i] <= 0 || rects[i].Width > 0, $"positive weight {i} got an empty rect");
        }

        for (var i = 0; i < rects.Length; i++)
        {
            for (var j = i + 1; j < rects.Length; j++)
            {
                Assert.True(OverlapArea(rects[i], rects[j]) <= Epsilon, $"tiles {i} and {j} overlap");
            }
        }
    }

    [Fact]
    public void AspectRatios_StaysBoundedForTypicalInput()
    {
        double[] weights = [1000, 500, 300, 200, 100, 50, 20, 10];
        var rects = SquarifiedLayout.Layout(weights, 0, 0, 640, 480);
        foreach (var rect in rects)
        {
            var aspect = Math.Max(rect.Width / rect.Height, rect.Height / rect.Width);
            // Squarified keeps ratios low; a hard bound of 6 is generous but catches blowups.
            Assert.True(aspect <= 6, $"aspect {aspect:0.##} exceeds bound");
        }
    }

    private static double OverlapArea(TreemapRect a, TreemapRect b)
    {
        var w = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
        var h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
        return (w <= 0 || h <= 0) ? 0 : w * h;
    }
}
