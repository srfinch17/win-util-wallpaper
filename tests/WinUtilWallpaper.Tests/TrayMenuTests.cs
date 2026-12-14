using System.Windows.Forms;
using WinUtilWallpaper;

namespace WinUtilWallpaper.Tests;

[TestClass]
public class TrayMenuTests
{
    // Live check: builds the real tray menu against this machine's monitors.
    [TestMethod]
    public void MenuHasOneEntryPerMonitorWithAPicker()
    {
        var monitors = Desktop.Monitors();
        Assert.IsTrue(monitors.Count > 0, "no monitors found");
        Assert.AreEqual(monitors.Count, monitors.Select(m => m.Number).Distinct().Count(), "monitor numbers must be unique");

        using var app = new TrayApp();
        app.BuildMenu();
        var entries = app.menu.Items.OfType<ToolStripMenuItem>().ToList();
        foreach (var m in monitors)
        {
            var entry = entries.Single(e => e.Text!.StartsWith(m.Label));
            Assert.IsTrue(entry.DropDownItems.OfType<ToolStripMenuItem>().Any(i => i.Text == "Choose wallpaper..."));
        }
        Assert.IsTrue(entries.Any(e => e.Text == "Exit"));
    }
}
