using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace WinUtilWallpaper;

/// <summary>The tray icon, its menu, and the slideshow clock.</summary>
sealed class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly (string Label, int Minutes)[] Intervals =
        [("1 minute", 1), ("5 minutes", 5), ("15 minutes", 15), ("30 minutes", 30),
         ("1 hour", 60), ("3 hours", 180), ("12 hours", 720), ("1 day", 1440)];

    readonly Settings settings = Settings.Load();
    readonly NotifyIcon tray;
    internal readonly ContextMenuStrip menu = new();
    readonly List<Action> refresh = new(); // re-reads every checkmark after one is clicked
    bool keepOpen;                         // the last menu click was on a checkmark
    readonly Timer clock = new() { Interval = 15_000 };
    readonly Dictionary<string, DateTime> due = new();           // monitor id -> next slideshow change
    readonly Dictionary<string, Stack<string>> history = new();  // monitor id -> earlier wallpapers
    readonly Dictionary<string, PickerForm> pickers = new();

    public TrayApp()
    {
        using var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")!;
        tray = new NotifyIcon
        {
            Icon = new Icon(iconStream, SystemInformation.SmallIconSize),
            Text = "Wallpaper per monitor",
            ContextMenuStrip = menu,
            Visible = true,
        };
        StayOpenOnChecks(menu);
        menu.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        // Left click opens the same menu. NotifyIcon has no public way to do that.
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(tray, null);
        };
        clock.Tick += (_, _) => Tick();
        clock.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tray.Visible = false; tray.Dispose(); clock.Dispose(); menu.Dispose(); }
        base.Dispose(disposing);
    }

    // ---- menu -------------------------------------------------------------

    internal void BuildMenu()
    {
        menu.Items.Clear();
        refresh.Clear();
        List<Monitor> monitors;
        try { monitors = Desktop.Monitors(); }
        catch (Exception e) { monitors = []; menu.Items.Add($"Cannot read monitors: {e.Message}").Enabled = false; }

        foreach (var m in monitors) menu.Items.Add(MonitorMenu(m));
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Next wallpaper on every monitor", null, (_, _) => { foreach (var m in monitors) Advance(m, quiet: false); });
        menu.Items.Add(Check("Pause all slideshows", () => settings.Paused, () => settings.Paused = !settings.Paused));
        menu.Items.Add("Identify monitors", null, (_, _) => Identify(monitors));
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add($"Picture folder: {Shorten(settings.Folder)}").Enabled = false;
        menu.Items.Add("Change picture folder...", null, (_, _) => ChooseFolder());
        menu.Items.Add("Open picture folder", null, (_, _) => Shell(settings.Folder));
        menu.Items.Add(Check("Include subfolders", () => settings.IncludeSubfolders, () => settings.IncludeSubfolders = !settings.IncludeSubfolders));

        var fit = new ToolStripMenuItem("Fit (all monitors)");
        StayOpenOnChecks(fit.DropDown);
        foreach (Fit f in new[] { Fit.Fill, Fit.Fit, Fit.Stretch, Fit.Center, Fit.Tile })
            fit.DropDownItems.Add(Check(f.ToString(), () => Try(Desktop.GetFit, Fit.Fill) == f, () => Desktop.SetFit(f)));
        menu.Items.Add(fit);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(Check("Start with Windows", AutoStartOn, ToggleAutoStart));
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
    }

    ToolStripMenuItem MonitorMenu(Monitor m)
    {
        var ms = settings.For(m.Id);
        var item = new ToolStripMenuItem();
        void ShowLabel() => item.Text = m.Label + (ms.Slideshow ? "  [slideshow]" : "");
        ShowLabel();
        refresh.Add(ShowLabel);
        StayOpenOnChecks(item.DropDown);
        var d = item.DropDownItems;

        d.Add("Choose wallpaper...", null, (_, _) => OpenPicker(m));
        d.Add("Next wallpaper", null, (_, _) => Advance(m, quiet: false));
        d.Add(new ToolStripMenuItem("Previous wallpaper", null, (_, _) => Previous(m))
            { Enabled = history.TryGetValue(m.Id, out var h) && h.Count > 0 });
        d.Add("Show current picture in Explorer", null, (_, _) =>
        {
            if (Desktop.GetWallpaper(m.Id) is { Length: > 0 } path && File.Exists(path))
                Process.Start("explorer.exe", $"/select,\"{path}\"");
        });
        d.Add(new ToolStripSeparator());

        d.Add(Check("Slideshow", () => ms.Slideshow, () => { ms.Slideshow = !ms.Slideshow; due.Remove(m.Id); }));
        var every = new ToolStripMenuItem("Change every");
        StayOpenOnChecks(every.DropDown);
        foreach (var (label, minutes) in Intervals)
            every.DropDownItems.Add(Check(label, () => ms.IntervalMinutes == minutes, () => { ms.IntervalMinutes = minutes; due.Remove(m.Id); }));
        d.Add(every);
        d.Add(Check("Shuffle", () => ms.Shuffle, () => ms.Shuffle = !ms.Shuffle));
        d.Add(Check($"Only {m.Orientation.ToString().ToLowerInvariant()} pictures (match this monitor)", () => ms.MatchOrientation,
            () => ms.MatchOrientation = !ms.MatchOrientation));
        return item;
    }

    /// <summary>A menu item with a checkmark. Clicking it updates the marks and leaves the menu open.</summary>
    ToolStripMenuItem Check(string text, Func<bool> isOn, Action toggle)
    {
        var item = new ToolStripMenuItem(text) { Checked = isOn(), Tag = StaysOpen };
        item.Click += (_, _) =>
        {
            Guard(toggle);
            settings.Save();
            foreach (var update in refresh) update();
        };
        refresh.Add(() => item.Checked = isOn());
        return item;
    }

    static readonly object StaysOpen = new();

    /// <summary>
    /// Windows closes the whole chain of open menus on any click. Every menu in the chain needs this,
    /// so a checkmark in a submenu keeps its parents open too.
    /// </summary>
    void StayOpenOnChecks(ToolStripDropDown dropDown)
    {
        dropDown.ItemClicked += (_, e) => keepOpen = e.ClickedItem?.Tag == StaysOpen;
        dropDown.Closing += (_, e) => e.Cancel = keepOpen && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
    }

    // ---- actions ----------------------------------------------------------

    /// <summary>Put a picture on one monitor, remembering the one it replaces.</summary>
    void Apply(Monitor m, string path)
    {
        Guard(() =>
        {
            if (Desktop.GetWallpaper(m.Id) is { Length: > 0 } old && !old.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                if (!history.TryGetValue(m.Id, out var stack)) history[m.Id] = stack = new();
                stack.Push(old);
            }
            Desktop.SetWallpaper(m.Id, path);
            due.Remove(m.Id); // restart this monitor's slideshow countdown
        });
    }

    void Advance(Monitor m, bool quiet)
    {
        string? next = null;
        Guard(() => next = Library.NextFor(m, settings, Random.Shared));
        if (next is not null) Apply(m, next);
        else if (!quiet) Notify($"No matching pictures for monitor {m.Number} in {settings.Folder}");
    }

    void Previous(Monitor m)
    {
        if (!history.TryGetValue(m.Id, out var stack)) return;
        while (stack.Count > 0)
        {
            string path = stack.Pop();
            if (!File.Exists(path)) continue;
            Guard(() => Desktop.SetWallpaper(m.Id, path));
            due.Remove(m.Id);
            return;
        }
    }

    void Tick()
    {
        if (settings.Paused) return;
        List<Monitor> monitors;
        try { monitors = Desktop.Monitors(); } catch { return; }
        foreach (var m in monitors)
        {
            var ms = settings.For(m.Id);
            if (!ms.Slideshow) continue;
            if (!due.TryGetValue(m.Id, out var when))
                due[m.Id] = DateTime.UtcNow.AddMinutes(ms.IntervalMinutes);
            else if (DateTime.UtcNow >= when)
                // shortcut: scans the folder on the UI thread (sizes are cached after the first pass); move to a background task if a huge folder makes the menu stutter
                Advance(m, quiet: true);
        }
    }

    void OpenPicker(Monitor m)
    {
        if (pickers.TryGetValue(m.Id, out var open)) { open.Activate(); return; }
        var picker = new PickerForm(m, settings, path => Apply(m, path)) { Icon = tray.Icon };
        pickers[m.Id] = picker;
        picker.FormClosed += (_, _) => pickers.Remove(m.Id);
        picker.Show();
        picker.Activate();
    }

    void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { InitialDirectory = settings.Folder, Description = "Picture folder", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() != DialogResult.OK) return;
        settings.Folder = dialog.SelectedPath;
        settings.Save();
        foreach (var p in pickers.Values) p.Reload();
    }

    /// <summary>Flash each monitor's number on that monitor for two seconds.</summary>
    static void Identify(List<Monitor> monitors)
    {
        foreach (var m in monitors)
        {
            int side = Math.Min(m.Bounds.Width, m.Bounds.Height) / 4;
            var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false, TopMost = true, BackColor = Color.FromArgb(24, 24, 28),
                Bounds = new Rectangle(m.Bounds.X + (m.Bounds.Width - side) / 2, m.Bounds.Y + (m.Bounds.Height - side) / 2, side, side),
            };
            form.Controls.Add(new Label
            {
                Text = m.Number.ToString(), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.White, Font = new Font("Segoe UI", side * 0.45f, FontStyle.Bold, GraphicsUnit.Pixel),
            });
            var timer = new Timer { Interval = 2000 };
            timer.Tick += (_, _) => { timer.Dispose(); form.Close(); };
            form.Shown += (_, _) => { form.Bounds = form.Bounds; timer.Start(); };
            form.Show();
        }
    }

    // ---- small helpers ----------------------------------------------------

    static bool AutoStartOn()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Program.AppName) is string value
            && value.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
    }

    static void ToggleAutoStart()
    {
        bool on = AutoStartOn();
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.DeleteValue(Program.AppName, throwOnMissingValue: false);
        else key.SetValue(Program.AppName, $"\"{Environment.ProcessPath}\"");
    }

    static void Shell(string path)
    {
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    static string Shorten(string path) => path.Length <= 48 ? path : "..." + path[^45..];

    static T Try<T>(Func<T> get, T fallback)
    {
        try { return get(); } catch (Exception) { return fallback; }
    }

    /// <summary>Run a Windows call; show a tray message instead of crashing if it fails.</summary>
    void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { Notify(e.Message); }
    }

    void Notify(string message) => tray.ShowBalloonTip(4000, "Wallpaper", message, ToolTipIcon.Warning);
}
