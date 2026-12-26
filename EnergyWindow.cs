using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using EnerjiVeBalikOtomasyonu.Services;

namespace EnerjiVeBalikOtomasyonu;

internal sealed class EnergyWindow : Form
{
    private readonly ListBox _targets = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _capture = new() { Text = "Şablon yakala", AutoSize = true };
    private readonly Button _verify = new() { Text = "Algılamayı kontrol et", AutoSize = true };
    private readonly Button _start = new() { Text = "Başlat", AutoSize = true };
    private readonly Button _stop = new() { Text = "Durdur (F6)", AutoSize = true, Enabled = false };
    private readonly Button _back = new() { Text = "Ana menüye dön", AutoSize = true };
    private readonly EnergyTarget[] _keys = EnergyCalibration.RequiredTargets;
    private readonly ScreenVisionService _vision = new();
    private readonly InputSimulatorService _input = new();
    private readonly EnergyCalibration _calibration;
    private CancellationTokenSource? _operation;
    private bool _closeAfterStop;
    private const int StopHotKey = 61;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    internal EnergyWindow()
    {
        _calibration = EnergyCalibration.Load();
        Text = "Enerji Otomasyonu";
        ClientSize = new Size(645, 460);
        MinimumSize = new Size(575, 425);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(11, 16, 27);
        ForeColor = Color.FromArgb(238, 244, 255);
        Font = new Font("Segoe UI", 10);
        _targets.BackColor = Color.FromArgb(24, 36, 55);
        _targets.ForeColor = ForeColor;
        _targets.IntegralHeight = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Text = "Enerji Otomasyonu", Font = new Font("Segoe UI", 18, FontStyle.Bold)
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "Envanter I ve II sekmelerini kendi sayfaları açıkken birer kez kaydet. Çekiç ve bıçak iki sayfada da simgelerinden bulunur."
        }, 0, 1);
        layout.Controls.Add(_targets, 0, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        buttons.Controls.AddRange(new Control[] { _capture, _verify, _start, _stop });
        layout.Controls.Add(buttons, 0, 3);
        var footer = new Panel { Dock = DockStyle.Fill };
        _back.Dock = DockStyle.Right;
        footer.Controls.Add(_status);
        footer.Controls.Add(_back);
        layout.Controls.Add(footer, 0, 4);
        Controls.Add(layout);
        foreach (var button in new[] { _capture, _verify, _start, _stop, _back })
        {
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = Color.FromArgb(24, 36, 55);
            button.ForeColor = ForeColor;
        }
        _capture.Click += async (_, _) => await CaptureAsync();
        _verify.Click += async (_, _) => await RunAsync(verify: true);
        _start.Click += async (_, _) => await RunAsync(verify: false);
        _stop.Click += (_, _) => _operation?.Cancel();
        _back.Click += (_, _) => Close();
        _targets.SelectedIndexChanged += (_, _) =>
        {
            bool example = _targets.SelectedIndex >= 0 && EnergyCalibration.IsBodyExample(_keys[_targets.SelectedIndex]);
            _capture.Text = example ? "Örnek ekle" : "Şablon yakala";
        };
        var examplesMenu = new ContextMenuStrip();
        examplesMenu.Items.Add("Son örneği sil", null, (_, _) =>
        {
            int index = _targets.SelectedIndex;
            if (_operation is not null || index < 0 || !EnergyCalibration.IsBodyExample(_keys[index])) return;
            var examples = _calibration.DealerBodies;
            if (examples.Count == 0) return;
            int lastIndex = examples.Count - 1;
            var last = examples[lastIndex];
            examples.RemoveAt(lastIndex);
            bool hadOffset = _calibration.DealerClickOffsets.Remove(lastIndex, out var offset);
            try { _calibration.Save(); }
            catch (Exception ex)
            {
                examples.Add(last);
                if (hadOffset) _calibration.DealerClickOffsets[lastIndex] = offset;
                MessageBox.Show(this, ex.Message, Text);
                return;
            }
            RefreshTargets(index);
        });
        examplesMenu.Items.Add("Fotoğraftan satıcı görünüşü ekle", null, (_, _) => ImportDealerPhoto());
        _targets.ContextMenuStrip = examplesMenu;
        Disposed += (_, _) => examplesMenu.Dispose();
        FormClosing += (_, e) =>
        {
            if (_operation is null) return;
            e.Cancel = true;
            _closeAfterStop = true;
            _operation.Cancel();
        };
        RefreshTargets(0);
        _status.Text = "Gövde örneklerini aynı oyun boyutunda kaydet.";
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0312 && message.WParam == StopHotKey)
            _operation?.Cancel();
        base.WndProc(ref message);
    }

    private void RefreshTargets(int index)
    {
        _targets.Items.Clear();
        foreach (var target in _keys)
        {
            string count = EnergyCalibration.IsBodyExample(target)
                ? $" ({_calibration.DealerBodies.Count} görünüş)"
                : "";
            _targets.Items.Add((_calibration.Has(target) ? "✓  " : "○  ") + EnergyCalibration.Label(target) + count);
        }
        _targets.SelectedIndex = index;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool idle = _operation is null;
        bool ready = _keys.All(_calibration.Has);
        _targets.Enabled = _capture.Enabled = _back.Enabled = idle;
        _verify.Enabled = idle && EnergyCalibration.VerificationTargets.All(_calibration.Has);
        _start.Enabled = idle && ready;
        _stop.Enabled = !idle;
    }

    private async Task CaptureAsync()
    {
        int index = _targets.SelectedIndex;
        if (index < 0 || _operation is not null) return;
        var target = _keys[index];
        var game = _vision.FindTargetWindow();
        if (game.Handle == 0)
        {
            MessageBox.Show(this, "Önce oyun penceresini aç.", Text);
            return;
        }
        if (!_calibration.WindowSize.IsEmpty && _calibration.WindowSize != game.Bounds.Size)
        {
            if (MessageBox.Show(this, "Pencere boyutu değişti. Enerji şablonları sıfırlansın mı?", Text,
                    MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _calibration.Templates.Clear();
            _calibration.DealerBodies.Clear();
            _calibration.DealerClickOffsets.Clear();
            _calibration.WindowSize = game.Bounds.Size;
            _calibration.Save();
            RefreshTargets(index);
        }
        WindowState = FormWindowState.Minimized;
        try
        {
            if (!_input.EnsureForeground(game.Handle))
                throw new InvalidOperationException("Oyun penceresi odaklanamadı.");
            await Task.Delay(650);
            if (IsDisposed) return;
            var current = _vision.FindTargetWindow();
            if (current.Handle != game.Handle || current.Bounds != game.Bounds || GetForegroundWindow() != game.Handle ||
                !_vision.GetFullScreenBounds().Contains(game.Bounds))
                throw new InvalidOperationException("Şablon yakalarken oyun penceresinin tamamı görünür olmalı.");
            using var snapshot = new Bitmap(game.Bounds.Width, game.Bounds.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(snapshot))
                graphics.CopyFromScreen(game.Bounds.Location, Point.Empty, game.Bounds.Size);

            WindowState = FormWindowState.Normal;
            using var picker = new EnergyRegionPicker(snapshot, target);
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            var sample = EnergyCalibration.IsInventoryPage(target)
                ? _calibration.ReadInventoryPageSample(snapshot, picker.RegionBounds, picker.ActionPoint, target)
                : EnergyCalibration.ReadSample(snapshot, picker.RegionBounds, picker.ActionPoint, target);
            if (EnergyCalibration.IsBodyExample(target))
                _calibration.AddDealerExample(sample);
            else
                _calibration.Templates[target] = sample;
            _calibration.WindowSize = snapshot.Size;
            _calibration.Save();
            RefreshTargets(index);
            _status.Text = EnergyCalibration.Label(target) + " kaydedildi.";
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                WindowState = FormWindowState.Normal;
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally { if (!IsDisposed) WindowState = FormWindowState.Normal; }
    }

    private void ImportDealerPhoto()
    {
        if (_operation is not null) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Satıcının oyun içi fotoğrafını seç",
            Filter = "Görseller|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var bitmap = new Bitmap(dialog.FileName);
            using var picker = new EnergyRegionPicker(bitmap, EnergyTarget.Dealer);
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            var sample = EnergyCalibration.ReadSample(bitmap, picker.RegionBounds, picker.ActionPoint, EnergyTarget.Dealer);
            _calibration.AddDealerExample(sample);
            _calibration.Save();
            RefreshTargets(Array.IndexOf(_keys, EnergyTarget.Dealer));
            _status.Text = "Satıcının yeni görünüşü kaydedildi.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
    }

    private async Task RunAsync(bool verify)
    {
        if (_operation is not null) return;
        Dictionary<EnergyTarget, EnergyPattern> patterns;
        try
        {
            patterns = _calibration.LoadPatterns(verify);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); return; }

        if (!verify && !RegisterHotKey(Handle, StopHotKey, 0x4000, (uint)Keys.F6))
        {
            _status.Text = "F6 başka bir uygulamada kullanımda.";
            return;
        }

        using var operation = new CancellationTokenSource();
        _operation = operation;
        UpdateButtons();
        WindowState = FormWindowState.Minimized;
        string message = "Durduruldu.";
        try
        {
            await Task.Run(async () =>
            {
                var detector = new DealerViews(_calibration.DealerBodies, _calibration.DealerClickOffsets);
                operation.Token.ThrowIfCancellationRequested();
                var worker = new EnergyAutomation(patterns, detector, _calibration.WindowSize,
                    value => BeginInvoke(() => _status.Text = value));
                if (verify) await worker.VerifyAsync(operation.Token);
                else await worker.RunAsync(operation.Token);
            });
            message = "Büyülü çekiç ve satıcının gövdesi bulundu.";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) { message = ex.Message; }
        finally
        {
            if (!verify) UnregisterHotKey(Handle, StopHotKey);
            _operation = null;
            if (_closeAfterStop) Close();
            else
            {
                WindowState = FormWindowState.Normal;
                _status.Text = message;
                _status.AutoEllipsis = false;
                UpdateButtons();
            }
        }
    }
}

internal sealed class EnergyRegionPicker : Form
{
    private readonly Label _instruction = new() { Dock = DockStyle.Top, Height = 46 };
    private readonly bool _pickAction;
    private readonly bool _pickDealerBody;
    private Point? _anchor;
    private bool _regionReady;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle RegionBounds { get; private set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Point ActionPoint { get; private set; }

    public EnergyRegionPicker(Bitmap frame, EnergyTarget target)
    {
        Text = EnergyCalibration.Label(target);
        _pickAction = EnergyCalibration.NeedsClick(target);
        _pickDealerBody = target == EnergyTarget.Dealer;
        var workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(frame.Width + 36, workingArea.Width - 60),
            Math.Min(frame.Height + 110, workingArea.Height - 80));
        StartPosition = FormStartPosition.CenterParent;
        _instruction.Text = target switch
        {
            EnergyTarget.Hammer => "Çekiç simgesini seç. Yığın adedini ve araç ipucunu dışarıda bırak.",
            EnergyTarget.Dealer => "Satıcıyı omuzdan ayağa kadar sıkıca çerçevele. İsim yazısı çerçevenin dışında kalsın.",
            EnergyTarget.ConfirmDialog => "Sökme sorusundan bıçak adı satırına kadar seç. Sonuç satırını dışarıda bırak.",
            EnergyTarget.FullDialog => "Envanter dolu cümlesini seç; ardından OK düğmesinin ortasına tıkla.",
            EnergyTarget.Inventory => "Envanter başlık yazısını ve etrafındaki sabit başlık alanını çerçevele.",
            EnergyTarget.InventoryPageOne => "I sayfası açıkken, I yazısını ve seçili düğmenin iç yüzünü çerçevele.",
            EnergyTarget.InventoryPageTwo => "II sayfası açıkken, II yazısını ve seçili düğmenin iç yüzünü çerçevele.",
            _ => "Yazıyı veya simgeyi çevreleyen küçük bir dikdörtgen çiz."
        };
        var preview = new PictureBox { Image = frame, Size = frame.Size, Cursor = Cursors.Cross };
        var canvas = new Panel { AutoScroll = true, Dock = DockStyle.Fill };
        canvas.Controls.Add(preview);
        Controls.Add(canvas);
        Controls.Add(_instruction);

        preview.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (_regionReady)
            {
                if (!new Rectangle(Point.Empty, frame.Size).Contains(e.Location)) return;
                if (_pickDealerBody && !RegionBounds.Contains(e.Location)) return;
                ActionPoint = e.Location;
                DialogResult = DialogResult.OK;
                return;
            }
            _anchor = e.Location;
        };
        preview.MouseMove += (_, e) =>
        {
            if (!_anchor.HasValue) return;
            var start = _anchor.Value;
            RegionBounds = Rectangle.Intersect(new Rectangle(Point.Empty, frame.Size),
                Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y),
                    Math.Max(start.X, e.X) + 1, Math.Max(start.Y, e.Y) + 1));
            preview.Invalidate();
        };
        preview.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || !_anchor.HasValue) return;
            _anchor = null;
            if (RegionBounds.Width < 6 || RegionBounds.Height < 5) return;
            if (_pickAction)
            {
                _regionReady = true;
                _instruction.Text = target switch
                {
                    EnergyTarget.Dealer => "Şimdi seçtiğin alanın içinde satıcının gövdesine tıkla.",
                    EnergyTarget.FullDialog => "Şimdi OK düğmesinin ortasına tıkla.",
                    _ => "Şimdi Evet düğmesinin ortasına tıkla."
                };
            }
            else
            {
                ActionPoint = new Point(RegionBounds.X + RegionBounds.Width / 2, RegionBounds.Y + RegionBounds.Height / 2);
                DialogResult = DialogResult.OK;
            }
        };
        preview.Paint += (_, e) =>
        {
            if (RegionBounds.IsEmpty) return;
            using var pen = new Pen(Color.DeepSkyBlue, 2);
            e.Graphics.DrawRectangle(pen, RegionBounds);
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
