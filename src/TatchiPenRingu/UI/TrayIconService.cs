using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using TatchiPenRingu.Core;

namespace TatchiPenRingu.UI;

/// <summary>
/// Concept B dynamically accent-colored system tray icon and accessible context menu.
/// Re-renders the tray icon live whenever Accent Color, Theme, Touch Lock, or Pause state changes
/// while disposing every prior Icon/HICON cleanly (zero handle leaks, zero sound/balloon spam).
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _titleHeader;
    private readonly ToolStripMenuItem _scrollLockItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly DarkTrayMenuRenderer _renderer;
    private Icon? _currentIcon;
    private string _accentHex = DynamicIconRenderer.DefaultAccentHex;
    private bool _isLightTheme;
    private bool _scrollLocked;
    private bool _triggersEnabled = true;
    private bool _disposed;

    public event Action? OpenSettingsRequested;
    public event Action? OpenTesterRequested;
    public event Action? OpenEditorRequested;
    public event Action? OpenDemoCanvasRequested;
    public event Action? TestRingRequested;
    public event Action? ToggleScrollLockRequested;
    public event Action? OpenKeyboardRequested;
    public event Action? ToggleTriggersRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? ExitRequested;

    public TrayIconService(string? initialAccentHex = null, bool initialLightTheme = false)
    {
        _accentHex = string.IsNullOrWhiteSpace(initialAccentHex) ? DynamicIconRenderer.DefaultAccentHex : initialAccentHex;
        _isLightTheme = initialLightTheme;
        _currentIcon = CreateRingIcon(_accentHex, _isLightTheme, scrollLocked: false, paused: false);
        _renderer = new DarkTrayMenuRenderer(DynamicIconRenderer.ParseDrawingColor(_accentHex, Color.FromArgb(0x4C, 0x9A, 0xFF)));

        var menu = new ContextMenuStrip
        {
            Renderer = _renderer,
            BackColor = Color.FromArgb(20, 25, 34),
            ForeColor = Color.FromArgb(244, 247, 252),
            Font = new Font("Segoe UI", 10f, FontStyle.Regular),
            ShowImageMargin = false,
            Padding = new Padding(6, 7, 6, 7)
        };

        _titleHeader = new ToolStripMenuItem($"{AppPaths.AppDisplayName}  v{AppPaths.CurrentVersion}")
        {
            Enabled = false,
            ForeColor = DynamicIconRenderer.ParseDrawingColor(_accentHex, Color.FromArgb(0x4C, 0x9A, 0xFF)),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        menu.Items.Add(_titleHeader);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(MakeItem("Open TatchiPen Ringu Studio", () => OpenSettingsRequested?.Invoke()));
        menu.Items.Add(MakeItem("Interactive Demo / Test Canvas...", () => OpenDemoCanvasRequested?.Invoke()));
        menu.Items.Add(MakeItem("Stylus Trigger & Live Tester...", () => OpenTesterRequested?.Invoke()));
        menu.Items.Add(MakeItem("Visual Ring Editor...", () => OpenEditorRequested?.Invoke()));
        menu.Items.Add(MakeItem("Show Stylus Wheel Now", () => TestRingRequested?.Invoke()));
        menu.Items.Add(new ToolStripSeparator());

        _scrollLockItem = MakeItem("Touch & Scroll Lock: OFF", () => ToggleScrollLockRequested?.Invoke());
        menu.Items.Add(_scrollLockItem);
        menu.Items.Add(MakeItem("Open Compact Floating Keyboard", () => OpenKeyboardRequested?.Invoke()));

        menu.Items.Add(new ToolStripSeparator());
        _pauseItem = MakeItem("Stylus Wheel: Active (Click to Pause)", () => ToggleTriggersRequested?.Invoke());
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

    public void UpdateAccentAndTheme(string? accentHex, bool isLightTheme)
    {
        if (_disposed) return;
        string nextAccent = string.IsNullOrWhiteSpace(accentHex) ? DynamicIconRenderer.DefaultAccentHex : accentHex;
        if (string.Equals(_accentHex, nextAccent, StringComparison.OrdinalIgnoreCase) && _isLightTheme == isLightTheme)
            return;

        _accentHex = nextAccent;
        _isLightTheme = isLightTheme;

        var c = DynamicIconRenderer.ParseDrawingColor(_accentHex, Color.FromArgb(0x4C, 0x9A, 0xFF));
        _renderer.AccentColor = c;
        _titleHeader.ForeColor = c;

        RefreshTrayIcon();
    }

    public void UpdateState(bool scrollLocked, bool triggersEnabled)
    {
        if (_disposed) return;
        _scrollLocked = scrollLocked;
        _triggersEnabled = triggersEnabled;

        _scrollLockItem.Text = scrollLocked ? "Touch & Scroll Lock: ON (Click to Unlock)" : "Touch & Scroll Lock: OFF";
        _scrollLockItem.ForeColor = scrollLocked ? Color.FromArgb(253, 224, 71) : Color.FromArgb(235, 240, 248);

        _pauseItem.Text = triggersEnabled ? "Stylus Wheel: Active (Click to Pause)" : "Stylus Wheel: PAUSED (Click to Resume)";
        _pauseItem.ForeColor = triggersEnabled ? Color.FromArgb(235, 240, 248) : Color.FromArgb(148, 163, 184);

        RefreshTrayIcon();

        string suffix = scrollLocked ? " [Touch Lock ON]" : (!triggersEnabled ? " [Paused]" : "");
        string text = $"{AppPaths.AppDisplayName} v{AppPaths.CurrentVersion}{suffix}";
        _notifyIcon.Text = text.Length <= 63 ? text : text[..63];
    }

    private void RefreshTrayIcon()
    {
        if (_disposed) return;
        var oldIcon = _currentIcon;
        _currentIcon = CreateRingIcon(_accentHex, _isLightTheme, _scrollLocked, paused: !_triggersEnabled);
        _notifyIcon.Icon = _currentIcon;
        oldIcon?.Dispose();
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_disposed) return;
        try { _notifyIcon.ShowBalloonTip(2500, title, message, icon); } catch { }
    }

    public static Icon CreateRingIcon(string? accentHex, bool isLightTheme, bool scrollLocked, bool paused)
    {
        int traySize = Math.Clamp(SystemInformation.SmallIconSize.Width, 16, 64);
        return DynamicIconRenderer.CreateTrayIcon(accentHex, isLightTheme, scrollLocked, paused, Math.Max(32, traySize));
    }

    public static Icon CreateRingIcon(bool scrollLocked, bool paused)
        => CreateRingIcon(DynamicIconRenderer.DefaultAccentHex, isLightTheme: false, scrollLocked, paused);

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
        public Color AccentColor { get; set; }

        public DarkTrayMenuRenderer(Color accent) : base(new DarkColorTable())
        {
            AccentColor = accent;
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

                using var accent = new SolidBrush(AccentColor);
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
                ? AccentColor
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
