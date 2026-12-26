using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace EnerjiVeBalikOtomasyonu.Services;

/// <summary>
/// Hybrid screen capture and template matching service modeled after _qugFR.Vd_6qheZ6 (0x140ac92a0)
/// and _qugFR.jjUaokmHhz (0x140ac96a0).
/// Combines native ImageSearchDLL.dll P/Invoke with a high-speed LockBits RGB template matcher
/// so template detection works reliably across both native desktop and web/windowed targets.
/// </summary>
public sealed class ScreenVisionService
{
    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumProc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    private nint _targetWindow;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadLibrary(string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern nint GetProcAddress(nint hModule, string procName);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate nint ImageSearchDelegate(int x1, int y1, int x2, int y2, string imagePath);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private sealed class CachedTemplate
    {
        public required int Width { get; init; }
        public required int Height { get; init; }
        public required byte[] BgraBytes { get; init; }
        public required List<(int X, int Y, byte B, byte G, byte R)> AnchorPoints { get; init; }
        public required List<(int X, int Y, byte B, byte G, byte R)> GlyphPixels { get; init; }
    }

    private readonly string _baseDir;
    private readonly ImageSearchDelegate? _nativeImageSearch;
    private readonly string? _func1ExePath;
    private readonly ConcurrentDictionary<string, CachedTemplate?> _templateCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Arayüzün ölçülen şablon ölçeği. Pencere çözünürlüğü tek başına UI ölçeği değildir.
    /// </summary>
    public double UiScale { get; private set; } = 1.0;

    /// <summary>Ölçek eşleştirmede denenen oranlar (1.0 en sonda yedek).</summary>
    private static readonly double[] FallbackScales = { 0.60, 0.65, 0.70, 0.75, 0.80, 0.85, 0.90, 0.95, 1.05, 1.10, 1.15, 1.25 };

    /// <summary>
    /// Görünür arayüz başlığının eşleşme ölçeğini ölçer; bulunamazsa 1.0 kalır.
    /// </summary>
    public double RefreshUiScale()
    {
        // Windowed Metin2 commonly retains 1:1 UI pixels. Use window size only as
        // a search hint; accept a scale only when a real title matches at that scale.
        UiScale = 1.0;
        var (_, bounds, _) = FindTargetWindow();
        foreach (var template in new[] { "envanterText.png", "pet.png", "sohbetprotokolu.png" })
        {
            var match = FindUiTemplateStrictMatch(template, bounds);
            if (match is not null)
            {
                UiScale = match.Scale;
                break;
            }
        }
        return UiScale;
    }

    public ScreenVisionService()
    {
        _baseDir = AppContext.BaseDirectory;
        _nativeImageSearch = TryLoadImageSearchDll();
        _func1ExePath = TryResolveFunc1Exe();
    }

    private IEnumerable<string> GetSearchRoots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] starts = { _baseDir, Directory.GetCurrentDirectory() };

        foreach (var start in starts)
        {
            var dir = new DirectoryInfo(start);
            for (int depth = 0; depth < 5 && dir is not null; depth++, dir = dir.Parent)
            {
                if (seen.Add(dir.FullName))
                    yield return dir.FullName;
            }
        }
    }

    private string? TryResolveFunc1Exe()
    {
        foreach (var root in GetSearchRoots())
        {
            var path = Path.Combine(root, "data", "func", "func1.exe");
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private ImageSearchDelegate? TryLoadImageSearchDll()
    {
        try
        {
            foreach (var root in GetSearchRoots())
            {
                string[] candidates =
                {
                    Path.Combine(root, "data", "dll", "imagesearchdll.dll"),
                    Path.Combine(root, "images", "ImageSearchDLL.dll")
                };

                foreach (var path in candidates)
                {
                    if (!File.Exists(path))
                        continue;

                    var hMod = LoadLibrary(path);
                    if (hMod == nint.Zero)
                        continue;

                    var proc = GetProcAddress(hMod, "ImageSearch");
                    if (proc != nint.Zero)
                    {
                        return Marshal.GetDelegateForFunctionPointer<ImageSearchDelegate>(proc);
                    }
                }
            }
        }
        catch
        {
            // Fallback to managed LockBits matcher
        }

        return null;
    }

    public Rectangle GetFullScreenBounds()
        => SystemInformation.VirtualScreen;

    public string ResolveAssetPath(string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized) && File.Exists(normalized))
            return normalized;

        foreach (var root in GetSearchRoots())
        {
            var candidate1 = Path.Combine(root, normalized);
            if (File.Exists(candidate1))
                return candidate1;

            var candidate2 = Path.Combine(root, "images", normalized);
            if (File.Exists(candidate2))
                return candidate2;
        }

        return Path.Combine(_baseDir, "images", normalized);
    }

    /// <summary>
    /// Locates the target game/test window (or falls back to full screen bounds).
    /// </summary>
    public (nint Handle, Rectangle Bounds, string Title) FindTargetWindow()
    {
        var candidates = new List<(nint Handle, Rectangle Bounds, string Title)>();
        bool TryAdd(nint handle, string title)
        {
            if (handle == nint.Zero || !IsWindowVisible(handle) || IsIconic(handle) ||
                !GetWindowRect(handle, out var rect)) return false;
            var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            if (bounds.Width <= 200 || bounds.Height <= 200) return false;
            if (candidates.All(c => c.Handle != handle)) candidates.Add((handle, bounds, title));
            return true;
        }
        foreach (var name in new[] { "metin2client", "metin2", "m2client" })
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try { TryAdd(process.MainWindowHandle, process.MainWindowTitle); }
                    catch (InvalidOperationException) { }
                }
            }
        if (candidates.Count == 0)
            EnumWindows((handle, _) =>
            {
                var title = new StringBuilder(256);
                GetWindowText(handle, title, title.Capacity);
                if (title.ToString().Contains("Metin2", StringComparison.OrdinalIgnoreCase))
                    TryAdd(handle, title.ToString());
                return true;
            }, nint.Zero);
        if (candidates.Count == 0)
            return (nint.Zero, GetFullScreenBounds(), "Oyun bulunamadı");
        var selectedHandle = FishingDecisions.ChooseGameWindow(candidates.Select(c => c.Handle).ToArray(),
            GetForegroundWindow(), _targetWindow);
        _targetWindow = selectedHandle;
        return candidates.First(c => c.Handle == selectedHandle);
    }

    /// <summary>
    /// Searches for a template image within the specified screen region (or full screen (0,0,1920,1080) like _qugFR.Vd_6qheZ6).
    /// 1. Native ImageSearchDLL.dll ("*tolerance path") - parses 3-part ("1|x|y") or 5-part ("1|x|y|w|h") output like _qugFR.jjUaokmHhz.
    /// 2. Fast managed LockBits template matching fallback.
    /// 3. Native data\func\func1.exe fallback like _qugFR.LVSYPbHCclnQ.
    /// Returns the center (X, Y) of the matched template on screen.
    /// </summary>
    public Point? FindTemplate(string relativePath, Rectangle? searchRegion = null, int tolerance = 32, bool useFunc1Fallback = false)
    {
        var fullPath = ResolveAssetPath(relativePath);
        if (!File.Exists(fullPath))
            return null;

        var screenBounds = GetFullScreenBounds();
        var region = searchRegion ?? screenBounds;
        region = Rectangle.Intersect(region, screenBounds);
        if (region.Width <= 4 || region.Height <= 4)
            region = screenBounds;

        var tpl = _templateCache.GetOrAdd(fullPath, p => LoadTemplateIntoCache(p, 1.0));
        int halfW = (tpl?.Width ?? 14) / 2;
        int halfH = (tpl?.Height ?? 13) / 2;

        // 1. Try native ImageSearchDLL.dll (exact match to _qugFR.Vd_6qheZ6 @ 0x140ac92a0 & _qugFR.jjUaokmHhz @ 0x140ac96a0)
        if (_nativeImageSearch is not null)
        {
            try
            {
                int nativeTol = Math.Clamp(tolerance, 15, 55);
                var query = $"*{nativeTol} {fullPath}";
                var ptr = _nativeImageSearch(region.Left, region.Top, region.Right, region.Bottom, query);
                if (ptr != nint.Zero)
                {
                    var raw = Marshal.PtrToStringAnsi(ptr)?.Trim();
                    if (!string.IsNullOrWhiteSpace(raw) && raw.StartsWith("1|", StringComparison.Ordinal))
                    {
                        var parts = raw.Split('|');
                        if (parts.Length >= 3 &&
                            int.TryParse(parts[1].Trim(), out var x) &&
                            int.TryParse(parts[2].Trim(), out var y) &&
                            (x > 0 || y > 0))
                        {
                            if (parts.Length >= 5 &&
                                int.TryParse(parts[3].Trim(), out var w) &&
                                int.TryParse(parts[4].Trim(), out var h) &&
                                w > 0 && h > 0)
                            {
                                return new Point(x + (w / 2), y + (h / 2));
                            }

                            return new Point(x + halfW, y + halfH);
                        }
                    }
                }
            }
            catch
            {
                // Continue to LockBits fallback
            }
        }

        // 2. Strict managed LockBits template matching fallback (1:1)
        var managedPt = FindTemplateManaged(fullPath, region, Math.Clamp(tolerance, 12, 30), 1.0);
        if (managedPt.HasValue)
            return managedPt.Value;

        // 2b. Ölçekli eşleştirme. Metin2 arayüzü pencereyle ölçeklenir; 1296x807 gibi
        //     küçük pencerelerde 1:1 eşleşme imkânsızdır. Önce tahmin edilen ölçek,
        //     sonra yakın oranlar denenir.
        foreach (var scale in GetScaleCandidates())
        {
            var scaledPt = FindTemplateManaged(fullPath, region, Math.Clamp(tolerance, 12, 34), scale);
            if (scaledPt.HasValue)
            {
                LastMatchScale = scale;
                return scaledPt.Value;
            }
        }

        // 3. Optional native func1.exe fallback (_qugFR.LVSYPbHCclnQ @ 0x140aca180)
        if (useFunc1Fallback && _func1ExePath is not null)
        {
            var func1Pt = TryRunFunc1Search(region.Left, region.Top, region.Right, region.Bottom, fullPath, Math.Clamp(tolerance, 15, 45), halfW, halfH);
            if (func1Pt.HasValue)
                return func1Pt.Value;
        }

        return null;
    }

    /// <summary>Son başarılı eşleşmede kullanılan ölçek (mini-oyun çemberi boyutu için).</summary>
    public double LastMatchScale { get; private set; } = 1.0;

    /// <summary>
    /// Hızlı şablon araması: yalnızca 1:1 + ölçülen arayüz ölçeğinin yakın
    /// komşuları denenir (14 ölçekli tam kaskad yok, func1 yedeği yok).
    /// Yüksek frekanslı yoklamalar için (P/L görünürlük, mini-oyun kapanış
    /// kontrolü) — tam kaskad, yoklama başına saniyeler alıyordu.
    /// </summary>
    public Point? FindTemplateQuick(string relativePath, Rectangle? searchRegion = null, int tolerance = 32)
    {
        var fullPath = ResolveAssetPath(relativePath);
        if (!File.Exists(fullPath))
            return null;

        var screenBounds = GetFullScreenBounds();
        var region = searchRegion ?? screenBounds;
        region = Rectangle.Intersect(region, screenBounds);
        if (region.Width <= 4 || region.Height <= 4)
            region = screenBounds;

        // 1. Native ImageSearchDLL (1:1) — ucuz, ölçek 1.0 ise anında sonuç verir.
        if (_nativeImageSearch is not null)
        {
            try
            {
                int nativeTol = Math.Clamp(tolerance, 15, 55);
                var query = $"*{nativeTol} {fullPath}";
                var ptr = _nativeImageSearch(region.Left, region.Top, region.Right, region.Bottom, query);
                if (ptr != nint.Zero)
                {
                    var raw = Marshal.PtrToStringAnsi(ptr)?.Trim();
                    if (!string.IsNullOrWhiteSpace(raw) && raw.StartsWith("1|", StringComparison.Ordinal))
                    {
                        var parts = raw.Split('|');
                        if (parts.Length >= 3 &&
                            int.TryParse(parts[1].Trim(), out var x) &&
                            int.TryParse(parts[2].Trim(), out var y) &&
                            (x > 0 || y > 0))
                        {
                            var tpl = _templateCache.GetOrAdd(fullPath, p => LoadTemplateIntoCache(p, 1.0));
                            return new Point(x + (tpl?.Width ?? 14) / 2, y + (tpl?.Height ?? 13) / 2);
                        }
                    }
                }
            }
            catch { }
        }

        // 2. Managed 1:1 + ölçülen ölçek komşuları (UiScale pencereden hesaplandığı
        //    için güvenilirdir; ±0.06 payı yeterlidir).
        var managedPt = FindTemplateManaged(fullPath, region, Math.Clamp(tolerance, 12, 30), 1.0);
        if (managedPt.HasValue)
            return managedPt.Value;

        foreach (var scale in GetQuickScaleCandidates())
        {
            var scaledPt = FindTemplateManaged(fullPath, region, Math.Clamp(tolerance, 12, 34), scale);
            if (scaledPt.HasValue)
            {
                LastMatchScale = scale;
                return scaledPt.Value;
            }
        }

        return null;
    }

    /// <summary><see cref="FindTemplateQuick"/> ile aynı, birden çok şablon sırayla denenir.</summary>
    public (string MatchedTemplate, Point Location)? FindAnyTemplateQuick(
        IEnumerable<string> relativePaths, Rectangle? searchRegion = null, int tolerance = 32)
    {
        foreach (var path in relativePaths)
        {
            var pt = FindTemplateQuick(path, searchRegion, tolerance);
            if (pt.HasValue)
                return (path, pt.Value);
        }
        return null;
    }

    /// <summary>Hızlı aramada denenen ölçekler: UiScale ± 0.03 / ± 0.06.</summary>
    private IEnumerable<double> GetQuickScaleCandidates()
    {
        var seen = new HashSet<double> { 1.0 };
        var measured = UiScale;
        foreach (var delta in new[] { 0.0, -0.03, 0.03, -0.06, 0.06 })
        {
            var s = Math.Round(measured + delta, 3);
            if (s > 0.4 && s < 1.7 && seen.Add(s))
                yield return s;
        }
    }

    /// <summary>
    /// Denenecek ölçek listesi: önce ölçülen arayüz ölçeği ve yakın komşuları,
    /// sonra genel yedek oranlar. 1.0 zaten denendiği için listede yok.
    /// </summary>
    private IEnumerable<double> GetScaleCandidates()
    {
        var seen = new HashSet<double> { 1.0 };
        var measured = UiScale;

        foreach (var delta in new[] { 0.0, -0.03, 0.03, -0.06, 0.06, -0.10, 0.10 })
        {
            var s = Math.Round(measured + delta, 3);
            if (s > 0.4 && s < 1.7 && seen.Add(s))
                yield return s;
        }

        foreach (var s in FallbackScales)
        {
            if (seen.Add(s))
                yield return s;
        }
    }

    private Point? TryRunFunc1Search(int x1, int y1, int x2, int y2, string fullPath, int tolerance, int halfW, int halfH)
    {
        if (_func1ExePath is null)
            return null;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _func1ExePath,
                Arguments = $"{x1} {y1} {x2} {y2} \"{fullPath}\" {Math.Clamp(tolerance, 10, 60)}",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(_func1ExePath) ?? _baseDir
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return null;

            string output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(350);

            if (!string.IsNullOrWhiteSpace(output) && output.Contains('|'))
            {
                var parts = output.Split('|');
                if (parts.Length >= 2 &&
                    int.TryParse(parts[0].Trim(), out var x) &&
                    int.TryParse(parts[1].Trim(), out var y) &&
                    (x > 0 || y > 0))
                {
                    return new Point(x + halfW, y + halfH);
                }
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    /// <summary>
    /// Diagnostic helper: reports where each supplied template matches on the current
    /// screen. Used by <c>/agent/debug/scan</c> so filter-region calibration is based on
    /// measured positions instead of guesses.
    /// </summary>
    public List<(string Template, Point Location)> ScanTemplates(
        IEnumerable<string> relativePaths,
        Rectangle? searchRegion = null,
        int tolerance = 32)
    {
        var results = new List<(string Template, Point Location)>();
        foreach (var path in relativePaths)
        {
            var pt = FindTemplate(path, searchRegion, tolerance);
            if (pt.HasValue)
                results.Add((path, pt.Value));
        }
        return results;
    }

    /// <summary>
    /// Saves a PNG snapshot of the current screen (or the given region) for diagnosis.
    /// Returns the written path, or null when capture failed.
    /// </summary>
    public string? CaptureScreenshot(string filePath, Rectangle? region = null)
    {
        try
        {
            var r = region ?? GetFullScreenBounds();
            using var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
            }

            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            bmp.Save(filePath, ImageFormat.Png);
            return filePath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Verilen şablon grupları içinde bölgedeki <b>en iyi skorlu</b> eşleşmeyi bulur.
    /// Balık ismi okurken kullanılır: düşük skorlu (bulanık) eşleşmeler elenir,
    /// böylece "minik balık" yerine "aynalı sazan" gibi yanlış okumalar önlenir.
    /// </summary>
    /// <param name="preferBottom">
    /// true ise eşit skor eşiğini geçen eşleşmelerden <b>en alttaki</b> (en yeni sohbet
    /// satırı) seçilir. Sohbet bölgesi 2+ satır gösterdiğinde eski satırdaki balık
    /// adının okunmasını (stale read) engeller.
    /// </param>
    public (string Key, Point Location, double Score, string Template)? FindBestScored(
        IEnumerable<(string Key, string[] Templates)> candidates,
        Rectangle region,
        int tolerance,
        double minScore,
        bool preferBottom = false)
    {
        (string Key, Point Location, double Score, string Template)? best = null;

        foreach (var (key, templates) in candidates)
        {
            foreach (var rel in templates)
            {
                var fullPath = ResolveAssetPath(rel);
                if (!File.Exists(fullPath))
                    continue;

                foreach (var scale in new[] { UiScale }.Concat(GetScaleCandidates()))
                {
                    var hit = FindTemplateManagedScored(fullPath, region, tolerance, scale);
                    if (hit is null)
                        continue;

                    if (hit.Score < minScore)
                        continue;

                    if (best is null || IsBetterHit((hit.Location, hit.Score), (best.Value.Location, best.Value.Score), preferBottom))
                        best = (key, hit.Location, hit.Score, rel);

                    if (best is not null && best.Value.Score >= 0.999)
                        break;
                }

                if (best is not null && best.Value.Score >= 0.999)
                    break;
            }
        }

        return best;
    }

    /// <summary>
    /// preferBottom kapalıysa yüksek skor kazanır. Açıkken önce konum (en alt satır =
    /// en yeni mesaj) karşılaştırılır; satır farksi 3 pikselden küçükse skor belirler.
    /// </summary>
    private static bool IsBetterHit(
        (Point Location, double Score) candidate,
        (Point Location, double Score) current,
        bool preferBottom)
    {
        if (!preferBottom)
            return candidate.Score > current.Score;

        if (candidate.Location.Y > current.Location.Y + 3)
            return true;
        if (candidate.Location.Y + 3 < current.Location.Y)
            return false;
        return candidate.Score > current.Score;
    }

    /// <summary>
    /// Bölgedeki TÜM balık eşleşmelerini (her şablon için en iyi) döner.
    /// Isırık okumasında "yeni satır" tespiti için kullanılır: olta atıldıktan
    /// hemen sonra alınan taban görüntüsüyle karşılaştırılıp yalnızca YENİ
    /// satırdaki balık karara esas alınır — eski satırdaki balık adının
    /// ("Deniz Kızı okuyordu, sohbette Hamsi yazıyordu" hatası) okunmasını
    /// kökten engeller.
    /// </summary>
    public List<(string Key, Point Location, double Score, string Template)> FindAllScored(
        IEnumerable<(string Key, string[] Templates)> candidates,
        Rectangle region,
        int tolerance,
        double minScore)
    {
        var results = new List<(string Key, Point Location, double Score, string Template)>();

        foreach (var (key, templates) in candidates)
        {
            (Point Location, double Score, string Template)? bestForKey = null;
            foreach (var rel in templates)
            {
                var fullPath = ResolveAssetPath(rel);
                if (!File.Exists(fullPath))
                    continue;

                foreach (var scale in new[] { UiScale }.Concat(GetScaleCandidates()))
                {
                    var hit = FindTemplateManagedScored(fullPath, region, tolerance, scale);
                    if (hit is null || hit.Score < minScore)
                        continue;

                    if (bestForKey is null || hit.Score > bestForKey.Value.Score)
                        bestForKey = (hit.Location, hit.Score, rel);

                    if (hit.Score >= 0.999)
                        break;
                }

                if (bestForKey is not null && bestForKey.Value.Score >= 0.999)
                    break;
            }

            if (bestForKey.HasValue)
                results.Add((key, bestForKey.Value.Location, bestForKey.Value.Score, bestForKey.Value.Template));
        }

        return results;
    }

    /// <summary>
    /// Birebir <c>_qugFR.WBBIVn8pGI @ 0x140ac94e0</c> karşılığı:
    /// Sohbet protokol kutusu içindeki bitmap yazı şablonlarını (<c>oltaya.png</c>, <c>oltaya2.png</c>,
    /// <c>oltayaBirsey.png</c>, <c>onceYemiGecir.png</c>) <b>yalnızca 1:1 ölçekte (<c>scale = 1.0</c>)</b>
    /// ve <c>tolerance = 30</c> ile arar. Çoklu ölçek küçültme kaskadı (<c>0.60 .. 1.25</c>) çalıştırmaz;
    /// böylece küçük şablonların farklı kelimeler üzerinde yanlış pozitif üretmesi engellenir.
    /// </summary>
    public unsafe Point? FindChatTemplate1To1(string relativePath, Rectangle searchRegion, int tolerance = 30)
    {
        var fullPath = ResolveAssetPath(relativePath);
        if (!File.Exists(fullPath))
            return null;

        var screenBounds = GetFullScreenBounds();
        var region = Rectangle.Intersect(searchRegion, screenBounds);
        if (region.Width <= 8 || region.Height <= 6)
            return null;

        int strictTol = Math.Clamp(tolerance, 15, 35);

        // Native ImageSearch returns the FIRST top-down match, which can be
        // the previous cast's bite. Chat requires the newest bottom-up match.
        // 2. Managed Full-Pixel + Foreground-Glyph LockBits matcher (1:1 first, then UiScale candidates for windowed mode)
        try
        {
            using var screenBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = screenBmp.LockBits(
                new Rectangle(0, 0, screenBmp.Width, screenBmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;
                int bmpW = data.Width;
                int bmpH = data.Height;

                foreach (var scale in new[] { 1.0, UiScale }.Distinct())
                {
                    var key = scale == 1.0 ? fullPath : fullPath + "|s" + scale.ToString("0.###");
                    var tpl = _templateCache.GetOrAdd(key, _ => LoadTemplateIntoCache(fullPath, scale));
                    if (tpl is null || bmpW < tpl.Width || bmpH < tpl.Height)
                        continue;

                    var hit = MatchChatTemplateFullPixelOnLockedBitmap(
                        scan0, stride, bmpW, bmpH,
                        region.Left, region.Top, tpl, strictTol,
                        minGlyphScore: 0.86, minTotalScore: 0.90, allowDarkPetBackground: true);
                    if (hit is not null)
                        return hit.Location;
                }
            }
            finally
            {
                screenBmp.UnlockBits(data);
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    /// <summary>
    /// Pencere başlıkları (<c>pet.png</c>, <c>sohbetprotokolu.png</c>, <c>protokol.png</c>, <c>envanterText.png</c>, <c>ekipman.png</c>)
    /// ve sekmeler (<c>bilgi.png</c>, <c>bilgi2.png</c>) için katı harf-pikseli (<c>GlyphPixels</c>) + tam kutu (<c>BgraBytes</c>)
    /// doğrulamalı arama. Kahverengi Metin2 pencere başlıklarının (<c>rgb(96,48,0)</c>) birbirini ("Envanter" başlığının
    /// "Pet" veya "Sohbet Protokolü" sanılması) yanlış eşleştirmesini kökten engeller.
    /// </summary>
    public sealed record UiTemplateMatch(Point Location, double Scale);

    public Point? FindUiTemplateStrict(string relativePath, Rectangle? searchRegion = null, int tolerance = 28, bool knownScaleOnly = false)
        => FindUiTemplateStrictMatch(relativePath, searchRegion, tolerance, knownScaleOnly)?.Location;

    public unsafe UiTemplateMatch? FindUiTemplateStrictMatch(string relativePath, Rectangle? searchRegion = null, int tolerance = 28, bool knownScaleOnly = false, bool variableTabBackground = false)
    {
        var fullPath = ResolveAssetPath(relativePath);
        if (!File.Exists(fullPath))
            return null;

        var screenBounds = GetFullScreenBounds();
        var region = searchRegion.HasValue
            ? Rectangle.Intersect(searchRegion.Value, screenBounds)
            : screenBounds;

        if (region.Width < 16 || region.Height < 8)
            return null;

        int strictTol = Math.Clamp(tolerance, 18, 35);
        bool isChatTab = variableTabBackground &&
            (relativePath.Equals("bilgi.png", StringComparison.OrdinalIgnoreCase) ||
             relativePath.Equals("bilgi2.png", StringComparison.OrdinalIgnoreCase));

        try
        {
            using var screenBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = screenBmp.LockBits(
                new Rectangle(0, 0, screenBmp.Width, screenBmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;
                int bmpW = data.Width;
                int bmpH = data.Height;

                ScoredMatch? best = null;
                double bestScale = 1.0;
                foreach (var scale in knownScaleOnly ? new[] { 1.0, UiScale }.Distinct() : GetChatAndUiScaleCandidates())
                {
                    var key = scale == 1.0 ? fullPath : fullPath + "|s" + scale.ToString("0.###");
                    var tpl = _templateCache.GetOrAdd(key, _ => LoadTemplateIntoCache(fullPath, scale));
                    if (tpl is null || bmpW < tpl.Width || bmpH < tpl.Height)
                        continue;

                    var hit = MatchChatTemplateFullPixelOnLockedBitmap(
                        scan0, stride, bmpW, bmpH,
                        region.Left, region.Top, tpl, strictTol,
                        minGlyphScore: isChatTab ? 0.95 : 0.85, minTotalScore: 0.88,
                        allowDarkPetBackground: false, ignoreTabBackground: isChatTab);

                    if (hit is not null && (best is null || hit.Score > best.Score))
                    {
                        best = hit;
                        bestScale = scale;
                        if (best.Score >= 0.96)
                            return new UiTemplateMatch(best.Location, bestScale);
                    }
                }

                return best is null ? null : new UiTemplateMatch(best.Location, bestScale);
            }
            finally
            {
                screenBmp.UnlockBits(data);
            }
        }
        catch
        {
            return null;
        }
    }

    public Point? FindChatTabGlyph(Rectangle region)
        => FindUiTemplateStrictMatch("bilgi.png", region, 28, knownScaleOnly: true, variableTabBackground: true)?.Location
        ?? FindUiTemplateStrictMatch("bilgi2.png", region, 28, knownScaleOnly: true, variableTabBackground: true)?.Location;

    internal unsafe Point? FindChatTabInBitmap(Bitmap bitmap, string templateName)
    {
        if (templateName != "bilgi.png" && templateName != "bilgi2.png")
            throw new ArgumentException("Only Bilgi tab templates are supported.", nameof(templateName));
        var fullPath = ResolveAssetPath(templateName);
        var template = _templateCache.GetOrAdd(fullPath, p => LoadTemplateIntoCache(p, 1.0));
        if (template is null) return null;
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            return MatchChatTemplateFullPixelOnLockedBitmap((byte*)data.Scan0, data.Stride,
                bitmap.Width, bitmap.Height, 0, 0, template, 28, 0.95, 0.88,
                allowDarkPetBackground: false, ignoreTabBackground: true)?.Location;
        }
        finally { bitmap.UnlockBits(data); }
    }

    public ulong ComputeRegionAppearanceHash(Rectangle region)
    {
        region = Rectangle.Intersect(region, GetFullScreenBounds());
        if (region.Width <= 0 || region.Height <= 0) return 0;
        try
        {
            using var bmp = new Bitmap(region.Width, region.Height);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
            ulong hash = 14695981039346656037UL;
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    hash ^= (uint)((c.R >> 3) << 10 | (c.G >> 3) << 5 | (c.B >> 3));
                    hash *= 1099511628211UL;
                }
            return hash;
        }
        catch { return 0; }
    }

    public (Point Location, string MatchedTemplate)? FindAnyUiTemplateStrict(
        IEnumerable<string> relativePaths,
        Rectangle? searchRegion = null,
        int tolerance = 28, bool knownScaleOnly = false)
    {
        foreach (var rel in relativePaths)
        {
            var pt = FindUiTemplateStrict(rel, searchRegion, tolerance, knownScaleOnly);
            if (pt.HasValue)
                return (pt.Value, rel);
        }

        return null;
    }

    private IEnumerable<double> GetChatAndUiScaleCandidates()
    {
        var list = new List<double> { 1.0 };
        foreach (var s in GetQuickScaleCandidates())
        {
            if (!list.Any(x => Math.Abs(x - s) < 0.015))
                list.Add(s);
        }
        foreach (var s in GetScaleCandidates())
        {
            if (s >= 0.65 && !list.Any(x => Math.Abs(x - s) < 0.015))
                list.Add(s);
        }
        return list;
    }

    /// <summary>
    /// Birebir <c>_qugFR.YO5BoPlD3Hi @ 0x140aba600</c> sohbet balık filtresi okuyucusu:
    /// <list type="number">
    /// <item>Ekran bölgesini (<paramref name="region"/>) <b>tek seferde</b> belleğe alır.</item>
    /// <item>Sohbet metin şablonlarını önce <b>1:1 ölçekte (<c>scale = 1.0</c>)</b>, ardından pencereli mod için
    /// <see cref="UiScale"/> adaylarında tarar.</item>
    /// <item>Seyrek 7x7 ızgara yerine şablonun <b>tüm parlak harf piksellerini (<c>GlyphPixels</c>, <c>R+G+B &gt;= 350</c>)</b> ve
    /// <b>tüm <c>W x H</c> piksellerini (<c>BgraBytes</c>)</b> doğrular. Böylece %85'i siyah zemin olan
    /// <c>deniz.png</c> (22x10) şablonunun "Oltaya Minik Balık takıldı" satırında %93 arka plan skoruyla
    /// yanlış pozitif üretmesi matematiksel olarak imkânsız hale gelir.</item>
    /// </list>
    /// </summary>
    public unsafe List<(string Key, Point Location, double Score, string Template, int PixelArea)> FindAllChatFish1To1(
        IEnumerable<(string Key, string[] Templates)> candidates,
        Rectangle region,
        int tolerance = 30,
        double minGlyphScore = 0.86)
    {
        var results = new List<(string Key, Point Location, double Score, string Template, int PixelArea)>();
        var screenBounds = GetFullScreenBounds();
        region = Rectangle.Intersect(region, screenBounds);
        if (region.Width < 20 || region.Height < 10)
            return results;

        int strictTol = Math.Clamp(tolerance, 15, 36);
        var scales = new[] { 1.0, UiScale }.Distinct().ToArray();

        try
        {
            using var screenBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = screenBmp.LockBits(
                new Rectangle(0, 0, screenBmp.Width, screenBmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);

            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;
                int bmpW = data.Width;
                int bmpH = data.Height;

                foreach (var (key, templates) in candidates)
                {
                    (Point Location, double Score, string Template, int Area)? bestForKey = null;

                    foreach (var rel in templates)
                    {
                        var fullPath = ResolveAssetPath(rel);
                        if (!File.Exists(fullPath))
                            continue;

                        // Orijinal (1:1) piksel alanını kaydet (alt-kelime karşılaştırması ölçekten bağımsız kalsın)
                        var baseTpl = _templateCache.GetOrAdd(fullPath, p => LoadTemplateIntoCache(p, 1.0));
                        int baseArea = baseTpl is not null ? baseTpl.Width * baseTpl.Height : 0;

                        foreach (var scale in scales)
                        {
                            var cacheKey = scale == 1.0 ? fullPath : fullPath + "|s" + scale.ToString("0.###");
                            var tpl = _templateCache.GetOrAdd(cacheKey, _ => LoadTemplateIntoCache(fullPath, scale));
                            if (tpl is null || bmpW < tpl.Width || bmpH < tpl.Height)
                                continue;

                            var hit = MatchChatTemplateFullPixelOnLockedBitmap(
                                scan0, stride, bmpW, bmpH,
                                region.Left, region.Top, tpl, strictTol,
                                minGlyphScore: minGlyphScore, minTotalScore: 0.88, allowDarkPetBackground: true);

                            if (hit is not null)
                            {
                                int area = baseArea > 0 ? baseArea : (tpl.Width * tpl.Height);
                                // Alt satır (yeni mesaj, daha büyük Y) önceliklidir; aynı satırda ise yüksek skor seçilir.
                                if (bestForKey is null ||
                                    hit.Location.Y > bestForKey.Value.Location.Y + 6 ||
                                    (Math.Abs(hit.Location.Y - bestForKey.Value.Location.Y) <= 6 && hit.Score > bestForKey.Value.Score))
                                {
                                    bestForKey = (hit.Location, hit.Score, rel, area);
                                }

                                if (bestForKey.Value.Score >= 0.98)
                                    break;
                            }
                        }
                    }

                    if (bestForKey.HasValue)
                    {
                        results.Add((
                            key,
                            bestForKey.Value.Location,
                            bestForKey.Value.Score,
                            bestForKey.Value.Template,
                            bestForKey.Value.Area));
                    }
                }
            }
            finally
            {
                screenBmp.UnlockBits(data);
            }
        }
        catch
        {
            // ignore transient GDI+ capture errors
        }

        return results;
    }

    /// <summary>
    /// Sohbet protokolü bölgesindeki parlak beyaz metin piksellerinin (<c>R,G,B &gt; 175</c>)
    /// konum özetini (64-bit FNV-1a) hesaplar. Olta atıldığı anda alınan özet ile karşılaştırılarak
    /// sohbete gerçekten <b>yeni bir satır</b> yazılıp yazılmadığı milisaniyeler içinde tespit edilir;
    /// böylece önceki turdan kalan <c>oltayaBirsey.png</c> veya balık isimlerinin 0.2 sn'de tekrar okunması
    /// ve üst üste aynı balık (örn. Ringa -&gt; Ringa, Zargana -&gt; Zargana) geldiğinde baseline yüzünden
    /// elenmesi sorunu kökten çözülür.
    /// </summary>
    public unsafe ulong ComputeChatGlyphHash(Rectangle region)
    {
        var screenBounds = GetFullScreenBounds();
        region = Rectangle.Intersect(region, screenBounds);
        if (region.Width < 20 || region.Height < 10)
            return 0UL;

        try
        {
            using var screenBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = screenBmp.LockBits(
                new Rectangle(0, 0, screenBmp.Width, screenBmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);

            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;
                int bmpW = data.Width;
                int bmpH = data.Height;

                ulong hash = 14695981039346656037UL;
                int glyphCount = 0;

                for (int y = 0; y < bmpH; y++)
                {
                    byte* row = scan0 + (y * stride);
                    for (int x = 0; x < bmpW; x++)
                    {
                        int idx = x * 4;
                        if (row[idx] > 175 && row[idx + 1] > 175 && row[idx + 2] > 175)
                        {
                            uint coord = (uint)((y << 16) | x);
                            hash ^= coord;
                            hash *= 1099511628211UL;
                            glyphCount++;
                        }
                    }
                }

                hash ^= (ulong)glyphCount;
                hash *= 1099511628211UL;
                return hash;
            }
            finally
            {
                screenBmp.UnlockBits(data);
            }
        }
        catch
        {
            return 0UL;
        }
    }

    /// <summary>
    /// Kilitli ekran bitmap'i üzerinde tam piksel (<c>W x H</c>) + parlak harf pikseli (<c>GlyphPixels</c>)
    /// doğrulaması yapar. Sohbet şablonlarının ~%85'i siyah arka plan, pencere başlıklarının ~%85'i kahverengi
    /// arka plan olduğu için önce yalnızca parlak harf pikselleri kontrol edilir (hızlı eleme + harf şekli doğrulaması),
    /// ardından tüm <c>W x H</c> kutusu doğrulanır.
    /// Sohbet aramalarında (<paramref name="allowDarkPetBackground"/> = <c>true</c>) tarama <b>alttan üste (<c>maxY .. 0</c>)</b>
    /// yapılır; böylece Bilgi sekmesindeki en yeni (en alt) satır her zaman ilk olarak eşleşir.
    /// </summary>
    private static unsafe ScoredMatch? MatchChatTemplateFullPixelOnLockedBitmap(
        byte* scan0,
        int stride,
        int bmpW,
        int bmpH,
        int regionLeft,
        int regionTop,
        CachedTemplate tpl,
        int strictTol,
        double minGlyphScore,
        double minTotalScore,
        bool allowDarkPetBackground = true, bool ignoreTabBackground = false)
    {
        int maxX = bmpW - tpl.Width;
        int maxY = bmpH - tpl.Height;
        if (maxX < 0 || maxY < 0)
            return null;

        var glyphs = tpl.GlyphPixels;
        if (glyphs.Count == 0)
            return null;

        var firstGlyph = glyphs[0];
        int glyphTol = Math.Max(strictTol, 38);
        int allowedGlyphMisses = Math.Max(0, (int)Math.Floor((1.0 - minGlyphScore) * glyphs.Count));
        int totalPixels = tpl.Width * tpl.Height;
        int allowedTotalMisses = Math.Max(0, (int)Math.Floor((1.0 - minTotalScore) * totalPixels));

        ScoredMatch? best = null;

        fixed (byte* tplBase = tpl.BgraBytes)
        {
            int startY = allowDarkPetBackground ? maxY : 0;
            int endY = allowDarkPetBackground ? -1 : maxY + 1;
            int stepY = allowDarkPetBackground ? -1 : 1;

            for (int y = startY; y != endY; y += stepY)
            {
                byte* firstRow = scan0 + ((y + firstGlyph.Y) * stride);
                for (int x = 0; x <= maxX; x++)
                {
                    // Adım 1: İlk parlak harf pikseliyle arka planı tek komutla ele
                    int firstIdx = (x + firstGlyph.X) * 4;
                    if (Math.Abs(firstRow[firstIdx] - firstGlyph.B) > glyphTol ||
                        Math.Abs(firstRow[firstIdx + 1] - firstGlyph.G) > glyphTol ||
                        Math.Abs(firstRow[firstIdx + 2] - firstGlyph.R) > glyphTol)
                    {
                        continue;
                    }

                    // Adım 2: Tüm parlak harf piksellerini (GlyphPixels) doğrula
                    int glyphMisses = 0;
                    bool glyphMatched = true;
                    for (int i = 1; i < glyphs.Count; i++)
                    {
                        var gp = glyphs[i];
                        byte* row = scan0 + ((y + gp.Y) * stride);
                        int idx = (x + gp.X) * 4;
                        if (Math.Abs(row[idx] - gp.B) > glyphTol ||
                            Math.Abs(row[idx + 1] - gp.G) > glyphTol ||
                            Math.Abs(row[idx + 2] - gp.R) > glyphTol)
                        {
                            glyphMisses++;
                            if (glyphMisses > allowedGlyphMisses)
                            {
                                glyphMatched = false;
                                break;
                            }
                        }
                    }

                    if (!glyphMatched)
                        continue;

                    // Adım 3: Tüm W x H pikselleri (arka plan + harf kenarları dahil) doğrula
                    int totalMisses = 0;
                    bool fullMatched = true;
                    for (int ty = 0; ty < tpl.Height; ty++)
                    {
                        byte* screenRow = scan0 + ((y + ty) * stride) + (x * 4);
                        byte* tplRow = tplBase + (ty * tpl.Width * 4);
                        for (int tx = 0; tx < tpl.Width; tx++)
                        {
                            int pIdx = tx * 4;
                            if (tplRow[pIdx + 3] < 200)
                                continue;

                            byte tb = tplRow[pIdx];
                            byte tg = tplRow[pIdx + 1];
                            byte tr = tplRow[pIdx + 2];
                            byte sb = screenRow[pIdx];
                            byte sg = screenRow[pIdx + 1];
                            byte sr = screenRow[pIdx + 2];

                            if (ignoreTabBackground && tr <= 145 && tg <= 145 && tb <= 145)
                                continue;

                            // Sohbet şablonlarında siyah zemin pikseli (rgb(0,0,0)), yarı-saydam sohbet
                            // penceresinin altındaki Pet penceresinin koyu zemini ve çerçeve çizgileriyle
                            // (rgb <= 145) eşleşebilir; ancak başka bir beyaz harf pikseliyle (sr,sg,sb > 145) ASLA eşleşemez.
                            if (allowDarkPetBackground && tr <= 35 && tg <= 35 && tb <= 35)
                            {
                                if (sr <= 145 || sg <= 145 || sb <= 145)
                                    continue;
                            }

                            if (Math.Abs(sb - tb) > strictTol ||
                                Math.Abs(sg - tg) > strictTol ||
                                Math.Abs(sr - tr) > strictTol)
                            {
                                totalMisses++;
                                if (totalMisses > allowedTotalMisses)
                                {
                                    fullMatched = false;
                                    break;
                                }
                            }
                        }

                        if (!fullMatched)
                            break;
                    }

                    if (!fullMatched)
                        continue;

                    double glyphScore = 1.0 - ((double)glyphMisses / glyphs.Count);
                    double totalScore = 1.0 - ((double)totalMisses / totalPixels);
                    double combinedScore = (glyphScore * 0.70) + (totalScore * 0.30);

                    if (best is null || combinedScore > best.Score)
                    {
                        best = new ScoredMatch(
                            new Point(regionLeft + x + (tpl.Width / 2), regionTop + y + (tpl.Height / 2)),
                            combinedScore);

                        // In chat, an acceptable newest row takes precedence
                        // over a cleaner but older message above it.
                        if (totalMisses == 0 || allowDarkPetBackground)
                            return best;
                    }
                }
            }
        }

        return best;
    }

    public (string MatchedTemplate, Point Location)? FindAnyTemplate(
        IEnumerable<string> relativePaths,
        Rectangle? searchRegion = null,
        int tolerance = 32,
        bool useFunc1Fallback = false)
    {
        foreach (var path in relativePaths)
        {
            var pt = FindTemplate(path, searchRegion, tolerance, useFunc1Fallback);
            if (pt.HasValue)
                return (path, pt.Value);
        }
        return null;
    }

    /// <summary>
    /// Detects the moving fish silhouette inside the 200x200 mini-game circle around miniGameOrta.png.
    /// Inside the inner water ring (radius <= 66px from center), the water is bright cyan/blue (B > 170, G > 110),
    /// whereas the swimming fish body is a darker slate/gray-blue/brownish sprite (R: 25..105, G: 40..115, B: 50..145).
    /// Returns the centroid of the fish inside the circle when present.
    /// </summary>
    public unsafe Point? FindMiniGameFishInCircle(Rectangle circleRegion)
    {
        try
        {
            var screenBounds = GetFullScreenBounds();
            var region = Rectangle.Intersect(circleRegion, screenBounds);
            if (region.Width < 80 || region.Height < 80)
                return null;

            // İç yakalama çemberinin yarıçapı bölge boyutuyla ölçeklenir
            // (200x200 referansta ~64 px). Pencere küçükse gerçek çember de küçüktür.
            int radius = Math.Clamp((int)Math.Round(region.Width * 0.32), 28, 120);

            using var bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;
                int cx = data.Width / 2;
                int cy = data.Height / 2;
                int maxRadiusSq = radius * radius;

                long sumX = 0;
                long sumY = 0;
                int count = 0;

                for (int y = Math.Max(4, cy - radius); y <= Math.Min(data.Height - 5, cy + radius); y += 2)
                {
                    int dy = y - cy;
                    byte* row = scan0 + (y * stride);
                    for (int x = Math.Max(4, cx - radius); x <= Math.Min(data.Width - 5, cx + radius); x += 2)
                    {
                        int dx = x - cx;
                        if ((dx * dx) + (dy * dy) > maxRadiusSq)
                            continue;

                        int idx = x * 4;
                        byte b = row[idx];
                        byte gCh = row[idx + 1];
                        byte r = row[idx + 2];

                        // Bright blue water has B >= 165 and G >= 115.
                        // The fish sprite inside the circle is distinctly darker / less cyan than the water:
                        bool isFishPixel =
                            (b >= 45 && b <= 148) &&
                            (gCh >= 35 && gCh <= 120) &&
                            (r >= 20 && r <= 115) &&
                            (b - r <= 75);

                        if (isFishPixel)
                        {
                            sumX += x;
                            sumY += y;
                            count++;
                        }
                    }
                }

                // Require a coherent cluster of fish pixels inside the inner circle
                if (count >= 6 && count <= 220)
                {
                    int targetX = region.Left + (int)(sumX / count);
                    int targetY = region.Top + (int)(sumY / count);
                    return new Point(targetX, targetY);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    public bool HasMiniGameWater(Rectangle region)
        => FindColorPixel(region, 0x0077E1, tolerance: 8, minimumPixels: 12).HasValue;

    public unsafe Point? FindColorPixel(Rectangle region, int rgb, int tolerance = 5, int minimumPixels = 1)
    {
        region = Rectangle.Intersect(region, GetFullScreenBounds());
        if (region.Width <= 0 || region.Height <= 0) return null;
        try
        {
            using var bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
            var data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int count = 0;
                Point first = default;
                for (int y = 0; y < bmp.Height; y++)
                {
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        int i = x * 4;
                        if (Math.Abs(row[i] - (rgb & 255)) > tolerance ||
                            Math.Abs(row[i + 1] - ((rgb >> 8) & 255)) > tolerance ||
                            Math.Abs(row[i + 2] - ((rgb >> 16) & 255)) > tolerance) continue;
                        if (count++ == 0) first = new Point(region.Left + x, region.Top + y);
                        if (count >= minimumPixels) return first;
                    }
                }
            }
            finally { bmp.UnlockBits(data); }
        }
        catch (Exception ex) when (ex is ArgumentException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException) { }
        return null;
    }

    public sealed record ChatLineSnapshot(ulong Hash, int BottomY);

    // Hash the newest visible text line relative to its own bottom edge. Changes
    // elsewhere in the chat (including old rows scrolling) cannot authorize it.
    public unsafe ChatLineSnapshot ReadNewestChatLine(Rectangle region)
    {
        region = Rectangle.Intersect(region, GetFullScreenBounds());
        if (region.Width < 20 || region.Height < 10) return new(0, -1);
        try
        {
            using var bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
            var data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                bool IsGlyph(byte* pixel) => pixel[0] > 175 && pixel[1] > 175 && pixel[2] > 175;
                int bottom = -1;
                for (int y = bmp.Height - 1; y >= 0; y--)
                {
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    int count = 0;
                    for (int x = 0; x < bmp.Width; x++)
                        if (IsGlyph(row + x * 4)) count++;
                    if (count >= 3) { bottom = y; break; }
                }
                if (bottom < 0) return new(0, -1);
                ulong hash = 14695981039346656037UL;
                int height = Math.Max(12, (int)Math.Round(18 * UiScale));
                for (int y = Math.Max(0, bottom - height + 1); y <= bottom; y++)
                {
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < bmp.Width; x++)
                        if (IsGlyph(row + x * 4))
                        {
                            hash ^= (uint)(((bottom - y) << 16) | x);
                            hash *= 1099511628211UL;
                        }
                }
                return new(hash, region.Top + bottom);
            }
            finally { bmp.UnlockBits(data); }
        }
        catch { return new(0, -1); }
    }

    public Color GetPixelColor(int x, int y)
    {
        try
        {
            using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(x, y, 0, 0, new Size(1, 1), CopyPixelOperation.SourceCopy);
            return bmp.GetPixel(0, 0);
        }
        catch
        {
            return Color.Black;
        }
    }

    /// <summary>
    /// Scans an inventory region for the characteristic bright fish highlight pixel (0xF7FBFF)
    /// used as fallback in _qugFR when opening caught fish.
    /// </summary>
    public unsafe Point? FindHighlightPixel(Rectangle region, byte targetR = 0xF7, byte targetG = 0xFB, byte targetB = 0xFF, int tolerance = 8)
    {
        try
        {
            var screenBounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            region = Rectangle.Intersect(region, screenBounds);
            if (region.Width <= 4 || region.Height <= 4)
                return null;

            using var screenBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = screenBmp.LockBits(new Rectangle(0, 0, screenBmp.Width, screenBmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;

                for (int y = 0; y < data.Height; y += 2)
                {
                    byte* row = scan0 + (y * stride);
                    for (int x = 0; x < data.Width; x += 2)
                    {
                        int idx = x * 4;
                        byte b = row[idx];
                        byte g = row[idx + 1];
                        byte r = row[idx + 2];

                        if (Math.Abs(r - targetR) <= tolerance &&
                            Math.Abs(g - targetG) <= tolerance &&
                            Math.Abs(b - targetB) <= tolerance)
                        {
                            return new Point(region.Left + x, region.Top + y);
                        }
                    }
                }
            }
            finally
            {
                screenBmp.UnlockBits(data);
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    private unsafe Point? FindTemplateManaged(string fullPath, Rectangle region, int tolerance, double scale)
    {
        var result = FindTemplateManagedScored(fullPath, region, tolerance, scale);
        return result?.Location;
    }

    private sealed record ScoredMatch(Point Location, double Score);

    /// <summary>
    /// Ölçekli şablon araması; eşleşme kalitesini 0..1 arası skorla döner.
    /// Skor = eşleşen anchor oranı. Balık ismi okurken yanlış pozitifleri
    /// elemek için yüksek skor eşiği kullanılır.
    /// </summary>
    private unsafe ScoredMatch? FindTemplateManagedScored(string fullPath, Rectangle region, int tolerance, double scale)
    {
        var key = scale == 1.0 ? fullPath : fullPath + "|s" + scale.ToString("0.###");
        var tpl = _templateCache.GetOrAdd(key, _ => LoadTemplateIntoCache(fullPath, scale));
        if (tpl is null || tpl.AnchorPoints.Count < 6)
            return null;

        if (region.Width < tpl.Width || region.Height < tpl.Height)
            return null;

        int strictTol = Math.Clamp(tolerance, 10, 30);

        try
        {
            using var screenBmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(screenBmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }

            var data = screenBmp.LockBits(
                new Rectangle(0, 0, screenBmp.Width, screenBmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);

            try
            {
                byte* scan0 = (byte*)data.Scan0;
                int stride = data.Stride;
                int maxX = data.Width - tpl.Width;
                int maxY = data.Height - tpl.Height;

                var anchors = tpl.AnchorPoints;
                var first = anchors[0];
                int allowedMisses = Math.Max(1, anchors.Count / 14);

                ScoredMatch? best = null;

                for (int y = 0; y <= maxY; y++)
                {
                    byte* firstRow = scan0 + ((y + first.Y) * stride);
                    for (int x = 0; x <= maxX; x++)
                    {
                        int firstIdx = (x + first.X) * 4;
                        if (Math.Abs(firstRow[firstIdx] - first.B) > strictTol ||
                            Math.Abs(firstRow[firstIdx + 1] - first.G) > strictTol ||
                            Math.Abs(firstRow[firstIdx + 2] - first.R) > strictTol)
                        {
                            continue;
                        }

                        int misses = 0;
                        bool matched = true;
                        for (int i = 1; i < anchors.Count; i++)
                        {
                            var a = anchors[i];
                            byte* row = scan0 + ((y + a.Y) * stride);
                            int idx = (x + a.X) * 4;
                            if (Math.Abs(row[idx] - a.B) > strictTol ||
                                Math.Abs(row[idx + 1] - a.G) > strictTol ||
                                Math.Abs(row[idx + 2] - a.R) > strictTol)
                            {
                                misses++;
                                if (misses > allowedMisses)
                                {
                                    matched = false;
                                    break;
                                }
                            }
                        }

                        if (!matched)
                            continue;

                        double score = 1.0 - ((double)misses / anchors.Count);
                        if (best is null || score > best.Score)
                        {
                            best = new ScoredMatch(
                                new Point(region.Left + x + (tpl.Width / 2), region.Top + y + (tpl.Height / 2)),
                                score);

                            // Kusursuz eşleşme: daha iyisini aramaya gerek yok.
                            if (score >= 0.999)
                                return best;
                        }
                    }
                }

                return best;
            }
            finally
            {
                screenBmp.UnlockBits(data);
            }
        }
        catch
        {
            // ignore screen capture race conditions
        }

        return null;
    }

    private static unsafe CachedTemplate? LoadTemplateIntoCache(string fullPath, double scale = 1.0)
    {
        try
        {
            using var raw = new Bitmap(fullPath);

            int tw = Math.Max(1, (int)Math.Round(raw.Width * scale));
            int th = Math.Max(1, (int)Math.Round(raw.Height * scale));

            using var bmp = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                // Piksel sanatı: ölçeklerken yumuşatma yapma, aksi halde renkler kayar.
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                g.DrawImage(raw, 0, 0, tw, th);
            }

            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int w = data.Width;
                int h = data.Height;
                int stride = data.Stride;
                byte[] bytes = new byte[w * h * 4];
                var anchors = new List<(int X, int Y, byte B, byte G, byte R)>();
                var glyphs = new List<(int X, int Y, byte B, byte G, byte R)>();

                // For tall bait templates (solucan100.png 13x22, solucan50.png 25x27), the bottom rows
                // contain stack numbers ("100", "50"). Only sample the top 12 rows (the worm graphic)
                // so any stack quantity matches reliably!
                var fileName = Path.GetFileName(fullPath);
                int effectiveH = (fileName.StartsWith("solucan", StringComparison.OrdinalIgnoreCase) && h > 15)
                    ? 12
                    : h;

                int stepX = Math.Max(1, w / 7);
                int stepY = Math.Max(1, effectiveH / 7);

                byte* scan0 = (byte*)data.Scan0;
                for (int y = 0; y < h; y++)
                {
                    byte* row = scan0 + (y * stride);
                    for (int x = 0; x < w; x++)
                    {
                        int srcIdx = x * 4;
                        int dstIdx = ((y * w) + x) * 4;
                        byte b = row[srcIdx];
                        byte gCh = row[srcIdx + 1];
                        byte r = row[srcIdx + 2];
                        byte a = row[srcIdx + 3];

                        bytes[dstIdx] = b;
                        bytes[dstIdx + 1] = gCh;
                        bytes[dstIdx + 2] = r;
                        bytes[dstIdx + 3] = a;

                        if (y < effectiveH && a >= 200)
                        {
                            if ((x % stepX == 0) && (y % stepY == 0))
                            {
                                // Include ALL opaque grid pixels (both foreground AND dark background)
                                // so dark-background text templates never false-positive on bright regions!
                                anchors.Add((x, y, b, gCh, r));
                            }

                            // Collect ONLY true bright foreground letter stroke pixels:
                            // - Chat text strokes & window title letters ("Pet", "Bilgi", "Protokol", "Envanter", "Sudak", etc.)
                            //   are rgb(192..240, 192..240, 192..240) / rgb(240, 144..192, 144..192) -> R+G+B >= 350.
                            // - Brown window title bar backgrounds rgb(96,48,0) have R+G+B = 144, and gray tab backgrounds
                            //   rgb(48,48,48) / rgb(96,96,96) have R+G+B = 144..288 -> MUST NOT be in GlyphPixels!
                            if ((r + gCh + b) >= 350 && Math.Max(r, Math.Max(gCh, b)) >= 140)
                            {
                                glyphs.Add((x, y, b, gCh, r));
                            }
                        }
                    }
                }

                // Put non-dark center-most anchors first for fast early rejection, while keeping dark anchors for full verification
                int centerY = effectiveH / 2;
                anchors.Sort((a, b) =>
                {
                    int brightA = (a.R + a.G + a.B) > 45 ? 0 : 1;
                    int brightB = (b.R + b.G + b.B) > 45 ? 0 : 1;
                    if (brightA != brightB)
                        return brightA.CompareTo(brightB);

                    int da = Math.Abs(a.X - (w / 2)) + Math.Abs(a.Y - centerY);
                    int db = Math.Abs(b.X - (w / 2)) + Math.Abs(b.Y - centerY);
                    return da.CompareTo(db);
                });

                if (glyphs.Count < 4)
                {
                    glyphs.Clear();
                    glyphs.AddRange(anchors.Where(a => (a.R + a.G + a.B) > 180));
                    if (glyphs.Count == 0)
                        glyphs.AddRange(anchors.Where(a => (a.R + a.G + a.B) > 45));
                }

                glyphs.Sort((a, b) =>
                {
                    int da = Math.Abs(a.X - (w / 2)) + Math.Abs(a.Y - centerY);
                    int db = Math.Abs(b.X - (w / 2)) + Math.Abs(b.Y - centerY);
                    return da.CompareTo(db);
                });

                return new CachedTemplate
                {
                    Width = w,
                    Height = effectiveH,
                    BgraBytes = bytes,
                    AnchorPoints = anchors,
                    GlyphPixels = glyphs
                };
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
        catch
        {
            return null;
        }
    }
}
