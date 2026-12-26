using System.Diagnostics;
using System.Drawing;
using EnerjiVeBalikOtomasyonu.Services;

if (args.Contains("--tracker-child"))
{
    await Task.Delay(Timeout.Infinite);
    return;
}

if (args.Contains("--inspect-chat") || args.Contains("--prepare-chat"))
{
    var vision = new ScreenVisionService();
    var target = vision.FindTargetWindow();
    Console.WriteLine($"Window: {target.Title} {target.Bounds} handle={target.Handle}");
    if (target.Handle == nint.Zero) return;
    Console.WriteLine($"Measured scale: {vision.RefreshUiScale()}");
    foreach (var name in new[] { "pet.png", "sohbetprotokolu.png", "protokol.png", "sohbet2.png", "bilgi.png", "bilgi2.png", "sohbetAyar.png" })
    {
        var strict = vision.FindUiTemplateStrictMatch(name, target.Bounds);
        var generic = vision.FindTemplateQuick(name, target.Bounds, 28);
        Console.WriteLine($"{name} strict={strict} generic={generic}");
    }
    var title = vision.FindUiTemplateStrict("sohbetprotokolu.png", target.Bounds);
    if (title.HasValue)
    {
        Console.WriteLine($"Tab glyph: {vision.FindChatTabGlyph(new Rectangle(title.Value.X - 200, title.Value.Y + 5, 600, 42))}");
        foreach (double scale in new[] { 1.0, (target.Bounds.Width / 1920.0 + target.Bounds.Height / 1080.0) / 2 })
        {
            var box = new Rectangle(title.Value.X - (int)Math.Round(183 * scale), title.Value.Y + (int)Math.Round(54 * scale),
                (int)Math.Round(689 * scale), (int)Math.Round(93 * scale));
            Console.WriteLine($"Filter box {scale:0.000}: {box} newest={vision.ReadNewestChatLine(box)} bite={vision.FindChatTemplate1To1("oltaya.png", box)}");
        }
    }
    if (args.Contains("--prepare-chat"))
    {
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EnerjiVeBalikOtomasyonu", "state.json");
        var state = System.Text.Json.JsonSerializer.Deserialize<EnerjiVeBalikOtomasyonu.Models.AppState>(File.ReadAllText(config))!;
        var engine = new AutomationEngine(state, (level, message) => Console.WriteLine($"{level}: {message}"), () => { });
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var engineVision = (ScreenVisionService)typeof(AutomationEngine).GetField("_vision", flags)!.GetValue(engine)!;
        engineVision.RefreshUiScale();
        var method = typeof(AutomationEngine).GetMethod("EnsureFilterRegionReadyAsync", flags)!;
        var prep = (Task)method.Invoke(engine, new object[] { target.Bounds, state.TimeSettings.MouseSpeed, true, cts.Token, false })!;
        await prep;
        var prepared = prep.GetType().GetProperty("Result")!.GetValue(prep)!;
        Console.WriteLine($"Preparation result: {prepared}");
        var region = (Rectangle)prepared.GetType().GetProperty("Region")!.GetValue(prepared)!;
        var analyze = typeof(AutomationEngine).GetMethod("AnalyzeChatFishFilter", flags)!;
        Console.WriteLine($"Existing chat row (diagnosis only, no cast authorization): {analyze.Invoke(engine, new object[] { region, target.Bounds })}");
        Console.WriteLine($"Fish reading: {typeof(AutomationEngine).GetField("_lastFishRead", flags)!.GetValue(engine)}");
    }
    return;
}

int passed = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
}
async Task Test(string name, Func<Task> run)
{
    await run();
    Console.WriteLine($"PASS {name}");
    passed++;
}

var fast = new MiniGameSession.Timing(TimeoutMs: 200, PollMs: 2, ClickCooldownMs: 2, EarlyExitMs: 150);

await Test("No helper or clicks when no verified game exists", async () =>
{
    var result = await MiniGameSession.RunAsync(
        () => throw new Exception("Unexpected helper start"), () => false,
        () => throw new Exception("Unexpected click"), (_, _) => { }, CancellationToken.None, fast);
    Check(result.Outcome == MiniGameOutcome.NotVisible && result.ClickAttempts == 0, "False game was accepted");
});

await Test("Exit code zero while water remains invokes fallback in the same attempt", async () =>
{
    bool open = true, failedExit = false;
    int starts = 0;
    var tracker = new FakeTracker { HasExited = true, ExitCode = 0 };
    var result = await MiniGameSession.RunAsync(() => { starts++; return tracker; }, () => open,
        () => { open = false; return true; }, (_, failed) => failedExit = failed, CancellationToken.None, fast);
    Check(failedExit && starts == 1 && tracker.Disposed, "Normal early exit was treated as success or helper was restarted");
    Check(result.Outcome == MiniGameOutcome.ClosedUnverified && result.ClickAttempts == 1,
        "Click attempts were turned into confirmed catches");
});

await Test("First nonzero helper exit also invokes fallback", async () =>
{
    bool open = true, failedExit = false;
    var tracker = new FakeTracker { HasExited = true, ExitCode = 7 };
    var result = await MiniGameSession.RunAsync(() => tracker, () => open,
        () => { open = false; return true; }, (code, failed) => failedExit = code == 7 && failed,
        CancellationToken.None, fast);
    Check(failedExit && result.ClickAttempts == 1 && tracker.Disposed, "First failure did not recover");
});

await Test("Missing helper uses managed fallback", async () =>
{
    bool open = true;
    var result = await MiniGameSession.RunAsync(() => null, () => open,
        () => { open = false; return true; }, (_, _) => { }, CancellationToken.None, fast);
    Check(result.Outcome == MiniGameOutcome.ClosedUnverified && result.ClickAttempts == 1, "Missing helper stalled");
});

await Test("Timeout stops and disposes the owned helper", async () =>
{
    var tracker = new FakeTracker();
    var result = await MiniGameSession.RunAsync(() => tracker, () => true,
        () => throw new Exception("Concurrent managed click"), (_, _) => { }, CancellationToken.None,
        fast with { TimeoutMs = 30 });
    Check(result.Outcome == MiniGameOutcome.TimedOut && result.ClickAttempts == 0, "Timeout was classified as success");
    Check(tracker.Stopped && tracker.Disposed, "Timed-out helper leaked");
});

await Test("Cancellation during monitoring cleans up before returning", async () =>
{
    using var cts = new CancellationTokenSource();
    var tracker = new FakeTracker();
    var run = MiniGameSession.RunAsync(() => tracker, () => true, () => false, (_, _) => { }, cts.Token, fast);
    cts.Cancel();
    try { await run; throw new Exception("Cancellation was swallowed"); }
    catch (OperationCanceledException) { }
    Check(tracker.Stopped && tracker.Disposed, "Cancelled helper leaked");
});

await Test("Observation error still stops the helper", async () =>
{
    int observations = 0;
    var tracker = new FakeTracker();
    try
    {
        await MiniGameSession.RunAsync(() => tracker, () => ++observations < 3 ? true : throw new InvalidDataException(),
            () => false, (_, _) => { }, CancellationToken.None, fast);
        throw new Exception("Observation error was swallowed");
    }
    catch (InvalidDataException) { }
    Check(tracker.Stopped && tracker.Disposed, "Helper leaked after observation error");
});

await Test("Transient missing frame does not complete the game", async () =>
{
    int checks = 0;
    var tracker = new FakeTracker();
    var result = await MiniGameSession.RunAsync(() => tracker, () => ++checks != 3,
        () => false, (_, _) => { }, CancellationToken.None, fast with { TimeoutMs = 30 });
    Check(result.Outcome == MiniGameOutcome.TimedOut, "One missed frame closed the game");
});

await Test("Cleanup failure is fatal and still disposes the process handle", async () =>
{
    var tracker = new FakeTracker { FailStop = true };
    try
    {
        await MiniGameSession.RunAsync(() => tracker, () => true, () => false,
            (_, _) => { }, CancellationToken.None, fast with { TimeoutMs = 10 });
        throw new Exception("Cleanup failure was swallowed");
    }
    catch (TrackerCleanupException) { }
    Check(tracker.Disposed, "Failed cleanup leaked the process handle");
});

await Test("Real child process exits before cancellation returns", async () =>
{
    var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
    if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        psi.ArgumentList.Add(typeof(FakeTracker).Assembly.Location);
    psi.ArgumentList.Add("--tracker-child");
    using var child = Process.Start(psi)!;
    using var cts = new CancellationTokenSource();
    var run = MiniGameSession.RunAsync(() => new TrackerProcess(child), () => true,
        () => false, (_, _) => { }, cts.Token, fast with { TimeoutMs = 3000 });
    int pid = child.Id;
    cts.Cancel();
    try { await run; throw new Exception("Cancellation was swallowed"); }
    catch (OperationCanceledException) { }
    bool alive;
    try { using var probe = Process.GetProcessById(pid); alive = !probe.HasExited; }
    catch (ArgumentException) { alive = false; }
    Check(!alive, "Real tracker process survived cancellation");
});





await Test("Circle uses actual match scale at arbitrary desktop coordinates", () =>
{
    var native = FishingDecisions.CircleRegion(new Point(750, 700), 1.0);
    Check(native == new Rectangle(650, 600, 200, 200), "Native match was shrunk with window size");
    var scaled = FishingDecisions.CircleRegion(new Point(-300, 700), 0.71);
    Check(scaled == new Rectangle(-371, 629, 142, 142), "Actual scaled match was ignored");
    return Task.CompletedTask;
});



await Test("Selective mode never plays untrusted or unconfirmed fish", () =>
{
    foreach (bool trusted in new[] { false, true })
        foreach (bool selected in new[] { false, true })
        {
            Check(FishingDecisions.CanPlayMiniGame(false, trusted, selected) == (trusted && selected),
                "Selective mode fell back to catch-all");
            Check(FishingDecisions.CanPlayMiniGame(true, trusted, selected), "Explicit catch-all was ignored");
        }
    return Task.CompletedTask;
});

await Test("Two mount chords release Control between G presses", async () =>
{
    var events = new List<(ushort Scan, bool Up)>();
    await MountKeySequence.SendAsync((scan, up) => events.Add((scan, up)), 2, CancellationToken.None,
        (_, _) => Task.CompletedTask);
    var downs = events.Select((e, i) => (e, i)).Where(x => x.e == (MountKeySequence.G, false)).ToArray();
    Check(downs.Length == 2, "Ctrl+G did not send exactly two G presses");
    Check(events.Skip(downs[0].i + 1).Take(downs[1].i - downs[0].i - 1)
        .Contains((MountKeySequence.Control, true)), "Control remained held between chords");
    Check(events[^1] == (MountKeySequence.Control, true) && events[^2] == (MountKeySequence.G, true),
        "Keys were not released after the sequence");
});

await Test("Mount sequence cancellation releases both keys", async () =>
{
    using var cts = new CancellationTokenSource();
    var events = new List<(ushort Scan, bool Up)>();
    try
    {
        await MountKeySequence.SendAsync((scan, up) => events.Add((scan, up)), 2, cts.Token,
            (_, token) => { cts.Cancel(); token.ThrowIfCancellationRequested(); return Task.CompletedTask; });
        throw new Exception("Mount cancellation was swallowed");
    }
    catch (OperationCanceledException) { }
    Check(events[^1] == (MountKeySequence.Control, true) && events[^2] == (MountKeySequence.G, true),
        "Cancelled chord left a key down");
});

await Test("SendInput layout and saved filter calibration remain correct", () =>
{
    Check(InputSimulatorService.HardwareInputSize == (IntPtr.Size == 8 ? 40 : 28), "Invalid Windows INPUT structure size");
    Check(Math.Round(689 * FishingDecisions.FilterLayoutScale(new Rectangle(591, 2, 1296, 807))) == 490,
        "Native text scale enlarged the saved filter region");
    return Task.CompletedTask;
});

await Test("Bilgi glyph survives the observed varying gray background", () =>
{
    var vision = new ScreenVisionService();
    using var original = new Bitmap(vision.ResolveAssetPath("bilgi.png"));
    using var fixture = new Bitmap(original.Width, original.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    for (int y = 0; y < original.Height; y++)
        for (int x = 0; x < original.Width; x++)
        {
            var pixel = original.GetPixel(x, y);
            fixture.SetPixel(x, y, pixel.R <= 145 && pixel.G <= 145 && pixel.B <= 145
                ? Color.FromArgb(120, 110, 100) : pixel);
        }
    Check(vision.FindChatTabInBitmap(fixture, "bilgi.png").HasValue,
        "Background change hid the actual Bilgi text");
    return Task.CompletedTask;
});

await Test("Gray backgrounds alone cannot impersonate a Bilgi tab", () =>
{
    var vision = new ScreenVisionService();
    using var fixture = new Bitmap(80, 40, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    using (var graphics = Graphics.FromImage(fixture)) graphics.Clear(Color.FromArgb(120, 110, 100));
    Check(!vision.FindChatTabInBitmap(fixture, "bilgi.png").HasValue, "Plain background matched tab text");
    Check(!vision.FindChatTabInBitmap(fixture, "bilgi2.png").HasValue, "Plain background matched cropped tab text");
    return Task.CompletedTask;
});

await Test("Different chat title fragments resolve to one physical anchor", () =>
{
    var full = FishingDecisions.CanonicalChatTitle(new Point(740, 470), "sohbetprotokolu.png", 1);
    var crop = FishingDecisions.CanonicalChatTitle(new Point(797, 475), "protokol.png", 1);
    Check(full == crop, "Changing the matched fragment shifted the filter by 57 pixels");
    Check(FishingDecisions.CanonicalChatTitle(new Point(797, 475), "sohbet2.png", 1) == full,
        "Second cropped title shifted the drag target");
    return Task.CompletedTask;
});

await Test("Clicked Bilgi tab remains valid despite animated background", () =>
{
    var title = new Point(740, 470);
    var tab = new Point(975, 491);
    Check(FishingDecisions.IsBilgiActivationCurrent(title, tab, title, tab),
        "Stable clicked tab was invalidated by unrelated rendering");
    Check(!FishingDecisions.IsBilgiActivationCurrent(null, null, title, tab),
        "Unclicked tab was treated as selected");
    Check(!FishingDecisions.IsBilgiActivationCurrent(title, tab, new Point(851, 307), new Point(1086, 328)),
        "Moved window retained stale click confirmation");
    return Task.CompletedTask;
});

await Test("Bite freshness ignores moving background and rejects old scrolling rows", () =>
{
    Check(!FishingDecisions.IsFreshBite(2000, 544, "Som_Baligi", 544, "Som_Baligi"), "Old fish was authorized");
    Check(!FishingDecisions.IsFreshBite(2000, 544, "Som_Baligi", 514, "Som_Baligi"), "Old fish scrolling upward was authorized");
    Check(FishingDecisions.IsFreshBite(2000, 514, "Som_Baligi", 544, "Som_Baligi"), "Repeated fish on a new bottom row was lost");
    Check(FishingDecisions.IsFreshBite(2000, 544, "Som_Baligi", 544, "Sudak"), "Different new fish in same row was lost");
    Check(!FishingDecisions.IsFreshBite(200, -1, null, 544, "Sudak"), "Premature stale decision bypassed delay");
    Check(FishingDecisions.IsFreshBite(2000, -1, null, 544, "Sudak"), "First observed bite was lost");
    return Task.CompletedTask;
});

await Test("Multiple clients prefer the active game and retain that target", () =>
{
    nint[] windows = { 1377508, 394460, 393998 };
    Check(FishingDecisions.ChooseGameWindow(windows, 394460, 1377508) == 394460, "First process displaced the active game");
    Check(FishingDecisions.ChooseGameWindow(windows, 999, 394460) == 394460, "Target changed while another app was foreground");
    return Task.CompletedTask;
});

Console.WriteLine($"{passed} stability checks passed. No game input was sent.");

sealed class FakeTracker : ITrackerProcess
{
    public bool HasExited { get; set; }
    public int ExitCode { get; set; }
    public bool Stopped { get; private set; }
    public bool Disposed { get; private set; }
    public bool FailStop { get; set; }
    public void Stop()
    {
        if (FailStop) throw new InvalidOperationException("Synthetic stop failure");
        Stopped = true;
        HasExited = true;
    }
    public void Dispose() => Disposed = true;
}
