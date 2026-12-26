namespace EnerjiVeBalikOtomasyonu.Services;

internal static class MountKeySequence
{
    public const ushort Control = 0x1D;
    public const ushort G = 0x22;

    public static async Task SendAsync(Action<ushort, bool> sendScanCode, int count,
        CancellationToken ct, Func<int, CancellationToken, Task>? delay = null)
    {
        delay ??= Task.Delay;
        ct.ThrowIfCancellationRequested();
        try
        {
            sendScanCode(G, true);
            sendScanCode(Control, true);
            for (int i = 0; i < Math.Clamp(count, 1, 4); i++)
            {
                ct.ThrowIfCancellationRequested();
                if (i > 0) await delay(250, ct);
                sendScanCode(Control, false);
                await delay(45, ct);
                sendScanCode(G, false);
                await delay(65, ct);
                sendScanCode(G, true);
                await delay(40, ct);
                sendScanCode(Control, true);
            }
        }
        finally
        {
            // Never leave a modifier down after cancellation or a send failure.
            try { sendScanCode(G, true); }
            finally { sendScanCode(Control, true); }
        }
    }
}
