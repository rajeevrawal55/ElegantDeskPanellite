using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;

namespace ElegantDeskPanellite;

internal sealed class UndoFileOp
{
    public string CurrentPath { get; set; } = string.Empty;
    public string OriginalPath { get; set; } = string.Empty;
    public bool WasCopied { get; set; }
}

internal sealed class UndoEntry
{
    public string Description { get; set; } = string.Empty;
    public string Timestamp { get; set; } = string.Empty;
    public string PreviousConfigJson { get; set; } = string.Empty;
    public List<UndoFileOp> FileMoves { get; set; } = new();
}

internal sealed class AppConfig
{
    public bool AutoWatchDesktop { get; set; }
    public bool SingleClickLaunch { get; set; }
    public bool PanelsVisible { get; set; } = true;
    public bool? StartWithWindows { get; set; }
    public List<PanelConfig> Panels { get; set; } = new();
}

internal sealed class IconAppearance
{
    public string? CustomIconPath { get; set; }
    public string? LogoColor { get; set; }
    public bool TintBrightOnly { get; set; } = true;
    public string? BgColor { get; set; }
    public bool CutoutDarkBg { get; set; }

    public bool IsDefault =>
        string.IsNullOrWhiteSpace(CustomIconPath) &&
        string.IsNullOrWhiteSpace(LogoColor) &&
        string.IsNullOrWhiteSpace(BgColor);

    public string CacheSignature =>
        $"{CustomIconPath ?? ""}|{LogoColor ?? ""}|{(TintBrightOnly ? 1 : 0)}|{BgColor ?? ""}|{(CutoutDarkBg ? 1 : 0)}";

    public IconAppearance Clone() => new()
    {
        CustomIconPath = CustomIconPath,
        LogoColor = LogoColor,
        TintBrightOnly = TintBrightOnly,
        BgColor = BgColor,
        CutoutDarkBg = CutoutDarkBg
    };
}

internal sealed class PanelConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Title { get; set; } = "NEW PANEL";
    public int X { get; set; } = 80;
    public int Y { get; set; } = 80;
    public int Width { get; set; } = 376;
    public int Height { get; set; } = 360;
    public int ExpandedHeight { get; set; } = 360;
    public bool IsCollapsed { get; set; }
    public bool IsLocked { get; set; }
    public bool CompactMode { get; set; }
    public bool IsDefault { get; set; }
    public string BackgroundColor { get; set; } = "#181818";
    public string SortMode { get; set; } = "Manual"; // Manual, NameAsc, FileType
    public string MonitorDeviceName { get; set; } = string.Empty;
    public string NameKeywords { get; set; } = string.Empty;
    public string FileExtensions { get; set; } = string.Empty;
    public List<string> IconOrder { get; set; } = new();
    public Dictionary<string, string> DisplayNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, IconAppearance> IconAppearances { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal static class ConfigManager
{
    public const int HeaderHeight = 34;
    public const int MinPanelWidth = 140;
    public const int MinPanelExpandedHeight = 136;

    private static readonly object SaveLock = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        PropertyNameCaseInsensitive = true
    };

    public static string DataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ElegantDeskPanellite");

    private static string LegacyDataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskPanelsLite");

    public static string LayoutFilePath => Path.Combine(DataRoot, "layout.json");
    public static string UndoFilePath => Path.Combine(DataRoot, "undo_history.json");
    public static string PanelsRoot => Path.Combine(DataRoot, "Panels");
    public static string BackupsRoot => Path.Combine(DataRoot, "Backups");
    public static string DesktopPath => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string GetPanelFolder(string panelId) => Path.Combine(PanelsRoot, panelId);

    public static (AppConfig Config, bool IsFirstRun) LoadOrInitialize()
    {
        if (!File.Exists(LayoutFilePath) && File.Exists(Path.Combine(LegacyDataRoot, "layout.json")))
        {
            try
            {
                CopyDirectoryRecursive(LegacyDataRoot, DataRoot);
            }
            catch { }
        }

        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(PanelsRoot);

        bool isFirstRun = !File.Exists(LayoutFilePath);
        if (isFirstRun)
        {
            var firstConfig = CreateStarterConfig();
            Save(firstConfig);
            return (firstConfig, true);
        }

        try
        {
            string json = File.ReadAllText(LayoutFilePath);
            var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
            if (loaded == null)
            {
                loaded = CreateStarterConfig();
            }

            if (loaded.Panels == null)
            {
                loaded.Panels = new List<PanelConfig>();
            }

            foreach (var p in loaded.Panels)
            {
                p.DisplayNames ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                p.DisplayNames = new Dictionary<string, string>(p.DisplayNames, StringComparer.OrdinalIgnoreCase);
                p.IconAppearances ??= new Dictionary<string, IconAppearance>(StringComparer.OrdinalIgnoreCase);
                p.IconAppearances = new Dictionary<string, IconAppearance>(p.IconAppearances, StringComparer.OrdinalIgnoreCase);
                p.IconOrder ??= new List<string>();
                if (string.IsNullOrWhiteSpace(p.BackgroundColor))
                {
                    p.BackgroundColor = "#181818";
                }
                if (p.ExpandedHeight < MinPanelExpandedHeight)
                {
                    p.ExpandedHeight = Math.Max(MinPanelExpandedHeight, p.Height);
                }
                Directory.CreateDirectory(GetPanelFolder(p.Id));
                ClampPanelBounds(p);
            }

            return (loaded, false);
        }
        catch
        {
            var fallback = CreateStarterConfig();
            Save(fallback);
            return (fallback, false);
        }
    }

    private static AppConfig CreateStarterConfig()
    {
        var primary = Screen.PrimaryScreen ?? Screen.AllScreens.FirstOrDefault();
        Rectangle wa = primary?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);

        int width = Math.Min(376, Math.Max(MinPanelWidth, wa.Width - 40));
        int height = Math.Min(416, Math.Max(MinPanelExpandedHeight, wa.Height - 60));
        int x = wa.Left + 24;
        int y = wa.Top + 24;

        var starter = new PanelConfig
        {
            Id = "general",
            Title = "GENERAL SHORTCUTS",
            X = x,
            Y = y,
            Width = width,
            Height = height,
            ExpandedHeight = height,
            IsDefault = true,
            MonitorDeviceName = primary?.DeviceName ?? string.Empty
        };

        Directory.CreateDirectory(GetPanelFolder(starter.Id));

        return new AppConfig
        {
            AutoWatchDesktop = false,
            SingleClickLaunch = false,
            PanelsVisible = true,
            Panels = new List<PanelConfig> { starter }
        };
    }

    public static void Save(AppConfig config)
    {
        lock (SaveLock)
        {
            Directory.CreateDirectory(DataRoot);
            string tempPath = LayoutFilePath + ".tmp";
            string json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, LayoutFilePath, overwrite: true);
        }
    }

    public static string SerializeConfig(AppConfig config) => JsonSerializer.Serialize(config, JsonOptions);

    public static AppConfig? DeserializeConfig(string json)
    {
        var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
        if (cfg == null) return null;
        cfg.Panels ??= new List<PanelConfig>();
        foreach (var p in cfg.Panels)
        {
            p.DisplayNames = new Dictionary<string, string>(p.DisplayNames ?? new(), StringComparer.OrdinalIgnoreCase);
            p.IconAppearances = new Dictionary<string, IconAppearance>(p.IconAppearances ?? new(), StringComparer.OrdinalIgnoreCase);
            p.IconOrder ??= new List<string>();
            if (string.IsNullOrWhiteSpace(p.BackgroundColor)) p.BackgroundColor = "#181818";
            Directory.CreateDirectory(GetPanelFolder(p.Id));
            ClampPanelBounds(p);
        }
        return cfg;
    }

    public static List<UndoEntry> LoadUndoHistory()
    {
        try
        {
            if (!File.Exists(UndoFilePath)) return new List<UndoEntry>();
            string json = File.ReadAllText(UndoFilePath);
            return JsonSerializer.Deserialize<List<UndoEntry>>(json, JsonOptions) ?? new List<UndoEntry>();
        }
        catch
        {
            return new List<UndoEntry>();
        }
    }

    public static void SaveUndoHistory(List<UndoEntry> history)
    {
        lock (SaveLock)
        {
            Directory.CreateDirectory(DataRoot);
            string tempPath = UndoFilePath + ".tmp";
            string json = JsonSerializer.Serialize(history, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, UndoFilePath, overwrite: true);
        }
    }

    public static string SaveLayoutSnapshot(AppConfig config, string snapshotName)
    {
        Directory.CreateDirectory(BackupsRoot);
        string safeName = string.Concat(snapshotName.Trim().Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = $"Layout_{DateTime.Now:yyyy-MM-dd_HHmmss}";
        }

        string snapDir = Path.Combine(BackupsRoot, safeName);
        if (Directory.Exists(snapDir))
        {
            snapDir = Path.Combine(BackupsRoot, $"{safeName}_{DateTime.Now:HHmmss}");
        }

        Directory.CreateDirectory(snapDir);
        Save(config);
        File.Copy(LayoutFilePath, Path.Combine(snapDir, "layout.json"), overwrite: true);

        string destPanels = Path.Combine(snapDir, "Panels");
        if (Directory.Exists(PanelsRoot))
        {
            CopyDirectoryRecursive(PanelsRoot, destPanels);
        }
        else
        {
            Directory.CreateDirectory(destPanels);
        }

        return snapDir;
    }

    public static List<string> ListLayoutSnapshots()
    {
        if (!Directory.Exists(BackupsRoot)) return new List<string>();
        return Directory.EnumerateDirectories(BackupsRoot)
            .Where(d => File.Exists(Path.Combine(d, "layout.json")))
            .OrderByDescending(d => Directory.GetCreationTimeUtc(d))
            .Select(Path.GetFileName)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n!)
            .ToList();
    }

    public static (AppConfig? Config, List<UndoFileOp> FileOps) RestoreLayoutSnapshot(string snapshotName)
    {
        string snapDir = Path.Combine(BackupsRoot, snapshotName);
        string snapLayout = Path.Combine(snapDir, "layout.json");
        if (!File.Exists(snapLayout)) return (null, new List<UndoFileOp>());

        var restored = DeserializeConfig(File.ReadAllText(snapLayout));
        if (restored == null) return (null, new List<UndoFileOp>());

        var fileOps = new List<UndoFileOp>();
        string snapPanels = Path.Combine(snapDir, "Panels");

        if (Directory.Exists(snapPanels))
        {
            foreach (var panel in restored.Panels)
            {
                string srcPanelDir = Path.Combine(snapPanels, panel.Id);
                string dstPanelDir = GetPanelFolder(panel.Id);
                Directory.CreateDirectory(dstPanelDir);
                if (!Directory.Exists(srcPanelDir)) continue;

                foreach (string snapEntry in Directory.EnumerateFileSystemEntries(srcPanelDir))
                {
                    string fileName = Path.GetFileName(snapEntry);
                    string dstEntry = Path.Combine(dstPanelDir, fileName);
                    if (File.Exists(dstEntry) || Directory.Exists(dstEntry)) continue;

                    // If the item is currently sitting on Desktop or another panel, move it back here cleanly
                    string desktopCandidate = Path.Combine(DesktopPath, fileName);
                    if (File.Exists(desktopCandidate) || Directory.Exists(desktopCandidate))
                    {
                        string? moved = MoveOrCopyEntry(desktopCandidate, dstPanelDir, copyOnly: false);
                        if (moved != null)
                        {
                            fileOps.Add(new UndoFileOp { CurrentPath = moved, OriginalPath = desktopCandidate, WasCopied = false });
                        }
                        continue;
                    }

                    // Otherwise copy from backup snapshot
                    string? copied = MoveOrCopyEntry(snapEntry, dstPanelDir, copyOnly: true);
                    if (copied != null)
                    {
                        fileOps.Add(new UndoFileOp { CurrentPath = copied, OriginalPath = snapEntry, WasCopied = true });
                    }
                }
            }
        }

        Save(restored);
        return (restored, fileOps);
    }

    public static PanelConfig CreateNewPanel(AppConfig config, string title, int indexOffset)
    {
        var primary = Screen.PrimaryScreen ?? Screen.AllScreens.FirstOrDefault();
        Rectangle wa = primary?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);

        int width = 376;
        int height = 360;
        int step = (indexOffset % 8) * 24;
        int x = Math.Min(wa.Right - width - 16, wa.Left + 48 + step);
        int y = Math.Min(wa.Bottom - height - 16, wa.Top + 48 + step);

        var panel = new PanelConfig
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Title = string.IsNullOrWhiteSpace(title) ? "NEW PANEL" : title.Trim(),
            X = x,
            Y = y,
            Width = width,
            Height = height,
            ExpandedHeight = height,
            MonitorDeviceName = primary?.DeviceName ?? string.Empty
        };

        Directory.CreateDirectory(GetPanelFolder(panel.Id));
        ClampPanelBounds(panel);
        config.Panels.Add(panel);
        Save(config);
        return panel;
    }

    public static void ClampPanelBounds(PanelConfig p)
    {
        Screen? target = null;
        if (!string.IsNullOrWhiteSpace(p.MonitorDeviceName))
        {
            target = Screen.AllScreens.FirstOrDefault(s =>
                string.Equals(s.DeviceName, p.MonitorDeviceName, StringComparison.OrdinalIgnoreCase));
        }

        target ??= Screen.FromRectangle(new Rectangle(p.X, p.Y, Math.Max(1, p.Width), Math.Max(1, p.Height)));
        Rectangle wa = target.WorkingArea;

        p.Width = Math.Clamp(p.Width, MinPanelWidth, Math.Max(MinPanelWidth, wa.Width));
        p.ExpandedHeight = Math.Clamp(p.ExpandedHeight, MinPanelExpandedHeight, Math.Max(MinPanelExpandedHeight, wa.Height));
        p.Height = p.IsCollapsed
            ? HeaderHeight
            : Math.Clamp(p.ExpandedHeight, MinPanelExpandedHeight, Math.Max(MinPanelExpandedHeight, wa.Height));

        int maxX = Math.Max(wa.Left, wa.Right - p.Width);
        int maxY = Math.Max(wa.Top, wa.Bottom - p.Height);
        p.X = Math.Clamp(p.X, wa.Left, maxX);
        p.Y = Math.Clamp(p.Y, wa.Top, maxY);
        p.MonitorDeviceName = target.DeviceName;
    }

    public static void UpdatePanelMonitor(PanelConfig p)
    {
        var rect = new Rectangle(p.X, p.Y, Math.Max(1, p.Width), Math.Max(1, p.Height));
        var screen = Screen.FromRectangle(rect);
        p.MonitorDeviceName = screen.DeviceName;

        Rectangle vs = SystemInformation.VirtualScreen;
        int maxX = Math.Max(vs.Left, vs.Right - p.Width);
        int maxY = Math.Max(vs.Top, vs.Bottom - p.Height);
        p.X = Math.Clamp(p.X, vs.Left, maxX);
        p.Y = Math.Clamp(p.Y, vs.Top, maxY);
    }

    public static bool IsIgnoredDesktopEntry(string fullPath)
    {
        string name = Path.GetFileName(fullPath);
        if (string.IsNullOrWhiteSpace(name)) return true;
        if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith(".part", StringComparison.OrdinalIgnoreCase)) return true;

        try
        {
            var attrs = File.GetAttributes(fullPath);
            if ((attrs & FileAttributes.Hidden) != 0 || (attrs & FileAttributes.System) != 0)
            {
                return true;
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    public static PanelConfig? FindMatchingPanel(AppConfig config, string filePath)
    {
        string fileName = Path.GetFileName(filePath);
        string baseName = Path.GetFileNameWithoutExtension(filePath);
        string ext = Path.GetExtension(filePath);

        foreach (var panel in config.Panels)
        {
            if (!string.IsNullOrWhiteSpace(panel.NameKeywords))
            {
                var keywords = panel.NameKeywords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var kw in keywords)
                {
                    if (kw.Length > 0 &&
                        (baseName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                         fileName.Contains(kw, StringComparison.OrdinalIgnoreCase)))
                    {
                        return panel;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(panel.FileExtensions) && !string.IsNullOrEmpty(ext))
            {
                var exts = panel.FileExtensions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var rawExt in exts)
                {
                    string normalized = rawExt.StartsWith('.') ? rawExt : "." + rawExt;
                    if (ext.Equals(normalized, StringComparison.OrdinalIgnoreCase))
                    {
                        return panel;
                    }
                }
            }
        }

        return config.Panels.FirstOrDefault(p => p.IsDefault);
    }

    public static string? MoveOrCopyEntry(string sourcePath, string destFolder, bool copyOnly)
    {
        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
        {
            return null;
        }

        Directory.CreateDirectory(destFolder);
        string fileName = Path.GetFileName(sourcePath);
        string sourceDir = Path.GetDirectoryName(sourcePath) ?? string.Empty;

        if (!copyOnly && string.Equals(
                Path.GetFullPath(sourceDir).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(destFolder).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            return sourcePath;
        }

        string destPath = GetUniqueDestinationPath(destFolder, fileName);

        if (Directory.Exists(sourcePath))
        {
            if (copyOnly)
            {
                CopyDirectoryRecursive(sourcePath, destPath);
            }
            else
            {
                try
                {
                    Directory.Move(sourcePath, destPath);
                }
                catch (IOException)
                {
                    CopyDirectoryRecursive(sourcePath, destPath);
                    Directory.Delete(sourcePath, recursive: true);
                }
            }
        }
        else
        {
            if (copyOnly)
            {
                File.Copy(sourcePath, destPath, overwrite: false);
            }
            else
            {
                File.Move(sourcePath, destPath);
            }
        }

        return destPath;
    }

    public static string GetUniqueDestinationPath(string folder, string fileName)
    {
        string candidate = Path.Combine(folder, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        string stem = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        int n = 2;
        while (true)
        {
            string nextName = string.IsNullOrEmpty(ext) ? $"{stem} ({n})" : $"{stem} ({n}){ext}";
            candidate = Path.Combine(folder, nextName);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
            n++;
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (string file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
        }
        foreach (string sub in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
        }
    }

    public static (int MovedCount, HashSet<string> AffectedPanelIds, List<UndoFileOp> FileOps) AutoSortDesktopNow(AppConfig config)
    {
        int count = 0;
        var affected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileOps = new List<UndoFileOp>();
        if (!Directory.Exists(DesktopPath))
        {
            return (0, affected, fileOps);
        }

        foreach (string entry in Directory.EnumerateFileSystemEntries(DesktopPath).ToList())
        {
            if (IsIgnoredDesktopEntry(entry)) continue;
            var target = FindMatchingPanel(config, entry);
            if (target == null) continue;

            try
            {
                string destDir = GetPanelFolder(target.Id);
                string? moved = MoveOrCopyEntry(entry, destDir, copyOnly: false);
                if (moved != null)
                {
                    count++;
                    affected.Add(target.Id);
                    fileOps.Add(new UndoFileOp
                    {
                        CurrentPath = moved,
                        OriginalPath = entry,
                        WasCopied = false
                    });
                }
            }
            catch
            {
                // Skip locked or system-protected desktop items cleanly
            }
        }

        return (count, affected, fileOps);
    }

    public static (int MovedCount, List<UndoFileOp> FileOps) ReturnPanelToDesktop(PanelConfig panel)
    {
        string folder = GetPanelFolder(panel.Id);
        var fileOps = new List<UndoFileOp>();
        if (!Directory.Exists(folder)) return (0, fileOps);

        int moved = 0;
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder).ToList())
        {
            try
            {
                string? dest = MoveOrCopyEntry(entry, DesktopPath, copyOnly: false);
                if (dest != null)
                {
                    moved++;
                    fileOps.Add(new UndoFileOp
                    {
                        CurrentPath = dest,
                        OriginalPath = entry,
                        WasCopied = false
                    });
                }
            }
            catch
            {
                // Ignore locked entries
            }
        }
        return (moved, fileOps);
    }

    public static (int TotalMoved, List<UndoFileOp> FileOps) ReturnAllPanelsToDesktop(AppConfig config)
    {
        int total = 0;
        var allOps = new List<UndoFileOp>();
        foreach (var panel in config.Panels)
        {
            var (moved, ops) = ReturnPanelToDesktop(panel);
            total += moved;
            allOps.AddRange(ops);
            panel.IconOrder.Clear();
        }
        Save(config);
        return (total, allOps);
    }
}
