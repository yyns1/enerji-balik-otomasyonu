using System.Threading;
using System.Windows.Forms;
using EnerjiVeBalikOtomasyonu.Services;

namespace EnerjiVeBalikOtomasyonu;

internal static class Program
{
    /// <summary>
    /// Single-thread apartment entry point (equivalent to runtime.LockOSThread in Go).
    /// Enforces single-instance execution and boots the LocalAgentServer + ShellWindow.
    /// </summary>
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\EnerjiVeBalikOtomasyonu_SingleInstance_Mutex_2026", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Enerji ve Balık Otomasyonu zaten çalışıyor. Sistem tepsisini (System Tray) kontrol edin.",
                "Enerji ve Balık Otomasyonu",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        using (var launcher = new AutomationLauncher())
        {
            if (launcher.ShowDialog() != DialogResult.OK)
                return;
        }

        var agent = new LocalAgentServer();
        agent.StartAsync().GetAwaiter().GetResult();

        try
        {
            using var shell = new ShellWindow(agent);
            Application.Run(shell);
        }
        finally
        {
            agent.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
