using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;

namespace EnerjiVeBalikOtomasyonu.Services;

internal sealed class EnergyCalibration
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EnerjiVeBalikOtomasyonu", "energy-calibration.json");

    public Size WindowSize { get; set; }
    public Dictionary<EnergyTarget, Sample> Templates { get; set; } = new();
    public List<byte[]> DealerBodies { get; set; } = new();
    public Dictionary<int, Point> DealerClickOffsets { get; set; } = new();

    public sealed record Sample(Rectangle Bounds, Point ClickOffset, byte[] Image);

    public static EnergyCalibration Load()
        => File.Exists(FilePath)
            ? JsonSerializer.Deserialize<EnergyCalibration>(File.ReadAllText(FilePath)) ?? new()
            : new();

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var pending = FilePath + ".tmp";
        File.WriteAllText(pending, JsonSerializer.Serialize(this));
        File.Move(pending, FilePath, overwrite: true);
    }

    public static readonly EnergyTarget[] RequiredTargets = [
        EnergyTarget.Dealer, EnergyTarget.Hammer, EnergyTarget.InventoryKnife, EnergyTarget.OpenShop,
        EnergyTarget.ShopTitle, EnergyTarget.ShopKnife, EnergyTarget.ShopClose, EnergyTarget.FullDialog, EnergyTarget.ConfirmDialog,
        EnergyTarget.Inventory, EnergyTarget.InventoryPageOne, EnergyTarget.InventoryPageTwo
    ];

    public static readonly EnergyTarget[] VerificationTargets = [
        EnergyTarget.Dealer, EnergyTarget.Hammer
    ];

    public bool Has(EnergyTarget target)
        => IsBodyExample(target) ? DealerBodies.Count > 0 : Templates.ContainsKey(target);

    public static bool IsBodyExample(EnergyTarget target) => target == EnergyTarget.Dealer;

    public static bool IsInventoryPage(EnergyTarget target)
        => target is EnergyTarget.InventoryPageOne or EnergyTarget.InventoryPageTwo;

    public Sample ReadInventoryPageSample(Bitmap snapshot, Rectangle region, Point action, EnergyTarget target)
    {
        if (!Templates.TryGetValue(EnergyTarget.Inventory, out var heading))
            throw new InvalidOperationException("Önce envanter başlığını kaydet.");
        using var stream = new MemoryStream(heading.Image);
        using var image = new Bitmap(stream);
        var title = new EnergyPattern(image, heading.Bounds, heading.ClickOffset);
        var center = title.Match(snapshot, Point.Empty)
            ?? throw new InvalidOperationException("Envanter başlığı görünmüyor. Başlık şablonunu kontrol et.");
        if (region.Width < 15 || region.Height < 10)
            throw new InvalidOperationException("Sekme yazısıyla birlikte düğmenin iç yüzünü çerçevele.");

        var sample = ReadSample(snapshot, region, action, target);
        var bounds = sample.Bounds;
        bounds.Offset(heading.Bounds.X + heading.Bounds.Width / 2 - center.X,
            heading.Bounds.Y + heading.Bounds.Height / 2 - center.Y);
        return sample with { Bounds = bounds };
    }

    public void AddDealerExample(Sample sample)
    {
        int existing = DealerBodies.FindIndex(image => image.SequenceEqual(sample.Image));
        if (existing >= 0)
        {
            DealerClickOffsets[existing] = sample.ClickOffset;
            return;
        }
        if (DealerBodies.Count >= 40)
            throw new InvalidOperationException("En fazla 40 satıcı görünüşü eklenebilir.");
        DealerClickOffsets[DealerBodies.Count] = sample.ClickOffset;
        DealerBodies.Add(sample.Image);
    }

    public Dictionary<EnergyTarget, EnergyPattern> LoadPatterns(bool verifyOnly)
    {
        var targets = verifyOnly ? VerificationTargets : RequiredTargets;
        var missing = targets.Where(t => !Has(t)).Select(Label).ToArray();
        if (missing.Length != 0)
            throw new InvalidOperationException("Eksik şablonlar: " + string.Join(", ", missing));
        if (!verifyOnly)
        {
            var first = Templates[EnergyTarget.InventoryPageOne].Bounds;
            var second = Templates[EnergyTarget.InventoryPageTwo].Bounds;
            if (first.X >= second.X || first.IntersectsWith(second))
                throw new InvalidOperationException("I ve II sekmelerini kendi düğmelerinden ayrı ayrı kaydet.");
        }
        var result = new Dictionary<EnergyTarget, EnergyPattern>();
        foreach (var key in targets.Where(t => !IsBodyExample(t)))
        {
            var sample = Templates[key];
            using var stream = new MemoryStream(sample.Image);
            using var image = new Bitmap(stream);
            result.Add(key, new EnergyPattern(image, sample.Bounds, sample.ClickOffset,
                verifyItemLine: key == EnergyTarget.ConfirmDialog,
                normalizeBrightness: key == EnergyTarget.InventoryKnife));
        }
        if (verifyOnly && Templates.TryGetValue(EnergyTarget.Inventory, out var inventory))
        {
            using var stream = new MemoryStream(inventory.Image);
            using var image = new Bitmap(stream);
            result[EnergyTarget.Inventory] = new EnergyPattern(image, inventory.Bounds, inventory.ClickOffset);
        }
        return result;
    }

    public static Sample ReadSample(Bitmap snapshot, Rectangle region, Point action, EnergyTarget target)
    {
        var offset = new Point(action.X - region.X - region.Width / 2, action.Y - region.Y - region.Height / 2);
        using var image = snapshot.Clone(region, PixelFormat.Format32bppArgb);
        if (IsBodyExample(target) && (region.Width < 18 || region.Height < 28 || region.Width > 350 || region.Height > 450))
            throw new ArgumentException("Satıcının gövdesini sıkıca çerçevele.");
        _ = new EnergyPattern(image, region, offset, verifyItemLine: target == EnergyTarget.ConfirmDialog);
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return new Sample(region, offset, stream.ToArray());
    }

    public static bool NeedsClick(EnergyTarget target)
        => target is EnergyTarget.Dealer or EnergyTarget.FullDialog or EnergyTarget.ConfirmDialog;

    public static string Label(EnergyTarget target) => target switch
    {
        EnergyTarget.Hammer => "Büyülü çekiç",
        EnergyTarget.Dealer => "Silah Satıcısı görünüşleri",
        EnergyTarget.OpenShop => "Marketi aç",
        EnergyTarget.ShopTitle => "Dükkân başlığı",
        EnergyTarget.ShopKnife => "Dükkândaki bıçak",
        EnergyTarget.ShopClose => "Dükkân çarpısı",
        EnergyTarget.FullDialog => "Envanter dolu uyarısı + OK",
        EnergyTarget.InventoryKnife => "Envanterdeki bıçak",
        EnergyTarget.ConfirmDialog => "Sökme onayı + Evet",
        EnergyTarget.Inventory => "Envanter başlığı",
        EnergyTarget.InventoryPageOne => "Envanter I (seçili sekme)",
        EnergyTarget.InventoryPageTwo => "Envanter II (seçili sekme)",
        _ => target.ToString()
    };
}
