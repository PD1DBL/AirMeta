using System.Drawing;

namespace AirMeta;

/// <summary>Bewerken van één uitgang (encoder/zender). Past zich aan de inhoud en Windows-schaling aan.</summary>
public sealed class OutputDialog : Form
{
    readonly TextBox _name = new(), _host = new(), _template = new(), _clear = new();
    readonly NumericUpDown _port = new(), _ack = new();
    readonly ComboBox _transport = new(), _term = new();
    readonly CheckBox _enabled = new(), _verified = new();
    public OutputProfile Result { get; private set; }

    static readonly Color Panel = Color.FromArgb(0x1B, 0x1E, 0x27), Field = Color.FromArgb(0x24, 0x28, 0x34), Fg = Color.FromArgb(0xE6, 0xE8, 0xEE), Dim = Color.FromArgb(0x8A, 0x90, 0xA2), Accent = Color.FromArgb(0xF5, 0xA5, 0x24);

    public OutputDialog(OutputProfile p)
    {
        Result = p.Clone();
        AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Uitgang"; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Panel; ForeColor = Fg; Font = new Font("Segoe UI", 10f);

        var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(16, 14, 16, 4) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Row(string l, Control c, int width = 0)
        {
            var lb = new Label { Text = l, AutoSize = true, ForeColor = Dim, Margin = new Padding(0, 6, 18, 6), Anchor = AnchorStyles.Left | AnchorStyles.Top };
            c.Anchor = AnchorStyles.Left; c.Margin = new Padding(0, 4, 0, 4); if (width > 0) c.Width = width;
            int r = t.RowCount++; t.Controls.Add(lb, 0, r); t.Controls.Add(c, 1, r);
        }
        foreach (var tb in new[] { _name, _host, _template, _clear }) { tb.BackColor = Field; tb.ForeColor = Fg; tb.BorderStyle = BorderStyle.FixedSingle; }
        foreach (var n in new[] { _port, _ack }) { n.BackColor = Field; n.ForeColor = Fg; }
        foreach (var c in new[] { _transport, _term }) { c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat; c.BackColor = Field; c.ForeColor = Fg; }
        _template.Multiline = true; _template.Height = 70; _template.Font = new Font("Consolas", 10f); _template.AcceptsReturn = true;
        _clear.Multiline = true; _clear.Height = 48; _clear.Font = _template.Font; _clear.AcceptsReturn = true;
        _port.Minimum = 1; _port.Maximum = 65535; _ack.Minimum = 0; _ack.Maximum = 5000; _ack.Increment = 100;
        _transport.Items.AddRange(new object[] { "TCP", "UDP" }); _term.Items.AddRange(new object[] { "CRLF", "LF", "CR", "Geen" });
        _enabled.Text = "Ingeschakeld"; _enabled.AutoSize = true;
        _verified.Text = "Protocol voor dit apparaat/firmware is BEVESTIGD"; _verified.AutoSize = true; _verified.ForeColor = Accent;

        Row("Naam", _name, 300); Row("", _enabled); Row("Host / IP", _host, 300); Row("Poort", _port, 100); Row("Transport", _transport, 100);
        Row("Commando('s)", _template, 300);
        t.Controls.Add(new Label { Text = "Placeholders: {text} {artist} {title} {duration_s}. Eén commando per regel.", ForeColor = Dim, AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(0, 0, 0, 6) }, 1, t.RowCount++);
        Row("Terminator", _term, 100); Row("ACK-timeout (ms)", _ack, 100); Row("Wis-commando", _clear, 300);
        t.Controls.Add(_verified, 1, t.RowCount++);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.Black, AutoSize = true, Padding = new Padding(16, 5, 16, 5), Margin = new Padding(8, 0, 0, 0) };
        var cancel = new Button { Text = "Annuleren", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x2D, 0x33, 0x44), ForeColor = Fg, AutoSize = true, Padding = new Padding(12, 5, 12, 5), Margin = new Padding(8, 0, 0, 0) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(16, 8, 16, 14) };
        buttons.Controls.Add(cancel); buttons.Controls.Add(ok);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1 };
        root.Controls.Add(t); root.Controls.Add(buttons);
        Controls.Add(root); AcceptButton = ok; CancelButton = cancel;

        _name.Text = p.Name; _enabled.Checked = p.Enabled; _host.Text = p.Host; _port.Value = Math.Clamp(p.Port, 1, 65535);
        _transport.SelectedIndex = (int)p.Transport; _template.Text = p.CommandTemplate.Replace("\n", "\r\n"); _term.SelectedIndex = (int)p.Terminator;
        _ack.Value = Math.Clamp(p.AckTimeoutMs, 0, 5000); _clear.Text = p.ClearCommand.Replace("\n", "\r\n"); _verified.Checked = p.ProtocolVerified;

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_host.Text)) { MessageBox.Show(this, "Naam en host zijn verplicht.", "Uitgang"); e.Cancel = true; return; }
            Result = new OutputProfile
            {
                Name = _name.Text.Trim(), Enabled = _enabled.Checked, Host = _host.Text.Trim(), Port = (int)_port.Value,
                Transport = (TransportKind)Math.Max(0, _transport.SelectedIndex), CommandTemplate = _template.Text.Replace("\r", ""),
                Terminator = (LineTerminator)Math.Max(0, _term.SelectedIndex), AckTimeoutMs = (int)_ack.Value,
                ClearCommand = _clear.Text.Replace("\r", ""), ProtocolVerified = _verified.Checked,
            };
        };
    }
}
