using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;
using PhotoToPdf.Engine;

namespace PhotoToPdf;

internal sealed class MainForm : Form
{
    private static readonly Color Ink = Color.FromArgb(30, 48, 43);
    private static readonly Color Muted = Color.FromArgb(77, 97, 88);
    private static readonly Color Accent = Color.FromArgb(20, 105, 87);
    private static readonly Color Line = Color.FromArgb(200, 214, 205);
    private static readonly Color Surface = Color.FromArgb(246, 248, 245);
    private readonly Font regular, small, strong, heading;
    private readonly Icon appIcon;
    private readonly Image headerImage, emptyImage;
    private readonly ListView list = new BufferedList { Name = "FileList" };
    private readonly Panel stage = new(), dropArea = new();
    private readonly ImageList rowHeight = new();
    private readonly Label count = new(), status = new(), detail = new();
    private readonly Button add, up, down, remove, create, open, cancel;
    private readonly ProgressBar progress = new();
    private CancellationTokenSource? active;
    private string? savedPath;
    private bool closeWhenDone;
    private const string DefaultDetail = "Photos fit on A4. PDF pages keep their size.";

    public MainForm(FontFamily family, string[] initialFiles)
    {
        regular = new(family, 11);
        small = new(family, 10);
        strong = new(family, 11, FontStyle.Bold);
        heading = new(family, 26, FontStyle.Bold);
        using var iconStream = Assets.Open("PhotoToPDF.ico");
        using var sourceIcon = new Icon(iconStream, 128, 128);
        appIcon = (Icon)sourceIcon.Clone();
        headerImage = appIcon.ToBitmap();
        emptyImage = appIcon.ToBitmap();

        SuspendLayout();
        Text = "Photo to PDF";
        Name = "PhotoToPdfWindow";
        Icon = appIcon;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = regular;
        BackColor = Surface;
        ForeColor = Ink;
        ClientSize = new Size(816, 570);
        MinimumSize = new Size(660, 465);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        add = MakeButton("Add files…", 108, (_, _) => PickFiles(), true);
        up = MakeButton("Move up", 89, (_, _) => MoveSelection(-1));
        down = MakeButton("Move down", 104, (_, _) => MoveSelection(1));
        remove = MakeButton("Remove", 87, (_, _) => RemoveSelection());
        create = MakeButton("Create PDF…", 132, async (_, _) => await ExportAsync(), true);
        open = MakeButton("Open PDF", 105, (_, _) => OpenSaved());
        cancel = MakeButton("Cancel", 86, (_, _) => CancelExport());
        open.Visible = cancel.Visible = false;

        var frame = Grid(1, 2);
        frame.RowStyles.Add(new(SizeType.Percent, 100));
        frame.RowStyles.Add(new(SizeType.Absolute, 85));
        var body = Grid(1, 4);
        body.Padding = new Padding(28, 18, 28, 4);
        body.RowStyles.Add(new(SizeType.Absolute, 81));
        body.RowStyles.Add(new(SizeType.Absolute, 53));
        body.RowStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.Absolute, 54));
        body.Controls.Add(BuildHeader(), 0, 0);
        body.Controls.Add(BuildTools(), 0, 1);
        BuildList();
        body.Controls.Add(stage, 0, 2);
        body.Controls.Add(BuildOrderTools(), 0, 3);
        frame.Controls.Add(body, 0, 0);
        frame.Controls.Add(BuildFooter(), 0, 1);
        Controls.Add(frame);
        InstallFileDrop(this);
        FormClosing += OnClosing;
        status.Text = "Ready";
        detail.Text = DefaultDetail;
        RefreshActions();
        Shown += (_, _) =>
        {
            if (initialFiles.Length > 0) AddPaths(initialFiles);
            else add.Focus();
        };
        ResumeLayout(true);
    }

    private static TableLayoutPanel Grid(int columns, int rows) =>
        new() { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty };

    private Button MakeButton(string text, int width, EventHandler action, bool primary = false)
    {
        var button = new Button
        {
            Text = text, Width = width, Height = 36, Font = strong, FlatStyle = FlatStyle.Flat,
            ForeColor = primary ? Color.White : Ink, BackColor = primary ? Accent : Color.White,
            UseVisualStyleBackColor = false, Cursor = Cursors.Hand,
            Margin = new Padding(0), Anchor = AnchorStyles.Left, AccessibleName = text.TrimEnd('…')
        };
        button.FlatAppearance.BorderColor = primary ? Accent : Line;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(15, 87, 72) : Color.FromArgb(233, 241, 235);
        button.Click += action;
        return button;
    }

    private Label LabelOf(string text, Font font, Color color)
        => new() { Text = text, Font = font, ForeColor = color, Dock = DockStyle.Fill, Margin = Padding.Empty,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };

    private Control BuildHeader()
    {
        var header = Grid(3, 1);
        header.ColumnStyles.Add(new(SizeType.Absolute, 59));
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.AutoSize));
        header.Controls.Add(new PictureBox { Image = headerImage, SizeMode = PictureBoxSizeMode.Zoom,
            Size = new(46, 46), Anchor = AnchorStyles.Left, Margin = Padding.Empty, TabStop = false }, 0, 0);
        var titles = Grid(1, 2);
        titles.Padding = new Padding(0, 3, 0, 9);
        titles.RowStyles.Add(new(SizeType.Percent, 63));
        titles.RowStyles.Add(new(SizeType.Percent, 37));
        titles.Controls.Add(LabelOf("Photo to PDF", heading, Ink), 0, 0);
        titles.Controls.Add(LabelOf("Combine photos and PDFs in the order you choose.", regular, Muted), 0, 1);
        header.Controls.Add(titles, 1, 0);
        var info = new LinkLabel { Text = "About", AutoSize = true, Anchor = AnchorStyles.Right, Font = small,
            LinkColor = Muted, ActiveLinkColor = Accent, LinkBehavior = LinkBehavior.HoverUnderline, Margin = Padding.Empty };
        info.LinkClicked += (_, _) => ShowAbout();
        header.Controls.Add(info, 2, 0);
        return header;
    }

    private Control BuildTools()
    {
        var toolbar = Grid(3, 1);
        toolbar.ColumnStyles.Add(new(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new(SizeType.AutoSize));
        toolbar.Controls.Add(add, 0, 0);
        count.Font = strong;
        count.ForeColor = Muted;
        count.AutoSize = true;
        count.Anchor = AnchorStyles.Right;
        count.Margin = Padding.Empty;
        toolbar.Controls.Add(count, 2, 0);
        return toolbar;
    }

    private void BuildList()
    {
        stage.Dock = DockStyle.Fill;
        stage.Margin = Padding.Empty;
        stage.BackColor = Line;
        stage.Padding = new Padding(1);
        list.Dock = DockStyle.Fill;
        list.BorderStyle = BorderStyle.None;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.HideSelection = false;
        list.MultiSelect = true;
        list.ShowItemToolTips = true;
        list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        list.AccessibleName = "Files in PDF order";
        list.ForeColor = Ink;
        list.BackColor = Color.White;
        list.Font = regular;
        list.Columns.Add("Order");
        list.Columns.Add("File name");
        list.Columns.Add("Type");
        list.Columns.Add("Size", -2, HorizontalAlignment.Right);
        rowHeight.ImageSize = new Size(1, 32);
        list.SmallImageList = rowHeight;
        list.SelectedIndexChanged += (_, _) => RefreshActions();
        list.Resize += (_, _) => FitColumns();
        list.DpiChangedAfterParent += (_, _) =>
        {
            rowHeight.ImageSize = new Size(1, list.LogicalToDeviceUnits(32));
            FitColumns();
        };
        stage.Controls.Add(list);

        dropArea.Dock = DockStyle.Fill;
        dropArea.BackColor = Color.White;
        dropArea.Cursor = Cursors.Hand;
        dropArea.Paint += (_, e) =>
        {
            int gap = dropArea.LogicalToDeviceUnits(12);
            var bounds = Rectangle.Inflate(dropArea.ClientRectangle, -gap, -gap);
            if (bounds.Width < 5 || bounds.Height < 5) return;
            using var pen = new Pen(Line) { DashStyle = DashStyle.Dash };
            e.Graphics.DrawRectangle(pen, bounds);
            int mid = dropArea.ClientSize.Height / 2;
            int size = dropArea.LogicalToDeviceUnits(44);
            int offset = dropArea.LogicalToDeviceUnits(43);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(emptyImage, (dropArea.Width - size) / 2, mid - offset - gap / 2, size, size);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            int line = dropArea.LogicalToDeviceUnits(25);
            TextRenderer.DrawText(e.Graphics, "Drop photos or PDFs here", strong,
                new Rectangle(0, mid, dropArea.Width, line), Ink, flags);
            TextRenderer.DrawText(e.Graphics, "Or click to choose files.", small,
                new Rectangle(0, mid + line, dropArea.Width, line), Muted, flags);
        };
        dropArea.Resize += (_, _) => dropArea.Invalidate();
        dropArea.Click += (_, _) => PickFiles();
        stage.Controls.Add(dropArea);
    }

    private void FitColumns()
    {
        if (list.Columns.Count < 4 || list.ClientSize.Width < 100) return;
        int orderWidth = list.LogicalToDeviceUnits(61);
        int typeWidth = list.LogicalToDeviceUnits(99);
        int sizeWidth = list.LogicalToDeviceUnits(91);
        list.Columns[0].Width = orderWidth;
        list.Columns[2].Width = typeWidth;
        list.Columns[3].Width = sizeWidth;
        list.Columns[1].Width = Math.Max(80, list.ClientSize.Width - orderWidth - typeWidth - sizeWidth - 3);
    }

    private Control BuildOrderTools()
    {
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
            WrapContents = false, Padding = new Padding(0, 9, 0, 0) };
        foreach (var button in new[] { up, down, remove })
        {
            button.Margin = new Padding(0, 0, button == down ? 17 : 7, 0);
            actions.Controls.Add(button);
        }
        return actions;
    }

    private Control BuildFooter()
    {
        var footer = Grid(4, 1);
        footer.BackColor = Color.White;
        footer.Padding = new Padding(28, 9, 28, 9);
        footer.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlLight, 0, 0, footer.Width, 0);
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) footer.ColumnStyles.Add(new(SizeType.AutoSize));
        var note = Grid(1, 2);
        note.RowStyles.Add(new(SizeType.Percent, 54));
        note.RowStyles.Add(new(SizeType.Percent, 46));
        status.Font = strong;
        status.ForeColor = Ink;
        status.TextAlign = ContentAlignment.BottomLeft;
        detail.Font = small;
        detail.ForeColor = Muted;
        detail.TextAlign = ContentAlignment.TopLeft;
        foreach (var label in new[] { status, detail })
        {
            label.Dock = DockStyle.Fill;
            label.Margin = Padding.Empty;
            label.AutoEllipsis = true;
            label.UseMnemonic = false;
        }
        note.Controls.Add(status, 0, 0);
        var detailBox = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        detailBox.Controls.Add(detail);
        progress.Height = 7;
        progress.Dock = DockStyle.Top;
        progress.Visible = false;
        progress.Margin = Padding.Empty;
        progress.AccessibleName = "PDF export progress";
        detailBox.Controls.Add(progress);
        note.Controls.Add(detailBox, 0, 1);
        footer.Controls.Add(note, 0, 0);
        foreach (var button in new[] { open, cancel, create }) button.Margin = new Padding(9, 0, 0, 0);
        footer.Controls.Add(open, 1, 0);
        footer.Controls.Add(cancel, 2, 0);
        footer.Controls.Add(create, 3, 0);
        return footer;
    }

    private void InstallFileDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (_, e) => e.Effect = active == null && e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy : DragDropEffects.None;
        control.DragDrop += (_, e) =>
        {
            if (active == null && e.Data is ITypedDataObject data && data.TryGetData(DataFormats.FileDrop, out string[]? paths))
                AddPaths(paths);
        };
        foreach (Control child in control.Controls) InstallFileDrop(child);
    }

    private void PickFiles()
    {
        if (active != null) return;
        using var picker = new OpenFileDialog { Title = "Add photos or PDFs", Filter = InputFile.FileFilter,
            Multiselect = true, CheckFileExists = true, RestoreDirectory = true };
        if (picker.ShowDialog(this) == DialogResult.OK) AddPaths(picker.FileNames);
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        int first = list.Items.Count;
        list.BeginUpdate();
        try
        {
            foreach (var path in paths)
            {
                try
                {
                    var file = InputFile.FromPath(path);
                    var row = new ListViewItem((list.Items.Count + 1).ToString(CultureInfo.CurrentCulture))
                        { Tag = file, ToolTipText = file.FullPath };
                    row.SubItems.Add(file.Name);
                    row.SubItems.Add(file.Format.Name);
                    row.SubItems.Add(FormatSize(file.Size));
                    list.Items.Add(row);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
                {
                    errors.Add($"{Path.GetFileName(path)} — {ex.Message}");
                }
            }
            if (list.Items.Count > first)
            {
                list.SelectedIndices.Clear();
                list.Items[first].Selected = true;
                list.Items[first].Focused = true;
            }
        }
        finally { list.EndUpdate(); }
        if (list.Items.Count > first)
        {
            ResetResult();
            list.Focus();
            list.EnsureVisible(first);
        }
        if (errors.Count > 0)
        {
            var message = string.Join(Environment.NewLine, errors.Take(6));
            if (errors.Count > 6) message += $"{Environment.NewLine}…and {errors.Count - 6} more.";
            MessageBox.Show(this, message, "Some files could not be added", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes:N0} B",
        < 1024 * 1024 => $"{bytes / 1024.0:N0} KB",
        _ => $"{bytes / 1048576.0:0.#} MB"
    };

    private void RemoveSelection()
    {
        if (active != null || list.SelectedItems.Count == 0) return;
        int first = list.SelectedIndices[0];
        list.BeginUpdate();
        foreach (var row in list.SelectedItems.Cast<ListViewItem>().ToArray()) list.Items.Remove(row);
        if (list.Items.Count > 0)
        {
            var next = list.Items[Math.Min(first, list.Items.Count - 1)];
            next.Selected = next.Focused = true;
        }
        Renumber();
        list.EndUpdate();
        ResetResult();
        if (list.Items.Count > 0) list.Focus(); else add.Focus();
    }

    private void MoveSelection(int delta)
    {
        if (active != null || list.SelectedItems.Count == 0) return;
        var rows = list.SelectedItems.Cast<ListViewItem>().OrderBy(row => row.Index).ToArray();
        if (rows[0].Index + delta < 0 || rows[^1].Index + delta >= list.Items.Count) return;
        if (delta > 0) Array.Reverse(rows);
        list.BeginUpdate();
        foreach (var row in rows)
        {
            int destination = row.Index + delta;
            list.Items.Remove(row);
            list.Items.Insert(destination, row);
            row.Selected = true;
        }
        Renumber();
        list.EndUpdate();
        list.Focus();
        rows[0].Focused = true;
        rows[0].EnsureVisible();
        ResetResult();
    }

    private void Renumber()
    {
        for (int i = 0; i < list.Items.Count; i++)
            list.Items[i].Text = (i + 1).ToString(CultureInfo.CurrentCulture);
    }

    private void ResetResult()
    {
        savedPath = null;
        status.Text = "Ready";
        detail.Text = DefaultDetail;
        RefreshActions();
    }

    private void RefreshActions()
    {
        bool idle = active == null;
        int total = list.Items.Count;
        var selected = list.SelectedIndices;
        list.Visible = total > 0;
        dropArea.Visible = total == 0;
        count.Text = total == 1 ? "1 file" : $"{total} files";
        add.Enabled = idle;
        remove.Enabled = idle && selected.Count > 0;
        up.Enabled = remove.Enabled && selected[0] > 0;
        down.Enabled = remove.Enabled && selected[selected.Count - 1] < total - 1;
        create.Visible = idle;
        create.Enabled = idle && total > 0;
        cancel.Visible = !idle;
        open.Visible = idle && savedPath != null;
    }

    private async Task ExportAsync()
    {
        if (active != null || list.Items.Count == 0) return;
        var files = list.Items.Cast<ListViewItem>().Select(item => (InputFile)item.Tag!).ToArray();
        using var picker = new SaveFileDialog { Title = "Save combined PDF", Filter = "PDF document|*.pdf",
            DefaultExt = "pdf", AddExtension = true, OverwritePrompt = true, RestoreDirectory = true,
            FileName = files.Length == 1 ? Path.GetFileNameWithoutExtension(files[0].Name) + " - combined.pdf" : "Combined.pdf" };
        picker.FileOk += (_, e) =>
        {
            string path = Path.GetFullPath(picker.FileName);
            string? message = !Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? "Give the output file a name ending in .pdf."
                : files.Any(file => string.Equals(file.FullPath, path, StringComparison.OrdinalIgnoreCase))
                    ? "This PDF is in your list. Choose a new name for the combined file." : null;
            if (message == null) return;
            e.Cancel = true;
            MessageBox.Show(this, message, "Choose another name", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        string output = picker.FileName;
        bool overwrite = File.Exists(output);
        using var run = new CancellationTokenSource();
        active = run;
        savedPath = null;
        detail.Visible = false;
        progress.Value = 0;
        progress.Maximum = files.Length;
        progress.Visible = true;
        cancel.Enabled = true;
        RefreshActions();
        var reporter = new Progress<MergeProgress>(update =>
        {
            if (active != run || run.IsCancellationRequested) return;
            status.Text = update.Message;
            progress.Value = Math.Clamp(update.Completed, 0, progress.Maximum);
        });
        try
        {
            int pages = await Task.Run(() => PdfMerger.Save(files, output, overwrite, reporter, run.Token));
            savedPath = output;
            status.Text = pages == 1 ? "Saved 1 page" : $"Saved {pages} pages";
            detail.Text = Path.GetFileName(output);
        }
        catch (OperationCanceledException)
        {
            status.Text = "Export canceled";
            detail.Text = DefaultDetail;
        }
        catch (Exception ex)
        {
            status.Text = "Could not create PDF";
            detail.Text = "Check the file and try again.";
            if (!closeWhenDone) MessageBox.Show(this, ex.Message, status.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            active = null;
            progress.Visible = false;
            detail.Visible = true;
            RefreshActions();
            if (closeWhenDone) Close();
        }
    }

    private void OpenSaved()
    {
        if (savedPath == null) return;
        try { Process.Start(new ProcessStartInfo(savedPath) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not open PDF", MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    private void CancelExport()
    {
        active?.Cancel();
        cancel.Enabled = false;
        status.Text = "Canceling export…";
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (active == null) return;
        e.Cancel = true;
        closeWhenDone = true;
        CancelExport();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (active == null)
        {
            switch (key)
            {
                case Keys.Control | Keys.O: PickFiles(); return true;
                case Keys.Control | Keys.S: _ = ExportAsync(); return true;
                case Keys.Alt | Keys.Up: MoveSelection(-1); return true;
                case Keys.Alt | Keys.Down: MoveSelection(1); return true;
                case Keys.Delete when list.ContainsFocus: RemoveSelection(); return true;
                case Keys.Control | Keys.A when list.ContainsFocus:
                    foreach (ListViewItem row in list.Items) row.Selected = true;
                    return true;
            }
        }
        return base.ProcessCmdKey(ref message, key);
    }

    private void ShowAbout()
    {
        using var about = new Form { Text = "About Photo to PDF", Icon = appIcon, Font = regular, BackColor = Surface,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            ClientSize = new Size(536, 359), MinimumSize = new Size(440, 320), ShowInTaskbar = false };
        var box = Grid(1, 3);
        box.Padding = new Padding(20);
        box.RowStyles.Add(new(SizeType.Absolute, 70));
        box.RowStyles.Add(new(SizeType.Percent, 100));
        box.RowStyles.Add(new(SizeType.Absolute, 42));
        box.Controls.Add(LabelOf("Photo to PDF 1.0", heading, Ink), 0, 0);
        using var projectLicense = new StreamReader(Assets.Open("ProjectLicense.txt"));
        using var thirdParty = new StreamReader(Assets.Open("Notices.txt"));
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var formats = new TabPage("File formats");
        var text = new TextBox { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill, BackColor = Color.White, Font = regular, ScrollBars = ScrollBars.Vertical,
            Text = "JPG, JPEG, JFIF, PNG, WebP, HEIC, HEIF, AVIF, TIFF, BMP, GIF, JPEG XL, JPEG 2000 and PDF.\r\n\r\nCamera RAW formats include DNG, CR2, CR3, NEF, ARW, ORF, RAF, RW2 and PEF. Support varies by camera model.\r\n\r\nEach photo becomes one A4 page. Multipage TIFFs and PDFs include every page. Animated pictures use their first still frame.\r\n\r\nFiles are processed on this PC." };
        formats.Padding = new Padding(12);
        formats.Controls.Add(text);
        var notices = new TabPage("Licenses");
        notices.Controls.Add(new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = small,
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = (projectLicense.ReadToEnd().TrimEnd() + "\n\n" + thirdParty.ReadToEnd()).ReplaceLineEndings() });
        tabs.TabPages.Add(formats);
        tabs.TabPages.Add(notices);
        box.Controls.Add(tabs, 0, 1);
        var close = MakeButton("Close", 84, (_, _) => about.Close());
        close.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        about.CancelButton = close;
        box.Controls.Add(close, 0, 2);
        about.Controls.Add(box);
        about.ShowDialog(this);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        rowHeight.Dispose();
        headerImage.Dispose();
        emptyImage.Dispose();
        appIcon.Dispose();
        regular.Dispose();
        small.Dispose();
        strong.Dispose();
        heading.Dispose();
    }

    private sealed class BufferedList : ListView
    {
        public BufferedList() => DoubleBuffered = true;
    }
}
