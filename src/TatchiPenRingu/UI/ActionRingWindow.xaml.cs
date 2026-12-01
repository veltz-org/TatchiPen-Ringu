using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using TatchiPenRingu.Core;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;
using TatchiPenRingu.Services;

namespace TatchiPenRingu.UI;

/// <summary>
/// Original TatchiPen Ringu machined radial stylus wheel.
/// - Strictly stylus/pen-only: accepts ONLY native Windows Ink PT_PEN (pointerType == 3) and verified
///   pen-origin pointer messages. Regular mouse movement/clicks and finger touchscreens are 100% ignored.
/// - Original visual architecture echoing the TatchiPen Ringu icon: matte deep-charcoal chassis,
///   precision-cut segmented annular wedges with brushed-silver outer ticks, electric-blue active arcs,
///   high-contrast central live readout dial, and customizable themes &amp; segment styles.
/// - Ultra-smooth 60fps+ spring open/close, hover scale + subtle magnetic pull (ZERO neon glow, ZERO trail),
///   and immutable anchor-based hit-testing so animation never introduces offset or accidental selection.
/// </summary>
public partial class ActionRingWindow : Window
{
    private readonly AppSettings _settings;
    private List<RingMainItem> _items;
    private readonly DispatcherTimer _subRingHoverTimer;
    private readonly List<MainSlotNode> _mainNodes = [];
    private readonly List<SubTileNode> _subNodes = [];
    private readonly List<SubTileNode> _exitingSubNodes = [];
    private readonly Stopwatch _frameClock = new();

    private WheelPalette _palette;
    private Border? _centerHub;
    private Path? _centerCloseGlyph;
    private StackPanel? _centerReadoutPanel;
    private TextBlock? _centerReadoutTitle;
    private TextBlock? _centerReadoutSub;
    private Border? _centerReadoutBar;
    private ScaleTransform _centerHubScale = new(1, 1);
    private TranslateTransform _centerHubPull = new(0, 0);
    private Spring1D _centerScaleSpring = new(1);
    private Spring1D _centerPullXSpring = new(0);
    private Spring1D _centerPullYSpring = new(0);

    private ScaleTransform _ringRootScale = new(1, 1);
    private Spring1D _ringOpenSpring = new(0.68);
    private Spring1D _ringOpacitySpring = new(0.0);

    private int _workLeftPx;
    private int _workTopPx;
    private double _scaleX = 1.0;
    private double _scaleY = 1.0;
    private double _centerX;
    private double _centerY;
    private double _workWidth;
    private double _workHeight;
    private double _activeScale = 1.0;

    private int _openSubParentIndex = -1;
    private int _pendingSubParentIndex = -1;
    private RingHitTester.HitResult _currentHit = new(RingHitTester.HitKind.None, -1);
    private Point _lastPointer;
    private bool _hasPointer;
    private bool _penTipDownOnOverlay;
    private RingHitTester.HitResult _penDownHit = new(RingHitTester.HitKind.None, -1);
    private long _lastNativePenPointerMs;

    private long _openedAtMs;
    private long _lastFrameTicks;
    private bool _isOpen;
    private bool _isClosingAnimation;
    private bool _isRenderingHooked;
    private string _pendingCloseReason = "";
    private bool _scrollZoomLocked;
    private XournalState _xournalState = new();

    public IntPtr Hwnd { get; private set; }
    public Visual RingVisualRoot => RingCanvas;
    public double RingCenterX => _centerX;
    public double RingCenterY => _centerY;
    public event Action<RingAction, string>? ActionSelected;
    public event Action<string>? RingDismissed;

    private sealed class MainSlotNode
    {
        public required int Index;
        public required RingMainItem Item;
        public required UIElement RootVisual;
        public Path? WedgeBody;
        public Path? WedgeOuterTick;
        public Border? TileBorder;
        public required Path IconPath;
        public TextBlock? CompactLabel;
        public required ScaleTransform ScaleTf;
        public required TranslateTransform PullTf;
        public required double AnchorX;
        public required double AnchorY;
        public required Color AccentColor;
        public required bool IsActiveVisual;
        public required bool IsGeminiIcon;
        public Spring1D ScaleSpring = new(1.0);
        public Spring1D PullXSpring = new(0.0);
        public Spring1D PullYSpring = new(0.0);
    }

    private sealed class SubTileNode
    {
        public required int Index;
        public required RingSubItem Item;
        public required Border Visual;
        public required ScaleTransform ScaleTf;
        public required TranslateTransform OffsetTf;
        public required double ParentAnchorX;
        public required double ParentAnchorY;
        public required double AnchorX;
        public required double AnchorY;
        public required Color AccentColor;
        public required bool IsActiveVisual;
        public required double DelaySeconds;
        public double AgeSeconds;
        public Spring1D FanSpring = new(0.0);
        public Spring1D ScaleSpring = new(0.54);
        public Spring1D PullXSpring = new(0.0);
        public Spring1D PullYSpring = new(0.0);
    }

    public ActionRingWindow(AppSettings settings, List<RingMainItem> initialItems)
    {
        InitializeComponent();
        _settings = settings;
        _items = initialItems;
        _palette = _settings.ResolveWheelPalette();

        _subRingHoverTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _subRingHoverTimer.Tick += (_, _) =>
        {
            _subRingHoverTimer.Stop();
            if (_isOpen && !_isClosingAnimation && _pendingSubParentIndex >= 0 && _pendingSubParentIndex < _mainNodes.Count)
            {
                OpenSubRing(_pendingSubParentIndex);
            }
        };

        SourceInitialized += OnSourceInitialized;
    }

    public void UpdateItems(List<RingMainItem> items) => _items = items;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = Win32.GetWindowLong(Hwnd, Win32.GWL_EXSTYLE);
        exStyle |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;
        Win32.SetWindowLong(Hwnd, Win32.GWL_EXSTYLE, exStyle);

        var source = HwndSource.FromHwnd(Hwnd);
        source?.AddHook(WndProc);
    }

    /// <summary>
    /// Native Win32 pointer gate: strictly accepts ONLY Windows Ink PT_PEN (stylus).
    /// All mouse messages (clicks, hover, wheel) and finger touch messages (PT_TOUCH, WM_TOUCH,
    /// touch-promoted mouse messages) are swallowed and completely ignored.
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(Win32.MA_NOACTIVATE);
        }

        // 1. Native Windows Pointer messages: strictly allow PT_PEN (3) ONLY; reject PT_TOUCH (2) & PT_MOUSE (4)
        if (msg is Win32.WM_POINTERENTER or Win32.WM_POINTERUPDATE or Win32.WM_POINTERDOWN
            or Win32.WM_POINTERUP or Win32.WM_POINTERLEAVE or Win32.WM_POINTERCAPTURECHANGED)
        {
            uint pointerId = Win32.GetPointerIdFromWParam(wParam);
            if (!Win32.GetPointerType(pointerId, out int pointerType) || !Win32.IsStrictlyPenPointerType(pointerType))
            {
                // Non-pen pointer (finger touch or mouse) — ignore completely!
                handled = true;
                return IntPtr.Zero;
            }

            if (msg == Win32.WM_POINTERCAPTURECHANGED)
            {
                _penTipDownOnOverlay = false;
                handled = true;
                return IntPtr.Zero;
            }

            if (msg == Win32.WM_POINTERLEAVE)
            {
                handled = true;
                return IntPtr.Zero;
            }

            if (Win32.GetPointerInfo(pointerId, out var pInfo))
            {
                _lastNativePenPointerMs = Environment.TickCount64;
                var pt = ScreenPxToLocalDip(pInfo.ptPixelLocation.X, pInfo.ptPixelLocation.Y);
                switch (msg)
                {
                    case Win32.WM_POINTERENTER:
                    case Win32.WM_POINTERUPDATE:
                        HandleStylusMove(pt);
                        break;
                    case Win32.WM_POINTERDOWN:
                        HandleStylusDown(pt);
                        break;
                    case Win32.WM_POINTERUP:
                        HandleStylusUp(pt);
                        break;
                }
            }

            handled = true;
            return IntPtr.Zero;
        }

        // 2. Reject raw touch/gesture, wheel, right-click, and middle-click unconditionally
        if (msg is Win32.WM_TOUCH or Win32.WM_GESTURE or Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL
            or Win32.WM_RBUTTONDOWN or Win32.WM_RBUTTONUP or Win32.WM_MBUTTONDOWN or Win32.WM_MBUTTONUP)
        {
            handled = true;
            return IntPtr.Zero;
        }

        // 3. Promoted legacy mouse messages: reject real mouse & finger touch; allow pen-signature fallback only
        if (msg is Win32.WM_MOUSEMOVE or Win32.WM_LBUTTONDOWN or Win32.WM_LBUTTONUP)
        {
            IntPtr extra = Win32.GetMessageExtraInfo();
            if (!Win32.IsStrictlyPenMessageExtraInfo(extra))
            {
                // Strictly ignore regular mouse and finger touchscreen promoted messages!
                handled = true;
                return IntPtr.Zero;
            }

            // Deduplicate if native WM_POINTER PT_PEN already processed this packet
            if ((Environment.TickCount64 - _lastNativePenPointerMs) <= 80)
            {
                handled = true;
                return IntPtr.Zero;
            }

            int clientX = unchecked((short)(lParam.ToInt64() & 0xFFFF));
            int clientY = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
            var pt = new Point(clientX / _scaleX, clientY / _scaleY);

            if (msg == Win32.WM_MOUSEMOVE) HandleStylusMove(pt);
            else if (msg == Win32.WM_LBUTTONDOWN) HandleStylusDown(pt);
            else if (msg == Win32.WM_LBUTTONUP) HandleStylusUp(pt);

            handled = true;
            return IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    private Point ScreenPxToLocalDip(int screenX, int screenY)
        => new((screenX - _workLeftPx) / _scaleX, (screenY - _workTopPx) / _scaleY);

    /// <summary>
    /// Smooth 120Hz+ HID pen hover fallback while the wheel is open (strictly HID Pen usage 0x02).
    /// </summary>
    public void UpdateFromHidPenHover(int screenX, int screenY)
    {
        if (!_isOpen || _isClosingAnimation) return;
        if ((Environment.TickCount64 - _lastNativePenPointerMs) <= 45) return;

        var pt = ScreenPxToLocalDip(screenX, screenY);
        HandleStylusMove(pt);
    }

    public void ShowAtScreenPoint(int screenX, int screenY, XournalState state, bool scrollZoomLocked)
    {
        _xournalState = state;
        _scrollZoomLocked = scrollZoomLocked;
        _palette = _settings.ResolveWheelPalette();
        _isOpen = true;
        _isClosingAnimation = false;
        _openedAtMs = Environment.TickCount64;
        _openSubParentIndex = -1;
        _pendingSubParentIndex = -1;
        _currentHit = new(RingHitTester.HitKind.None, -1);
        _penTipDownOnOverlay = false;
        _subRingHoverTimer.Stop();
        _subRingHoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.SubRingHoverDelayMs, 40, 260));

        RootBackdrop.IsHitTestVisible = true;

        var (workArea, scaleX, scaleY) = Win32.GetMonitorMetricsAt(screenX, screenY);
        _workLeftPx = workArea.Left;
        _workTopPx = workArea.Top;
        _scaleX = scaleX > 0 ? scaleX : 1.0;
        _scaleY = scaleY > 0 ? scaleY : 1.0;

        double workLeftDip = workArea.Left / _scaleX;
        double workTopDip = workArea.Top / _scaleY;
        _workWidth = workArea.Width / _scaleX;
        _workHeight = workArea.Height / _scaleY;

        Left = workLeftDip;
        Top = workTopDip;
        Width = _workWidth;
        Height = _workHeight;

        double localX = (screenX - workArea.Left) / _scaleX;
        double localY = (screenY - workArea.Top) / _scaleY;
        _lastPointer = new Point(localX, localY);
        _hasPointer = true;

        _activeScale = Math.Clamp(_settings.RingScale, 0.80, 1.35);
        double clampedExtent = RingGeometry.OuterRingExtent * _activeScale;
        var clamped = RingGeometry.ClampRingCenter(localX, localY, 0, 0, _workWidth, _workHeight, clampedExtent);
        _centerX = clamped.X;
        _centerY = clamped.Y;

        ApplyTooltipTheme();
        BuildMainRing(_activeScale);

        if (_settings.ReducedMotion)
        {
            _ringOpenSpring.Snap(1.0);
            _ringOpacitySpring.Snap(_settings.RingOpacity);
            ApplyRingRootTransform();
        }
        else
        {
            _ringOpenSpring = new Spring1D(0.68) { Velocity = 3.2 };
            _ringOpacitySpring = new Spring1D(0.0);
            ApplyRingRootTransform();
        }

        if (!IsVisible) Show();
        Topmost = true;
        StartRenderLoop();
    }

    public void HideRing(string reason, bool immediate = false)
    {
        if (!_isOpen && !_isClosingAnimation) return;

        _subRingHoverTimer.Stop();
        _pendingSubParentIndex = -1;
        TooltipPill.Visibility = Visibility.Collapsed;
        _penTipDownOnOverlay = false;
        RootBackdrop.IsHitTestVisible = false;

        if (immediate || _settings.ReducedMotion)
        {
            FinishHide(reason);
            return;
        }

        _isClosingAnimation = true;
        _pendingCloseReason = reason;
        StartRenderLoop();
    }

    private void FinishHide(string reason)
    {
        _isOpen = false;
        _isClosingAnimation = false;
        _openSubParentIndex = -1;
        _pendingSubParentIndex = -1;
        _currentHit = new(RingHitTester.HitKind.None, -1);
        _penTipDownOnOverlay = false;
        StopRenderLoop();
        SubRingLayer.Children.Clear();
        ExitingSubRingLayer.Children.Clear();
        _subNodes.Clear();
        _exitingSubNodes.Clear();
        Hide();
        RingDismissed?.Invoke(reason);
    }

    public void ForceOpenSubRingForPreview(int parentIndex)
    {
        if (parentIndex >= 0 && parentIndex < _mainNodes.Count)
        {
            OpenSubRing(parentIndex);
            foreach (var sn in _subNodes)
            {
                sn.AgeSeconds = 1.0;
                sn.FanSpring.Snap(1.0);
                sn.ScaleSpring.Snap(1.0);
                ApplySubNodeTransform(sn);
                sn.Visual.Opacity = 1.0;
            }
            _ringOpenSpring.Snap(1.0);
            _ringOpacitySpring.Snap(_settings.RingOpacity);
            ApplyRingRootTransform();
            UpdateCenterReadout(_mainNodes[parentIndex].Item.Label, _mainNodes[parentIndex].Item.SubLabel ?? "", _palette.ActiveHighlightHex);
        }
    }

    private void ApplyTooltipTheme()
    {
        var baseCol = ParseHex(_palette.BaseHex, Color.FromRgb(22, 27, 35));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        var txtCol = ParseHex(_palette.TextPrimaryHex, Colors.White);
        var subCol = ParseHex(_palette.TextSecondaryHex, Color.FromRgb(182, 196, 216));

        TooltipBgBrush.Color = Color.FromArgb(248, baseCol.R, baseCol.G, baseCol.B);
        TooltipPill.BorderBrush = new SolidColorBrush(Color.FromArgb(_settings.HighContrastBorders ? (byte)230 : (byte)135, segCol.R, segCol.G, segCol.B));
        TooltipPill.BorderThickness = new Thickness(_settings.HighContrastBorders ? 2.0 : 1.3);
        TooltipPrimary.Foreground = new SolidColorBrush(txtCol);
        TooltipSecondary.Foreground = new SolidColorBrush(subCol);
    }

    private void BuildMainRing(double scale)
    {
        MainRingLayer.Children.Clear();
        SubRingLayer.Children.Clear();
        ExitingSubRingLayer.Children.Clear();
        _mainNodes.Clear();
        _subNodes.Clear();
        _exitingSubNodes.Clear();
        TooltipPill.Visibility = Visibility.Collapsed;

        _ringRootScale = new ScaleTransform(1, 1, _centerX, _centerY);
        MainRingLayer.RenderTransform = _ringRootScale;
        SubRingLayer.RenderTransform = _ringRootScale;
        ExitingSubRingLayer.RenderTransform = _ringRootScale;

        double ringRadius = RingGeometry.MainRingRadius * scale;
        double bubbleSize = RingGeometry.MainBubbleSize * scale;
        double hubSize = (_settings.ShowCenterReadout ? 96.0 : 54.0) * scale;

        var baseCol = ParseHex(_palette.BaseHex, Color.FromRgb(22, 27, 35));
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(31, 38, 50));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(30, 144, 255));
        var divCol = ParseHex(_palette.DividerHex, Color.FromRgb(12, 16, 22));
        var bevelCol = ParseHex(_palette.BevelHex, Color.FromRgb(85, 97, 115));

        double segOuterR = ringRadius + bubbleSize * 0.64;
        double segInnerR = ringRadius - bubbleSize * 0.56;
        double housingOuterR = segOuterR + 6.5 * scale;
        double housingInnerR = segInnerR - 4.0 * scale;

        if (_settings.SegmentStyle != WheelSegmentStyle.MinimalOpen)
        {
            // Precision machined outer housing ring with metallic beveled rim (matches app icon aesthetic)
            var housingGeo = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(_centerX, _centerY), housingOuterR, housingOuterR),
                new EllipseGeometry(new Point(_centerX, _centerY), housingInnerR, housingInnerR));

            var housingBrush = new LinearGradientBrush(
                ShiftColor(baseCol, _palette.IsLight ? 8 : 10),
                ShiftColor(baseCol, _palette.IsLight ? -6 : -8),
                new Point(0, 0), new Point(1, 1));

            var housingPath = new Path
            {
                Data = housingGeo,
                Fill = housingBrush,
                Stroke = new SolidColorBrush(Color.FromArgb(_settings.HighContrastBorders ? (byte)235 : (byte)150, bevelCol.R, bevelCol.G, bevelCol.B)),
                StrokeThickness = _settings.HighContrastBorders ? 2.2 : 1.4,
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.34, Color = Colors.Black }
            };
            MainRingLayer.Children.Add(housingPath);

            // Subtle inner brushed-silver dial ring
            var innerDialRing = new Ellipse
            {
                Width = housingInnerR * 2.0,
                Height = housingInnerR * 2.0,
                Stroke = new SolidColorBrush(Color.FromArgb(95, segCol.R, segCol.G, segCol.B)),
                StrokeThickness = 1.2
            };
            Canvas.SetLeft(innerDialRing, _centerX - housingInnerR);
            Canvas.SetTop(innerDialRing, _centerY - housingInnerR);
            MainRingLayer.Children.Add(innerDialRing);
        }

        // Build main slots using selected SegmentStyle
        int count = Math.Max(1, _items.Count);
        double sliceDeg = 360.0 / count;
        double gapDeg = count >= 10 ? 2.4 : 3.2;

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var pos = RingGeometry.GetMainSlotCenter(_centerX, _centerY, i, _items.Count, ringRadius);
            MainSlotNode node = _settings.SegmentStyle == WheelSegmentStyle.SegmentedArcs
                ? CreateSegmentedArcNode(i, item, pos.X, pos.Y, segInnerR, segOuterR, -90.0 + i * sliceDeg, sliceDeg - gapDeg, scale, surfCol, segCol, activeCol, divCol)
                : CreateTileSlotNode(i, item, pos.X, pos.Y, bubbleSize, scale, surfCol, segCol, activeCol);

            _mainNodes.Add(node);
            MainRingLayer.Children.Add(node.RootVisual);
        }

        // Signature TatchiPen Ringu Center Readout & Close Dial
        BuildCenterHub(hubSize, scale, baseCol, segCol, activeCol);
    }

    private void BuildCenterHub(double hubSize, double scale, Color baseCol, Color segCol, Color activeCol)
    {
        _centerHubScale = new ScaleTransform(1, 1);
        _centerHubPull = new TranslateTransform(0, 0);
        _centerScaleSpring = new Spring1D(1.0);
        _centerPullXSpring = new Spring1D(0.0);
        _centerPullYSpring = new Spring1D(0.0);

        var hubTfGroup = new TransformGroup();
        hubTfGroup.Children.Add(_centerHubScale);
        hubTfGroup.Children.Add(_centerHubPull);

        var txtCol = ParseHex(_palette.TextPrimaryHex, Colors.White);
        var subCol = ParseHex(_palette.TextSecondaryHex, Color.FromRgb(182, 196, 216));

        var hubGrid = new Grid();

        _centerCloseGlyph = new Path
        {
            Data = Geometry.Parse("M6 6 L18 18 M18 6 L6 18"),
            Stroke = new SolidColorBrush(txtCol),
            StrokeThickness = 2.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 18 * scale,
            Height = 18 * scale,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        hubGrid.Children.Add(_centerCloseGlyph);

        if (_settings.ShowCenterReadout)
        {
            _centerReadoutBar = new Border
            {
                Width = 24 * scale,
                Height = 3 * scale,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(activeCol),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 5 * scale)
            };
            _centerReadoutTitle = new TextBlock
            {
                Foreground = new SolidColorBrush(txtCol),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(11.5, 12.5 * scale),
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = hubSize - 16 * scale,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _centerReadoutSub = new TextBlock
            {
                Foreground = new SolidColorBrush(subCol),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(9.5, 10.0 * scale),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = hubSize - 16 * scale,
                Margin = new Thickness(0, 1.5, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _centerReadoutPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _centerReadoutPanel.Children.Add(_centerReadoutBar);
            _centerReadoutPanel.Children.Add(_centerReadoutTitle);
            _centerReadoutPanel.Children.Add(_centerReadoutSub);
            hubGrid.Children.Add(_centerReadoutPanel);
        }

        _centerHub = new Border
        {
            Width = hubSize,
            Height = hubSize,
            CornerRadius = new CornerRadius(hubSize / 2.0),
            Background = new LinearGradientBrush(
                ShiftColor(baseCol, _palette.IsLight ? 4 : 14),
                ShiftColor(baseCol, _palette.IsLight ? -6 : -4),
                new Point(0, 0), new Point(1, 1)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(_settings.HighContrastBorders ? (byte)225 : (byte)130, segCol.R, segCol.G, segCol.B)),
            BorderThickness = new Thickness(_settings.HighContrastBorders ? 2.2 : 1.5),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = hubTfGroup,
            Effect = CreateNeutralShadow(),
            Child = hubGrid
        };
        AutomationProperties.SetName(_centerHub, "Close Stylus Wheel");
        Canvas.SetLeft(_centerHub, _centerX - hubSize / 2.0);
        Canvas.SetTop(_centerHub, _centerY - hubSize / 2.0);
        MainRingLayer.Children.Add(_centerHub);
    }

    private MainSlotNode CreateSegmentedArcNode(
        int index, RingMainItem item, double anchorX, double anchorY,
        double innerR, double outerR, double centerDeg, double sweepDeg, double scale,
        Color surfCol, Color segCol, Color activeCol, Color divCol)
    {
        bool isScrollLocked = item.IsScrollLockSlot && _scrollZoomLocked;
        bool isActiveTool = !string.IsNullOrEmpty(item.ActiveMatchTool) &&
                            string.Equals(_xournalState.Tool, item.ActiveMatchTool, StringComparison.OrdinalIgnoreCase);
        bool activeVis = isActiveTool || isScrollLocked;
        var slotAccent = isScrollLocked ? Color.FromRgb(245, 158, 11) : activeCol;

        double startDeg = centerDeg - sweepDeg * 0.5;
        double endDeg = centerDeg + sweepDeg * 0.5;

        var wedgeBodyGeo = CreateAnnularArcGeometry(_centerX, _centerY, innerR, outerR, startDeg, endDeg);
        var outerTickGeo = CreateAnnularArcGeometry(_centerX, _centerY, outerR - 4.8 * scale, outerR, startDeg + 0.6, endDeg - 0.6);

        var wedgeBody = new Path
        {
            Data = wedgeBodyGeo,
            Fill = new SolidColorBrush(isScrollLocked
                ? Color.FromArgb(245, 78, 48, 14)
                : (activeVis ? BlendColor(surfCol, slotAccent, 0.24) : surfCol)),
            Stroke = new SolidColorBrush(activeVis
                ? slotAccent
                : (_settings.HighContrastBorders ? segCol : Color.FromArgb(85, segCol.R, segCol.G, segCol.B))),
            StrokeThickness = activeVis || _settings.HighContrastBorders ? 1.8 : 1.0
        };

        var outerTick = new Path
        {
            Data = outerTickGeo,
            Fill = new SolidColorBrush(activeVis
                ? slotAccent
                : Color.FromArgb(175, segCol.R, segCol.G, segCol.B))
        };

        var (iconVisual, isGemini) = BuildMainIconPath(item, isScrollLocked, scale);
        var iconHolder = BuildMainIconContent(item, iconVisual, slotAccent, scale, out var compactLabel);

        double boxSz = 44 * scale;
        iconHolder.Width = boxSz;
        iconHolder.Height = boxSz;
        Canvas.SetLeft(iconHolder, anchorX - boxSz / 2.0);
        Canvas.SetTop(iconHolder, anchorY - boxSz / 2.0);

        var scaleTf = new ScaleTransform(1.0, 1.0, anchorX, anchorY);
        var pullTf = new TranslateTransform(0.0, 0.0);
        var tfGroup = new TransformGroup();
        tfGroup.Children.Add(scaleTf);
        tfGroup.Children.Add(pullTf);

        var container = new Canvas { RenderTransform = tfGroup };
        container.Children.Add(wedgeBody);
        container.Children.Add(outerTick);
        container.Children.Add(iconHolder);
        AutomationProperties.SetName(container, item.Label);

        return new MainSlotNode
        {
            Index = index,
            Item = item,
            RootVisual = container,
            WedgeBody = wedgeBody,
            WedgeOuterTick = outerTick,
            IconPath = iconVisual,
            CompactLabel = compactLabel,
            ScaleTf = scaleTf,
            PullTf = pullTf,
            AnchorX = anchorX,
            AnchorY = anchorY,
            AccentColor = slotAccent,
            IsActiveVisual = activeVis,
            IsGeminiIcon = isGemini
        };
    }

    private MainSlotNode CreateTileSlotNode(
        int index, RingMainItem item, double anchorX, double anchorY,
        double size, double scale, Color surfCol, Color segCol, Color activeCol)
    {
        bool isScrollLocked = item.IsScrollLockSlot && _scrollZoomLocked;
        bool isActiveTool = !string.IsNullOrEmpty(item.ActiveMatchTool) &&
                            string.Equals(_xournalState.Tool, item.ActiveMatchTool, StringComparison.OrdinalIgnoreCase);
        bool activeVis = isActiveTool || isScrollLocked;
        var slotAccent = isScrollLocked ? Color.FromRgb(245, 158, 11) : activeCol;

        var (iconVisual, isGemini) = BuildMainIconPath(item, isScrollLocked, scale);
        var content = BuildMainIconContent(item, iconVisual, slotAccent, scale, out var compactLabel);

        var scaleTf = new ScaleTransform(1.0, 1.0);
        var pullTf = new TranslateTransform(0.0, 0.0);
        var tfGroup = new TransformGroup();
        tfGroup.Children.Add(scaleTf);
        tfGroup.Children.Add(pullTf);

        // Squircle corner radius echoes TatchiPen Ringu's beveled app icon silhouette
        double radius = _settings.SegmentStyle == WheelSegmentStyle.SquircleTiles ? 14.0 * scale : 18.0 * scale;

        var border = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Background = new SolidColorBrush(isScrollLocked
                ? Color.FromArgb(245, 78, 48, 14)
                : (activeVis ? BlendColor(surfCol, slotAccent, 0.25) : surfCol)),
            BorderBrush = new SolidColorBrush(activeVis
                ? slotAccent
                : Color.FromArgb(_settings.HighContrastBorders ? (byte)220 : (byte)110, segCol.R, segCol.G, segCol.B)),
            BorderThickness = new Thickness(activeVis || _settings.HighContrastBorders ? 2.2 : 1.3),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = tfGroup,
            Effect = CreateNeutralShadow(),
            Child = content
        };
        AutomationProperties.SetName(border, item.Label);
        Canvas.SetLeft(border, anchorX - size / 2.0);
        Canvas.SetTop(border, anchorY - size / 2.0);

        return new MainSlotNode
        {
            Index = index,
            Item = item,
            RootVisual = border,
            TileBorder = border,
            IconPath = iconVisual,
            CompactLabel = compactLabel,
            ScaleTf = scaleTf,
            PullTf = pullTf,
            AnchorX = anchorX,
            AnchorY = anchorY,
            AccentColor = slotAccent,
            IsActiveVisual = activeVis,
            IsGeminiIcon = isGemini
        };
    }

    private (Path Icon, bool IsGemini) BuildMainIconPath(RingMainItem item, bool isScrollLocked, double scale)
    {
        string iconPath = item.IsScrollLockSlot
            ? IconLibrary.GetPath(_scrollZoomLocked ? "lock_closed" : "lock_open")
            : item.ResolveIconPath();

        bool isGemini = string.Equals(item.IconKey, "gemini", StringComparison.OrdinalIgnoreCase);
        var primaryText = ParseHex(_palette.TextPrimaryHex, Color.FromRgb(245, 248, 252));
        var iconStroke = isScrollLocked
            ? Color.FromRgb(254, 240, 138)
            : (isGemini ? Color.FromRgb(96, 178, 255) : primaryText);

        var path = new Path
        {
            Data = Geometry.Parse(iconPath),
            Stroke = new SolidColorBrush(iconStroke),
            Fill = isGemini ? new SolidColorBrush(Color.FromArgb(220, 66, 153, 255)) : Brushes.Transparent,
            StrokeThickness = isGemini ? 1.45 : 2.0,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = (_settings.ShowCompactLabels ? 18.5 : 22.5) * scale,
            Height = (_settings.ShowCompactLabels ? 18.5 : 22.5) * scale,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return (path, isGemini);
    }

    private Grid BuildMainIconContent(RingMainItem item, Path iconVisual, Color accent, double scale, out TextBlock? compactLabel)
    {
        var grid = new Grid();
        compactLabel = null;

        if (_settings.ShowCompactLabels)
        {
            var sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sp.Children.Add(iconVisual);
            compactLabel = new TextBlock
            {
                Text = item.Label.Split(' ')[0],
                Foreground = new SolidColorBrush(ParseHex(_palette.TextSecondaryHex, Color.FromRgb(205, 216, 232))),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(8.5, 9.2 * scale),
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            sp.Children.Add(compactLabel);
            grid.Children.Add(sp);
        }
        else
        {
            grid.Children.Add(iconVisual);
        }

        if (item.Id == "pen" && _xournalState.PenColor >= 0)
        {
            grid.Children.Add(new Ellipse
            {
                Width = 10 * scale,
                Height = 10 * scale,
                Fill = new SolidColorBrush(IntToColor(_xournalState.PenColor)),
                Stroke = Brushes.White,
                StrokeThickness = 1.4,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 3 * scale, 3 * scale)
            });
        }
        else if (item.SubItems.Count > 0 && !_settings.ShowCompactLabels)
        {
            grid.Children.Add(new Border
            {
                Width = 10 * scale,
                Height = 2.6 * scale,
                CornerRadius = new CornerRadius(1.3),
                Background = new SolidColorBrush(Color.FromArgb(205, accent.R, accent.G, accent.B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 3 * scale)
            });
        }

        return grid;
    }

    private void OpenSubRing(int parentIndex)
    {
        if (_openSubParentIndex == parentIndex) return;
        CloseSubRingAnimated();

        if (parentIndex < 0 || parentIndex >= _mainNodes.Count) return;
        var parent = _mainNodes[parentIndex];
        if (parent.Item.SubItems.Count == 0) return;

        _openSubParentIndex = parentIndex;
        double subSize = (RingGeometry.SubBubbleSize + 2.0) * _activeScale;

        var mainCenters = _mainNodes.Select(n => new RingGeometry.Point2D(n.AnchorX, n.AnchorY)).ToList();
        var positions = RingGeometry.GetSubRingCenters(
            _centerX, _centerY,
            parent.AnchorX, parent.AnchorY,
            parent.Item.SubItems.Count,
            0, 0, _workWidth, _workHeight,
            _activeScale,
            mainCenters);

        for (int i = 0; i < parent.Item.SubItems.Count; i++)
        {
            var sub = parent.Item.SubItems[i];
            var pt = positions[i];
            var node = CreateSubNode(i, sub, parent, pt.X, pt.Y, subSize);
            _subNodes.Add(node);
            SubRingLayer.Children.Add(node.Visual);
        }
    }

    private void CloseSubRingAnimated()
    {
        if (_subNodes.Count > 0)
        {
            if (_settings.ReducedMotion)
            {
                SubRingLayer.Children.Clear();
                _subNodes.Clear();
            }
            else
            {
                foreach (var sn in _subNodes)
                {
                    SubRingLayer.Children.Remove(sn.Visual);
                    ExitingSubRingLayer.Children.Add(sn.Visual);
                    _exitingSubNodes.Add(sn);
                }
                _subNodes.Clear();
            }
        }
        _openSubParentIndex = -1;
    }

    private SubTileNode CreateSubNode(int index, RingSubItem sub, MainSlotNode parent, double anchorX, double anchorY, double size)
    {
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(30, 144, 255));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(31, 38, 50));
        var txtCol = ParseHex(_palette.TextPrimaryHex, Color.FromRgb(245, 248, 252));
        var accent = !string.IsNullOrEmpty(sub.AccentHex) ? ParseHex(sub.AccentHex, activeCol) : activeCol;

        bool isActive = IsSubItemActive(sub);
        UIElement child;

        if (!string.IsNullOrEmpty(sub.SwatchHex))
        {
            var swatchCol = ParseHex(sub.SwatchHex, Colors.White);
            child = new Ellipse
            {
                Width = 22 * _activeScale,
                Height = 22 * _activeScale,
                Fill = new SolidColorBrush(swatchCol),
                Stroke = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                StrokeThickness = 1.8,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        else if (sub.SizeDotDiameter > 0)
        {
            double d = Math.Clamp(sub.SizeDotDiameter, 5.0, 20.0) * _activeScale;
            child = new Ellipse
            {
                Width = d,
                Height = d,
                Fill = new SolidColorBrush(txtCol),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        else if (!string.IsNullOrEmpty(sub.IconKey))
        {
            child = new Path
            {
                Data = Geometry.Parse(IconLibrary.GetPath(sub.IconKey)),
                Stroke = new SolidColorBrush(txtCol),
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 19 * _activeScale,
                Height = 19 * _activeScale,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        else
        {
            child = new TextBlock
            {
                Text = sub.BadgeText ?? sub.Label[..Math.Min(3, sub.Label.Length)],
                Foreground = new SolidColorBrush(txtCol),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(11.0, 11.5 * _activeScale),
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var scaleTf = new ScaleTransform(0.54, 0.54);
        var offsetTf = new TranslateTransform(parent.AnchorX - anchorX, parent.AnchorY - anchorY);
        var tfGroup = new TransformGroup();
        tfGroup.Children.Add(scaleTf);
        tfGroup.Children.Add(offsetTf);

        var border = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(12.0 * _activeScale), // Crisp squircle sub-tile matching app icon
            Background = new SolidColorBrush(isActive ? BlendColor(surfCol, activeCol, 0.28) : surfCol),
            BorderBrush = new SolidColorBrush(isActive
                ? activeCol
                : Color.FromArgb(_settings.HighContrastBorders ? (byte)225 : (byte)125, segCol.R, segCol.G, segCol.B)),
            BorderThickness = new Thickness(isActive || _settings.HighContrastBorders ? 2.2 : 1.3),
            Opacity = 0.0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = tfGroup,
            Effect = CreateNeutralShadow(),
            Child = child
        };
        AutomationProperties.SetName(border, sub.Label);

        Canvas.SetLeft(border, anchorX - size / 2.0);
        Canvas.SetTop(border, anchorY - size / 2.0);

        return new SubTileNode
        {
            Index = index,
            Item = sub,
            Visual = border,
            ScaleTf = scaleTf,
            OffsetTf = offsetTf,
            ParentAnchorX = parent.AnchorX,
            ParentAnchorY = parent.AnchorY,
            AnchorX = anchorX,
            AnchorY = anchorY,
            AccentColor = accent,
            IsActiveVisual = isActive,
            DelaySeconds = index * 0.011
        };
    }

    private void StartRenderLoop()
    {
        if (_isRenderingHooked) return;
        _frameClock.Restart();
        _lastFrameTicks = 0;
        CompositionTarget.Rendering += OnCompositionTargetRendering;
        _isRenderingHooked = true;
    }

    private void StopRenderLoop()
    {
        if (!_isRenderingHooked) return;
        CompositionTarget.Rendering -= OnCompositionTargetRendering;
        _isRenderingHooked = false;
        _frameClock.Stop();
    }

    private void OnCompositionTargetRendering(object? sender, EventArgs e)
    {
        long nowTicks = _frameClock.ElapsedTicks;
        double dt = _lastFrameTicks == 0
            ? 1.0 / 60.0
            : (double)(nowTicks - _lastFrameTicks) / Stopwatch.Frequency;
        _lastFrameTicks = nowTicks;
        dt = Math.Clamp(dt, 0.001, 0.033);

        double speed = Math.Clamp(_settings.AnimationSpeed, 0.5, 2.0);
        double scaledDt = dt * speed;
        bool reduced = _settings.ReducedMotion;

        if (_isClosingAnimation)
        {
            _ringOpenSpring.Step(0.74, 720.0, 42.0, scaledDt);
            _ringOpacitySpring.Step(0.0, 620.0, 38.0, scaledDt);
            ApplyRingRootTransform();

            if (_ringOpacitySpring.Value <= 0.03)
            {
                FinishHide(_pendingCloseReason);
            }
            return;
        }

        if (reduced)
        {
            _ringOpenSpring.Snap(1.0);
            _ringOpacitySpring.Snap(_settings.RingOpacity);
        }
        else
        {
            _ringOpenSpring.Step(1.0, 560.0, 30.0, scaledDt);
            _ringOpacitySpring.Step(_settings.RingOpacity, 460.0, 32.0, scaledDt);
        }
        ApplyRingRootTransform();

        bool magEnabled = _settings.MagneticPullEnabled && !reduced && _hasPointer;
        double magStrength = Math.Clamp(_settings.MagneticPullStrength, 0.0, 1.0);

        // Center hub spring
        bool centerHovered = _currentHit.Kind == RingHitTester.HitKind.CenterClose;
        bool centerPressed = _penTipDownOnOverlay && centerHovered;
        double centerTargetScale = centerPressed ? 0.94 : (centerHovered ? 1.08 : 1.0);
        var (cPullX, cPullY) = (magEnabled && centerHovered)
            ? RingHitTester.ComputeMagneticPull(_lastPointer.X, _lastPointer.Y, _centerX, _centerY, magStrength, 4.0 * _activeScale)
            : (0.0, 0.0);

        if (reduced)
        {
            _centerScaleSpring.Snap(centerTargetScale);
            _centerPullXSpring.Snap(0);
            _centerPullYSpring.Snap(0);
        }
        else
        {
            _centerScaleSpring.Step(centerTargetScale, 540.0, 31.0, scaledDt);
            _centerPullXSpring.Step(cPullX, 460.0, 30.0, scaledDt);
            _centerPullYSpring.Step(cPullY, 460.0, 30.0, scaledDt);
        }
        _centerHubScale.ScaleX = _centerScaleSpring.Value;
        _centerHubScale.ScaleY = _centerScaleSpring.Value;
        _centerHubPull.X = _centerPullXSpring.Value;
        _centerHubPull.Y = _centerPullYSpring.Value;

        // Main radial slots spring + magnetic pull (strictly visual; hit-test uses immutable anchors!)
        double hoverScaleVal = _settings.SegmentStyle == WheelSegmentStyle.SegmentedArcs ? 1.065 : 1.15;
        double maxPullPx = _settings.SegmentStyle == WheelSegmentStyle.SegmentedArcs ? 3.5 : 5.5;
        for (int i = 0; i < _mainNodes.Count; i++)
        {
            var n = _mainNodes[i];
            bool isHovered = _currentHit.Kind == RingHitTester.HitKind.MainBubble && _currentHit.Index == i;
            bool isParentOfSub = _openSubParentIndex == i;
            bool isPressed = _penTipDownOnOverlay && isHovered;

            double targetScale = isPressed ? 0.96 : (isHovered ? hoverScaleVal : (isParentOfSub ? 1.04 : 1.0));
            var (tx, ty) = (magEnabled && isHovered)
                ? RingHitTester.ComputeMagneticPull(_lastPointer.X, _lastPointer.Y, n.AnchorX, n.AnchorY, magStrength, maxPullPx * _activeScale)
                : (0.0, 0.0);

            if (reduced)
            {
                n.ScaleSpring.Snap(targetScale);
                n.PullXSpring.Snap(0);
                n.PullYSpring.Snap(0);
            }
            else
            {
                n.ScaleSpring.Step(targetScale, 560.0, 31.0, scaledDt);
                n.PullXSpring.Step(tx, 460.0, 30.0, scaledDt);
                n.PullYSpring.Step(ty, 460.0, 30.0, scaledDt);
            }

            n.ScaleTf.ScaleX = n.ScaleSpring.Value;
            n.ScaleTf.ScaleY = n.ScaleSpring.Value;
            n.PullTf.X = n.PullXSpring.Value;
            n.PullTf.Y = n.PullYSpring.Value;
        }

        // Active sub-menu tiles spring fan-out + magnetic pull
        for (int i = 0; i < _subNodes.Count; i++)
        {
            var sn = _subNodes[i];
            sn.AgeSeconds += scaledDt;
            if (!reduced && sn.AgeSeconds < sn.DelaySeconds) continue;

            bool isHovered = _currentHit.Kind == RingHitTester.HitKind.SubBubble && _currentHit.Index == i;
            bool isPressed = _penTipDownOnOverlay && isHovered;
            double targetScale = isPressed ? 0.95 : (isHovered ? 1.15 : 1.0);
            var (tx, ty) = (magEnabled && isHovered)
                ? RingHitTester.ComputeMagneticPull(_lastPointer.X, _lastPointer.Y, sn.AnchorX, sn.AnchorY, magStrength, 4.5 * _activeScale)
                : (0.0, 0.0);

            if (reduced)
            {
                sn.FanSpring.Snap(1.0);
                sn.ScaleSpring.Snap(targetScale);
                sn.PullXSpring.Snap(0);
                sn.PullYSpring.Snap(0);
            }
            else
            {
                sn.FanSpring.Step(1.0, 560.0, 31.0, scaledDt);
                sn.ScaleSpring.Step(targetScale, 580.0, 31.0, scaledDt);
                sn.PullXSpring.Step(tx, 460.0, 30.0, scaledDt);
                sn.PullYSpring.Step(ty, 460.0, 30.0, scaledDt);
            }

            ApplySubNodeTransform(sn);
            sn.Visual.Opacity = Math.Clamp(sn.FanSpring.Value * 1.45, 0.0, 1.0);
        }

        // Exiting sub-menu collapse animation
        for (int i = _exitingSubNodes.Count - 1; i >= 0; i--)
        {
            var en = _exitingSubNodes[i];
            en.FanSpring.Step(0.0, 680.0, 36.0, scaledDt);
            en.ScaleSpring.Step(0.45, 680.0, 36.0, scaledDt);
            en.PullXSpring.Step(0.0, 520.0, 30.0, scaledDt);
            en.PullYSpring.Step(0.0, 520.0, 30.0, scaledDt);

            ApplySubNodeTransform(en);
            en.Visual.Opacity = Math.Clamp(en.FanSpring.Value, 0.0, 1.0);

            if (en.FanSpring.Value <= 0.04)
            {
                ExitingSubRingLayer.Children.Remove(en.Visual);
                _exitingSubNodes.RemoveAt(i);
            }
        }
    }

    private void ApplyRingRootTransform()
    {
        double s = Math.Clamp(_ringOpenSpring.Value, 0.4, 1.25);
        _ringRootScale.ScaleX = s;
        _ringRootScale.ScaleY = s;
        double op = Math.Clamp(_ringOpacitySpring.Value, 0.0, 1.0);
        MainRingLayer.Opacity = op;
        SubRingLayer.Opacity = op;
        ExitingSubRingLayer.Opacity = op;
    }

    private static void ApplySubNodeTransform(SubTileNode sn)
    {
        double invFan = 1.0 - sn.FanSpring.Value;
        sn.OffsetTf.X = (sn.ParentAnchorX - sn.AnchorX) * invFan + sn.PullXSpring.Value;
        sn.OffsetTf.Y = (sn.ParentAnchorY - sn.AnchorY) * invFan + sn.PullYSpring.Value;
        sn.ScaleTf.ScaleX = Math.Clamp(sn.ScaleSpring.Value, 0.25, 1.5);
        sn.ScaleTf.ScaleY = Math.Clamp(sn.ScaleSpring.Value, 0.25, 1.5);
    }

    private void HandleStylusMove(Point pt)
    {
        if (!_isOpen || _isClosingAnimation) return;

        _lastPointer = pt;
        _hasPointer = true;

        var hit = PerformAnchorHitTest(pt);
        if (hit != _currentHit)
        {
            var prev = _currentHit;
            _currentHit = hit;
            OnHitChanged(prev, hit);
        }

        if (_openSubParentIndex >= 0 && hit.Kind == RingHitTester.HitKind.None && !IsInsideSubCorridor(pt))
        {
            CloseSubRingAnimated();
        }
    }

    private void HandleStylusDown(Point pt)
    {
        if (!_isOpen || _isClosingAnimation) return;

        _lastPointer = pt;
        _hasPointer = true;

        var hit = PerformAnchorHitTest(pt);
        if (hit != _currentHit)
        {
            var prev = _currentHit;
            _currentHit = hit;
            OnHitChanged(prev, hit);
        }

        _penTipDownOnOverlay = true;
        _penDownHit = hit;
    }

    private void HandleStylusUp(Point pt)
    {
        if (!_isOpen || _isClosingAnimation) return;
        if (!_penTipDownOnOverlay) return;
        _penTipDownOnOverlay = false;

        _lastPointer = pt;
        var upHit = PerformAnchorHitTest(pt);
        var finalHit = upHit.Kind != RingHitTester.HitKind.None ? upHit : _penDownHit;
        long elapsed = Environment.TickCount64 - _openedAtMs;

        if (finalHit.Kind == RingHitTester.HitKind.SubBubble && finalHit.Index >= 0 && finalHit.Index < _subNodes.Count)
        {
            var sub = _subNodes[finalHit.Index].Item;
            TriggerAction(sub.Action, sub.Label);
        }
        else if (finalHit.Kind == RingHitTester.HitKind.MainBubble && finalHit.Index >= 0 && finalHit.Index < _mainNodes.Count)
        {
            if (elapsed < 60) return;
            var main = _mainNodes[finalHit.Index].Item;
            TriggerAction(main.DirectAction, main.Label);
        }
        else if (finalHit.Kind == RingHitTester.HitKind.CenterClose)
        {
            if (elapsed >= 110) HideRing("center_close");
        }
        else
        {
            if (elapsed >= 110) HideRing("outside_pen_tap");
        }
    }

    private RingHitTester.HitResult PerformAnchorHitTest(Point pt)
    {
        var mainAnchors = new (double X, double Y)[_mainNodes.Count];
        for (int i = 0; i < _mainNodes.Count; i++)
            mainAnchors[i] = (_mainNodes[i].AnchorX, _mainNodes[i].AnchorY);

        var subAnchors = new (double X, double Y)[_subNodes.Count];
        for (int i = 0; i < _subNodes.Count; i++)
            subAnchors[i] = (_subNodes[i].AnchorX, _subNodes[i].AnchorY);

        double centerHit = (_settings.ShowCenterReadout ? 46.0 : 28.0) * _activeScale;
        return RingHitTester.HitTest(
            pt.X, pt.Y,
            _centerX, _centerY,
            centerHitRadius: centerHit,
            mainAnchors,
            mainHitRadius: (RingGeometry.MainBubbleSize * _activeScale) * 0.62,
            subAnchors,
            subHitRadius: ((RingGeometry.SubBubbleSize + 2.0) * _activeScale) * 0.60);
    }

    private bool IsInsideSubCorridor(Point pt)
    {
        if (_openSubParentIndex < 0 || _openSubParentIndex >= _mainNodes.Count) return false;
        var parent = _mainNodes[_openSubParentIndex];
        if (double.Hypot(pt.X - parent.AnchorX, pt.Y - parent.AnchorY) <= 82 * _activeScale)
            return true;

        foreach (var sn in _subNodes)
        {
            if (double.Hypot(pt.X - sn.AnchorX, pt.Y - sn.AnchorY) <= 68 * _activeScale)
                return true;
        }
        return false;
    }

    private void OnHitChanged(RingHitTester.HitResult prev, RingHitTester.HitResult curr)
    {
        RefreshMainVisualStates();
        RefreshSubVisualStates();

        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        if (_centerHub is not null)
        {
            _centerHub.BorderBrush = curr.Kind == RingHitTester.HitKind.CenterClose
                ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
                : new SolidColorBrush(Color.FromArgb(_settings.HighContrastBorders ? (byte)225 : (byte)130, segCol.R, segCol.G, segCol.B));
        }

        if (curr.Kind == RingHitTester.HitKind.CenterClose)
        {
            UpdateCenterReadout(null, null, null);
            ShowTooltip("Close Wheel", "Tap with pen or press Esc", "#F87171");
            _pendingSubParentIndex = -1;
            _subRingHoverTimer.Stop();
        }
        else if (curr.Kind == RingHitTester.HitKind.MainBubble && curr.Index >= 0 && curr.Index < _mainNodes.Count)
        {
            var n = _mainNodes[curr.Index];
            string primary = n.Item.IsScrollLockSlot
                ? (_scrollZoomLocked ? "Unlock Scroll" : "Lock Scroll")
                : n.Item.Label;
            string secondary = n.Item.SubItems.Count > 0
                ? $"Tap • Hover: {n.Item.SubLabel}"
                : (n.Item.SubLabel ?? "Pen tap to run");

            UpdateCenterReadout(primary, n.Item.SubLabel ?? "Stylus tap", _palette.ActiveHighlightHex);
            ShowTooltip(primary, secondary, _palette.ActiveHighlightHex);

            if (n.Item.SubItems.Count > 0)
            {
                if (_openSubParentIndex != curr.Index)
                {
                    _pendingSubParentIndex = curr.Index;
                    _subRingHoverTimer.Stop();
                    _subRingHoverTimer.Start();
                }
            }
            else
            {
                _pendingSubParentIndex = -1;
                _subRingHoverTimer.Stop();
                CloseSubRingAnimated();
            }
        }
        else if (curr.Kind == RingHitTester.HitKind.SubBubble && curr.Index >= 0 && curr.Index < _subNodes.Count)
        {
            var sn = _subNodes[curr.Index];
            string accentHex = sn.Item.SwatchHex ?? _palette.ActiveHighlightHex;
            UpdateCenterReadout(sn.Item.Label, sn.IsActiveVisual ? "Active" : "Pen tap", accentHex);
            ShowTooltip(sn.Item.Label, sn.IsActiveVisual ? "Currently active" : "Tap with stylus to select", accentHex);
        }
        else
        {
            UpdateCenterReadout(null, null, null);
            TooltipPill.Visibility = Visibility.Collapsed;
            _pendingSubParentIndex = -1;
            _subRingHoverTimer.Stop();
        }
    }

    private void UpdateCenterReadout(string? title, string? subtitle, string? accentHex)
    {
        if (!_settings.ShowCenterReadout || _centerReadoutPanel is null || _centerCloseGlyph is null)
            return;

        // If sub-menu folded inside the center hole (tight corner), shrink hub to compact 50px close button
        bool subInsideCenter = _subNodes.Any(s => double.Hypot(s.AnchorX - _centerX, s.AnchorY - _centerY) < 92 * _activeScale);
        if (_centerHub is not null)
        {
            double targetHubSize = (subInsideCenter || !_settings.ShowCenterReadout ? 50.0 : 96.0) * _activeScale;
            if (Math.Abs(_centerHub.Width - targetHubSize) > 0.5)
            {
                _centerHub.Width = targetHubSize;
                _centerHub.Height = targetHubSize;
                _centerHub.CornerRadius = new CornerRadius(targetHubSize / 2.0);
                Canvas.SetLeft(_centerHub, _centerX - targetHubSize / 2.0);
                Canvas.SetTop(_centerHub, _centerY - targetHubSize / 2.0);
            }
        }

        if (string.IsNullOrWhiteSpace(title) || subInsideCenter)
        {
            _centerReadoutPanel.Visibility = Visibility.Collapsed;
            _centerCloseGlyph.Visibility = Visibility.Visible;
            return;
        }

        _centerCloseGlyph.Visibility = Visibility.Collapsed;
        _centerReadoutPanel.Visibility = Visibility.Visible;
        if (_centerReadoutTitle is not null) _centerReadoutTitle.Text = title;
        if (_centerReadoutSub is not null)
        {
            _centerReadoutSub.Text = subtitle ?? "";
            _centerReadoutSub.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_centerReadoutBar is not null)
            _centerReadoutBar.Background = new SolidColorBrush(ParseHex(accentHex ?? _palette.ActiveHighlightHex, Color.FromRgb(30, 144, 255)));
    }

    private void RefreshMainVisualStates()
    {
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(31, 38, 50));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(30, 144, 255));

        for (int i = 0; i < _mainNodes.Count; i++)
        {
            var n = _mainNodes[i];
            bool hovered = (_currentHit.Kind == RingHitTester.HitKind.MainBubble && _currentHit.Index == i) || _openSubParentIndex == i;
            bool isScrollLocked = n.Item.IsScrollLockSlot && _scrollZoomLocked;
            var highlight = isScrollLocked ? Color.FromRgb(245, 158, 11) : activeCol;

            if (n.WedgeBody is not null && n.WedgeOuterTick is not null)
            {
                if (hovered)
                {
                    n.WedgeBody.Fill = new SolidColorBrush(BlendColor(surfCol, highlight, _palette.IsLight ? 0.22 : 0.34));
                    n.WedgeBody.Stroke = new SolidColorBrush(highlight);
                    n.WedgeBody.StrokeThickness = 2.2;
                    n.WedgeOuterTick.Fill = new SolidColorBrush(highlight);
                }
                else
                {
                    n.WedgeBody.Fill = new SolidColorBrush(isScrollLocked
                        ? Color.FromArgb(245, 78, 48, 14)
                        : (n.IsActiveVisual ? BlendColor(surfCol, highlight, 0.22) : surfCol));
                    n.WedgeBody.Stroke = new SolidColorBrush(n.IsActiveVisual
                        ? highlight
                        : (_settings.HighContrastBorders ? segCol : Color.FromArgb(85, segCol.R, segCol.G, segCol.B)));
                    n.WedgeBody.StrokeThickness = n.IsActiveVisual || _settings.HighContrastBorders ? 1.8 : 1.0;
                    n.WedgeOuterTick.Fill = new SolidColorBrush(n.IsActiveVisual
                        ? highlight
                        : Color.FromArgb(175, segCol.R, segCol.G, segCol.B));
                }
            }
            else if (n.TileBorder is not null)
            {
                if (hovered)
                {
                    n.TileBorder.Background = new SolidColorBrush(BlendColor(surfCol, highlight, _palette.IsLight ? 0.22 : 0.34));
                    n.TileBorder.BorderBrush = new SolidColorBrush(highlight);
                    n.TileBorder.BorderThickness = new Thickness(2.4);
                }
                else
                {
                    n.TileBorder.Background = new SolidColorBrush(isScrollLocked
                        ? Color.FromArgb(245, 78, 48, 14)
                        : (n.IsActiveVisual ? BlendColor(surfCol, highlight, 0.22) : surfCol));
                    n.TileBorder.BorderBrush = new SolidColorBrush(n.IsActiveVisual
                        ? highlight
                        : Color.FromArgb(_settings.HighContrastBorders ? (byte)220 : (byte)110, segCol.R, segCol.G, segCol.B));
                    n.TileBorder.BorderThickness = new Thickness(n.IsActiveVisual || _settings.HighContrastBorders ? 2.2 : 1.3);
                }
            }
        }
    }

    private void RefreshSubVisualStates()
    {
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(31, 38, 50));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(30, 144, 255));

        for (int i = 0; i < _subNodes.Count; i++)
        {
            var sn = _subNodes[i];
            bool hovered = _currentHit.Kind == RingHitTester.HitKind.SubBubble && _currentHit.Index == i;
            if (hovered)
            {
                sn.Visual.BorderBrush = new SolidColorBrush(activeCol);
                sn.Visual.BorderThickness = new Thickness(2.4);
                sn.Visual.Background = new SolidColorBrush(BlendColor(surfCol, activeCol, _palette.IsLight ? 0.22 : 0.34));
            }
            else
            {
                sn.Visual.BorderBrush = new SolidColorBrush(sn.IsActiveVisual
                    ? activeCol
                    : Color.FromArgb(_settings.HighContrastBorders ? (byte)225 : (byte)125, segCol.R, segCol.G, segCol.B));
                sn.Visual.BorderThickness = new Thickness(sn.IsActiveVisual || _settings.HighContrastBorders ? 2.2 : 1.3);
                sn.Visual.Background = new SolidColorBrush(sn.IsActiveVisual ? BlendColor(surfCol, activeCol, 0.24) : surfCol);
            }
        }
    }

    private void TriggerAction(RingAction action, string label)
    {
        HideRing($"selected:{label}");
        ActionSelected?.Invoke(action, label);
    }

    private bool IsSubItemActive(RingSubItem sub)
    {
        if (sub.ActiveMatchColor.HasValue)
        {
            if (string.Equals(sub.ActiveMatchTool, "pen", StringComparison.OrdinalIgnoreCase))
                return _xournalState.PenColor == sub.ActiveMatchColor.Value;
            return _xournalState.Color == sub.ActiveMatchColor.Value;
        }
        if (!string.IsNullOrEmpty(sub.ActiveMatchSize))
            return string.Equals(_xournalState.PenSize, sub.ActiveMatchSize, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(sub.ActiveMatchEraserType))
            return string.Equals(_xournalState.EraserType, sub.ActiveMatchEraserType, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(sub.ActiveMatchPageBg))
            return string.Equals(_xournalState.PageBg, sub.ActiveMatchPageBg, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(sub.ActiveMatchTool))
            return string.Equals(_xournalState.Tool, sub.ActiveMatchTool, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private void ShowTooltip(string primary, string secondary, string accentHex)
    {
        if (!_settings.ShowTooltips)
        {
            TooltipPill.Visibility = Visibility.Collapsed;
            return;
        }

        TooltipPrimary.Text = primary;
        TooltipSecondary.Text = secondary;
        TooltipSecondary.Visibility = string.IsNullOrWhiteSpace(secondary) ? Visibility.Collapsed : Visibility.Visible;
        TooltipAccentBar.Background = new SolidColorBrush(ParseHex(accentHex, Color.FromRgb(30, 144, 255)));

        TooltipPill.Visibility = Visibility.Visible;
        TooltipPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = TooltipPill.DesiredSize.Width;
        double h = TooltipPill.DesiredSize.Height;

        double topOffset = RingGeometry.OuterRingExtent * _activeScale + 14;
        double candidateTopY = _centerY - topOffset - h;
        double candidateBottomY = _centerY + topOffset + 14;

        bool subNearTop = _subNodes.Any(s => s.AnchorY < _centerY - RingGeometry.MainRingRadius * _activeScale * 0.6);
        double ty = (candidateTopY < 12 || (subNearTop && candidateBottomY + h <= _workHeight - 12))
            ? candidateBottomY
            : candidateTopY;
        ty = Math.Clamp(ty, 10, Math.Max(10, _workHeight - h - 10));

        double tx = Math.Clamp(_centerX - w / 2.0, 12, Math.Max(12, _workWidth - w - 12));
        Canvas.SetLeft(TooltipPill, tx);
        Canvas.SetTop(TooltipPill, ty);
    }

    public static StreamGeometry CreateAnnularArcGeometry(double cx, double cy, double innerR, double outerR, double startDeg, double endDeg)
    {
        double sRad = startDeg * Math.PI / 180.0;
        double eRad = endDeg * Math.PI / 180.0;
        bool isLargeArc = (endDeg - startDeg) > 180.0;

        var pOutStart = new Point(cx + outerR * Math.Cos(sRad), cy + outerR * Math.Sin(sRad));
        var pOutEnd = new Point(cx + outerR * Math.Cos(eRad), cy + outerR * Math.Sin(eRad));
        var pInEnd = new Point(cx + innerR * Math.Cos(eRad), cy + innerR * Math.Sin(eRad));
        var pInStart = new Point(cx + innerR * Math.Cos(sRad), cy + innerR * Math.Sin(sRad));

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pOutStart, isFilled: true, isClosed: true);
            ctx.ArcTo(pOutEnd, new Size(outerR, outerR), 0, isLargeArc, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);
            ctx.LineTo(pInEnd, isStroked: true, isSmoothJoin: true);
            ctx.ArcTo(pInStart, new Size(innerR, innerR), 0, isLargeArc, SweepDirection.Counterclockwise, isStroked: true, isSmoothJoin: true);
        }
        geo.Freeze();
        return geo;
    }

    private static DropShadowEffect CreateNeutralShadow() => new()
    {
        BlurRadius = 10,
        ShadowDepth = 2,
        Opacity = 0.28,
        Color = Colors.Black
    };

    public static Color ParseHex(string hex, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return fallback; }
    }

    public static Color BlendColor(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return Color.FromArgb(
            248,
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Color ShiftColor(Color c, int delta)
        => Color.FromArgb(
            245,
            (byte)Math.Clamp(c.R + delta, 0, 255),
            (byte)Math.Clamp(c.G + delta, 0, 255),
            (byte)Math.Clamp(c.B + delta, 0, 255));

    private static Color IntToColor(int rgb)
        => Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
}
