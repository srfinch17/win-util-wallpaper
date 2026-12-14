using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using WinUtilWallpaper;

namespace WinUtilWallpaper.Tests;

[TestClass]
public class LibraryTests
{
    static string temp = "";

    [ClassInitialize]
    public static void Setup(TestContext _)
    {
        temp = Directory.CreateTempSubdirectory("wallpaper-tests").FullName;
        Save("wide.png", 40, 20, ImageFormat.Png);
        Save("tall.png", 20, 40, ImageFormat.Png);
        Save("square.bmp", 30, 30, ImageFormat.Bmp);
        Save("phone-sideways.jpg", 40, 20, ImageFormat.Jpeg, exifOrientation: 6); // stored wide, shown tall
        File.WriteAllText(Path.Combine(temp, "notes.txt"), "not a picture");
        File.WriteAllText(Path.Combine(temp, "broken.jpg"), "not really a jpeg");
        Directory.CreateDirectory(Path.Combine(temp, "sub"));
        File.Copy(Path.Combine(temp, "wide.png"), Path.Combine(temp, "sub", "deep.png"));
    }

    [ClassCleanup]
    public static void Cleanup() => Directory.Delete(temp, recursive: true);

    static void Save(string name, int w, int h, ImageFormat format, short exifOrientation = 0)
    {
        using var bmp = new Bitmap(w, h);
        if (exifOrientation != 0)
        {
            var item = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
            item.Id = 0x0112; item.Type = 3; item.Len = 2; item.Value = BitConverter.GetBytes(exifOrientation);
            bmp.SetPropertyItem(item);
        }
        bmp.Save(Path.Combine(temp, name), format);
    }

    static string[] Names(OrientationFilter filter, bool recurse = false) =>
        Library.List(temp, recurse, filter).Select(p => Path.GetFileName(p)).ToArray();

    [TestMethod]
    public void SizeHonorsExifRotation()
    {
        Assert.AreEqual(new Size(40, 20), Library.GetSize(Path.Combine(temp, "wide.png")));
        Assert.AreEqual(new Size(20, 40), Library.GetSize(Path.Combine(temp, "phone-sideways.jpg")));
        Assert.IsNull(Library.GetSize(Path.Combine(temp, "broken.jpg")));
    }

    [TestMethod]
    public void ListFiltersByOrientation()
    {
        CollectionAssert.AreEqual(new[] { "phone-sideways.jpg", "square.bmp", "tall.png", "wide.png" }, Names(OrientationFilter.All));
        CollectionAssert.AreEqual(new[] { "square.bmp", "wide.png" }, Names(OrientationFilter.Landscape));
        CollectionAssert.AreEqual(new[] { "phone-sideways.jpg", "square.bmp", "tall.png" }, Names(OrientationFilter.Portrait));
        CollectionAssert.Contains(Names(OrientationFilter.Landscape, recurse: true), "deep.png");
        Assert.AreEqual(0, Library.List(Path.Combine(temp, "missing"), false, OrientationFilter.All).Count);
    }

    [TestMethod]
    public void NextWalksInOrderAndWraps()
    {
        string[] files = ["a", "b", "c"];
        var rng = new Random(1);
        Assert.AreEqual("b", Library.Next(files, "a", shuffle: false, rng));
        Assert.AreEqual("a", Library.Next(files, "c", shuffle: false, rng));
        Assert.AreEqual("a", Library.Next(files, "not in the folder", shuffle: false, rng));
        Assert.IsNull(Library.Next([], "a", shuffle: true, rng));
        Assert.AreEqual("a", Library.Next(["a"], "a", shuffle: true, rng));
    }

    [TestMethod]
    public void ShuffleNeverRepeatsTheCurrentPicture()
    {
        string[] files = ["a", "b", "c"];
        var rng = new Random(7);
        var seen = new HashSet<string>();
        foreach (string current in files)
            for (int i = 0; i < 200; i++)
            {
                string next = Library.Next(files, current, shuffle: true, rng)!;
                Assert.AreNotEqual(current, next);
                seen.Add(next);
            }
        Assert.AreEqual(3, seen.Count);
    }
}
