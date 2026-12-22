using System.Windows.Media;

namespace NirSync.App.Controls;

/// <summary>
/// Calls back once per rendered frame while running. Controls start it only when
/// something is moving, so an idle window costs nothing.
/// </summary>
internal sealed class FrameClock(Action<double> onFrame)
{
    private const double MaxStepSeconds = 0.05;
    private TimeSpan? _last;
    private bool _running;

    public void Start()
    {
        if (_running) return;
        _running = true;
        _last = null;
        CompositionTarget.Rendering += OnRendering;
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_last == now) return; // WPF can raise Rendering twice for one frame
        var step = _last is { } last ? (now - last).TotalSeconds : 1.0 / 60.0;
        _last = now;
        onFrame(Math.Min(step, MaxStepSeconds));
    }
}
