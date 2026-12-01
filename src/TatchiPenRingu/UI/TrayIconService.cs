using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.UI;

/// <summary>
/// Matte-charcoal &amp; electric-blue system tray icon and accessible context menu matching TatchiPen Ringu's signature Icon Style.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _scrollLockItem;
    private readonly ToolStripMenuItem _pauseItem;
    private Icon? _currentIcon;
    private bool _disposed;

    public event Action? OpenSettingsRequested;
    public event Action? OpenTesterRequested;
    public event Action? OpenEditorRequested;
    public event Action? TestRingRequested;
    public event Action? ToggleScrollLockRequested;
    public event Action? OpenKeyboardRequested;
    public event Action? ToggleTriggersRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _currentIcon = CreateRingIcon(scrollLocked: false, paused: false);

        var menu = new ContextMenuStrip
        {
            Renderer = new DarkTrayMenuRenderer(),
            BackColor = Color.FromArgb(20, 25, 34),
            ForeColor = Color.FromArgb(244, 247, 252),
            Font = new Font("Segoe UI", 10f, FontStyle.Regular),
            ShowImageMargin = false,
            Padding = new Padding(6, 7, 6, 7)
        };

        var titleHeader = new ToolStripMenuItem($"{AppPaths.AppDisplayName}  v{AppPaths.CurrentVersion}")
        {
            Enabled = false,
            ForeColor = Color.FromArgb(88, 178, 255),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        menu.Items.Add(titleHeader);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(MakeItem("Open Settings & Wheel Style", () => OpenSettingsRequested?.Invoke()));
        menu.Items.Add(MakeItem("Stylus Trigger & Live Tester...", () => OpenTesterRequested?.Invoke()));
        menu.Items.Add(MakeItem("Ring & Sub-Menu Editor...", () => OpenEditorRequested?.Invoke()));
        menu.Items.Add(MakeItem("Show Stylus Wheel Now", () => TestRingRequested?.Invoke()));
        menu.Items.Add(new ToolStripSeparator());

        _scrollLockItem = MakeItem("Scroll & Zoom Lock: OFF", () => ToggleScrollLockRequested?.Invoke());
        menu.Items.Add(_scrollLockItem);
        menu.Items.Add(MakeItem("Open Compact Floating Keyboard", () => OpenKeyboardRequested?.Invoke()));

        menu.Items.Add(new ToolStripSeparator());
        _pauseItem = MakeItem("Stylus Triggers: Active (Click to Pause)", () => ToggleTriggersRequested?.Invoke());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(MakeItem("About, Updates & Legal...", () => CheckUpdatesRequested?.Invoke()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MakeItem("Exit TatchiPen Ringu", () => ExitRequested?.Invoke()));

        _notifyIcon = new NotifyIcon
        {
            Icon = _currentIcon,
            Text = $"{AppPaths.AppDisplayName} v{AppPaths.CurrentVersion}",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
    }

    private static ToolStripMenuItem MakeItem(string text, Action onClick)
    {
        var item = new ToolStripMenuItem(text)
        {
            ForeColor = Color.FromArgb(235, 240, 248),
            Padding = new Padding(6, 4, 12, 4)
        };
        item.Click += (_, _) => onClick();
        return item;
    }

    public void UpdateState(bool scrollLocked, bool triggersEnabled)
    {
        if (_disposed) return;

        _scrollLockItem.Text = scrollLocked ? "Scroll & Zoom Lock: ON (Click to Unlock)" : "Scroll & Zoom Lock: OFF";
        _scrollLockItem.ForeColor = scrollLocked ? Color.FromArgb(253, 224, 71) : Color.FromArgb(235, 240, 248);

        _pauseItem.Text = triggersEnabled ? "Triggers: Active (Click to Pause)" : "Triggers: PAUSED (Click to Resume)";
        _pauseItem.ForeColor = triggersEnabled ? Color.FromArgb(235, 240, 248) : Color.FromArgb(148, 163, 184);

        var oldIcon = _currentIcon;
        _currentIcon = CreateRingIcon(scrollLocked, paused: !triggersEnabled);
        _notifyIcon.Icon = _currentIcon;
        oldIcon?.Dispose();

        string suffix = scrollLocked ? " [Scroll Locked]" : (!triggersEnabled ? " [Paused]" : "");
        string text = $"{AppPaths.AppDisplayName} v{AppPaths.CurrentVersion}{suffix}";
        _notifyIcon.Text = text.Length <= 63 ? text : text[..63];
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_disposed) return;
        try { _notifyIcon.ShowBalloonTip(3000, title, message, icon); } catch { }
    }

    public static Icon CreateRingIcon(bool scrollLocked, bool paused)
    {
        try
        {
            var asm = typeof(TrayIconService).Assembly;

            // Default active state: load the native multi-size ICO at exact system tray DPI size
            if (!scrollLocked && !paused)
            {
                using var icoStream = asm.GetManifestResourceStream("TatchiPenRingu.Resources.TatchiPenRingu.ico");
                if (icoStream is not null)
                {
                    using var sized = new Icon(icoStream, SystemInformation.SmallIconSize);
                    return (Icon)sized.Clone();
                }
            }

            // Locked / Paused state: render crisp embedded app PNG + subtle corner status badge
            using var pngStream = asm.GetManifestResourceStream("TatchiPenRingu.Resources.TatchiPenRingu.png");
            if (pngStream is not null)
            {
                int sz = Math.Max(32, SystemInformation.SmallIconSize.Width);
                using var srcImg = Image.FromStream(pngStream);
                using var bmp = new Bitmap(sz, sz, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(srcImg, 0, 0, sz, sz);

                    int dot = Math.Max(9, sz / 3);
                    int pad = 1;
                    int x = sz - dot - pad;
                    int y = sz - dot - pad;
                    Color badgeColor = scrollLocked
                        ? Color.FromArgb(255, 245, 158, 11)   // Amber = Scroll/Zoom Lock ON
                        : Color.FromArgb(255, 148, 163, 184); // Slate = Triggers Paused

                    using var rimBrush = new SolidBrush(Color.FromArgb(255, 13, 17, 24));
                    g.FillEllipse(rimBrush, x - 2, y - 2, dot + 4, dot + 4);
                    using var dotBrush = new SolidBrush(badgeColor);
                    g.FillEllipse(dotBrush, x, y, dot, dot);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using var temp = Icon.FromHandle(hIcon);
                    return (Icon)temp.Clone();
                }
                finally
                {
                    Win32.DestroyIcon(hIcon);
                }
            }
        }
        catch { }

        // Fallback vector icon if embedded resource is unavailable
        using var fallback = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(fallback))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bgBrush = new SolidBrush(Color.FromArgb(248, 18, 23, 33));
            g.FillEllipse(bgBrush, 1, 1, 30, 30);
            Color accent = paused
                ? Color.FromArgb(255, 148, 163, 184)
                : (scrollLocked ? Color.FromArgb(255, 245, 158, 11) : Color.FromArgb(255, 0, 200, 168));
            using var ringPen = new Pen(accent, 2.8f);
            g.DrawEllipse(ringPen, 4, 4, 24, 24);
        }

        IntPtr hFallback = fallback.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hFallback);
            return (Icon)temp.Clone();
        }
        finally
        {
            Win32.DestroyIcon(hFallback);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
    }

    private sealed class DarkTrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkTrayMenuRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(Color.FromArgb(18, 23, 33));
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using var p = new Pen(Color.FromArgb(42, 54, 76), 1f);
            e.Graphics.DrawRectangle(p, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled) return;
            if (e.Item.Selected)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
                using var fill = new SolidBrush(Color.FromArgb(29, 43, 61));
                using var path = RoundedRect(rect, 5);
                e.Graphics.FillPath(fill, path);

                using var accent = new SolidBrush(Color.FromArgb(0, 200, 168));
                e.Graphics.FillRectangle(accent, rect.Left + 1, rect.Top + 4, 3, rect.Height - 8);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Color.FromArgb(35, 46, 65), 1f);
            e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled
                ? Color.FromArgb(94, 234, 212)
                : (e.Item.Selected ? Color.White : e.Item.ForeColor);
            base.OnRenderItemText(e);
        }

        private static GraphicsPath RoundedRect(Rectangle b, int r)
        {
            int d = r * 2;
            var path = new GraphicsPath();
            path.AddArc(b.X, b.Y, d, d, 180, 90);
            path.AddArc(b.Right - d, b.Y, d, d, 270, 90);
            path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
            path.AddArc(b.X, b.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.FromArgb(18, 23, 33);
        public override Color MenuBorder => Color.FromArgb(42, 54, 76);
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Color.FromArgb(29, 43, 61);
        public override Color ImageMarginGradientBegin => Color.FromArgb(18, 23, 33);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(18, 23, 33);
        public override Color ImageMarginGradientEnd => Color.FromArgb(18, 23, 33);
    }
}
