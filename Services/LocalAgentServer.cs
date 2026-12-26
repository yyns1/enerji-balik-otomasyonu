using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EnerjiVeBalikOtomasyonu.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace EnerjiVeBalikOtomasyonu.Services;

public sealed record WindowLifecycleCallbacks(
    Action Show,
    Action Hide,
    Action Minimize,
    Action BeginDrag,
    Func<string?> PickFolder,
    Action RequestShutdown
);

/// <summary>
/// Clean-room Local Loopback Agent Server (127.0.0.1:ephemeral).
/// Serves embedded SPA assets, provides Bearer-authenticated /agent/* REST routes,
/// and broadcasts real-time state updates over /ws WebSocket connections.
/// </summary>
public sealed class LocalAgentServer : IAsyncDisposable
{
    private readonly AppState _state;
    private readonly AutomationEngine _automation;
    private readonly string _configFilePath;
    private readonly ConcurrentDictionary<Guid, WebSocket> _wsClients = new();
    private readonly object _stateLock = new();

    private WebApplication? _app;
    private WindowLifecycleCallbacks? _lifecycle;

    public string BaseUrl { get; private set; } = "";
    public string AgentToken { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private string? _runtimeFilePath;

    /// <summary>
    /// Çalışan agent'ın port/token bilgisini sabit bir dosyaya yazar.
    /// Harici araçlar (ör. tools/scan.ps1) portu tahmin etmek zorunda kalmaz.
    /// </summary>
    private void WriteRuntimeFile()
    {
        try
        {
            var appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EnerjiVeBalikOtomasyonu");
            Directory.CreateDirectory(appDataDir);
            _runtimeFilePath = Path.Combine(appDataDir, "runtime.json");

            var payload = JsonSerializer.Serialize(new
            {
                baseUrl = BaseUrl,
                port = new Uri(BaseUrl).Port,
                token = AgentToken,
                pid = Environment.ProcessId,
                startedAt = DateTime.Now.ToString("O")
            }, new JsonSerializerOptions { WriteIndented = true });

            File.WriteAllText(_runtimeFilePath, payload);
        }
        catch
        {
            // Teşhis dosyası yazılamazsa uygulama çalışmaya devam eder.
        }
    }

    private void DeleteRuntimeFile()
    {
        try
        {
            if (_runtimeFilePath is not null && File.Exists(_runtimeFilePath))
                File.Delete(_runtimeFilePath);
        }
        catch { }
    }

    public LocalAgentServer()
    {
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EnerjiVeBalikOtomasyonu");
        Directory.CreateDirectory(appDataDir);
        _configFilePath = Path.Combine(appDataDir, "state.json");

        _state = LoadOrCreateState();
        _automation = new AutomationEngine(_state, AppendLog, BroadcastState);
        AppendLog("info", "Yerel servis hazır.");
    }

    public void SetLifecycle(WindowLifecycleCallbacks callbacks)
    {
        _lifecycle = callbacks;
    }

    public string GetUiUrl() => $"{BaseUrl}/";
    public string GetSimulatorUrl() => $"{BaseUrl}/simulator";

    public void TriggerShowWindow() => _lifecycle?.Show();
    public void TriggerStartBot() => _automation.StartFishingBot(() => _lifecycle?.Minimize());
    public void TriggerStopBot() => _automation.StopFishingBot();
    public void TriggerStartPuzzle() => _automation.StartPuzzleBot();
    public void TriggerStopPuzzle() => _automation.StopPuzzleBot();

    public async Task StartAsync()
    {
        var port = GetFreeLoopbackPort();
        BaseUrl = $"http://127.0.0.1:{port}";

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>()
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(opts =>
        {
            opts.Listen(IPAddress.Loopback, port);
        });

        _app = builder.Build();
        _app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(15)
        });

        ConfigureRoutes(_app);
        await _app.StartAsync();
        WriteRuntimeFile();
        AppendLog("info", $"Loopback HTTP/WS Agent dinlemede: {BaseUrl}");
    }

    private void ConfigureRoutes(WebApplication app)
    {
        var expectedHost = new Uri(BaseUrl).Authority;
        app.Use(async (ctx, next) =>
        {
            if (!string.Equals(ctx.Request.Host.Value, expectedHost, StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            await next();
        });

        // 1. WebSocket endpoint (/ws)
        app.Map("/ws", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = 400;
                return;
            }

            var origin = context.Request.Headers.Origin.ToString();
            if ((!string.IsNullOrEmpty(origin) && !string.Equals(origin, BaseUrl, StringComparison.OrdinalIgnoreCase))
                || !context.WebSockets.WebSocketRequestedProtocols.Contains(AgentToken, StringComparer.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            using var ws = await context.WebSockets.AcceptWebSocketAsync(AgentToken);
            var id = Guid.NewGuid();
            _wsClients[id] = ws;

            try
            {
                await SendStateToSocketAsync(ws);
                var buf = new byte[1024];
                while (ws.State == WebSocketState.Open)
                {
                    var res = await ws.ReceiveAsync(buf, context.RequestAborted);
                    if (res.MessageType == WebSocketMessageType.Close)
                        break;
                }
            }
            catch
            {
                // socket closed
            }
            finally
            {
                _wsClients.TryRemove(id, out _);
            }
        });

        // 2. Bearer token check middleware for /agent/*
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/agent"))
            {
                var auth = ctx.Request.Headers.Authorization.ToString();
                if (!auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(auth["Bearer ".Length..].Trim(), AgentToken, StringComparison.Ordinal))
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await ctx.Response.WriteAsJsonAsync(new { ok = false, error = new { code = "unauthorized", message = "Geçerli oturum anahtarı gerekli." } });
                    return;
                }
            }
            await next();
        });

        // 3. Central State GET & PATCH (/agent/state)
        app.MapGet("/agent/state", () =>
        {
            lock (_stateLock)
            {
                return Results.Json(new { ok = true, data = _state });
            }
        });

        app.MapMethods("/agent/state", new[] { "PATCH" }, async (HttpContext ctx) =>
        {
            var patch = await JsonSerializer.DeserializeAsync<StatePatchRequest>(ctx.Request.Body);
            if (patch is not null)
            {
                lock (_stateLock)
                {
                    if (patch.Fish is not null) _state.Fish = patch.Fish;
                    if (patch.OpenFishImages is not null) _state.OpenFishImages = patch.OpenFishImages;
                    if (patch.Preferences is not null)
                    {
                        _state.Preferences = patch.Preferences;
                        _state.System.TargetPathSet = !string.IsNullOrWhiteSpace(_state.Preferences.TargetFolder);
                    }
                    if (patch.TimeSettings is not null)
                    {
                        // min > max yapılandırması anlamsız gecikmeler üretiyordu; normalize et.
                        if (patch.TimeSettings.RandomDelayMin > patch.TimeSettings.RandomDelayMax)
                        {
                            (patch.TimeSettings.RandomDelayMin, patch.TimeSettings.RandomDelayMax) =
                                (patch.TimeSettings.RandomDelayMax, patch.TimeSettings.RandomDelayMin);
                        }
                        _state.TimeSettings = patch.TimeSettings;
                    }
                    if (patch.Shortcuts is not null) _state.Shortcuts = patch.Shortcuts;
                    if (patch.ProxySettings is not null) _state.ProxySettings = patch.ProxySettings;
                    if (!string.IsNullOrWhiteSpace(patch.Language)) _state.User.Language = patch.Language;
                    SaveState();
                }
                AppendLog("info", "Yapılandırma ve filtre ayarları kaydedildi.");
                BroadcastState();
            }
            return Results.Json(new { ok = true, data = _state });
        });

        // 5. Automation Bot Routes (/agent/bot/*)
        app.MapPost("/agent/bot/start", () =>
        {
            var res = _automation.StartFishingBot(() => _lifecycle?.Minimize());
            if (!res.Ok)
                return Results.Json(new { ok = false, error = new { code = "bot_error", message = res.Message } }, statusCode: 400);
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/bot/stop", () =>
        {
            _automation.StopFishingBot();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/bot/puzzle/start", () =>
        {
            var res = _automation.StartPuzzleBot();
            if (!res.Ok)
                return Results.Json(new { ok = false, error = new { code = "puzzle_error", message = res.Message } }, statusCode: 400);
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/bot/puzzle/stop", () =>
        {
            _automation.StopPuzzleBot();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/bot/puzzle/scan", () =>
        {
            _automation.ScanPuzzleBoardOnce();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/bot/grill-fish", () =>
        {
            _automation.GrillFishOnce();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/bot/buy-bait", () =>
        {
            _automation.BuyBaitOnce();
            return Results.Json(new { ok = true, data = _state });
        });

        // 5.5. Diagnostics (/agent/debug/*) — calibration and verification, no side effects
        app.MapGet("/agent/debug/scan", () =>
        {
            var diag = _automation.ScanDiagnostics();
            return Results.Json(new { ok = true, data = diag });
        });

        // Port/script gerektirmeyen teşhis: tarama sonucunu doğrudan olay loguna yazar.
        app.MapPost("/agent/debug/scan-log", () =>
        {
            _automation.LogScanDiagnostics();
            return Results.Json(new { ok = true });
        });

        app.MapGet("/agent/debug/screenshot", () =>
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EnerjiVeBalikOtomasyonu",
                "diagnostics");
            var file = Path.Combine(dir, $"screen_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            var saved = _automation.SaveDiagnosticScreenshot(file);
            if (saved is null)
                return Results.Json(new { ok = false, error = new { code = "capture_failed", message = "Ekran görüntüsü alınamadı." } }, statusCode: 500);
            return Results.Json(new { ok = true, path = saved });
        });

        // 6. Proxy Controller Routes (/agent/proxy/*)
        app.MapPost("/agent/proxy/start", () =>
        {
            lock (_stateLock)
            {
                _state.ProxyStatus.Active = true;
                _state.ProxyStatus.Healthy = true;
                _state.ProxyStatus.Endpoint = $"socks5://{_state.ProxySettings.Host}:{_state.ProxySettings.Port}";
                _state.ProxyStatus.LastVerifiedAt = DateTime.Now.ToString("HH:mm:ss");
            }
            AppendLog("success", $"SOCKS5 Tünel yönlendirici etkinleştirildi: {_state.ProxyStatus.Endpoint}");
            BroadcastState();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/proxy/stop", () =>
        {
            lock (_stateLock)
            {
                _state.ProxyStatus.Active = false;
                _state.ProxyStatus.Healthy = false;
                _state.ProxyStatus.Endpoint = "Devre Dışı";
            }
            AppendLog("warn", "SOCKS5 Tünel yönlendirici durduruldu.");
            BroadcastState();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/proxy/verify", async () =>
        {
            var host = _state.ProxySettings.Host;
            var port = _state.ProxySettings.Port;
            var reachable = false;
            try
            {
                using var tcp = new TcpClient();
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1200));
                await tcp.ConnectAsync(host, port, cts.Token);
                reachable = true;
            }
            catch
            {
                reachable = false;
            }

            lock (_stateLock)
            {
                _state.ProxyStatus.Healthy = reachable;
                _state.ProxyStatus.LastVerifiedAt = DateTime.Now.ToString("HH:mm:ss");
            }
            AppendLog(reachable ? "success" : "warn",
                reachable
                    ? $"Proxy bağlantı testi başarılı ({host}:{port} erişilebilir)."
                    : $"Proxy uç noktasına ({host}:{port}) şu an TCP bağlantısı kurulamadı.");
            BroadcastState();
            return Results.Json(new { ok = true, data = _state });
        });

        // 7. System & Activity Routes (/agent/activity/*, /agent/system/*)
        app.MapPost("/agent/activity/reset", () =>
        {
            lock (_stateLock)
            {
                _state.Activity = new ActivityMetrics();
            }
            AppendLog("info", "Oturum istatistik sayaçları sıfırlandı.");
            BroadcastState();
            return Results.Json(new { ok = true, data = _state });
        });

        app.MapPost("/agent/system/select-metin2-folder", () =>
        {
            var selected = _lifecycle?.PickFolder?.Invoke();
            if (!string.IsNullOrWhiteSpace(selected))
            {
                lock (_stateLock)
                {
                    _state.Preferences.TargetFolder = selected;
                    _state.System.TargetPathSet = true;
                    SaveState();
                }
                AppendLog("success", $"Hedef çalışma klasörü seçildi: {selected}");
                BroadcastState();
            }
            return Results.Json(new { ok = true, data = _state });
        });

        // 8. Window Lifecycle Routes (/agent/app/*)
        app.MapPost("/agent/app/begin-drag", () =>
        {
            _lifecycle?.BeginDrag();
            return Results.Json(new { ok = true });
        });

        app.MapPost("/agent/app/minimize", () =>
        {
            _lifecycle?.Minimize();
            return Results.Json(new { ok = true });
        });

        app.MapPost("/agent/app/hide", () =>
        {
            _lifecycle?.Hide();
            return Results.Json(new { ok = true });
        });

        app.MapPost("/agent/app/quit", () =>
        {
            _lifecycle?.RequestShutdown();
            return Results.Json(new { ok = true });
        });

        app.MapPost("/agent/app/open-simulator", () =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = GetSimulatorUrl(),
                    UseShellExecute = true
                });
                AppendLog("info", $"Local Balık Test Simülatörü açıldı: {GetSimulatorUrl()}");
                BroadcastState();
            }
            catch (Exception ex)
            {
                AppendLog("error", $"Simülatör açılamadı: {ex.Message}");
            }
            return Results.Json(new { ok = true, url = GetSimulatorUrl() });
        });

        // 9. Embedded Static Assets (/, /styles.css, /app.js)
        app.MapGet("/", async ctx =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            var html = ReadEmbeddedResource("wwwroot.index.html");
            // Inject session bootstrap variables just like the native Go agent does
            var injection = $"<script>window.__AGENT_BASE_URL__=\"{BaseUrl}\";window.__AGENT_TOKEN__=\"{AgentToken}\";</script>";
            html = html.Replace("<!--__AGENT_BOOTSTRAP__-->", injection, StringComparison.Ordinal);
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync(html);
        });

        app.MapGet("/styles.css", async ctx =>
        {
            ctx.Response.ContentType = "text/css; charset=utf-8";
            await ctx.Response.WriteAsync(ReadEmbeddedResource("wwwroot.styles.css"));
        });

        app.MapGet("/app.js", async ctx =>
        {
            ctx.Response.ContentType = "application/javascript; charset=utf-8";
            await ctx.Response.WriteAsync(ReadEmbeddedResource("wwwroot.app.js"));
        });

        // 10. Serve template images and interactive Local Test Fishing Arena (/simulator)
        app.MapGet("/images/{**filePath}", async (HttpContext ctx, string filePath) =>
        {
            var contentType = Path.GetExtension(filePath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".ico" => "image/x-icon",
                ".svg" => "image/svg+xml",
                _ => null
            };
            var segments = filePath.Split('/');
            if (contentType is null || segments.Any(part => part.Length == 0 || part is "." or ".."
                || part.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.' or ' '))))
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "images"));
            var file = new FileInfo(Path.GetFullPath(Path.Combine(root, filePath)));
            if (!file.FullName.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || !file.Exists || IsLinkedImagePath(file, root))
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            ctx.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
            ctx.Response.ContentType = contentType;
            await ctx.Response.SendFileAsync(file.FullName);
        });

        app.MapGet("/simulator", async ctx =>
        {
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync(BuildLocalTestSimulatorHtml());
        });
    }

    private static bool IsLinkedImagePath(FileInfo file, string root)
    {
        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return true;
        for (var directory = file.Directory; directory is not null; directory = directory.Parent)
        {
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return true;
            if (string.Equals(directory.FullName, root, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static string BuildLocalTestSimulatorHtml() => """
<!DOCTYPE html>
<html lang="tr">
<head>
  <meta charset="utf-8" />
  <title>Metin2 Local Fishing Test Arena | Enerji ve Balık Otomasyonu</title>
  <style>
    * { box-sizing: border-box; user-select: none; }
    body {
      margin: 0; background: #0c1322; color: #e2e8f0;
      font-family: 'Segoe UI', system-ui, sans-serif;
      display: flex; flex-direction: column; height: 100vh; overflow: hidden;
    }
    header {
      background: #131c31; padding: 10px 18px; border-bottom: 1px solid #263554;
      display: flex; justify-content: space-between; align-items: center;
    }
    .badge {
      background: #1e293b; border: 1px solid #38bdf8; color: #38bdf8;
      padding: 4px 10px; border-radius: 6px; font-size: 12px; font-weight: 600;
    }
    .arena {
      flex: 1; display: grid; grid-template-columns: 320px 1fr 280px; gap: 16px; padding: 16px;
    }
    .panel {
      background: #111827; border: 1px solid #1f2937; border-radius: 8px; padding: 14px;
      display: flex; flex-direction: column; gap: 12px;
    }
    .panel h3 { margin: 0; font-size: 14px; color: #93c5fd; border-bottom: 1px solid #1f2937; padding-bottom: 8px; }
    /* Exact 1:1 pixel rendering for template matching */
    img.tpl { image-rendering: pixelated; display: inline-block; cursor: pointer; }
    .center-stage {
      position: relative; background: radial-gradient(circle at center, #132a4a 0%, #091326 100%);
      border: 1px solid #263554; border-radius: 8px; display: flex; flex-direction: column;
      align-items: center; justify-content: space-between; padding: 16px;
    }
    /* 200x200 Mini-Game Circle Window */
    #minigame-box {
      width: 220px; height: 260px; background: #1c2430; border: 2px solid #64748b;
      border-radius: 8px; position: relative; display: none; flex-direction: column; align-items: center;
      padding-top: 8px;
    }
    #circle-area {
      width: 200px; height: 200px; border-radius: 50%;
      background: #153e5c; border: 2px solid #38bdf8;
      position: relative; overflow: hidden; margin-top: 6px;
    }
    #mg-center-anchor {
      position: absolute; left: 50%; top: 50%; transform: translate(-50%, -50%);
      pointer-events: none; z-index: 2;
    }
    #moving-fish {
      position: absolute; left: 70px; top: 70px; z-index: 5; cursor: crosshair;
    }
    .skill-bar {
      display: flex; gap: 16px; align-items: center; background: #0f172a;
      border: 1px solid #334155; padding: 10px 20px; border-radius: 8px;
    }
    .slot {
      display: flex; flex-direction: column; align-items: center; gap: 4px;
      background: #1e293b; padding: 8px; border-radius: 6px; border: 1px solid #334155;
    }
    .slot span { font-size: 11px; color: #94a3b8; }
    .inv-grid {
      display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px;
    }
    .status-line {
      font-size: 13px; padding: 8px 12px; border-radius: 6px; background: #0f172a; border: 1px solid #334155;
    }
    #chat-box {
      width: 100%; background: rgba(0, 0, 0, 0.78); border: 1px solid #334155;
      padding: 10px; border-radius: 6px; min-height: 70px; display: flex; flex-direction: column; gap: 6px;
    }
  </style>
</head>
<body oncontextmenu="return false;">
  <header>
    <div>
      <strong>Metin2 Local Fishing Test Arena</strong>
      <span style="font-size:12px;color:#94a3b8;margin-left:10px;">(1:1 Gerçek Şablon Piksel Simülatörü — F5: Başlat / F6: Durdur)</span>
    </div>
    <div class="badge" id="state-badge">Durum: Yem Bekleniyor (Sağ Tık)</div>
  </header>

  <div class="arena">
    <!-- Left: Chat & Status -->
    <div class="panel">
      <h3>Sohbet & Oyun Durumu</h3>
      <div class="status-line" id="step-desc">1. Envanterdeki Solucan'a <b>Sağ Tıklayın</b>.</div>
      <div class="status-line">Takılı Yem: <b id="bait-state" style="color:#f87171;">YOK</b> | İsabet: <b id="hit-count">0 / 3</b> | Tutulan: <b id="catch-count" style="color:#4ade80;">0</b></div>
      <div id="chat-box">
        <img class="tpl" src="/images/sohbet.png" alt="sohbet" />
        <div id="chat-event-slot"></div>
      </div>
      <div style="margin-top:auto;font-size:12px;color:#94a3b8;line-height:1.5;">
        Bu pencere ekranda açıkken <b>Enerji ve Balık Otomasyonu</b> üzerinden <b>Otomasyonu Başlat (F5)</b> tuşuna bastığınızda:<br/>
        • Fare otomatik olarak <code>solucan.png</code> şablonunu bulup <b>sağ tıklar</b>,<br/>
        • <code>fishing.png</code> şablonunu bulup oltayı atar,<br/>
        • Açılan 200x200 çemberde <code>miniGameOrta.png</code> merkezini baz alarak hareketli <code>balikTutarken.png</code> hedefine <b>3 kez sol tıklar</b>.
      </div>
    </div>

    <!-- Center: Mini-Game & Skill Bar -->
    <div class="center-stage">
      <div style="font-size:13px;color:#93c5fd;">Mini-Oyun Alanı (Olta atıldığında 200x200 çember açılır)</div>

      <div id="minigame-box">
        <img class="tpl" src="/images/minioyun.png" alt="minioyun" />
        <div id="circle-area">
          <img id="mg-center-anchor" class="tpl" src="/images/miniGameOrta.png" alt="miniGameOrta" />
          <img id="moving-fish" class="tpl" src="/images/balikTutarken.png" alt="balikTutarken" />
        </div>
      </div>

      <div class="skill-bar">
        <div class="slot" id="slot-bait-bar">
          <img class="tpl" src="/images/solucan.png" id="skill-bait" title="Sağ Tık: Yem Tak" />
          <span>Yem (Sağ Tık)</span>
        </div>
        <div class="slot" id="slot-fishing-bar">
          <img class="tpl" src="/images/fishing.png" id="skill-fishing" title="Sağ/Sol Tık: Olta At" />
          <span>Balıkçılık (Tıkla)</span>
        </div>
        <div class="slot" id="slot-olta-bar">
          <img class="tpl" src="/images/olta.png" id="skill-olta" title="Olta" />
          <span>Olta Simgesi</span>
        </div>
      </div>
    </div>

    <!-- Right: Inventory (1:1 templates) -->
    <div class="panel">
      <h3>Envanter (<img class="tpl" src="/images/envanter.png" style="vertical-align:middle;" />)</h3>
      <div style="display:flex;gap:8px;align-items:center;">
        <img class="tpl" src="/images/env1.png" />
        <img class="tpl" src="/images/env2.png" />
      </div>
      <div class="inv-grid">
        <div class="slot">
          <img class="tpl" src="/images/solucan100.png" id="inv-bait-100" />
          <span>Solucan 100</span>
        </div>
        <div class="slot">
          <img class="tpl" src="/images/hamur.png" id="inv-bait-hamur" />
          <span>Hamur</span>
        </div>
        <div class="slot">
          <img class="tpl" src="/images/kesisplaka.png" id="inv-armor" />
          <span>Keşiş Plaka</span>
        </div>
        <div class="slot">
          <img class="tpl" src="/images/balik/sudak.png" id="inv-fish-sudak" />
          <span>Sudak Balığı</span>
        </div>
        <div class="slot">
          <img class="tpl" src="/images/balik/levrek.png" id="inv-fish-levrek" />
          <span>Levrek</span>
        </div>
      </div>
    </div>
  </div>

  <script>
    let hasBait = false;
    let mgActive = false;
    let hits = 0;
    let catches = 0;
    let moveTimer = null;

    const badge = document.getElementById('state-badge');
    const stepDesc = document.getElementById('step-desc');
    const baitState = document.getElementById('bait-state');
    const hitCount = document.getElementById('hit-count');
    const catchCount = document.getElementById('catch-count');
    const mgBox = document.getElementById('minigame-box');
    const movingFish = document.getElementById('moving-fish');
    const chatSlot = document.getElementById('chat-event-slot');

    function equipBait(e) {
      e.preventDefault();
      hasBait = true;
      baitState.textContent = 'SOLUCAN HAZIR';
      baitState.style.color = '#4ade80';
      badge.textContent = 'Durum: Yem Takıldı -> Oltaya Tıklayın';
      stepDesc.innerHTML = '2. Yem takıldı! Şimdi <b>Balıkçılık (fishing.png)</b> simgesine tıklayın.';
      chatSlot.innerHTML = '<img class="tpl" src="/images/su_anki_yemi.png" />';
    }

    function castRod(e) {
      e.preventDefault();
      if (!hasBait) {
        chatSlot.innerHTML = '<img class="tpl" src="/images/onceYemiGecir.png" />';
        stepDesc.innerHTML = '<span style="color:#f87171;">Önce yemi oltaya geçirin (Solucana sağ tıklayın)!</span>';
        return;
      }
      hasBait = false;
      baitState.textContent = 'KULLANILDI';
      baitState.style.color = '#fbbf24';
      hits = 0;
      hitCount.textContent = '0 / 3';
      badge.textContent = 'Durum: Olta Atıldı -> Balık Bekleniyor...';
      stepDesc.innerHTML = '3. Olta suda, 1 sn içinde mini-oyun açılacak...';
      chatSlot.innerHTML = '<img class="tpl" src="/images/oltayaBirsey.png" /><br/><img class="tpl" src="/images/sudak.png" />';

      setTimeout(startMiniGame, 900);
    }

    function startMiniGame() {
      mgActive = true;
      hits = 0;
      mgBox.style.display = 'flex';
      badge.textContent = 'Durum: Mini-Oyun Aktif (3 Kez Balığa Sol Tıklayın)';
      stepDesc.innerHTML = '4. Çember içindeki <b>balikTutarken.png</b> hedefine 3 kez sol tıklayın!';
      moveFishRandomly();
      if (moveTimer) clearInterval(moveTimer);
      moveTimer = setInterval(moveFishRandomly, 650);
    }

    function moveFishRandomly() {
      if (!mgActive) return;
      const angle = Math.random() * Math.PI * 2;
      const radius = 15 + Math.random() * 48;
      const x = Math.round(82 + Math.cos(angle) * radius);
      const y = Math.round(82 + Math.sin(angle) * radius);
      movingFish.style.left = x + 'px';
      movingFish.style.top = y + 'px';
    }

    movingFish.addEventListener('mousedown', (e) => {
      if (e.button !== 0 || !mgActive) return;
      hits++;
      hitCount.textContent = hits + ' / 3';
      if (hits >= 3) {
        mgActive = false;
        clearInterval(moveTimer);
        mgBox.style.display = 'none';
        catches++;
        catchCount.textContent = catches;
        badge.textContent = 'Durum: Balık Tutuldu! Yeni Yem Bekleniyor';
        stepDesc.innerHTML = 'Tebrikler! Balık yakalandı. Yeni tur için Solucana sağ tıklayın.';
      } else {
        moveFishRandomly();
      }
    });

    ['skill-bait', 'inv-bait-100', 'inv-bait-hamur'].forEach(id => {
      const el = document.getElementById(id);
      el.addEventListener('contextmenu', equipBait);
      el.addEventListener('mousedown', (e) => { if (e.button === 2) equipBait(e); });
    });

    ['skill-fishing', 'skill-olta'].forEach(id => {
      const el = document.getElementById(id);
      el.addEventListener('contextmenu', castRod);
      el.addEventListener('click', castRod);
    });
  </script>
</body>
</html>
""";

    private void AppendLog(string level, string message)
    {
        var nowStr = DateTime.Now.ToString("HH:mm:ss");
        lock (_stateLock)
        {
            _state.Events.Insert(0, new AgentEventLog
            {
                At = nowStr,
                Level = level,
                Message = message
            });
            if (_state.Events.Count > 60)
            {
                _state.Events.RemoveRange(60, _state.Events.Count - 60);
            }
        }

        try
        {
            var logDir = Path.Combine(Path.GetDirectoryName(_configFilePath) ?? AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logDir);
            var logLine = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level.ToUpperInvariant()}] {message}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(logDir, "agent.log"), logLine);
        }
        catch
        {
            // ignore disk log errors
        }
    }

    private void BroadcastState()
    {
        foreach (var kv in _wsClients)
        {
            if (kv.Value.State == WebSocketState.Open)
            {
                _ = SendStateToSocketAsync(kv.Value);
            }
        }
    }

    private async Task SendStateToSocketAsync(WebSocket ws)
    {
        try
        {
            byte[] payload;
            lock (_stateLock)
            {
                payload = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    type = "state_snapshot",
                    data = _state
                });
            }
            await ws.SendAsync(payload, WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch
        {
            // ignore disconnected client
        }
    }

    private AppState LoadOrCreateState()
    {
        try
        {
            if (File.Exists(_configFilePath))
            {
                var json = File.ReadAllText(_configFilePath);
                var loaded = JsonSerializer.Deserialize<AppState>(json);
                if (loaded is not null)
                {
                    NormalizeState(loaded);
                    return loaded;
                }
            }
        }
        catch { }

        return new AppState();
    }

    /// <summary>
    /// Diskten gelen tutarsız değerleri düzeltir. Ör. randomDelayMin > randomDelayMax
    /// olması anlamsız gecikmeler üretiyordu.
    /// </summary>
    private static void NormalizeState(AppState state)
    {
        var t = state.TimeSettings;
        if (t.RandomDelayMin > t.RandomDelayMax)
        {
            (t.RandomDelayMin, t.RandomDelayMax) = (t.RandomDelayMax, t.RandomDelayMin);
        }

        t.BaitClickDelay = Math.Clamp(t.BaitClickDelay, 40, 2000);
        t.ArmorClickDelay = Math.Clamp(t.ArmorClickDelay, 40, 2000);
        t.MouseSpeed = Math.Clamp(t.MouseSpeed, 1, 15);
        t.RandomDelayMin = Math.Clamp(t.RandomDelayMin, 50, 5000);
        t.RandomDelayMax = Math.Clamp(t.RandomDelayMax, 50, 5000);

        // Tek seferlik migrasyon: filtre ofsetleri, kullanıcının hedef ekran
        // görüntüsünden ÖLÇÜLEN değerlerine (§19: metin alanı başlığın
        // -183..+506 / +54..+147 aralığında) taşınır. Eski -160/+22/420x78
        // bölgeyi metin alanının üstüne kaydırıyordu (okuma hatası).
        // Kullanıcı sonradan kendisi değiştirirse bu blok devreye girmez.
        var p = state.Preferences;
        bool isOldDefault = p.PetFilterOffsetX == -20 && p.PetFilterOffsetY == 50
                            && p.PetFilterWidth == 400 && p.PetFilterHeight == 90;
        bool isShiftedDefault = p.PetFilterOffsetX == -160 && p.PetFilterOffsetY == 22
                                && p.PetFilterWidth == 420 && p.PetFilterHeight == 78;
        if (isOldDefault || isShiftedDefault)
        {
            p.PetFilterOffsetX = -183;
            p.PetFilterOffsetY = 54;
            p.PetFilterWidth = 689;
            p.PetFilterHeight = 93;
        }

        // Eski %66.6 hedef yüksekliği, sohbet başlığını Pet siyah zemininin ortasına
        // koyduğu için başlığın ~50-95 px altındaki sohbet metin alanını siyah zeminin
        // ALTINA sarkıtıyordu ("siyah fontun önüne koymuyor biraz daha aşağıda hizalıyor").
        // %58.0 yüksekliği başlığı yukarı çekerek metin alanını tam siyah zeminin önüne oturtur.
        if (Math.Abs(p.ChatTargetRelYPercent - 66.6) < 0.5)
        {
            p.ChatTargetRelYPercent = 58.0;
        }

        // Eski state.json dosyalarında olmayan balık anahtarlarını tamamla.
        // Eksik anahtar = TryGetValue false = "istenmiyor" sanılıyordu; yeni
        // eklenen balıklar (Minik_Balik vb.) böylece doğru şekilde seçilebilir.
        if (state.Fish is not null)
        {
            foreach (var kv in AppState.DefaultFishSelection())
            {
                if (!state.Fish.ContainsKey(kv.Key))
                    state.Fish[kv.Key] = kv.Value;
            }
        }
    }

    private void SaveState()
    {
        try
        {
            var json = JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_configFilePath, json);
        }
        catch { }
    }

    private static string ReadEmbeddedResource(string suffix)
    {
        var asm = Assembly.GetExecutingAssembly();
        var resourceName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (resourceName is null)
            return "";
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null)
            return "";
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public async ValueTask DisposeAsync()
    {
        await _automation.ShutdownAsync();
        DeleteRuntimeFile();
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
