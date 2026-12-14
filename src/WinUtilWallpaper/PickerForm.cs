namespace WinUtilWallpaper;

/// <summary>
/// Thumbnail picker for one monitor. Opens on that monitor, and starts filtered to
/// pictures whose shape (landscape or portrait) matches it.
/// </summary>
sealed class PickerForm : Form
{
    readonly Monitor monitor;
    readonly Settings settings;
    readonly Action<string> apply;
    readonly ListView list = new() { Dock = DockStyle.Fill, View = View.LargeIcon, MultiSelect = false, ShowItemToolTips = true, HideSelection = false };
    readonly ImageList thumbs = new() { ColorDepth = ColorDepth.Depth32Bit };
    readonly ComboBox filter = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = true };
    readonly CheckBox subfolders = new() { Text = "Include subfolders", AutoSize = true };
    readonly Label status = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    readonly Button set = new() { Text = "Set as wallpaper", AutoSize = true, Enabled = false };
    int generation; // bumps on every reload so a stale background load stops adding thumbnails

    public PickerForm(Monitor monitor, Settings settings, Action<string> apply)
    {
        this.monitor = monitor;
        this.settings = settings;
        this.apply = apply;

        Text = $"Choose wallpaper: {monitor.Label}";
        StartPosition = FormStartPosition.Manual;
        var area = Screen.FromRectangle(monitor.Bounds).WorkingArea;
        Size = new Size(area.Width * 2 / 3, area.Height * 3 / 4);
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);

        int box = 160 * DeviceDpi / 96;
        thumbs.ImageSize = new Size(Math.Min(box, 256), Math.Min(box, 256));
        list.LargeImageList = thumbs;

        string shape = monitor.Orientation.ToString();
        filter.Items.AddRange([$"{shape} (matches this monitor)", "All pictures",
            monitor.Orientation == OrientationFilter.Portrait ? "Landscape" : "Portrait"]);
        filter.SelectedIndex = 0;
        filter.Width = 230 * DeviceDpi / 96;
        subfolders.Checked = settings.IncludeSubfolders;

        var folder = new Button { Text = "Folder...", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6), WrapContents = false };
        top.Controls.AddRange([new Label { Text = "Show:", AutoSize = true, Anchor = AnchorStyles.Left }, filter, subfolders, folder, status]);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6), FlowDirection = FlowDirection.RightToLeft };
        bottom.Controls.AddRange([close, set]);
        Controls.AddRange([list, top, bottom]); // list first: it takes whatever the two bars leave

        filter.SelectedIndexChanged += (_, _) => Reload();
        subfolders.CheckedChanged += (_, _) => { settings.IncludeSubfolders = subfolders.Checked; settings.Save(); Reload(); };
        folder.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { InitialDirectory = settings.Folder, Description = "Picture folder", UseDescriptionForTitle = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            settings.Folder = dialog.SelectedPath;
            settings.Save();
            Reload();
        };
        list.SelectedIndexChanged += (_, _) => set.Enabled = list.SelectedItems.Count > 0;
        list.ItemActivate += (_, _) => ApplySelected(); // double-click or Enter
        set.Click += (_, _) => ApplySelected();
        close.Click += (_, _) => Close();
        CancelButton = close;
        Load += (_, _) => Reload();
        FormClosed += (_, _) => { generation++; thumbs.Dispose(); };
    }

    OrientationFilter CurrentFilter => filter.SelectedIndex switch
    {
        0 => monitor.Orientation,
        1 => OrientationFilter.All,
        _ => monitor.Orientation == OrientationFilter.Portrait ? OrientationFilter.Landscape : OrientationFilter.Portrait,
    };

    void ApplySelected()
    {
        if (list.SelectedItems.Count > 0) apply((string)list.SelectedItems[0].Tag!);
    }

    public void Reload()
    {
        int mine = ++generation;
        string folder = settings.Folder;
        bool recurse = settings.IncludeSubfolders;
        var wanted = CurrentFilter;
        int box = thumbs.ImageSize.Width;
        list.Items.Clear();
        thumbs.Images.Clear();
        set.Enabled = false;
        status.Text = $"Reading {folder} ...";

        // The shell thumbnail service wants a single-threaded (STA) thread.
        var worker = new Thread(() =>
        {
            var files = Library.List(folder, recurse, wanted);
            var items = files.Select(path =>
            {
                var size = Library.GetSize(path) ?? Size.Empty;
                return new ListViewItem(Path.GetFileName(path))
                    { Tag = path, ToolTipText = $"{path}\n{size.Width} x {size.Height}" };
            }).ToArray();
            if (!Post(mine, () =>
                {
                    list.Items.AddRange(items);
                    status.Text = $"{items.Length} pictures in {folder}";
                })) return;

            foreach (var item in items)
            {
                if (mine != generation) return;
                var bitmap = Desktop.Thumbnail((string)item.Tag!, box);
                if (bitmap is null) continue;
                if (!Post(mine, () => { thumbs.Images.Add(bitmap); item.ImageIndex = thumbs.Images.Count - 1; }))
                {
                    bitmap.Dispose();
                    return;
                }
            }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    /// <summary>Run on the window's thread, unless the window closed or reloaded meanwhile.</summary>
    bool Post(int mine, Action action)
    {
        if (mine != generation || IsDisposed) return false;
        try
        {
            Invoke(() => { if (mine == generation) action(); });
            return mine == generation;
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
    }
}
