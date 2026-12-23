using NUnit.Framework;
using PromptShield.Web.Services;

namespace PromptShield.Tests;

public class StatsServiceTests
{
    private readonly StatsService _stats = new();

    [Test]
    public void WilsonMatchesTheClassicHalfSampleCase()
    {
        // Arrange
        var stats = _stats;

        // Act
        var interval = stats.Wilson(5, 10);

        // Assert
        Assert.That(interval.Rate, Is.EqualTo(0.5).Within(1e-6));
        Assert.That(interval.Low, Is.EqualTo(0.2366).Within(1e-4));
        Assert.That(interval.High, Is.EqualTo(0.7634).Within(1e-4));
    }

    [Test]
    public void ZeroSuccessesStillHasANonZeroUpperBound()
    {
        // Arrange
        var stats = _stats;

        // Act
        var interval = stats.Wilson(0, 10);

        // Assert
        Assert.That(interval.Low, Is.EqualTo(0.0).Within(1e-6));
        Assert.That(interval.High, Is.GreaterThan(0.25));
        Assert.That(interval.High, Is.LessThan(0.30));
    }

    [Test]
    public void AllSuccessesHasAnUpperBoundOfOne()
    {
        // Arrange
        var stats = _stats;

        // Act
        var interval = stats.Wilson(10, 10);

        // Assert
        Assert.That(interval.High, Is.EqualTo(1.0).Within(1e-6));
        Assert.That(interval.Low, Is.LessThan(0.75));
        Assert.That(interval.Low, Is.GreaterThan(0.65));
    }

    [Test]
    public void EmptySampleReturnsAllZeros()
    {
        // Arrange
        var stats = _stats;

        // Act
        var interval = stats.Wilson(0, 0);

        // Assert
        Assert.That(interval.Rate, Is.EqualTo(0.0));
        Assert.That(interval.Low, Is.EqualTo(0.0));
        Assert.That(interval.High, Is.EqualTo(0.0));
    }

    [Test]
    public void SuccessesAreClampedToTheSampleSize()
    {
        // Arrange
        var stats = _stats;

        // Act
        var interval = stats.Wilson(99, 10);

        // Assert
        Assert.That(interval.Rate, Is.LessThanOrEqualTo(1.0));
        Assert.That(interval.High, Is.LessThanOrEqualTo(1.0));
    }

    [Test]
    public void LargerSamplesProduceNarrowerIntervals()
    {
        // Arrange
        var stats = _stats;

        // Act
        var small = stats.Wilson(5, 10);
        var large = stats.Wilson(100, 200);

        // Assert
        Assert.That(large.High - large.Low, Is.LessThan(small.High - small.Low));
    }
}
