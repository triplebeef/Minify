using System.Diagnostics;

namespace MinifyApp;

internal sealed class MainForm : Form
{
    private static readonly Color Paper = Color.FromArgb(237, 237, 231);
    private static readonly Color Ink = Color.FromArgb(25, 27, 24);
    private static readonly Color Rule = Color.FromArgb(196, 197, 188);
    private static readonly Color Muted = Color.FromArgb(107, 109, 102);
    private static readonly Color Signal = Color.FromArgb(35, 64, 214);

    private readonly Label _count = new();
    private readonly Label _empty = new();
    private readonly FlowLayoutPanel _rows = new();
    private readonly Label _destinationValue = new();
    private readonly Label _total = new();
    private readonly Button _choose = new();
    private readonly Button _clear = new();
    private readonly CheckBox _supportLegacyIe = new();
    private readonly CheckBox _mangleNames = new();
    private readonly CheckBox _mangleFunctionNames = new();
    private readonly CheckBox _keepComments = new();
    private readonly CheckBox _copyOtherFiles = new();
    private readonly Dictionary<int, JobRow> _jobRows = [];

    private AppSettings _settings;
    private string? _destination;
    private bool _busy;

    public MainForm()
    {
        _settings = AppSettings.Load();

        Text = "Minify";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? Icon;
        ClientSize = new Size(760, 720);
        MinimumSize = new Size(540, 560);
        BackColor = Paper;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 9F);
        AllowDrop = true;

        BuildLayout();
        ApplySettings();
        WireEvents();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 12, 20, 14),
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Paper
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 130));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        Controls.Add(root);

        root.Controls.Add(BuildHeader(), 0, 0);
        root.Controls.Add(BuildStage(), 0, 1);
        root.Controls.Add(BuildOptions(), 0, 2);
        root.Controls.Add(BuildFooter(), 0, 3);
    }

    private Control BuildHeader()
    {
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var title = new Label
        {
            AutoSize = true,
            Text = "M I N I F Y",
            Font = new Font("Bahnschrift", 14F, FontStyle.Bold),
            Anchor = AnchorStyles.Left
        };
        var ticks = new Label
        {
            Dock = DockStyle.Fill,
            Text = "· · · · · · · · · · · · · · · · · · · · · · · · · ·",
            ForeColor = Rule,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(14, 0, 14, 0)
        };
        _count.AutoSize = true;
        _count.ForeColor = Muted;
        _count.Font = new Font("Cascadia Mono", 8F);
        _count.Anchor = AnchorStyles.Right;

        header.Controls.Add(title, 0, 0);
        header.Controls.Add(ticks, 1, 0);
        header.Controls.Add(_count, 2, 0);
        return header;
    }

    private Control BuildStage()
    {
        var stage = new Panel
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = Padding.Empty,
            AllowDrop = true
        };

        _empty.Dock = DockStyle.Fill;
        _empty.Text = "DROP FILES OR FOLDERS HERE\r\n\r\nHTML, CSS and JavaScript are minified.\r\nFolders are searched all the way down.";
        _empty.TextAlign = ContentAlignment.MiddleCenter;
        _empty.ForeColor = Muted;
        _empty.Font = new Font("Bahnschrift", 12F);

        _rows.Dock = DockStyle.Fill;
        _rows.FlowDirection = FlowDirection.TopDown;
        _rows.WrapContents = false;
        _rows.AutoScroll = true;
        _rows.Margin = Padding.Empty;
        _rows.Padding = Padding.Empty;
        _rows.Visible = false;
        _rows.Resize += (_, _) => ResizeRows();

        stage.Controls.Add(_rows);
        stage.Controls.Add(_empty);
        WireDropTarget(stage);
        return stage;
    }

    private Control BuildOptions()
    {
        var group = new GroupBox
        {
            Dock = DockStyle.Fill,
            Text = "  OPTIONS  ",
            ForeColor = Muted,
            Font = new Font("Bahnschrift", 8F, FontStyle.Bold),
            Margin = new Padding(0, 12, 0, 0),
            Padding = new Padding(12, 8, 12, 8)
        };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        ConfigureOption(_supportLegacyIe, "Support legacy IE quirks");
        ConfigureOption(_mangleNames, "Mangle local names");
        ConfigureOption(_mangleFunctionNames, "Mangle function names");
        ConfigureOption(_keepComments, "Keep important comments");
        var copyOtherFilesOption = BuildCopyOtherFilesOption();

        grid.Controls.Add(_supportLegacyIe, 0, 0);
        grid.Controls.Add(_mangleNames, 1, 0);
        grid.Controls.Add(_mangleFunctionNames, 0, 1);
        grid.Controls.Add(_keepComments, 1, 1);
        grid.Controls.Add(copyOtherFilesOption, 0, 2);
        grid.SetColumnSpan(copyOtherFilesOption, 2);
        group.Controls.Add(grid);
        return group;
    }

    private Control BuildCopyOtherFilesOption()
    {
        var option = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            Margin = Padding.Empty,
            Anchor = AnchorStyles.Left
        };
        option.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 22));
        option.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _copyOtherFiles.AutoSize = true;
        _copyOtherFiles.Anchor = AnchorStyles.Left;
        _copyOtherFiles.Margin = Padding.Empty;

        var title = new Label
        {
            AutoSize = true,
            Text = "Copy other file types to output",
            ForeColor = Ink,
            Font = new Font("Segoe UI", 9F),
            Margin = Padding.Empty
        };
        var subtitle = new Label
        {
            AutoSize = true,
            Text = "without minification",
            ForeColor = Muted,
            Font = new Font("Segoe UI", 7F),
            Margin = Padding.Empty
        };

        title.Click += (_, _) => _copyOtherFiles.Checked = !_copyOtherFiles.Checked;
        subtitle.Click += (_, _) => _copyOtherFiles.Checked = !_copyOtherFiles.Checked;

        option.Controls.Add(_copyOtherFiles, 0, 0);
        option.SetRowSpan(_copyOtherFiles, 2);
        option.Controls.Add(title, 1, 0);
        option.Controls.Add(subtitle, 1, 1);
        return option;
    }

    private Control BuildFooter()
    {
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, Margin = new Padding(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var outputLabel = new Label
        {
            AutoSize = true,
            Text = "OUTPUT",
            ForeColor = Muted,
            Font = new Font("Bahnschrift", 8F, FontStyle.Bold),
            Anchor = AnchorStyles.Left
        };
        _destinationValue.Text = "Beside each source";
        _destinationValue.AutoEllipsis = true;
        _destinationValue.Dock = DockStyle.Fill;
        _destinationValue.TextAlign = ContentAlignment.MiddleLeft;
        _destinationValue.Font = new Font("Cascadia Mono", 8F);
        _destinationValue.Margin = new Padding(10, 0, 10, 0);

        ConfigureButton(_choose, "Choose folder");
        ConfigureButton(_clear, "Clear");
        _clear.Visible = false;

        _total.AutoSize = true;
        _total.Font = new Font("Bahnschrift", 13F, FontStyle.Bold);
        _total.ForeColor = Signal;
        _total.Anchor = AnchorStyles.Right;
        _total.Margin = new Padding(14, 0, 0, 0);

        footer.Controls.Add(outputLabel, 0, 0);
        footer.Controls.Add(_destinationValue, 1, 0);
        footer.Controls.Add(_choose, 2, 0);
        footer.Controls.Add(_clear, 3, 0);
        footer.Controls.Add(_total, 4, 0);
        return footer;
    }

    private void WireEvents()
    {
        WireDropTarget(this);
        _choose.Click += ChooseDestination;
        _clear.Click += (_, _) => ResetRows();

        foreach (var option in new[] { _supportLegacyIe, _mangleNames, _mangleFunctionNames, _keepComments, _copyOtherFiles })
        {
            option.CheckedChanged += (_, _) => SaveSettings();
        }

        _rows.DoubleClick += RevealSelectedOutput;
    }

    private void WireDropTarget(Control control)
    {
        control.DragEnter += (_, eventArgs) =>
        {
            eventArgs.Effect = !_busy && eventArgs.Data?.GetDataPresent(DataFormats.FileDrop) == true
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        };
        control.DragOver += (_, eventArgs) =>
        {
            eventArgs.Effect = _busy ? DragDropEffects.None : DragDropEffects.Copy;
        };
        control.DragDrop += async (_, eventArgs) =>
        {
            if (_busy || eventArgs.Data?.GetData(DataFormats.FileDrop) is not string[] paths)
            {
                return;
            }

            await StartAsync(paths);
        };
    }

    private async Task StartAsync(IReadOnlyList<string> paths)
    {
        if (_busy || paths.Count == 0)
        {
            return;
        }

        _busy = true;
        SetInputsEnabled(false);
        ResetRows();
        _empty.Visible = false;
        _rows.Visible = true;
        _count.Text = "reading…";

        try
        {
            var jobs = await Task.Run(() => MinifyEngine.Plan(paths, _destination, _settings.CopyOtherFiles));
            for (var index = 0; index < jobs.Count; index++)
            {
                var row = new JobRow(jobs[index].Label) { Width = RowWidth() };
                var captured = row;
                row.DoubleClick += (_, _) => Reveal(captured.OutputPath);
                foreach (Control child in row.Controls)
                {
                    child.DoubleClick += (_, _) => Reveal(captured.OutputPath);
                }

                _jobRows[index] = row;
                _rows.Controls.Add(row);
            }

            _count.Text = $"0 / {jobs.Count}";
            long before = 0;
            long after = 0;
            var minified = 0;
            var copied = 0;
            var failed = 0;

            for (var index = 0; index < jobs.Count; index++)
            {
                var result = await Task.Run(() => MinifyEngine.RunAsync(jobs[index], _settings));
                _jobRows[index].SetResult(result);

                if (result.Ok)
                {
                    if (result.Copied)
                    {
                        copied++;
                    }
                    else
                    {
                        minified++;
                        before += result.Before;
                        after += result.After;
                    }
                }
                else
                {
                    failed++;
                }

                _count.Text = $"{minified + copied + failed} / {jobs.Count}";
                _rows.ScrollControlIntoView(_jobRows[index]);
            }

            if (minified > 0)
            {
                var saved = before - after;
                var percent = before > 0 ? Math.Round(saved * 100d / before) : 0;
                _total.Text = $"{percent}% · {JobRow.FormatBytes(saved)} saved";
            }

            var summary = new List<string>();
            if (minified > 0) summary.Add($"{minified} minified");
            if (copied > 0) summary.Add($"{copied} copied");
            if (failed > 0) summary.Add($"{failed} failed");
            _count.Text = string.Join(", ", summary);
            _clear.Visible = true;
        }
        catch (Exception error)
        {
            _count.Text = error.Message;
        }
        finally
        {
            _busy = false;
            SetInputsEnabled(true);
        }
    }

    private void ChooseDestination(object? sender, EventArgs eventArgs)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose a folder for minified files",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _destination = dialog.SelectedPath;
            _destinationValue.Text = dialog.SelectedPath;
        }
    }

    private void SaveSettings()
    {
        _settings = new AppSettings(
            _supportLegacyIe.Checked,
            _mangleNames.Checked,
            _mangleFunctionNames.Checked,
            _keepComments.Checked,
            _copyOtherFiles.Checked);

        try
        {
            _settings.Save();
        }
        catch
        {
            // A read-only profile should not prevent minification.
        }
    }

    private void ApplySettings()
    {
        _supportLegacyIe.Checked = _settings.SupportLegacyIe;
        _mangleNames.Checked = _settings.MangleNames;
        _mangleFunctionNames.Checked = _settings.MangleFunctionNames;
        _keepComments.Checked = _settings.KeepComments;
        _copyOtherFiles.Checked = _settings.CopyOtherFiles;
    }

    private void SetInputsEnabled(bool enabled)
    {
        _choose.Enabled = enabled;
        _clear.Enabled = enabled;
        _supportLegacyIe.Enabled = enabled;
        _mangleNames.Enabled = enabled;
        _mangleFunctionNames.Enabled = enabled;
        _keepComments.Enabled = enabled;
        _copyOtherFiles.Enabled = enabled;
    }

    private void ResetRows()
    {
        _rows.Controls.Clear();
        _jobRows.Clear();
        _rows.Visible = false;
        _empty.Visible = true;
        _count.Text = string.Empty;
        _total.Text = string.Empty;
        _clear.Visible = false;
    }

    private void ResizeRows()
    {
        var width = RowWidth();
        foreach (var row in _jobRows.Values)
        {
            row.Width = width;
        }
    }

    private int RowWidth() => Math.Max(_rows.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2, 100);

    private void RevealSelectedOutput(object? sender, EventArgs eventArgs)
    {
        var point = _rows.PointToClient(Cursor.Position);
        var control = _rows.GetChildAtPoint(point);
        Reveal(control is JobRow row ? row.OutputPath : control?.Parent is JobRow parent ? parent.OutputPath : null);
    }

    private static void Reveal(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    private static void ConfigureOption(CheckBox option, string text)
    {
        option.Text = text;
        option.AutoSize = true;
        option.ForeColor = Ink;
        option.Font = new Font("Segoe UI", 9F);
        option.Anchor = AnchorStyles.Left;
    }

    private static void ConfigureButton(Button button, string text)
    {
        button.Text = text;
        button.AutoSize = true;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = Rule;
        button.Margin = new Padding(6, 4, 0, 4);
    }
}
