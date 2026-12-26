using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EnerjiVeBalikOtomasyonu.Services;

internal enum EnergyTarget
{
    InventoryArea, Inventory, Hammer, Dealer, OpenShop, ShopTitle, ShopKnife, ShopClose, FullDialog, InventoryKnife,
    ConfirmDialog, OtherBody, InventoryPageOne, InventoryPageTwo
}

internal sealed class EnergyAutomation
{
    private const int PurchaseIntervalMs = 700;
    private const int MaxPurchaseAttempts = 120;
    private readonly ScreenVisionService _vision = new();
    private readonly InputSimulatorService _input = new();
    private readonly IReadOnlyDictionary<EnergyTarget, EnergyPattern> _patterns;
    private readonly DealerViews _dealer;
    private readonly Size _size;
    private readonly Action<string> _status;
    private nint _window;
    private Rectangle _frame;
    private readonly Dictionary<EnergyTarget, Point> _lastAnchors = new();

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    public EnergyAutomation(IReadOnlyDictionary<EnergyTarget, EnergyPattern> patterns,
        DealerViews dealer, Size size, Action<string> status)
    {
        _patterns = patterns;
        _dealer = dealer;
        _size = size;
        _status = status;
    }

    public async Task VerifyAsync(CancellationToken ct)
    {
        await InitializeAsync(ct);
        await RequireAsync(EnergyTarget.Hammer, ct);
        await RequireAsync(EnergyTarget.Dealer, ct);
        _status("Büyülü çekiç ve satıcının gövdesi bulundu.");
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await InitializeAsync(ct);
        if (Find(EnergyTarget.ConfirmDialog, ct) is not null || Find(EnergyTarget.FullDialog, ct) is not null)
            throw new InvalidOperationException("Başlamadan önce açık onay penceresini kapat.");
        if (Find(EnergyTarget.ShopTitle, ct) is not null)
            await CloseShopAsync(ct);

        bool justRefilled = false;
        while (true)
        {
            bool mounted = await ProcessPageAsync(EnergyTarget.InventoryPageOne, mounted: false, ct);
            mounted = await ProcessPageAsync(EnergyTarget.InventoryPageTwo, mounted, ct);
            bool secondHasHammer = Find(EnergyTarget.Hammer, ct) is not null;
            mounted = await ProcessPageAsync(EnergyTarget.InventoryPageOne, mounted, ct);

            if (mounted)
                await ToggleMountAsync("İki envanterde de bıçak kalmadı. İnmek için Ctrl+G gönderiliyor.", ct);
            else if (justRefilled)
                throw new InvalidOperationException("Alıştan sonra I ve II sayfalarında bıçak bulunamadı.");

            await RequireAsync(EnergyTarget.Hammer, ct);
            if (!secondHasHammer)
                throw new InvalidOperationException("Yeni alış için envanter II'de Büyülü Çekiç gerekli.");

            _status("İki envanterde de bıçak kalmadı. Silah Satıcısı aranıyor.");
            await OpenDealerShopAsync(ct);
            _status($"Bıçak satın alınıyor. Sağ tıklar arasında en az {PurchaseIntervalMs} ms var.");
            var full = await BuyUntilFullAsync(ct);
            Click(CalibratedClickPoint(full, EnergyTarget.FullDialog), false, ct);
            await WaitUntilMissingAsync(EnergyTarget.FullDialog, ct);
            await CloseShopAsync(ct);
            justRefilled = true;
        }
    }

    private async Task CloseShopAsync(CancellationToken ct)
    {
        Click(await RequireAsync(EnergyTarget.ShopClose, ct), false, ct);
        await WaitUntilMissingAsync(EnergyTarget.ShopTitle, ct);
    }

    private async Task<bool> ProcessPageAsync(EnergyTarget page, bool mounted, CancellationToken ct)
    {
        string pageName = page == EnergyTarget.InventoryPageOne ? "I" : "II";
        _status($"Envanter {pageName} kontrol ediliyor.");
        await SelectPageAsync(page, ct);

        int processed = 0;
        while (await FindNextKnifeAsync(ct) is Point knife)
        {
            if (processed == 60)
                throw new InvalidOperationException($"Envanter {pageName} için 60 sökme sınırına ulaşıldı.");
            if (!mounted)
            {
                await RequireAsync(EnergyTarget.Hammer, ct);
                await ToggleMountAsync("Binmek için Ctrl+G gönderiliyor.", ct);
                mounted = true;
            }

            var (confirm, appliedKnife) = await ApplyHammerAsync(knife, ct);
            Click(CalibratedClickPoint(confirm, EnergyTarget.ConfirmDialog), false, ct);
            await WaitUntilMissingAsync(EnergyTarget.ConfirmDialog, ct);
            _input.MoveMouse(_frame.Left + 12, _frame.Bottom - 18, 1);
            await Task.Delay(100, ct);
            await WaitUntilMissingAsync(EnergyTarget.InventoryKnife, ct, appliedKnife);
            _status($"Envanter {pageName} için sökülen bıçak: {++processed}");
        }
        return mounted;
    }

    private async Task SelectPageAsync(EnergyTarget page, CancellationToken ct)
    {
        if (Find(page, ct) is not null) return;
        var title = await RequireAsync(EnergyTarget.Inventory, ct);
        var tab = AnchoredArea(page, EnergyTarget.Inventory, title);
        Click(new Point(tab.Left + tab.Width / 2, tab.Top + tab.Height / 2), false, ct);
        _input.MoveMouse(_frame.Left + 12, _frame.Bottom - 18, 1);
        await RequireAsync(page, ct);
    }

    private Task<Point?> FindNextKnifeAsync(CancellationToken ct)
        => WaitForAsync(EnergyTarget.InventoryKnife, ct, timeoutMs: 2800);

    private async Task OpenDealerShopAsync(CancellationToken ct)
    {
        while (true)
        {
            if (Find(EnergyTarget.ConfirmDialog, ct) is not null)
                throw new InvalidOperationException("Sökme onayı açıkken dükkân açılmaz.");
            if (Find(EnergyTarget.ShopTitle, ct) is not null) return;

            if (Find(EnergyTarget.OpenShop, ct) is Point menu)
            {
                Click(menu, false, ct);
                await RequireAsync(EnergyTarget.ShopTitle, ct);
                return;
            }

            if (Find(EnergyTarget.Dealer, ct) is Point dealer)
            {
                _status("Silah Satıcısı bulundu, gövdesine tıklanıyor.");
                _input.MoveMouse(dealer.X, dealer.Y, 1);
                await Task.Delay(80, ct);
                Click(dealer, false, ct);
                if (await WaitForAsync(EnergyTarget.OpenShop, ct, 3000) is not null)
                    continue;
                _status("Satıcıya tıklandı, Marketi aç görünmedi. Tekrar deneniyor.");
            }
            else
                _status("Satıcı gövdesi aranıyor (F6: durdur).");
            await Task.Delay(500, ct);
        }
    }

    private async Task ToggleMountAsync(string status, CancellationToken ct)
    {
        CheckWindow(ct);
        _status(status);
        await _input.SendCtrlGMountDismountAsync(1, ct);
        await Task.Delay(600, ct);
        CheckWindow(ct);
    }

    private async Task<(Point Confirm, Point Knife)> ApplyHammerAsync(Point expectedKnife, CancellationToken ct)
    {
        if (Find(EnergyTarget.ShopTitle, ct) is not null || Find(EnergyTarget.ConfirmDialog, ct) is not null)
            throw new InvalidOperationException("Çekici uygulamadan önce dükkânı ve sökme onayını kapat.");

        var hammer = await RequireAsync(EnergyTarget.Hammer, ct);
        var knife = Find(EnergyTarget.InventoryKnife, ct, expectedKnife)
            ?? await RequireAsync(EnergyTarget.InventoryKnife, ct);
        if (Math.Abs(hammer.X - knife.X) < 8 && Math.Abs(hammer.Y - knife.Y) < 8)
            throw new InvalidOperationException("Çekiç ve bıçak aynı noktada eşleşti. Eşya görsellerini kontrol et.");
        CheckWindow(ct);
        _input.MoveMouse(hammer.X, hammer.Y, 1);
        await Task.Delay(55, ct);
        Click(hammer, false, ct);
        await Task.Delay(115, ct);
        CheckWindow(ct);
        _input.MoveMouse(knife.X, knife.Y, 1);
        await Task.Delay(65, ct);
        Click(knife, false, ct);
        await Task.Delay(80, ct);
        CheckWindow(ct);
        _input.MoveMouse(_frame.Left + 12, _frame.Bottom - 18, 1);
        _status("Çekiç ve bıçağa birer sol tık gönderildi. Sökme onayı bekleniyor.");
        var confirm = await WaitForAsync(EnergyTarget.ConfirmDialog, ct, timeoutMs: 5000)
            ?? throw new InvalidOperationException("Bıçağa sol tık gönderildi ancak sökme onayı bulunamadı.");
        return (confirm, knife);
    }

    private async Task<Point> BuyUntilFullAsync(CancellationToken ct)
    {
        // Use the full dialog as the stop condition; bound attempts if a purchase fails.
        for (int attempt = 0; attempt <= MaxPurchaseAttempts; attempt++)
        {
            var full = Find(EnergyTarget.FullDialog, ct);
            if (full.HasValue) return full.Value;
            if (attempt == MaxPurchaseAttempts) break;
            if (Find(EnergyTarget.ShopTitle, ct) is null)
                throw new InvalidOperationException("Satın alma sırasında dükkân görünmüyor.");
            var knife = Find(EnergyTarget.ShopKnife, ct)
                ?? throw new InvalidOperationException("Dükkândaki bıçak bulunamadı.");
            Click(knife, true, ct);
            await Task.Delay(PurchaseIntervalMs, ct);
        }
        throw new InvalidOperationException($"{MaxPurchaseAttempts} satın alma denemesinde envanter dolu uyarısı gelmedi.");
    }

    private async Task InitializeAsync(CancellationToken ct)
    {
        (_window, _frame, _) = _vision.FindTargetWindow();
        if (_window == 0 || _frame.Size != _size)
            throw new InvalidOperationException("Kalibrasyonla aynı boyuttaki oyun penceresini aç.");
        if (!_input.EnsureForeground(_window))
            throw new InvalidOperationException("Oyun penceresi odaklanamadı.");
        await Task.Delay(350, ct);
        CheckWindow(ct);
    }

    private void CheckWindow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (handle, bounds, _) = _vision.FindTargetWindow();
        if (handle != _window || bounds != _frame || GetForegroundWindow() != _window)
            throw new InvalidOperationException("Oyun odağı veya pencere konumu değişti. İşlem durduruldu.");
    }

    private Point? Find(EnergyTarget target, CancellationToken ct, Point? previousCenter = null)
    {
        CheckWindow(ct);
        if (target == EnergyTarget.Dealer) return _dealer.Find(_frame, ct);
        var pattern = _patterns[target];
        if (target is EnergyTarget.ShopTitle or EnergyTarget.Inventory)
        {
            var hint = _lastAnchors.GetValueOrDefault(target,
                new Point(_frame.Left + pattern.Bounds.X + pattern.Bounds.Width / 2,
                    _frame.Top + pattern.Bounds.Y + pattern.Bounds.Height / 2));
            var nearby = Rectangle.Intersect(_frame, new Rectangle(
                hint.X - pattern.Bounds.Width / 2 - 28, hint.Y - pattern.Bounds.Height / 2 - 28,
                pattern.Bounds.Width + 56, pattern.Bounds.Height + 56));
            var hit = pattern.Find(nearby) ?? pattern.Find(_frame);
            if (hit.HasValue) _lastAnchors[target] = hit.Value;
            return hit;
        }
        if (EnergyCalibration.IsInventoryPage(target))
        {
            if (Find(EnergyTarget.Inventory, ct) is not Point title) return null;
            var tab = AnchoredArea(target, EnergyTarget.Inventory, title);
            tab.Inflate(2, 2);
            tab.Intersect(_frame);
            return pattern.Find(tab, ct, colorTolerance: 14);
        }
        Rectangle area = Rectangle.Inflate(pattern.Bounds, 85, 85);
        if (target is EnergyTarget.Hammer or EnergyTarget.InventoryKnife)
        {
            area = new Rectangle(Point.Empty, _frame.Size);
            if (_patterns.TryGetValue(EnergyTarget.Inventory, out var inventory))
            {
                if (Find(EnergyTarget.Inventory, ct) is not Point title) return null;
                var savedTitle = inventory.Bounds;
                var hammer = _patterns[EnergyTarget.Hammer].Bounds;
                var blade = _patterns.GetValueOrDefault(EnergyTarget.InventoryKnife)?.Bounds ?? hammer;
                var knownItems = Rectangle.Union(hammer, blade);
                area = Rectangle.FromLTRB(Math.Min(knownItems.Left, savedTitle.Left) - 32, savedTitle.Bottom,
                    Math.Max(knownItems.Right + 120, savedTitle.Right + 125),
                    Math.Max(knownItems.Bottom + 320, savedTitle.Bottom + 365));
                area.Offset(title.X - _frame.X - savedTitle.Left - savedTitle.Width / 2,
                    title.Y - _frame.Y - savedTitle.Top - savedTitle.Height / 2);
            }
        }
        if (target is EnergyTarget.ShopKnife or EnergyTarget.ShopClose)
        {
            if (Find(EnergyTarget.ShopTitle, ct) is not Point title) return null;
            var titleBounds = _patterns[EnergyTarget.ShopTitle].Bounds;
            area = Rectangle.Inflate(pattern.Bounds, 8, 8);
            area.Offset(title.X - _frame.X - titleBounds.Left - titleBounds.Width / 2,
                title.Y - _frame.Y - titleBounds.Top - titleBounds.Height / 2);
        }
        area.Intersect(new Rectangle(Point.Empty, _frame.Size));
        area.Offset(_frame.Location);
        if (previousCenter is Point center)
        {
            const int margin = 3;
            var previousSlot = new Rectangle(center.X - pattern.Bounds.Width / 2 - margin,
                center.Y - pattern.Bounds.Height / 2 - margin,
                pattern.Bounds.Width + margin * 2, pattern.Bounds.Height + margin * 2);
            area.Intersect(previousSlot);
        }
        return pattern.Find(area, ct);
    }

    private Rectangle AnchoredArea(EnergyTarget target, EnergyTarget anchor, Point anchorCenter)
    {
        var area = _patterns[target].Bounds;
        var reference = _patterns[anchor].Bounds;
        area.Offset(anchorCenter.X - reference.X - reference.Width / 2,
            anchorCenter.Y - reference.Y - reference.Height / 2);
        return area;
    }

    private async Task<Point> RequireAsync(EnergyTarget target, CancellationToken ct)
        => await WaitForAsync(target, ct, timeoutMs: 4000)
           ?? throw new InvalidOperationException($"Ekranda bulunamadı: {EnergyCalibration.Label(target)}.");

    private async Task<Point?> WaitForAsync(EnergyTarget target, CancellationToken ct, int timeoutMs)
    {
        var timeout = Stopwatch.StartNew();
        do
        {
            if (Find(target, ct) is Point found) return found;
            await Task.Delay(150, ct);
        } while (timeout.ElapsedMilliseconds < timeoutMs);
        return null;
    }

    private async Task WaitUntilMissingAsync(EnergyTarget target, CancellationToken ct,
        Point? previousCenter = null)
    {
        var timeout = Stopwatch.StartNew();
        int misses = 0;
        do
        {
            misses = Find(target, ct, previousCenter) is null ? misses + 1 : 0;
            if (misses == 2) return;
            await Task.Delay(150, ct);
        } while (timeout.ElapsedMilliseconds < 4500);
        throw new InvalidOperationException($"Ekrandan kalkması doğrulanamadı: {EnergyCalibration.Label(target)}.");
    }

    private Point CalibratedClickPoint(Point center, EnergyTarget target)
    {
        var pattern = _patterns[target];
        return new(center.X + pattern.ClickOffset.X, center.Y + pattern.ClickOffset.Y);
    }

    private void Click(Point point, bool right, CancellationToken ct)
    {
        CheckWindow(ct);
        if (!_frame.Contains(point))
            throw new InvalidOperationException("Tıklama noktası oyun penceresinin dışında.");
        _input.MoveMouse(point.X, point.Y, 1);
        CheckWindow(ct);
        if (right) _input.RightClick(point.X, point.Y, 1, 1);
        else _input.LeftClick(point.X, point.Y, 1, 1);
    }
}

internal sealed class EnergyPattern
{
    private readonly (int X, int Y, Color Color)[][] _sampleGroups;
    private readonly (int X, int Y, int Brightness)[]? _brightnessSamples;
    private readonly long _brightnessSum;
    private readonly long _brightnessVariance;
    public Rectangle Bounds { get; }
    public Point ClickOffset { get; }

    public EnergyPattern(Bitmap image, Rectangle bounds, Point clickOffset, bool verifyItemLine = false,
        bool normalizeBrightness = false)
    {
        Bounds = bounds;
        ClickOffset = clickOffset;
        var points = new List<(int X, int Y, Color Color, int Contrast)>();
        int step = verifyItemLine ? 1 : Math.Max(1, (int)Math.Sqrt(image.Width * image.Height / 380.0));
        for (int y = 0; y < image.Height - 1; y += step)
        for (int x = 0; x < image.Width - 1; x += step)
        {
            var color = image.GetPixel(x, y);
            var neighbor = image.GetPixel(x + 1, y);
            var below = image.GetPixel(x, y + 1);
            int diff(Color other) => Math.Abs(other.R - color.R) + Math.Abs(other.G - color.G) + Math.Abs(other.B - color.B);
            points.Add((x, y, color, Math.Max(diff(neighbor), diff(below))));
        }
        var ordered = points.OrderByDescending(p => p.Contrast).ToArray();
        if (ordered.Length < 20 || ordered[9].Contrast < 20)
            throw new ArgumentException("Şablon çok küçük veya ayrıntısız. Yazıyı ya da simgeyi daha belirgin seç.");
        if (verifyItemLine)
        {
            // The generic question and the specific item line must both match.
            var question = ordered.Where(p => p.Y < image.Height / 3).Take(48).ToArray();
            var item = ordered.Where(p => p.Y >= image.Height * 2 / 3).Take(64).ToArray();
            if (question.Length < 20 || item.Length < 20 || question[19].Contrast < 20 || item[19].Contrast < 20)
                throw new ArgumentException("Sökme sorusundan bıçak adı satırına kadar seç; sonuç ve düğmeleri seçime katma.");
            _sampleGroups = [question.Select(p => (p.X, p.Y, p.Color)).ToArray(), item.Select(p => (p.X, p.Y, p.Color)).ToArray()];
        }
        else
        {
            _sampleGroups = [ordered.Take(56).Select(p => (p.X, p.Y, p.Color)).ToArray()];
        }
        if (normalizeBrightness)
        {
            _brightnessSamples = _sampleGroups[0]
                .Select(p => (p.X, p.Y, (int)p.Color.R + 2 * p.Color.G + p.Color.B)).ToArray();
            _brightnessSum = _brightnessSamples.Sum(p => (long)p.Brightness);
            _brightnessVariance = _brightnessSamples.Length * _brightnessSamples.Sum(p => (long)p.Brightness * p.Brightness)
                - _brightnessSum * _brightnessSum;
        }
    }

    public Point? Find(Rectangle area, CancellationToken ct = default, int colorTolerance = 27)
    {
        if (area.Width < Bounds.Width || area.Height < Bounds.Height) return null;
        using var image = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(image))
            g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        return Match(image, area.Location, ct, colorTolerance: colorTolerance);
    }

    internal unsafe Point? Match(Bitmap image, Point origin, CancellationToken ct = default,
        double requiredFraction = .88, int colorTolerance = 27)
    {
        var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var start = (byte*)data.Scan0;
            ct.ThrowIfCancellationRequested();
            for (int y = 0; y <= image.Height - Bounds.Height; y++)
            for (int x = 0; x <= image.Width - Bounds.Width; x++)
            {
                if (x == 0 && (y & 15) == 0) ct.ThrowIfCancellationRequested();
                if (_brightnessSamples is not null)
                {
                    if (MatchesBrightness(start + y * data.Stride + x * 4, data.Stride, _brightnessSamples))
                        return new(origin.X + x + Bounds.Width / 2, origin.Y + y + Bounds.Height / 2);
                    continue;
                }
                bool found = true;
                foreach (var samples in _sampleGroups)
                {
                    int minimum = (int)Math.Ceiling(samples.Length * requiredFraction);
                    int matches = 0;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        var sample = samples[i];
                        var pixel = start + (y + sample.Y) * data.Stride + (x + sample.X) * 4;
                        if (Math.Abs(pixel[2] - sample.Color.R) <= colorTolerance &&
                            Math.Abs(pixel[1] - sample.Color.G) <= colorTolerance &&
                            Math.Abs(pixel[0] - sample.Color.B) <= colorTolerance) matches++;
                        if (matches + samples.Length - i - 1 < minimum) break;
                    }
                    if (matches >= minimum) continue;
                    found = false;
                    break;
                }
                if (found)
                    return new(origin.X + x + Bounds.Width / 2, origin.Y + y + Bounds.Height / 2);
            }
            return null;
        }
        finally { image.UnlockBits(data); }
    }

    private unsafe bool MatchesBrightness(byte* start, int stride, (int X, int Y, int Brightness)[] samples)
    {
        // Newly purchased items flash purple. Compare the icon's relative brightness
        // across the same sample positions so the glow cannot hide the blade.
        long sum = 0, squared = 0, product = 0;
        foreach (var sample in samples)
        {
            var pixel = start + sample.Y * stride + sample.X * 4;
            int brightness = pixel[2] + 2 * pixel[1] + pixel[0];
            sum += brightness;
            squared += brightness * brightness;
            product += brightness * sample.Brightness;
        }
        long variance = samples.Length * squared - sum * sum;
        long covariance = samples.Length * product - _brightnessSum * sum;
        const double minCorrelation = .94;
        return covariance > 0 && variance * 4 >= _brightnessVariance &&
            (double)covariance * covariance >= minCorrelation * minCorrelation * _brightnessVariance * variance;
    }
}
