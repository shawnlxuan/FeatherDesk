using System.Diagnostics;
using System.Globalization;

namespace DeskBox.Services.Performance;

/// <summary>One opt-in hover sample. A commit is not a presentation timestamp.</summary>
internal sealed class CompactExpansionTrace(long scheduled, int dwellMs)
{
    private static long s_sequence;
    private readonly long _sample = Interlocked.Increment(ref s_sequence);
    private long? _requested;
    private long? _prepared;
    private long? _firstCommit;
    private long? _settled;

    internal void Request(long timestamp) => _requested ??= timestamp;
    internal void Prepared(long timestamp) => _prepared ??= timestamp;
    internal void Commit(long timestamp) => _firstCommit ??= timestamp;
    internal void Settled(long timestamp) => _settled ??= timestamp;

    private double Elapsed(long? timestamp) => timestamp is long end
        ? Stopwatch.GetElapsedTime(scheduled, end).TotalMilliseconds
        : -1;

    internal string Format(long ready, long trimEpoch, int windows) =>
        string.Create(CultureInfo.InvariantCulture,
            $"sample={_sample} dwellMs={dwellMs} requestedMs={Elapsed(_requested):F1} preparedMs={Elapsed(_prepared):F1} firstCommitMs={Elapsed(_firstCommit):F1} settledMs={Elapsed(_settled):F1} readyMs={Elapsed(ready):F1} trimEpoch={trimEpoch} windows={windows}");
}
