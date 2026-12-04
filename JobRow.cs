namespace MinifyApp;

internal sealed class JobRow : Panel
{
    private static readonly Color Ink = Color.FromArgb(25, 27, 24);
    private static readonly Color Muted = Color.FromArgb(107, 109, 102);
    private static readonly Color Signal = Color.FromArgb(35, 64, 214);
    private static readonly Color Alert = Color.FromArgb(168, 52, 31);
    private static readonly Color Rule = Color.FromArgb(196, 197, 188);

    private readonly Label _name;
    private readonly Label _figure;
    private readonly Label _delta;
    private readonly Panel _track;
    private readonly Panel _fill;

    public string? OutputPath { get; private set; }

    public JobRow(string name)
    {
        Height = 58;
        Margin = Padding.Empty;
        BackColor = Color.FromArgb(237, 237, 231);

        _name = CreateLabel(name, Ink, ContentAlignment.MiddleLeft);
        _name.Font = new Font("Cascadia Mono", 9F);
        _name.AutoEllipsis = true;

        _figure = CreateLabel("waiting", Muted, ContentAlignment.MiddleRight);
        _figure.Font = new Font("Cascadia Mono", 8F);

        _delta = CreateLabel(string.Empty, Signal, ContentAlignment.MiddleRight);
        _delta.Font = new Font("Bahnschrift", 10F, FontStyle.Bold);

        _track = new Panel { BackColor = Color.FromArgb(222, 223, 216), Height = 4 };
        _fill = new Panel { BackColor = Rule, Dock = DockStyle.Left, Width = 0 };
        _track.Controls.Add(_fill);

        Controls.AddRange([_name, _figure, _delta, _track]);
        Resize += (_, _) => LayoutChildren();
        LayoutChildren();
    }

    public void SetResult(JobResult result)
    {
        if (!result.Ok)
        {
            _name.ForeColor = Alert;
            _figure.ForeColor = Alert;
            _figure.Text = result.Error;
            _delta.ForeColor = Alert;
            _delta.Text = "—";
            _fill.BackColor = Color.FromArgb(190, Alert);
            _fill.Width = _track.Width;
            return;
        }

        if (result.Copied)
        {
            _figure.Text = $"{FormatBytes(result.Before)} copied";
            _delta.Text = "COPY";
            _fill.BackColor = Signal;
            _fill.Width = _track.Width;
            OutputPath = result.Output;
            Cursor = Cursors.Hand;
            return;
        }

        var ratio = result.Before > 0 ? (double)result.After / result.Before : 1;
        _figure.Text = $"{FormatBytes(result.Before)} → {FormatBytes(result.After)}";
        _delta.Text = $"−{Math.Round((1 - ratio) * 100)}%";
        _fill.BackColor = Signal;
        _fill.Width = Math.Max((int)Math.Round(_track.Width * ratio), 2);
        OutputPath = result.Output;
        Cursor = Cursors.Hand;
    }

    public static string FormatBytes(long value) => value switch
    {
        < 1024 => $"{value} B",
        < 1024 * 1024 => $"{value / 1024d:0.0} KB",
        _ => $"{value / 1024d / 1024d:0.00} MB"
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Color.FromArgb(120, Rule));
        e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }

    private void LayoutChildren()
    {
        const int side = 14;
        const int deltaWidth = 54;
        const int figureWidth = 180;
        var usable = Math.Max(Width - side * 2, 10);
        var nameWidth = Math.Max(usable - deltaWidth - figureWidth - 16, 60);

        _name.SetBounds(side, 7, nameWidth, 24);
        _figure.SetBounds(side + nameWidth + 8, 7, figureWidth, 24);
        _delta.SetBounds(Width - side - deltaWidth, 7, deltaWidth, 24);
        _track.SetBounds(side, 38, usable, 4);
    }

    private static Label CreateLabel(string text, Color color, ContentAlignment alignment) => new()
    {
        Text = text,
        ForeColor = color,
        TextAlign = alignment,
        AutoSize = false
    };
}
