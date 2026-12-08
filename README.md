# ElegantDeskPanellite

Ultra-lightweight, zero-bloat **Windows 11 Desktop Panel Organizer** built in pure C# WinForms (`.NET 8.0-windows`) with owner-drawn GDI+ rendering and zero third-party UI dependencies.

## Key Features
- **Zero GPU Overhead:** Pure GDI+ double-buffered solid matte panels (`0.0%` idle CPU, shared static brushes/pens/fonts that scale smoothly to 20+ panels).
- **Desktop Layer Pinning:** Stays behind normal windows (`HWND_BOTTOM` + `WS_EX_TOOLWINDOW`), hidden from Taskbar and `Alt+Tab`, and survives `Win + D` (Show Desktop).
- **Full Shortcut Text Visibility:** Adaptive row heights wrap long shortcut labels completely without truncating words (`...`), plus optional `Compact Tiles`.
- **Customizable Panel Colors:** Switch each panel between matte black, dark gray, light gray, soft pastel tones, or any custom color with automatic text/border contrast.
- **Per-Icon Customization (`Customize Icon...`):** Change an icon's logo tint color, add/replace its rounded background badge (with dark-box cutout for square icons), or assign a custom `.ico`/`.png`/`.exe`.
- **Multi-Monitor & Snapping:** 8px grid snap when dragging headers (`Shift` to bypass), 6px edge resize, per-monitor bounds clamping, and header roll-up (`⌄`).
- **10-Step Undo + Layout Snapshots:** Undo up to 10 actions (`Ctrl+Z` or Tray Menu) and save/restore full named layout + shortcut snapshots (`Layout Backups`).
- **Windows Desktop Sort Integration:** One-click **`Sort Desktop by Date Modified`** directly from the Tray Menu without moving loose Desktop icons into panels.
- **100% Reversible Vault:** Shortcuts are stored safely in `%AppData%\ElegantDeskPanellite\Panels\`; return individual items or all icons back to your Desktop anytime.

## Build From Source
Requires [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows x64:

```bat
build.bat
```

Output executable: `./dist/ElegantDeskPanellite.exe`
*(Pass `--self-contained` to bundle the .NET runtime into a standalone portable `.exe`, or `--framework-dependent` for a tiny `.exe` when .NET 8 Desktop Runtime is installed.)*

## Usage
1. Run `ElegantDeskPanellite.exe`.
2. Drag shortcuts/files from your Desktop onto any panel (`Ctrl + Drag` to copy instead of move).
3. **Left-click** the System Tray icon to Peek panels above open windows (`Esc` or click outside to send back).
4. **Right-click** the System Tray icon for `+ New Panel`, `Undo`, `Sort Desktop by Date Modified`, `Layout Backups`, `Single-Click Launch`, and `Start with Windows`.
5. Click **`•••`** on a panel header to rename, change `Panel Color`, edit `Auto-Sort Rules...`, lock position/size, or delete safely.

## License
[MIT](LICENSE)
