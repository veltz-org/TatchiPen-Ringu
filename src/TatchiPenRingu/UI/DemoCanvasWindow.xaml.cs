using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Interop;
using System.Windows.Media;
using TatchiPenRingu.Core;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;
using TatchiPenRingu.Services;

namespace TatchiPenRingu.UI;

/// <summary>
/// Interactive in-app Demo / Test Canvas:
/// Lets users test their radial wheel, wheel styles, nested sub-menus, active-state ON badges,
/// Stay-Open sizes/tools, and real stylus drawing directly inside TatchiPen Ringu without opening Xournal++.
/// </summary>
public partial class DemoCanvasWindow : Window
{
    private readonly AppSettings _settings;
    private readonly XournalState _demoState = new()
    {
        Tool = "pen",
        PenColor = 0x002E99,
        Color = 0x002E99,
        PenSize = "medium",
        PenLineStyle = "plain",
        EraserType = "deleteStroke",
        EraserSize = "medium",
        HighlighterColor = 0xFFFF00,
        HighlighterSize = "thick",
        PageBg = "lined",
        BridgeResponded = true
    };

    private bool _demoLocked;
    public IntPtr Hwnd { get; private set; }
    public XournalState DemoState => _demoState;
    public bool DemoTouchLocked => _demoLocked;

    public event Action<int, int>? OpenDemoWheelRequested;

    public DemoCanvasWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            Hwnd = new WindowInteropHelper(this).Handle;
            ApplyTheme();
        };

        DemoInkCanvas.StrokeCollected += (_, _) => LblCanvasWatermark.Visibility = Visibility.Collapsed;
        ApplyTheme();
        ApplyDemoDrawingAttributes();
        RefreshStateStrip();
    }

    public void ApplyTheme()
    {
        bool isLight = _settings.IsEffectiveAppLightTheme();
        var accent = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
        bool brightAccent = AppSettings.IsBrightHex(_settings.WheelAccentColorHex);
        try { Icon = DynamicIconRenderer.RenderWpfBitmapSource(_settings.WheelAccentColorHex, isLight, 128); } catch { }

        Icon = DynamicIconRenderer.RenderWpfBitmapSource(_settings.WheelAccentColorHex, isLight, 128);

        var bgCanvas = isLight ? Color.FromRgb(243, 246, 251) : Color.FromRgb(11, 15, 23);
        var bgBar = isLight ? Color.FromRgb(255, 255, 255) : Color.FromRgb(18, 25, 38);
        var bgSheet = isLight ? Color.FromRgb(255, 255, 255) : Color.FromRgb(17, 23, 35);
        var border = isLight ? Color.FromRgb(203, 213, 225) : Color.FromRgb(42, 56, 80);
        var txtPrimary = isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(248, 250, 252);
        var txtMuted = isLight ? Color.FromRgb(71, 85, 105) : Color.FromRgb(160, 174, 198);

        RootGrid.Background = new SolidColorBrush(bgCanvas);
        TopBar.Background = new SolidColorBrush(bgBar);
        TopBar.BorderBrush = new SolidColorBrush(border);
        StateBar.Background = new SolidColorBrush(bgCanvas);
        StateBar.BorderBrush = new SolidColorBrush(border);
        FooterBar.Background = new SolidColorBrush(bgBar);
        FooterBar.BorderBrush = new SolidColorBrush(border);
        CanvasFrame.Background = new SolidColorBrush(bgSheet);
        CanvasFrame.BorderBrush = new SolidColorBrush(border);

        LblDemoTitle.Foreground = new SolidColorBrush(txtPrimary);
        LblDemoHint.Foreground = new SolidColorBrush(txtMuted);
        LblCanvasWatermark.Foreground = new SolidColorBrush(txtMuted);
        LblDemoLastAction.Foreground = new SolidColorBrush(txtPrimary);

        StyleBtn(BtnOpenWheelHere, accent, accent, brightAccent ? Color.FromRgb(15, 23, 42) : Colors.White);
        StyleBtn(BtnClearCanvas, bgCanvas, border, txtPrimary);
        StyleBtn(BtnCloseDemo, bgCanvas, border, txtPrimary);

        if (Hwnd != IntPtr.Zero)
        {
            try
            {
                int darkVal = isLight ? 0 : 1;
                Win32.DwmSetWindowAttribute(Hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));
            }
            catch { }
        }

        RefreshStateStrip();
    }

    /// <summary>
    /// Simulates a real Xournal++ action right inside the Demo Canvas so users can test
    /// colors, sizes, Fill, Line Styles, Rulers, Eraser, Undo, and Touch Lock live!
    /// </summary>
    public void ApplySimulatedAction(RingAction action, string label)
    {
        if (action.Kind == RingActionKind.ToggleScrollZoomLock)
        {
            _demoLocked = !_demoLocked;
            LblDemoLastAction.Text = $"Simulated Touch Lock -> {(_demoLocked ? "ON" : "OFF")}";
            RefreshStateStrip();
            return;
        }

        string cmd = action.Command ?? "";
        string arg = action.Arg1 ?? "";

        switch (cmd)
        {
            case "pen":
                _demoState.Tool = "pen";
                _demoState.DrawingType = "";
                break;
            case "pen_color":
                _demoState.Tool = "pen";
                if (TryParseHexInt(arg, out int pc)) { _demoState.PenColor = pc; _demoState.Color = pc; }
                break;
            case "pen_size":
                _demoState.Tool = "pen";
                _demoState.PenSize = NormalizeSizeName(arg);
                break;
            case "pen_line_style":
                _demoState.Tool = "pen";
                _demoState.PenLineStyle = string.IsNullOrWhiteSpace(arg) ? "plain" : arg;
                break;
            case "toggle_pen_fill":
                _demoState.Tool = "pen";
                _demoState.PenFill = !_demoState.PenFill;
                _demoState.FillActive = _demoState.PenFill;
                break;
            case "highlighter":
                _demoState.Tool = "highlighter";
                if (TryParseHexInt(arg, out int hc)) { _demoState.HighlighterColor = hc; _demoState.Color = hc; }
                break;
            case "highlighter_size":
                _demoState.Tool = "highlighter";
                _demoState.HighlighterSize = NormalizeSizeName(arg);
                break;
            case "toggle_highlighter_fill":
                _demoState.Tool = "highlighter";
                _demoState.HighlighterFill = !_demoState.HighlighterFill;
                _demoState.FillActive = _demoState.HighlighterFill;
                break;
            case "eraser":
                _demoState.Tool = "eraser";
                break;
            case "eraser_mode":
                _demoState.Tool = "eraser";
                _demoState.EraserType = arg == "delete_stroke" ? "deleteStroke" : (arg == "standard" ? "default" : arg);
                break;
            case "eraser_size":
                _demoState.Tool = "eraser";
                _demoState.EraserSize = NormalizeSizeName(arg);
                break;
            case "setsquare":
                _demoState.Setsquare = !_demoState.Setsquare;
                break;
            case "compass":
                _demoState.Compass = !_demoState.Compass;
                break;
            case "toggle_grid_snap":
                _demoState.GridSnap = !_demoState.GridSnap;
                break;
            case "toggle_rot_snap":
                _demoState.RotSnap = !_demoState.RotSnap;
                break;
            case "draw_line": ToggleDrawing("line"); break;
            case "draw_rect": ToggleDrawing("rectangle"); break;
            case "draw_ellipse": ToggleDrawing("ellipse"); break;
            case "draw_arrow": ToggleDrawing("arrow"); break;
            case "draw_double_arrow": ToggleDrawing("doubleArrow"); break;
            case "draw_spline": ToggleDrawing("spline"); break;
            case "draw_coords": ToggleDrawing("coordinateSystem"); break;
            case "draw_shape_rec": ToggleDrawing("shapeRecognizer"); break;
            case "undo":
                if (DemoInkCanvas.Strokes.Count > 0)
                    DemoInkCanvas.Strokes.RemoveAt(DemoInkCanvas.Strokes.Count - 1);
                break;
            case "text":
                _demoState.Tool = "text";
                break;
            case "select_rect": _demoState.Tool = "selectRect"; break;
            case "select_lasso": _demoState.Tool = "selectRegion"; break;
            case "select_object": _demoState.Tool = "selectObject"; break;
            case "hand": _demoState.Tool = "hand"; break;
        }

        LblDemoLastAction.Text = $"Demo Action Executed: {label}" + (action.KeepWheelOpen ? "  (Wheel stayed open!)" : "");
        ApplyDemoDrawingAttributes();
        RefreshStateStrip();
    }

    private void ToggleDrawing(string dt)
    {
        _demoState.Tool = "pen";
        _demoState.DrawingType = string.Equals(_demoState.DrawingType, dt, StringComparison.OrdinalIgnoreCase) ? "" : dt;
    }

    private void ApplyDemoDrawingAttributes()
    {
        if (_demoState.Tool == "eraser")
        {
            DemoInkCanvas.EditingMode = _demoState.EraserType == "default"
                ? InkCanvasEditingMode.EraseByPoint
                : InkCanvasEditingMode.EraseByStroke;
            return;
        }

        if (_demoState.Tool is "selectRect" or "selectRegion" or "selectObject")
        {
            DemoInkCanvas.EditingMode = InkCanvasEditingMode.Select;
            return;
        }

        DemoInkCanvas.EditingMode = InkCanvasEditingMode.Ink;
        bool isHl = _demoState.Tool == "highlighter";
        int rgb = isHl ? _demoState.HighlighterColor : _demoState.PenColor;
        var col = Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
        double width = (isHl ? _demoState.HighlighterSize : _demoState.PenSize) switch
        {
            "veryThin" => 1.8,
            "thin" => 3.0,
            "thick" => isHl ? 14.0 : 6.2,
            "veryThick" => isHl ? 22.0 : 10.0,
            _ => isHl ? 10.0 : 4.2
        };

        DemoInkCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = col,
            IsHighlighter = isHl,
            Width = width,
            Height = isHl ? width * 1.4 : width,
            FitToCurve = true
        };
    }

    private void RefreshStateStrip()
    {
        bool isLight = _settings.IsEffectiveAppLightTheme();
        var accent = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
        var idleBg = isLight ? Colors.White : Color.FromRgb(20, 28, 43);
        var idleBorder = isLight ? Color.FromRgb(203, 213, 225) : Color.FromRgb(46, 61, 86);
        var idleFg = isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(236, 242, 250);
        var onBg = ActionRingWindow.BlendColor(idleBg, accent, isLight ? 0.16 : 0.28);

        void PaintChip(Border chip, TextBlock lbl, bool active, Color? customAccent = null)
        {
            var c = customAccent ?? accent;
            chip.Background = new SolidColorBrush(active ? ActionRingWindow.BlendColor(idleBg, c, isLight ? 0.18 : 0.30) : idleBg);
            chip.BorderBrush = new SolidColorBrush(active ? c : idleBorder);
            lbl.Foreground = new SolidColorBrush(idleFg);
        }

        string dtSuffix = string.IsNullOrEmpty(_demoState.DrawingType) ? "" : $" ({_demoState.DrawingType})";
        LblTool.Text = $"Tool: {_demoState.Tool}{dtSuffix}";
        PaintChip(ChipTool, LblTool, active: true);

        int colInt = _demoState.Tool == "highlighter" ? _demoState.HighlighterColor : _demoState.PenColor;
        DotInkColor.Fill = new SolidColorBrush(Color.FromRgb((byte)((colInt >> 16) & 0xFF), (byte)((colInt >> 8) & 0xFF), (byte)(colInt & 0xFF)));
        LblColor.Text = $"Size: {(_demoState.Tool == "eraser" ? _demoState.EraserSize : _demoState.PenSize)} • Line: {_demoState.PenLineStyle}";
        PaintChip(ChipColor, LblColor, active: false);

        bool anyFill = _demoState.PenFill || _demoState.HighlighterFill;
        LblFill.Text = anyFill ? "Fill: ON" : "Fill: OFF";
        PaintChip(ChipFill, LblFill, active: anyFill);

        var rulers = new List<string>();
        if (_demoState.Setsquare) rulers.Add("Set-Square");
        if (_demoState.Compass) rulers.Add("Compass");
        if (_demoState.GridSnap) rulers.Add("GridSnap");
        if (_demoState.RotSnap) rulers.Add("RotSnap");
        LblRulers.Text = rulers.Count > 0 ? $"Active: {string.Join(", ", rulers)}" : "Rulers/Snap: OFF";
        PaintChip(ChipRulers, LblRulers, active: rulers.Count > 0, Color.FromRgb(245, 158, 11));

        LblLock.Text = _demoLocked ? "Touch Lock: ON" : "Touch Lock: OFF";
        PaintChip(ChipLock, LblLock, active: _demoLocked, Color.FromRgb(245, 158, 11));
    }

    private static bool TryParseHexInt(string arg, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(arg)) return false;
        string s = arg.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private static string NormalizeSizeName(string arg) => arg switch
    {
        "very_fine" => "veryThin",
        "fine" => "thin",
        "thick" => "thick",
        "very_thick" => "veryThick",
        _ => "medium"
    };

    private static void StyleBtn(Button btn, Color bg, Color border, Color fg)
    {
        btn.Background = new SolidColorBrush(bg);
        btn.BorderBrush = new SolidColorBrush(border);
        btn.Foreground = new SolidColorBrush(fg);
        btn.BorderThickness = new Thickness(1.2);
    }

    private void OpenWheelHere_Click(object sender, RoutedEventArgs e)
    {
        var center = DemoInkCanvas.PointToScreen(new Point(DemoInkCanvas.ActualWidth / 2.0, DemoInkCanvas.ActualHeight / 2.0));
        OpenDemoWheelRequested?.Invoke((int)Math.Round(center.X), (int)Math.Round(center.Y));
    }

    private void ClearCanvas_Click(object sender, RoutedEventArgs e)
    {
        DemoInkCanvas.Strokes.Clear();
        LblCanvasWatermark.Visibility = Visibility.Visible;
        LblDemoLastAction.Text = "Canvas cleared.";
    }

    private void CloseDemo_Click(object sender, RoutedEventArgs e) => Close();
}
