namespace DeskBox.Services.Performance;

/// <summary>
/// Serializes the physical page trim across startup, idle, hidden and explicit
/// cleanup paths. Cache eviction and GC keep their own eligibility rules.
/// </summary>
internal sealed class WorkingSetTrimCoordinator(Func<long> milliseconds)
{
    internal static WorkingSetTrimCoordinator Shared { get; } = new(static () => Environment.TickCount64);
    internal const int CooldownMs = 30_000;
    private readonly object _gate = new();
    private long? _lastSuccess;
    private bool _running;

    internal TimeSpan NextCheck(TimeSpan requested)
    {
        lock (_gate)
        {
            var floor = _running ? TimeSpan.FromSeconds(1) : TimeSpan.FromMilliseconds(RemainingMs());
            return requested > floor ? requested : floor;
        }
    }

    private long RemainingMs() => _lastSuccess is long last
        ? Math.Max(0, CooldownMs - (milliseconds() - last))
        : 0;

    internal bool TryTrim(Func<bool> trim)
    {
        lock (_gate)
        {
            if (_running || RemainingMs() > 0) return false;
            _running = true;
        }

        bool success = false;
        try
        {
            success = trim();
            return success;
        }
        finally
        {
            lock (_gate)
            {
                if (success) _lastSuccess = milliseconds();
                _running = false;
            }
        }
    }
}
