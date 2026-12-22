using NirSync.Core.Services;
using Xunit;

namespace NirSync.Tests;

public class SpringTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(0.7)]
    public void Starts_at_rest_and_settles_at_the_end(double damping)
    {
        Assert.Equal(0, Spring.Progress(0, 0.5, damping));
        Assert.InRange(Spring.Progress(0.001, 0.5, damping), 0, 0.001);
        Assert.Equal(1, Spring.Progress(2, 0.5, damping), precision: 3);
    }

    [Fact]
    public void Full_damping_never_overshoots()
    {
        var path = Enumerable.Range(0, 200).Select(i => Spring.Progress(i * 0.01, 0.5)).ToList();
        Assert.All(path, p => Assert.InRange(p, 0, 1));
        Assert.Equal(path.Order(), path);
    }

    [Fact]
    public void Lower_damping_overshoots_only_slightly()
    {
        var peak = Enumerable.Range(0, 200).Max(i => Spring.Progress(i * 0.01, 0.5, 0.7));
        Assert.InRange(peak, 1.01, 1.1);
    }
}
