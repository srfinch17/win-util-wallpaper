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

    // Live check: opens the menu on screen for a moment. Clicks each checkmark twice, so settings end as they began.
    [STATestMethod]
    public void CheckmarksKeepTheMenuOpenAndOtherItemsCloseIt()
    {
        using var app = new TrayApp();
        app.menu.Show(Screen.PrimaryScreen!.WorkingArea.Location);
        var monitor = app.menu.Items.OfType<ToolStripMenuItem>().First();
        monitor.ShowDropDown();
        Application.DoEvents();

        var pause = Find(app.menu.Items, "Pause all slideshows");
        var shuffle = Find(monitor.DropDownItems, "Shuffle");
        foreach (var item in new[] { shuffle, pause })
        {
            bool before = item.Checked;
            item.PerformClick();
            Application.DoEvents();
            Assert.AreEqual(!before, item.Checked, $"{item.Text}: mark must change in place");
            Assert.IsTrue(app.menu.Visible, $"{item.Text}: menu must stay open");
            if (item == shuffle) Assert.IsTrue(monitor.DropDown.Visible, "submenu must stay open");
            item.PerformClick();
            Assert.AreEqual(before, item.Checked);
        }

        // "Previous wallpaper" has no history here, so use an item that only flashes numbers on screen.
        Find(app.menu.Items, "Identify monitors").PerformClick();
        Application.DoEvents();
        Assert.IsFalse(app.menu.Visible, "an ordinary item must still close the menu");
    }

    static ToolStripMenuItem Find(ToolStripItemCollection items, string text) =>
        items.OfType<ToolStripMenuItem>().Single(i => i.Text == text);
}
