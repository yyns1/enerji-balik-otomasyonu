using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using EnerjiVeBalikOtomasyonu.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace EnerjiVeBalikOtomasyonu;

/// <summary>
/// Clean-room Native Frameless Win32 + WebView2 Desktop Shell Window.
/// Implements the exact lifecycle callbacks (Show, Hide, Minimize, BeginDrag,
/// PickFolder, RequestShutdown) and System Tray integration.
/// </summary>
public sealed class ShellWindow : Form
{
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 0x0002;
    private const int WM_HOTKEY = 0x0312;

    private const int HOTKEY_START_BOT = 1001;
    private const int HOTKEY_STOP_BOT = 1002;
    private const int HOTKEY_START_PUZZLE = 1003;
    private const int HOTKEY_STOP_PUZZLE = 1004;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    private readonly LocalAgentServer _agent;
    private readonly WebView2 _webView;
    private readonly NotifyIcon _trayIcon;
    private bool _allowExit;

    public ShellWindow(LocalAgentServer agent)
    {
        _agent = agent;

        Text = "Enerji ve Balık Otomasyonu";
        Size = new Size(1040, 700);
        MinimumSize = new Size(920, 620);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.FromArgb(11, 16, 27);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(11, 16, 27)
        };
        Controls.Add(_webView);

        // Configure System Tray Icon & Context Menu (matching RunTray behavior)
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Arayüzü Göster", null, (_, _) => ShowMainWindow());
        trayMenu.Items.Add("Local Balık Test Simülatörünü Aç (/simulator)", null, (_, _) => OpenSimulatorBrowser());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Otomasyonu Başlat (F5)", null, (_, _) => _agent.TriggerStartBot());
        trayMenu.Items.Add("Otomasyonu Durdur (F6)", null, (_, _) => _agent.TriggerStopBot());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Tamamen Çıkış Yap", null, (_, _) => RequestShutdown());

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "Enerji ve Balık Otomasyonu (F5: Başlat | F6: Durdur)",
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();

        // Bind lifecycle callbacks to LocalAgentServer (matching SetLifecycle @ 0x140d809e0)
        _agent.SetLifecycle(new WindowLifecycleCallbacks(
            Show: ShowMainWindow,
            Hide: HideToTray,
            Minimize: MinimizeWindow,
            BeginDrag: BeginNativeDrag,
            PickFolder: PickFolderDialog,
            RequestShutdown: RequestShutdown
        ));

        Load += OnShellWindowLoadAsync;
        FormClosing += OnShellWindowClosing;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Register global hotkeys: F5 (0x74), F6 (0x75), F7 (0x76), F8 (0x77)
        RegisterHotKey(Handle, HOTKEY_START_BOT, 0, (uint)Keys.F5);
        RegisterHotKey(Handle, HOTKEY_STOP_BOT, 0, (uint)Keys.F6);
        RegisterHotKey(Handle, HOTKEY_START_PUZZLE, 0, (uint)Keys.F7);
        RegisterHotKey(Handle, HOTKEY_STOP_PUZZLE, 0, (uint)Keys.F8);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotKey(Handle, HOTKEY_START_BOT);
        UnregisterHotKey(Handle, HOTKEY_STOP_BOT);
        UnregisterHotKey(Handle, HOTKEY_START_PUZZLE);
        UnregisterHotKey(Handle, HOTKEY_STOP_PUZZLE);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            switch (id)
            {
                case HOTKEY_START_BOT:
                    _agent.TriggerStartBot();
                    break;
                case HOTKEY_STOP_BOT:
                    _agent.TriggerStopBot();
                    break;
                case HOTKEY_START_PUZZLE:
                    _agent.TriggerStartPuzzle();
                    break;
                case HOTKEY_STOP_PUZZLE:
                    _agent.TriggerStopPuzzle();
                    break;
            }
        }
        base.WndProc(ref m);
    }

    private void OpenSimulatorBrowser()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _agent.GetSimulatorUrl(),
                UseShellExecute = true
            });
        }
        catch { }
    }

    private async void OnShellWindowLoadAsync(object? sender, EventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EnerjiVeBalikOtomasyonu",
                "WebView2Data");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;
            _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;

            _webView.CoreWebView2.Navigate(_agent.GetUiUrl());
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"WebView2 başlatılamadı: {ex.Message}\nTarayıcı üzerinden {_agent.GetUiUrl()} adresine erişebilirsiniz.",
                "Enerji ve Balık Otomasyonu",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void ShowMainWindow()
    {
        if (InvokeRequired)
        {
            BeginInvoke(ShowMainWindow);
            return;
        }
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    private void HideToTray()
    {
        if (InvokeRequired)
        {
            BeginInvoke(HideToTray);
            return;
        }
        Hide();
        _trayIcon.ShowBalloonTip(
            1800,
            "Enerji ve Balık Otomasyonu",
            "Uygulama sistem tepsisine küçültüldü. Arka plan Agent çalışmaya devam ediyor.",
            ToolTipIcon.Info);
    }

    private void MinimizeWindow()
    {
        if (InvokeRequired)
        {
            BeginInvoke(MinimizeWindow);
            return;
        }
        WindowState = FormWindowState.Minimized;
    }

    private void BeginNativeDrag()
    {
        if (InvokeRequired)
        {
            BeginInvoke(BeginNativeDrag);
            return;
        }
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
    }

    private string? PickFolderDialog()
    {
        string? selectedPath = null;
        void ShowDialogOnSta()
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Hedef İstemci / Çalışma Klasörünü Seçin",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                selectedPath = dialog.SelectedPath;
            }
        }

        if (InvokeRequired)
            Invoke(ShowDialogOnSta);
        else
            ShowDialogOnSta();

        return selectedPath;
    }

    private void RequestShutdown()
    {
        if (InvokeRequired)
        {
            BeginInvoke(RequestShutdown);
            return;
        }
        _allowExit = true;
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Close();
        Application.Exit();
    }

    private void OnShellWindowClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
        }
    }
}
