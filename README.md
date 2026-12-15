# win-util-wallpaper

A small Windows 11 tray app that puts a **different wallpaper on each monitor**, with a
per-monitor slideshow and a picture picker that can show only the pictures that fit the
monitor's shape (landscape or portrait).

It uses the wallpaper service built into Windows (`IDesktopWallpaper`), so Windows itself
remembers each monitor's picture. Nothing is drawn over your desktop and nothing changes
until you pick something.

## Install

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) (to build) on Windows 10 or 11.

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

This builds the app into `%LOCALAPPDATA%\Programs\win-util-wallpaper`, adds a
start-with-Windows entry (skip it with `-NoAutoStart`), and starts it. Look for the
two-monitor icon in the tray. It may be hiding under the `^` arrow; drag it onto the
taskbar to keep it visible.

## Use

Click the tray icon (left or right button). Each monitor has its own submenu:

| Menu item | What it does |
|---|---|
| Choose wallpaper... | Opens the picker on that monitor |
| Next wallpaper / Previous wallpaper | Steps through the picture folder, or back through what this monitor showed earlier in this session |
| Show current picture in Explorer | Opens the folder with the current file selected |
| Slideshow | Changes this monitor's picture on a timer |
| Change every | 1 minute to 1 day, per monitor |
| Shuffle | Random order instead of name order |
| Only landscape/portrait pictures | The slideshow skips pictures of the wrong shape for this monitor |

And for everything at once:

| Menu item | What it does |
|---|---|
| Next wallpaper on every monitor | One click, new picture everywhere |
| Pause all slideshows | Freeze what is showing now |
| Identify monitors | Flashes each monitor's number on that monitor |
| Change picture folder... / Open picture folder | Where pictures come from |
| Include subfolders | Also look inside folders within the picture folder |
| Fit (all monitors) | Fill, Fit, Stretch, Center or Tile. Windows keeps one fit setting for all monitors |
| Start with Windows | Run at sign-in |

Items with a checkmark leave the menu open when you click them, so you can change several
settings in one visit. Click anywhere else, or press Esc, to close it.

### The picker

The picker opens on the monitor you are choosing for. Its **Show** list starts on the
monitor's own shape, so a portrait monitor lists portrait pictures. Switch it to
"All pictures" or the other shape at any time. Double-click a picture (or select it and
press "Set as wallpaper") to apply it; the window stays open so you can try several.

A photo's shape is judged the way it is displayed: phone photos that are stored sideways
with a "rotate me" note (the EXIF orientation tag) count by how they look, not how they
are stored. Square pictures show up under both shapes.

### Defaults

- **Picture folder:** on first run the app takes the folder Windows is already using
  (its slideshow folder, or the folder of the current wallpaper), else your Pictures folder.
- **Wallpaper:** whatever Windows is showing stays until you choose something.
- **File types:** `jpg`, `jpeg`, `png`, `bmp`, `tif`, `tiff`. Windows wallpaper is a still
  picture, so animations and videos are left out.

Settings live in `%APPDATA%\win-util-wallpaper\settings.json`.

### Command line

```
win-util-wallpaper                      run in the tray
win-util-wallpaper --status             list monitors and their wallpapers
win-util-wallpaper --set 2 C:\pics\a.jpg  set monitor 2's wallpaper
win-util-wallpaper --next [2]           next picture from the folder (all monitors, or one)
win-util-wallpaper --pick 2             open the picker for monitor 2
```

## Good to know

- Picking a wallpaper here turns off Windows' own slideshow (Settings, Personalization,
  Background), because Windows can run either its slideshow or per-monitor pictures, not both.
  Use this app's slideshow instead.
- The slideshow only runs while the app is running, so leave "Start with Windows" on.
- Monitor numbers come from Windows' display names and can differ from the numbers in
  Settings, Display. "Identify monitors" shows which is which.

## Build and test

```powershell
dotnet test      # builds everything and runs the tests
```

Layout: `src/WinUtilWallpaper` is the app (`Desktop.cs` talks to Windows, `Library.cs`
handles the picture folder, `TrayApp.cs` is the tray menu and slideshow clock,
`PickerForm.cs` is the picker). `tools/make_icon.py` redraws the icon (needs Pillow).

## Uninstall

Exit from the tray menu, turn off "Start with Windows" first (or delete the
`win-util-wallpaper` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`),
then delete `%LOCALAPPDATA%\Programs\win-util-wallpaper` and
`%APPDATA%\win-util-wallpaper`.

## License

PolyForm Noncommercial 1.0.0. See [LICENSE.md](LICENSE.md).
