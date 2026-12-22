using System.Drawing;
using System.Reflection;

namespace AirMeta;

/// <summary>Credits-venster (alleen op verzoek van de gebruiker, geen melding).</summary>
public sealed class CreditsDialog : Form
{
    public CreditsDialog()
    {
        Text = "Credits"; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.FromArgb(0x1B, 0x1E, 0x27); ForeColor = Color.FromArgb(0xE6, 0xE8, 0xEE); Font = new Font("Segoe UI", 10f);

        var v = Assembly.GetExecutingAssembly().GetName().Version;
        var ver = v is null ? "" : $"{v.Major}.{v.Minor}.{v.Build}";

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Padding = new Padding(28, 22, 28, 22) };
        t.Controls.Add(new Label { Text = "AirMeta", Font = new Font("Segoe UI Black", 24f), ForeColor = Color.FromArgb(0xF5, 0xA5, 0x24), AutoSize = true });
        t.Controls.Add(new Label { Text = $"Versie {ver}", ForeColor = Color.FromArgb(0x8A, 0x90, 0xA2), AutoSize = true });
        t.Controls.Add(new Label { Text = "Metadata → RDS / zenders", AutoSize = true, Margin = new Padding(3, 10, 3, 10) });
        t.Controls.Add(new Label { Text = "Ontwikkeld door PD1DBL", Font = new Font("Segoe UI", 12f, FontStyle.Bold), AutoSize = true });
        var ok = new Button { Text = "Sluiten", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x2D, 0x33, 0x44), AutoSize = true, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(3, 16, 3, 3) };
        t.Controls.Add(ok);
        Controls.Add(t); AcceptButton = ok; CancelButton = ok;
    }
}
