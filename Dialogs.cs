using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ElegantDeskPanellite;

internal sealed class PanelPalette
{
    public Color BgColor { get; }
    public bool IsLight { get; }
    public SolidBrush BgBrush { get; }
    public SolidBrush TileHoverBrush { get; }
    public SolidBrush TileSelectedBrush { get; }
    public SolidBrush ScrollTrackBrush { get; }
    public SolidBrush ScrollThumbBrush { get; }
    public SolidBrush ScrollThumbHoverBrush { get; }
    public SolidBrush HeaderTextBrush { get; }
    public SolidBrush LabelTextBrush { get; }
    public SolidBrush HeaderBtnNormalBrush { get; }
    public SolidBrush HeaderBtnHoverBrush { get; }
    public SolidBrush HeaderDividerBrush { get; }
    public SolidBrush EmptyHintBrush { get; }
    public SolidBrush DropInsertBrush { get; }

    public Pen BorderPen { get; }
    public Pen ResizeHoverBorderPen { get; }
    public Pen TileSelectedBorderPen { get; }
    public Pen HeaderBtnNormalPen { get; }
    public Pen HeaderBtnHoverPen { get; }

    public PanelPalette(Color bg)
    {
        BgColor = bg;
        int lum = (int)(0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B);
        IsLight = lum >= 145;

        BgBrush = new SolidBrush(bg);

        if (IsLight)
        {
            Color border = Shift(bg, -38);
            Color resizeBorder = Shift(bg, -68);
            Color hover = Shift(bg, -18);
            Color selected = Shift(bg, -30);
            Color selBorder = Shift(bg, -52);
            Color divider = Shift(bg, -20);
            Color track = Shift(bg, -12);
            Color thumb = Shift(bg, -50);
            Color thumbHover = Shift(bg, -75);

            TileHoverBrush = new SolidBrush(hover);
            TileSelectedBrush = new SolidBrush(selected);
            ScrollTrackBrush = new SolidBrush(track);
            ScrollThumbBrush = new SolidBrush(thumb);
            ScrollThumbHoverBrush = new SolidBrush(thumbHover);
            HeaderTextBrush = new SolidBrush(Color.FromArgb(0x18, 0x18, 0x18));
            LabelTextBrush = new SolidBrush(Color.FromArgb(0x22, 0x22, 0x22));
            HeaderBtnNormalBrush = new SolidBrush(Color.FromArgb(0x52, 0x52, 0x52));
            HeaderBtnHoverBrush = new SolidBrush(Color.FromArgb(0x12, 0x12, 0x12));
            HeaderDividerBrush = new SolidBrush(divider);
            EmptyHintBrush = new SolidBrush(Color.FromArgb(0x6E, 0x6E, 0x6E));
            DropInsertBrush = new SolidBrush(Color.FromArgb(0x3A, 0x66, 0xA8));

            BorderPen = new Pen(border, 1f);
            ResizeHoverBorderPen = new Pen(resizeBorder, 1.5f);
            TileSelectedBorderPen = new Pen(selBorder, 1f);
            HeaderBtnNormalPen = new Pen(Color.FromArgb(0x52, 0x52, 0x52), 1.5f);
            HeaderBtnHoverPen = new Pen(Color.FromArgb(0x12, 0x12, 0x12), 1.5f);
        }
        else
        {
            Color border = bg == ThemeResources.PanelBgColor ? ThemeResources.PanelBorderColor : Shift(bg, 22);
            Color resizeBorder = Shift(bg, 56);
            Color hover = Shift(bg, 18);
            Color selected = Shift(bg, 28);
            Color selBorder = Shift(bg, 50);
            Color divider = Shift(bg, 12);
            Color track = Shift(bg, 8);
            Color thumb = Shift(bg, 44);
            Color thumbHover = Shift(bg, 72);

            TileHoverBrush = new SolidBrush(hover);
            TileSelectedBrush = new SolidBrush(selected);
            ScrollTrackBrush = new SolidBrush(track);
            ScrollThumbBrush = new SolidBrush(thumb);
            ScrollThumbHoverBrush = new SolidBrush(thumbHover);
            HeaderTextBrush = new SolidBrush(Color.FromArgb(0xF2, 0xF2, 0xF2));
            LabelTextBrush = new SolidBrush(Color.FromArgb(0xE2, 0xE2, 0xE2));
            HeaderBtnNormalBrush = new SolidBrush(Color.FromArgb(0xB0, 0xB0, 0xB0));
            HeaderBtnHoverBrush = new SolidBrush(Color.FromArgb(0xFF, 0xFF, 0xFF));
            HeaderDividerBrush = new SolidBrush(divider);
            EmptyHintBrush = new SolidBrush(Color.FromArgb(0x88, 0x88, 0x88));
            DropInsertBrush = new SolidBrush(Color.FromArgb(0x88, 0xB4, 0xFF));

            BorderPen = new Pen(border, 1f);
            ResizeHoverBorderPen = new Pen(resizeBorder, 1.5f);
            TileSelectedBorderPen = new Pen(selBorder, 1f);
            HeaderBtnNormalPen = new Pen(Color.FromArgb(0xB0, 0xB0, 0xB0), 1.5f);
            HeaderBtnHoverPen = new Pen(Color.FromArgb(0xFF, 0xFF, 0xFF), 1.5f);
        }
    }

    private static Color Shift(Color c, int delta)
    {
        return Color.FromArgb(
            Math.Clamp(c.R + delta, 0, 255),
            Math.Clamp(c.G + delta, 0, 255),
            Math.Clamp(c.B + delta, 0, 255));
    }
}

internal static class ThemeResources
{
    public static readonly Color PanelBgColor = Color.FromArgb(0x18, 0x18, 0x18);
    public static readonly Color PanelBorderColor = Color.FromArgb(0x2E, 0x2E, 0x2E);
    public static readonly Color ResizeHoverBorderColor = Color.FromArgb(0x52, 0x52, 0x52);
    public static readonly Color HeaderTextColor = Color.FromArgb(0xF2, 0xF2, 0xF2);
    public static readonly Color HeaderButtonNormalColor = Color.FromArgb(0xB0, 0xB0, 0xB0);
    public static readonly Color HeaderButtonHoverColor = Color.FromArgb(0xFF, 0xFF, 0xFF);
    public static readonly Color LabelTextColor = Color.FromArgb(0xE2, 0xE2, 0xE2);
    public static readonly Color TileHoverColor = Color.FromArgb(0x2A, 0x2A, 0x2A);
    public static readonly Color TileSelectedFillColor = Color.FromArgb(0x34, 0x34, 0x34);
    public static readonly Color TileSelectedBorderColor = Color.FromArgb(0x4A, 0x4A, 0x4A);
    public static readonly Color ScrollTrackColor = Color.FromArgb(0x1E, 0x1E, 0x1E);
    public static readonly Color ScrollThumbColor = Color.FromArgb(0x44, 0x44, 0x44);
    public static readonly Color ScrollThumbHoverColor = Color.FromArgb(0x62, 0x62, 0x62);
    public static readonly Color DropInsertLineColor = Color.FromArgb(0x88, 0xB4, 0xFF);
    public static readonly Color DialogInputBgColor = Color.FromArgb(0x22, 0x22, 0x22);
    public static readonly Color DialogButtonBgColor = Color.FromArgb(0x2B, 0x2B, 0x2B);
    public static readonly Color DialogAccentBgColor = Color.FromArgb(0x3A, 0x3A, 0x3A);

    public static readonly SolidBrush PanelBgBrush = new(PanelBgColor);
    public static readonly SolidBrush TileHoverBrush = new(TileHoverColor);
    public static readonly SolidBrush TileSelectedBrush = new(TileSelectedFillColor);
    public static readonly SolidBrush ScrollTrackBrush = new(ScrollTrackColor);
    public static readonly SolidBrush ScrollThumbBrush = new(ScrollThumbColor);
    public static readonly SolidBrush ScrollThumbHoverBrush = new(ScrollThumbHoverColor);
    public static readonly SolidBrush HeaderTextBrush = new(HeaderTextColor);
    public static readonly SolidBrush LabelTextBrush = new(LabelTextColor);
    public static readonly SolidBrush HeaderBtnNormalBrush = new(HeaderButtonNormalColor);
    public static readonly SolidBrush HeaderBtnHoverBrush = new(HeaderButtonHoverColor);
    public static readonly SolidBrush DropInsertBrush = new(DropInsertLineColor);
    public static readonly SolidBrush HeaderDividerBrush = new(Color.FromArgb(0x24, 0x24, 0x24));

    public static readonly Pen PanelBorderPen = new(PanelBorderColor, 1f);
    public static readonly Pen ResizeHoverBorderPen = new(ResizeHoverBorderColor, 1.5f);
    public static readonly Pen TileSelectedBorderPen = new(TileSelectedBorderColor, 1f);
    public static readonly Pen HeaderBtnNormalPen = new(HeaderButtonNormalColor, 1.5f);
    public static readonly Pen HeaderBtnHoverPen = new(HeaderButtonHoverColor, 1.5f);

    public static readonly Font HeaderFont = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font IconLabelFont = new("Segoe UI", 8.5f, FontStyle.Regular);
    public static readonly Font EmptyHintFont = new("Segoe UI", 8.5f, FontStyle.Regular);
    public static readonly SolidBrush EmptyHintBrush = new(Color.FromArgb(0x78, 0x78, 0x78));

    public static readonly StringFormat HeaderTitleFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap
    };

    public static readonly StringFormat IconLabelFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Near,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.LineLimit
    };

    public static readonly StringFormat IconLabelFullFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Near,
        Trimming = StringTrimming.None
    };

    public static readonly StringFormat CenterFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center
    };

    public static readonly DarkMenuRenderer MenuRenderer = new();

    private static readonly ConcurrentDictionary<string, PanelPalette> PaletteCache = new(StringComparer.OrdinalIgnoreCase);

    public static readonly (string Name, string Hex)[] GrayPresets =
    {
        ("Matte Black (Default)", "#181818"),
        ("Charcoal Gray", "#242424"),
        ("Graphite Gray", "#323232"),
        ("Slate Gray", "#424244"),
        ("Medium Ash", "#58585A"),
        ("Silver Mist", "#C8C8C8"),
        ("Soft Fog Gray", "#D8D8D8"),
        ("Warm Stone Pastel", "#E3E0DA"),
        ("Cool Cloud Pastel", "#DCE1E6"),
        ("Light Dove Gray", "#E8E8E8"),
        ("Soft Pearl", "#F2F2F2"),
        ("Pastel Sage Mist", "#DAE3DD"),
        ("Pastel Sky Mist", "#DCE4EB"),
        ("Pastel Warm Sand", "#EAE3D7"),
        ("Pastel Lavender Mist", "#E3DFEA")
    };

    public static string NormalizeHex(string? hex)
    {
        Color c = ParseHexColor(hex);
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    public static Color ParseHexColor(string? hex)
    {
        if (!string.IsNullOrWhiteSpace(hex))
        {
            string s = hex.Trim().TrimStart('#');
            if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            {
                return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            }
        }
        return PanelBgColor;
    }

    public static PanelPalette GetPalette(string? hex)
    {
        string normalized = NormalizeHex(hex);
        return PaletteCache.GetOrAdd(normalized, k => new PanelPalette(ParseHexColor(k)));
    }

    private static readonly ConcurrentDictionary<string, Bitmap> SwatchCache = new(StringComparer.OrdinalIgnoreCase);

    public static Bitmap CreateSwatchBitmap(string hex)
    {
        string normalized = NormalizeHex(hex);
        return SwatchCache.GetOrAdd(normalized, k =>
        {
            Color c = ParseHexColor(k);
            var bmp = new Bitmap(14, 14);
            using var g = Graphics.FromImage(bmp);
            g.Clear(c);
            using var border = new Pen(Color.FromArgb(0x70, 0x70, 0x70), 1f);
            g.DrawRectangle(border, 0, 0, 13, 13);
            return bmp;
        });
    }

    public static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new Rectangle(bounds.X, bounds.Y, d, d);
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - d;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - d;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static ContextMenuStrip CreateDarkContextMenu()
    {
        return new ContextMenuStrip
        {
            Renderer = MenuRenderer,
            ShowImageMargin = false,
            ShowCheckMargin = true,
            BackColor = PanelBgColor,
            ForeColor = HeaderTextColor,
            Font = new Font("Segoe UI", 9f, FontStyle.Regular)
        };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyDarkTitleBar(IntPtr handle)
    {
        try
        {
            int useDark = 1;
            DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignore on unsupported builds
        }
    }
}

internal sealed class DarkColorTable : ProfessionalColorTable
{
    private static readonly Color Bg = Color.FromArgb(0x1E, 0x1E, 0x1E);
    private static readonly Color Hover = Color.FromArgb(0x2E, 0x2E, 0x2E);
    private static readonly Color Border = Color.FromArgb(0x34, 0x34, 0x34);

    public override Color MenuBorder => Border;
    public override Color MenuItemBorder => Hover;
    public override Color MenuItemSelected => Hover;
    public override Color MenuItemSelectedGradientBegin => Hover;
    public override Color MenuItemSelectedGradientEnd => Hover;
    public override Color MenuItemPressedGradientBegin => Hover;
    public override Color MenuItemPressedGradientEnd => Hover;
    public override Color MenuStripGradientBegin => Bg;
    public override Color MenuStripGradientEnd => Bg;
    public override Color ToolStripDropDownBackground => Bg;
    public override Color ImageMarginGradientBegin => Bg;
    public override Color ImageMarginGradientMiddle => Bg;
    public override Color ImageMarginGradientEnd => Bg;
    public override Color SeparatorDark => Border;
    public override Color SeparatorLight => Border;
    public override Color CheckBackground => Color.FromArgb(0x38, 0x38, 0x38);
    public override Color CheckSelectedBackground => Color.FromArgb(0x48, 0x48, 0x48);
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? ThemeResources.HeaderTextColor : Color.FromArgb(0x70, 0x70, 0x70);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = ThemeResources.HeaderButtonNormalColor;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        Rectangle r = e.ImageRectangle;
        using var pen = new Pen(ThemeResources.HeaderTextColor, 1.6f);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, new[]
        {
            new Point(r.Left + 3, r.Top + r.Height / 2),
            new Point(r.Left + r.Width / 2 - 1, r.Bottom - 4),
            new Point(r.Right - 3, r.Top + 4)
        });
    }
}

internal sealed class DarkPromptDialog : Form
{
    private readonly TextBox _input;

    public string InputText => _input.Text.Trim();

    public DarkPromptDialog(string title, string labelText, string initialValue)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(360, 128);
        BackColor = ThemeResources.PanelBgColor;
        ForeColor = ThemeResources.HeaderTextColor;
        Font = new Font("Segoe UI", 9f);

        var lbl = new Label
        {
            Text = labelText,
            Left = 16,
            Top = 14,
            Width = 328,
            Height = 20,
            ForeColor = ThemeResources.LabelTextColor
        };

        _input = new TextBox
        {
            Text = initialValue,
            Left = 16,
            Top = 38,
            Width = 328,
            BackColor = ThemeResources.DialogInputBgColor,
            ForeColor = ThemeResources.HeaderTextColor,
            BorderStyle = BorderStyle.FixedSingle
        };

        var btnOk = CreateDarkButton("OK", 184, 82, DialogResult.OK, isPrimary: true);
        var btnCancel = CreateDarkButton("Cancel", 268, 82, DialogResult.Cancel, isPrimary: false);

        Controls.AddRange(new Control[] { lbl, _input, btnOk, btnCancel });
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeResources.ApplyDarkTitleBar(Handle);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _input.SelectAll();
        _input.Focus();
    }

    internal static Button CreateDarkButton(string text, int left, int top, DialogResult result, bool isPrimary)
    {
        var btn = new Button
        {
            Text = text,
            Left = left,
            Top = top,
            Width = 76,
            Height = 30,
            DialogResult = result,
            FlatStyle = FlatStyle.Flat,
            BackColor = isPrimary ? ThemeResources.DialogAccentBgColor : ThemeResources.DialogButtonBgColor,
            ForeColor = ThemeResources.HeaderTextColor,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = ThemeResources.PanelBorderColor;
        btn.FlatAppearance.BorderSize = 1;
        return btn;
    }
}

internal sealed class AutoSortRulesDialog : Form
{
    private readonly TextBox _keywordsBox;
    private readonly TextBox _extensionsBox;
    private readonly CheckBox _defaultCheck;

    public string NameKeywords => _keywordsBox.Text.Trim();
    public string FileExtensions => _extensionsBox.Text.Trim();
    public bool IsDefaultPanel => _defaultCheck.Checked;

    public AutoSortRulesDialog(PanelConfig panel)
    {
        Text = $"Auto-Sort Rules â€” {panel.Title}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(410, 232);
        BackColor = ThemeResources.PanelBgColor;
        ForeColor = ThemeResources.HeaderTextColor;
        Font = new Font("Segoe UI", 9f);

        var lblKw = new Label
        {
            Text = "Name Keywords (comma-separated, case-insensitive):",
            Left = 16,
            Top = 14,
            Width = 378,
            Height = 20,
            ForeColor = ThemeResources.LabelTextColor
        };

        _keywordsBox = new TextBox
        {
            Text = panel.NameKeywords,
            Left = 16,
            Top = 36,
            Width = 378,
            BackColor = ThemeResources.DialogInputBgColor,
            ForeColor = ThemeResources.HeaderTextColor,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "e.g., opencode, pinka, chrome"
        };

        var lblExt = new Label
        {
            Text = "File Extensions (comma-separated, e.g., .url, .bat, .cmd):",
            Left = 16,
            Top = 74,
            Width = 378,
            Height = 20,
            ForeColor = ThemeResources.LabelTextColor
        };

        _extensionsBox = new TextBox
        {
            Text = panel.FileExtensions,
            Left = 16,
            Top = 96,
            Width = 378,
            BackColor = ThemeResources.DialogInputBgColor,
            ForeColor = ThemeResources.HeaderTextColor,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "e.g., .url, .bat, .cmd"
        };

        _defaultCheck = new CheckBox
        {
            Text = "Set as Default Catch-All Panel (catches unmatched desktop icons)",
            Checked = panel.IsDefault,
            Left = 16,
            Top = 136,
            Width = 378,
            Height = 24,
            ForeColor = ThemeResources.HeaderTextColor,
            BackColor = ThemeResources.PanelBgColor
        };

        var btnSave = DarkPromptDialog.CreateDarkButton("Save", 234, 182, DialogResult.OK, isPrimary: true);
        var btnCancel = DarkPromptDialog.CreateDarkButton("Cancel", 318, 182, DialogResult.Cancel, isPrimary: false);

        Controls.AddRange(new Control[] { lblKw, _keywordsBox, lblExt, _extensionsBox, _defaultCheck, btnSave, btnCancel });
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeResources.ApplyDarkTitleBar(Handle);
    }
}

internal sealed class DarkConfirmDialog : Form
{
    public DarkConfirmDialog(string title, string message, string confirmButtonText = "Confirm")
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(400, 148);
        BackColor = ThemeResources.PanelBgColor;
        ForeColor = ThemeResources.HeaderTextColor;
        Font = new Font("Segoe UI", 9f);

        var lbl = new Label
        {
            Text = message,
            Left = 16,
            Top = 16,
            Width = 368,
            Height = 72,
            ForeColor = ThemeResources.LabelTextColor
        };

        var btnOk = DarkPromptDialog.CreateDarkButton(confirmButtonText, 210, 102, DialogResult.OK, isPrimary: true);
        btnOk.Width = 90;
        var btnCancel = DarkPromptDialog.CreateDarkButton("Cancel", 308, 102, DialogResult.Cancel, isPrimary: false);

        Controls.AddRange(new Control[] { lbl, btnOk, btnCancel });
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeResources.ApplyDarkTitleBar(Handle);
    }
}

internal sealed class GrayShadeDialog : Form
{
    private readonly TrackBar _lightnessSlider;
    private readonly TrackBar _tintSlider;
    private readonly TextBox _hexBox;
    private readonly Panel _previewBox;
    private readonly Label _previewText;
    private bool _updating;

    public string SelectedHex { get; private set; }

    public GrayShadeDialog(string currentHex)
    {
        SelectedHex = ThemeResources.NormalizeHex(currentHex);
        Color initial = ThemeResources.ParseHexColor(SelectedHex);
        int initLum = (initial.R + initial.G + initial.B) / 3;
        int initTint = Math.Clamp((initial.R - initial.B) / 2, -10, 10);

        Text = "Panel Gray Shade";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(380, 260);
        BackColor = ThemeResources.PanelBgColor;
        ForeColor = ThemeResources.HeaderTextColor;
        Font = new Font("Segoe UI", 9f);

        _previewBox = new Panel
        {
            Left = 16,
            Top = 14,
            Width = 348,
            Height = 46,
            BorderStyle = BorderStyle.FixedSingle
        };
        _previewText = new Label
        {
            Text = "PANEL PREVIEW",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        _previewBox.Controls.Add(_previewText);

        var lblLight = new Label
        {
            Text = "Brightness (Dark Gray  \u2194  Very Light Pastel Gray):",
            Left = 16,
            Top = 72,
            Width = 348,
            Height = 18,
            ForeColor = ThemeResources.LabelTextColor
        };
        _lightnessSlider = new TrackBar
        {
            Left = 12,
            Top = 92,
            Width = 356,
            Minimum = 20,
            Maximum = 246,
            TickFrequency = 20,
            Value = Math.Clamp(initLum, 20, 246),
            BackColor = ThemeResources.PanelBgColor
        };

        var lblTint = new Label
        {
            Text = "Neutral Tone (Cool Stone  \u2194  Pure Gray  \u2194  Warm Stone):",
            Left = 16,
            Top = 140,
            Width = 348,
            Height = 18,
            ForeColor = ThemeResources.LabelTextColor
        };
        _tintSlider = new TrackBar
        {
            Left = 12,
            Top = 160,
            Width = 356,
            Minimum = -10,
            Maximum = 10,
            TickFrequency = 5,
            Value = initTint,
            BackColor = ThemeResources.PanelBgColor
        };

        var lblHex = new Label
        {
            Text = "Hex:",
            Left = 16,
            Top = 217,
            Width = 36,
            Height = 22,
            ForeColor = ThemeResources.LabelTextColor
        };
        _hexBox = new TextBox
        {
            Text = SelectedHex,
            Left = 54,
            Top = 214,
            Width = 96,
            BackColor = ThemeResources.DialogInputBgColor,
            ForeColor = ThemeResources.HeaderTextColor,
            BorderStyle = BorderStyle.FixedSingle
        };

        var btnOk = DarkPromptDialog.CreateDarkButton("Apply", 204, 212, DialogResult.OK, isPrimary: true);
        var btnCancel = DarkPromptDialog.CreateDarkButton("Cancel", 288, 212, DialogResult.Cancel, isPrimary: false);

        _lightnessSlider.ValueChanged += (_, _) => UpdateFromSliders();
        _tintSlider.ValueChanged += (_, _) => UpdateFromSliders();
        _hexBox.TextChanged += (_, _) =>
        {
            if (_updating) return;
            string raw = _hexBox.Text.Trim();
            if (raw.TrimStart('#').Length == 6)
            {
                SelectedHex = ThemeResources.NormalizeHex(raw);
                RefreshPreview();
            }
        };

        Controls.AddRange(new Control[]
        {
            _previewBox, lblLight, _lightnessSlider, lblTint, _tintSlider, lblHex, _hexBox, btnOk, btnCancel
        });
        AcceptButton = btnOk;
        CancelButton = btnCancel;
        RefreshPreview();
    }

    private void UpdateFromSliders()
    {
        if (_updating) return;
        _updating = true;
        int baseVal = _lightnessSlider.Value;
        int tint = _tintSlider.Value;
        int r = Math.Clamp(baseVal + tint, 0, 255);
        int g = Math.Clamp(baseVal + (tint > 0 ? tint / 3 : 0), 0, 255);
        int b = Math.Clamp(baseVal - tint, 0, 255);
        SelectedHex = $"#{r:X2}{g:X2}{b:X2}";
        _hexBox.Text = SelectedHex;
        RefreshPreview();
        _updating = false;
    }

    private void RefreshPreview()
    {
        var pal = ThemeResources.GetPalette(SelectedHex);
        _previewBox.BackColor = pal.BgColor;
        _previewText.ForeColor = pal.IsLight ? Color.FromArgb(0x18, 0x18, 0x18) : Color.FromArgb(0xF2, 0xF2, 0xF2);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeResources.ApplyDarkTitleBar(Handle);
    }
}

internal sealed class IconCustomizeDialog : Form
{
    private static readonly string[] LogoSwatches =
    {
        "", "#34D399", "#38BDF8", "#FBBF24", "#FB923C", "#F472B6", "#A78BFA", "#181818", "#F2F2F2"
    };

    private static readonly string[] BgSwatches =
    {
        "", "#181818", "#343434", "#D8D8D8", "#CFE8DC", "#D6E4F0", "#EAE2D6", "#E5DCF0", "#F2DCDC"
    };

    private readonly string _itemFilePath;
    private readonly string _panelBgHex;
    private readonly PictureBox _previewBox;
    private readonly Label _fileLabel;
    private readonly CheckBox _tintBrightCheck;
    private readonly CheckBox _cutoutBgCheck;

    public IconAppearance ResultAppearance { get; private set; }

    public IconCustomizeDialog(string itemDisplayName, string itemFilePath, string panelBgHex, IconAppearance? existing)
    {
        _itemFilePath = itemFilePath;
        _panelBgHex = panelBgHex;
        ResultAppearance = existing?.Clone() ?? new IconAppearance();

        Text = $"Customize Icon \u2014 {itemDisplayName}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(440, 344);
        BackColor = ThemeResources.PanelBgColor;
        ForeColor = ThemeResources.HeaderTextColor;
        Font = new Font("Segoe UI", 9f);

        // Preview Box
        var previewPanel = new Panel
        {
            Left = 16,
            Top = 14,
            Width = 76,
            Height = 76,
            BackColor = ThemeResources.ParseHexColor(_panelBgHex),
            BorderStyle = BorderStyle.FixedSingle
        };
        _previewBox = new PictureBox
        {
            Left = 14,
            Top = 14,
            Width = 48,
            Height = 48,
            SizeMode = PictureBoxSizeMode.Normal,
            BackColor = Color.Transparent
        };
        previewPanel.Controls.Add(_previewBox);

        var lblTitle = new Label
        {
            Text = itemDisplayName,
            Left = 106,
            Top = 16,
            Width = 318,
            Height = 20,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = ThemeResources.HeaderTextColor
        };

        _fileLabel = new Label
        {
            Left = 106,
            Top = 38,
            Width = 318,
            Height = 18,
            ForeColor = ThemeResources.HeaderButtonNormalColor
        };

        var btnBrowse = DarkPromptDialog.CreateDarkButton("Choose Icon...", 106, 60, DialogResult.None, isPrimary: false);
        btnBrowse.Width = 112;
        btnBrowse.Height = 28;
        btnBrowse.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Select Custom Icon or Image",
                Filter = "Icons & Images (*.ico;*.png;*.jpg;*.exe)|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.exe|All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                ResultAppearance.CustomIconPath = ofd.FileName;
                UpdatePreview();
            }
        };

        var btnClearIcon = DarkPromptDialog.CreateDarkButton("Original Icon", 224, 60, DialogResult.None, isPrimary: false);
        btnClearIcon.Width = 102;
        btnClearIcon.Height = 28;
        btnClearIcon.Click += (_, _) =>
        {
            ResultAppearance.CustomIconPath = null;
            UpdatePreview();
        };

        // Section 1: Logo Color
        var lblLogo = new Label
        {
            Text = "Logo / Icon Color:",
            Left = 16,
            Top = 106,
            Width = 220,
            Height = 18,
            ForeColor = ThemeResources.LabelTextColor
        };

        int sx = 16;
        foreach (string hex in LogoSwatches)
        {
            string chosen = hex;
            var btn = CreateSwatchButton(sx, 128, chosen, () =>
            {
                ResultAppearance.LogoColor = string.IsNullOrEmpty(chosen) ? null : chosen;
                UpdatePreview();
            });
            Controls.Add(btn);
            sx += 32;
        }

        var btnPickLogo = DarkPromptDialog.CreateDarkButton("Pick...", 310, 127, DialogResult.None, isPrimary: false);
        btnPickLogo.Width = 62;
        btnPickLogo.Height = 26;
        btnPickLogo.Click += (_, _) =>
        {
            using var cd = new ColorDialog { FullOpen = true };
            if (!string.IsNullOrWhiteSpace(ResultAppearance.LogoColor))
            {
                cd.Color = ThemeResources.ParseHexColor(ResultAppearance.LogoColor);
            }
            if (cd.ShowDialog() == DialogResult.OK)
            {
                ResultAppearance.LogoColor = $"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}";
                UpdatePreview();
            }
        };

        _tintBrightCheck = new CheckBox
        {
            Text = "Tint bright logo only (keep dark areas)",
            Checked = ResultAppearance.TintBrightOnly,
            Left = 16,
            Top = 160,
            Width = 380,
            Height = 22,
            ForeColor = ThemeResources.HeaderButtonNormalColor
        };
        _tintBrightCheck.CheckedChanged += (_, _) =>
        {
            ResultAppearance.TintBrightOnly = _tintBrightCheck.Checked;
            UpdatePreview();
        };

        // Section 2: Icon Background Color
        var lblBg = new Label
        {
            Text = "Icon Background Color:",
            Left = 16,
            Top = 194,
            Width = 220,
            Height = 18,
            ForeColor = ThemeResources.LabelTextColor
        };

        _cutoutBgCheck = new CheckBox
        {
            Text = "Replace dark square icon background (recommended for OpenCode)",
            Checked = ResultAppearance.CutoutDarkBg,
            Left = 16,
            Top = 248,
            Width = 410,
            Height = 22,
            ForeColor = ThemeResources.HeaderButtonNormalColor
        };
        _cutoutBgCheck.CheckedChanged += (_, _) =>
        {
            ResultAppearance.CutoutDarkBg = _cutoutBgCheck.Checked;
            UpdatePreview();
        };

        sx = 16;
        foreach (string hex in BgSwatches)
        {
            string chosen = hex;
            var btn = CreateSwatchButton(sx, 216, chosen, () =>
            {
                if (string.IsNullOrEmpty(chosen))
                {
                    ResultAppearance.BgColor = null;
                }
                else
                {
                    bool firstTimeBg = string.IsNullOrWhiteSpace(ResultAppearance.BgColor);
                    ResultAppearance.BgColor = chosen;
                    if (firstTimeBg)
                    {
                        ResultAppearance.CutoutDarkBg = true;
                        _cutoutBgCheck.Checked = true;
                    }
                }
                UpdatePreview();
            });
            Controls.Add(btn);
            sx += 32;
        }

        var btnPickBg = DarkPromptDialog.CreateDarkButton("Pick...", 310, 215, DialogResult.None, isPrimary: false);
        btnPickBg.Width = 62;
        btnPickBg.Height = 26;
        btnPickBg.Click += (_, _) =>
        {
            using var cd = new ColorDialog { FullOpen = true };
            if (!string.IsNullOrWhiteSpace(ResultAppearance.BgColor))
            {
                cd.Color = ThemeResources.ParseHexColor(ResultAppearance.BgColor);
            }
            if (cd.ShowDialog() == DialogResult.OK)
            {
                bool firstTimeBg = string.IsNullOrWhiteSpace(ResultAppearance.BgColor);
                ResultAppearance.BgColor = $"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}";
                if (firstTimeBg)
                {
                    ResultAppearance.CutoutDarkBg = true;
                    _cutoutBgCheck.Checked = true;
                }
                UpdatePreview();
            }
        };

        // Footer buttons
        var btnReset = DarkPromptDialog.CreateDarkButton("Reset All", 16, 294, DialogResult.None, isPrimary: false);
        btnReset.Width = 88;
        btnReset.Click += (_, _) =>
        {
            ResultAppearance = new IconAppearance();
            _tintBrightCheck.Checked = true;
            _cutoutBgCheck.Checked = false;
            UpdatePreview();
        };

        var btnSave = DarkPromptDialog.CreateDarkButton("Apply", 264, 294, DialogResult.OK, isPrimary: true);
        var btnCancel = DarkPromptDialog.CreateDarkButton("Cancel", 348, 294, DialogResult.Cancel, isPrimary: false);

        Controls.AddRange(new Control[]
        {
            previewPanel, lblTitle, _fileLabel, btnBrowse, btnClearIcon,
            lblLogo, btnPickLogo, _tintBrightCheck,
            lblBg, btnPickBg, _cutoutBgCheck,
            btnReset, btnSave, btnCancel
        });

        AcceptButton = btnSave;
        CancelButton = btnCancel;
        UpdatePreview();
    }

    private Button CreateSwatchButton(int left, int top, string hex, Action onClick)
    {
        var btn = new Button
        {
            Left = left,
            Top = top,
            Width = 26,
            Height = 24,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Text = string.IsNullOrEmpty(hex) ? "\u00D7" : "",
            BackColor = string.IsNullOrEmpty(hex) ? ThemeResources.DialogButtonBgColor : ThemeResources.ParseHexColor(hex),
            ForeColor = ThemeResources.HeaderTextColor
        };
        btn.FlatAppearance.BorderColor = ThemeResources.PanelBorderColor;
        btn.FlatAppearance.BorderSize = 1;
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void UpdatePreview()
    {
        _fileLabel.Text = string.IsNullOrWhiteSpace(ResultAppearance.CustomIconPath)
            ? "Icon source: Default Windows icon"
            : $"Custom: {System.IO.Path.GetFileName(ResultAppearance.CustomIconPath)}";

        var old = _previewBox.Image;
        Bitmap bmp = Win32Interop.GetCachedIcon48(_itemFilePath, ResultAppearance);
        _previewBox.Image = (Bitmap)bmp.Clone();
        old?.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeResources.ApplyDarkTitleBar(Handle);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _previewBox.Image?.Dispose();
        }
        base.Dispose(disposing);
    }
}
