using System.Text.Json.Serialization;

namespace EnerjiVeBalikOtomasyonu.Models;

public sealed class AppState
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.0";

    [JsonPropertyName("user")]
    public UserSessionState User { get; set; } = new();

    [JsonPropertyName("bot")]
    public BotRuntimeState Bot { get; set; } = new();

    [JsonPropertyName("fish")]
    public Dictionary<string, bool> Fish { get; set; } = DefaultFishSelection();

    [JsonPropertyName("openFishImages")]
    public List<string> OpenFishImages { get; set; } = new() { "Sudak", "Levrek", "Sazan" };

    [JsonPropertyName("preferences")]
    public BotPreferences Preferences { get; set; } = new();

    [JsonPropertyName("timeSettings")]
    public TimingSettings TimeSettings { get; set; } = new();

    [JsonPropertyName("shortcuts")]
    public ShortcutSettings Shortcuts { get; set; } = new();

    [JsonPropertyName("proxySettings")]
    public ProxySettings ProxySettings { get; set; } = new();

    [JsonPropertyName("proxyStatus")]
    public ProxyRuntimeStatus ProxyStatus { get; set; } = new();

    [JsonPropertyName("system")]
    public SystemCheckState System { get; set; } = new();

    [JsonPropertyName("activity")]
    public ActivityMetrics Activity { get; set; } = new();

    [JsonPropertyName("events")]
    public List<AgentEventLog> Events { get; set; } = new();

    public static Dictionary<string, bool> DefaultFishSelection() => new()
    {
        ["Yabbie_Yengeci"] = true,
        ["Altin_Sudak"] = true,
        ["Palamut_Baligi"] = true,
        ["Kadife_Baligi"] = true,
        ["Kurbaga_Baligi"] = false,
        ["Zargana"] = true,
        ["Levrek"] = true,
        ["Kral_Yengeci"] = true,
        ["Deniz_Kizi_Anahtari"] = true,
        ["Yilan_Basi_Baligi"] = false,
        ["Dere_Alabaligi"] = true,
        ["Sazan"] = true,
        ["Sudak"] = true,
        ["Aynali_Sazan"] = true,
        ["Gokkusagi_Alabaligi"] = true,
        ["Altin_Yuzuk"] = true,
        ["Gumus_Anahtar"] = true,
        ["Altin_Anahtar"] = true,
        // Orijinal M2Fish'te seçilebilen ama burada eksik olan balıklar.
        // Varsayılan false: okuma artık doğru isimle yapılır, istenirse
        // arayüzden açılıp kapatılabilir.
        ["Buyuk_Sudak"] = false,
        ["Minik_Balik"] = false,
        ["Hamsi"] = false,
        ["Ringa"] = false,
        ["Som_Baligi"] = false,
        ["Tekir_Baligi"] = false,
        ["Nehir_Alabaligi"] = false,
        ["Ot_Sazani"] = false,
        ["Yayin_Baligi"] = false,
        ["Sac_Boyalari"] = false,
        ["Bilge_Kral_ve_Lucy"] = false,
        ["Kacagin_Pelerini"] = false,
        ["Altin_Parcasi"] = false
    };
}

public sealed class UserSessionState
{
    [JsonPropertyName("language")]
    public string Language { get; set; } = "tr";
}

public sealed class BotRuntimeState
{
    [JsonPropertyName("isRunning")]
    public bool IsRunning { get; set; }

    [JsonPropertyName("isPuzzleRunning")]
    public bool IsPuzzleRunning { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "idle";

    [JsonPropertyName("message")]
    public string Message { get; set; } = "Hazır (Beklemede)";

    [JsonPropertyName("lastStartedAt")]
    public string? LastStartedAt { get; set; }

    [JsonPropertyName("lastStoppedAt")]
    public string? LastStoppedAt { get; set; }
}

public sealed class BotPreferences
{
    [JsonPropertyName("catchAllFish")]
    public bool CatchAllFish { get; set; } = true;

    [JsonPropertyName("openCaughtFish")]
    public bool OpenCaughtFish { get; set; } = true;

    [JsonPropertyName("buyBaitWhenEmpty")]
    public bool BuyBaitWhenEmpty { get; set; } = true;

    [JsonPropertyName("changeChannelWhenPlayerComes")]
    public bool ChangeChannelWhenPlayerComes { get; set; } = true;

    [JsonPropertyName("changeChannelOnDeath")]
    public bool ChangeChannelOnDeath { get; set; } = true;

    [JsonPropertyName("cancelAnimation")]
    public bool CancelAnimation { get; set; } = true;

    [JsonPropertyName("minimizeOnStart")]
    public bool MinimizeOnStart { get; set; }

    [JsonPropertyName("bait")]
    public string Bait { get; set; } = "Solucan_100";

    [JsonPropertyName("armor")]
    public string Armor { get; set; } = "Kesis_Plaka";

    [JsonPropertyName("maxChannel")]
    public int MaxChannel { get; set; } = 6;

    [JsonPropertyName("targetFolder")]
    public string TargetFolder { get; set; } = "";

    /// <summary>
    /// "Sohbet ekranı bozulursa düzelt" — orijinal M2Fish özelliği.
    /// Açıkken L -> Bilgi sekmesi -> P (pet) akışı çalıştırılır ve sohbet protokolü
    /// pet penceresi üzerinde sabit bir konuma hizalanır; filtre bölgesi bu
    /// sabit konuma göre hesaplanır.
    /// </summary>
    [JsonPropertyName("sohbetDuzelt")]
    public bool SohbetDuzelt { get; set; } = true;

    /// <summary>
    /// Filtre bölgesi, sohbet BAŞLIK şablonuna göre ofset (1920x1080 referans).
    /// Değerler kullanıcının hedef ekran görüntüsünden ölçüldü (§19):
    /// metin alanı başlığın -183..+506 (x) ve +54..+147 (y) aralığında.
    /// Eski -160/+22 bölgeyi metin alanının ÜSTÜNE kaydırıyordu → "yazıları
    /// okumuyor" belirtisinin kökü.
    /// </summary>
    [JsonPropertyName("petFilterOffsetX")]
    public int PetFilterOffsetX { get; set; } = -183;

    [JsonPropertyName("petFilterOffsetY")]
    public int PetFilterOffsetY { get; set; } = 54;

    [JsonPropertyName("petFilterWidth")]
    public int PetFilterWidth { get; set; } = 689;

    [JsonPropertyName("petFilterHeight")]
    public int PetFilterHeight { get; set; } = 93;

    /// <summary>
    /// Açıkken yeni ısırık satırının adı okunamazsa mini-oyunu beklemeden erken atlar.
    /// Seçili balık modunda bu ayardan bağımsız olarak yalnızca doğrulanan seçili
    /// balıklar tutulur; tümünü tutma izni yalnızca CatchAllFish ile verilir.
    /// </summary>
    [JsonPropertyName("strictFilterWhenUnidentified")]
    public bool StrictFilterWhenUnidentified { get; set; }

    /// <summary>
    /// Sohbet protokolü penceresinin, oyun penceresinin sol-üst köşesine göre
    /// standart konumu (yüzde). Pencere nerede/cam boyutta olursa olsun filtre
    /// bölgesi aynı yere düşsün diye kullanılır.
    /// </summary>
    [JsonPropertyName("chatPinRelXPercent")]
    public double ChatPinRelXPercent { get; set; } = 2.0;

    [JsonPropertyName("chatPinRelYPercent")]
    public double ChatPinRelYPercent { get; set; } = 22.0;

    /// <summary>
    /// Pet penceresinin siyah gövde merkezinin, "Pet" yazısına göre ofseti.
    /// Sohbet penceresi bu noktaya sürüklenir.
    /// </summary>
    [JsonPropertyName("petBodyOffsetX")]
    public int PetBodyOffsetX { get; set; } = 110;

    [JsonPropertyName("petBodyOffsetY")]
    public int PetBodyOffsetY { get; set; } = 130;

    /// <summary>
    /// Sohbet penceresinin oyun penceresine göre hedef konumu (yüzde).
    /// Sohbet metin alanı, pencere başlığının (sohbetprotokolu.png) ~38..104 px altında
    /// yer aldığından, metin alanının Pet penceresinin siyah zeminine (%64..71) tam önden
    /// oturması için başlık dikeyde %58.0 yüksekliğe yerleştirilir (eski %66.6 değeri
    /// başlığı siyah zeminin ortasına koyduğu için metin alanını siyah zeminin altına sarkıtıyordu).
    /// </summary>
    [JsonPropertyName("chatTargetRelXPercent")]
    public double ChatTargetRelXPercent { get; set; } = 11.5;

    [JsonPropertyName("chatTargetRelYPercent")]
    public double ChatTargetRelYPercent { get; set; } = 58.0;

    [JsonPropertyName("chatPinOffsetX")]
    public int ChatPinOffsetX { get; set; } = 0;

    [JsonPropertyName("chatPinOffsetY")]
    public int ChatPinOffsetY { get; set; } = 0;

    /// <summary>
    /// Orijinal M2Fish'teki "Yem Harcama Limiti": her olta atışında 1 yem
    /// harcanır; sayaç limite ulaştığında bot güvenli şekilde durur.
    /// Orijinal varsayılanı: kapalı, limit 1000.
    /// </summary>
    [JsonPropertyName("baitSpendLimit")]
    public bool BaitSpendLimit { get; set; } = false;

    [JsonPropertyName("baitSpendLimitCount")]
    public int BaitSpendLimitCount { get; set; } = 1000;

    /// <summary>
    /// Orijinal M2Fish'teki "Ticaret_Kapat" (CepO0Cm @ 0x140ac6060):
    /// başka bir oyuncu ticaret penceresi (ticaret.png) açarsa otomatik kapatılır,
    /// böylece oltaya/envantere tıklamalar kilitlenmez.
    /// </summary>
    [JsonPropertyName("closeTrade")]
    public bool CloseTrade { get; set; } = true;

    /// <summary>
    /// Karakter öldüğünde "Burada Yeniden Başla" (burada.png) düğmesine
    /// güvenli şekilde (yalnızca oyun penceresinin sol-üst ölüm penceresi
    /// bölgesinde, tam harf doğrulamalı strict eşleştirme ile) tıklanır.
    /// </summary>
    [JsonPropertyName("reviveOnDeath")]
    public bool ReviveOnDeath { get; set; } = true;
}

public sealed class TimingSettings
{
    [JsonPropertyName("baitClickDelay")]
    public int BaitClickDelay { get; set; } = 250;

    [JsonPropertyName("armorClickDelay")]
    public int ArmorClickDelay { get; set; } = 130;

    [JsonPropertyName("randomDelayMin")]
    public int RandomDelayMin { get; set; } = 25;

    [JsonPropertyName("randomDelayMax")]
    public int RandomDelayMax { get; set; } = 95;

    [JsonPropertyName("puzzleActionDelay")]
    public int PuzzleActionDelay { get; set; } = 95;

    [JsonPropertyName("mouseSpeed")]
    public int MouseSpeed { get; set; } = 3;
}

public sealed class ShortcutSettings
{
    [JsonPropertyName("start")]
    public string Start { get; set; } = "F5";

    [JsonPropertyName("stop")]
    public string Stop { get; set; } = "F6";

    [JsonPropertyName("startPuzzle")]
    public string StartPuzzle { get; set; } = "F7";

    [JsonPropertyName("stopPuzzle")]
    public string StopPuzzle { get; set; } = "F8";

    [JsonPropertyName("exit")]
    public string Exit { get; set; } = "F10";
}

public sealed class ProxySettings
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = "127.0.0.1";

    [JsonPropertyName("port")]
    public int Port { get; set; } = 1080;

    [JsonPropertyName("username")]
    public string Username { get; set; } = "";

    [JsonPropertyName("password")]
    public string Password { get; set; } = "";

    [JsonPropertyName("bypassLan")]
    public bool BypassLan { get; set; } = true;
}

public sealed class ProxyRuntimeStatus
{
    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("healthy")]
    public bool Healthy { get; set; }

    [JsonPropertyName("endpoint")]
    public string Endpoint { get; set; } = "Devre Dışı";

    [JsonPropertyName("redirectedTcpConnections")]
    public int RedirectedTcpConnections { get; set; }

    [JsonPropertyName("lastVerifiedAt")]
    public string? LastVerifiedAt { get; set; }
}

public sealed class SystemCheckState
{
    [JsonPropertyName("displayScalePercent")]
    public int DisplayScalePercent { get; set; } = 100;

    [JsonPropertyName("displayScaleOk")]
    public bool DisplayScaleOk { get; set; } = true;

    [JsonPropertyName("automationAvailable")]
    public bool AutomationAvailable { get; set; } = true;

    [JsonPropertyName("targetPathSet")]
    public bool TargetPathSet { get; set; }
}

public sealed class ActivityMetrics
{
    [JsonPropertyName("sessionRodCasts")]
    public int SessionRodCasts { get; set; }

    [JsonPropertyName("rodCastsTotal")]
    public int RodCastsTotal { get; set; }

    [JsonPropertyName("caughtFishTotal")]
    public int CaughtFishTotal { get; set; }

    [JsonPropertyName("puzzleSolvedTotal")]
    public int PuzzleSolvedTotal { get; set; }

    [JsonPropertyName("castsPerMinute")]
    public double CastsPerMinute { get; set; }
}

public sealed class AgentEventLog
{
    [JsonPropertyName("at")]
    public string At { get; set; } = DateTime.Now.ToString("HH:mm:ss");

    [JsonPropertyName("level")]
    public string Level { get; set; } = "info";

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";
}

public sealed class StatePatchRequest
{
    [JsonPropertyName("fish")]
    public Dictionary<string, bool>? Fish { get; set; }

    [JsonPropertyName("openFishImages")]
    public List<string>? OpenFishImages { get; set; }

    [JsonPropertyName("preferences")]
    public BotPreferences? Preferences { get; set; }

    [JsonPropertyName("timeSettings")]
    public TimingSettings? TimeSettings { get; set; }

    [JsonPropertyName("shortcuts")]
    public ShortcutSettings? Shortcuts { get; set; }

    [JsonPropertyName("proxySettings")]
    public ProxySettings? ProxySettings { get; set; }

    [JsonPropertyName("language")]
    public string? Language { get; set; }
}
