using System.Diagnostics;

namespace EnerjiVeBalikOtomasyonu.Services;

internal enum MiniGameOutcome { NotVisible, ClosedUnverified, TimedOut }
internal sealed record MiniGameResult(MiniGameOutcome Outcome, int ClickAttempts);
internal sealed class TrackerCleanupException(Exception cause)
    : Exception("Mini-oyun yardımcısının kapandığı doğrulanamadı.", cause);

internal interface ITrackerProcess : IDisposable
{
    bool HasExited { get; }
    int ExitCode { get; }
    void Stop();
}

internal sealed class TrackerProcess(Process process) : ITrackerProcess
{
    public bool HasExited => process.HasExited;
    public int ExitCode => process.ExitCode;
    public void Stop()
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            if (!process.WaitForExit(2000))
                throw new InvalidOperationException("Mini-oyun yardımcısı durdurulamadı.");
        }
    }
    public void Dispose() => process.Dispose();
}

/// <summary>
/// Owns one helper for one verified mini-game. Exit code 0 only means the
/// process exited; neither process exit nor window disappearance proves a catch.
/// </summary>
internal sealed class MiniGameSession
{
    internal sealed record Timing(int TimeoutMs = 15000, int PollMs = 60, int ClickCooldownMs = 200,
        int ClosedChecks = 3, int EarlyExitMs = 1500);

    public static async Task<MiniGameResult> RunAsync(
        Func<ITrackerProcess?> startTracker, Func<bool> isOpen, Func<bool> tryClick,
        Action<int, bool> onTrackerExit, CancellationToken ct, Timing? timing = null)
    {
        timing ??= new();
        ct.ThrowIfCancellationRequested();
        if (!isOpen()) return new(MiniGameOutcome.NotVisible, 0);

        ITrackerProcess? tracker = null;
        int clicks = 0;
        int closedChecks = 0;
        var elapsed = Stopwatch.StartNew();
        long lastClickMs = -timing.ClickCooldownMs;
        try
        {
            tracker = startTracker();
            while (elapsed.ElapsedMilliseconds < timing.TimeoutMs)
            {
                ct.ThrowIfCancellationRequested();
                bool open = isOpen();
                if (!open)
                {
                    if (++closedChecks >= timing.ClosedChecks)
                        return new(MiniGameOutcome.ClosedUnverified, clicks);
                }
                else
                {
                    closedChecks = 0;
                }

                if (tracker is not null && tracker.HasExited)
                {
                    int code = tracker.ExitCode;
                    bool failed = code != 0 || (open && elapsed.ElapsedMilliseconds < timing.EarlyExitMs);
                    tracker.Dispose();
                    tracker = null;
                    onTrackerExit(code, failed);
                    // A normal early exit while water is still visible also needs
                    // fallback in THIS attempt. Never start a second helper here.
                }

                if (open && tracker is null && elapsed.ElapsedMilliseconds - lastClickMs >= timing.ClickCooldownMs)
                {
                    if (tryClick())
                    {
                        clicks++;
                        lastClickMs = elapsed.ElapsedMilliseconds;
                    }
                }
                await Task.Delay(timing.PollMs, ct);
            }
            return new(MiniGameOutcome.TimedOut, clicks);
        }
        finally
        {
            if (tracker is not null)
            {
                try { tracker.Stop(); }
                catch (Exception ex) { throw new TrackerCleanupException(ex); }
                finally { tracker.Dispose(); }
            }
        }
    }
}
