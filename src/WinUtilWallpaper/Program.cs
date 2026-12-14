using System.Runtime.InteropServices;

namespace WinUtilWallpaper;

static class Program
{
    public const string AppName = "win-util-wallpaper";

    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length > 0) return Cli(args);

        using var mutex = new Mutex(true, AppName, out bool first);
        if (!first) return 0; // already in the tray

        Application.SetColorMode(SystemColorMode.System);
        Application.Run(new TrayApp());
        return 0;
    }

    static int Cli(string[] args)
    {
        AttachConsole(-1); // print to the terminal we were started from, if any
        try
        {
            var monitors = Desktop.Monitors();
            Monitor ByNumber(string text) =>
                monitors.FirstOrDefault(m => m.Number.ToString() == text)
                ?? throw new ArgumentException($"No monitor {text}. Run --status to list them.");

            switch (args[0].ToLowerInvariant())
            {
                case "--status":
                    var settings = Settings.Load();
                    Console.WriteLine($"Folder: {settings.Folder}");
                    Console.WriteLine($"Fit: {Desktop.GetFit()}");
                    foreach (var m in monitors)
                        Console.WriteLine($"{m.Label}\n  wallpaper: {Desktop.GetWallpaper(m.Id)}\n  id: {m.Id}");
                    return 0;

                case "--set" when args.Length == 3:
                    string path = Path.GetFullPath(args[2]);
                    if (!File.Exists(path) || !Library.IsImage(path))
                        throw new ArgumentException($"Not a picture file: {path}");
                    Desktop.SetWallpaper(ByNumber(args[1]).Id, path);
                    return 0;

                case "--next":
                    var s = Settings.Load();
                    foreach (var m in args.Length > 1 ? [ByNumber(args[1])] : monitors)
                        if (Library.NextFor(m, s, Random.Shared) is { } next)
                            Desktop.SetWallpaper(m.Id, next);
                    return 0;

                case "--pick" when args.Length == 2:
                    var picked = ByNumber(args[1]);
                    Application.SetColorMode(SystemColorMode.System);
                    Application.Run(new PickerForm(picked, Settings.Load(), p => Desktop.SetWallpaper(picked.Id, p)));
                    return 0;

                default:
                    Console.WriteLine($"""
                        {AppName}            run in the tray
                        {AppName} --status   list monitors and their wallpapers
                        {AppName} --set <monitor number> <picture path>
                        {AppName} --next [monitor number]   next picture from the folder
                        {AppName} --pick <monitor number>   open the picker for one monitor
                        """);
                    return args[0] is "--help" or "-h" or "/?" ? 0 : 2;
            }
        }
        catch (Exception e) when (e is ArgumentException or COMException or IOException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    [DllImport("kernel32.dll")]
    static extern bool AttachConsole(int processId);
}
