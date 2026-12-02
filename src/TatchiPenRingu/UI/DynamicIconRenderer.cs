using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.UI;

/// <summary>
/// Two-layer runtime vector renderer for the Concept B TatchiPen Ringu app icon:
///   Layer 1 (Neutral Base): theme-adaptive deep charcoal squircle, 7 matte slate-gray ring segments,
///                           and a centered 45°-rotated white/slate digital stylus.
///   Layer 2 (Dynamic Accent): the top-right ring arc segment dynamically recolored to the user's
///                             selected Accent Color from the Color Wheel.
/// Properly frees every intermediate Win32 HICON handle via DestroyIcon to guarantee zero handle leaks.
/// </summary>
public static class DynamicIconRenderer
{
    public const string DefaultAccentHex = "#4C9AFF";

    /// <summary>
    /// Renders Concept B at the requested pixel size into a 32-bit ARGB GDI+ Bitmap.
    /// Caller owns and must dispose the returned Bitmap.
    /// </summary>
    public static Bitmap RenderGdiBitmap(
        string? accentHex,
        bool isLightTheme,
        int size = 64,
        bool showLockBadge = false,
        bool showPausedBadge = false)
    {
        size = Math.Clamp(size, 16, 512);
        var accent = ParseDrawingColor(accentHex, System.Drawing.Color.FromArgb(0x4C, 0x9A, 0xFF));

        // Supersample 2x for small sizes (16–64px) so rounded arcs and diagonal stylus stay razor-sharp
        int renderSize = size <= 64 ? size * 4 : size * 2;
        using var hiRes = RenderVectorCore(renderSize, accent, isLightTheme, showLockBadge, showPausedBadge);

        var output = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(output))
        {
            g.Clear(System.Drawing.Color.Transparent);
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var ia = new ImageAttributes();
            ia.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(hiRes, new Rectangle(0, 0, size, size), 0, 0, hiRes.Width, hiRes.Height, GraphicsUnit.Pixel, ia);
        }

        return output;
    }

    /// <summary>
    /// Renders a frozen WPF BitmapSource for Window.Icon (taskbar/titlebar) and in-app header brand icon.
    /// </summary>
    public static BitmapSource RenderWpfBitmapSource(string? accentHex, bool isLightTheme, int size = 128)
    {
        using var bmp = RenderGdiBitmap(accentHex, isLightTheme, size);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;

        var decoder = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource frame = decoder.Frames[0];
        if (frame.CanFreeze) frame.Freeze();
        return frame;
    }

    /// <summary>
    /// Renders a System.Drawing.Icon for the System Tray with strict Win32 DestroyIcon handle cleanup.
    /// Caller owns and must dispose the returned Icon when replacing it.
    /// </summary>
    public static Icon CreateTrayIcon(
        string? accentHex,
        bool isLightTheme,
        bool scrollLocked = false,
        bool paused = false,
        int size = 32)
    {
        int iconSize = Math.Clamp(size, 16, 64);
        using var bmp = RenderGdiBitmap(accentHex, isLightTheme, iconSize, scrollLocked, paused);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var wrapped = Icon.FromHandle(hIcon);
            return (Icon)wrapped.Clone();
        }
        finally
        {
            Win32.DestroyIcon(hIcon);
        }
    }

    private static Bitmap RenderVectorCore(
        int size,
        System.Drawing.Color accent,
        bool isLightTheme,
        bool showLockBadge,
        bool showPausedBadge)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        float s = size / 512f;

        using var g = Graphics.FromImage(bmp);
        g.Clear(System.Drawing.Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // ── Layer 1: Neutral Base Layer (Concept B squircle + neutral ring segments + stylus) ──
        // In Light mode we keep the signature matte charcoal squircle with a hairline slate rim for clean separation
        var squircleFill = isLightTheme
            ? System.Drawing.Color.FromArgb(0x22, 0x25, 0x2D)
            : System.Drawing.Color.FromArgb(0x1E, 0x20, 0x26);
        var neutralRingColor = isLightTheme
            ? System.Drawing.Color.FromArgb(0x45, 0x4C, 0x5B)
            : System.Drawing.Color.FromArgb(0x3A, 0x3F, 0x4B);

        using (var squirclePath = CreateRoundedRect(32f * s, 32f * s, 448f * s, 448f * s, 96f * s))
        using (var bgBrush = new SolidBrush(squircleFill))
        {
            g.FillPath(bgBrush, squirclePath);
            if (isLightTheme)
            {
                using var rimPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(42, 0x0F, 0x17, 0x2A), 6f * s);
                g.DrawPath(rimPen, squirclePath);
            }
        }

        // 8 ring segments: r=140 around (256, 256), stroke-width=34, butt caps
        // Segment 0 (-85°.. -50°, M268.2 116.5 A140 140 0 0 1 346.0 148.8) = Dynamic Accent Layer
        var ringRect = new RectangleF((256f - 140f) * s, (256f - 140f) * s, 280f * s, 280f * s);
        float strokeW = 34f * s;

        using (var neutralPen = new System.Drawing.Pen(neutralRingColor, strokeW) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
        {
            for (int i = 1; i < 8; i++)
            {
                float startAngle = -85f + i * 45f;
                g.DrawArc(neutralPen, ringRect, startAngle, 35f);
            }
        }

        // ── Layer 2: Dynamic Accent Arc Segment ──
        var effectiveAccent = showPausedBadge
            ? System.Drawing.Color.FromArgb(0x94, 0xA3, 0xB8)
            : accent;
        using (var accentPen = new System.Drawing.Pen(effectiveAccent, strokeW) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
        {
            g.DrawArc(accentPen, ringRect, -85f, 35f);
        }

        // ── Layer 1 (cont.): Centered 45°-rotated white/slate digital stylus ──
        var state = g.Save();
        g.TranslateTransform(256f * s, 256f * s);
        g.RotateTransform(45f);
        g.TranslateTransform(-256f * s, -256f * s);

        using (var lightBrush = new SolidBrush(System.Drawing.Color.FromArgb(0xE6, 0xE8, 0xEC)))
        using (var slateBrush = new SolidBrush(System.Drawing.Color.FromArgb(0x8A, 0x90, 0x9C)))
        {
            using (var body = CreateRoundedRect(236f * s, 140f * s, 40f * s, 150f * s, 14f * s))
                g.FillPath(lightBrush, body);

            g.FillRectangle(slateBrush, 236f * s, 280f * s, 40f * s, 8f * s);

            using (var clip = CreateRoundedRect(276f * s, 150f * s, 5f * s, 56f * s, 2.5f * s))
                g.FillPath(slateBrush, clip);

            PointF[] cone =
            [
                new PointF(236f * s, 288f * s),
                new PointF(276f * s, 288f * s),
                new PointF(264f * s, 350f * s),
                new PointF(248f * s, 350f * s)
            ];
            g.FillPolygon(lightBrush, cone);

            using (var tip = CreateRoundedRect(248f * s, 350f * s, 16f * s, 8f * s, 4f * s))
                g.FillPath(slateBrush, tip);
        }

        g.Restore(state);

        // Optional crisp status indicator dot for tray icon only (Lock = Amber, Paused = Slate)
        if (showLockBadge || showPausedBadge)
        {
            float dot = 132f * s;
            float x = 512f * s - dot - 16f * s;
            float y = 512f * s - dot - 16f * s;
            var dotColor = showLockBadge
                ? System.Drawing.Color.FromArgb(255, 245, 158, 11)
                : System.Drawing.Color.FromArgb(255, 148, 163, 184);

            using var rimBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 0x14, 0x16, 0x1B));
            g.FillEllipse(rimBrush, x - 20f * s, y - 20f * s, dot + 40f * s, dot + 40f * s);
            using var dotBrush = new SolidBrush(dotColor);
            g.FillEllipse(dotBrush, x, y, dot, dot);
        }

        return bmp;
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        r = Math.Min(r, Math.Min(w, h) / 2f);
        float d = r * 2f;
        var path = new GraphicsPath();
        if (d <= 0.01f)
        {
            path.AddRectangle(new RectangleF(x, y, w, h));
            return path;
        }
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static System.Drawing.Color ParseDrawingColor(string? hex, System.Drawing.Color fallback)
    {
        try
        {
            string s = (hex ?? "").Trim().TrimStart('#');
            if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                return System.Drawing.Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
        catch { }
        return fallback;
    }
}
