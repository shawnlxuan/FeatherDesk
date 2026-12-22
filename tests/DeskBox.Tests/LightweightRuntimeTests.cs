using System.Diagnostics;
using System.Numerics;
using DeskBox.Services;
using DeskBox.Services.Performance;

namespace DeskBox.Tests;

public sealed class LightweightRuntimeTests
{
    [Fact]
    public void HoverTimelineKeepsFirstCommitAndSeparatesWaitFromDeferredContent()
    {
        long At(int ms) => Stopwatch.Frequency + Stopwatch.Frequency * ms / 1000;
        var sample = new CompactExpansionTrace(At(0), 150);
        sample.Request(At(153));
        sample.Prepared(At(161));
        Assert.Contains("firstCommitMs=-1.0", sample.Format(At(161), 4, 7));
        sample.Commit(At(168));
        sample.Commit(At(175));
        sample.Settled(At(375));
        string details = sample.Format(At(403), 4, 7);
        Assert.Contains("dwellMs=150 requestedMs=153.0 preparedMs=161.0 firstCommitMs=168.0", details);
        Assert.Contains("settledMs=375.0 readyMs=403.0 trimEpoch=4 windows=7", details);
    }

    [Fact]
    public void SuccessfulTrimSuppressesOtherCallersFromCompletionTime()
    {
        long now = 0;
        var trims = new WorkingSetTrimCoordinator(() => now);
        Assert.True(trims.TryTrim(() =>
        {
            Assert.False(trims.TryTrim(() => throw new Exception("overlap")));
            now += 100;
            return true;
        }));
        now += 2_000;
        Assert.False(trims.TryTrim(() => throw new Exception("second startup trim")));
        Assert.Equal(TimeSpan.FromSeconds(28), trims.NextCheck(TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromMinutes(2), trims.NextCheck(TimeSpan.FromMinutes(2)));
        now += 28_000;
        Assert.True(trims.TryTrim(() => true));
    }

    [Fact]
    public void FailureDoesNotArmTrimCooldownOrStrandOwnership()
    {
        var trims = new WorkingSetTrimCoordinator(() => 0);
        Assert.False(trims.TryTrim(() => false));
        Assert.Throws<InvalidOperationException>(() =>
            trims.TryTrim(() => throw new InvalidOperationException()));
        Assert.True(trims.TryTrim(() => true));
    }

    [Fact]
    public async Task OverlappingTransitionsResumeTogetherAndCancelIndependently()
    {
        var gate = new IconHydrationGate();
        gate.Pause();
        gate.Pause();
        using var cancel = new CancellationTokenSource();
        Task first = gate.WaitAsync(cancel.Token);
        Task second = gate.WaitAsync(CancellationToken.None);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        gate.Resume();
        Assert.False(second.IsCompleted);
        gate.Resume();
        await second.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(gate.IsPaused);
        gate.Resume();
        gate.Pause();
        Assert.True(gate.IsPaused);
        gate.Resume();
        Assert.True(gate.WaitAsync(CancellationToken.None).IsCompletedSuccessfully);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(165)]
    [InlineData(240)]
    public void CapsulePrimingLeavesRoomForInputAndCommit(int hz)
    {
        double frame = 1000d / hz;
        double urgent = WidgetMotionPolicy.PrimeBudgetMs(frame, true);
        Assert.InRange(urgent, 1, frame * .61);
        Assert.InRange(WidgetMotionPolicy.PrimeBudgetMs(frame, false), .5, urgent);
        Assert.Equal(4, WidgetMotionPolicy.PrimeBudgetMs(double.NaN, false));
    }

    [Fact]
    public void VisualSlideRespectsDisplayScaleAndNativeFallback()
    {
        Assert.Equal(new Vector2(-36, 0), WidgetMotionPolicy.ResolveVisualOffset(true, -54, 0, 1.5));
        Assert.Equal(new Vector2(0, 24), WidgetMotionPolicy.ResolveVisualOffset(true, 0, 48, 2));
        Assert.Equal(Vector2.Zero, WidgetMotionPolicy.ResolveVisualOffset(false, 36, 0, 1));
        Assert.Equal(Vector2.Zero, WidgetMotionPolicy.ResolveVisualOffset(true, 380, 0, 1));
        Assert.Equal(Vector2.Zero, WidgetMotionPolicy.ResolveVisualOffset(true, 36, 0, double.NaN));
    }

    [Fact]
    public void FailedClockRegistrationReleasesHydrationAndIdleWaiters()
    {
        var gate = new IconHydrationGate();
        var driver = new WidgetTrayBatchAnimationDriver(
            (_, _) => throw new InvalidOperationException("no clock"),
            _ => 6, _ => [], () => 0,
            scheduleDeadline: (_, _) => throw new Exception("must wait for the frame barrier"),
            hydrationGate: gate);
        var entry = new WidgetTrayBatchAnimationEntry
        {
            WindowHandle = 1, BaseX = 0, BaseY = 0,
            FromOffsetX = 0, FromOffsetY = 0, ToOffsetX = 0, ToOffsetY = 0,
            RefreshRateHz = 165, IsValid = () => true, Completed = () => { }
        };
        Assert.Throws<InvalidOperationException>(() =>
            driver.Start([entry], 220, "Standard", true, startDelayFrames: 1));
        Assert.False(driver.IsRunning);
        Assert.False(gate.IsPaused);
        Assert.True(driver.WaitForIdleAsync().IsCompletedSuccessfully);
    }

    [Fact]
    public async Task CompositionOnlyBatchWakesOnceAndStaleCallbacksCannotFinishANewerRun()
    {
        var gate = new IconHydrationGate();
        var callbacks = new List<Action>();
        int completed = 0;
        bool valid = true;
        var driver = new WidgetTrayBatchAnimationDriver(
            (_, _) => throw new Exception("unexpected frame subscription"),
            _ => throw new Exception("unexpected display query"),
            _ => throw new Exception("unexpected HWND move"),
            () => 0,
            scheduleDeadline: (delay, callback) =>
            {
                Assert.Equal(TimeSpan.FromMilliseconds(240), delay);
                callbacks.Add(callback);
                return new Registration();
            },
            hydrationGate: gate);
        WidgetTrayBatchAnimationEntry Entry(int n) => new()
        {
            WindowHandle = n, BaseX = 0, BaseY = 0,
            FromOffsetX = 0, FromOffsetY = 0, ToOffsetX = 0, ToOffsetY = 0,
            RefreshRateHz = 165, DelayMs = n * 10,
            IsValid = () => n == 1 || valid, Completed = () => completed++
        };
        void Start() => driver.Start([Entry(1), Entry(2)], 220, "Standard", true, 0);
        Start();
        Task old = driver.WaitForIdleAsync();
        Assert.True(gate.IsPaused);
        driver.Cancel();
        Assert.False(gate.IsPaused);
        Assert.True(old.IsCompletedSuccessfully);
        Start();
        callbacks[0]();
        Assert.True(driver.IsRunning);
        Assert.True(gate.IsPaused);
        Assert.Equal(0, completed);
        valid = false;
        callbacks[1]();
        await driver.WaitForIdleAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(gate.IsPaused);
        Assert.Equal(1, completed);
    }

    private sealed class Registration : IDisposable
    {
        public void Dispose() { }
    }
}
