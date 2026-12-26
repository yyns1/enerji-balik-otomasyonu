using System.Drawing;

namespace EnerjiVeBalikOtomasyonu.Services;

internal static class FishingDecisions
{
    public static nint ChooseGameWindow(IReadOnlyList<nint> visibleGames, nint foreground, nint previous)
        => visibleGames.Contains(foreground) ? foreground
         : visibleGames.Contains(previous) ? previous
         : visibleGames.FirstOrDefault();

    // These are different title fragments, not aliases of the same crop.
    // Observed together at (740,470) and (797,475) in the same native UI.
    public static Point CanonicalChatTitle(Point match, string template, double scale)
        => template.Equals("sohbetprotokolu.png", StringComparison.OrdinalIgnoreCase)
            ? match
            : new Point(match.X - (int)Math.Round(57 * scale), match.Y - (int)Math.Round(5 * scale));

    public static bool IsBilgiActivationCurrent(Point? verifiedTitle, Point? verifiedTab, Point title, Point tab)
        => verifiedTitle.HasValue && verifiedTab.HasValue &&
           IsAligned(title, verifiedTitle.Value) && IsAligned(tab, verifiedTab.Value);

    public static bool IsFreshBite(long elapsedMs, int previousY, string? previousFish, int currentY, string? currentFish)
    {
        if (elapsedMs < 950 || currentY < 0) return false;
        if (previousY < 0 || currentY > previousY + 3) return true;
        if (currentY < previousY - 3) return false;
        return previousFish is not null && currentFish is not null &&
            !previousFish.Equals(currentFish, StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanPlayMiniGame(bool catchAll, bool filterTrusted, bool selectedFishConfirmed)
        => catchAll || (filterTrusted && selectedFishConfirmed);

    public static double FilterLayoutScale(Rectangle frame)
        => Math.Clamp((frame.Width / 1920.0 + frame.Height / 1080.0) / 2, 0.5, 1.6);

    public static Rectangle CircleRegion(Point center, double matchedScale)
    {
        int size = Math.Clamp((int)Math.Round(200 * matchedScale), 90, 320);
        return new(center.X - size / 2, center.Y - size / 2, size, size);
    }

    public static bool IsAligned(Point actual, Point target)
        => Math.Abs(actual.X - target.X) <= 14 && Math.Abs(actual.Y - target.Y) <= 14;

}
