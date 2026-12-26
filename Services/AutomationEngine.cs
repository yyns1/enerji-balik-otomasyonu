using System.Diagnostics;
using System.Drawing;
using EnerjiVeBalikOtomasyonu.Models;

namespace EnerjiVeBalikOtomasyonu.Services;

/// <summary>
/// Clean-room asynchronous state-machine automation engine modeled on _qugFR:
/// - _qugFR.T46jgRaWtqs (0x140aba220): Main fishing state machine (bait -> cast -> wait -> mini-game)
/// - _qugFR.P8jEGNTOGCy (0x140ab6be0): Mini-game 200x200 circle detection & 3-hit catch loop
/// - _qugFR.mO9vV (0x140ac4ba0): Caught fish inventory opening & maintenance
/// </summary>
public sealed class AutomationEngine
{
    private static readonly Dictionary<string, string[]> BaitTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Solucan_100"] = new[] { "solucan.png", "solucan100.png", "solucan50.png", "solucan150.png", "solucan10.png" },
        ["Solucan_50"] = new[] { "solucan50.png", "solucan.png", "solucan100.png", "solucan10.png" },
        ["Hamur"] = new[] { "hamur.png", "solucan.png" },
        ["Tatli_Su_Karidesi"] = new[] { "karides.png", "balik/tatlisukaridesi.png" },
        ["Minik_Balik"] = new[] { "minik.png", "minikBalik.png", "balik/minikbalik.png" }
    };

    private static readonly Dictionary<string, string[]> ArmorTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Kesis_Plaka"] = new[] { "kesisplaka.png", "kesisplaka1.png" },
        ["Demir_Plaka"] = new[] { "demir.png" },
        ["Aslan_Plaka"] = new[] { "asplanPlaka.png", "agitplaka.png" },
        ["Gok_Mavisi_Takim"] = new[] { "gokmavisitakim.png", "gokmavisitakim1.png", "gokmavielbise.png", "gokmavielbise1.png" }
    };

    /// <summary>
    /// Birebir <c>_qugFR.YO5BoPlD3Hi @ 0x140aba600 .. 0x140abf351</c> içindeki 34 balık/nesne şablon tablosu
    /// (<c>0x142fa5150 .. 0x142fa5171</c> bayrak sırasıyla; orijinal M2Fish'teki Levrek/Lucy/Pelerin kopyala-yapıştır
    /// şablon hataları düzeltilmiştir).
    /// </summary>
    private static readonly Dictionary<string, string[]> ChatFishTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Yabbie_Yengeci"] = new[] { "yabbie.png" },
        ["Altin_Sudak"] = new[] { "altinSudak.png" },
        ["Altin_Ton_Baligi"] = new[] { "altinTon.png" },
        ["Palamut_Baligi"] = new[] { "palamut.png" },
        ["Kadife_Baligi"] = new[] { "kadife.png" },
        ["Kurbaga_Baligi"] = new[] { "kurbaga.png" },
        ["Zargana"] = new[] { "zargana.png" },
        ["Levrek"] = new[] { "levrek.png" },
        ["Kral_Yengeci"] = new[] { "kral.png" },
        ["Deniz_Kizi_Anahtari"] = new[] { "deniz.png" },
        ["Yilan_Basi_Baligi"] = new[] { "yilan.png" },
        ["Dere_Alabaligi"] = new[] { "dereAlabaligi.png", "dere.png" },
        ["Sazan"] = new[] { "sazan.png" },
        ["Yayin_Baligi"] = new[] { "yayinBaligi.png" },
        ["Ot_Sazani"] = new[] { "otSazani.png" },
        ["Sudak"] = new[] { "sudak.png" },
        ["Ringa"] = new[] { "ringa.png" },
        ["Aynali_Sazan"] = new[] { "aynaliSazan.png" },
        ["Gokkusagi_Alabaligi"] = new[] { "gokkusagi.png", "gok.png" },
        ["Hamsi"] = new[] { "hamsi.png" },
        ["Nehir_Alabaligi"] = new[] { "nehir.png" },
        ["Som_Baligi"] = new[] { "somBaligi.png" },
        ["Tekir_Baligi"] = new[] { "tekirBaligi.png" },
        ["Buyuk_Sudak"] = new[] { "buyuksudak.png", "buyukSudak.png", "bSudak.png" },
        ["Sevimli_Balik"] = new[] { "sevimliBalik.png" },
        ["Minik_Balik"] = new[] { "minikBalik.png", "minikbalik.png" },
        ["Tatli_Su_Karidesi"] = new[] { "karides.png" },
        ["Sac_Boyalari"] = new[] { "sacboyasi.png" },
        ["Altin_Yuzuk"] = new[] { "altinYuzuk.png" },
        ["Bilge_Kral_ve_Lucy"] = new[] { "lucyYuzugu.png", "lucy.png", "eldiven.png" },
        ["Kacagin_Pelerini"] = new[] { "pelerin.png" },
        ["Altin_Parcasi"] = new[] { "altinparcasi.png" },
        ["Gumus_Anahtar"] = new[] { "gumusAnahtar.png" },
        ["Altin_Anahtar"] = new[] { "altinAnahtar.png" }
    };

    private static readonly string[] InventoryFishTemplates =
    {
        "balik/sudak.png", "balik/buyuksudak.png", "balik/levrek.png", "balik/sazan.png",
        "balik/aynalisazan.png", "balik/palamut.png", "balik/zargana.png", "balik/derealabaligi.png",
        "balik/gokkusagi.png", "balik/kadife.png", "balik/kurbaga.png", "balik/yilanbasi.png",
        "balik/hamsi.png", "balik/ringa.png", "balik/som.png", "balik/tekir.png",
        "balik/yayinbaligi.png", "balik/otsazani.png", "balik/nehiralabaligi.png"
    };

    /// <summary>
    /// Sohbet protokolü penceresinin başlık anchor'ları. Orijinal M2Fish'te bu üç
    /// dosya aynı görüntünün farklı kırpımlarıdır (bkz. docs/templates-text.md §1, §8),
    /// bu yüzden tek liste altında aranır.
    /// </summary>
    private static readonly string[] ChatProtocolTemplates =
    {
        "sohbetprotokolu.png", "protokol.png", "sohbet2.png"
    };

    private readonly AppState _state;
    private readonly Action<string, string> _logCallback;
    private readonly Action _broadcastCallback;
    private readonly ScreenVisionService _vision;
    private readonly InputSimulatorService _input;

    private readonly object _lifecycleLock = new();
    private Task? _botTask;
    private Task? _puzzleTask;
    private bool _trackerCleanupFailed;
    private string? _stopReason;
    private CancellationTokenSource? _botCts;
    private CancellationTokenSource? _puzzleCts;
    private DateTime _sessionStartUtc;

    /// <summary>
    /// Filtre bağlamı önbelleği. Sohbet/pet hizalaması her olta atışında yeniden
    /// kurulmaz; yalnızca geçersizleştiğinde veya <see cref="FilterCacheLifetime"/>
    /// dolduğunda yenilenir. Aksi halde her tur L+P akışı çalışıp 5-20 sn gecikme
    /// üretiyordu.
    /// </summary>
    private FilterContext? _filterCache;
    private DateTime _filterCacheAtUtc;
    private DateTime _filterNextRetryUtc = DateTime.MinValue;
    private static readonly TimeSpan FilterCacheLifetime = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Başarısız filtre hazırlığının yeniden deneme bekleme süresi. REA bulgusu:
    /// orijinal M2Fish ana döngüde ASLA P/L basmaz (VV6MRKmSDRQ5 yalnızca oturum
    /// başında, B408BF9HoKND durum 5'te çağrılır). Eski değer (8 sn) her turda
    /// P/L tekrarına yol açıyordu ("her balık tutma aşamasında P ve L'ye basıyor").
    /// </summary>
    private static readonly TimeSpan FilterRetryCooldown = TimeSpan.FromSeconds(45);

    public AutomationEngine(AppState state, Action<string, string> logCallback, Action broadcastCallback)
    {
        _state = state;
        _logCallback = logCallback;
        _broadcastCallback = broadcastCallback;
        _vision = new ScreenVisionService();
        _input = new InputSimulatorService();
    }

    public (bool Ok, string Message) StartFishingBot(Action? onMinimizeRequested)
    {
        lock (_lifecycleLock) return StartFishingBotCore(onMinimizeRequested);
    }

    private (bool Ok, string Message) StartFishingBotCore(Action? onMinimizeRequested)
    {
        if (_trackerCleanupFailed)
            return (false, "Önceki mini-oyun yardımcısı kapatılamadı. func3.exe sürecini kapatıp uygulamayı yeniden açın.");
        if (_botTask is { IsCompleted: false })
            return (false, "Önceki balık oturumu henüz kapanıyor; temizliğin tamamlanmasını bekleyin.");
        if (_puzzleTask is { IsCompleted: false })
            return (false, "Balık otomasyonundan önce yapboz çözücüyü durdurun.");
        if (_state.Bot.IsRunning)
            return (false, "Balık otomasyonu zaten çalışıyor.");

        _botCts?.Dispose();
        _botCts = new CancellationTokenSource();
        var token = _botCts.Token;

        _state.Bot.IsRunning = true;
        _state.Bot.Status = "running";
        _state.Bot.Message = "Hedef ekran yakalanıyor ve şablon taraması başlatılıyor...";
        _state.Bot.LastStartedAt = DateTime.Now.ToString("HH:mm:ss");
        _sessionStartUtc = DateTime.UtcNow;
        _stopReason = null;
        _filterCache = null;   // her oturumda filtre hizalamasi yeniden kurulur
        _filterNextRetryUtc = DateTime.MinValue;
        _func3FailCount = 0;   // func3 güvenilirlik sayaçları her oturumda sıfırlanır
        _func3Disabled = false;
        _baitUsedThisSession = 0;
        _state.Activity.SessionRodCasts = 0;
        _state.Activity.CastsPerMinute = 0;
        _skipMiniGameGuardOnce = false;
        _lastOpenedAtCast = 0;
        _baselineBiteY = -1;
        _baselineFishKey = null;
        _lastBiteY = -1;
        _lastFishRead = "-";
        _miniGameScale = 1.0;
        _verifiedBilgiTab = null;
        _verifiedBilgiTitle = null;

        if (_state.Preferences.MinimizeOnStart)
        {
            onMinimizeRequested?.Invoke();
        }

        _logCallback("info", $"Otomasyon başlatıldı (Yem: {_state.Preferences.Bait}, Zırh: {_state.Preferences.Armor}, Tümünü Tut: {_state.Preferences.CatchAllFish}, Animasyon İptali: {_state.Preferences.CancelAnimation}).");
        _broadcastCallback();

        _botTask = Task.Run(async () =>
        {
            try { await RunFishingLoopAsync(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _stopReason = ex.Message;
                _logCallback("error", $"Balık oturumu sonlandırıldı: {ex.Message}");
            }
            finally
            {
                lock (_lifecycleLock)
                {
                    _state.Bot.IsRunning = false;
                    _state.Bot.Status = _state.Bot.IsPuzzleRunning ? "puzzle" : "idle";
                    _state.Bot.Message = _stopReason ?? "Balık oturumu kapandı; hazır.";
                    if (_stopReason is not null) _state.Bot.Status = "error";
                }
                _broadcastCallback();
            }
        });
        return (true, "Otomasyon başlatıldı.");
    }

    public (bool Ok, string Message) StopFishingBot()
    {
        lock (_lifecycleLock) return StopFishingBotCore();
    }

    private (bool Ok, string Message) StopFishingBotCore()
    {
        if (!_state.Bot.IsRunning)
            return (false, "Otomasyon zaten durdurulmuş durumda.");

        _botCts?.Cancel();
        // Keep Start disabled until the worker's finally has stopped its helper.
        _state.Bot.Status = "stopping";
        _state.Bot.Message = "Otomasyon durduruluyor; yardımcı süreç temizleniyor...";
        _state.Bot.LastStoppedAt = DateTime.Now.ToString("HH:mm:ss");

        _logCallback("warn", "Balık otomasyonu durduruldu.");
        _broadcastCallback();
        return (true, "Otomasyon durduruldu.");
    }

    public (bool Ok, string Message) StartPuzzleBot()
    {
        lock (_lifecycleLock) return StartPuzzleBotCore();
    }

    private (bool Ok, string Message) StartPuzzleBotCore()
    {
        if (_trackerCleanupFailed)
            return (false, "Önceki mini-oyun yardımcısının temizliği başarısız; uygulamayı yeniden açın.");
        if (_botTask is { IsCompleted: false })
            return (false, "Yapboz çözücüden önce balık otomasyonunu durdurun.");
        if (_puzzleTask is { IsCompleted: false })
            return (false, "Önceki yapboz oturumu henüz kapanıyor.");

        if (_state.Bot.IsPuzzleRunning)
            return (false, "Yapboz çözücü zaten çalışıyor.");

        _puzzleCts?.Dispose();
        _puzzleCts = new CancellationTokenSource();
        var token = _puzzleCts.Token;

        _state.Bot.IsPuzzleRunning = true;
        _state.Bot.Status = "puzzle";
        _state.Bot.Message = "Yapboz (Puzzle) tahtası ekranda aranıyor...";

        _logCallback("info", $"Yapboz çözücü başlatıldı (Hamle Gecikmesi: {_state.TimeSettings.PuzzleActionDelay} ms).");
        _broadcastCallback();

        _puzzleTask = Task.Run(async () =>
        {
            try { await RunPuzzleLoopAsync(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { _logCallback("error", $"Yapboz oturumu sonlandırıldı: {ex.Message}"); }
            finally
            {
                lock (_lifecycleLock)
                {
                    _state.Bot.IsPuzzleRunning = false;
                    _state.Bot.Status = "idle";
                }
                _broadcastCallback();
            }
        });
        return (true, "Yapboz botu başlatıldı.");
    }

    public (bool Ok, string Message) StopPuzzleBot()
    {
        if (!_state.Bot.IsPuzzleRunning)
            return (false, "Yapboz botu çalışmıyor.");

        _puzzleCts?.Cancel();
        _state.Bot.IsPuzzleRunning = false;
        _state.Bot.Status = _state.Bot.IsRunning ? "running" : "idle";
        _state.Bot.Message = _state.Bot.IsRunning ? "Balık otomasyonu aktif" : "Hazır (Beklemede)";

        _logCallback("warn", "Yapboz botu durduruldu.");
        _broadcastCallback();
        return (true, "Yapboz botu durduruldu.");
    }

    public void ScanPuzzleBoardOnce()
    {
        var fullScreen = _vision.GetFullScreenBounds();
        var board = _vision.FindAnyTemplate(new[] { "yapboz.png", "bosyapboz.png", "ypbz.png" }, fullScreen, 45, useFunc1Fallback: true);
        if (board.HasValue)
        {
            _logCallback("success", $"Yapboz tahtası tespit edildi: ({board.Value.Location.X}, {board.Value.Location.Y}) [{board.Value.MatchedTemplate}].");
        }
        else
        {
            _logCallback("warn", "Ekranda aktif yapboz tahtası (yapboz.png / bosyapboz.png) bulunamadı.");
        }
        _broadcastCallback();
    }

    public void GrillFishOnce()
    {
        var (hWnd, _, _) = _vision.FindTargetWindow();
        if (hWnd != nint.Zero)
            _input.FocusWindow(hWnd);

        var fullScreen = _vision.GetFullScreenBounds();
        int moved = OpenOrProcessInventoryFish(fullScreen, maxClicks: 6);
        _logCallback("info", moved > 0
            ? $"Envanter tarandı -> {moved} adet balık işlendi/açıldı."
            : "Envanterde işlenecek balık şablonu bulunamadı.");
        _broadcastCallback();
    }

    public void BuyBaitOnce()
    {
        var (hWnd, _, _) = _vision.FindTargetWindow();
        if (hWnd != nint.Zero)
            _input.FocusWindow(hWnd);

        var fullScreen = _vision.GetFullScreenBounds();
        var shop = _vision.FindTemplate("dukkan.png", fullScreen, 45, useFunc1Fallback: true);
        var baitCandidates = GetSelectedBaitTemplates();
        var baitInShop = _vision.FindAnyTemplate(baitCandidates, fullScreen, 48, useFunc1Fallback: true);

        if (shop.HasValue && baitInShop.HasValue)
        {
            _input.HoverAndRightClick(baitInShop.Value.Location.X, baitInShop.Value.Location.Y, 1, _state.TimeSettings.MouseSpeed, _state.TimeSettings.BaitClickDelay);
            _logCallback("success", $"Market penceresinde '{_state.Preferences.Bait}' bulundu ve satın alındı ({baitInShop.Value.Location.X}, {baitInShop.Value.Location.Y}).");
        }
        else
        {
            _logCallback("warn", "Balıkçı dükkanı (dukkan.png) açık değil veya seçili yem markette görünmüyor.");
        }
        _broadcastCallback();
    }

    public async Task ShutdownAsync()
    {
        Task[] workers;
        lock (_lifecycleLock)
        {
            _botCts?.Cancel();
            _puzzleCts?.Cancel();
            workers = new[] { _botTask, _puzzleTask }.OfType<Task>().ToArray();
        }
        await Task.WhenAll(workers);
        _botCts?.Dispose();
        _puzzleCts?.Dispose();
    }

    /// <summary>
    /// Diagnostic snapshot: which anchor templates currently match on screen, plus the
    /// resolved filter/mini-game geometry. Exposed through <c>/agent/debug/scan</c>.
    /// </summary>
    public Dictionary<string, object?> ScanDiagnostics()
    {
        var screen = _vision.GetFullScreenBounds();
        string[] anchors =
        {
            "sohbetprotokolu.png", "protokol.png", "sohbet2.png", "sohbet.png",
            "bilgi.png", "bilgi2.png", "pet.png", "petAyar.png",
            "sohbetAyar.png", "soltaraf.png", "sagtaraf.png",
            "miniGameOrta.png", "minioyun.png", "su_anki_yemi.png",
            "fishing.png", "olta.png", "solucan.png", "solucan100.png",
            "envanter.png", "env1.png", "env2.png", "burada.png", "harita.png"
        };

        var matches = _vision.ScanTemplates(anchors, screen, 28)
            .Select(m => new { template = m.Template, x = m.Location.X, y = m.Location.Y })
            .ToList();

        var fishMatches = new List<object>();
        foreach (var kv in ChatFishTemplates)
        {
            var hit = _vision.FindAnyTemplate(kv.Value, screen, 28);
            if (hit.HasValue)
                fishMatches.Add(new { fish = kv.Key, template = hit.Value.MatchedTemplate, x = hit.Value.Location.X, y = hit.Value.Location.Y });
        }

        var mg = TryLocateMiniGameCenter(screen);
        var (winHandle, winBounds, winTitle) = _vision.FindTargetWindow();

        return new Dictionary<string, object?>
        {
            ["screen"] = new { width = screen.Width, height = screen.Height },
            ["targetWindow"] = new { handle = winHandle.ToInt64(), title = winTitle, x = winBounds.X, y = winBounds.Y, width = winBounds.Width, height = winBounds.Height },
            ["anchors"] = matches,
            ["chatFish"] = fishMatches,
            ["miniGameCenter"] = mg.HasValue ? new { x = mg.Value.X, y = mg.Value.Y } : null,
            ["filterOffset"] = new { x = _state.Preferences.PetFilterOffsetX, y = _state.Preferences.PetFilterOffsetY, width = _state.Preferences.PetFilterWidth, height = _state.Preferences.PetFilterHeight },
            ["sohbetDuzelt"] = _state.Preferences.SohbetDuzelt,
            ["catchAllFish"] = _state.Preferences.CatchAllFish,
            ["strictFilterWhenUnidentified"] = _state.Preferences.StrictFilterWhenUnidentified
        };
    }

    /// <summary>
    /// Writes a PNG of the current screen for diagnosis. Exposed through
    /// <c>/agent/debug/screenshot</c>.
    /// </summary>
    public string? SaveDiagnosticScreenshot(string filePath)
        => _vision.CaptureScreenshot(filePath);

    /// <summary>
    /// Tarama sonucunu insan-okur biçimde olay loguna yazar. Arayüzdeki
    /// "Ekranı Tara" düğmesi bunu çağırır; port veya harici script gerekmez.
    /// </summary>
    public void LogScanDiagnostics()
    {
        var screen = _vision.GetFullScreenBounds();
        var (winHandle, winBounds, winTitle) = _vision.FindTargetWindow();
        var mg = TryLocateMiniGameCenter(screen);
        var gameFrame = GetGameFrame();
        _vision.RefreshUiScale();

        _logCallback("info",
            $"TANI | ekran {screen.Width}x{screen.Height} | oyun penceresi {gameFrame.Width}x{gameFrame.Height} " +
            $"@({gameFrame.X},{gameFrame.Y}) [{winTitle}] | arayüz ölçeği {_vision.UiScale:0.###}");

        string[] anchors =
        {
            "sohbetprotokolu.png", "protokol.png", "sohbet2.png",
            "bilgi.png", "bilgi2.png", "pet.png", "petAyar.png", "sohbetAyar.png",
            "miniGameOrta.png", "minioyun.png", "su_anki_yemi.png",
            "fishing.png", "olta.png", "solucan.png", "solucan100.png",
            "envanter.png", "env1.png", "env2.png", "burada.png"
        };

        var hits = new List<(string Template, Point Location)>();
        foreach (var anchor in anchors)
        {
            var pt = _vision.FindTemplateQuick(anchor, screen, 28);
            if (pt.HasValue)
                hits.Add((anchor, pt.Value));
        }

        if (hits.Count == 0)
        {
            _logCallback("warn", "TANI | hiçbir anchor eşleşmedi — DPI ölçeklemesi veya çözünürlük sorunu olabilir.");
        }
        else
        {
            var parts = hits.Select(h => $"{Path.GetFileNameWithoutExtension(h.Template)}=({h.Location.X},{h.Location.Y})");
            _logCallback("info", "TANI | anchor: " + string.Join("  ", parts));
        }

        // Balık taraması filtre bölgesi biliniyorsa SADECE orada yapılır —
        // tüm ekran taranırsa envanter ikonları balık sanılır (eski hata).
        var fishRegion = _filterCache?.Region ?? screen;
        bool filterKnown = _filterCache is not null;
        var fishHits = new List<string>();
        foreach (var kv in ChatFishTemplates)
        {
            var hit = _vision.FindAnyTemplateQuick(kv.Value, fishRegion, 28);
            if (hit.HasValue)
                fishHits.Add($"{kv.Key}=({hit.Value.Location.X},{hit.Value.Location.Y})");
        }
        _logCallback(fishHits.Count > 0 ? "success" : "warn",
            fishHits.Count > 0
                ? $"TANI | {(filterKnown ? "filtre bölgesinde" : "tüm ekranda (filtre bölgesi yok)")} balık: " + string.Join("  ", fishHits)
                : $"TANI | {(filterKnown ? "filtre bölgesinde" : "tüm ekranda (filtre bölgesi yok)")} hiçbir balık şablonu bulunamadı.");

        _logCallback(mg.HasValue ? "success" : "warn",
            mg.HasValue
                ? $"TANI | mini-oyun merkezi = ({mg.Value.X},{mg.Value.Y})"
                : "TANI | mini-oyun bulunamadı (doğru: ekranda mini-oyun yoksa).");

        var ctx = _filterCache;
        _logCallback("info",
            $"TANI | filtre bölgesi {(ctx is null || ctx.Region.IsEmpty ? "henüz kurulmadı / boş" : $"({ctx.Region.Left},{ctx.Region.Top} {ctx.Region.Width}x{ctx.Region.Height}) güvenilir={ctx.Trusted}, alt kenar y={ctx.Region.Bottom}")} " +
            $"| sohbet={_state.Preferences.SohbetDuzelt} | tümünüTut={_state.Preferences.CatchAllFish}");

        _broadcastCallback();
    }

    private string[] GetSelectedBaitTemplates()
    {
        if (BaitTemplates.TryGetValue(_state.Preferences.Bait, out var list))
            return list;
        return BaitTemplates["Solucan_100"];
    }

    private string[] GetSelectedArmorTemplates()
    {
        if (ArmorTemplates.TryGetValue(_state.Preferences.Armor, out var list))
            return list;
        return ArmorTemplates["Kesis_Plaka"];
    }

    /// <summary>
    /// Mini-oyun çember bölgesini arayüz ölçeğine göre üretir. 200x200 referans
    /// (1920x1080); pencere küçükse çember de küçüktür.
    /// </summary>
    private double _miniGameScale = 1.0;
    private Point? _verifiedBilgiTab;
    private Point? _verifiedBilgiTitle;

    private Rectangle BuildCircleRegion(Point center)
        => FishingDecisions.CircleRegion(center, _miniGameScale);

    /// <summary>
    /// Oyun penceresine odağı verir ve doğrular. Tuş gönderimlerinden önce
    /// çağrılmazsa girdiler kendi penceremize veya hiçbir yere gider — bu yüzden
    /// P/L tuşları gönderilse bile pet/sohbet açılmıyordu.
    /// </summary>
    private bool EnsureGameFocused()
    {
        var (hWnd, _, _) = _vision.FindTargetWindow();
        if (hWnd == nint.Zero)
            return false;

        if (_input.EnsureForeground(hWnd))
            return true;

        _input.FocusWindow(hWnd);
        return _input.EnsureForeground(hWnd, attempts: 1);
    }

    /// <summary>
    /// Oyun penceresi odakta değilse odaklar; sonucu loglar.
    /// </summary>
    private async Task<bool> EnsureGameFocusedAsync(CancellationToken ct, int settleMs = 90)
    {
        bool ok = EnsureGameFocused();
        if (!ok)
            _logCallback("warn", "Oyun penceresi öne alınamadı — tuşlar hedefe gitmeyebilir.");

        await Task.Delay(settleMs, ct);
        return ok;
    }

    /// <summary>Finds the real Pet title without excluding the inventory side of the game.</summary>
    private Point? FindPetWindowAnchor(Rectangle searchBounds)
    {
        // Strict glyph verification distinguishes Pet from inventory titles;
        // excluding the right-hand strip also excluded real Pet windows there.
        var area = Rectangle.Intersect(searchBounds, GetGameFrame());
        return _vision.FindUiTemplateStrict("pet.png", area, 28);
    }

    private (Point? ChatTitle, Point? ActiveBilgi, Point? InactiveBilgi, bool HasDirectTitle) FindChatWindowState(
        Rectangle searchBounds, Point? petAnchor = null)
    {
        var area = Rectangle.Intersect(searchBounds, GetGameFrame());
        Point? title = null;
        foreach (var template in ChatProtocolTemplates)
        {
            var match = _vision.FindUiTemplateStrictMatch(template, area, 28, knownScaleOnly: true);
            if (match is null) continue;
            title = FishingDecisions.CanonicalChatTitle(match.Location, template, match.Scale);
            break;
        }
        if (!title.HasValue) return (null, null, null, false);
        // Never combine a title from one window with a Bilgi tab elsewhere.
        var tabs = Rectangle.Intersect(area, new Rectangle(
            title.Value.X - (int)Math.Round(200 * _vision.UiScale),
            title.Value.Y + (int)Math.Round(5 * _vision.UiScale),
            (int)Math.Round(600 * _vision.UiScale),
            (int)Math.Round(42 * _vision.UiScale)));
        var tab = _vision.FindChatTabGlyph(tabs);
        if (!tab.HasValue) return (title, null, null, true);
        // A translucent background changes while the character/water animates.
        // Keep the startup selection while the observed title/tab stay in place.
        // Reading the next cast must not click the tab or reset the chat scroll.
        bool verified = FishingDecisions.IsBilgiActivationCurrent(
            _verifiedBilgiTitle, _verifiedBilgiTab, title.Value, tab.Value);
        return verified ? (title, tab, null, true) : (title, null, tab, true);
    }

    private async Task RememberBilgiActivationAsync(Rectangle bounds, Point? petAnchor, CancellationToken ct)
    {
        await Task.Delay(150, ct);
        var state = FindChatWindowState(bounds, petAnchor);
        var tab = state.ActiveBilgi ?? state.InactiveBilgi;
        if (!tab.HasValue) return;
        _verifiedBilgiTab = tab;
        _verifiedBilgiTitle = state.ChatTitle;
        _logCallback("info", $"Bilgi sekmesi hedeflenip yeniden bulundu: ({tab.Value.X},{tab.Value.Y}).");
    }

    private async Task<Point?> PressKeyUntilVisibleAsync(
        string keyName, byte vk, byte scanCode, string[] visibleTemplates,
        Rectangle searchBounds, int maxPresses, CancellationToken ct, double watchSeconds = 3.0, Point? petAnchor = null)
    {
        bool isPetKey = string.Equals(keyName, "p", StringComparison.OrdinalIgnoreCase);
        bool isChatKey = string.Equals(keyName, "l", StringComparison.OrdinalIgnoreCase);

        Point? CheckVisibleStrict()
        {
            if (isPetKey)
                return FindPetWindowAnchor(searchBounds);
            if (isChatKey)
                return FindChatWindowState(searchBounds, petAnchor).ChatTitle;
            return _vision.FindAnyUiTemplateStrict(visibleTemplates, searchBounds, 28)?.Location;
        }

        // Zaten gerçekten görünüyorsa hiç basma — basmak pencereyi kapatır (toggle).
        var already = CheckVisibleStrict();
        if (already.HasValue)
            return already.Value;

        for (int press = 0; press < maxPresses && !ct.IsCancellationRequested; press++)
        {
            var recheck = CheckVisibleStrict();
            if (recheck.HasValue)
                return recheck.Value;

            bool focused = EnsureGameFocused();
            await Task.Delay(60, ct);

            var (hw, _, _) = _vision.FindTargetWindow();
            if (hw == nint.Zero) return null;
            ct.ThrowIfCancellationRequested();
            if (focused && press % 2 == 0)
            {
                _input.SendKey(keyName, vk);
            }
            else if (hw != nint.Zero)
            {
                _input.PostKeyToWindow(hw, vk, scanCode);
            }

            var watchUntil = DateTime.UtcNow + TimeSpan.FromSeconds(watchSeconds);

            while (DateTime.UtcNow < watchUntil && !ct.IsCancellationRequested)
            {
                await Task.Delay(120, ct);
                var hit = CheckVisibleStrict();
                if (hit.HasValue)
                    return hit.Value;

                // sohbet.png is only an 8x8 gray tile. It cannot identify
                // a protocol button reliably and must not authorize a click.
                // One toggle per attempt. A second delivery at 480 ms could
                // close a window that opened successfully but was not detected.
            }

            _logCallback("info",
                $"{keyName.ToUpper()} gönderildi ama pencere açılmadı ({press + 1}/{maxPresses}) — " +
                $"{watchSeconds:0.#} sn sonra tekrar denenecek.");
        }

        return null;
    }

    private Point? TryLocateMiniGameCenter(Rectangle searchBounds)
    {
        // Verify a title AND water inside the same game window. Never accept a
        // generic brown/blue tile, or assume the game lives above desktop y=420.
        var area = Rectangle.Intersect(searchBounds, GetGameFrame());
        if (area.Width < 80 || area.Height < 80) return null;
        foreach (var (name, offsetX, offsetY) in new[]
        {
            ("su_anki_yemi.png", 10, 95), ("minioyun.png", 85, 115)
        })
        {
            var match = _vision.FindUiTemplateStrictMatch(name, area, 28, knownScaleOnly: true);
            if (match is null) continue;
            var center = new Point(match.Location.X + (int)Math.Round(offsetX * match.Scale),
                                   match.Location.Y + (int)Math.Round(offsetY * match.Scale));
            var circle = FishingDecisions.CircleRegion(center, match.Scale);
            if (!area.Contains(circle) || !_vision.HasMiniGameWater(circle)) continue;
            _miniGameScale = match.Scale;
            return center;
        }
        return null;
    }

    private bool IsMiniGameOpenNear(Rectangle circleRegion)
    {
        var area = Rectangle.Intersect(GetGameFrame(), Rectangle.Inflate(circleRegion, 120, 120));
        // Water alone is insufficient: a matching title must still be nearby.
        return _vision.HasMiniGameWater(circleRegion) &&
            (_vision.FindUiTemplateStrict("su_anki_yemi.png", area, 28, knownScaleOnly: true).HasValue ||
             _vision.FindUiTemplateStrict("minioyun.png", area, 28, knownScaleOnly: true).HasValue);
    }

    private async Task RunFishingLoopAsync(CancellationToken ct)
    {
        int mouseSpeed = Math.Clamp(_state.TimeSettings.MouseSpeed, 1, 15);
        Point? cachedRodPos = null;
        string cachedRodTpl = "fishing.png";
        bool chatSetupLoggedThisSession = false;

        bool waitingForGameLogged = false;
        while (_vision.FindTargetWindow().Handle == nint.Zero)
        {
            if (!waitingForGameLogged)
            {
                _logCallback("warn", "Oyun penceresi bulunamadı; oyun açılana kadar bekleniyor.");
                waitingForGameLogged = true;
            }
            await Task.Delay(1000, ct);
        }
        ct.ThrowIfCancellationRequested();

        // Arayüz ölçeğini oyun penceresinden hesapla (şablonlar 1920x1080 referansında).
        _vision.RefreshUiScale();
        _logCallback("info", $"Arayüz ölçeği: {_vision.UiScale:0.###} (oyun penceresi {GetGameFrame().Width}x{GetGameFrame().Height})");

        // Oturum başında bir kez P/L hazırlığı: kullanıcı isteği — bot başlar
        // başlamaz pet ve sohbet pencereleri açılıp konumlandırılsın.
        try
        {
            await GetFilterContextAsync(GetGameFrame(), mouseSpeed, pressLIfMissing: true, forceRefresh: true, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // P/L hazırlığı bir süre aldığı için odağı oyuna geri ver.
        EnsureGameFocused();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Tur faz süreleri — HANDOFF kuralı: tahmin etme, logdan ölç.
                var cycleSw = Stopwatch.StartNew();
                var prepSw = Stopwatch.StartNew();

                // STEP 0: Locate and focus target window, always search full screen (0,0,1920,1080) like _qugFR.Vd_6qheZ6
                var (hWnd, _, _) = _vision.FindTargetWindow();
                if (hWnd == nint.Zero || !EnsureGameFocused())
                {
                    _state.Bot.Message = "Oyun penceresi/odağı bekleniyor...";
                    _broadcastCallback();
                    await Task.Delay(1000, ct);
                    continue;
                }
                ct.ThrowIfCancellationRequested();
                var searchBounds = GetGameFrame();

                // YEM HARCAMA LİMİTİ (orijinal M2Fish "Yem_Harcama_Limiti"):
                // her olta atışında 1 yem harcanır; sayaç limite ulaştığında
                // bot güvenli şekilde durdurulur.
                if (_state.Preferences.BaitSpendLimit &&
                    _baitUsedThisSession >= Math.Max(1, _state.Preferences.BaitSpendLimitCount))
                {
                    _logCallback("warn",
                        $"Yem harcama limitine ulaşıldı ({_baitUsedThisSession}/{_state.Preferences.BaitSpendLimitCount}) -> otomasyon durduruluyor.");
                    _state.Bot.Message = $"Yem limiti doldu ({_baitUsedThisSession} yem kullanıldı) — otomasyon durduruldu.";
                    _broadcastCallback();
                    StopFishingBot();
                    break;
                }

                // KARAKTER DİRLTME ("Burada Yeniden Başla", burada.png):
                // yalnızca güvenli bölge + tam harf doğrulaması ile (eski serbest
                // arama rastgele yazılarla eşleşip sahte tıklama yapıyordu).
                if (_state.Preferences.ReviveOnDeath && await TryReviveIfDeadAsync(searchBounds, mouseSpeed, ct))
                    continue;

                // TİCARET KAPATMA (orijinal _qugFR.CepO0Cm): başka bir oyuncu
                // ticaret penceresi açarsa kapat — açıkken oltaya/envantere
                // giden tıklamalar kilitleniyor.
                if (_state.Preferences.CloseTrade && await CloseTradeWindowIfOpenAsync(searchBounds, mouseSpeed, ct))
                    continue;

                // Guard: If the mini-game window is ALREADY open on screen, handle it first before touching bait/rod!
                // Skip only immediately after a verified completion. A real game
                // left open by a stopped session must also be handled before the first cast.
                var existingMiniGame = _skipMiniGameGuardOnce
                    ? null
                    : TryLocateMiniGameCenter(searchBounds);
                _skipMiniGameGuardOnce = false;
                if (existingMiniGame.HasValue)
                {
                    var activeCenter = existingMiniGame.Value;
                    var activeCircle = BuildCircleRegion(activeCenter);
                    _state.Bot.Message = $"Açık mini-oyun algılandı ({activeCenter.X},{activeCenter.Y}) -> Tamamlanıyor...";
                    _broadcastCallback();

                    if (!_state.Preferences.CatchAllFish)
                    {
                        _logCallback("warn", "Önceki turdan açık mini-oyun: bu atışa ait seçili balık doğrulanmadığı için kapatılıyor.");
                        await CloseVerifiedMiniGameAsync(activeCircle, mouseSpeed, ct);
                        await FinishMiniGameAsync(new(MiniGameOutcome.ClosedUnverified, 0), activeCircle, searchBounds, mouseSpeed, ct);
                    }
                    else
                    {
                        var recovered = await ExecuteMiniGameCatchLoopAsync(activeCircle, searchBounds, mouseSpeed, ct);
                        await FinishMiniGameAsync(recovered, activeCircle, searchBounds, mouseSpeed, ct);
                    }
                    continue;
                }

                // NOT: Karakter diriltme (burada.png) tespiti kaldırıldı — 107x12 metin
                // şablonu ekrandaki rastgele yazılarla eşleşip sahte tıklama yapıyordu.

                // STEP 0.5: Pencere hazırlığı — REA bulgusu: orijinal M2Fish
                // (B408BF9HoKND/T46jgRaWtqs) ana döngüde ASLA P/L basmaz; hazırlık
                // yalnızca oturum başında yapılır. Buradaki çağrı hafif modda
                // çalışır: önbellek geçerliyse anında döner; hazırlık başarısızsa
                // en fazla 45 sn'de bir ve tuş başına 1 basışla yeniden dener —
                // "her balık tutma aşamasında P ve L'ye basıyor" davranışı böylece
                // ortadan kalkar.
                FilterContext filterCtx = new(Rectangle.Empty, Trusted: false, ChatAnchor: null, PetAnchor: null);
                filterCtx = await GetFilterContextAsync(searchBounds, mouseSpeed, pressLIfMissing: true, forceRefresh: false, ct, lightRetry: true);
                if (!chatSetupLoggedThisSession)
                {
                    chatSetupLoggedThisSession = true;
                    _logCallback("info",
                        $"Filtre hazır: bölge ({filterCtx.Region.Left},{filterCtx.Region.Top} {filterCtx.Region.Width}x{filterCtx.Region.Height}) | " +
                        $"güvenilir={filterCtx.Trusted} | Bilgi={filterCtx.ChatAnchor?.ToString() ?? "yok"} | Pet={filterCtx.PetAnchor?.ToString() ?? "yok"} | " +
                        $"oyun penceresi {GetGameFrame().Width}x{GetGameFrame().Height} | tümünüTut={_state.Preferences.CatchAllFish}");
                    _broadcastCallback();
                }

                if (!_state.Preferences.CatchAllFish && !filterCtx.Trusted)
                {
                    _stopReason = "Seçili balık filtresi hazırlanamadı: Bilgi sekmesi/hizalama doğrulanamadı. Balık tutulmadı.";
                    _logCallback("error", _stopReason);
                    StopFishingBot();
                    ct.ThrowIfCancellationRequested();
                }

                // Open visible inventory fish once every five casts. Catch counters
                // cannot gate this: helper exit no longer fabricates catch success.
                if (_state.Preferences.OpenCaughtFish &&
                    _state.Activity.SessionRodCasts > 0 &&
                    (_state.Activity.SessionRodCasts % 5 == 0) &&
                    _state.Activity.SessionRodCasts != _lastOpenedAtCast)
                {
                    _lastOpenedAtCast = _state.Activity.SessionRodCasts;
                    _state.Bot.Message = "Envanterdeki tutulan balıklar kontrol ediliyor...";
                    _broadcastCallback();
                    int opened = OpenOrProcessInventoryFish(searchBounds, maxClicks: 4);
                    if (opened > 0)
                    {
                        _logCallback("info", $"Envanterdeki {opened} adet balık sağ tıklanarak açıldı.");
                        await Task.Delay(Random.Shared.Next(120, 210), ct);
                    }
                }

                // STEP 2: Find Bait in Inventory / Skill Bar and Hover + Right-Click ONCE (_qugFR.ACWF6NGUU + _qugFR.irONK2zBK7Bc)
                _state.Bot.Message = $"Ekranda yem aranıyor ({_state.Preferences.Bait})...";
                _broadcastCallback();

                var baitTemplates = GetSelectedBaitTemplates();
                // Hızlı arama: yem ikonu sabit konumdadır, UiScale adayları güvenilir —
                // tam kaskad + func1 yedeği tur başına ~0,3-0,8 sn yiyordu.
                var foundBait = _vision.FindAnyTemplateQuick(baitTemplates, searchBounds, 32);

                // If bait isn't visible yet, ensure inventory is open and check inventory tabs 1 & 2
                if (!foundBait.HasValue)
                {
                    var invHeader = _vision.FindAnyTemplate(new[] { "envanter.png", "envanter1.png", "envanter2.png", "envanterText.png", "ekipman.png" }, searchBounds, 30);
                    if (!invHeader.HasValue)
                    {
                        var invIcon = _vision.FindTemplate("envanterIcon.png", searchBounds, 30);
                        if (invIcon.HasValue)
                        {
                            _input.HoverAndLeftClick(invIcon.Value.X, invIcon.Value.Y, 1, mouseSpeed, 150);
                        }
                        else
                        {
                            _input.SendKey("i", 0x49);
                        }
                        await Task.Delay(400, ct);
                        foundBait = _vision.FindAnyTemplate(baitTemplates, searchBounds, 32, useFunc1Fallback: true);
                    }
                }

                // If still not found on current inventory tab, check page 2 (env2.png) then page 1 (env1.png)
                if (!foundBait.HasValue)
                {
                    var env2 = _vision.FindTemplate("env2.png", searchBounds, 30);
                    if (env2.HasValue)
                    {
                        _input.HoverAndLeftClick(env2.Value.X, env2.Value.Y, 1, mouseSpeed, 150);
                        await Task.Delay(350, ct);
                        foundBait = _vision.FindAnyTemplate(baitTemplates, searchBounds, 32, useFunc1Fallback: true);
                    }

                    if (!foundBait.HasValue)
                    {
                        var env1 = _vision.FindTemplate("env1.png", searchBounds, 30);
                        if (env1.HasValue)
                        {
                            _input.HoverAndLeftClick(env1.Value.X, env1.Value.Y, 1, mouseSpeed, 150);
                            await Task.Delay(350, ct);
                            foundBait = _vision.FindAnyTemplate(baitTemplates, searchBounds, 32, useFunc1Fallback: true);
                        }
                    }
                }

                if (!foundBait.HasValue)
                {
                    if (_state.Preferences.BuyBaitWhenEmpty)
                    {
                        BuyBaitOnce();
                        await Task.Delay(500, ct);
                        foundBait = _vision.FindAnyTemplate(baitTemplates, searchBounds, 32, useFunc1Fallback: true);
                    }

                    if (!foundBait.HasValue)
                    {
                        _state.Bot.Message = $"Ekranda yem ({_state.Preferences.Bait}) bekleniyor... (Envanteri açık tutun)";
                        _logCallback("warn", $"Ekranda yem şablonu ({string.Join(", ", baitTemplates)}) bulunamadı. 2 sn sonra tekrar taranacak.");
                        _broadcastCallback();
                        await Task.Delay(2000, ct);
                        continue;
                    }
                }

                // Hover over the bait slot, wait Yem_Tiklama_Bekleme, then right-click ONCE (_qugFR.irONK2zBK7Bc @ 0x140ab6de0)
                var baitPt = foundBait.Value.Location;
                int minRand = Math.Clamp(_state.TimeSettings.RandomDelayMin, 10, 120);
                int maxRand = Math.Clamp(Math.Max(minRand + 15, _state.TimeSettings.RandomDelayMax), 25, 160);
                int castMicroJitter = Random.Shared.Next(minRand, maxRand + 1);
                int hoverDelay = Math.Clamp(_state.TimeSettings.BaitClickDelay + Random.Shared.Next(-15, 25), 80, 400);
                _state.Bot.Message = $"1/4 Yem takılıyor ({baitPt.X}, {baitPt.Y}) [{foundBait.Value.MatchedTemplate}]...";
                _broadcastCallback();

                _input.HoverAndRightClick(
                    baitPt.X + Random.Shared.Next(-1, 2),
                    baitPt.Y + Random.Shared.Next(-1, 2),
                    1, mouseSpeed, hoverDelay);

                // Yem -> Olta atış süresi mikro-randomizasyonu (örn. bir tur ~0.30 sn, diğer tur ~0.35-0.40 sn)
                int yemOltaDelay = Math.Clamp(_state.TimeSettings.BaitClickDelay + castMicroJitter, 100, 480);
                await Task.Delay(yemOltaDelay, ct);

                // STEP 3: Find Fishing Icon (fishing.png / olta.png) and Cast Rod ONCE (_qugFR.B22zq2QaS / _qugFR.OC978tqEV3P)
                var rodMatch = _vision.FindAnyTemplateQuick(new[] { "fishing.png", "olta.png", "balikcilik.png", "karbonolta.png" }, searchBounds, 32);
                Point rodPt;
                string rodTplName;

                if (rodMatch.HasValue)
                {
                    rodPt = rodMatch.Value.Location;
                    rodTplName = rodMatch.Value.MatchedTemplate;
                    cachedRodPos = rodPt;
                    cachedRodTpl = rodTplName;
                }
                else if (cachedRodPos.HasValue)
                {
                    rodPt = cachedRodPos.Value;
                    rodTplName = cachedRodTpl;
                }
                else
                {
                    _state.Bot.Message = "Ekranda olta / balıkçılık simgesi (fishing.png / olta.png) aranıyor...";
                    _logCallback("warn", "Yem takıldı ancak ekranda balıkçılık simgesi (fishing.png / olta.png) bulunamadı, Space tuşu gönderiliyor.");
                    _broadcastCallback();
                    _input.SendKey("{SPACE}", 0x20);
                    rodPt = Point.Empty;
                    rodTplName = "SPACE";
                }

                if (rodPt != Point.Empty)
                {
                    _state.Bot.Message = $"2/4 Olta simgesine tıklanıyor ({rodPt.X}, {rodPt.Y}) [{rodTplName}]...";
                    _broadcastCallback();

                    int rodClickHover = Random.Shared.Next(105, 160);
                    int rx = rodPt.X + Random.Shared.Next(-1, 2);
                    int ry = rodPt.Y + Random.Shared.Next(-1, 2);

                    if (rodTplName.Contains("fishing", StringComparison.OrdinalIgnoreCase) ||
                        rodTplName.Contains("balikcilik", StringComparison.OrdinalIgnoreCase))
                    {
                        _input.HoverAndRightClick(rx, ry, 1, mouseSpeed, rodClickHover);
                    }
                    else
                    {
                        _input.HoverAndLeftClick(rx, ry, 1, mouseSpeed, rodClickHover);
                    }
                }

                // Move cursor slightly away from the skill icon so tooltip doesn't obscure anything
                _input.MoveMouse(
                    Math.Max(10, rodPt.X - Random.Shared.Next(50, 72)),
                    Math.Max(10, rodPt.Y - Random.Shared.Next(50, 72)),
                    mouseSpeed);

                _state.Activity.SessionRodCasts++;
                _state.Activity.RodCastsTotal++;
                _baitUsedThisSession++; // her atışta 1 yem harcanır (Yem_Harcama_Limiti sayacı)
                var elapsedMin = Math.Max(0.1, (DateTime.UtcNow - _sessionStartUtc).TotalMinutes);
                _state.Activity.CastsPerMinute = Math.Round(_state.Activity.SessionRodCasts / elapsedMin, 1);

                string baitLimitInfo = _state.Preferences.BaitSpendLimit
                    ? $" | yem {_baitUsedThisSession}/{_state.Preferences.BaitSpendLimitCount}"
                    : "";
                _logCallback("info", $"Olta atıldı (#{_state.Activity.SessionRodCasts}) -> Yem: {foundBait.Value.MatchedTemplate} ({baitPt.X},{baitPt.Y}) | Olta: {rodTplName} ({rodPt.X},{rodPt.Y}) [yem->olta {yemOltaDelay / 1000.0:0.00} sn, hazırlık {prepSw.Elapsed.TotalSeconds:0.0} sn{baitLimitInfo}]");
                _broadcastCallback();
                prepSw.Stop();

                // STEP 4: Wait 2-3+ seconds for Bite / Chat Filter & Mini-Game Window (_qugFR.T46jgRaWtqs -> _qugFR.YO5BoPlD3Hi)
                _state.Bot.Message = _state.Preferences.CatchAllFish
                    ? "3/4 Olta suda -> Mini-oyun ekranının açılması bekleniyor (2-3 sn)..."
                    : "3/4 Olta suda -> Bilgi sekmesinde seçili balık filtresi ve mini-oyun bekleniyor...";
                _broadcastCallback();

                var waitSw = Stopwatch.StartNew();
                Point? miniGameCenter = null;
                string? detectedFishName = null;
                bool wantedFishConfirmed = false;
                bool skipUnwantedFish = false;
                long biteFirstSeenMs = -1;

                // Olta atıldıktan sonra 170-210 ms bekle ki olta atış mesajları ekrana otursun,
                // ardından ekranda kalan eski ısırık satırının konumunu ve ismini kaydet.
                await Task.Delay(Random.Shared.Next(170, 210), ct);
                CaptureBiteBaseline(filterCtx.Region, searchBounds);

                // NOT: Filtre bağlamı STEP 0.5'te hazırlandı; burada yeniden P/L
                // akışı ÇALIŞTIRILMAZ (REA: orijinal de ısırık bekleme sırasında
                // pencere hazırlığı yapmaz — bu çağrı ısırık penceresinde tuş
                // basıp balık kaçırmaya yol açıyordu).
                if (!_state.Preferences.CatchAllFish && _filterCache is null)
                {
                    if (filterCtx.Region.IsEmpty)
                    {
                        filterCtx = new FilterContext(Rectangle.Empty, Trusted: false, ChatAnchor: null, PetAnchor: null);
                    }
                }

                while (waitSw.ElapsedMilliseconds < 14000 && !ct.IsCancellationRequested)
                {
                    // 4a. Check chat fish filter when CatchAllFish is disabled (_qugFR.YO5BoPlD3Hi @ 0x140aba600)
                    // Decisions require a new bite row or a changed identified fish
                    // at the same row, and at least 950 ms since this cast.
                    if (!_state.Preferences.CatchAllFish && !wantedFishConfirmed && waitSw.ElapsedMilliseconds >= 950)
                    {
                        {
                            var (biteDetected, fishKey, isWanted) = ReadFreshChatFish(filterCtx, searchBounds, waitSw.ElapsedMilliseconds);
                            if (fishKey is not null)
                            {
                                detectedFishName = fishKey;
                                if (isWanted == true)
                                {
                                    wantedFishConfirmed = true;
                                    string cleanName = fishKey.Replace('_', ' ');
                                    _state.Bot.Message = $"3/4 Bilgi sekmesinde istenen balık yakalandı: {cleanName} -> Mini-oyun bekleniyor...";
                                    _logCallback("success", $"Bilgi sekmesinde filtredeki balık algılandı: {cleanName} [{_lastFishRead}]. Mini-oyun yakalama başlatılıyor...");
                                    _broadcastCallback();
                                }
                                else
                                {
                                    skipUnwantedFish = true;
                                    break;
                                }
                            }
                            else if (biteDetected && _state.Preferences.StrictFilterWhenUnidentified)
                            {
                                if (biteFirstSeenMs < 0)
                                {
                                    biteFirstSeenMs = waitSw.ElapsedMilliseconds;
                                }
                                else if (waitSw.ElapsedMilliseconds - biteFirstSeenMs >= 320)
                                {
                                    detectedFishName = "Belirsiz_Balik";
                                    skipUnwantedFish = true;
                                    break;
                                }
                            }
                        }
                    }

                    // 4b. Check if the mini-game circle center (miniGameOrta.png / su_anki_yemi.png / minioyun.png) is open
                    var mgCenter = TryLocateMiniGameCenter(searchBounds);
                    if (mgCenter.HasValue)
                    {
                        if (!_state.Preferences.CatchAllFish && !wantedFishConfirmed)
                        {
                            // Give the new bite row a bounded chance to finish rendering.
                            var readUntil = waitSw.ElapsedMilliseconds + 900;
                            do
                            {
                                ct.ThrowIfCancellationRequested();
                                var (_, key, wanted) = ReadFreshChatFish(filterCtx, searchBounds, waitSw.ElapsedMilliseconds);
                                if (key is not null)
                                {
                                    detectedFishName = key;
                                    wantedFishConfirmed = wanted == true;
                                    skipUnwantedFish = !wantedFishConfirmed;
                                    break;
                                }
                                await Task.Delay(75, ct);
                            } while (waitSw.ElapsedMilliseconds < readUntil);
                            if (!wantedFishConfirmed)
                            {
                                detectedFishName ??= "Okunamayan_Balik";
                                skipUnwantedFish = true;
                                _logCallback("warn", $"Bu atışta seçili balık doğrulanmadı [okuma: {_lastFishRead}]; mini-oyun oynanmayacak.");
                            }
                            if (skipUnwantedFish) break;
                        }

                        miniGameCenter = mgCenter.Value;
                        break;
                    }

                    await Task.Delay(40, ct);
                }

                waitSw.Stop();
                if (skipUnwantedFish)
                {
                    string skipLabel = (detectedFishName ?? "Filtre Dışı Balık").Replace('_', ' ');
                    _logCallback("info", $"TUR #{_state.Activity.SessionRodCasts}: filtre dışı atlandı | olta→karar {waitSw.Elapsed.TotalSeconds:0.0} sn | tur {cycleSw.Elapsed.TotalSeconds:0.0} sn.");
                    await SkipUnwantedFishAndCancelAnimationAsync(searchBounds, mouseSpeed, skipLabel, ct);
                    continue;
                }

                if (!miniGameCenter.HasValue)
                {
                    _state.Bot.Message = "Mini-oyun açılmadı / süre doldu, yeni olta atışına geçiliyor...";
                    _broadcastCallback();
                    await Task.Delay(350, ct);
                    continue;
                }

                if (!FishingDecisions.CanPlayMiniGame(_state.Preferences.CatchAllFish,
                    filterCtx.Trusted, wantedFishConfirmed))
                {
                    await SkipUnwantedFishAndCancelAnimationAsync(searchBounds, mouseSpeed, "Doğrulanmayan balık", ct);
                    continue;
                }

                // STEP 5: Mini-Game 3-Hit Catch Loop inside 200x200 Circle Region & Wait for Window Close
                // Exact match to _qugFR.P8jEGNTOGCy (0x140ab6be0): circle region is (cx - 100, cy - 100, cx + 100, cy + 100)
                var center = miniGameCenter.Value;
                var circleRegion = BuildCircleRegion(center);
                var fishLabel = (detectedFishName ?? "Balık").Replace('_', ' ');

                _state.Bot.Message = $"4/4 Mini-oyun açık ({center.X},{center.Y}) [{fishLabel}] -> 3 başarılı atış yapılıyor...";
                _logCallback("info", $"Mini-oyun açıldı ({circleRegion.Left},{circleRegion.Top} -> {circleRegion.Right},{circleRegion.Bottom}) [{fishLabel}] [okuma: {_lastFishRead}]. Balık yakalanıyor...");
                _broadcastCallback();

                // Wait 25ms before starting tracker (exact _qugFR.P8jEGNTOGCy line 118: time_Anb9r7m0NzT(25000000))
                await Task.Delay(25, ct);

                var mgSw = Stopwatch.StartNew();
                var result = await ExecuteMiniGameCatchLoopAsync(circleRegion, searchBounds, mouseSpeed, ct);
                mgSw.Stop();
                _state.Bot.Message = $"Mini-oyun sonucu: {result.Outcome} ({result.ClickAttempts} tıklama denemesi).";
                _logCallback(result.Outcome == MiniGameOutcome.TimedOut ? "warn" : "info",
                    $"Mini-oyun sonucu: {result.Outcome} | {fishLabel} | " +
                    $"{result.ClickAttempts} yönetimli tıklama denemesi | yakalama doğrulanmadı, sayaç artırılmadı " +
                    $"[mini-oyun {mgSw.Elapsed.TotalSeconds:0.0} sn].");
                _broadcastCallback();
                await FinishMiniGameAsync(result, circleRegion, searchBounds, mouseSpeed, ct);
                _logCallback("info",
                    $"TUR #{_state.Activity.SessionRodCasts} bitti: hazırlık {prepSw.Elapsed.TotalSeconds:0.0} sn | " +
                    $"olta→mini-oyun {waitSw.Elapsed.TotalSeconds:0.0} sn | mini-oyun {mgSw.Elapsed.TotalSeconds:0.0} sn | " +
                    $"toplam {cycleSw.Elapsed.TotalSeconds:0.0} sn.");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (TrackerCleanupException)
            {
                _trackerCleanupFailed = true;
                throw;
            }
            catch (Exception ex)
            {
                _logCallback("error", $"Otomasyon döngüsü hatası: {ex.Message}");
                _broadcastCallback();
                await Task.Delay(1000, ct);
            }
        }
    }

    /// <summary>
    /// Plays a verified window with one owned helper, falling back to the same
    /// water/fish/highlight color protocol when the helper exits prematurely.
    /// Returned clicks are attempts, never confirmed catches.
    /// </summary>
    private async Task<MiniGameResult> ExecuteMiniGameCatchLoopAsync(
        Rectangle circleRegion, Rectangle searchBounds, int mouseSpeed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!EnsureGameFocused())
            throw new InvalidOperationException("Mini-oyun için oyun odağı alınamadı.");
        return await MiniGameSession.RunAsync(
            startTracker: () =>
            {
                if (_func3Disabled) return null;
                var process = _input.TryStartMiniGameFunc3(circleRegion.Left, circleRegion.Top,
                    circleRegion.Right, circleRegion.Bottom);
                return process is null ? null : new TrackerProcess(process);
            },
            isOpen: () => IsMiniGameOpenNear(circleRegion),
            tryClick: () =>
            {
                // Same timing signal and sprite color as the original func3.
                // Do not click merely because a dark cluster exists in the water.
                if (!_vision.FindColorPixel(circleRegion, 0xFCACC7).HasValue) return false;
                var fish = _vision.FindColorPixel(circleRegion, 0x3A5E7C);
                if (!fish.HasValue || !EnsureGameFocused()) return false;
                ct.ThrowIfCancellationRequested();
                _input.LeftClick(fish.Value.X, fish.Value.Y, 1, 1);
                return true;
            },
            onTrackerExit: (code, failed) =>
            {
                _func3FailCount = failed ? _func3FailCount + 1 : 0;
                if (_func3FailCount >= 2) _func3Disabled = true;
                _logCallback(failed ? "warn" : "info",
                    $"Mini-oyun yardımcısı kapandı [kod {code}, başarısız={failed}, " +
                    $"oturumda devre dışı={_func3Disabled}]. Yakalama sonucu doğrulanmadı.");
            }, ct);
    }

    private async Task FinishMiniGameAsync(MiniGameResult result, Rectangle circleRegion,
        Rectangle searchBounds, int mouseSpeed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (result.Outcome == MiniGameOutcome.TimedOut)
        {
            _logCallback("warn", "Mini-oyun süre sınırına ulaştı; açık pencere kapatılıyor.");
            await CloseVerifiedMiniGameAsync(circleRegion, mouseSpeed, ct);
        }
        await PerformAnimationCancelAsync(searchBounds, mouseSpeed, ct);
        _skipMiniGameGuardOnce = true;
    }

    private (bool BiteDetected, string? FishKey, bool? IsWanted) ReadFreshChatFish(
        FilterContext context, Rectangle bounds, long sinceCastMs)
    {
        if (!context.Trusted || sinceCastMs < 950) return (false, null, null);
        var reading = AnalyzeChatFishFilter(context.Region, bounds);
        if (!FishingDecisions.IsFreshBite(sinceCastMs, _baselineBiteY, _baselineFishKey, _lastBiteY, reading.FishKey))
        {
            _lastFishRead = $"Önceki ısırık satırı (y={_lastBiteY}, atış tabanı y={_baselineBiteY}); karar verilmedi";
            return (false, null, null);
        }
        return reading;
    }

    /// <summary>func3.exe bu oturumda ardışık başarısız sayısı (2 = devre dışı).</summary>
    private int _func3FailCount;

    /// <summary>func3.exe bu oturumda devre dışı mı (anında çökerse yönetimli yedek kullanılır).</summary>
    private bool _func3Disabled;

    /// <summary>
    /// Bir önceki tur mini-oyun yeni kapandıysa tur başındaki tam ekran mini-oyun
    /// guard kontrolini atla (mini-oyun hemen geri açılmaz; kontrol tur başına
    /// ~0,3-0,5 sn yiyordu).
    /// </summary>
    private bool _skipMiniGameGuardOnce;

    /// <summary>
    /// Bu oturumda harcanan yem sayısı (her olta atışı = 1 yem).
    /// Orijinal M2Fish "Yem_Harcama_Limiti" özelliğinin sayacı.
    /// </summary>
    private int _baitUsedThisSession;

    /// <summary>
    /// Karakter ölüm penceresini ("Burada Yeniden Başla", burada.png) güvenli
    /// şekilde arar ve tıklar. Güvenlik önlemleri:
    /// <list type="bullet">
    /// <item>Yalnızca oyun penceresinin ÜST bölgesinde (alt %30 dışlanır — sohbet/
    ///       pet/envanter yazıları buradadır ve eski serbest arama onlarla
    ///       eşleşip sahte tıklama yapıyordu, bkz. HANDOFF §7).</item>
    /// <item>Tam harf doğrulamalı <see cref="ScreenVisionService.FindUiTemplateStrict"/>
    ///       ile — kahverengi pencere başlıkları ve sohbet metinleri elenir.</item>
    /// </list>
    /// Düğme bulunursa tıklanır, dirilme yüklenmesi beklenir ve true döner.
    /// </summary>
    private async Task<bool> TryReviveIfDeadAsync(Rectangle searchBounds, int mouseSpeed, CancellationToken ct)
    {
        try
        {
            var gameFrame = GetGameFrame();
            // Ölüm penceresi bölgesi: oyun penceresinin üst %70'i (alt bölgedeki
            // sohbet/pet/envanter yazıları dışlanır).
            var deathArea = Rectangle.FromLTRB(
                gameFrame.Left, gameFrame.Top,
                gameFrame.Right, gameFrame.Top + gameFrame.Height * 70 / 100);

            var reviveBtn = _vision.FindUiTemplateStrict("burada.png", deathArea, 28);
            if (!reviveBtn.HasValue)
                return false;

            _logCallback("warn", "Karakter ölüm penceresi algılandı (burada.png) -> 'Burada Yeniden Başla' düğmesine tıklanıyor...");
            _state.Bot.Message = "Karakter ölmüş -> Burada yeniden başlatılıyor...";
            _broadcastCallback();

            _input.HoverAndLeftClick(reviveBtn.Value.X, reviveBtn.Value.Y, 1, mouseSpeed, 120);
            _input.MoveMouse(reviveBtn.Value.X + 60, reviveBtn.Value.Y + 60, mouseSpeed);

            // Dirilme yüklenmesi: pencere kaybolana dek bekle (en fazla 15 sn).
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 15000 && !ct.IsCancellationRequested)
            {
                await Task.Delay(400, ct);
                if (!_vision.FindUiTemplateStrict("burada.png", deathArea, 28).HasValue)
                    break;
            }

            _logCallback("success", "Karakter diriltildi -> balık tutmaya devam ediliyor.");
            await Task.Delay(800, ct); // ekran otursun
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logCallback("error", $"Diriltme kontrolü hatası: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Orijinal M2Fish "Ticaret_Kapat" özelliği (<c>_qugFR.CepO0Cm @ 0x140ac6060</c>):
    /// başka bir oyuncu balık tutarken ticaret penceresi (ticaret.png) açarsa
    /// otomatik kapatılır — pencere açıkken oltaya/envantere giden tıklamalar
    /// kilitleniyor. Kapatma: pencere çevresindeki kapatma düğmesi (x.png)
    /// tıklanır, bulunamazsa ESC gönderilir.
    /// </summary>
    private async Task<bool> CloseTradeWindowIfOpenAsync(Rectangle searchBounds, int mouseSpeed, CancellationToken ct)
    {
        try
        {
            var trade = _vision.FindTemplateQuick("ticaret.png", searchBounds, 30);
            if (!trade.HasValue)
                return false;

            _logCallback("warn", "Ticaret penceresi algılandı (ticaret.png) -> kapatılıyor (oltaya tıklamalar kilitlenmesin diye).");
            _state.Bot.Message = "Ticaret penceresi kapatılıyor...";
            _broadcastCallback();

            // Ticaret penceresinin çevresinde kapatma düğmesini (x.png) ara.
            var vicinity = Rectangle.FromLTRB(
                Math.Max(searchBounds.Left, trade.Value.X - 80),
                Math.Max(searchBounds.Top, trade.Value.Y - 60),
                Math.Min(searchBounds.Right, trade.Value.X + 420),
                Math.Min(searchBounds.Bottom, trade.Value.Y + 60));
            var closeBtn = _vision.FindTemplateQuick("x.png", vicinity, 30);

            if (closeBtn.HasValue)
            {
                _input.HoverAndLeftClick(closeBtn.Value.X, closeBtn.Value.Y, 1, mouseSpeed, 80);
                _input.MoveMouse(closeBtn.Value.X + 60, closeBtn.Value.Y + 60, mouseSpeed);
            }
            else
            {
                _input.SendKey("{ESC}", 0x1B);
            }

            await Task.Delay(400, ct);

            // Doğrula: hâlâ açıksa ESC ile tekrar dene.
            if (_vision.FindTemplateQuick("ticaret.png", searchBounds, 30).HasValue)
            {
                _input.SendKey("{ESC}", 0x1B);
                await Task.Delay(300, ct);
            }

            _logCallback("info", "Ticaret penceresi kapatıldı.");
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logCallback("error", $"Ticaret kapatma hatası: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Filtre akışının sonucu. <see cref="Trusted"/> true ise sohbet penceresi
    /// standart konuma hizalanmış ve "Bilgi" sekmesi aktif demektir; bu durumda
    /// filtre bölgesinde balık adı bulunmaması "istenmeyen balık" kanıtı sayılabilir.
    /// <see cref="TitleAnchor"/> bölgenin hesaplandığı andaki sohbet başlığı konumu —
    /// kullanıcı pencereyi elle taşıdıysa bölgeyi yeniden hizalamak için karşılaştırılır.
    /// </summary>
    private sealed record FilterContext(Rectangle Region, bool Trusted, Point? ChatAnchor, Point? PetAnchor, Point? TitleAnchor = null);

    /// <summary>
    /// Oyun penceresini referans çerçeve olarak döner. Pencere bulunamazsa tam ekran.
    /// </summary>
    private Rectangle GetGameFrame()
    {
        var (hWnd, bounds, _) = _vision.FindTargetWindow();
        if (hWnd != nint.Zero && bounds.Width > 200 && bounds.Height > 200)
            return bounds;
        return _vision.GetFullScreenBounds();
    }

    /// <summary>
    /// Filtre bölgesini döner; önbellek geçerliyse yeniden hizalama yapmaz.
    /// <paramref name="forceRefresh"/> true ise önbellek atlanır (ör. mini-oyun
    /// açıldığında son bir doğrulama için).
    /// <paramref name="lightRetry"/> true ise (döngü içi yeniden deneme) her tuş
    /// yalnızca 1 kez basılır — oturum başındaki tam mod (4 basış) kadar bekletmez.
    /// </summary>
    private async Task<FilterContext> GetFilterContextAsync(
        Rectangle searchBounds, int mouseSpeed, bool pressLIfMissing, bool forceRefresh, CancellationToken ct, bool lightRetry = false)
    {
        if (!forceRefresh && _filterCache is not null)
        {
            var previous = _filterCache;
            var state = FindChatWindowState(searchBounds, previous.PetAnchor);
            if (state.ChatTitle.HasValue && state.ActiveBilgi.HasValue)
            {
                var region = ComputeFilterRegion(state.ChatTitle.Value, searchBounds);
                bool samePlacement = previous.TitleAnchor.HasValue &&
                    FishingDecisions.IsAligned(state.ChatTitle.Value, previous.TitleAnchor.Value);
                if (samePlacement)
                {
                    _filterCache = new FilterContext(region, true, state.ActiveBilgi, previous.PetAnchor, state.ChatTitle);
                    return _filterCache;
                }
            }
            _filterCache = null;
            _filterNextRetryUtc = DateTime.MinValue;
        }

        // Başarısız denemeden sonra bekleme: her turda P/L spam edilmesin (45 sn).
        if (!forceRefresh && _filterCache is null && DateTime.UtcNow < _filterNextRetryUtc)
        {
            // Bölge bilinmiyorsa TÜM EKRAN döndürme (eski hata: envanter ikonları
            // balık sanılıyordu). Boş bölge → AnalyzeChatFishFilter hiçbir şey
            // okumaz; seçili balık modunda hazırlık hatası ile durulur.
            return new FilterContext(Rectangle.Empty, Trusted: false, ChatAnchor: null, PetAnchor: null);
        }

        // Döngü içi yeniden deneme HAFİF modda: tuş basmadan bölgeyi güncel
        // başlıktan yeniden hizalar (kullanıcı pencereyi elle taşışsa bile).
        var ctx = lightRetry && !forceRefresh
            ? await EnsureFilterRegionLightAsync(searchBounds, ct)
            : await EnsureFilterRegionReadyAsync(searchBounds, mouseSpeed, pressLIfMissing, ct, lightMode: lightRetry);

        // Hazırlık başarısızsa önbelleğe YAZMA: bir süre sonra yeniden denenmeli.
        if (ctx.Trusted)
        {
            _filterCache = ctx;
            _filterCacheAtUtc = DateTime.UtcNow;
        }
        else
        {
            _filterCache = null;
            _filterNextRetryUtc = DateTime.UtcNow + FilterRetryCooldown;
        }

        return ctx;
    }

    /// <summary>
    /// Otomasyon başlarken bir kez çalışan filtre hazırlığı — kullanıcının
    /// tarif ettiği sıra:
    ///
    /// <list type="number">
    /// <item><b>P</b> ile pet penceresi açılır; "Pet" yazısından tutulup oyun
    ///       penceresinin <b>sol alt köşesine</b> sürüklenir. Bu pencere sohbetin
    ///       arkasında koyu bir zemin oluşturur (şablon eşleşmesi için şart).</item>
    /// <item><b>L</b> ile sohbet protokolü açılır.</item>
    /// <item><b>Bilgi</b> sekmesine tıklanır.</item>
    /// <item>Sohbet penceresi başlığından tutulup pet penceresinin siyah
    ///       bölgesinin ortasına sürüklenir.</item>
    /// <item>Filtre bölgesi, sohbetin son konumundan hesaplanır.</item>
    /// </list>
    /// </summary>
    private async Task<FilterContext> EnsureFilterRegionReadyAsync(Rectangle searchBounds, int mouseSpeed, bool pressLIfMissing, CancellationToken ct, bool lightMode = false)
    {
        if (!await EnsureGameFocusedAsync(ct))
            return new FilterContext(Rectangle.Empty, false, null, null);
        var sc = _vision.UiScale;
        var gameFrame = GetGameFrame();
        int keyPresses = lightMode ? 1 : 4;

        // ---------------------------------------------------------------
        // ADIM 1: Pet penceresi (P) + sol alt köşeye sürükle
        // ---------------------------------------------------------------
        // Katı harf doğrulaması (FindPetWindowAnchor) sayesinde ekranda Envanter
        // açık olsa bile "Envanter" başlığı asla "pet.png" sanılmaz ve sürüklenmez.
        var petSw = Stopwatch.StartNew();
        var petAnchor = await PressKeyUntilVisibleAsync(
            "p", 0x50, 0x19, new[] { "pet.png" }, searchBounds, maxPresses: keyPresses, ct);
        if (petAnchor.HasValue)
            _logCallback("info", $"Pet penceresi algılandı/açıldı (P) -> ({petAnchor.Value.X},{petAnchor.Value.Y}) [{petSw.ElapsedMilliseconds / 1000.0:0.0} sn].");

        if (!petAnchor.HasValue)
        {
            if (!FindChatWindowState(searchBounds).ChatTitle.HasValue)
            {
                _logCallback("warn", "Pet ve sohbet başlıkları doğrulanamadı; seçili balık filtresi hazırlanamadı.");
                return new FilterContext(Rectangle.Empty, false, null, null);
            }
            _logCallback("warn", "Pet başlığı doğrulanamadı; mevcut sohbetin Bilgi sekmesi üzerinden filtre hazırlanıyor.");
        }

        // Pet "yazısı"nı sol alt köşeye sürükle (kullanıcı: "pet ekranı ayarı iyi").
        int petTargetX = gameFrame.Left + (int)Math.Round(8 * sc);
        int petTargetY = gameFrame.Bottom - (int)Math.Round(12 * sc);

        if (petAnchor.HasValue && (Math.Abs(petAnchor.Value.X - petTargetX) > 10 || Math.Abs(petAnchor.Value.Y - petTargetY) > 10))
        {
            _input.HoverAndDragSmooth(petAnchor.Value.X, petAnchor.Value.Y, petTargetX, petTargetY);
            // İmleci başlığın üzerinden çek ki pet.png doğrulaması imleçten etkilenmesin
            _input.MoveMouse(petTargetX + (int)Math.Round(60 * sc), Math.Max(10, petTargetY - (int)Math.Round(60 * sc)), mouseSpeed);

            for (int i = 0; i < 6 && !ct.IsCancellationRequested; i++)
            {
                await Task.Delay(75, ct);
                var petNow = FindPetWindowAnchor(searchBounds);
                if (petNow.HasValue)
                {
                    petAnchor = petNow;
                    if (Math.Abs(petNow.Value.X - petTargetX) <= 14 && Math.Abs(petNow.Value.Y - petTargetY) <= 14)
                        break;
                }
            }
            _logCallback("info", $"Pet sürükleme sonrası ölçülen başlık -> ({petAnchor.Value.X},{petAnchor.Value.Y}) [{petSw.ElapsedMilliseconds / 1000.0:0.0} sn].");
        }

        // ---------------------------------------------------------------
        // ADIM 2: Sohbet protokolü (L) aç (_qugFR.VV6MRKmSDRQ5 @ 0x140ac1e20)
        // ---------------------------------------------------------------
        var chatSw = Stopwatch.StartNew();
        string[] chatVisibleTemplates = new[] { "bilgi2.png", "bilgi.png" }
            .Concat(ChatProtocolTemplates)
            .ToArray();

        if (pressLIfMissing)
        {
            var opened = await PressKeyUntilVisibleAsync(
                "l", 0x4C, 0x26, chatVisibleTemplates, searchBounds,
                maxPresses: lightMode ? 2 : 5, ct, watchSeconds: 1.5, petAnchor: petAnchor);
            if (opened.HasValue)
                _logCallback("info", $"Sohbet Protokolü algılandı/açıldı (L) -> ({opened.Value.X},{opened.Value.Y}) [{chatSw.ElapsedMilliseconds / 1000.0:0.0} sn].");
        }

        var chatState = FindChatWindowState(searchBounds, petAnchor);
        if (!chatState.ChatTitle.HasValue)
        {
            _logCallback("warn",
                "Sohbet penceresi (L) açılamadı — filtre hazırlığı atlandı. Bölge boş sayılır, " +
                "seçili balık modunda yakalama yapılmayacak.");
            return new FilterContext(Rectangle.Empty, Trusted: false, ChatAnchor: null, PetAnchor: petAnchor);
        }

        Point chatTitle = chatState.ChatTitle.Value;
        Point? activeBilgi = chatState.ActiveBilgi;
        Point? inactiveBilgi = chatState.InactiveBilgi;

        // ---------------------------------------------------------------
        // ADIM 3: Sohbeti ÖNCE pet'in siyah bölgesinin önüne sürükle (_qugFR.VV6MRKmSDRQ5 @ 0x140ac1ed2)
        // ---------------------------------------------------------------
        // Orijinal binary'de önce protokol.png sürüklenir, Bilgi sekmesine sürüklemeden SONRA tıklanır.
        // Böylece:
        //  1) Sürükleme öncesi imleç pencere başlığının üzerinde kalıp şablonu kapatmaz.
        //  2) Sohbet metin alanı (başlığın +38..+104 px altı), Pet penceresinin siyah zeminine
        //     tam önden oturacak şekilde başlık %58.0 yüksekliğe yerleştirilir (eski %66.6 başlığı
        //     siyah zeminin ortasına koyduğu için metin alanı siyah zeminin ALTINA sarkıyordu).
        int chatTargetX = gameFrame.Left
                          + (int)Math.Round(gameFrame.Width * _state.Preferences.ChatTargetRelXPercent / 100.0)
                          + _state.Preferences.ChatPinOffsetX;
        int chatTargetY = gameFrame.Top
                          + (int)Math.Round(gameFrame.Height * _state.Preferences.ChatTargetRelYPercent / 100.0)
                          + _state.Preferences.ChatPinOffsetY;

        bool moved = false;
        for (int attempt = 0; attempt < 3 && !ct.IsCancellationRequested; attempt++)
        {
            if (Math.Abs(chatTitle.X - chatTargetX) <= 10 && Math.Abs(chatTitle.Y - chatTargetY) <= 10)
                break;

            _input.HoverAndDragSmooth(chatTitle.X, chatTitle.Y, chatTargetX, chatTargetY);
            moved = true;

            // KRİTİK: Sürükleme biter bitmez fare imlecini başlığın üzerinden (+65, +65) uzağa çek!
            // Aksi halde Metin2 imleci (32x32) tam (chatTargetX, chatTargetY) üzerinde kalarak
            // sohbetprotokolu.png şablonunu kapatıyor ve konum doğrulamasını yanıltıyordu.
            _input.MoveMouse(
                Math.Min(searchBounds.Right - 10, chatTargetX + (int)Math.Round(65 * sc)),
                Math.Min(searchBounds.Bottom - 10, chatTargetY + (int)Math.Round(65 * sc)),
                mouseSpeed);

            Point? actualTitle = null;
            for (int i = 0; i < 5 && !ct.IsCancellationRequested; i++)
            {
                await Task.Delay(55, ct);
                var updated = FindChatWindowState(searchBounds, petAnchor);
                if (updated.ActiveBilgi.HasValue)
                    activeBilgi = updated.ActiveBilgi;
                if (updated.InactiveBilgi.HasValue)
                    inactiveBilgi = updated.InactiveBilgi;

                if (updated.ChatTitle.HasValue)
                {
                    actualTitle = updated.ChatTitle.Value;
                    break;
                }
            }

            if (!actualTitle.HasValue)
            {
                _logCallback("warn", "Sürükleme sonrası sohbet başlığı doğrulanamadı; filtre hazırlanamadı.");
                return new FilterContext(Rectangle.Empty, false, null, petAnchor);
            }

            chatTitle = actualTitle.Value;
        }

        if (moved)
        {
            _logCallback("info",
                $"Sohbet sürükleme sonucu (filtre ölçülen başlığı takip eder) -> başlık ({chatTitle.X},{chatTitle.Y}), " +
                $"hedef ({chatTargetX},{chatTargetY}) [oyun {gameFrame.Width}x{gameFrame.Height}, " +
                $"%{_state.Preferences.ChatTargetRelXPercent}/%{_state.Preferences.ChatTargetRelYPercent}].");
        }

        // ---------------------------------------------------------------
        // ADIM 4: Bilgi sekmesine tıkla ve imleci (+50, +50) uzağa çek (_qugFR.VV6MRKmSDRQ5 @ 0x140ac1f48)
        // ---------------------------------------------------------------
        var postDragState = FindChatWindowState(searchBounds, petAnchor);
        activeBilgi = postDragState.ActiveBilgi;
        inactiveBilgi = postDragState.InactiveBilgi;
        if (postDragState.ChatTitle.HasValue)
            chatTitle = postDragState.ChatTitle.Value;

        if (!activeBilgi.HasValue && inactiveBilgi.HasValue)
        {
            var bPt = inactiveBilgi.Value;
            _input.HoverAndLeftClick(bPt.X, bPt.Y, 1, mouseSpeed, 80);
            // _qugFR.VV6MRKmSDRQ5 satır 2664: _qugFR_CFZTSts(bx + 0x32, by + 0x32, 1)
            // İmleç sekme üzerinde kalırsa hover efekti bilgi2.png eşleşmesini engeller!
            _input.MoveMouse(
                Math.Min(searchBounds.Right - 10, bPt.X + 50),
                Math.Min(searchBounds.Bottom - 10, bPt.Y + 50),
                mouseSpeed);

            await RememberBilgiActivationAsync(searchBounds, petAnchor, ct);
            for (int i = 0; i < 8 && !ct.IsCancellationRequested; i++)
            {
                await Task.Delay(55, ct);
                activeBilgi = FindChatWindowState(searchBounds, petAnchor).ActiveBilgi;
                if (activeBilgi.HasValue)
                    break;
            }


        }

        // ---------------------------------------------------------------
        // ADIM 5: Filtre bölgesi — sohbet BAŞLIĞIna göre
        // ---------------------------------------------------------------
        var region = ComputeFilterRegion(chatTitle, searchBounds);
        ct.ThrowIfCancellationRequested();
        var verifiedState = FindChatWindowState(searchBounds, petAnchor);
        bool trusted = verifiedState.ChatTitle.HasValue && verifiedState.ActiveBilgi.HasValue;
        activeBilgi = verifiedState.ActiveBilgi;
        if (verifiedState.ChatTitle.HasValue)
        {
            chatTitle = verifiedState.ChatTitle.Value;
            region = ComputeFilterRegion(chatTitle, searchBounds);
        }
        if (!trusted) region = Rectangle.Empty;

        if (!trusted)
            _logCallback("warn", $"Filtre doğrulama nedeni: başlık={verifiedState.ChatTitle.HasValue}, " +
                $"Bilgi={verifiedState.ActiveBilgi.HasValue}, hedefeYakın=" +
                $"{(verifiedState.ChatTitle.HasValue && FishingDecisions.IsAligned(verifiedState.ChatTitle.Value, new Point(chatTargetX, chatTargetY)))}.");
        _logCallback(trusted ? "info" : "warn",
            $"Filtre bölgesi: ({region.Left},{region.Top} {region.Width}x{region.Height}) güvenilir={trusted} | " +
            $"başlık ({chatTitle.X},{chatTitle.Y}) | hedef ({chatTargetX},{chatTargetY}) | ölçek {sc:0.###}");

        _broadcastCallback();

        return new FilterContext(region, trusted, activeBilgi, petAnchor, chatTitle);
    }

    /// <summary>
    /// Reverse-engineered implementation of _qugFR.VV6MRKmSDRQ5 (0x140ac1c40), _qugFR.WbXeZr (0x140ac6220),
    /// and _qugFR.NdTRuPELn6 (0x140ac2000):
    /// 1. Checks if "bilgi2.png" (selected Bilgi tab) is visible on screen.
    /// 2. If not visible and pressLIfMissing is true, checks if "sohbet.png" is open; if not, presses "l" key.
    /// 3. Finds "bilgi1.png" or "bilgi.png", clicks it to activate the Bilgi tab, and moves cursor (+50, +50) away.
    /// 4. Calculates the chat filter bounding box relative to bilgi.png: (bx - 20, by + 50, bx + 350, by + 95).
    /// </summary>
    private async Task<Rectangle> EnsureChatBilgiTabOpenAsync(Rectangle searchBounds, int mouseSpeed, bool pressLIfMissing, CancellationToken ct)
    {
        var activeBilgi = _vision.FindTemplate("bilgi2.png", searchBounds, 28);
        if (!activeBilgi.HasValue)
        {
            var inactiveBilgi = _vision.FindAnyTemplate(new[] { "bilgi1.png", "bilgi.png" }, searchBounds, 28);
            var sohbetHeader = _vision.FindTemplate("sohbet.png", searchBounds, 28);

            if (!inactiveBilgi.HasValue && !sohbetHeader.HasValue && pressLIfMissing)
            {
                // Press "l" to open Sohbet Protokolü window (_qugFR.VV6MRKmSDRQ5: _qugFR_HHUEzs4u7("l", 1))
                for (int attempt = 0; attempt < 2 && !ct.IsCancellationRequested; attempt++)
                {
                    _input.SendKey("l", 0x4C);
                    await Task.Delay(220, ct);

                    activeBilgi = _vision.FindTemplate("bilgi2.png", searchBounds, 28);
                    if (activeBilgi.HasValue)
                        break;

                    inactiveBilgi = _vision.FindAnyTemplate(new[] { "bilgi1.png", "bilgi.png" }, searchBounds, 28);
                    sohbetHeader = _vision.FindTemplate("sohbet.png", searchBounds, 28);
                    if (inactiveBilgi.HasValue || sohbetHeader.HasValue)
                        break;
                }
            }

            // If Bilgi tab is visible but not selected yet, left-click it and move cursor +50,+50 away (_qugFR.WbXeZr)
            if (!activeBilgi.HasValue && inactiveBilgi.HasValue)
            {
                var pt = inactiveBilgi.Value.Location;
                _input.HoverAndLeftClick(pt.X, pt.Y, 1, mouseSpeed, 110);
                _input.MoveMouse(pt.X + 50, pt.Y + 50, mouseSpeed);
                await Task.Delay(200, ct);
                activeBilgi = _vision.FindTemplate("bilgi2.png", searchBounds, 28) ?? pt;
            }
            else if (!activeBilgi.HasValue && sohbetHeader.HasValue)
            {
                // Re-scan for bilgi1.png / bilgi.png now that sohbet.png is open
                inactiveBilgi = _vision.FindAnyTemplate(new[] { "bilgi1.png", "bilgi.png" }, searchBounds, 28);
                if (inactiveBilgi.HasValue)
                {
                    var pt = inactiveBilgi.Value.Location;
                    _input.HoverAndLeftClick(pt.X, pt.Y, 1, mouseSpeed, 110);
                    _input.MoveMouse(pt.X + 50, pt.Y + 50, mouseSpeed);
                    await Task.Delay(200, ct);
                    activeBilgi = pt;
                }
            }
        }

        var anchor = activeBilgi ?? _vision.FindAnyTemplate(new[] { "bilgi.png", "bilgi1.png", "sohbet.png" }, searchBounds, 28)?.Location;
        if (anchor.HasValue)
        {
            // Exact _qugFR.NdTRuPELn6 (0x140ac2000) region:
            // left = bx - 20 (0x14), right = bx + 350 (0x15e), top = by + 50 (0x32), bottom = by + 95 (0x5f)
            // Expanded slightly vertically (+35..+115) so both 1-line and 2-line chat logs are captured cleanly
            int left = Math.Clamp(anchor.Value.X - 25, searchBounds.Left, Math.Max(searchBounds.Left, searchBounds.Right - 100));
            int top = Math.Clamp(anchor.Value.Y + 35, searchBounds.Top, Math.Max(searchBounds.Top, searchBounds.Bottom - 60));
            int width = Math.Min(400, searchBounds.Right - left);
            int height = Math.Min(90, searchBounds.Bottom - top);
            if (width >= 100 && height >= 30)
            {
                return new Rectangle(left, top, width, height);
            }
        }

        // Hiçbir anchor yoksa TÜM EKRAN döndürme (eski hata: envanter ikonları
        // "Altın Yüzük" gibi balık/filtre dışı eşyalarla eşleşiyordu).
        return Rectangle.Empty;
    }

    /// <summary>Tüm sohbet balık şablonları (baseline ve tanı için).</summary>
    private List<(string Key, string[] Templates)> GetChatFishCandidates()
        => ChatFishTemplates.Select(kv => (kv.Key, kv.Value)).ToList();

    /// <summary>
    /// Birebir <c>_qugFR.YO5BoPlD3Hi @ 0x140abb5f7 .. 0x140abf351</c> mantığı:
    /// Yalnızca kullanıcının arayüzde işaretlediği (<c>DAT_142fa5150 .. DAT_142fa5171 != 0</c>)
    /// balıkların şablonlarını döner. İşaretli olmayan balıklar yakalama listesine hiç girmez.
    /// </summary>
    private List<(string Key, string[] Templates)> GetEnabledChatFishCandidates()
        => ChatFishTemplates
            .Where(kv => _state.Fish.TryGetValue(kv.Key, out var enabled) && enabled)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();

    /// <summary>Kullanıcının işaretlemediği (filtre dışı) balık şablonları (yalnızca log/alt-kelime ayrımı için).</summary>
    private List<(string Key, string[] Templates)> GetDisabledChatFishCandidates()
        => ChatFishTemplates
            .Where(kv => !_state.Fish.TryGetValue(kv.Key, out var enabled) || !enabled)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();

    private int _baselineBiteY = -1;
    private string? _baselineFishKey;
    private int _lastBiteY = -1;
    private int _lastOpenedAtCast;

    private static readonly Dictionary<string, string> InventoryFishTemplateMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sudak"] = "balik/sudak.png",
        ["Buyuk_Sudak"] = "balik/buyuksudak.png",
        ["Levrek"] = "balik/levrek.png",
        ["Sazan"] = "balik/sazan.png",
        ["Aynali_Sazan"] = "balik/aynalisazan.png",
        ["Palamut_Baligi"] = "balik/palamut.png",
        ["Zargana"] = "balik/zargana.png",
        ["Dere_Alabaligi"] = "balik/derealabaligi.png",
        ["Gokkusagi_Alabaligi"] = "balik/gokkusagi.png",
        ["Kadife_Baligi"] = "balik/kadife.png",
        ["Kurbaga_Baligi"] = "balik/kurbaga.png",
        ["Yilan_Basi_Baligi"] = "balik/yilanbasi.png",
        ["Hamsi"] = "balik/hamsi.png",
        ["Ringa"] = "balik/ringa.png",
        ["Som_Baligi"] = "balik/som.png",
        ["Tekir_Baligi"] = "balik/tekir.png",
        ["Yayin_Baligi"] = "balik/yayinbaligi.png",
        ["Ot_Sazani"] = "balik/otsazani.png",
        ["Nehir_Alabaligi"] = "balik/nehiralabaligi.png",
        ["Minik_Balik"] = "balik/minikbalik.png",
        ["Altin_Sudak"] = "balik/altinsudak.png",
        ["Kral_Yengeci"] = "balik/kralyengeci.png",
        ["Deniz_Kizi_Anahtari"] = "balik/denizkizi.png",
        ["Tatli_Su_Karidesi"] = "balik/tatlisukaridesi.png"
    };

    /// <summary>Olta mesajı yerleştikten sonra en yeni satırın özetini kaydeder.</summary>
    private void CaptureBiteBaseline(Rectangle chatBounds, Rectangle fullBounds)
    {
        var reading = AnalyzeChatFishFilter(chatBounds, fullBounds);
        _baselineBiteY = _lastBiteY;
        _baselineFishKey = reading.FishKey;
        _logCallback("info", $"Atış tabanı: ısırık satırı y={_baselineBiteY}, isim={_baselineFishKey ?? "yok"}.");
    }

    /// <summary>
    /// Birebir <c>_qugFR.YO5BoPlD3Hi @ 0x140aba600 .. 0x140abf540</c> sohbet filtresi okuyucusu:
    /// <list type="number">
    /// <item><b>Aşama 1 (En Alt Satır Isırık Bildirimi Anchor — <c>0x140aba84c / 0x140abad69</c>):</b>
    /// <c>oltaya.png</c>, <c>oltaya2.png</c> ve <c>oltayaBirsey.png</c> alttan üste (<c>maxY .. 0</c>) taranır.
    /// En alt satırdaki (<c>maxBiteY</c>) ısırık bildirimi baz alınarak okuma şeridi dikeyde <c>[maxBiteY - 14 .. maxBiteY + 16]</c>,
    /// yatayda ise <b>tam genişlik (<c>region.Left .. region.Right</c>)</b> olarak belirlenir (Türkçe Metin2'de balık adı
    /// <c>"oltaya"</c> kelimesinin solunda yer alabildiğinden sol taraf ASLA kırpılmaz).</item>
    /// <item><b>Aşama 2 (Seçili ve Filtre Dışı Balıkların 1:1 Okunması — <c>0x140abb5f7</c>):</b>
    /// En alt ısırık satırında seçili ve filtre dışı balıklar taranır; <c>oltaya.png</c> bulunduğu halde ilk geçişte
    /// eşleşme çıkmazsa hafif esnetilmiş harf eşiğiyle (<c>minGlyphScore: 0.78</c>) anında ikinci geçiş yapılır.</item>
    /// <item><b>Aşama 3 (Alt-Kelime Koruması &amp; Belirsiz Nesne Kontrolü — <c>0x140abf385</c>):</b>
    /// "Sudak" vs "Büyük Sudak" veya "Sazan" vs "Aynalı Sazan" gibi alt-kelime çakışmalarında daha geniş şablon
    /// (<c>PixelArea</c>) öncelik alır. Yalnızca en alt satırda hiçbir balık adı yoksa ve <c>oltayaBirsey.png</c>
    /// bizzat o en alt satırda eşleştiyse <c>Belirsiz_Nesne</c> döndürülür (üst satırlardaki eski <c>oltayaBirsey.png</c>
    /// mesajları asla okunmaz).</item>
    /// </list>
    /// </summary>
    private (bool BiteDetected, string? FishKey, bool? IsWanted) AnalyzeChatFishFilter(Rectangle chatBounds, Rectangle fullBounds)
    {
        _lastBiteY = -1;
        var region = Rectangle.Intersect(chatBounds, fullBounds);
        if (region.Width < 40 || region.Height < 20)
            return (false, null, null);

        // Aşama 1: Alttan üste (maxY -> 0) taramayla en alt satırdaki ısırık bildirimini bul
        var oltaya1 = _vision.FindChatTemplate1To1("oltaya.png", region, 32);
        var oltaya2 = _vision.FindChatTemplate1To1("oltaya2.png", region, 32);
        var oltayaBirsey = _vision.FindChatTemplate1To1("oltayaBirsey.png", region, 30);

        int maxBiteY = -1;
        if (oltaya1.HasValue) maxBiteY = Math.Max(maxBiteY, oltaya1.Value.Y);
        if (oltaya2.HasValue) maxBiteY = Math.Max(maxBiteY, oltaya2.Value.Y);
        if (oltayaBirsey.HasValue) maxBiteY = Math.Max(maxBiteY, oltayaBirsey.Value.Y);

        // Yalnızca en alt satırı (yeni mesajı) oku; yatayda TAM GENİŞLİK (region.Left .. region.Right) koru!
        var readRegion = region;
        if (maxBiteY > 0)
        {
            int stripTop = Math.Max(region.Top, maxBiteY - 14);
            int stripBottom = Math.Min(region.Bottom, maxBiteY + 16);
            if (stripBottom - stripTop >= 15)
                readRegion = Rectangle.FromLTRB(region.Left, stripTop, region.Right, stripBottom);
        }
        else if (region.Height > 36)
        {
            // Henüz oltaya anchor'ı eşleşmediyse yalnızca en alt metin satırı kuşağını kontrol et
            readRegion = Rectangle.FromLTRB(region.Left, region.Bottom - 36, region.Right, region.Bottom);
        }

        _lastBiteY = maxBiteY;
        if (maxBiteY < 0)
        {
            _lastFishRead = "Isırık bildirimi bulunamadı";
            return (false, null, null);
        }

        // Aşama 2: Seçili (Enabled) ve Filtre Dışı (Disabled) balıkları 1:1 tam-piksel + harf doğrulamasıyla ara
        var enabledHits = _vision.FindAllChatFish1To1(GetEnabledChatFishCandidates(), readRegion, tolerance: 32, minGlyphScore: 0.85);
        var disabledHits = _vision.FindAllChatFish1To1(GetDisabledChatFishCandidates(), readRegion, tolerance: 32, minGlyphScore: 0.85);

        // Eğer en alt satırda oltaya.png / oltaya2.png algılandıysa fakat hiçbir balık şablonu 0.85 eşiğiyle
        // eşleşmediyse (örn. Ringa / Zargana harf kenarlarında hafif yarı-saydam zemin farkı), aynı satırda
        // 0.78 harf eşiğiyle anında ikinci geçiş yap ("ısırık metni algılandı, seçili balık eşleşmedi" hatasını önler).
        if (maxBiteY > 0 && enabledHits.Count == 0 && disabledHits.Count == 0)
        {
            enabledHits = _vision.FindAllChatFish1To1(GetEnabledChatFishCandidates(), readRegion, tolerance: 36, minGlyphScore: 0.78);
            disabledHits = _vision.FindAllChatFish1To1(GetDisabledChatFishCandidates(), readRegion, tolerance: 36, minGlyphScore: 0.78);
        }

        // Birden fazla satır şeride girdiyse yalnızca en alt satırdaki (en büyük Y ± 6px) eşleşmeleri tut
        int bottomFishY = -1;
        if (enabledHits.Count > 0) bottomFishY = Math.Max(bottomFishY, enabledHits.Max(m => m.Location.Y));
        if (disabledHits.Count > 0) bottomFishY = Math.Max(bottomFishY, disabledHits.Max(m => m.Location.Y));

        var freshEnabled = enabledHits
            .Where(m => bottomFishY < 0 || m.Location.Y >= bottomFishY - 6)
            .OrderByDescending(m => m.PixelArea)
            .ThenByDescending(m => m.Score)
            .ThenByDescending(m => m.Location.Y)
            .ToList();

        var freshDisabled = disabledHits
            .Where(m => bottomFishY < 0 || m.Location.Y >= bottomFishY - 6)
            .OrderByDescending(m => m.PixelArea)
            .ThenByDescending(m => m.Score)
            .ThenByDescending(m => m.Location.Y)
            .ToList();

        if (freshEnabled.Count > 0)
        {
            var bestEnabled = freshEnabled[0];

            // Örn. Kullanıcı "Sudak" seçti ama ekranda "Büyük Sudak" var:
            // Aynı satırda (±6px) daha geniş bir filtre dışı bileşik balık ismi tam eşleştiyse o geçerlidir.
            var longerDisabledOverride = freshDisabled.FirstOrDefault(d =>
                Math.Abs(d.Location.Y - bestEnabled.Location.Y) <= 6 &&
                d.PixelArea > bestEnabled.PixelArea * 1.25 &&
                d.Score >= bestEnabled.Score - 0.03);

            if (longerDisabledOverride.Key is not null)
            {
                _lastFishRead = $"{longerDisabledOverride.Key} (1:1 skor {longerDisabledOverride.Score:0.00}, {longerDisabledOverride.Template}, satır y={longerDisabledOverride.Location.Y} | alt-kelime elenen: {bestEnabled.Key})";
                return (true, longerDisabledOverride.Key, false);
            }

            if (string.Equals(bestEnabled.Key, "Altin_Ton_Baligi", StringComparison.OrdinalIgnoreCase))
            {
                _logCallback("warn", "Altın Ton Balığı algılandı (YO5BoPlD3Hi @ 0x140abbe70): Manuel kontrol için dikkat!");
            }

            _lastFishRead = $"{bestEnabled.Key} (1:1 skor {bestEnabled.Score:0.00}, {bestEnabled.Template}, satır y={bestEnabled.Location.Y})";
            return (true, bestEnabled.Key, true);
        }

        if (freshDisabled.Count > 0)
        {
            var bestDisabled = freshDisabled[0];
            _lastFishRead = $"{bestDisabled.Key} [filtre dışı] (1:1 skor {bestDisabled.Score:0.00}, {bestDisabled.Template}, satır y={bestDisabled.Location.Y})";
            return (true, bestDisabled.Key, false);
        }

        // "Oltaya bir şey takıldı" (oltayaBirsey.png) YALNIZCA en alt ısırık satırında ise ve balık adı yoksa geçerlidir
        if (oltayaBirsey.HasValue && Math.Abs(oltayaBirsey.Value.Y - maxBiteY) <= 6)
        {
            _lastFishRead = $"Belirsiz_Nesne (oltayaBirsey.png, satır y={oltayaBirsey.Value.Y})";
            return (true, "Belirsiz_Nesne", false);
        }

        if (maxBiteY > 0)
        {
            _lastFishRead = $"ısırık metni algılandı (oltaya y={maxBiteY}, seçili balık eşleşmedi)";
            return (true, null, null);
        }

        _lastFishRead = "okunamadı";
        return (false, null, null);
    }

    /// <summary>
    /// Şablon dosyasının piksel alanı (karar beraberliğinde büyük şablon =
    /// daha güvenilir eşleşme). Dosya okunamazsa 0 döner.
    /// </summary>
    private long TemplateArea(string relativeTemplate)
    {
        try
        {
            var path = _vision.ResolveAssetPath(relativeTemplate);
            if (!File.Exists(path))
                return 0;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read);
            var header = new byte[24];
            if (fs.Read(header, 0, 24) < 24)
                return 0;
            // PNG IHDR: genişlik @16, yükseklik @20 (big-endian)
            int w = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            int h = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
            return (long)w * h;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Son balık okumasının teşhis metni (loglara yazılır).</summary>
    private string _lastFishRead = "-";

    /// <summary>
    /// Sohbet BAŞLIK konumundan filtre bölgesini hesaplar. Tüm ofsetler
    /// 1920x1080 referansındadır ve UiScale ile çarpılır. Kenar kısaltma
    /// EKRAN boyunca yapılır (oyun penceresi boyunca değil) — kullanıcı sohbeti
    /// oyun penceresinin dışına da taşıyabilir.
    /// </summary>
    private Rectangle ComputeFilterRegion(Point anchorPt, Rectangle searchBounds)
    {
        // Saved offsets describe the calibrated 1920x1080 layout. This is
        // distinct from the bitmap scale used to match native-size letters.
        var sc = FishingDecisions.FilterLayoutScale(GetGameFrame());
        int offX = (int)Math.Round(_state.Preferences.PetFilterOffsetX * sc);
        int offY = (int)Math.Round(_state.Preferences.PetFilterOffsetY * sc);
        int width = Math.Clamp((int)Math.Round(_state.Preferences.PetFilterWidth * sc), 100, 900);
        int height = Math.Clamp((int)Math.Round(_state.Preferences.PetFilterHeight * sc), 30, 300);

        int left = Math.Clamp(anchorPt.X + offX, searchBounds.Left, Math.Max(searchBounds.Left, searchBounds.Right - width));
        int top = Math.Clamp(anchorPt.Y + offY, searchBounds.Top, Math.Max(searchBounds.Top, searchBounds.Bottom - height));
        return new Rectangle(left, top, width, height);
    }

    /// <summary>
    /// Revalidates the chat without toggling Pet. If repair is enabled, attempts
    /// one measured drag back to the configured target during cast preparation.
    /// </summary>
    private async Task<FilterContext> EnsureFilterRegionLightAsync(Rectangle searchBounds, CancellationToken ct)
    {
        int mouseSpeed = Math.Clamp(_state.TimeSettings.MouseSpeed, 1, 15);

        var petAnchor = FindPetWindowAnchor(searchBounds);
        var state = FindChatWindowState(searchBounds, petAnchor);

        if (!state.ChatTitle.HasValue)
        {
            // A reopened chat needs one new selection; normal casts retain it.
            _verifiedBilgiTab = null;
            _verifiedBilgiTitle = null;
            _logCallback("info", "Hafif filtre denemesi: sohbet penceresi görünmüyor — 1 kez L gönderilecek.");
            string[] chatVisible = new[] { "bilgi2.png", "bilgi.png" }.Concat(ChatProtocolTemplates).ToArray();
            await PressKeyUntilVisibleAsync("l", 0x4C, 0x26, chatVisible, searchBounds, maxPresses: 2, ct, watchSeconds: 1.5, petAnchor: petAnchor);
            state = FindChatWindowState(searchBounds, petAnchor);
        }

        if (!state.ChatTitle.HasValue)
        {
            _logCallback("warn",
                "Hafif filtre denemesi: sohbet penceresi hâlâ görünmüyor — bölge boş, " +
                "seçili balık modunda yakalama yapılmayacak.");
            return new FilterContext(Rectangle.Empty, Trusted: false, ChatAnchor: null, PetAnchor: petAnchor);
        }

        var activeBilgi = state.ActiveBilgi;
        var inactiveBilgi = state.InactiveBilgi;
        var chatTitle = state.ChatTitle.Value;

        // Bilgi sekmesi aktif değilse tıkla ve imleci (+50, +50) uzağa çek (orijinal VV6MRKmSDRQ5 / WbXeZr).
        if (!activeBilgi.HasValue && inactiveBilgi.HasValue)
        {
            var bPt = inactiveBilgi.Value;
            _input.HoverAndLeftClick(bPt.X, bPt.Y, 1, mouseSpeed, 80);
            _input.MoveMouse(
                Math.Min(searchBounds.Right - 10, bPt.X + 50),
                Math.Min(searchBounds.Bottom - 10, bPt.Y + 50),
                mouseSpeed);
            await RememberBilgiActivationAsync(searchBounds, petAnchor, ct);
            for (int i = 0; i < 6 && !ct.IsCancellationRequested; i++)
            {
                await Task.Delay(50, ct);
                activeBilgi = FindChatWindowState(searchBounds, petAnchor).ActiveBilgi;
                if (activeBilgi.HasValue) break;
            }

        }

        var region = ComputeFilterRegion(chatTitle, searchBounds);
        ct.ThrowIfCancellationRequested();
        var verifiedState = FindChatWindowState(searchBounds, petAnchor);
        var gameFrame = GetGameFrame();
        var expected = new Point(
            gameFrame.Left + (int)Math.Round(gameFrame.Width * _state.Preferences.ChatTargetRelXPercent / 100.0) + _state.Preferences.ChatPinOffsetX,
            gameFrame.Top + (int)Math.Round(gameFrame.Height * _state.Preferences.ChatTargetRelYPercent / 100.0) + _state.Preferences.ChatPinOffsetY);
        if (_state.Preferences.SohbetDuzelt && verifiedState.ChatTitle.HasValue &&
            !FishingDecisions.IsAligned(verifiedState.ChatTitle.Value, expected))
        {
            var actual = verifiedState.ChatTitle.Value;
            ct.ThrowIfCancellationRequested();
            _input.HoverAndDragSmooth(actual.X, actual.Y, expected.X, expected.Y);
            _input.MoveMouse(Math.Min(searchBounds.Right - 10, expected.X + 65),
                Math.Min(searchBounds.Bottom - 10, expected.Y + 65), mouseSpeed);
            await Task.Delay(180, ct);
            verifiedState = FindChatWindowState(searchBounds, petAnchor);
            if (verifiedState.InactiveBilgi.HasValue)
            {
                var tab = verifiedState.InactiveBilgi.Value;
                _input.HoverAndLeftClick(tab.X, tab.Y, 1, mouseSpeed, 80);
                _input.MoveMouse(tab.X + 50, tab.Y + 50, mouseSpeed);
                await RememberBilgiActivationAsync(searchBounds, petAnchor, ct);
                verifiedState = FindChatWindowState(searchBounds, petAnchor);
            }
        }
        bool trusted = verifiedState.ChatTitle.HasValue && verifiedState.ActiveBilgi.HasValue;
        if (trusted)
        {
            chatTitle = verifiedState.ChatTitle!.Value;
            activeBilgi = verifiedState.ActiveBilgi;
            region = ComputeFilterRegion(chatTitle, searchBounds);
        }
        else region = Rectangle.Empty;
        _logCallback(trusted ? "info" : "warn",
            $"Filtre bölgesi (hafif yeniden hizalama): ({region.Left},{region.Top} {region.Width}x{region.Height}) " +
            $"güvenilir={trusted} | başlık ({chatTitle.X},{chatTitle.Y}).");

        return new FilterContext(region, trusted, activeBilgi, petAnchor, chatTitle);
    }

    /// <summary>
    /// Closes the mini-game window if open (_qugFR.WF1vY0 @ 0x140ac6780 / _qugFR.YO5BoPlD3Hi @ 0x140abb9c0)
    /// and immediately (~100-180 ms) cancels the fishing pull animation via Ctrl+G Horse Mount/Dismount
    /// (_qugFR.HZuf3l91_ @ 0x140ac7720).
    /// </summary>
    private async Task SkipUnwantedFishAndCancelAnimationAsync(Rectangle searchBounds, int mouseSpeed, string fishLabel, CancellationToken ct)
    {
        _state.Bot.Message = $"Filtre dışı balık ({fishLabel}) -> Mini-oyun kapatılıyor...";
        _logCallback("warn", $"Filtre dışı balık ({fishLabel}) [okuma: {_lastFishRead}].");
        _broadcastCallback();
        var wait = Stopwatch.StartNew();
        Point? center = null;
        while (wait.ElapsedMilliseconds < 2000 && !center.HasValue)
        {
            ct.ThrowIfCancellationRequested();
            center = TryLocateMiniGameCenter(searchBounds);
            if (!center.HasValue) await Task.Delay(80, ct);
        }
        if (!center.HasValue)
        {
            _logCallback("warn", "Filtre dışı mesaj var ama mini-oyun doğrulanamadı; rastgele kapatma tıklaması gönderilmedi.");
            _skipMiniGameGuardOnce = false;
            return;
        }
        var circle = BuildCircleRegion(center.Value);
        await CloseVerifiedMiniGameAsync(circle, mouseSpeed, ct);
        await FinishMiniGameAsync(new(MiniGameOutcome.ClosedUnverified, 0), circle, searchBounds, mouseSpeed, ct);
    }

    private async Task CloseVerifiedMiniGameAsync(Rectangle circle, int mouseSpeed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsMiniGameOpenNear(circle)) return;
        if (!EnsureGameFocused()) throw new InvalidOperationException("Mini-oyun kapatma için oyun odağı alınamadı.");
        var vicinity = Rectangle.Intersect(GetGameFrame(), Rectangle.Inflate(circle, 100, 130));
        var close = _vision.FindUiTemplateStrict("x.png", vicinity, 28);
        if (close.HasValue)
            _input.HoverAndLeftClick(close.Value.X, close.Value.Y, 1, mouseSpeed, 50);
        else
            _input.SendKey("{ESC}", 0x1B);
        int closedChecks = 0;
        for (int i = 0; i < 12; i++)
        {
            await Task.Delay(100, ct);
            closedChecks = IsMiniGameOpenNear(circle) ? 0 : closedChecks + 1;
            if (closedChecks >= 3) return;
        }
        _logCallback("error", "Mini-oyun kapanmadı; sonuçsuz tekrarları önlemek için otomasyon durduruldu.");
        StopFishingBot();
        ct.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Animasyon iptali — sadece Ctrl+G x2 (binek in/bin). Zırh tıklaması ve
    /// ekstra bekleme kaldırıldı: her turda ~400 ms kaybettiriyordu ve zırh şablonu
    /// envanterde görünmediğinde hiçbir işe yaramıyordu.
    /// </summary>
    private async Task PerformAnimationCancelAsync(Rectangle searchBounds, int mouseSpeed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!_state.Preferences.CancelAnimation)
        {
            await Task.Delay(3000, ct);
            return;
        }

        if (!EnsureGameFocused())
            throw new InvalidOperationException("Animasyon iptali için oyun odağı alınamadı; Ctrl+G gönderilmedi.");
        await _input.SendCtrlGMountDismountAsync(2, ct);
        _logCallback("info", "Animasyon iptali: oyun odakta, Ctrl+G iki ayrı basış olarak gönderildi.");

        await Task.Delay(Random.Shared.Next(30, 58), ct);
    }

    private int OpenOrProcessInventoryFish(Rectangle searchBounds, int maxClicks)
    {
        if (_state.OpenFishImages is null || _state.OpenFishImages.Count == 0)
            return 0;

        var templatesToOpen = new List<string>();
        foreach (var fishKey in _state.OpenFishImages)
        {
            if (InventoryFishTemplateMap.TryGetValue(fishKey, out var relPath))
                templatesToOpen.Add(relPath);
        }

        if (templatesToOpen.Count == 0)
            return 0;

        // 22 saniyelik tam-ekran 14-ölçek tarama takılmasını önlemek için:
        // Yalnızca oyun penceresinin sağ tarafındaki Envanter ızgarasını (invRegion) ve hızlı ölçekleri (FindAnyTemplateQuick) tara!
        var gameFrame = GetGameFrame();
        double sc = _vision.UiScale > 0.3 ? _vision.UiScale : 1.0;
        int invLeft = Math.Max(searchBounds.Left, gameFrame.Right - (int)Math.Round(250 * sc));
        int invTop = Math.Max(searchBounds.Top, gameFrame.Top + (int)Math.Round(150 * sc));
        var invRegion = Rectangle.FromLTRB(invLeft, invTop, gameFrame.Right, gameFrame.Bottom);
        if (invRegion.Width < 60 || invRegion.Height < 80)
            invRegion = searchBounds;

        int count = 0;
        int mouseSpeed = Math.Clamp(_state.TimeSettings.MouseSpeed, 1, 15);

        for (int i = 0; i < maxClicks; i++)
        {
            var fishMatch = _vision.FindAnyTemplateQuick(templatesToOpen, invRegion, 36);
            if (fishMatch.HasValue)
            {
                _input.HoverAndRightClick(
                    fishMatch.Value.Location.X + Random.Shared.Next(-1, 2),
                    fishMatch.Value.Location.Y + Random.Shared.Next(-1, 2),
                    1, mouseSpeed, Random.Shared.Next(115, 165));
                count++;
                continue;
            }

            break;
        }

        return count;
    }

    private async Task RunPuzzleLoopAsync(CancellationToken ct)
    {
        int mouseSpeed = Math.Clamp(_state.TimeSettings.MouseSpeed, 1, 15);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var (hWnd, _, _) = _vision.FindTargetWindow();
                if (hWnd != nint.Zero)
                    _input.FocusWindow(hWnd);

                var searchBounds = GetGameFrame();

                // Click confirm buttons if present (yapbozevet.png / yapboztamam.png)
                var confirm = _vision.FindAnyTemplate(new[] { "yapbozevet.png", "yapboztamam.png", "tamam.png" }, searchBounds, 45);
                if (confirm.HasValue)
                {
                    _input.HoverAndLeftClick(confirm.Value.Location.X, confirm.Value.Location.Y, 1, mouseSpeed, 120);
                    await Task.Delay(250, ct);
                }

                // Locate puzzle box (yabbozkutu.png) and empty board slot (bosyapboz.png / yapboz.png)
                var box = _vision.FindTemplate("yabbozkutu.png", searchBounds, 45);
                var board = _vision.FindAnyTemplate(new[] { "bosyapboz.png", "yapboz.png" }, searchBounds, 45);

                if (box.HasValue && board.HasValue)
                {
                    _input.HoverAndLeftClick(box.Value.X, box.Value.Y, 1, mouseSpeed, 100);
                    await Task.Delay(Math.Clamp(_state.TimeSettings.PuzzleActionDelay, 40, 500), ct);
                    _input.HoverAndLeftClick(board.Value.Location.X, board.Value.Location.Y, 1, mouseSpeed, 100);

                    _state.Activity.PuzzleSolvedTotal++;
                    _state.Bot.Message = $"Yapboz parçası yerleştirildi (#{_state.Activity.PuzzleSolvedTotal})";
                    _logCallback("info", $"Yapboz kutusu ({box.Value.X},{box.Value.Y}) -> tahtaya ({board.Value.Location.X},{board.Value.Location.Y}) yerleştirildi.");
                    _broadcastCallback();
                }
                else
                {
                    _state.Bot.Message = "Ekranda yapboz tahtası (yapboz.png / yabbozkutu.png) bekleniyor...";
                    _broadcastCallback();
                }

                await Task.Delay(Math.Clamp(_state.TimeSettings.PuzzleActionDelay * 6, 350, 2000), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
