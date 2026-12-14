using System.Collections.Concurrent;

namespace WinUtilWallpaper;

enum OrientationFilter { All, Landscape, Portrait }

/// <summary>The picture folder: which files count, how big they are, which one comes next.</summary>
static class Library
{
    // Still-image types Windows accepts as wallpaper. No gif/webp/svg/video.
    static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff"];

    static readonly ConcurrentDictionary<string, (DateTime Stamp, Size Size)> SizeCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static bool IsImage(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Square pictures match both Landscape and Portrait.</summary>
    public static bool Matches(Size size, OrientationFilter filter) => filter switch
    {
        OrientationFilter.Landscape => size.Width >= size.Height,
        OrientationFilter.Portrait => size.Height >= size.Width,
        _ => true,
    };

    /// <summary>
    /// Picture size as displayed: reads only the file header, and swaps width and height
    /// when the camera stored the photo sideways (EXIF orientation 5 to 8).
    /// </summary>
    public static Size? GetSize(string path)
    {
        try
        {
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            if (SizeCache.TryGetValue(path, out var hit) && hit.Stamp == stamp) return hit.Size;

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
            var size = image.Size;
            const int ExifOrientation = 0x0112;
            if (image.PropertyIdList.Contains(ExifOrientation)
                && image.GetPropertyItem(ExifOrientation)?.Value is { Length: > 0 } value
                && value[0] is >= 5 and <= 8)
                size = new Size(size.Height, size.Width);

            SizeCache[path] = (stamp, size);
            return size;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                                      or OutOfMemoryException /* GDI+ says this for "not a picture" */)
        {
            return null;
        }
    }

    public static List<string> List(string folder, bool includeSubfolders, OrientationFilter filter)
    {
        if (!Directory.Exists(folder)) return [];
        var options = new EnumerationOptions { RecurseSubdirectories = includeSubfolders, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(folder, "*", options)
            .Where(IsImage)
            .Where(p => GetSize(p) is { } size && Matches(size, filter))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The picture after <paramref name="current"/>. Shuffle picks any other picture at random;
    /// otherwise it walks the list in name order and wraps around.
    /// </summary>
    public static string? Next(IReadOnlyList<string> files, string? current, bool shuffle, Random rng)
    {
        if (files.Count == 0) return null;
        if (files.Count == 1) return files[0];
        int index = -1;
        for (int i = 0; i < files.Count; i++)
            if (string.Equals(files[i], current, StringComparison.OrdinalIgnoreCase)) { index = i; break; }

        if (!shuffle) return files[(index + 1) % files.Count];
        int pick = rng.Next(files.Count - (index >= 0 ? 1 : 0));
        return files[index >= 0 && pick >= index ? pick + 1 : pick];
    }

    /// <summary>Next slideshow picture for one monitor, using its settings.</summary>
    public static string? NextFor(Monitor monitor, Settings settings, Random rng)
    {
        var ms = settings.For(monitor.Id);
        var filter = ms.MatchOrientation ? monitor.Orientation : OrientationFilter.All;
        var files = List(settings.Folder, settings.IncludeSubfolders, filter);
        return Next(files, Desktop.GetWallpaper(monitor.Id), ms.Shuffle, rng);
    }
}
