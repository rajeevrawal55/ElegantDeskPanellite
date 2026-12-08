using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ElegantDeskPanellite;

internal sealed class PanelItem
{
    public string FullPath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Extension { get; init; } = string.Empty;
}

internal sealed class PanelDragPayload
{
    public string SourcePanelId { get; init; } = string.Empty;
    public string SourcePath { get; init; } = string.Empty;
}

internal enum ResizeEdge
{
    None,
    Left,
    Right,
    Top,
    Bottom,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

internal sealed class PanelForm : Form
{
    private const int CornerRadius = 10;
    private const int HeaderHeight = ConfigManager.HeaderHeight;
    private const int GridPadding = 12;
    private const int GridTopOffset = HeaderHeight + 6;
    private const int ResizeHitMargin = 6;
    private const int ScrollBarWidth = 6;

    private readonly PanelConfig _config;
    private readonly AppController _controller;
    private readonly List<PanelItem> _items = new();
    private readonly List<Rectangle> _tileRects = new();
    private int _cachedCols = 1;
    private int _cachedContentHeight;
    private bool _cachedHasScroll;
    private readonly FileSystemWatcher _folderWatcher;
    private readonly System.Windows.Forms.Timer _watcherDebounce;

    private Size _lastRegionSize = Size.Empty;
    private int _scrollOffset;
    private int _hoveredTileIndex = -1;
    private int _selectedTileIndex = -1;
    private bool _hoverCollapseBtn;
    private bool _hoverMenuBtn;
    private bool _hoverScrollThumb;
    private ResizeEdge _hoveredResizeEdge = ResizeEdge.None;

    private bool _isDraggingMove;
    private Point _dragStartScreen;
    private Point _dragStartFormPos;

    private bool _isResizing;
    private ResizeEdge _activeResizeEdge = ResizeEdge.None;
    private Rectangle _resizeStartBounds;

    private bool _isDraggingScrollThumb;
    private int _scrollDragStartY;
    private int _scrollDragStartOffset;

    private int _pressedTileIndex = -1;
    private Point _pressedMousePos;
    private bool _dragStartedFromTile;
    private int _dropInsertIndex = -1;

    public string PanelId => _config.Id;
    public PanelConfig Config => _config;
    public bool IsPeekMode { get; set; }

    public PanelForm(PanelConfig config, AppController controller)
    {
        _config = config;
        _controller = controller;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = ThemeResources.GetPalette(_config.BackgroundColor).BgColor;
        AllowDrop = true;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        Bounds = new Rectangle(_config.X, _config.Y, _config.Width, _config.IsCollapsed ? HeaderHeight : _config.Height);
        UpdateRoundedRegion();

        string folder = ConfigManager.GetPanelFolder(_config.Id);
        Directory.CreateDirectory(folder);

        _watcherDebounce = new System.Windows.Forms.Timer { Interval = 200 };
        _watcherDebounce.Tick += (_, _) =>
        {
            _watcherDebounce.Stop();
            RefreshItems();
        };

        _folderWatcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
        };
        _folderWatcher.Created += OnFolderChanged;
        _folderWatcher.Deleted += OnFolderChanged;
        _folderWatcher.Renamed += OnFolderChanged;
        _folderWatcher.Changed += OnFolderChanged;
        _folderWatcher.EnableRaisingEvents = true;

        RefreshItems();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Win32Interop.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Win32Interop.WM_SYSCOMMAND)
        {
            int cmd = m.WParam.ToInt32() & 0xFFF0;
            if (cmd == Win32Interop.SC_MINIMIZE)
            {
                m.Result = IntPtr.Zero;
                return;
            }
        }
        else if (m.Msg == Win32Interop.WM_WINDOWPOSCHANGING)
        {
            var wp = Marshal.PtrToStructure<Win32Interop.WINDOWPOS>(m.LParam);
            bool modified = false;

            if ((wp.flags & Win32Interop.SWP_NOMOVE) == 0 && (wp.x <= -30000 || wp.y <= -30000))
            {
                wp.flags |= Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE;
                modified = true;
            }

            if (!IsPeekMode)
            {
                if (wp.hwndInsertAfter != Win32Interop.HWND_BOTTOM)
                {
                    wp.hwndInsertAfter = Win32Interop.HWND_BOTTOM;
                    modified = true;
                }
                if ((wp.flags & Win32Interop.SWP_NOZORDER) != 0)
                {
                    wp.flags &= ~Win32Interop.SWP_NOZORDER;
                    modified = true;
                }
            }

            if (modified)
            {
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
        }

        base.WndProc(ref m);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!IsPeekMode)
        {
            Win32Interop.SendToBottom(Handle);
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (IsPeekMode)
        {
            BeginInvoke(new Action(() =>
            {
                if (IsPeekMode && Form.ActiveForm == null)
                {
                    _controller.ExitPeekMode();
                }
            }));
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape && IsPeekMode)
        {
            _controller.ExitPeekMode();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter && _selectedTileIndex >= 0 && _selectedTileIndex < _items.Count)
        {
            LaunchItem(_items[_selectedTileIndex], runAsAdmin: false);
            e.Handled = true;
        }
        else if (e.Control && e.KeyCode == Keys.Z)
        {
            _controller.UndoLastAction();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete && _selectedTileIndex >= 0 && _selectedTileIndex < _items.Count)
        {
            DeleteItemToRecycleBin(_items[_selectedTileIndex]);
            e.Handled = true;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRoundedRegion();
        RecalculateLayout();
        ClampScrollOffset();
        Invalidate();
    }

    private void UpdateRoundedRegion()
    {
        if (Size == _lastRegionSize || Width <= 0 || Height <= 0) return;
        _lastRegionSize = Size;
        using var path = ThemeResources.CreateRoundedRectPath(new Rectangle(0, 0, Width, Height), CornerRadius);
        var oldRegion = Region;
        Region = new Region(path);
        oldRegion?.Dispose();
    }

    private void OnFolderChanged(object sender, FileSystemEventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                _watcherDebounce.Stop();
                _watcherDebounce.Start();
            }));
        }
        catch
        {
            // Ignore during shutdown
        }
    }

    public void RefreshItems()
    {
        string folder = ConfigManager.GetPanelFolder(_config.Id);
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var entries = new List<PanelItem>();
        foreach (string path in Directory.EnumerateFileSystemEntries(folder))
        {
            string fileName = Path.GetFileName(path);
            if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                fileName.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string ext = Path.GetExtension(path);
            string displayName = GetDisplayNameForEntry(fileName, ext);

            entries.Add(new PanelItem
            {
                FullPath = path,
                FileName = fileName,
                DisplayName = displayName,
                Extension = ext
            });
        }

        ApplySortOrder(entries);

        _items.Clear();
        _items.AddRange(entries);

        if (_selectedTileIndex >= _items.Count)
        {
            _selectedTileIndex = _items.Count - 1;
        }
        _hoveredTileIndex = -1;
        RecalculateLayout();
        ClampScrollOffset();
        Invalidate();
    }

    private string GetDisplayNameForEntry(string fileName, string ext)
    {
        if (_config.DisplayNames.TryGetValue(fileName, out string? custom) && !string.IsNullOrWhiteSpace(custom))
        {
            return custom;
        }

        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFileNameWithoutExtension(fileName);
        }

        return fileName;
    }

    private void ApplySortOrder(List<PanelItem> list)
    {
        switch (_config.SortMode)
        {
            case "NameAsc":
                list.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
                break;
            case "FileType":
                list.Sort((a, b) =>
                {
                    int extCmp = string.Compare(a.Extension, b.Extension, StringComparison.OrdinalIgnoreCase);
                    return extCmp != 0 ? extCmp : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });
                break;
            default:
                var orderMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _config.IconOrder.Count; i++)
                {
                    orderMap.TryAdd(_config.IconOrder[i], i);
                }

                list.Sort((a, b) =>
                {
                    bool hasA = orderMap.TryGetValue(a.FileName, out int idxA);
                    bool hasB = orderMap.TryGetValue(b.FileName, out int idxB);
                    if (hasA && hasB) return idxA.CompareTo(idxB);
                    if (hasA) return -1;
                    if (hasB) return 1;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });

                var cleanOrder = list.Select(i => i.FileName).ToList();
                if (!cleanOrder.SequenceEqual(_config.IconOrder, StringComparer.OrdinalIgnoreCase))
                {
                    _config.IconOrder = cleanOrder;
                }
                break;
        }
    }

    public void ApplySavedBounds()
    {
        ConfigManager.ClampPanelBounds(_config);
        Bounds = new Rectangle(
            _config.X,
            _config.Y,
            _config.Width,
            _config.IsCollapsed ? HeaderHeight : _config.ExpandedHeight);
        UpdateRoundedRegion();
        RecalculateLayout();
        ClampScrollOffset();
        Invalidate();
    }

    private (int TileW, int IconSize) GetTileMetrics()
    {
        return _config.CompactMode ? (84, 40) : (114, 48);
    }

    private void RecalculateLayout()
    {
        _tileRects.Clear();
        _cachedContentHeight = 0;
        _cachedHasScroll = false;

        var (tileW, iconSize) = GetTileMetrics();
        int viewportH = Math.Max(0, Height - GridTopOffset - GridPadding);
        int availableWidth = Math.Max(tileW, Width - (GridPadding * 2));
        int cols = Math.Max(1, availableWidth / tileW);

        if (_config.IsCollapsed || _items.Count == 0)
        {
            _cachedCols = cols;
            return;
        }

        using Graphics g = CreateGraphics();
        StringFormat fmt = _config.CompactMode ? ThemeResources.IconLabelFormat : ThemeResources.IconLabelFullFormat;
        int labelMaxW = tileW - 8;
        int maxCompactTextH = (ThemeResources.IconLabelFont.Height * 3) + 2;
        int minTextH = (ThemeResources.IconLabelFont.Height * 2) + 2;

        var itemTextHeights = new int[_items.Count];
        for (int i = 0; i < _items.Count; i++)
        {
            SizeF measured = g.MeasureString(_items[i].DisplayName, ThemeResources.IconLabelFont, labelMaxW, fmt);
            int h = Math.Max(minTextH, (int)Math.Ceiling(measured.Height) + 2);
            if (_config.CompactMode)
            {
                h = Math.Min(h, maxCompactTextH);
            }
            itemTextHeights[i] = h;
        }

        int ComputeRowsAndRects(int colCount, bool buildRects)
        {
            int y = GridTopOffset;
            for (int rStart = 0; rStart < _items.Count; rStart += colCount)
            {
                int rEnd = Math.Min(_items.Count, rStart + colCount);
                int maxTextH = minTextH;
                for (int i = rStart; i < rEnd; i++)
                {
                    if (itemTextHeights[i] > maxTextH) maxTextH = itemTextHeights[i];
                }
                int rowH = 6 + iconSize + 5 + maxTextH + 6;
                if (buildRects)
                {
                    for (int i = rStart; i < rEnd; i++)
                    {
                        int col = i - rStart;
                        _tileRects.Add(new Rectangle(GridPadding + col * tileW, y, tileW, rowH));
                    }
                }
                y += rowH;
            }
            return y - GridTopOffset;
        }

        int totalH = ComputeRowsAndRects(cols, buildRects: false);
        bool hasScroll = totalH > viewportH;
        if (hasScroll)
        {
            int availWithScroll = Math.Max(tileW, Width - (GridPadding * 2) - ScrollBarWidth - 4);
            int colsWithScroll = Math.Max(1, availWithScroll / tileW);
            if (colsWithScroll != cols)
            {
                cols = colsWithScroll;
                totalH = ComputeRowsAndRects(cols, buildRects: false);
                hasScroll = totalH > viewportH;
            }
        }

        ComputeRowsAndRects(cols, buildRects: true);
        _cachedCols = cols;
        _cachedContentHeight = totalH;
        _cachedHasScroll = hasScroll;
    }

    private (int Cols, int ContentHeight, int ViewportHeight, bool HasScrollBar) GetGridMetrics()
    {
        int viewportH = Math.Max(0, Height - GridTopOffset - GridPadding);
        return (_cachedCols, _cachedContentHeight, viewportH, _cachedHasScroll);
    }

    private void ClampScrollOffset()
    {
        if (_config.IsCollapsed)
        {
            _scrollOffset = 0;
            return;
        }

        var (_, contentH, viewportH, _) = GetGridMetrics();
        int maxScroll = Math.Max(0, contentH - viewportH);
        _scrollOffset = Math.Clamp(_scrollOffset, 0, maxScroll);
    }

    private Rectangle GetCollapseButtonRect() => new(Width - 58, 5, 24, 24);
    private Rectangle GetMenuButtonRect() => new(Width - 30, 5, 24, 24);

    private Rectangle GetScrollBarTrackRect()
    {
        var (_, _, viewportH, hasScroll) = GetGridMetrics();
        if (!hasScroll) return Rectangle.Empty;
        return new Rectangle(Width - ScrollBarWidth - 5, GridTopOffset, ScrollBarWidth, Math.Max(20, viewportH));
    }

    private Rectangle GetScrollBarThumbRect()
    {
        var (_, contentH, viewportH, hasScroll) = GetGridMetrics();
        if (!hasScroll || contentH <= 0) return Rectangle.Empty;

        Rectangle track = GetScrollBarTrackRect();
        int thumbH = Math.Max(24, (int)((double)viewportH / contentH * track.Height));
        int maxScroll = Math.Max(1, contentH - viewportH);
        int thumbTravel = Math.Max(0, track.Height - thumbH);
        int thumbY = track.Top + (int)((double)_scrollOffset / maxScroll * thumbTravel);
        return new Rectangle(track.Left, thumbY, track.Width, thumbH);
    }

    private Rectangle GetTileRect(int index)
    {
        if (index < 0 || index >= _tileRects.Count) return Rectangle.Empty;
        Rectangle r = _tileRects[index];
        r.Offset(0, -_scrollOffset);
        return r;
    }

    private int HitTestTile(Point pt)
    {
        if (_config.IsCollapsed || pt.Y < GridTopOffset || pt.Y > Height - GridPadding) return -1;
        var (_, _, _, hasScroll) = GetGridMetrics();
        if (hasScroll && pt.X >= Width - ScrollBarWidth - 8) return -1;

        for (int i = 0; i < _tileRects.Count; i++)
        {
            Rectangle r = GetTileRect(i);
            if (r.Bottom < GridTopOffset || r.Top > Height - GridPadding) continue;
            if (r.Contains(pt)) return i;
        }
        return -1;
    }

    private int HitTestDropInsertIndex(Point pt)
    {
        if (_items.Count == 0) return 0;
        var (cols, _, _, _) = GetGridMetrics();
        var (tileW, _) = GetTileMetrics();

        int absY = pt.Y + _scrollOffset;
        int rowStart = 0;
        for (int i = 0; i < _tileRects.Count; i += cols)
        {
            Rectangle rowRect = _tileRects[i];
            if (absY >= rowRect.Top && absY <= rowRect.Bottom)
            {
                rowStart = i;
                break;
            }
            if (absY > rowRect.Bottom)
            {
                rowStart = i + cols;
            }
        }

        int relX = Math.Max(0, pt.X - GridPadding);
        int col = Math.Clamp((relX + (tileW / 2)) / tileW, 0, cols);
        return Math.Clamp(rowStart + col, 0, _items.Count);
    }

    private ResizeEdge HitTestResizeEdge(Point pt)
    {
        if (_config.IsLocked) return ResizeEdge.None;

        bool left = pt.X <= ResizeHitMargin;
        bool right = pt.X >= Width - ResizeHitMargin;
        bool top = pt.Y <= ResizeHitMargin;
        bool bottom = pt.Y >= Height - ResizeHitMargin;

        if (_config.IsCollapsed)
        {
            if (left) return ResizeEdge.Left;
            if (right) return ResizeEdge.Right;
            return ResizeEdge.None;
        }

        if (top && left) return ResizeEdge.TopLeft;
        if (top && right) return ResizeEdge.TopRight;
        if (bottom && left) return ResizeEdge.BottomLeft;
        if (bottom && right) return ResizeEdge.BottomRight;
        if (left) return ResizeEdge.Left;
        if (right) return ResizeEdge.Right;
        if (top) return ResizeEdge.Top;
        if (bottom) return ResizeEdge.Bottom;
        return ResizeEdge.None;
    }

    private static Cursor CursorForEdge(ResizeEdge edge) => edge switch
    {
        ResizeEdge.Left or ResizeEdge.Right => Cursors.SizeWE,
        ResizeEdge.Top or ResizeEdge.Bottom => Cursors.SizeNS,
        ResizeEdge.TopLeft or ResizeEdge.BottomRight => Cursors.SizeNWSE,
        ResizeEdge.TopRight or ResizeEdge.BottomLeft => Cursors.SizeNESW,
        _ => Cursors.Default
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        PanelPalette pal = ThemeResources.GetPalette(_config.BackgroundColor);

        g.FillRectangle(pal.BgBrush, 0, 0, Width, Height);

        // Header bar
        Rectangle titleRect = new(34, 0, Math.Max(20, Width - 96), HeaderHeight);
        g.DrawString(_config.Title, ThemeResources.HeaderFont, pal.HeaderTextBrush, titleRect, ThemeResources.HeaderTitleFormat);

        DrawHeaderControls(g, pal);

        if (!_config.IsCollapsed)
        {
            g.FillRectangle(pal.HeaderDividerBrush, 10, HeaderHeight, Math.Max(0, Width - 20), 1);

            var (cols, _, viewportH, hasScroll) = GetGridMetrics();
            var (tileW, iconSize) = GetTileMetrics();
            StringFormat labelFmt = _config.CompactMode ? ThemeResources.IconLabelFormat : ThemeResources.IconLabelFullFormat;

            Rectangle clipRect = new(
                GridPadding - 2,
                GridTopOffset,
                Math.Max(1, Width - (GridPadding * 2) - (hasScroll ? ScrollBarWidth + 4 : 0) + 4),
                Math.Max(1, viewportH));

            GraphicsState savedState = g.Save();
            g.SetClip(clipRect);

            if (_items.Count == 0)
            {
                g.DrawString("Drop shortcuts here", ThemeResources.EmptyHintFont, pal.EmptyHintBrush, clipRect, ThemeResources.CenterFormat);
            }
            else
            {
                for (int i = 0; i < _items.Count && i < _tileRects.Count; i++)
                {
                    Rectangle tileRect = GetTileRect(i);
                    if (tileRect.Bottom < clipRect.Top || tileRect.Top > clipRect.Bottom)
                    {
                        continue;
                    }

                    bool isSelected = i == _selectedTileIndex;
                    bool isHovered = i == _hoveredTileIndex;

                    if (isSelected)
                    {
                        Rectangle bgRect = Rectangle.Inflate(tileRect, -2, -2);
                        using var path = ThemeResources.CreateRoundedRectPath(bgRect, 6);
                        g.FillPath(pal.TileSelectedBrush, path);
                        g.DrawPath(pal.TileSelectedBorderPen, path);
                    }
                    else if (isHovered)
                    {
                        Rectangle bgRect = Rectangle.Inflate(tileRect, -2, -2);
                        using var path = ThemeResources.CreateRoundedRectPath(bgRect, 6);
                        g.FillPath(pal.TileHoverBrush, path);
                    }

                    PanelItem item = _items[i];
                    _config.IconAppearances.TryGetValue(item.FileName, out var appearance);
                    Bitmap iconBmp = Win32Interop.GetCachedIcon48(item.FullPath, appearance);
                    int iconX = tileRect.Left + (tileRect.Width - iconSize) / 2;
                    int iconY = tileRect.Top + 6;
                    g.DrawImage(iconBmp, iconX, iconY, iconSize, iconSize);

                    int labelTop = iconY + iconSize + 5;
                    RectangleF labelRect = new(
                        tileRect.Left + 4,
                        labelTop,
                        tileRect.Width - 8,
                        Math.Max(16, tileRect.Bottom - labelTop - 4));

                    g.DrawString(item.DisplayName, ThemeResources.IconLabelFont, pal.LabelTextBrush, labelRect, labelFmt);
                }

                if (_dropInsertIndex >= 0 && _dropInsertIndex <= _items.Count && _tileRects.Count > 0)
                {
                    int targetIdx = _dropInsertIndex;
                    if (targetIdx == _items.Count)
                    {
                        Rectangle prev = GetTileRect(_items.Count - 1);
                        g.FillRectangle(pal.DropInsertBrush, prev.Right - 1, prev.Top + 6, 2, prev.Height - 12);
                    }
                    else
                    {
                        Rectangle targetRect = GetTileRect(targetIdx);
                        g.FillRectangle(pal.DropInsertBrush, targetRect.Left - 1, targetRect.Top + 6, 2, targetRect.Height - 12);
                    }
                }
            }

            g.Restore(savedState);

            if (hasScroll)
            {
                Rectangle track = GetScrollBarTrackRect();
                Rectangle thumb = GetScrollBarThumbRect();
                using var trackPath = ThemeResources.CreateRoundedRectPath(track, 3);
                using var thumbPath = ThemeResources.CreateRoundedRectPath(thumb, 3);
                g.FillPath(pal.ScrollTrackBrush, trackPath);
                g.FillPath(_hoverScrollThumb || _isDraggingScrollThumb ? pal.ScrollThumbHoverBrush : pal.ScrollThumbBrush, thumbPath);
            }
        }

        // Outer 1px border + resize edge hover highlight
        using var borderPath = ThemeResources.CreateRoundedRectPath(new Rectangle(0, 0, Width - 1, Height - 1), CornerRadius);
        g.DrawPath(pal.BorderPen, borderPath);
        DrawResizeHoverHighlight(g, pal);
    }

    private void DrawHeaderControls(Graphics g, PanelPalette pal)
    {
        Rectangle collapseRect = GetCollapseButtonRect();
        Pen collapsePen = _hoverCollapseBtn ? pal.HeaderBtnHoverPen : pal.HeaderBtnNormalPen;
        int cx = collapseRect.Left + collapseRect.Width / 2;
        int cy = collapseRect.Top + collapseRect.Height / 2;

        if (_config.IsCollapsed)
        {
            // Up chevron ^
            g.DrawLines(collapsePen, new[]
            {
                new Point(cx - 4, cy + 2),
                new Point(cx, cy - 2),
                new Point(cx + 4, cy + 2)
            });
        }
        else
        {
            // Down chevron v
            g.DrawLines(collapsePen, new[]
            {
                new Point(cx - 4, cy - 2),
                new Point(cx, cy + 2),
                new Point(cx + 4, cy - 2)
            });
        }

        Rectangle menuRect = GetMenuButtonRect();
        Brush dotBrush = _hoverMenuBtn ? pal.HeaderBtnHoverBrush : pal.HeaderBtnNormalBrush;
        int mx = menuRect.Left + menuRect.Width / 2;
        int my = menuRect.Top + menuRect.Height / 2;
        g.FillEllipse(dotBrush, mx - 6, my - 1.5f, 3, 3);
        g.FillEllipse(dotBrush, mx - 1.5f, my - 1.5f, 3, 3);
        g.FillEllipse(dotBrush, mx + 3, my - 1.5f, 3, 3);
    }

    private void DrawResizeHoverHighlight(Graphics g, PanelPalette pal)
    {
        if (_hoveredResizeEdge == ResizeEdge.None || _config.IsLocked) return;

        Pen p = pal.ResizeHoverBorderPen;
        int pad = CornerRadius;
        switch (_hoveredResizeEdge)
        {
            case ResizeEdge.Left:
                g.DrawLine(p, 0, pad, 0, Height - pad);
                break;
            case ResizeEdge.Right:
                g.DrawLine(p, Width - 1, pad, Width - 1, Height - pad);
                break;
            case ResizeEdge.Top:
                g.DrawLine(p, pad, 0, Width - pad, 0);
                break;
            case ResizeEdge.Bottom:
                g.DrawLine(p, pad, Height - 1, Width - pad, Height - 1);
                break;
            case ResizeEdge.TopLeft:
                g.DrawArc(p, 0, 0, pad * 2, pad * 2, 180, 90);
                break;
            case ResizeEdge.TopRight:
                g.DrawArc(p, Width - 1 - pad * 2, 0, pad * 2, pad * 2, 270, 90);
                break;
            case ResizeEdge.BottomRight:
                g.DrawArc(p, Width - 1 - pad * 2, Height - 1 - pad * 2, pad * 2, pad * 2, 0, 90);
                break;
            case ResizeEdge.BottomLeft:
                g.DrawArc(p, 0, Height - 1 - pad * 2, pad * 2, pad * 2, 90, 90);
                break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_isResizing)
        {
            PerformResize(Cursor.Position);
            return;
        }

        if (_isDraggingMove)
        {
            Point screenNow = Cursor.Position;
            int dx = screenNow.X - _dragStartScreen.X;
            int dy = screenNow.Y - _dragStartScreen.Y;
            int nextX = _dragStartFormPos.X + dx;
            int nextY = _dragStartFormPos.Y + dy;

            if (!ModifierKeys.HasFlag(Keys.Shift))
            {
                nextX = (int)Math.Round(nextX / 8.0) * 8;
                nextY = (int)Math.Round(nextY / 8.0) * 8;
            }

            _config.X = nextX;
            _config.Y = nextY;
            ConfigManager.UpdatePanelMonitor(_config);
            Location = new Point(_config.X, _config.Y);
            return;
        }

        if (_isDraggingScrollThumb)
        {
            var (_, contentH, viewportH, _) = GetGridMetrics();
            Rectangle track = GetScrollBarTrackRect();
            Rectangle thumb = GetScrollBarThumbRect();
            int travel = Math.Max(1, track.Height - thumb.Height);
            int maxScroll = Math.Max(0, contentH - viewportH);
            int deltaY = e.Y - _scrollDragStartY;
            _scrollOffset = Math.Clamp(_scrollDragStartOffset + (int)((double)deltaY / travel * maxScroll), 0, maxScroll);
            Invalidate();
            return;
        }

        if (_pressedTileIndex >= 0 && e.Button == MouseButtons.Left && !_dragStartedFromTile)
        {
            Size dragSize = SystemInformation.DragSize;
            if (Math.Abs(e.X - _pressedMousePos.X) > dragSize.Width / 2 ||
                Math.Abs(e.Y - _pressedMousePos.Y) > dragSize.Height / 2)
            {
                _dragStartedFromTile = true;
                StartTileDrag(_pressedTileIndex);
                _pressedTileIndex = -1;
                return;
            }
        }

        ResizeEdge edge = HitTestResizeEdge(e.Location);
        bool hoverCollapse = GetCollapseButtonRect().Contains(e.Location);
        bool hoverMenu = GetMenuButtonRect().Contains(e.Location);
        bool hoverThumb = GetScrollBarThumbRect().Contains(e.Location);
        int hoverTile = edge == ResizeEdge.None && !hoverCollapse && !hoverMenu ? HitTestTile(e.Location) : -1;

        Cursor = CursorForEdge(edge);

        if (edge != _hoveredResizeEdge ||
            hoverCollapse != _hoverCollapseBtn ||
            hoverMenu != _hoverMenuBtn ||
            hoverThumb != _hoverScrollThumb ||
            hoverTile != _hoveredTileIndex)
        {
            _hoveredResizeEdge = edge;
            _hoverCollapseBtn = hoverCollapse;
            _hoverMenuBtn = hoverMenu;
            _hoverScrollThumb = hoverThumb;
            _hoveredTileIndex = hoverTile;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_isResizing || _isDraggingMove) return;

        bool changed = _hoveredTileIndex != -1 || _hoverCollapseBtn || _hoverMenuBtn || _hoverScrollThumb || _hoveredResizeEdge != ResizeEdge.None;
        _hoveredTileIndex = -1;
        _hoverCollapseBtn = false;
        _hoverMenuBtn = false;
        _hoverScrollThumb = false;
        _hoveredResizeEdge = ResizeEdge.None;
        Cursor = Cursors.Default;
        if (changed) Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button == MouseButtons.Left)
        {
            ResizeEdge edge = HitTestResizeEdge(e.Location);
            if (edge != ResizeEdge.None)
            {
                _isResizing = true;
                _activeResizeEdge = edge;
                _dragStartScreen = Cursor.Position;
                _resizeStartBounds = Bounds;
                Capture = true;
                return;
            }

            if (GetCollapseButtonRect().Contains(e.Location))
            {
                ToggleCollapse();
                return;
            }

            if (GetMenuButtonRect().Contains(e.Location))
            {
                ShowPanelMenu(new Point(GetMenuButtonRect().Left, GetMenuButtonRect().Bottom + 2));
                return;
            }

            Rectangle thumb = GetScrollBarThumbRect();
            if (!thumb.IsEmpty && thumb.Contains(e.Location))
            {
                _isDraggingScrollThumb = true;
                _scrollDragStartY = e.Y;
                _scrollDragStartOffset = _scrollOffset;
                Capture = true;
                return;
            }

            if (e.Y <= HeaderHeight)
            {
                if (e.Clicks == 2)
                {
                    ToggleCollapse();
                    return;
                }

                if (!_config.IsLocked)
                {
                    _isDraggingMove = true;
                    _dragStartScreen = Cursor.Position;
                    _dragStartFormPos = Location;
                    Capture = true;
                }
                return;
            }

            int hitTile = HitTestTile(e.Location);
            _selectedTileIndex = hitTile;
            _pressedTileIndex = hitTile;
            _pressedMousePos = e.Location;
            _dragStartedFromTile = false;
            Invalidate();
        }
        else if (e.Button == MouseButtons.Right)
        {
            int hitTile = HitTestTile(e.Location);
            if (hitTile >= 0)
            {
                _selectedTileIndex = hitTile;
                Invalidate();
                ShowIconContextMenu(_items[hitTile], e.Location);
            }
            else
            {
                ShowPanelMenu(e.Location);
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (_isResizing)
        {
            _isResizing = false;
            _activeResizeEdge = ResizeEdge.None;
            Capture = false;
            ConfigManager.UpdatePanelMonitor(_config);
            ConfigManager.Save(_controller.Config);
            return;
        }

        if (_isDraggingMove)
        {
            _isDraggingMove = false;
            Capture = false;
            ConfigManager.Save(_controller.Config);
            return;
        }

        if (_isDraggingScrollThumb)
        {
            _isDraggingScrollThumb = false;
            Capture = false;
            return;
        }

        if (e.Button == MouseButtons.Left && _pressedTileIndex >= 0 && !_dragStartedFromTile)
        {
            int idx = _pressedTileIndex;
            _pressedTileIndex = -1;
            if (_controller.Config.SingleClickLaunch && idx >= 0 && idx < _items.Count && HitTestTile(e.Location) == idx)
            {
                LaunchItem(_items[idx], runAsAdmin: false);
            }
        }
        else
        {
            _pressedTileIndex = -1;
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (e.Y <= HeaderHeight || _controller.Config.SingleClickLaunch) return;

        int idx = HitTestTile(e.Location);
        if (idx >= 0 && idx < _items.Count)
        {
            LaunchItem(_items[idx], runAsAdmin: false);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_config.IsCollapsed) return;

        var (_, contentH, viewportH, hasScroll) = GetGridMetrics();
        if (!hasScroll) return;

        int maxScroll = Math.Max(0, contentH - viewportH);
        int delta = -(e.Delta / 120) * 36;
        int next = Math.Clamp(_scrollOffset + delta, 0, maxScroll);
        if (next != _scrollOffset)
        {
            _scrollOffset = next;
            Invalidate();
        }
    }

    private void PerformResize(Point currentScreen)
    {
        int dx = currentScreen.X - _dragStartScreen.X;
        int dy = currentScreen.Y - _dragStartScreen.Y;

        int left = _resizeStartBounds.Left;
        int top = _resizeStartBounds.Top;
        int right = _resizeStartBounds.Right;
        int bottom = _resizeStartBounds.Bottom;

        if (_activeResizeEdge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft)
        {
            left = Math.Min(right - ConfigManager.MinPanelWidth, left + dx);
        }
        if (_activeResizeEdge is ResizeEdge.Right or ResizeEdge.TopRight or ResizeEdge.BottomRight)
        {
            right = Math.Max(left + ConfigManager.MinPanelWidth, right + dx);
        }
        if (!_config.IsCollapsed)
        {
            if (_activeResizeEdge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight)
            {
                top = Math.Min(bottom - ConfigManager.MinPanelExpandedHeight, top + dy);
            }
            if (_activeResizeEdge is ResizeEdge.Bottom or ResizeEdge.BottomLeft or ResizeEdge.BottomRight)
            {
                bottom = Math.Max(top + ConfigManager.MinPanelExpandedHeight, bottom + dy);
            }
        }

        _config.X = left;
        _config.Y = top;
        _config.Width = right - left;
        if (!_config.IsCollapsed)
        {
            _config.Height = bottom - top;
            _config.ExpandedHeight = _config.Height;
        }

        Bounds = new Rectangle(_config.X, _config.Y, _config.Width, _config.IsCollapsed ? HeaderHeight : _config.Height);
    }

    private void ToggleCollapse()
    {
        _config.IsCollapsed = !_config.IsCollapsed;
        if (_config.IsCollapsed)
        {
            _config.ExpandedHeight = Math.Max(ConfigManager.MinPanelExpandedHeight, Height);
            _config.Height = HeaderHeight;
            Height = HeaderHeight;
        }
        else
        {
            _config.Height = Math.Max(ConfigManager.MinPanelExpandedHeight, _config.ExpandedHeight);
            Height = _config.Height;
        }
        ConfigManager.Save(_controller.Config);
        RecalculateLayout();
        ClampScrollOffset();
        Invalidate();
    }

    private void StartTileDrag(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        PanelItem item = _items[index];

        var data = new DataObject();
        data.SetData("ElegantDeskPanellite.PanelDrag", new PanelDragPayload
        {
            SourcePanelId = _config.Id,
            SourcePath = item.FullPath
        });
        data.SetData(DataFormats.FileDrop, new[] { item.FullPath });

        DoDragDrop(data, DragDropEffects.Move | DragDropEffects.Copy);

        if (_dropInsertIndex != -1)
        {
            _dropInsertIndex = -1;
            Invalidate();
        }
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        UpdateDragEffect(drgevent);
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        UpdateDragEffect(drgevent);

        if (drgevent.Data?.GetDataPresent("ElegantDeskPanellite.PanelDrag") == true &&
            drgevent.Data.GetData("ElegantDeskPanellite.PanelDrag") is PanelDragPayload payload &&
            payload.SourcePanelId == _config.Id &&
            !_config.IsCollapsed)
        {
            Point localPt = PointToClient(new Point(drgevent.X, drgevent.Y));
            int nextInsert = HitTestDropInsertIndex(localPt);
            if (nextInsert != _dropInsertIndex)
            {
                _dropInsertIndex = nextInsert;
                Invalidate();
            }
        }
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        if (_dropInsertIndex != -1)
        {
            _dropInsertIndex = -1;
            Invalidate();
        }
    }

    private void UpdateDragEffect(DragEventArgs drgevent)
    {
        if (drgevent.Data == null)
        {
            drgevent.Effect = DragDropEffects.None;
            return;
        }

        if (drgevent.Data.GetDataPresent("ElegantDeskPanellite.PanelDrag"))
        {
            drgevent.Effect = DragDropEffects.Move;
            return;
        }

        if (drgevent.Data.GetDataPresent(DataFormats.FileDrop))
        {
            bool ctrlHeld = (drgevent.KeyState & 8) != 0;
            drgevent.Effect = ctrlHeld ? DragDropEffects.Copy : DragDropEffects.Move;
            return;
        }

        drgevent.Effect = DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        int insertIndex = _dropInsertIndex;
        _dropInsertIndex = -1;

        if (drgevent.Data == null) return;

        if (drgevent.Data.GetDataPresent("ElegantDeskPanellite.PanelDrag") &&
            drgevent.Data.GetData("ElegantDeskPanellite.PanelDrag") is PanelDragPayload payload)
        {
            if (payload.SourcePanelId == _config.Id)
            {
                ReorderWithinPanel(payload.SourcePath, insertIndex);
                return;
            }

            string prevJson = ConfigManager.SerializeConfig(_controller.Config);
            string? destPath = MoveEntryIntoThisPanel(payload.SourcePath, copyOnly: false);
            if (destPath != null)
            {
                _controller.TransferIconMetadata(
                    payload.SourcePanelId,
                    Path.GetFileName(payload.SourcePath),
                    _config,
                    Path.GetFileName(destPath));
                ConfigManager.Save(_controller.Config);
                RefreshItems();
                _controller.RecordUndo(
                    $"Move '{Path.GetFileNameWithoutExtension(destPath)}' to {_config.Title}",
                    prevJson,
                    new List<UndoFileOp> { new() { CurrentPath = destPath, OriginalPath = payload.SourcePath, WasCopied = false } });
            }
            _controller.RefreshPanelById(payload.SourcePanelId);
            return;
        }

        if (drgevent.Data.GetDataPresent(DataFormats.FileDrop) &&
            drgevent.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            bool copyOnly = (drgevent.KeyState & 8) != 0;
            string prevJson = ConfigManager.SerializeConfig(_controller.Config);
            var ops = new List<UndoFileOp>();
            foreach (string file in files)
            {
                string? destPath = MoveEntryIntoThisPanel(file, copyOnly);
                if (destPath != null)
                {
                    ops.Add(new UndoFileOp { CurrentPath = destPath, OriginalPath = file, WasCopied = copyOnly });
                }
            }
            if (ops.Count > 0)
            {
                _controller.RecordUndo(
                    $"{(copyOnly ? "Copy" : "Move")} {ops.Count} item{(ops.Count == 1 ? "" : "s")} to {_config.Title}",
                    prevJson,
                    ops);
            }
        }
    }

    private void ReorderWithinPanel(string sourcePath, int targetInsertIndex)
    {
        string fileName = Path.GetFileName(sourcePath);
        int oldIndex = _items.FindIndex(x => x.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        if (oldIndex < 0) return;

        if (targetInsertIndex < 0)
        {
            targetInsertIndex = HitTestDropInsertIndex(PointToClient(Cursor.Position));
        }

        string prevJson = ConfigManager.SerializeConfig(_controller.Config);
        var order = _items.Select(x => x.FileName).ToList();
        order.RemoveAt(oldIndex);
        if (targetInsertIndex > oldIndex) targetInsertIndex--;
        targetInsertIndex = Math.Clamp(targetInsertIndex, 0, order.Count);
        order.Insert(targetInsertIndex, fileName);

        _config.SortMode = "Manual";
        _config.IconOrder = order;
        ConfigManager.Save(_controller.Config);
        _controller.RecordUndo($"Reorder '{_config.Title}'", prevJson, null);
        RefreshItems();
    }

    private string? MoveEntryIntoThisPanel(string sourcePath, bool copyOnly)
    {
        try
        {
            string destFolder = ConfigManager.GetPanelFolder(_config.Id);
            string? movedPath = ConfigManager.MoveOrCopyEntry(sourcePath, destFolder, copyOnly);
            if (movedPath != null)
            {
                string destFile = Path.GetFileName(movedPath);
                if (!_config.IconOrder.Contains(destFile, StringComparer.OrdinalIgnoreCase))
                {
                    _config.IconOrder.Add(destFile);
                }
                ConfigManager.Save(_controller.Config);
                RefreshItems();
                return movedPath;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not add item:\n{ex.Message}", "ElegantDeskPanellite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    private void ShowIconContextMenu(PanelItem item, Point location)
    {
        var menu = ThemeResources.CreateDarkContextMenu();

        var openItem = new ToolStripMenuItem("Open");
        openItem.Click += (_, _) => LaunchItem(item, runAsAdmin: false);
        menu.Items.Add(openItem);

        bool supportsAdmin = item.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                             item.Extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
                             item.Extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
                             item.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase);

        if (supportsAdmin)
        {
            var adminItem = new ToolStripMenuItem("Run as Administrator");
            adminItem.Click += (_, _) => LaunchItem(item, runAsAdmin: true);
            menu.Items.Add(adminItem);
        }

        var locateItem = new ToolStripMenuItem("Open File Location");
        locateItem.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.FullPath}\"") { UseShellExecute = true });
            }
            catch { }
        };
        menu.Items.Add(locateItem);

        var renameItem = new ToolStripMenuItem("Rename Display Name");
        renameItem.Click += (_, _) =>
        {
            using var dlg = new DarkPromptDialog("Rename Display Name", "Display name:", item.DisplayName);
            if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.InputText))
            {
                string prevJson = ConfigManager.SerializeConfig(_controller.Config);
                _config.DisplayNames[item.FileName] = dlg.InputText;
                ConfigManager.Save(_controller.Config);
                _controller.RecordUndo($"Rename '{item.DisplayName}'", prevJson, null);
                RefreshItems();
            }
        };
        menu.Items.Add(renameItem);

        var customizeIconItem = new ToolStripMenuItem("Customize Icon...");
        customizeIconItem.Click += (_, _) =>
        {
            _config.IconAppearances.TryGetValue(item.FileName, out var existingApp);
            using var dlg = new IconCustomizeDialog(item.DisplayName, item.FullPath, _config.BackgroundColor, existingApp);
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                string prevJson = ConfigManager.SerializeConfig(_controller.Config);
                if (dlg.ResultAppearance.IsDefault)
                {
                    _config.IconAppearances.Remove(item.FileName);
                }
                else
                {
                    _config.IconAppearances[item.FileName] = dlg.ResultAppearance;
                }
                ConfigManager.Save(_controller.Config);
                _controller.RecordUndo($"Customize Icon '{item.DisplayName}'", prevJson, null);
                Invalidate();
            }
        };
        menu.Items.Add(customizeIconItem);

        var moveMenu = new ToolStripMenuItem("Move to Panel");
        var otherPanels = _controller.Config.Panels.Where(p => p.Id != _config.Id).ToList();
        if (otherPanels.Count == 0)
        {
            var noneItem = new ToolStripMenuItem("(No other panels)") { Enabled = false };
            moveMenu.DropDownItems.Add(noneItem);
        }
        else
        {
            foreach (var targetPanel in otherPanels)
            {
                var pItem = new ToolStripMenuItem(targetPanel.Title);
                string targetId = targetPanel.Id;
                pItem.Click += (_, _) =>
                {
                    try
                    {
                        string prevJson = ConfigManager.SerializeConfig(_controller.Config);
                        string? moved = ConfigManager.MoveOrCopyEntry(item.FullPath, ConfigManager.GetPanelFolder(targetId), copyOnly: false);
                        if (moved != null)
                        {
                            _config.IconOrder.RemoveAll(x => x.Equals(item.FileName, StringComparison.OrdinalIgnoreCase));
                            string destName = Path.GetFileName(moved);
                            if (_config.DisplayNames.TryGetValue(item.FileName, out string? customName))
                            {
                                _config.DisplayNames.Remove(item.FileName);
                                targetPanel.DisplayNames[destName] = customName;
                            }
                            if (_config.IconAppearances.TryGetValue(item.FileName, out var appOverride))
                            {
                                _config.IconAppearances.Remove(item.FileName);
                                targetPanel.IconAppearances[destName] = appOverride;
                            }
                            ConfigManager.Save(_controller.Config);
                            _controller.RecordUndo(
                                $"Move '{item.DisplayName}' to {targetPanel.Title}",
                                prevJson,
                                new List<UndoFileOp> { new() { CurrentPath = moved, OriginalPath = item.FullPath, WasCopied = false } });
                            RefreshItems();
                            _controller.RefreshPanelById(targetId);
                        }
                    }
                    catch { }
                };
                moveMenu.DropDownItems.Add(pItem);
            }
        }
        menu.Items.Add(moveMenu);

        var returnItem = new ToolStripMenuItem("Return to Desktop");
        returnItem.Click += (_, _) =>
        {
            try
            {
                string prevJson = ConfigManager.SerializeConfig(_controller.Config);
                string? dest = ConfigManager.MoveOrCopyEntry(item.FullPath, ConfigManager.DesktopPath, copyOnly: false);
                if (dest != null)
                {
                    _config.IconOrder.RemoveAll(x => x.Equals(item.FileName, StringComparison.OrdinalIgnoreCase));
                    _config.DisplayNames.Remove(item.FileName);
                    _config.IconAppearances.Remove(item.FileName);
                    ConfigManager.Save(_controller.Config);
                    _controller.RecordUndo(
                        $"Return '{item.DisplayName}' to Desktop",
                        prevJson,
                        new List<UndoFileOp> { new() { CurrentPath = dest, OriginalPath = item.FullPath, WasCopied = false } });
                    RefreshItems();
                }
            }
            catch { }
        };
        menu.Items.Add(returnItem);

        menu.Items.Add(new ToolStripSeparator());

        var deleteItem = new ToolStripMenuItem("Delete");
        deleteItem.Click += (_, _) => DeleteItemToRecycleBin(item);
        menu.Items.Add(deleteItem);

        menu.Closed += (_, _) => BeginInvoke(new Action(() => menu.Dispose()));
        menu.Show(this, location);
    }

    private void ShowPanelMenu(Point location)
    {
        var menu = ThemeResources.CreateDarkContextMenu();

        var renamePanel = new ToolStripMenuItem("Rename Panel");
        renamePanel.Click += (_, _) =>
        {
            using var dlg = new DarkPromptDialog("Rename Panel", "Panel title:", _config.Title);
            if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.InputText))
            {
                string prevJson = ConfigManager.SerializeConfig(_controller.Config);
                _config.Title = dlg.InputText;
                ConfigManager.Save(_controller.Config);
                _controller.RecordUndo($"Rename Panel '{_config.Title}'", prevJson, null);
                Invalidate();
            }
        };
        menu.Items.Add(renamePanel);

        var addFiles = new ToolStripMenuItem("Add Shortcut / File...");
        addFiles.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog
            {
                Title = $"Add Shortcut or File to {_config.Title}",
                Multiselect = true,
                DereferenceLinks = false,
                Filter = "All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                string prevJson = ConfigManager.SerializeConfig(_controller.Config);
                var ops = new List<UndoFileOp>();
                foreach (string file in ofd.FileNames)
                {
                    string? dest = MoveEntryIntoThisPanel(file, copyOnly: true);
                    if (dest != null)
                    {
                        ops.Add(new UndoFileOp { CurrentPath = dest, OriginalPath = file, WasCopied = true });
                    }
                }
                if (ops.Count > 0)
                {
                    _controller.RecordUndo($"Add {ops.Count} item{(ops.Count == 1 ? "" : "s")} to {_config.Title}", prevJson, ops);
                }
            }
        };
        menu.Items.Add(addFiles);

        var sortMenu = new ToolStripMenuItem("Sort Icons");
        AddSortOption(sortMenu, "Manual Order", "Manual");
        AddSortOption(sortMenu, "Name A\u2013Z", "NameAsc");
        AddSortOption(sortMenu, "File Type", "FileType");
        menu.Items.Add(sortMenu);

        var compactItem = new ToolStripMenuItem("Compact Tiles") { Checked = _config.CompactMode };
        compactItem.Click += (_, _) =>
        {
            _config.CompactMode = !_config.CompactMode;
            ConfigManager.Save(_controller.Config);
            RecalculateLayout();
            ClampScrollOffset();
            Invalidate();
        };
        menu.Items.Add(compactItem);

        var colorMenu = new ToolStripMenuItem("Panel Color");
        if (colorMenu.DropDown is ToolStripDropDownMenu colorDropDown)
        {
            colorDropDown.ShowImageMargin = true;
            colorDropDown.ShowCheckMargin = true;
        }
        string currentHex = ThemeResources.NormalizeHex(_config.BackgroundColor);
        foreach (var (name, hex) in ThemeResources.GrayPresets)
        {
            string presetHex = hex;
            var presetItem = new ToolStripMenuItem(name)
            {
                Image = ThemeResources.CreateSwatchBitmap(presetHex),
                Checked = string.Equals(currentHex, presetHex, StringComparison.OrdinalIgnoreCase)
            };
            presetItem.Click += (_, _) => ApplyBackgroundColor(presetHex);
            colorMenu.DropDownItems.Add(presetItem);
        }
        colorMenu.DropDownItems.Add(new ToolStripSeparator());
        var customShadeItem = new ToolStripMenuItem("Custom Gray Shade...");
        customShadeItem.Click += (_, _) =>
        {
            using var dlg = new GrayShadeDialog(_config.BackgroundColor);
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                ApplyBackgroundColor(dlg.SelectedHex);
            }
        };
        colorMenu.DropDownItems.Add(customShadeItem);

        var pickAnyColorItem = new ToolStripMenuItem("Pick Any Color...");
        pickAnyColorItem.Click += (_, _) =>
        {
            using var cd = new ColorDialog
            {
                FullOpen = true,
                Color = ThemeResources.ParseHexColor(_config.BackgroundColor)
            };
            if (cd.ShowDialog() == DialogResult.OK)
            {
                ApplyBackgroundColor($"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}");
            }
        };
        colorMenu.DropDownItems.Add(pickAnyColorItem);

        var applyAllItem = new ToolStripMenuItem("Apply This Color to All Panels");
        applyAllItem.Click += (_, _) => _controller.ApplyColorToAllPanels(_config.BackgroundColor);
        colorMenu.DropDownItems.Add(applyAllItem);

        menu.Items.Add(colorMenu);

        var rulesItem = new ToolStripMenuItem("Auto-Sort Rules...");
        rulesItem.Click += (_, _) =>
        {
            using var dlg = new AutoSortRulesDialog(_config);
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                _config.NameKeywords = dlg.NameKeywords;
                _config.FileExtensions = dlg.FileExtensions;
                if (dlg.IsDefaultPanel)
                {
                    foreach (var p in _controller.Config.Panels)
                    {
                        p.IsDefault = p.Id == _config.Id;
                    }
                }
                else
                {
                    _config.IsDefault = false;
                }
                ConfigManager.Save(_controller.Config);
            }
        };
        menu.Items.Add(rulesItem);

        var lockItem = new ToolStripMenuItem("Lock Position & Size") { Checked = _config.IsLocked };
        lockItem.Click += (_, _) =>
        {
            _config.IsLocked = !_config.IsLocked;
            _hoveredResizeEdge = ResizeEdge.None;
            Cursor = Cursors.Default;
            ConfigManager.Save(_controller.Config);
            Invalidate();
        };
        menu.Items.Add(lockItem);

        menu.Items.Add(new ToolStripSeparator());

        var deletePanel = new ToolStripMenuItem("Delete Panel");
        deletePanel.Click += (_, _) =>
        {
            using var confirm = new DarkConfirmDialog(
                "Delete Panel",
                $"Delete panel \"{_config.Title}\"?\n\nAny shortcuts inside this panel will be safely moved back to your Desktop first.",
                "Delete Panel");
            if (confirm.ShowDialog() == DialogResult.OK)
            {
                _controller.DeletePanel(_config.Id);
            }
        };
        menu.Items.Add(deletePanel);

        menu.Closed += (_, _) => BeginInvoke(new Action(() => menu.Dispose()));
        menu.Show(this, location);
    }

    public void ApplyBackgroundColor(string hex, bool saveConfig = true)
    {
        if (saveConfig)
        {
            string prevJson = ConfigManager.SerializeConfig(_controller.Config);
            _controller.RecordUndo($"Change '{_config.Title}' Color", prevJson, null);
        }
        _config.BackgroundColor = ThemeResources.NormalizeHex(hex);
        BackColor = ThemeResources.GetPalette(_config.BackgroundColor).BgColor;
        if (saveConfig)
        {
            ConfigManager.Save(_controller.Config);
        }
        Invalidate();
    }

    private void AddSortOption(ToolStripMenuItem parent, string label, string mode)
    {
        var item = new ToolStripMenuItem(label) { Checked = _config.SortMode == mode };
        item.Click += (_, _) =>
        {
            string prevJson = ConfigManager.SerializeConfig(_controller.Config);
            _config.SortMode = mode;
            ConfigManager.Save(_controller.Config);
            _controller.RecordUndo($"Sort '{_config.Title}'", prevJson, null);
            RefreshItems();
        };
        parent.DropDownItems.Add(item);
    }

    private void LaunchItem(PanelItem item, bool runAsAdmin)
    {
        try
        {
            var psi = new ProcessStartInfo(item.FullPath)
            {
                UseShellExecute = true
            };
            if (runAsAdmin)
            {
                psi.Verb = "runas";
            }
            Process.Start(psi);

            if (IsPeekMode)
            {
                _controller.ExitPeekMode();
            }
        }
        catch (Exception ex)
        {
            if (ex is not System.ComponentModel.Win32Exception w32 || w32.NativeErrorCode != 1223) // Ignore UAC cancel
            {
                MessageBox.Show($"Could not open \"{item.DisplayName}\":\n{ex.Message}", "ElegantDeskPanellite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void DeleteItemToRecycleBin(PanelItem item)
    {
        if (Win32Interop.SendToRecycleBin(item.FullPath))
        {
            Win32Interop.InvalidateIconCache(item.FullPath);
            _config.IconOrder.RemoveAll(x => x.Equals(item.FileName, StringComparison.OrdinalIgnoreCase));
            _config.DisplayNames.Remove(item.FileName);
            _config.IconAppearances.Remove(item.FileName);
            ConfigManager.Save(_controller.Config);
            RefreshItems();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _folderWatcher.EnableRaisingEvents = false;
            _folderWatcher.Dispose();
            _watcherDebounce.Dispose();
        }
        base.Dispose(disposing);
    }
}
