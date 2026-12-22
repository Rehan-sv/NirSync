using NirSync.Core.Services;
using Xunit;

namespace NirSync.Tests;

public class CoalescingRunnerTests
{
    [Fact]
    public async Task Calls_during_a_run_are_merged_into_one_more_run()
    {
        var runs = 0;
        var gates = new[] { new TaskCompletionSource(), new TaskCompletionSource() };
        var runner = new CoalescingRunner(() => gates[runs++].Task);

        var first = runner.RunAsync();
        var second = runner.RunAsync();
        var third = runner.RunAsync();
        Assert.Equal(1, runs);

        gates[0].SetResult();
        gates[1].SetResult();
        await Task.WhenAll(first, second, third);

        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task Runs_again_after_the_previous_run_finished()
    {
        var runs = 0;
        var runner = new CoalescingRunner(() => { runs++; return Task.CompletedTask; });

        await runner.RunAsync();
        await runner.RunAsync();

        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task Still_works_after_a_run_failed()
    {
        var runs = 0;
        var runner = new CoalescingRunner(() =>
            ++runs == 1 ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask);

        await Assert.ThrowsAsync<InvalidOperationException>(runner.RunAsync);
        await runner.RunAsync();

        Assert.Equal(2, runs);
    }
}
