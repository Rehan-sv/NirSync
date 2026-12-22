namespace NirSync.Core.Services;

/// <summary>
/// Runs one piece of work at a time. Calls made while it is running are merged into a
/// single extra run, so a burst of requests never queues up. Call it from one thread.
/// </summary>
public sealed class CoalescingRunner(Func<Task> work)
{
    private Task _current = Task.CompletedTask;
    private bool _runAgain;

    public Task RunAsync()
    {
        if (!_current.IsCompleted)
        {
            _runAgain = true;
            return _current;
        }
        return _current = RunUntilSettledAsync();
    }

    private async Task RunUntilSettledAsync()
    {
        do
        {
            _runAgain = false;
            await work();
        }
        while (_runAgain);
    }
}
