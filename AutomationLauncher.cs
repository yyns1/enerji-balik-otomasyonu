using System.Drawing;
using System.Windows.Forms;

namespace EnerjiVeBalikOtomasyonu;

internal sealed class AutomationLauncher : Form
{
    private static readonly Color Background = Color.FromArgb(11, 16, 27);
    private static readonly Color Surface = Color.FromArgb(24, 36, 55);
    private static readonly Color Foreground = Color.FromArgb(238, 244, 255);
    private static readonly Color Muted = Color.FromArgb(166, 182, 206);

    private readonly Label _heading;
    private readonly Label _description;
    private readonly Button _fishing;
    private readonly Button _energy;

    public AutomationLauncher()
    {
        Text = "Enerji ve Balık Otomasyonu";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(470, 280);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Background;
        ForeColor = Foreground;

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(28, 24, 28, 24),
            ColumnCount = 1,
            RowCount = 5
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _heading = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };
        _description = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Muted,
            Font = new Font("Segoe UI", 10),
            Margin = new Padding(0, 6, 0, 0)
        };
        _fishing = CreateButton("Balık Otomasyonu");
        _energy = CreateButton("Enerji Otomasyonu");
        _fishing.Click += (_, _) => DialogResult = DialogResult.OK;
        _energy.Click += (_, _) =>
        {
            try
            {
                using var energy = new EnergyWindow();
                energy.ShowDialog(this);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Enerji Otomasyonu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        content.Controls.Add(_heading, 0, 0);
        content.Controls.Add(_description, 0, 1);
        var firstAction = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        firstAction.Controls.Add(_fishing);
        firstAction.Padding = new Padding(0, 0, 0, 8);
        content.Controls.Add(firstAction, 0, 2);
        content.Controls.Add(_energy, 0, 3);
        Controls.Add(content);
        ShowMenu();
    }

    private static Button CreateButton(string text)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8),
            BackColor = Surface,
            ForeColor = Foreground,
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(60, 81, 114);
        return button;
    }

    private void ShowMenu()
    {
        _heading.Text = "Enerji ve Balık Otomasyonu";
        _description.Text = "Açmak istediğin otomasyonu seç.";
        _fishing.Visible = true;
        _energy.Visible = true;
        ActiveControl = _fishing;
    }

}
