using Bunit;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class TimeBudgetTests
{
    [Theory]
    [InlineData(null, 1d)]
    [InlineData("", 1d)]
    [InlineData("4", 4d)]
    [InlineData("2.5", 2.5d)]
    [InlineData("0.5", 1d)]          // a factor never makes a bound tighter
    [InlineData("fast", 1d)]
    public void The_factor_comes_from_the_environment_variable(string? value, double expected) =>
        Assert.Equal(expected, TimeBudget.ReadFactor(value));

    [Fact]
    public void The_waits_of_the_component_tests_are_generous()
    {
        Assert.True(BunitContext.DefaultWaitTimeout >= TimeBudget.Of(TimeSpan.FromSeconds(10)), $"DefaultWaitTimeout is {BunitContext.DefaultWaitTimeout}");
    }

    [Fact]
    public void The_growth_check_tells_a_quadratic_step_from_a_linear_one()
    {
        var sink = 0L;
        var linear = TimeBudget.Growth(n =>
        {
            for (var i = 0; i < n * 2_000; i++) sink += i ^ n;
        }, 1_000);
        var quadratic = TimeBudget.Growth(n =>
        {
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j < n; j++) sink += i ^ j;
            }
        }, 1_000);

        Assert.True(linear < TimeBudget.MaxLinearGrowth, $"linear grew {linear:F1} times");
        Assert.True(quadratic > TimeBudget.MaxLinearGrowth, $"quadratic grew {quadratic:F1} times");
        GC.KeepAlive(sink);
    }
}
