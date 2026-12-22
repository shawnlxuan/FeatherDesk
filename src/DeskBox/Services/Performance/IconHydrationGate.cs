namespace DeskBox.Services.Performance;

/// <summary>
/// Shares one asynchronous signal among all icon batches waiting for the
/// same motion to finish. No timer ticks while a window is in transition.
/// </summary>
internal sealed class IconHydrationGate
{
    internal static IconHydrationGate DesktopMotion { get; } = new();
    private readonly object _gate = new();
    private int _depth;
    private TaskCompletionSource? _resume;

    internal bool IsPaused => Volatile.Read(ref _resume) is not null;

    internal void Pause()
    {
        lock (_gate)
        {
            if (_depth++ == 0)
                Volatile.Write(ref _resume, new(TaskCreationOptions.RunContinuationsAsynchronously));
        }
    }

    internal void Resume()
    {
        TaskCompletionSource? resume;
        lock (_gate)
        {
            if (_depth == 0 || --_depth != 0) return;
            resume = _resume;
            Volatile.Write(ref _resume, null);
        }
        resume?.TrySetResult();
    }

    internal Task WaitAsync(CancellationToken cancellationToken) =>
        Volatile.Read(ref _resume)?.Task.WaitAsync(cancellationToken) ?? Task.CompletedTask;
}
