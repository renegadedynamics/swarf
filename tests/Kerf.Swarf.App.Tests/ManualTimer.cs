using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Autosave's wait on a clock the test moves by hand: nothing happens until <see cref="Advance"/>, however slow the
/// machine. It behaves as the <see cref="Avalonia.Threading.DispatcherTimer"/> it stands in for: Start while waiting
/// starts the wait again from now, Stop forgets it, and it ticks once each interval while it's left running. A tick runs at once, on
/// the thread that advances the clock (the UI thread in an AvaloniaFact), where the real one runs as a UI job.
/// </summary>
internal sealed class ManualTimer(TimeSpan interval) : IAutosaveTimer
{
    private TimeSpan _now;
    private TimeSpan? _due;

    /// <summary>The real delay: tests move the clock by it, or by a little less, and never wait for it.</summary>
    public ManualTimer() : this(Autosave.Delay)
    {
    }

    public TimeSpan Interval => interval;

    public bool IsEnabled => _due is not null;

    public event Action? Tick;

    public void Start() => _due = _now + interval;

    public void Stop() => _due = null;

    /// <summary>Moves the clock on, ticking for each time the delay passes on the way while the timer is running.</summary>
    public void Advance(TimeSpan by)
    {
        Assert.True(by >= TimeSpan.Zero, "The clock only goes forward.");
        var until = _now + by;
        while (_due is { } due && due <= until)
        {
            _now = due;
            _due = due + interval;
            Tick?.Invoke(); // may stop or restart it
        }

        _now = until;
    }
}
