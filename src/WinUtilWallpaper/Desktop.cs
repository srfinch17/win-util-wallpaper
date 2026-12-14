using System.Runtime.InteropServices;

namespace WinUtilWallpaper;

/// <summary>One attached monitor, as the Windows wallpaper service sees it.</summary>
record Monitor(string Id, Rectangle Bounds, int Number, bool Primary)
{
    public OrientationFilter Orientation =>
        Bounds.Height > Bounds.Width ? OrientationFilter.Portrait : OrientationFilter.Landscape;

    public string Label =>
        $"Monitor {Number}{(Primary ? " (primary)" : "")}: {Bounds.Width} x {Bounds.Height}, {Orientation.ToString().ToLowerInvariant()}";
}

// Values are fixed by Windows (DESKTOP_WALLPAPER_POSITION).
enum Fit { Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5 }

/// <summary>Everything that talks to Windows: monitors, wallpapers, thumbnails.</summary>
static class Desktop
{
    static readonly IDesktopWallpaper Api = (IDesktopWallpaper)new DesktopWallpaperClass();

    public static List<Monitor> Monitors()
    {
        var screens = Screen.AllScreens;
        var list = new List<Monitor>();
        uint count = Api.GetMonitorDevicePathCount();
        for (uint i = 0; i < count; i++)
        {
            string id = Api.GetMonitorDevicePathAt(i);
            // Windows also lists monitors that are unplugged right now; those have no rectangle.
            if (string.IsNullOrEmpty(id) || Api.GetMonitorRECT(id, out RECT r) != 0) continue;
            var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (bounds.Width <= 0 || bounds.Height <= 0) continue;
            var screen = screens.FirstOrDefault(s => s.Bounds == bounds);
            string digits = new((screen?.DeviceName ?? "").Where(char.IsDigit).ToArray());
            int number = int.TryParse(digits, out int n) ? n : list.Count + 1;
            list.Add(new Monitor(id, bounds, number, screen?.Primary ?? false));
        }
        return list.OrderBy(m => m.Number).ToList();
    }

    public static string? GetWallpaper(string monitorId)
    {
        try { return Api.GetWallpaper(monitorId); } catch (COMException) { return null; }
    }

    public static void SetWallpaper(string monitorId, string path) => Api.SetWallpaper(monitorId, path);

    public static Fit GetFit() => Api.GetPosition();
    public static void SetFit(Fit fit) => Api.SetPosition(fit);

    /// <summary>
    /// The picture folder Windows is using now: its slideshow folder if a slideshow is set,
    /// else the folder of the current wallpaper, else the user's Pictures folder.
    /// </summary>
    public static string DefaultFolder()
    {
        try
        {
            if (Api.GetSlideshow(out IShellItemArray? items) == 0 && items is not null && items.GetCount() > 0)
            {
                string path = items.GetItemAt(0).GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */);
                if (Directory.Exists(path)) return path;
                if (File.Exists(path)) return Path.GetDirectoryName(path)!;
            }
        }
        catch (COMException) { }
        catch (InvalidCastException) { }

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var m in Monitors())
        {
            string? dir = Path.GetDirectoryName(GetWallpaper(m.Id) ?? "");
            // Skip Windows' own cache copy and the stock wallpapers.
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)
                && !dir.StartsWith(appData, StringComparison.OrdinalIgnoreCase)
                && !dir.StartsWith(windows, StringComparison.OrdinalIgnoreCase))
                return dir;
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    /// <summary>Thumbnail from the Windows thumbnail cache (fast, already rotated the right way up).</summary>
    public static Bitmap? Thumbnail(string path, int box)
    {
        try
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out object item);
            if (((IShellItemImageFactory)item).GetImage(new SIZE { cx = box, cy = box }, 0, out IntPtr hbm) != 0)
                return null;
            try
            {
                using var src = Image.FromHbitmap(hbm);
                var bmp = new Bitmap(box, box);
                using var g = Graphics.FromImage(bmp);
                double scale = Math.Min(1.0, Math.Min((double)box / src.Width, (double)box / src.Height));
                int w = (int)(src.Width * scale), h = (int)(src.Height * scale);
                g.DrawImage(src, (box - w) / 2, (box - h) / 2, w, h);
                return bmp;
            }
            finally { DeleteObject(hbm); }
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or InvalidCastException)
        {
            return null;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object item);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; }

    // The method ORDER below is the contract with Windows; do not reorder or remove any.
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out RECT rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(Fit position);
        Fit GetPosition();
        void SetSlideshow(IntPtr items);
        [PreserveSig] int GetSlideshow(out IShellItemArray? items);
        void SetSlideshowOptions(int options, uint tick);
        void GetSlideshowOptions(out int options, out uint tick);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, int direction);
        int GetStatus();
        void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    class DesktopWallpaperClass { }

    [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray
    {
        void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid riid, out IntPtr result);
        void GetPropertyStore(int flags, ref Guid riid, out IntPtr result);
        void GetPropertyDescriptionList(IntPtr keyType, ref Guid riid, out IntPtr result);
        void GetAttributes(int flags, uint mask, out uint attributes);
        uint GetCount();
        IShellItem GetItemAt(uint index);
        void EnumItems(out IntPtr enumerator);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid riid, out IntPtr result);
        IShellItem GetParent();
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint form);
        void GetAttributes(uint mask, out uint attributes);
        int Compare(IShellItem other, uint hint);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }
}
