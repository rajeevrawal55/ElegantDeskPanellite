using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ElegantDeskPanellite;

internal static class Program
{
    private const string MutexName = "Local\\ElegantDeskPanellite_SingleInstance_Mutex";

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var controller = new AppController();
        Application.Run(controller);
    }
}

internal sealed class AppController : ApplicationContext
{
    private const string RunRegKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "ElegantDeskPanellite";
    private const int MaxUndoSteps = 10;

    private readonly List<PanelForm> _panels = new();
    private readonly List<UndoEntry> _undoHistory;
    private readonly NotifyIcon _trayIcon;
    private readonly Icon _trayGlyph;
    private readonly ContextMenuStrip _trayMenu;
    private readonly ToolStripMenuItem _undoMenuItem;
    private readonly ToolStripMenuItem _undoHistoryMenu;
    private readonly ToolStripMenuItem _autoWatchMenuItem;
    private readonly ToolStripMenuItem _singleClickMenuItem;
    private readonly ToolStripMenuItem _showHideMenuItem;
    private readonly ToolStripMenuItem _startupMenuItem;

    private readonly FileSystemWatcher? _desktopWatcher;
    private readonly System.Windows.Forms.Timer _desktopDebounceTimer;
    private readonly HashSet<string> _pendingDesktopFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _pendingLock = new();

    private bool _isPeekMode;

    public AppConfig Config { get; private set; }

    public AppController()
    {
        var (loadedConfig, isFirstRun) = ConfigManager.LoadOrInitialize();
        Config = loadedConfig;
        _undoHistory = ConfigManager.LoadUndoHistory();
        if (_undoHistory.Count > MaxUndoSteps)
        {
            _undoHistory.RemoveRange(0, _undoHistory.Count - MaxUndoSteps);
        }

        _trayGlyph = CreateTrayIcon();
        _trayMenu = ThemeResources.CreateDarkContextMenu();

        var newPanelItem = new ToolStripMenuItem("+ New Panel");
        newPanelItem.Click += (_, _) => CreateNewPanelInteractive();

        _undoMenuItem = new ToolStripMenuItem("Undo (Empty)") { Enabled = false };
        _undoMenuItem.Click += (_, _) => UndoLastAction();

        _undoHistoryMenu = new ToolStripMenuItem("Undo History (0/10)");

        var sortDesktopDateItem = new ToolStripMenuItem("Sort Desktop by Date Modified");
        sortDesktopDateItem.Click += (_, _) => RunSortDesktop("prop:-System.DateModified;", "Date Modified (Newest First)");

        var sortDesktopSubMenu = new ToolStripMenuItem("Sort Desktop Icons");
        AddDesktopSortOption(sortDesktopSubMenu, "Date Modified (Newest First)", "prop:-System.DateModified;");
        AddDesktopSortOption(sortDesktopSubMenu, "Date Modified (Oldest First)", "prop:System.DateModified;");
        AddDesktopSortOption(sortDesktopSubMenu, "Name (A\u2013Z)", "prop:System.ItemNameDisplay;");
        AddDesktopSortOption(sortDesktopSubMenu, "Item Type", "prop:System.ItemTypeText;");

        var moveRulesItem = new ToolStripMenuItem("Move Matching Desktop Icons to Panels...");
        moveRulesItem.Click += (_, _) => RunAutoSortDesktopNow(showToast: true);

        _autoWatchMenuItem = new ToolStripMenuItem("Auto-Move Desktop Rules")
        {
            Checked = Config.AutoWatchDesktop
        };
        _autoWatchMenuItem.Click += (_, _) => ToggleAutoWatch();

        _singleClickMenuItem = new ToolStripMenuItem("Single-Click Launch")
        {
            Checked = Config.SingleClickLaunch
        };
        _singleClickMenuItem.Click += (_, _) =>
        {
            Config.SingleClickLaunch = !Config.SingleClickLaunch;
            _singleClickMenuItem.Checked = Config.SingleClickLaunch;
            ConfigManager.Save(Config);
        };

        _showHideMenuItem = new ToolStripMenuItem(Config.PanelsVisible ? "Hide All Panels" : "Show All Panels");
        _showHideMenuItem.Click += (_, _) => ToggleAllPanelsVisibility();

        var restoreLayoutItem = new ToolStripMenuItem("Restore Saved Layout");
        restoreLayoutItem.Click += (_, _) => RestoreSavedLayout();

        EnsureStartupDefaultEnabled();
        var backupsMenu = new ToolStripMenuItem("Layout Backups");
        var saveSnapItem = new ToolStripMenuItem("Save Layout Snapshot Now...");
        saveSnapItem.Click += (_, _) => SaveLayoutSnapshotInteractive();

        var restoreSnapSub = new ToolStripMenuItem("Restore Snapshot");
        restoreSnapSub.DropDownOpening += (_, _) => PopulateRestoreSnapshotsMenu(restoreSnapSub);
        restoreSnapSub.DropDownItems.Add(new ToolStripMenuItem("(Loading...)") { Enabled = false });

        var openBackupsItem = new ToolStripMenuItem("Open Backups Folder");
        openBackupsItem.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(ConfigManager.BackupsRoot);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ConfigManager.BackupsRoot}\"") { UseShellExecute = true });
            }
            catch { }
        };
        backupsMenu.DropDownItems.AddRange(new ToolStripItem[] { saveSnapItem, restoreSnapSub, new ToolStripSeparator(), openBackupsItem });

        _startupMenuItem = new ToolStripMenuItem("Start with Windows")
        {
            Checked = IsStartupEnabled()
        };
        _startupMenuItem.Click += (_, _) => ToggleStartup();

        var returnAllItem = new ToolStripMenuItem("Return All Icons to Desktop...");
        returnAllItem.Click += (_, _) => ReturnAllIconsToDesktopInteractive();

        var openDataItem = new ToolStripMenuItem("Open Data Folder");
        openDataItem.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(ConfigManager.DataRoot);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ConfigManager.DataRoot}\"") { UseShellExecute = true });
            }
            catch { }
        };

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitThread();

        _trayMenu.Items.AddRange(new ToolStripItem[]
        {
            newPanelItem,
            _undoMenuItem,
            _undoHistoryMenu,
            new ToolStripSeparator(),
            sortDesktopDateItem,
            sortDesktopSubMenu,
            new ToolStripSeparator(),
            moveRulesItem,
            _autoWatchMenuItem,
            _singleClickMenuItem,
            new ToolStripSeparator(),
            _showHideMenuItem,
            restoreLayoutItem,
            backupsMenu,
            _startupMenuItem,
            new ToolStripSeparator(),
            returnAllItem,
            openDataItem,
            new ToolStripSeparator(),
            exitItem
        });
        RefreshUndoMenus();

        _trayIcon = new NotifyIcon
        {
            Icon = _trayGlyph,
            Text = "ElegantDeskPanellite",
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                TogglePeekMode();
            }
        };

        _desktopDebounceTimer = new System.Windows.Forms.Timer { Interval = 800 };
        _desktopDebounceTimer.Tick += (_, _) => ProcessPendingDesktopItems();

        if (Directory.Exists(ConfigManager.DesktopPath))
        {
            _desktopWatcher = new FileSystemWatcher(ConfigManager.DesktopPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
            };
            _desktopWatcher.Created += OnDesktopEntryEvent;
            _desktopWatcher.Renamed += OnDesktopEntryEvent;
            _desktopWatcher.EnableRaisingEvents = Config.AutoWatchDesktop;
        }

        foreach (var panelConfig in Config.Panels)
        {
            CreateAndRegisterPanelForm(panelConfig);
        }
        foreach (var panel in _panels)
        {
            if (panel.Visible) panel.Update();
        }

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        if (isFirstRun)
        {
            _trayIcon.ShowBalloonTip(
                6000,
                "ElegantDeskPanellite",
                "Starter panel created! Drag desktop shortcuts into panels or right-click the tray icon to create new panels.",
                ToolTipIcon.Info);
        }
    }

    private PanelForm CreateAndRegisterPanelForm(PanelConfig panelConfig)
    {
        var form = new PanelForm(panelConfig, this);
        _panels.Add(form);
        if (Config.PanelsVisible)
        {
            form.Show();
            Win32Interop.SendToBottom(form.Handle);
        }
        return form;
    }

    private void CreateNewPanelInteractive()
    {
        using var dlg = new DarkPromptDialog("New Panel", "Panel name:", $"PANEL {Config.Panels.Count + 1}");
        if (dlg.ShowDialog() != DialogResult.OK) return;

        string title = string.IsNullOrWhiteSpace(dlg.InputText) ? $"PANEL {Config.Panels.Count + 1}" : dlg.InputText;
        var panelConfig = ConfigManager.CreateNewPanel(Config, title, Config.Panels.Count);
        Config.PanelsVisible = true;
        _showHideMenuItem.Text = "Hide All Panels";
        CreateAndRegisterPanelForm(panelConfig);
        foreach (var p in _panels)
        {
            if (!p.Visible) p.Show();
            if (!_isPeekMode) Win32Interop.SendToBottom(p.Handle);
        }
        ConfigManager.Save(Config);
    }

    public void RefreshPanelById(string panelId)
    {
        var panel = _panels.FirstOrDefault(p => string.Equals(p.PanelId, panelId, StringComparison.OrdinalIgnoreCase));
        panel?.RefreshItems();
    }

    public void TransferIconMetadata(string sourcePanelId, string sourceFileName, PanelConfig targetPanel, string destFileName)
    {
        var srcPanel = Config.Panels.FirstOrDefault(p => string.Equals(p.Id, sourcePanelId, StringComparison.OrdinalIgnoreCase));
        if (srcPanel == null) return;

        if (srcPanel.DisplayNames.TryGetValue(sourceFileName, out string? customName))
        {
            srcPanel.DisplayNames.Remove(sourceFileName);
            targetPanel.DisplayNames[destFileName] = customName;
        }
        if (srcPanel.IconAppearances.TryGetValue(sourceFileName, out var app))
        {
            srcPanel.IconAppearances.Remove(sourceFileName);
            targetPanel.IconAppearances[destFileName] = app;
        }
        srcPanel.IconOrder.RemoveAll(x => x.Equals(sourceFileName, StringComparison.OrdinalIgnoreCase));
    }

    public void ApplyColorToAllPanels(string hex)
    {
        string prevJson = ConfigManager.SerializeConfig(Config);
        foreach (var panel in _panels)
        {
            panel.ApplyBackgroundColor(hex, saveConfig: false);
        }
        ConfigManager.Save(Config);
        RecordUndo("Apply Color to All Panels", prevJson, null);
    }

    public void RecordUndo(string description, string previousConfigJson, List<UndoFileOp>? fileOps)
    {
        _undoHistory.Add(new UndoEntry
        {
            Description = description,
            Timestamp = DateTime.Now.ToString("HH:mm:ss"),
            PreviousConfigJson = previousConfigJson,
            FileMoves = fileOps ?? new List<UndoFileOp>()
        });

        while (_undoHistory.Count > MaxUndoSteps)
        {
            _undoHistory.RemoveAt(0);
        }

        ConfigManager.SaveUndoHistory(_undoHistory);
        RefreshUndoMenus();
    }

    public void UndoLastAction()
    {
        if (_undoHistory.Count == 0) return;
        UndoSteps(_undoHistory.Count - 1);
    }

    private void UndoSteps(int targetIndex)
    {
        if (targetIndex < 0 || targetIndex >= _undoHistory.Count) return;

        string lastUndoneDesc = string.Empty;
        for (int i = _undoHistory.Count - 1; i >= targetIndex; i--)
        {
            var entry = _undoHistory[i];
            lastUndoneDesc = entry.Description;
            ApplyUndoEntry(entry);
            _undoHistory.RemoveAt(i);
        }

        ConfigManager.SaveUndoHistory(_undoHistory);
        RefreshUndoMenus();
        _trayIcon.ShowBalloonTip(2500, "ElegantDeskPanellite", $"Undone: {lastUndoneDesc} ({_undoHistory.Count}/{MaxUndoSteps} left)", ToolTipIcon.Info);
    }

    private void ApplyUndoEntry(UndoEntry entry)
    {
        for (int i = entry.FileMoves.Count - 1; i >= 0; i--)
        {
            var op = entry.FileMoves[i];
            try
            {
                if (op.WasCopied)
                {
                    if (File.Exists(op.CurrentPath)) File.Delete(op.CurrentPath);
                    else if (Directory.Exists(op.CurrentPath)) Directory.Delete(op.CurrentPath, recursive: true);
                }
                else if (File.Exists(op.CurrentPath) || Directory.Exists(op.CurrentPath))
                {
                    string? origDir = Path.GetDirectoryName(op.OriginalPath);
                    if (!string.IsNullOrEmpty(origDir))
                    {
                        Directory.CreateDirectory(origDir);
                        if (!File.Exists(op.OriginalPath) && !Directory.Exists(op.OriginalPath))
                        {
                            if (Directory.Exists(op.CurrentPath)) Directory.Move(op.CurrentPath, op.OriginalPath);
                            else File.Move(op.CurrentPath, op.OriginalPath);
                        }
                        else
                        {
                            ConfigManager.MoveOrCopyEntry(op.CurrentPath, origDir, copyOnly: false);
                        }
                    }
                }
            }
            catch { }
        }

        if (!string.IsNullOrWhiteSpace(entry.PreviousConfigJson))
        {
            var restored = ConfigManager.DeserializeConfig(entry.PreviousConfigJson);
            if (restored != null)
            {
                Config = restored;
                ConfigManager.Save(Config);
                SyncPanelFormsFromConfig();
            }
        }
        else
        {
            foreach (var p in _panels) p.RefreshItems();
        }
    }

    private void SyncPanelFormsFromConfig()
    {
        var desiredIds = new HashSet<string>(Config.Panels.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);

        foreach (var existing in _panels.Where(p => !desiredIds.Contains(p.PanelId)).ToList())
        {
            _panels.Remove(existing);
            existing.Close();
            existing.Dispose();
        }

        foreach (var cfg in Config.Panels)
        {
            var existing = _panels.FirstOrDefault(p => string.Equals(p.PanelId, cfg.Id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.Config.Title = cfg.Title;
                existing.Config.X = cfg.X;
                existing.Config.Y = cfg.Y;
                existing.Config.Width = cfg.Width;
                existing.Config.Height = cfg.Height;
                existing.Config.ExpandedHeight = cfg.ExpandedHeight;
                existing.Config.IsCollapsed = cfg.IsCollapsed;
                existing.Config.IsLocked = cfg.IsLocked;
                existing.Config.CompactMode = cfg.CompactMode;
                existing.Config.IsDefault = cfg.IsDefault;
                existing.Config.SortMode = cfg.SortMode;
                existing.Config.MonitorDeviceName = cfg.MonitorDeviceName;
                existing.Config.NameKeywords = cfg.NameKeywords;
                existing.Config.FileExtensions = cfg.FileExtensions;
                existing.Config.IconOrder = new List<string>(cfg.IconOrder);
                existing.Config.DisplayNames = new Dictionary<string, string>(cfg.DisplayNames, StringComparer.OrdinalIgnoreCase);
                existing.Config.IconAppearances = new Dictionary<string, IconAppearance>(cfg.IconAppearances, StringComparer.OrdinalIgnoreCase);
                existing.ApplyBackgroundColor(cfg.BackgroundColor, saveConfig: false);
                existing.ApplySavedBounds();
                existing.RefreshItems();
            }
            else
            {
                CreateAndRegisterPanelForm(cfg);
            }
        }
    }

    private void RefreshUndoMenus()
    {
        int count = _undoHistory.Count;
        if (count == 0)
        {
            _undoMenuItem.Text = "Undo (Empty)";
            _undoMenuItem.Enabled = false;
            _undoHistoryMenu.Text = $"Undo History (0/{MaxUndoSteps})";
            _undoHistoryMenu.Enabled = false;
            _undoHistoryMenu.DropDownItems.Clear();
            return;
        }

        var latest = _undoHistory[^1];
        _undoMenuItem.Text = $"Undo: {latest.Description} ({count}/{MaxUndoSteps})";
        _undoMenuItem.Enabled = true;

        _undoHistoryMenu.Text = $"Undo History ({count}/{MaxUndoSteps})";
        _undoHistoryMenu.Enabled = true;
        _undoHistoryMenu.DropDownItems.Clear();

        for (int i = count - 1; i >= 0; i--)
        {
            int stepIdx = i;
            int stepNumber = count - i;
            var entry = _undoHistory[i];
            string label = stepNumber == 1
                ? $"1. {entry.Description} ({entry.Timestamp})"
                : $"{stepNumber}. Undo to: {entry.Description} ({entry.Timestamp})";
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) => UndoSteps(stepIdx);
            _undoHistoryMenu.DropDownItems.Add(item);
        }

        _undoHistoryMenu.DropDownItems.Add(new ToolStripSeparator());
        var clearItem = new ToolStripMenuItem("Clear Undo History");
        clearItem.Click += (_, _) =>
        {
            _undoHistory.Clear();
            ConfigManager.SaveUndoHistory(_undoHistory);
            RefreshUndoMenus();
        };
        _undoHistoryMenu.DropDownItems.Add(clearItem);
    }

    private void AddDesktopSortOption(ToolStripMenuItem parent, string label, string sortColumns)
    {
        var item = new ToolStripMenuItem(label);
        item.Click += (_, _) => RunSortDesktop(sortColumns, label);
        parent.DropDownItems.Add(item);
    }

    private void RunSortDesktop(string sortColumns, string label)
    {
        bool ok = Win32Interop.SortDesktopIcons(sortColumns);
        string msg = ok
            ? $"Desktop icons sorted by {label}."
            : "Could not access Windows Desktop view to sort icons.";
        _trayIcon.ShowBalloonTip(2500, "ElegantDeskPanellite", msg, ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
    }

    private void SaveLayoutSnapshotInteractive()
    {
        string defaultName = $"Layout_{DateTime.Now:yyyy-MM-dd_HHmm}";
        using var dlg = new DarkPromptDialog("Save Layout Snapshot", "Snapshot name (saves panels, colors, icons & shortcuts):", defaultName);
        if (dlg.ShowDialog() != DialogResult.OK) return;

        string name = string.IsNullOrWhiteSpace(dlg.InputText) ? defaultName : dlg.InputText;
        string savedPath = ConfigManager.SaveLayoutSnapshot(Config, name);
        _trayIcon.ShowBalloonTip(3500, "ElegantDeskPanellite", $"Layout snapshot saved:\n{Path.GetFileName(savedPath)}", ToolTipIcon.Info);
    }

    private void PopulateRestoreSnapshotsMenu(ToolStripMenuItem parent)
    {
        parent.DropDownItems.Clear();
        var snapshots = ConfigManager.ListLayoutSnapshots();
        if (snapshots.Count == 0)
        {
            parent.DropDownItems.Add(new ToolStripMenuItem("(No snapshots saved yet)") { Enabled = false });
            return;
        }

        foreach (string snap in snapshots)
        {
            string snapName = snap;
            var item = new ToolStripMenuItem(snapName);
            item.Click += (_, _) => RestoreSnapshotInteractive(snapName);
            parent.DropDownItems.Add(item);
        }
    }

    private void RestoreSnapshotInteractive(string snapshotName)
    {
        using var confirm = new DarkConfirmDialog(
            "Restore Layout Snapshot",
            $"Restore snapshot \"{snapshotName}\"?\n\nThis restores your saved panels, positions, colors, custom icons, and shortcuts.",
            "Restore");
        if (confirm.ShowDialog() != DialogResult.OK) return;

        string prevJson = ConfigManager.SerializeConfig(Config);
        var (restored, fileOps) = ConfigManager.RestoreLayoutSnapshot(snapshotName);
        if (restored == null)
        {
            _trayIcon.ShowBalloonTip(3000, "ElegantDeskPanellite", $"Could not restore snapshot \"{snapshotName}\".", ToolTipIcon.Warning);
            return;
        }

        Config = restored;
        SyncPanelFormsFromConfig();
        RecordUndo($"Restore Snapshot '{snapshotName}'", prevJson, fileOps);
        _trayIcon.ShowBalloonTip(3000, "ElegantDeskPanellite", $"Restored layout snapshot \"{snapshotName}\".", ToolTipIcon.Info);
    }

    public void DeletePanel(string panelId)
    {
        var panelForm = _panels.FirstOrDefault(p => string.Equals(p.PanelId, panelId, StringComparison.OrdinalIgnoreCase));
        if (panelForm == null) return;

        string prevJson = ConfigManager.SerializeConfig(Config);
        var (_, fileOps) = ConfigManager.ReturnPanelToDesktop(panelForm.Config);

        string folder = ConfigManager.GetPanelFolder(panelId);
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch { }

        _panels.Remove(panelForm);
        Config.Panels.Remove(panelForm.Config);
        ConfigManager.Save(Config);
        RecordUndo($"Delete Panel '{panelForm.Config.Title}'", prevJson, fileOps);

        panelForm.Close();
        panelForm.Dispose();
    }

    private void ToggleAutoWatch()
    {
        Config.AutoWatchDesktop = !Config.AutoWatchDesktop;
        _autoWatchMenuItem.Checked = Config.AutoWatchDesktop;
        if (_desktopWatcher != null)
        {
            _desktopWatcher.EnableRaisingEvents = Config.AutoWatchDesktop;
        }
        ConfigManager.Save(Config);
    }

    private void OnDesktopEntryEvent(object sender, FileSystemEventArgs e)
    {
        if (!Config.AutoWatchDesktop) return;
        lock (_pendingLock)
        {
            _pendingDesktopFiles.Add(e.FullPath);
        }

        try
        {
            if (_panels.Count > 0 && _panels[0].IsHandleCreated)
            {
                _panels[0].BeginInvoke(new Action(() =>
                {
                    _desktopDebounceTimer.Stop();
                    _desktopDebounceTimer.Start();
                }));
            }
        }
        catch { }
    }

    private void ProcessPendingDesktopItems()
    {
        _desktopDebounceTimer.Stop();
        if (!Config.AutoWatchDesktop) return;

        List<string> paths;
        lock (_pendingLock)
        {
            paths = _pendingDesktopFiles.ToList();
            _pendingDesktopFiles.Clear();
        }

        var affected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) continue;
            if (ConfigManager.IsIgnoredDesktopEntry(path)) continue;

            var target = ConfigManager.FindMatchingPanel(Config, path);
            if (target == null) continue;

            try
            {
                string prevJson = ConfigManager.SerializeConfig(Config);
                string? moved = ConfigManager.MoveOrCopyEntry(path, ConfigManager.GetPanelFolder(target.Id), copyOnly: false);
                if (moved != null)
                {
                    affected.Add(target.Id);
                    RecordUndo(
                        $"Auto-Move '{Path.GetFileNameWithoutExtension(path)}'",
                        prevJson,
                        new List<UndoFileOp> { new() { CurrentPath = moved, OriginalPath = path, WasCopied = false } });
                }
            }
            catch
            {
                // Ignore temporarily locked files
            }
        }

        foreach (string id in affected)
        {
            RefreshPanelById(id);
        }
    }

    private void RunAutoSortDesktopNow(bool showToast)
    {
        using var confirm = new DarkConfirmDialog(
            "Move Matching Desktop Icons",
            "Move Desktop icons matching your panel Auto-Sort Rules into panels?\n\n(To only sort Desktop icons by Date Modified without moving them, use 'Sort Desktop by Date Modified' instead.)",
            "Move Icons");
        if (confirm.ShowDialog() != DialogResult.OK) return;

        string prevJson = ConfigManager.SerializeConfig(Config);
        var (moved, affected, fileOps) = ConfigManager.AutoSortDesktopNow(Config);
        if (moved > 0)
        {
            RecordUndo($"Auto-Move Desktop ({moved} items)", prevJson, fileOps);
        }
        foreach (string id in affected)
        {
            RefreshPanelById(id);
        }

        if (showToast)
        {
            string msg = moved > 0
                ? $"Moved {moved} item{(moved == 1 ? "" : "s")} from Desktop into panels."
                : "No matching Desktop items found (check Auto-Sort Rules).";
            _trayIcon.ShowBalloonTip(3000, "ElegantDeskPanellite", msg, ToolTipIcon.Info);
        }
    }

    private void ToggleAllPanelsVisibility()
    {
        Config.PanelsVisible = !Config.PanelsVisible;
        _showHideMenuItem.Text = Config.PanelsVisible ? "Hide All Panels" : "Show All Panels";

        foreach (var panel in _panels)
        {
            if (Config.PanelsVisible)
            {
                panel.Show();
                Win32Interop.SendToBottom(panel.Handle);
            }
            else
            {
                panel.Hide();
            }
        }

        if (!Config.PanelsVisible)
        {
            _isPeekMode = false;
        }
        ConfigManager.Save(Config);
    }

    private void RestoreSavedLayout()
    {
        var (reloaded, _) = ConfigManager.LoadOrInitialize();
        Config = reloaded;

        foreach (var panel in _panels)
        {
            var match = Config.Panels.FirstOrDefault(p => p.Id == panel.PanelId);
            if (match != null)
            {
                panel.Config.X = match.X;
                panel.Config.Y = match.Y;
                panel.Config.Width = match.Width;
                panel.Config.Height = match.Height;
                panel.Config.ExpandedHeight = match.ExpandedHeight;
                panel.Config.IsCollapsed = match.IsCollapsed;
                panel.Config.MonitorDeviceName = match.MonitorDeviceName;
                panel.ApplyBackgroundColor(match.BackgroundColor, saveConfig: false);
                panel.ApplySavedBounds();
                panel.RefreshItems();
                if (Config.PanelsVisible)
                {
                    panel.Show();
                    Win32Interop.SendToBottom(panel.Handle);
                }
            }
        }
    }

    private void TogglePeekMode()
    {
        if (_isPeekMode)
        {
            ExitPeekMode();
            return;
        }

        if (_panels.Count == 0) return;

        _isPeekMode = true;
        if (!Config.PanelsVisible)
        {
            Config.PanelsVisible = true;
            _showHideMenuItem.Text = "Hide All Panels";
        }

        foreach (var panel in _panels)
        {
            panel.IsPeekMode = true;
            if (!panel.Visible) panel.Show();
            Win32Interop.BringToPeekTop(panel.Handle);
        }
        _panels[0].Activate();
    }

    public void ExitPeekMode()
    {
        if (!_isPeekMode) return;
        _isPeekMode = false;
        foreach (var panel in _panels)
        {
            panel.IsPeekMode = false;
            Win32Interop.SendToBottom(panel.Handle);
        }
    }

    private void ReturnAllIconsToDesktopInteractive()
    {
        using var confirm = new DarkConfirmDialog(
            "Return All Icons to Desktop",
            "Move every shortcut and file from all ElegantDeskPanellite panels back to your Windows Desktop?",
            "Return All");

        if (confirm.ShowDialog() != DialogResult.OK) return;

        string prevJson = ConfigManager.SerializeConfig(Config);
        var (moved, fileOps) = ConfigManager.ReturnAllPanelsToDesktop(Config);
        if (moved > 0)
        {
            RecordUndo($"Return All to Desktop ({moved} items)", prevJson, fileOps);
        }
        foreach (var panel in _panels)
        {
            panel.RefreshItems();
        }
        _trayIcon.ShowBalloonTip(3500, "ElegantDeskPanellite", $"Returned {moved} item{(moved == 1 ? "" : "s")} to Desktop.", ToolTipIcon.Info);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_panels.Count == 0) return;
        try
        {
            _panels[0].BeginInvoke(new Action(() =>
            {
                foreach (var panel in _panels)
                {
                    panel.ApplySavedBounds();
                    if (!_isPeekMode && panel.Visible)
                    {
                        Win32Interop.SendToBottom(panel.Handle);
                    }
                }
                ConfigManager.Save(Config);
            }));
        }
        catch { }
    }

    private void EnsureStartupDefaultEnabled()
    {
        if (Config.StartWithWindows == false) return;
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;

            using var key = Registry.CurrentUser.OpenSubKey(RunRegKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunRegKeyPath, writable: true);
            key?.SetValue(RunValueName, $"\"{exePath}\"");

            if (Config.StartWithWindows != true)
            {
                Config.StartWithWindows = true;
                ConfigManager.Save(Config);
            }
        }
        catch { }
    }

    private static bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegKeyPath, writable: false);
            return key?.GetValue(RunValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    private void ToggleStartup()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunRegKeyPath, writable: true);
            if (key == null) return;

            if (IsStartupEnabled())
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
                _startupMenuItem.Checked = false;
                Config.StartWithWindows = false;
                ConfigManager.Save(Config);
            }
            else
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(RunValueName, $"\"{exePath}\"");
                    _startupMenuItem.Checked = true;
                    Config.StartWithWindows = true;
                    ConfigManager.Save(Config);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not update Windows startup setting:\n{ex.Message}", "ElegantDeskPanellite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(0x18, 0x18, 0x18));
        using var borderPen = new Pen(Color.FromArgb(0x55, 0x55, 0x55), 1.5f);
        using var tileBrush = new SolidBrush(Color.FromArgb(0xE2, 0xE2, 0xE2));
        using var accentBrush = new SolidBrush(Color.FromArgb(0x88, 0xB4, 0xFF));

        using var bgPath = ThemeResources.CreateRoundedRectPath(new Rectangle(1, 1, 29, 29), 6);
        g.FillPath(bgBrush, bgPath);
        g.DrawPath(borderPen, bgPath);

        g.FillRectangle(accentBrush, 6, 6, 9, 9);
        g.FillRectangle(tileBrush, 17, 6, 9, 9);
        g.FillRectangle(tileBrush, 6, 17, 9, 9);
        g.FillRectangle(tileBrush, 17, 17, 9, 9);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(hIcon);
            return (Icon)tmp.Clone();
        }
        finally
        {
            Win32Interop.DestroyIcon(hIcon);
        }
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        if (_desktopWatcher != null)
        {
            _desktopWatcher.EnableRaisingEvents = false;
            _desktopWatcher.Dispose();
        }
        _desktopDebounceTimer.Dispose();

        foreach (var panel in _panels.ToList())
        {
            panel.Close();
            panel.Dispose();
        }
        _panels.Clear();

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();
        _trayGlyph.Dispose();

        base.ExitThreadCore();
    }
}
