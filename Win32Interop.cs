using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ElegantDeskPanellite;

internal static class Win32Interop
{
    public const int WM_WINDOWPOSCHANGING = 0x0046;
    public const int WM_SYSCOMMAND = 0x0112;
    public const int WM_NCHITTEST = 0x0084;
    public const int WM_MOUSEACTIVATE = 0x0021;

    public const int SC_MINIMIZE = 0xF020;

    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public static readonly IntPtr HWND_TOP = IntPtr.Zero;
    public static readonly IntPtr HWND_BOTTOM = new(1);

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    private const uint SHGFI_SYSICONINDEX = 0x000004000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const int SHIL_EXTRALARGE = 0x2; // 48x48
    private const int ILD_TRANSPARENT = 0x00000001;

    private static readonly Guid IID_IImageList = new("46EB5926-582E-4017-9FDF-E8998DAA0950");

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [ComImport]
    [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
        [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
        [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
        [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
        [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
        [PreserveSig] int Draw(IntPtr pimldp);
        [PreserveSig] int Remove(int i);
        [PreserveSig] int GetIcon(int i, int flags, out IntPtr picon);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("shell32.dll", EntryPoint = "#727")]
    private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

    private static readonly ConcurrentDictionary<string, Bitmap> IconCache = new(StringComparer.OrdinalIgnoreCase);

    public static bool SortDesktopIcons(string sortColumns)
    {
        try
        {
            var shellWinType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));
            if (shellWinType == null) return false;

            object? shellWindows = Activator.CreateInstance(shellWinType);
            if (shellWindows == null) return false;

            object?[] args = { 0, Type.Missing, 8, 0, 1 }; // CSIDL_DESKTOP=0, SWC_DESKTOP=8, SWFO_NEEDDISPATCH=1
            var mod = new ParameterModifier(5);
            mod[3] = true;

            object? desktopDisp = shellWinType.InvokeMember(
                "FindWindowSW",
                BindingFlags.InvokeMethod,
                null,
                shellWindows,
                args,
                new[] { mod },
                null,
                null);

            if (desktopDisp == null) return false;

            object? doc = desktopDisp.GetType().InvokeMember(
                "Document",
                BindingFlags.GetProperty,
                null,
                desktopDisp,
                null);

            if (doc == null) return false;

            doc.GetType().InvokeMember(
                "SortColumns",
                BindingFlags.SetProperty,
                null,
                doc,
                new object?[] { sortColumns });

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void SendToBottom(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static void BringToPeekTop(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
    }

    public static bool SendToRecycleBin(string path)
    {
        try
        {
            var op = new SHFILEOPSTRUCT
            {
                hwnd = IntPtr.Zero,
                wFunc = FO_DELETE,
                pFrom = path + "\0\0",
                pTo = null,
                fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI),
                fAnyOperationsAborted = false,
                hNameMappings = IntPtr.Zero,
                lpszProgressTitle = null
            };
            int res = SHFileOperation(ref op);
            return res == 0 && !op.fAnyOperationsAborted;
        }
        catch
        {
            return false;
        }
    }

    public static Bitmap GetCachedIcon48(string filePath, IconAppearance? appearance = null)
    {
        string iconSource = !string.IsNullOrWhiteSpace(appearance?.CustomIconPath) &&
                            (File.Exists(appearance.CustomIconPath) || Directory.Exists(appearance.CustomIconPath))
            ? appearance.CustomIconPath
            : filePath;

        long ticks = 0;
        bool isDir = false;
        try
        {
            if (Directory.Exists(iconSource))
            {
                isDir = true;
                ticks = Directory.GetLastWriteTimeUtc(iconSource).Ticks;
            }
            else if (File.Exists(iconSource))
            {
                ticks = File.GetLastWriteTimeUtc(iconSource).Ticks;
            }
        }
        catch
        {
            // Ignore metadata read errors
        }

        string sig = appearance?.CacheSignature ?? "||||";
        string key = $"{iconSource}|{ticks}|{sig}";
        if (IconCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        Bitmap baseBmp = ExtractSourceBitmap48(iconSource, isDir);
        Bitmap finalBmp = appearance == null || (string.IsNullOrWhiteSpace(appearance.LogoColor) && string.IsNullOrWhiteSpace(appearance.BgColor))
            ? baseBmp
            : RenderCustomizedIcon48(baseBmp, appearance);

        if (!ReferenceEquals(finalBmp, baseBmp))
        {
            baseBmp.Dispose();
        }

        IconCache[key] = finalBmp;
        return finalBmp;
    }

    private static Bitmap ExtractSourceBitmap48(string iconSource, bool isDir)
    {
        string ext = Path.GetExtension(iconSource);
        if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var img = Image.FromFile(iconSource);
                var bmp = new Bitmap(48, 48, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using var g = Graphics.FromImage(bmp);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(img, 0, 0, 48, 48);
                return bmp;
            }
            catch
            {
                // Fallback to shell extraction
            }
        }

        if (ext.Equals(".ico", StringComparison.OrdinalIgnoreCase) && File.Exists(iconSource))
        {
            try
            {
                using var ico = new Icon(iconSource, 48, 48);
                return RenderIconTo48(ico);
            }
            catch
            {
                // Fallback to shell extraction
            }
        }

        return ExtractIcon48(iconSource, isDir);
    }

    public static Bitmap RenderCustomizedIcon48(Bitmap source, IconAppearance appearance)
    {
        var result = new Bitmap(48, 48, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        bool hasBg = !string.IsNullOrWhiteSpace(appearance.BgColor);
        bool hasLogoTint = !string.IsNullOrWhiteSpace(appearance.LogoColor);
        Color bgCol = hasBg ? ThemeResources.ParseHexColor(appearance.BgColor) : Color.Transparent;
        Color logoCol = hasLogoTint ? ThemeResources.ParseHexColor(appearance.LogoColor) : Color.White;

        using var fg = new Bitmap(48, 48, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (int y = 0; y < 48; y++)
        {
            for (int x = 0; x < 48; x++)
            {
                Color p = source.GetPixel(x, y);
                if (p.A == 0)
                {
                    fg.SetPixel(x, y, Color.Transparent);
                    continue;
                }

                float lum = (0.299f * p.R + 0.587f * p.G + 0.114f * p.B) / 255f;
                int alpha = p.A;

                if (hasBg && appearance.CutoutDarkBg)
                {
                    // Smoothly knock out dark square backgrounds (like OpenCode's dark tile)
                    if (lum < 0.24f)
                    {
                        alpha = 0;
                    }
                    else if (lum < 0.34f)
                    {
                        float t = (lum - 0.24f) / 0.10f;
                        alpha = (int)(p.A * t);
                    }
                }

                if (alpha == 0)
                {
                    fg.SetPixel(x, y, Color.Transparent);
                    continue;
                }

                if (hasLogoTint)
                {
                    if (appearance.TintBrightOnly)
                    {
                        if (lum > 0.24f)
                        {
                            // Preserve highlight/shading while shifting bright logo pixels to chosen LogoColor
                            float strength = Math.Clamp((lum - 0.24f) / 0.36f, 0f, 1f);
                            float shade = Math.Clamp(0.45f + (lum * 0.65f), 0f, 1.15f);
                            int tr = Math.Clamp((int)(logoCol.R * shade), 0, 255);
                            int tg = Math.Clamp((int)(logoCol.G * shade), 0, 255);
                            int tb = Math.Clamp((int)(logoCol.B * shade), 0, 255);
                            int r = (int)(p.R * (1f - strength) + tr * strength);
                            int gVal = (int)(p.G * (1f - strength) + tg * strength);
                            int b = (int)(p.B * (1f - strength) + tb * strength);
                            fg.SetPixel(x, y, Color.FromArgb(alpha, r, gVal, b));
                        }
                        else
                        {
                            fg.SetPixel(x, y, Color.FromArgb(alpha, p.R, p.G, p.B));
                        }
                    }
                    else
                    {
                        float shade = Math.Clamp(0.35f + (lum * 0.75f), 0f, 1.15f);
                        int r = Math.Clamp((int)(logoCol.R * shade), 0, 255);
                        int gVal = Math.Clamp((int)(logoCol.G * shade), 0, 255);
                        int b = Math.Clamp((int)(logoCol.B * shade), 0, 255);
                        fg.SetPixel(x, y, Color.FromArgb(alpha, r, gVal, b));
                    }
                }
                else
                {
                    fg.SetPixel(x, y, Color.FromArgb(alpha, p.R, p.G, p.B));
                }
            }
        }

        using var g = Graphics.FromImage(result);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.Transparent);

        if (hasBg)
        {
            var badgeRect = new Rectangle(2, 2, 43, 43);
            using var path = ThemeResources.CreateRoundedRectPath(badgeRect, 10);
            using var bgBrush = new SolidBrush(bgCol);
            using var bgBorder = new Pen(Color.FromArgb(55, 255, 255, 255), 1f);
            g.FillPath(bgBrush, path);
            g.DrawPath(bgBorder, path);
            g.DrawImage(fg, 4, 4, 40, 40);
        }
        else
        {
            g.DrawImage(fg, 0, 0, 48, 48);
        }

        return result;
    }

    public static void InvalidateIconCache(string filePath)
    {
        string prefix = filePath + "|";
        foreach (var k in IconCache.Keys)
        {
            if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                if (IconCache.TryRemove(k, out var bmp))
                {
                    bmp.Dispose();
                }
            }
        }
    }

    private static Bitmap ExtractIcon48(string filePath, bool isDir)
    {
        IntPtr hIcon = IntPtr.Zero;
        try
        {
            var shfi = new SHFILEINFO();
            uint flags = SHGFI_SYSICONINDEX;
            uint attrs = isDir ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;

            if (!File.Exists(filePath) && !Directory.Exists(filePath))
            {
                flags |= SHGFI_USEFILEATTRIBUTES;
            }

            IntPtr res = SHGetFileInfo(filePath, attrs, ref shfi, (uint)Marshal.SizeOf(shfi), flags);
            if (res != IntPtr.Zero && shfi.iIcon >= 0)
            {
                Guid iid = IID_IImageList;
                if (SHGetImageList(SHIL_EXTRALARGE, ref iid, out var imgList) == 0 && imgList != null)
                {
                    int hr = imgList.GetIcon(shfi.iIcon, ILD_TRANSPARENT, out hIcon);
                    if (hr == 0 && hIcon != IntPtr.Zero)
                    {
                        using var ico = Icon.FromHandle(hIcon);
                        return RenderIconTo48(ico);
                    }
                }
            }
        }
        catch
        {
            // Fallback below
        }
        finally
        {
            if (hIcon != IntPtr.Zero)
            {
                DestroyIcon(hIcon);
            }
        }

        try
        {
            if (File.Exists(filePath))
            {
                using var fallback = Icon.ExtractAssociatedIcon(filePath);
                if (fallback != null)
                {
                    return RenderIconTo48(fallback);
                }
            }
        }
        catch
        {
            // Generic fallback below
        }

        return CreateFallbackBitmap48();
    }

    private static Bitmap RenderIconTo48(Icon ico)
    {
        var bmp = new Bitmap(48, 48, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.Clear(Color.Transparent);
        g.DrawIcon(ico, new Rectangle(0, 0, 48, 48));
        return bmp;
    }

    private static Bitmap CreateFallbackBitmap48()
    {
        var bmp = new Bitmap(48, 48, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var fill = new SolidBrush(Color.FromArgb(62, 62, 66));
        using var border = new Pen(Color.FromArgb(110, 110, 118), 1.5f);
        g.FillRectangle(fill, 8, 6, 32, 36);
        g.DrawRectangle(border, 8, 6, 32, 36);
        return bmp;
    }
}
