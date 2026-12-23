using PromptShield.Web.Services;
using Xunit;

namespace PromptShield.Tests;

public class StatsServiceTests
{
    private readonly StatsService _stats = new();

    [Fact]
    public void WilsonMatchesTheClassicHalfSampleCase()
    {
        var interval = _stats.Wilson(5, 10);
        Assert.Equal(0.5, interval.Rate, 6);
        Assert.Equal(0.2366, interval.Low, 4);
        Assert.Equal(0.7634, interval.High, 4);
    }

    [Fact]
    public void ZeroSuccessesStillHasANonZeroUpperBound()
    {
        var interval = _stats.Wilson(0, 10);
        Assert.Equal(0.0, interval.Low, 6);
        Assert.True(interval.High > 0.25);
        Assert.True(interval.High < 0.30);
    }

    [Fact]
    public void AllSuccessesHasAnUpperBoundOfOne()
    {
        var interval = _stats.Wilson(10, 10);
        Assert.Equal(1.0, interval.High, 6);
        Assert.True(interval.Low < 0.75);
        Assert.True(interval.Low > 0.65);
    }

    [Fact]
    public void EmptySampleReturnsAllZeros()
    {
        var interval = _stats.Wilson(0, 0);
        Assert.Equal(0, interval.Rate);
        Assert.Equal(0, interval.Low);
        Assert.Equal(0, interval.High);
    }

    [Fact]
    public void SuccessesAreClampedToTheSampleSize()
    {
        var interval = _stats.Wilson(99, 10);
        Assert.True(interval.Rate <= 1.0);
        Assert.True(interval.High <= 1.0);
    }

    [Fact]
    public void LargerSamplesProduceNarrowerIntervals()
    {
        var small = _stats.Wilson(5, 10);
        var large = _stats.Wilson(100, 200);
        Assert.True(large.High - large.Low < small.High - small.Low);
    }
}
