using System.Drawing;
using System.Drawing.Imaging;

namespace EnerjiVeBalikOtomasyonu.Services;

internal sealed class DealerViews
{
    private readonly List<(EnergyPattern Full, EnergyPattern Body)> _views = new();
    private int _lastView;

    public DealerViews(IReadOnlyList<byte[]> images, IReadOnlyDictionary<int, Point>? clickOffsets = null)
    {
        for (int index = images.Count - 1; index >= 0; index--)
        {
            using var stream = new MemoryStream(images[index]);
            using var image = new Bitmap(stream);
            Point offset = Point.Empty;
            bool hasClickPoint = clickOffsets?.TryGetValue(index, out offset) == true;
            var full = new EnergyPattern(image, new Rectangle(Point.Empty, image.Size), offset);
            // The outer edges of a pose often include scenery or another
            // player. Keep a second sample around the torso of that same pose.
            var torso = Rectangle.FromLTRB(image.Width / 4, image.Height / 8,
                image.Width - image.Width / 4, image.Height * 2 / 3);
            EnergyPattern body = full;
            if (torso.Width >= 22 && torso.Height >= 25)
            {
                using var bodyImage = image.Clone(torso, PixelFormat.Format32bppArgb);
                var torsoOffset = hasClickPoint
                    ? new Point(offset.X + image.Width / 2 - torso.X - torso.Width / 2,
                        offset.Y + image.Height / 2 - torso.Y - torso.Height / 2)
                    : Point.Empty;
                try { body = new EnergyPattern(bodyImage, new Rectangle(Point.Empty, torso.Size), torsoOffset); }
                catch (ArgumentException) { /* A low-detail crop cannot be matched reliably. */ }
            }
            _views.Add((full, body));
        }
    }

    public Point? Find(Rectangle frame, CancellationToken ct)
    {
        using var bitmap = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(frame.Location, Point.Empty, frame.Size);
        return FindInBitmap(bitmap, frame.Location, ct);
    }

    internal Point? FindInBitmap(Bitmap bitmap, Point origin, CancellationToken ct)
    {
        for (int pass = 0; pass < 2; pass++)
        for (int attempt = 0; attempt < _views.Count; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            int index = (_lastView + attempt) % _views.Count;
            var view = _views[index];
            if (pass == 1 && ReferenceEquals(view.Full, view.Body)) continue;
            var pattern = pass == 0 ? view.Full : view.Body;
            if (pattern.Match(bitmap, origin, ct, requiredFraction: .94) is not Point hit) continue;
            hit.Offset(pattern.ClickOffset);
            if (!new Rectangle(origin, bitmap.Size).Contains(hit)) continue;
            _lastView = index;
            return hit;
        }
        return null;
    }
}
