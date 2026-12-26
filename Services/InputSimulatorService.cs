using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EnerjiVeBalikOtomasyonu.Services;

/// <summary>
/// Input simulation service modeled after _qugFR mouse/keyboard routines:
/// - _qugFR.CFZTSts (0x140ac9ca0): AU3_MouseMove
/// - _qugFR.Xg4NXlNQ (0x140ac7ac0): AU3_MouseClick("left", x, y, clicks, speed)
/// - _qugFR.B22zq2QaS (0x140ac7d60): AU3_MouseClick("right", x, y, clicks, speed)
/// - _qugFR.AvaeUDylaGzD (0x140ac8760): AU3_MouseClickDrag
/// - _qugFR.HHUEzs4u7 (0x140ac74e0): AU3_Send
/// - _qugFR.QFPSBkl2H (0x140aca640): data\func\func3.exe mini-game tracker
/// Includes native Win32 user32.dll fallback when AutoItX3_x64.dll is not used.
/// </summary>
public sealed class InputSimulatorService
{
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_SCANCODE = 0x0008;
    private const byte VK_LCONTROL = 0x11;
    private const byte VK_G = 0x47;
    private const byte DIK_LCONTROL = 0x1D;
    private const byte DIK_G = 0x22;
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, nint dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nint dwExtraInfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput
    {
        public uint Type;
        public InputData Data;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, HardwareInput[] inputs, int size);

    internal static int HardwareInputSize => Marshal.SizeOf<HardwareInput>();

    private static void SendScanCode(ushort scanCode, bool keyUp)
    {
        var input = new HardwareInput
        {
            Type = 1,
            Data = new InputData
            {
                Keyboard = new KeyboardInput
                {
                    ScanCode = scanCode,
                    Flags = KEYEVENTF_SCANCODE | (keyUp ? KEYEVENTF_KEYUP : 0)
                }
            }
        };
        if (SendInput(1, new[] { input }, HardwareInputSize) != 1)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),
                "Ctrl+G klavye girdisi Windows tarafından kabul edilmedi.");
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadLibrary(string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern nint GetProcAddress(nint hModule, string procName);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int Au3MouseMoveDelegate(int x, int y, int speed);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int Au3MouseClickDelegate(string button, int x, int y, int clicks, int speed);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int Au3MouseClickDragDelegate(string button, int x1, int y1, int x2, int y2, int speed);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate void Au3SendDelegate(string sendText, int mode);

    private readonly string _baseDir;
    private readonly Au3MouseMoveDelegate? _au3MouseMove;
    private readonly Au3MouseClickDelegate? _au3MouseClick;
    private readonly Au3MouseClickDragDelegate? _au3MouseDrag;
    private readonly Au3SendDelegate? _au3Send;

    public InputSimulatorService()
    {
        _baseDir = AppContext.BaseDirectory;
        try
        {
            foreach (var root in GetSearchRoots())
            {
                var dllPath = Path.Combine(root, "data", "dll", "AutoItX3_x64.dll");
                if (!File.Exists(dllPath))
                    continue;

                var hMod = LoadLibrary(dllPath);
                if (hMod == nint.Zero)
                    continue;

                var pMove = GetProcAddress(hMod, "AU3_MouseMove");
                var pClick = GetProcAddress(hMod, "AU3_MouseClick");
                var pDrag = GetProcAddress(hMod, "AU3_MouseClickDrag");
                var pSend = GetProcAddress(hMod, "AU3_Send");

                if (pMove != nint.Zero)
                    _au3MouseMove = Marshal.GetDelegateForFunctionPointer<Au3MouseMoveDelegate>(pMove);
                if (pClick != nint.Zero)
                    _au3MouseClick = Marshal.GetDelegateForFunctionPointer<Au3MouseClickDelegate>(pClick);
                if (pDrag != nint.Zero)
                    _au3MouseDrag = Marshal.GetDelegateForFunctionPointer<Au3MouseClickDragDelegate>(pDrag);
                if (pSend != nint.Zero)
                    _au3Send = Marshal.GetDelegateForFunctionPointer<Au3SendDelegate>(pSend);

                break;
            }
        }
        catch
        {
            // Fallback to Win32 user32.dll
        }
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

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    private const uint WM_KEYDOWN = 0x0100;
    private const uint WM_KEYUP = 0x0101;
    private const uint WM_SYSKEYDOWN = 0x0104;
    private const uint WM_SYSKEYUP = 0x0105;

    /// <summary>
    /// Tuşu doğrudan hedef pencereye gönderir (odak gerektirmez). Bazı istemciler
    /// öne alınmayı reddettiği için P/L/Ctrl+G gibi tuşların yedeği olarak kullanılır.
    /// </summary>
    public bool PostKeyToWindow(nint hWnd, byte virtualKey, byte scanCode, bool altDown = false)
    {
        if (hWnd == nint.Zero)
            return false;

        try
        {
            uint down = altDown ? WM_SYSKEYDOWN : WM_KEYDOWN;
            uint up = altDown ? WM_SYSKEYUP : WM_KEYUP;

            nint lParamDown = 0x00000001 | ((nint)scanCode << 16);
            nint lParamUp = unchecked((nint)0xC0000001) | ((nint)scanCode << 16);

            PostMessage(hWnd, down, (nint)virtualKey, lParamDown);
            Thread.Sleep(45);
            PostMessage(hWnd, up, (nint)virtualKey, lParamUp);
            Thread.Sleep(45);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Ctrl+G (binek in/bin) kombinasyonunu doğrudan pencereye gönderir.
    /// Odak alınamadığında yedek yol (mikro-random insansı gecikmelerle).
    /// </summary>
    public void PostCtrlGToWindow(nint hWnd, int count = 2)
    {
        if (hWnd == nint.Zero)
            return;

        try
        {
            nint ctrlDown = 0x00000001 | ((nint)0x1D << 16);
            nint ctrlUp = unchecked((nint)0xC0000001) | ((nint)0x1D << 16);
            PostMessage(hWnd, WM_KEYDOWN, (nint)0x11, ctrlDown);
            Thread.Sleep(Random.Shared.Next(30, 52));

            for (int i = 0; i < Math.Clamp(count, 1, 4); i++)
            {
                if (i > 0)
                {
                    // Binek binme -> inme arası mikro-random süre (~0.11 - 0.16 sn)
                    Thread.Sleep(Random.Shared.Next(110, 165));
                }

                nint gDown = 0x00000001 | ((nint)0x22 << 16);
                nint gUp = unchecked((nint)0xC0000001) | ((nint)0x22 << 16);
                PostMessage(hWnd, WM_KEYDOWN, (nint)0x47, gDown);
                Thread.Sleep(Random.Shared.Next(38, 68));
                PostMessage(hWnd, WM_KEYUP, (nint)0x47, gUp);
            }

            Thread.Sleep(Random.Shared.Next(25, 48));
            PostMessage(hWnd, WM_KEYUP, (nint)0x11, ctrlUp);
            Thread.Sleep(Random.Shared.Next(22, 42));
        }
        catch
        {
            // ignore
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly nint HWND_TOPMOST = new(-1);
    private static readonly nint HWND_NOTOPMOST = new(-2);

    /// <summary>
    /// Pencereye odağı verir ve <b>doğrular</b>. Windows "foreground lock"
    /// yüzünden SetForegroundWindow tek başına genellikle başarısız olur;
    /// bu yüzden AttachThreadInput ile kilit aşılır ve sonuç kontrol edilir.
    /// </summary>
    public bool EnsureForeground(nint hWnd, int attempts = 3)
    {
        if (hWnd == nint.Zero)
            return false;

        for (int pass = 0; pass < Math.Max(1, attempts); pass++)
        {
            try
            {
                if (GetForegroundWindow() == hWnd)
                    return true;

                ShowWindow(hWnd, SW_RESTORE);

                uint targetThread = GetWindowThreadProcessId(hWnd, out _);
                uint thisThread = GetCurrentThreadId();

                bool attached = false;
                if (targetThread != 0 && targetThread != thisThread)
                    attached = AttachThreadInput(thisThread, targetThread, true);

                try
                {
                    BringWindowToTop(hWnd);
                    SetForegroundWindow(hWnd);

                    // Geçici topmost hilesi: bazı istemciler aksi halde öne gelmiyor.
                    SetWindowPos(hWnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetWindowPos(hWnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetForegroundWindow(hWnd);
                }
                finally
                {
                    if (attached)
                        AttachThreadInput(thisThread, targetThread, false);
                }

                if (GetForegroundWindow() == hWnd)
                    return true;

                Thread.Sleep(60);
            }
            catch
            {
                // sıradaki denemeye geç
            }
        }

        return GetForegroundWindow() == hWnd;
    }

    public void FocusWindow(nint hWnd)
    {
        if (hWnd == nint.Zero)
            return;

        if (EnsureForeground(hWnd))
            return;

        // Yedek: native show.exe yardımcısı (orijinal _qugFR.ACWF6NGUU).
        try
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == 0)
                return;

            foreach (var root in GetSearchRoots())
            {
                string showExe = Path.Combine(root, "data", "func", "show.exe");
                if (!File.Exists(showExe))
                    continue;

                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = showExe,
                    Arguments = pid.ToString(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(showExe) ?? _baseDir
                });
                proc?.WaitForExit(300);
                break;
            }

            Thread.Sleep(80);
            EnsureForeground(hWnd, attempts: 2);
        }
        catch
        {
            // ignore
        }
    }

    public void MoveMouse(int x, int y, int speed = 3)
    {
        SetCursorPos(x, y);
        try
        {
            if (_au3MouseMove is not null)
            {
                _au3MouseMove(x, y, Math.Clamp(speed, 1, 20));
            }
        }
        catch { }
    }

    /// <summary>
    /// Exact implementation of _qugFR.v1jJry (0x140ab6ec0):
    /// Moves mouse to (x,y), waits hoverDelayMs so the game registers slot hover, then left-clicks.
    /// </summary>
    public void HoverAndLeftClick(int x, int y, int clicks = 1, int speed = 2, int hoverDelayMs = 150)
    {
        MoveMouse(x, y, speed);
        int jitteredHover = Math.Clamp(hoverDelayMs + Random.Shared.Next(-12, 22), 35, 600);
        Thread.Sleep(jitteredHover);
        LeftClick(x, y, clicks, speed);
        Thread.Sleep(Math.Clamp((hoverDelayMs / 3) + Random.Shared.Next(5, 25), 25, 180));
    }

    /// <summary>
    /// Exact implementation of _qugFR.irONK2zBK7Bc (0x140ab6de0):
    /// Moves mouse to (x,y), waits hoverDelayMs so Metin2 inventory highlights the bait/item slot,
    /// then right-clicks and waits again.
    /// </summary>
    public void HoverAndRightClick(int x, int y, int clicks = 1, int speed = 3, int hoverDelayMs = 220)
    {
        MoveMouse(x, y, speed);
        int jitteredHover = Math.Clamp(hoverDelayMs + Random.Shared.Next(-15, 28), 55, 600);
        Thread.Sleep(jitteredHover);
        RightClick(x, y, clicks, speed);
        Thread.Sleep(Math.Clamp((hoverDelayMs / 3) + Random.Shared.Next(8, 30), 35, 220));
    }

    public void LeftClick(int x, int y, int clicks = 1, int speed = 2)
    {
        SetCursorPos(x, y);
        try
        {
            if (_au3MouseClick is not null)
            {
                int res = _au3MouseClick("left", x, y, Math.Max(1, clicks), Math.Clamp(speed, 1, 20));
                if (res != 0)
                    return;
            }
        }
        catch { }

        Thread.Sleep(Random.Shared.Next(18, 32));
        for (int i = 0; i < Math.Max(1, clicks); i++)
        {
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, nint.Zero);
            Thread.Sleep(Random.Shared.Next(30, 52));
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, nint.Zero);
            if (i + 1 < clicks)
                Thread.Sleep(Random.Shared.Next(38, 62));
        }
    }

    public void RightClick(int x, int y, int clicks = 1, int speed = 3)
    {
        SetCursorPos(x, y);
        try
        {
            if (_au3MouseClick is not null)
            {
                int res = _au3MouseClick("right", x, y, Math.Max(1, clicks), Math.Clamp(speed, 1, 20));
                if (res != 0)
                    return;
            }
        }
        catch { }

        Thread.Sleep(Random.Shared.Next(22, 38));
        for (int i = 0; i < Math.Max(1, clicks); i++)
        {
            mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, nint.Zero);
            Thread.Sleep(Random.Shared.Next(36, 62));
            mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, nint.Zero);
            if (i + 1 < clicks)
                Thread.Sleep(Random.Shared.Next(42, 68));
        }
    }

    /// <summary>
    /// Basılı tutup sürükler. Metin2 gibi oyunlar tek atlamalı SetCursorPos'u
    /// sürükleme olarak algılamaz; bu yüzden hareket adım adım yapılır.
    /// </summary>
    public void DragMouseSmooth(int x1, int y1, int x2, int y2, int steps = 12, int stepDelayMs = 12)
    {
        SetCursorPos(x1, y1);
        Thread.Sleep(60);

        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, nint.Zero);
        Thread.Sleep(80);

        int n = Math.Clamp(steps, 4, 40);
        for (int i = 1; i <= n; i++)
        {
            int x = x1 + (int)Math.Round((x2 - x1) * (double)i / n);
            int y = y1 + (int)Math.Round((y2 - y1) * (double)i / n);
            SetCursorPos(x, y);
            Thread.Sleep(Math.Clamp(stepDelayMs, 4, 40));
        }

        Thread.Sleep(80);
        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, nint.Zero);
        Thread.Sleep(60);
    }

    public void DragMouse(int x1, int y1, int x2, int y2, int speed = 4)
    {
        // AutoIt varsa onu kullan; yoksa adım adım sürükleme.
        try
        {
            if (_au3MouseDrag is not null)
            {
                int res = _au3MouseDrag("left", x1, y1, x2, y2, Math.Clamp(speed, 1, 20));
                if (res != 0)
                    return;
            }
        }
        catch { }

        DragMouseSmooth(x1, y1, x2, y2);
    }

    /// <summary>
    /// Fareyi (x1,y1) üzerine getirir, kısa bekler, sonra adım adım (x2,y2)'ye
    /// sürükler. Oyun pencerelerini taşımak için kullanılır.
    /// </summary>
    public void HoverAndDragSmooth(int x1, int y1, int x2, int y2, int hoverDelayMs = 90)
    {
        SetCursorPos(x1, y1);
        Thread.Sleep(Math.Clamp(hoverDelayMs, 40, 400));
        DragMouseSmooth(x1, y1, x2, y2);
    }

    public void SendKey(string key, byte fallbackVk = 0)
    {
        if (fallbackVk == 0 && !string.IsNullOrEmpty(key))
        {
            fallbackVk = key.ToUpperInvariant() switch
            {
                "{SPACE}" or " " => 0x20,
                "{ESC}" => 0x1B,
                "{ENTER}" => 0x0D,
                "L" => 0x4C,
                "I" => 0x49,
                "G" => 0x47,
                _ => (byte)char.ToUpperInvariant(key[0])
            };
        }

        byte scanCode = fallbackVk switch
        {
            0x4C => 0x26, // DIK_L ("l" chat log key)
            0x49 => 0x17, // DIK_I ("i" inventory key)
            0x50 => 0x19, // DIK_P ("p" pet window key, M2Fish pet filter flow)
            0x47 => 0x22, // DIK_G ("g" key)
            0x20 => 0x39, // DIK_SPACE
            0x1B => 0x01, // DIK_ESCAPE
            0x0D => 0x1C, // DIK_RETURN
            _ => 0
        };

        if (scanCode != 0)
        {
            try
            {
                SendScanCode(scanCode, false);
                Thread.Sleep(55);
            }
            finally { SendScanCode(scanCode, true); }
            return;
        }

        try
        {
            if (_au3Send is not null)
            {
                // _qugFR.HHUEzs4u7(key, 1) -> AU3_Send(key, 1)
                _au3Send(key, 1);
                return;
            }
        }
        catch { }

        if (fallbackVk != 0)
        {
            uint downFlags = scanCode != 0 ? KEYEVENTF_SCANCODE : 0u;
            uint upFlags = (scanCode != 0 ? KEYEVENTF_SCANCODE : 0u) | KEYEVENTF_KEYUP;
            keybd_event(fallbackVk, scanCode, downFlags, nint.Zero);
            Thread.Sleep(45);
            keybd_event(fallbackVk, scanCode, upFlags, nint.Zero);
        }
    }

    /// <summary>Two independent scan-code Ctrl+G chords, with cancellation-safe key release.</summary>
    public Task SendCtrlGMountDismountAsync(int count, CancellationToken ct)
        => MountKeySequence.SendAsync(SendScanCode, count, ct);

    /// <summary>
    /// Moves the mouse to (x1,y1), waits so the target registers the hover, then
    /// drags to (x2,y2). Used to reposition the chat protocol window onto the pet
    /// window ("Sohbet ekranı bozulursa düzelt" in the original M2Fish).
    /// </summary>
    public void HoverAndDrag(int x1, int y1, int x2, int y2, int speed = 4, int hoverDelayMs = 120)
    {
        MoveMouse(x1, y1, speed);
        Thread.Sleep(Math.Clamp(hoverDelayMs, 60, 400));
        DragMouse(x1, y1, x2, y2, speed);
        Thread.Sleep(90);
    }

    /// <summary>
    /// Launches data\func\func3.exe <x1> <y1> <x2> <y2> 1 10 as used by _qugFR.QFPSBkl2H (0x140aca640)
    /// to assist mini-game 3-hit fish catching inside the 200x200 circle around miniGameOrta.png.
    /// </summary>
    public Process? TryStartMiniGameFunc3(int x1, int y1, int x2, int y2)
    {
        try
        {
            foreach (var root in GetSearchRoots())
            {
                var exePath = Path.Combine(root, "data", "func", "func3.exe");
                if (!File.Exists(exePath))
                    continue;

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = $"{x1} {y1} {x2} {y2} 1 10",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? _baseDir
                };
                return Process.Start(psi);
            }
        }
        catch
        {
            // Managed tracker in AutomationEngine handles clicking directly
        }

        return null;
    }
}
