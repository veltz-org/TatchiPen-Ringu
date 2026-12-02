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
/// TatchiPen Ringu v2.0 strictly stylus/pen-only radial tool wheel:
/// - 6 genuinely distinct structural styles (Minimal Open [Default], Soft Pills, Segmented Arc,
///   Orbit Nodes, Precision Dials, Icon Signature) adapting seamlessly to Light/Dark Mode &amp; Accent Color Wheel.
/// - STRICT single-item hover (at most ONE item highlighted at any instant — never two at once!).
/// - Forgiving sector-aware hit-testing + clean center dead-zone + cohesive concentric Level-1 &amp; Level-2 sub-menus.
/// - Per-button Stay Open mode for repeatable actions (Undo, Redo, Prev/Next Page, Zoom, Pen Lock).
/// - Zero-idle render loop (automatically unhooks CompositionTarget.Rendering once springs settle for max battery life).
/// </summary>
public partial class ActionRingWindow : Window
{
    private readonly AppSettings _settings;
    private List<RingMainItem> _items;
    private readonly DispatcherTimer _subRingHoverTimer;
    private readonly DispatcherTimer _nestedSubHoverTimer;
    private readonly DispatcherTimer _subCollapseGraceTimer;
    private readonly DispatcherTimer _nestedCollapseGraceTimer;
    private readonly List<MainSlotNode> _mainNodes = [];
    private readonly List<SubArcNode> _subNodes = [];
    private readonly List<SubArcNode> _exitingSubNodes = [];
    private readonly List<SubArcNode> _nestedSubNodes = [];
    private readonly List<SubArcNode> _exitingNestedSubNodes = [];
    private readonly Stopwatch _frameClock = new();
    private double _ambientTimeSeconds;

    private WheelPalette _palette;
    private WheelVisualStyle _activeStyle = WheelVisualStyle.MinimalOpen;
    private Border? _centerHub;
    private Path? _centerOctagonBody;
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
    private Spring1D _ringOpenSpring = new(0.72);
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
    private int _openNestedParentSubIndex = -1;
    private int _pendingNestedParentSubIndex = -1;
    // Tap-to-Pin state: tapping a Level-1 group pins L1 + L2 open so moving into sub-sub-menus NEVER closes mid-way!
    private int _pinnedSubParentIndex = -1;
    private int _pinnedNestedParentSubIndex = -1;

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
    public bool IsRingOpen => _isOpen;
    public bool IsRenderLoopActive => _isRenderingHooked;
    public bool IsTooltipPillVisible => TooltipPill.Visibility == Visibility.Visible;
    public string CenterReadoutTitleText => _centerReadoutTitle?.Text ?? "";
    public string CenterReadoutSubText => _centerReadoutSub?.Text ?? "";
    public bool IsNestedSubPinned => _pinnedNestedParentSubIndex >= 0 && _pinnedNestedParentSubIndex == _openNestedParentSubIndex;
    public event Action<RingAction, string>? ActionSelected;
    public event Action<string>? RingDismissed;
    public event Action<int, int, long>? NativePenPointerObserved;

    private bool UsesSegmentedWedges =>
        _activeStyle is WheelVisualStyle.SegmentedArc or WheelVisualStyle.IconSignature;

    private bool UsesRealAppIcons =>
        _activeStyle == WheelVisualStyle.RealAppIcons;

    private bool UsesFloatingBubblesMotion =>
        _activeStyle == WheelVisualStyle.FloatingBubbles && !_settings.ReducedMotion;

    private sealed class MainSlotNode
    {
        public required int Index;
        public required RingMainItem Item;
        public required UIElement RootVisual;
        public Path? ShapeBody;
        public Path? OuterTick;
        public Border? TileBorder;
        public Border? ActiveOnBadge;
        public Ellipse? ActiveDot;
        public required Path IconPath;
        public required ScaleTransform ScaleTf;
        public required TranslateTransform PullTf;
        public required double AnchorX;
        public required double AnchorY;
        public required double CenterDeg;
        public required bool IsActiveTool;
        public required bool IsGeminiIcon;
        public required bool IsAltIconSegment;
        public double FloatPhase;
        public bool IsHighlighted;
        public Spring1D ScaleSpring = new(1.0);
        public Spring1D PullXSpring = new(0.0);
        public Spring1D PullYSpring = new(0.0);
    }

    private sealed class SubArcNode
    {
        public required int Index;
        public required int Depth;
        public required RingSubItem Item;
        public required UIElement RootVisual;
        public Path? ShapeBody;
        public Path? OuterTick;
        public Border? TileBorder;
        public Border? ActiveOnBadge;
        public Path? IconPath;
        public TextBlock? BadgeLabel;
        public Ellipse? SizeDot;
        public required ScaleTransform ScaleTf;
        public required TranslateTransform OffsetTf;
        public required RingGeometry.SubArcSlot Slot;
        public required double OriginX;
        public required double OriginY;
        public required bool IsActiveTool;
        public required bool IsToggleKind;
        public required double DelaySeconds;
        public double FloatPhase;
        public double AgeSeconds;
        public bool IsHighlighted;
        public Spring1D FanSpring = new(0.0);
        public Spring1D ScaleSpring = new(0.76);
        public Spring1D PullXSpring = new(0.0);
        public Spring1D PullYSpring = new(0.0);
    }

    public ActionRingWindow(AppSettings settings, List<RingMainItem> initialItems)
    {
        InitializeComponent();
        _settings = settings;
        _items = initialItems;
        _activeStyle = AppSettings.NormalizeWheelStyle(_settings.WheelStyle);
        _palette = _settings.ResolveWheelPalette();

        _subRingHoverTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _subRingHoverTimer.Tick += (_, _) =>
        {
            _subRingHoverTimer.Stop();
            if (_isOpen && !_isClosingAnimation && _pendingSubParentIndex >= 0 && _pendingSubParentIndex < _mainNodes.Count)
            {
                OpenSubRing(_pendingSubParentIndex);
                StartRenderLoop();
            }
        };

        _nestedSubHoverTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _nestedSubHoverTimer.Tick += (_, _) =>
        {
            _nestedSubHoverTimer.Stop();
            if (_isOpen && !_isClosingAnimation && _pendingNestedParentSubIndex >= 0 && _pendingNestedParentSubIndex < _subNodes.Count)
            {
                OpenNestedSubRing(_pendingNestedParentSubIndex);
                StartRenderLoop();
            }
        };

        // Forgiving hover-exit grace timers so moving Main -> Sub -> Sub-Sub never collapses mid-drag!
        _subCollapseGraceTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(240)
        };
        _subCollapseGraceTimer.Tick += (_, _) =>
        {
            _subCollapseGraceTimer.Stop();
            if (_pinnedSubParentIndex >= 0 && _pinnedSubParentIndex == _openSubParentIndex)
                return;
            if (_isOpen && !_isClosingAnimation && _openSubParentIndex >= 0 &&
                _currentHit.Kind == RingHitTester.HitKind.None && !IsInsideSubCorridor(_lastPointer))
            {
                CloseSubRingAnimated();
            }
        };

        _nestedCollapseGraceTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(280)
        };
        _nestedCollapseGraceTimer.Tick += (_, _) =>
        {
            _nestedCollapseGraceTimer.Stop();
            if (_pinnedNestedParentSubIndex >= 0 && _pinnedNestedParentSubIndex == _openNestedParentSubIndex)
                return;
            if (_isOpen && !_isClosingAnimation && _openNestedParentSubIndex >= 0)
            {
                bool onNested = _currentHit.Kind == RingHitTester.HitKind.NestedSubBubble;
                bool onOwnerSub = _currentHit.Kind == RingHitTester.HitKind.SubBubble && _currentHit.Index == _openNestedParentSubIndex;
                if (!onNested && !onOwnerSub && !IsInsideNestedCorridor(_lastPointer))
                {
                    CloseNestedSubRingAnimated();
                }
            }
        };

        SourceInitialized += OnSourceInitialized;
    }

    public void UpdateItems(List<RingMainItem> items) => _items = items;

    /// <summary>
    /// Live state update while the wheel stays open (e.g., after tapping Pen Lock, Fill, Line Style, Sizes, Snapping, Undo, Zoom).
    /// Immediately refreshes every active-state badge and rim across Main, Level-1, and Level-2 without closing the wheel!
    /// </summary>
    public void UpdateLiveState(XournalState state, bool scrollZoomLocked)
    {
        _xournalState = state;
        bool lockChanged = _scrollZoomLocked != scrollZoomLocked;
        _scrollZoomLocked = scrollZoomLocked;

        if (!_isOpen || _isClosingAnimation) return;

        foreach (var n in _mainNodes)
        {
            if (n.Item.IsScrollLockSlot)
            {
                n.IconPath.Data = Geometry.Parse(IconLibrary.GetPath(_scrollZoomLocked ? "lock_closed" : "lock_open", UsesRealAppIcons));
            }
            n.IsActiveTool = IsMainItemActive(n.Item);
            if (n.ActiveOnBadge is not null)
                n.ActiveOnBadge.Visibility = (n.Item.IsScrollLockSlot && _scrollZoomLocked) ? Visibility.Visible : Visibility.Collapsed;
            if (n.ActiveDot is not null)
                n.ActiveDot.Visibility = (n.IsActiveTool && !n.Item.IsScrollLockSlot) ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var sn in _subNodes)
        {
            sn.IsActiveTool = IsSubItemActive(sn.Item);
            if (sn.ActiveOnBadge is not null)
                sn.ActiveOnBadge.Visibility = (sn.IsToggleKind && sn.IsActiveTool) ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var nn in _nestedSubNodes)
        {
            nn.IsActiveTool = IsSubItemActive(nn.Item);
            if (nn.ActiveOnBadge is not null)
                nn.ActiveOnBadge.Visibility = (nn.IsToggleKind && nn.IsActiveTool) ? Visibility.Visible : Visibility.Collapsed;
        }

        RefreshAllHighlightStates();

        if (lockChanged &&
            _currentHit.Kind == RingHitTester.HitKind.MainBubble &&
            _currentHit.Index >= 0 && _currentHit.Index < _mainNodes.Count &&
            _mainNodes[_currentHit.Index].Item.IsScrollLockSlot)
        {
            ShowSingleHoverLabel(_scrollZoomLocked ? "Touch Lock ON" : "Touch Lock OFF", "Tap again to toggle", _scrollZoomLocked ? "#F59E0B" : _palette.ActiveHighlightHex);
        }
    }

    /// <summary>
    /// Diagnostic verification helper: counts how many items across Main, Level-1, and Level-2
    /// are currently rendered in the active hover-highlighted state (must ALWAYS be &lt;= 1!).
    /// </summary>
    public int CountHighlightedItems()
    {
        int c = 0;
        foreach (var n in _mainNodes) if (n.IsHighlighted) c++;
        foreach (var s in _subNodes) if (s.IsHighlighted) c++;
        foreach (var ns in _nestedSubNodes) if (ns.IsHighlighted) c++;
        return c;
    }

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
    /// All mouse messages and finger touch messages are completely ignored.
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(Win32.MA_NOACTIVATE);
        }

        if (msg is Win32.WM_POINTERENTER or Win32.WM_POINTERUPDATE or Win32.WM_POINTERDOWN
            or Win32.WM_POINTERUP or Win32.WM_POINTERLEAVE or Win32.WM_POINTERCAPTURECHANGED)
        {
            uint pointerId = Win32.GetPointerIdFromWParam(wParam);
            if (!Win32.GetPointerType(pointerId, out int pointerType) || !Win32.IsStrictlyPenPointerType(pointerType))
            {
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
                long nowMs = Environment.TickCount64;
                _lastNativePenPointerMs = nowMs;
                NativePenPointerObserved?.Invoke(pInfo.ptPixelLocation.X, pInfo.ptPixelLocation.Y, nowMs);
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

        if (msg is Win32.WM_TOUCH or Win32.WM_GESTURE or Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL
            or Win32.WM_SIZING or Win32.WM_ENTERSIZEMOVE
            or Win32.WM_RBUTTONDOWN or Win32.WM_RBUTTONUP or Win32.WM_MBUTTONDOWN or Win32.WM_MBUTTONUP)
        {
            handled = true;
            return IntPtr.Zero;
        }

        if (msg is Win32.WM_MOUSEMOVE or Win32.WM_LBUTTONDOWN or Win32.WM_LBUTTONUP)
        {
            IntPtr extra = Win32.GetMessageExtraInfo();
            if (!Win32.IsStrictlyPenMessageExtraInfo(extra))
            {
                handled = true;
                return IntPtr.Zero;
            }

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
        _activeStyle = AppSettings.NormalizeWheelStyle(_settings.WheelStyle);
        _palette = _settings.ResolveWheelPalette();
        _isOpen = true;
        _isClosingAnimation = false;
        _openedAtMs = Environment.TickCount64;
        _openSubParentIndex = -1;
        _pendingSubParentIndex = -1;
        _openNestedParentSubIndex = -1;
        _pendingNestedParentSubIndex = -1;
        _pinnedSubParentIndex = -1;
        _pinnedNestedParentSubIndex = -1;
        _currentHit = new(RingHitTester.HitKind.None, -1);
        _penTipDownOnOverlay = false;

        int hoverMs = Math.Clamp(_settings.SubRingHoverDelayMs, 40, 220);
        _subRingHoverTimer.Stop();
        _subRingHoverTimer.Interval = TimeSpan.FromMilliseconds(hoverMs);
        _nestedSubHoverTimer.Stop();
        _nestedSubHoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(45, hoverMs - 10));
        _subCollapseGraceTimer.Stop();
        _nestedCollapseGraceTimer.Stop();
        _ambientTimeSeconds = 0.0;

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
            _ringOpenSpring = new Spring1D(0.74) { Velocity = 2.8 };
            _ringOpacitySpring = new Spring1D(0.0);
            ApplyRingRootTransform();
        }

        if (!IsVisible) Show();
        Topmost = true;
        if (Hwnd != IntPtr.Zero)
        {
            // Guarantee ActionRingWindow ALWAYS sits above TouchShieldWindow in Topmost Z-order!
            Win32.SetWindowPos(Hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
        }
        if (!_settings.ReducedMotion || UsesFloatingBubblesMotion) StartRenderLoop();
    }

    public void HideRing(string reason, bool immediate = false)
    {
        if (!_isOpen && !_isClosingAnimation) return;

        _subRingHoverTimer.Stop();
        _nestedSubHoverTimer.Stop();
        _subCollapseGraceTimer.Stop();
        _nestedCollapseGraceTimer.Stop();
        _pendingSubParentIndex = -1;
        _pendingNestedParentSubIndex = -1;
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
        _openNestedParentSubIndex = -1;
        _pendingNestedParentSubIndex = -1;
        _pinnedSubParentIndex = -1;
        _pinnedNestedParentSubIndex = -1;
        _currentHit = new(RingHitTester.HitKind.None, -1);
        _penTipDownOnOverlay = false;
        StopRenderLoop();
        SubRingLayer.Children.Clear();
        ExitingSubRingLayer.Children.Clear();
        NestedSubRingLayer.Children.Clear();
        ExitingNestedSubRingLayer.Children.Clear();
        _subNodes.Clear();
        _exitingSubNodes.Clear();
        _nestedSubNodes.Clear();
        _exitingNestedSubNodes.Clear();
        Topmost = false;
        Hide();
        RingDismissed?.Invoke(reason);
    }

    /// <summary>
    /// Deterministic preview helper for automated visual &amp; single-hover verification.
    /// </summary>
    public void ForceOpenSubRingForPreview(int parentIndex, int nestedSubIndex = -1)
    {
        if (parentIndex < 0 || parentIndex >= _mainNodes.Count) return;

        OpenSubRing(parentIndex);
        foreach (var sn in _subNodes)
        {
            sn.AgeSeconds = 1.0;
            sn.FanSpring.Snap(1.0);
            sn.ScaleSpring.Snap(1.0);
            ApplySubNodeTransform(sn);
            sn.RootVisual.Opacity = 1.0;
        }

        if (nestedSubIndex >= 0 && nestedSubIndex < _subNodes.Count && _subNodes[nestedSubIndex].Item.HasNestedSubItems)
        {
            OpenNestedSubRing(nestedSubIndex);
            foreach (var nn in _nestedSubNodes)
            {
                nn.AgeSeconds = 1.0;
                nn.FanSpring.Snap(1.0);
                nn.ScaleSpring.Snap(1.0);
                ApplySubNodeTransform(nn);
                nn.RootVisual.Opacity = 1.0;
            }
            _currentHit = new(RingHitTester.HitKind.NestedSubBubble, 0);
            OnHitChanged(new(RingHitTester.HitKind.None, -1), _currentHit);
        }
        else if (_subNodes.Count > 0)
        {
            _currentHit = new(RingHitTester.HitKind.SubBubble, 0);
            OnHitChanged(new(RingHitTester.HitKind.None, -1), _currentHit);
        }
        else
        {
            _currentHit = new(RingHitTester.HitKind.MainBubble, parentIndex);
            OnHitChanged(new(RingHitTester.HitKind.None, -1), _currentHit);
        }

        _ringOpenSpring.Snap(1.0);
        _ringOpacitySpring.Snap(_settings.RingOpacity);
        ApplyRingRootTransform();
        StopRenderLoop();
    }

    private void ApplyTooltipTheme()
    {
        var baseCol = ParseHex(_palette.BaseHex, Color.FromRgb(19, 25, 36));
        var borderCol = ParseHex(_palette.BorderHex, Color.FromRgb(82, 101, 130));
        var txtCol = ParseHex(_palette.TextPrimaryHex, Colors.White);
        var subCol = ParseHex(_palette.TextSecondaryHex, Color.FromRgb(184, 199, 220));

        TooltipBgBrush.Color = Color.FromArgb(248, baseCol.R, baseCol.G, baseCol.B);
        TooltipPill.BorderBrush = new SolidColorBrush(Color.FromArgb(180, borderCol.R, borderCol.G, borderCol.B));
        TooltipPill.BorderThickness = new Thickness(1.3);
        TooltipPrimary.Foreground = new SolidColorBrush(txtCol);
        TooltipSecondary.Foreground = new SolidColorBrush(subCol);
    }

    private void BuildMainRing(double scale)
    {
        MainRingLayer.Children.Clear();
        SubRingLayer.Children.Clear();
        ExitingSubRingLayer.Children.Clear();
        NestedSubRingLayer.Children.Clear();
        ExitingNestedSubRingLayer.Children.Clear();
        _mainNodes.Clear();
        _subNodes.Clear();
        _exitingSubNodes.Clear();
        _nestedSubNodes.Clear();
        _exitingNestedSubNodes.Clear();
        TooltipPill.Visibility = Visibility.Collapsed;

        _ringRootScale = new ScaleTransform(1, 1, _centerX, _centerY);
        MainRingLayer.RenderTransform = _ringRootScale;
        SubRingLayer.RenderTransform = _ringRootScale;
        ExitingSubRingLayer.RenderTransform = _ringRootScale;
        NestedSubRingLayer.RenderTransform = _ringRootScale;
        ExitingNestedSubRingLayer.RenderTransform = _ringRootScale;

        double ringRadius = RingGeometry.MainRingRadius * scale;
        double bubbleSize = RingGeometry.MainBubbleSize * scale;
        double hubSize = (_settings.ShowCenterReadout ? 94.0 : 52.0) * scale;

        var baseCol = ParseHex(_palette.BaseHex, Color.FromRgb(19, 25, 36));
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(28, 36, 52));
        var altCol = ParseHex(_palette.AltSegmentHex, surfCol);
        var borderCol = ParseHex(_palette.BorderHex, Color.FromRgb(82, 101, 130));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(203, 213, 225));
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(37, 116, 245));

        double segOuterR = ringRadius + bubbleSize * 0.62;
        double segInnerR = ringRadius - bubbleSize * 0.54;

        // Distinct architectural backdrop per WheelVisualStyle (NOT just recolors!)
        BuildStyleBackdrop(ringRadius, segInnerR, segOuterR, scale, baseCol, borderCol, segCol, activeCol);

        int count = Math.Max(1, _items.Count);
        double sliceDeg = 360.0 / count;
        double gapDeg = _activeStyle == WheelVisualStyle.SegmentedArc ? 3.8 : 2.6;

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            double centerDeg = -90.0 + i * sliceDeg;
            var pos = RingGeometry.GetMainSlotCenter(_centerX, _centerY, i, _items.Count, ringRadius);
            bool isAlt = _palette.AlternatingIconSegments && (i % 2 == 1);

            MainSlotNode node = _activeStyle switch
            {
                WheelVisualStyle.SegmentedArc or WheelVisualStyle.IconSignature =>
                    CreateSegmentedArcNode(i, item, pos.X, pos.Y, segInnerR, segOuterR, centerDeg, sliceDeg - gapDeg, scale, isAlt ? altCol : surfCol, borderCol, segCol, activeCol, isAlt),

                WheelVisualStyle.PrecisionDials =>
                    CreateOctagonDialNode(i, item, pos.X, pos.Y, centerDeg, bubbleSize * 1.04, scale, surfCol, borderCol, activeCol),

                _ => // MinimalOpen (Default), FloatingBubbles, RealAppIcons
                    CreateFloatingNode(i, item, pos.X, pos.Y, centerDeg, bubbleSize, scale, surfCol, borderCol, activeCol)
            };

            node.FloatPhase = i * 0.85;
            _mainNodes.Add(node);
            MainRingLayer.Children.Add(node.RootVisual);
        }

        BuildCenterHub(hubSize, scale, baseCol, borderCol, activeCol);
        RefreshAllHighlightStates();
    }

    private void BuildStyleBackdrop(
        double ringRadius, double segInnerR, double segOuterR, double scale,
        Color baseCol, Color borderCol, Color segCol, Color activeCol)
    {
        if (_activeStyle == WheelVisualStyle.IconSignature)
        {
            double housingOuterR = segOuterR + 6.5 * scale;
            double housingInnerR = segInnerR - 4.0 * scale;
            var housingGeo = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(_centerX, _centerY), housingOuterR, housingOuterR),
                new EllipseGeometry(new Point(_centerX, _centerY), housingInnerR, housingInnerR));

            MainRingLayer.Children.Add(new Path
            {
                Data = housingGeo,
                Fill = new SolidColorBrush(Color.FromArgb(245, baseCol.R, baseCol.G, baseCol.B)),
                Stroke = new SolidColorBrush(Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.4,
                Effect = CreateSoftShadow(18, 4, _palette.IsLight ? 0.16 : 0.36)
            });
        }
        else if (_activeStyle == WheelVisualStyle.FloatingBubbles)
        {
            // Airy translucent bubble orbit halo — gentle floating atmosphere with zero neon glow
            double haloR = ringRadius;
            var orbitHalo = new Ellipse
            {
                Width = haloR * 2.0,
                Height = haloR * 2.0,
                Stroke = new SolidColorBrush(Color.FromArgb(_palette.IsLight ? (byte)80 : (byte)65, activeCol.R, activeCol.G, activeCol.B)),
                StrokeThickness = 1.2,
                StrokeDashArray = [3, 6]
            };
            Canvas.SetLeft(orbitHalo, _centerX - haloR);
            Canvas.SetTop(orbitHalo, _centerY - haloR);
            MainRingLayer.Children.Add(orbitHalo);
        }
        else if (_activeStyle == WheelVisualStyle.RealAppIcons)
        {
            // Clean subtle tool-dock track tying authentic Xournal++ Lucide icon cards together
            double bandOut = ringRadius + 16.0 * scale;
            double bandIn = ringRadius - 16.0 * scale;
            var trackGeo = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(_centerX, _centerY), bandOut, bandOut),
                new EllipseGeometry(new Point(_centerX, _centerY), bandIn, bandIn));
            MainRingLayer.Children.Add(new Path
            {
                Data = trackGeo,
                Fill = new SolidColorBrush(Color.FromArgb(_palette.IsLight ? (byte)110 : (byte)95, baseCol.R, baseCol.G, baseCol.B)),
                Stroke = new SolidColorBrush(Color.FromArgb(85, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.0
            });
        }
        else if (_activeStyle == WheelVisualStyle.SegmentedArc)
        {
            double innerLineR = segInnerR - 3.5 * scale;
            var innerRing = new Ellipse
            {
                Width = innerLineR * 2.0,
                Height = innerLineR * 2.0,
                Stroke = new SolidColorBrush(Color.FromArgb(115, segCol.R, segCol.G, segCol.B)),
                StrokeThickness = 1.1
            };
            Canvas.SetLeft(innerRing, _centerX - innerLineR);
            Canvas.SetTop(innerRing, _centerY - innerLineR);
            MainRingLayer.Children.Add(innerRing);
        }
        // MinimalOpen & PrecisionDials stay ultra-open and frameless for max canvas visibility!
    }

    private void BuildCenterHub(double hubSize, double scale, Color baseCol, Color borderCol, Color activeCol)
    {
        _centerHubScale = new ScaleTransform(1, 1);
        _centerHubPull = new TranslateTransform(0, 0);
        _centerScaleSpring = new Spring1D(1.0);
        _centerPullXSpring = new Spring1D(0.0);
        _centerPullYSpring = new Spring1D(0.0);
        _centerOctagonBody = null;

        var hubTfGroup = new TransformGroup();
        hubTfGroup.Children.Add(_centerHubScale);
        hubTfGroup.Children.Add(_centerHubPull);

        var txtCol = ParseHex(_palette.TextPrimaryHex, Colors.White);
        var subCol = ParseHex(_palette.TextSecondaryHex, Color.FromRgb(184, 199, 220));

        var hubGrid = new Grid();

        if (_activeStyle == WheelVisualStyle.PrecisionDials)
        {
            _centerOctagonBody = new Path
            {
                Data = CreateOctagonGeometry(hubSize / 2.0, hubSize / 2.0, hubSize * 0.5),
                Fill = new SolidColorBrush(Color.FromArgb(246, baseCol.R, baseCol.G, baseCol.B)),
                Stroke = new SolidColorBrush(Color.FromArgb(185, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.6
            };
            hubGrid.Children.Add(_centerOctagonBody);
        }

        _centerCloseGlyph = new Path
        {
            Data = Geometry.Parse("M6 6 L18 18 M18 6 L6 18"),
            Stroke = new SolidColorBrush(txtCol),
            StrokeThickness = 2.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 17 * scale,
            Height = 17 * scale,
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
                FontSize = Math.Max(11.0, 12.2 * scale),
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 13.5 * scale,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MaxHeight = 42 * scale,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = hubSize - 10 * scale,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _centerReadoutSub = new TextBlock
            {
                Foreground = new SolidColorBrush(subCol),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(9.2, 9.8 * scale),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = hubSize - 16 * scale,
                Margin = new Thickness(0, 2, 0, 0),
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

        double cornerR = _activeStyle == WheelVisualStyle.RealAppIcons ? 18.0 * scale : hubSize / 2.0;
        bool isOctagon = _activeStyle == WheelVisualStyle.PrecisionDials;

        _centerHub = new Border
        {
            Width = hubSize,
            Height = hubSize,
            CornerRadius = new CornerRadius(cornerR),
            Background = isOctagon
                ? Brushes.Transparent
                : new SolidColorBrush(Color.FromArgb(246, baseCol.R, baseCol.G, baseCol.B)),
            BorderBrush = isOctagon
                ? Brushes.Transparent
                : new SolidColorBrush(Color.FromArgb(170, borderCol.R, borderCol.G, borderCol.B)),
            BorderThickness = new Thickness(isOctagon ? 0 : 1.5),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = hubTfGroup,
            Effect = CreateSoftShadow(12, 3, _palette.IsLight ? 0.16 : 0.30),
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
        Color surfCol, Color borderCol, Color segCol, Color activeCol, bool isAltIconSegment)
    {
        bool isScrollLocked = item.IsScrollLockSlot && _scrollZoomLocked;
        bool isActiveTool = IsMainItemActive(item);

        double startDeg = centerDeg - sweepDeg * 0.5;
        double endDeg = centerDeg + sweepDeg * 0.5;

        var wedgeBodyGeo = CreateAnnularArcGeometry(_centerX, _centerY, innerR, outerR, startDeg, endDeg);
        var outerTickGeo = CreateAnnularArcGeometry(_centerX, _centerY, outerR - 4.4 * scale, outerR, startDeg + 0.5, endDeg - 0.5);

        var wedgeBody = new Path
        {
            Data = wedgeBodyGeo,
            Fill = new SolidColorBrush(surfCol),
            Stroke = new SolidColorBrush(Color.FromArgb(135, borderCol.R, borderCol.G, borderCol.B)),
            StrokeThickness = 1.15,
            Effect = _activeStyle == WheelVisualStyle.SegmentedArc ? CreateSoftShadow(10, 2, _palette.IsLight ? 0.12 : 0.28) : null
        };

        var outerTick = new Path
        {
            Data = outerTickGeo,
            Fill = new SolidColorBrush(isAltIconSegment
                ? Color.FromArgb(225, activeCol.R, activeCol.G, activeCol.B)
                : Color.FromArgb(165, segCol.R, segCol.G, segCol.B))
        };

        var (iconVisual, isGemini) = BuildMainIconPath(item, isScrollLocked, scale);
        var iconHolder = BuildMainIconContent(item, iconVisual, activeCol, isActiveTool, scale, out var activeOnBadge, out var activeDot);

        double boxSz = 46 * scale;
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
            ShapeBody = wedgeBody,
            OuterTick = outerTick,
            ActiveOnBadge = activeOnBadge,
            ActiveDot = activeDot,
            IconPath = iconVisual,
            ScaleTf = scaleTf,
            PullTf = pullTf,
            AnchorX = anchorX,
            AnchorY = anchorY,
            CenterDeg = centerDeg,
            IsActiveTool = isActiveTool,
            IsGeminiIcon = isGemini,
            IsAltIconSegment = isAltIconSegment
        };
    }

    private MainSlotNode CreateOctagonDialNode(
        int index, RingMainItem item, double anchorX, double anchorY, double centerDeg,
        double size, double scale, Color surfCol, Color borderCol, Color activeCol)
    {
        bool isScrollLocked = item.IsScrollLockSlot && _scrollZoomLocked;
        bool isActiveTool = IsMainItemActive(item);

        var (iconVisual, isGemini) = BuildMainIconPath(item, isScrollLocked, scale);
        var content = BuildMainIconContent(item, iconVisual, activeCol, isActiveTool, scale, out var activeOnBadge, out var activeDot);

        var octBody = new Path
        {
            Data = CreateOctagonGeometry(size / 2.0, size / 2.0, size * 0.5),
            Fill = new SolidColorBrush(surfCol),
            Stroke = new SolidColorBrush(Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
            StrokeThickness = 1.45,
            Effect = CreateSoftShadow(10, 2, _palette.IsLight ? 0.14 : 0.28)
        };

        var scaleTf = new ScaleTransform(1.0, 1.0);
        var pullTf = new TranslateTransform(0.0, 0.0);
        var tfGroup = new TransformGroup();
        tfGroup.Children.Add(scaleTf);
        tfGroup.Children.Add(pullTf);

        var grid = new Grid
        {
            Width = size,
            Height = size,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = tfGroup
        };
        grid.Children.Add(octBody);
        grid.Children.Add(content);
        AutomationProperties.SetName(grid, item.Label);

        Canvas.SetLeft(grid, anchorX - size / 2.0);
        Canvas.SetTop(grid, anchorY - size / 2.0);

        return new MainSlotNode
        {
            Index = index,
            Item = item,
            RootVisual = grid,
            ShapeBody = octBody,
            ActiveOnBadge = activeOnBadge,
            ActiveDot = activeDot,
            IconPath = iconVisual,
            ScaleTf = scaleTf,
            PullTf = pullTf,
            AnchorX = anchorX,
            AnchorY = anchorY,
            CenterDeg = centerDeg,
            IsActiveTool = isActiveTool,
            IsGeminiIcon = isGemini,
            IsAltIconSegment = false
        };
    }

    private MainSlotNode CreateFloatingNode(
        int index, RingMainItem item, double anchorX, double anchorY, double centerDeg,
        double size, double scale, Color surfCol, Color borderCol, Color activeCol)
    {
        bool isScrollLocked = item.IsScrollLockSlot && _scrollZoomLocked;
        bool isActiveTool = IsMainItemActive(item);

        var (iconVisual, isGemini) = BuildMainIconPath(item, isScrollLocked, scale);
        var content = BuildMainIconContent(item, iconVisual, activeCol, isActiveTool, scale, out var activeOnBadge, out var activeDot);

        if (_activeStyle == WheelVisualStyle.FloatingBubbles)
        {
            // Glossy translucent top bubble highlight crescent (gives unmistakable floating glass bubble feel!)
            content.Children.Insert(0, new Border
            {
                Width = size * 0.56,
                Height = size * 0.22,
                CornerRadius = new CornerRadius(size * 0.2),
                Background = new SolidColorBrush(Color.FromArgb(_palette.IsLight ? (byte)165 : (byte)52, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4 * scale, 0, 0),
                IsHitTestVisible = false
            });
        }
        else if (_activeStyle == WheelVisualStyle.RealAppIcons)
        {
            // Authentic crisp Xournal++ app toolbar accent tab along top edge
            content.Children.Add(new Border
            {
                Width = 14 * scale,
                Height = 2.4 * scale,
                CornerRadius = new CornerRadius(1.2),
                Background = new SolidColorBrush(Color.FromArgb(165, activeCol.R, activeCol.G, activeCol.B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3 * scale, 0, 0),
                IsHitTestVisible = false
            });
        }

        var scaleTf = new ScaleTransform(1.0, 1.0);
        var pullTf = new TranslateTransform(0.0, 0.0);
        var tfGroup = new TransformGroup();
        tfGroup.Children.Add(scaleTf);
        tfGroup.Children.Add(pullTf);

        double nodeSize = _activeStyle == WheelVisualStyle.FloatingBubbles ? size * 1.06 : size * 1.02;
        double cornerR = _activeStyle == WheelVisualStyle.RealAppIcons ? 13.0 * scale : nodeSize * 0.5;
        byte bgAlpha = _activeStyle == WheelVisualStyle.FloatingBubbles
            ? (_palette.IsLight ? (byte)230 : (byte)216)
            : (byte)255;

        var border = new Border
        {
            Width = nodeSize,
            Height = nodeSize,
            CornerRadius = new CornerRadius(cornerR),
            Background = new SolidColorBrush(Color.FromArgb(bgAlpha, surfCol.R, surfCol.G, surfCol.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(175, borderCol.R, borderCol.G, borderCol.B)),
            BorderThickness = new Thickness(_activeStyle == WheelVisualStyle.FloatingBubbles ? 1.65 : 1.4),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = tfGroup,
            Effect = CreateSoftShadow(_activeStyle == WheelVisualStyle.FloatingBubbles ? 16 : 12, 3, _palette.IsLight ? 0.16 : 0.32),
            Child = content
        };
        AutomationProperties.SetName(border, item.Label);
        Canvas.SetLeft(border, anchorX - nodeSize / 2.0);
        Canvas.SetTop(border, anchorY - nodeSize / 2.0);

        return new MainSlotNode
        {
            Index = index,
            Item = item,
            RootVisual = border,
            TileBorder = border,
            ActiveOnBadge = activeOnBadge,
            ActiveDot = activeDot,
            IconPath = iconVisual,
            ScaleTf = scaleTf,
            PullTf = pullTf,
            AnchorX = anchorX,
            AnchorY = anchorY,
            CenterDeg = centerDeg,
            IsActiveTool = isActiveTool,
            IsGeminiIcon = isGemini,
            IsAltIconSegment = false
        };
    }

    private (Path Icon, bool IsGemini) BuildMainIconPath(RingMainItem item, bool isScrollLocked, double scale)
    {
        string iconPath = item.IsScrollLockSlot
            ? IconLibrary.GetPath(_scrollZoomLocked ? "lock_closed" : "lock_open", UsesRealAppIcons)
            : item.ResolveIconPath(UsesRealAppIcons);

        bool isGemini = string.Equals(item.IconKey, "gemini", StringComparison.OrdinalIgnoreCase);
        var primaryText = ParseHex(_palette.TextPrimaryHex, Color.FromRgb(248, 250, 252));
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(76, 154, 255));
        var iconStroke = isScrollLocked
            ? Color.FromRgb(245, 158, 11)
            : (isGemini ? activeCol : primaryText);

        var path = new Path
        {
            Data = Geometry.Parse(iconPath),
            Stroke = new SolidColorBrush(iconStroke),
            Fill = isGemini ? new SolidColorBrush(Color.FromArgb(225, activeCol.R, activeCol.G, activeCol.B)) : Brushes.Transparent,
            StrokeThickness = isGemini ? 1.35 : (UsesRealAppIcons ? 1.95 : 2.0),
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = (UsesRealAppIcons ? 23.0 : 22.0) * scale,
            Height = (UsesRealAppIcons ? 23.0 : 22.0) * scale,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return (path, isGemini);
    }

    private Grid BuildMainIconContent(
        RingMainItem item, Path iconVisual, Color accent, bool isActiveTool, double scale,
        out Border? activeOnBadge, out Ellipse? activeDot)
    {
        activeOnBadge = null;
        activeDot = null;
        var grid = new Grid();
        grid.Children.Add(iconVisual);

        var contrastRingColor = _palette.IsLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(255, 255, 255);

        // Subtle ink swatch for Pen with contrasting border so black/white inks stay unmistakable
        if (item.Id == "pen" && _xournalState.PenColor >= 0)
        {
            grid.Children.Add(new Ellipse
            {
                Width = 9.5 * scale,
                Height = 9.5 * scale,
                Fill = new SolidColorBrush(IntToColor(_xournalState.PenColor)),
                Stroke = new SolidColorBrush(contrastRingColor),
                StrokeThickness = 1.4,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4 * scale, 4 * scale)
            });
        }

        // Unmistakable "ON" badge for Pen/Touch Lock when active (without violating strict single-hover!)
        if (item.IsScrollLockSlot)
        {
            activeOnBadge = CreateActiveOnBadge(Color.FromRgb(245, 158, 11), Color.FromRgb(15, 23, 42), scale);
            activeOnBadge.Visibility = _scrollZoomLocked ? Visibility.Visible : Visibility.Collapsed;
            grid.Children.Add(activeOnBadge);
        }
        else
        {
            activeDot = new Ellipse
            {
                Width = 6.5 * scale,
                Height = 6.5 * scale,
                Fill = new SolidColorBrush(accent),
                Stroke = new SolidColorBrush(contrastRingColor),
                StrokeThickness = 1.2,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4 * scale, 4 * scale, 0),
                Visibility = isActiveTool ? Visibility.Visible : Visibility.Collapsed
            };
            grid.Children.Add(activeDot);
        }

        // Crisp sub-menu indicator with contrasting border so it NEVER disappears on pure black or pure white!
        if (item.SubItems.Count > 0)
        {
            grid.Children.Add(new Border
            {
                Width = 10.5 * scale,
                Height = 3.4 * scale,
                CornerRadius = new CornerRadius(1.7),
                Background = new SolidColorBrush(accent),
                BorderBrush = new SolidColorBrush(Color.FromArgb(220, contrastRingColor.R, contrastRingColor.G, contrastRingColor.B)),
                BorderThickness = new Thickness(0.85),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 3.5 * scale)
            });
        }

        return grid;
    }

    private Border CreateActiveOnBadge(Color bgColor, Color fgColor, double scale)
    {
        return new Border
        {
            Background = new SolidColorBrush(bgColor),
            BorderBrush = new SolidColorBrush(_palette.IsLight ? Color.FromRgb(15, 23, 42) : Colors.White),
            BorderThickness = new Thickness(1.0),
            CornerRadius = new CornerRadius(5 * scale),
            Padding = new Thickness(3.2 * scale, 0.4 * scale, 3.2 * scale, 0.6 * scale),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1.5 * scale, 1.5 * scale, 0),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "ON",
                Foreground = new SolidColorBrush(fgColor),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(7.2, 7.6 * scale),
                FontWeight = FontWeights.ExtraBold,
                LineHeight = Math.Max(8.5, 9.0 * scale)
            }
        };
    }

    private void OpenSubRing(int parentIndex)
    {
        if (_openSubParentIndex == parentIndex) return;
        CloseNestedSubRingAnimated();
        CloseSubRingAnimated();

        if (parentIndex < 0 || parentIndex >= _mainNodes.Count) return;
        var parent = _mainNodes[parentIndex];
        if (parent.Item.SubItems.Count == 0) return;

        _openSubParentIndex = parentIndex;

        var slots = RingGeometry.GetConcentricSubArcs(
            _centerX, _centerY,
            parent.CenterDeg,
            parent.Item.SubItems.Count,
            depth: 1,
            0, 0, _workWidth, _workHeight,
            _activeScale,
            allowInnerFold: true);

        for (int i = 0; i < parent.Item.SubItems.Count; i++)
        {
            var sub = parent.Item.SubItems[i];
            var slot = slots[i];
            var node = CreateSubArcNode(i, depth: 1, sub, slot, parent.AnchorX, parent.AnchorY);
            _subNodes.Add(node);
            SubRingLayer.Children.Add(node.RootVisual);
        }

        RefreshCenterHubForInnerFold();
        RefreshAllHighlightStates();
    }

    private void OpenNestedSubRing(int parentSubIndex)
    {
        if (_openNestedParentSubIndex == parentSubIndex) return;
        CloseNestedSubRingAnimated();

        if (parentSubIndex < 0 || parentSubIndex >= _subNodes.Count) return;
        var parentSub = _subNodes[parentSubIndex];
        if (!parentSub.Item.HasNestedSubItems) return;

        _openNestedParentSubIndex = parentSubIndex;
        bool level1IsInside = _subNodes.Any(s => s.Slot.IsInnerFold);

        var slots = RingGeometry.GetConcentricSubArcs(
            _centerX, _centerY,
            parentSub.Slot.CenterDeg,
            parentSub.Item.SubItems.Count,
            depth: 2,
            0, 0, _workWidth, _workHeight,
            _activeScale,
            allowInnerFold: !level1IsInside);

        for (int i = 0; i < parentSub.Item.SubItems.Count; i++)
        {
            var nested = parentSub.Item.SubItems[i];
            var slot = slots[i];
            var node = CreateSubArcNode(i, depth: 2, nested, slot, parentSub.Slot.AnchorX, parentSub.Slot.AnchorY);
            _nestedSubNodes.Add(node);
            NestedSubRingLayer.Children.Add(node.RootVisual);
        }

        RefreshCenterHubForInnerFold();
        RefreshAllHighlightStates();
    }

    private void CloseSubRingAnimated()
    {
        CloseNestedSubRingAnimated();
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
                    SubRingLayer.Children.Remove(sn.RootVisual);
                    ExitingSubRingLayer.Children.Add(sn.RootVisual);
                    _exitingSubNodes.Add(sn);
                }
                _subNodes.Clear();
                StartRenderLoop();
            }
        }
        _openSubParentIndex = -1;
        RefreshCenterHubForInnerFold();
    }

    private void CloseNestedSubRingAnimated()
    {
        if (_nestedSubNodes.Count > 0)
        {
            if (_settings.ReducedMotion)
            {
                NestedSubRingLayer.Children.Clear();
                _nestedSubNodes.Clear();
            }
            else
            {
                foreach (var nn in _nestedSubNodes)
                {
                    NestedSubRingLayer.Children.Remove(nn.RootVisual);
                    ExitingNestedSubRingLayer.Children.Add(nn.RootVisual);
                    _exitingNestedSubNodes.Add(nn);
                }
                _nestedSubNodes.Clear();
                StartRenderLoop();
            }
        }
        _openNestedParentSubIndex = -1;
        _pendingNestedParentSubIndex = -1;
        _nestedSubHoverTimer.Stop();
        RefreshCenterHubForInnerFold();
    }

    private SubArcNode CreateSubArcNode(int index, int depth, RingSubItem sub, RingGeometry.SubArcSlot slot, double originX, double originY)
    {
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(37, 116, 245));
        var borderCol = ParseHex(_palette.BorderHex, Color.FromRgb(82, 101, 130));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(203, 213, 225));
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(28, 36, 52));
        var baseCol = ParseHex(_palette.BaseHex, Color.FromRgb(19, 25, 36));
        var txtCol = ParseHex(_palette.TextPrimaryHex, Color.FromRgb(248, 250, 252));

        var slotSurface = depth >= 2 ? BlendColor(baseCol, surfCol, 0.72) : surfCol;
        bool isActive = IsSubItemActive(sub);
        bool isToggleKind = !string.IsNullOrEmpty(sub.ActiveMatchToggle) || !string.IsNullOrEmpty(sub.ActiveMatchDrawingType);

        var contentGrid = BuildSubItemContent(sub, txtCol, activeCol, _activeScale, isActive, isToggleKind,
            out var iconPath, out var badgeLabel, out var sizeDot, out var activeOnBadge);
        double startOffsetX = (originX - slot.AnchorX) * 0.40;
        double startOffsetY = (originY - slot.AnchorY) * 0.40;
        double floatPhase = (depth * 2.1) + (index * 0.72);

        if (UsesSegmentedWedges)
        {
            var wedgeGeo = CreateAnnularArcGeometry(_centerX, _centerY, slot.InnerR, slot.OuterR, slot.StartDeg, slot.EndDeg);
            double tickThickness = (slot.IsInnerFold ? 3.0 : 3.8) * _activeScale;
            var tickGeo = slot.IsInnerFold
                ? CreateAnnularArcGeometry(_centerX, _centerY, slot.InnerR, slot.InnerR + tickThickness, slot.StartDeg + 0.4, slot.EndDeg - 0.4)
                : CreateAnnularArcGeometry(_centerX, _centerY, slot.OuterR - tickThickness, slot.OuterR, slot.StartDeg + 0.4, slot.EndDeg - 0.4);

            var wedgeBody = new Path
            {
                Data = wedgeGeo,
                Fill = new SolidColorBrush(slotSurface),
                Stroke = new SolidColorBrush(Color.FromArgb(145, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.15,
                Effect = CreateSoftShadow(10, 2, _palette.IsLight ? 0.13 : 0.28)
            };

            var outerTick = new Path
            {
                Data = tickGeo,
                Fill = new SolidColorBrush(sub.HasNestedSubItems
                    ? Color.FromArgb(215, activeCol.R, activeCol.G, activeCol.B)
                    : Color.FromArgb(150, segCol.R, segCol.G, segCol.B))
            };

            double boxSz = (slot.IsInnerFold ? 34.0 : 40.0) * _activeScale;
            contentGrid.Width = boxSz;
            contentGrid.Height = boxSz;
            Canvas.SetLeft(contentGrid, slot.AnchorX - boxSz / 2.0);
            Canvas.SetTop(contentGrid, slot.AnchorY - boxSz / 2.0);

            var scaleTf = new ScaleTransform(0.76, 0.76, slot.AnchorX, slot.AnchorY);
            var offsetTf = new TranslateTransform(startOffsetX, startOffsetY);
            var tfGroup = new TransformGroup();
            tfGroup.Children.Add(scaleTf);
            tfGroup.Children.Add(offsetTf);

            var container = new Canvas { Opacity = 0.0, RenderTransform = tfGroup };
            container.Children.Add(wedgeBody);
            container.Children.Add(outerTick);
            container.Children.Add(contentGrid);
            AutomationProperties.SetName(container, sub.Label);

            return new SubArcNode
            {
                Index = index, Depth = depth, Item = sub, RootVisual = container,
                ShapeBody = wedgeBody, OuterTick = outerTick, ActiveOnBadge = activeOnBadge,
                IconPath = iconPath, BadgeLabel = badgeLabel, SizeDot = sizeDot,
                ScaleTf = scaleTf, OffsetTf = offsetTf, Slot = slot,
                OriginX = originX, OriginY = originY, IsActiveTool = isActive, IsToggleKind = isToggleKind,
                DelaySeconds = index * 0.008, FloatPhase = floatPhase
            };
        }
        else if (_activeStyle == WheelVisualStyle.PrecisionDials)
        {
            double tileSize = (slot.IsInnerFold ? 36.0 : 44.0) * _activeScale;
            var octBody = new Path
            {
                Data = CreateOctagonGeometry(tileSize / 2.0, tileSize / 2.0, tileSize * 0.5),
                Fill = new SolidColorBrush(slotSurface),
                Stroke = new SolidColorBrush(Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.35,
                Effect = CreateSoftShadow(10, 2, _palette.IsLight ? 0.14 : 0.28)
            };

            var scaleTf = new ScaleTransform(0.76, 0.76);
            var offsetTf = new TranslateTransform(startOffsetX, startOffsetY);
            var tfGroup = new TransformGroup();
            tfGroup.Children.Add(scaleTf);
            tfGroup.Children.Add(offsetTf);

            var grid = new Grid
            {
                Width = tileSize, Height = tileSize, Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = tfGroup
            };
            grid.Children.Add(octBody);
            grid.Children.Add(contentGrid);
            AutomationProperties.SetName(grid, sub.Label);
            Canvas.SetLeft(grid, slot.AnchorX - tileSize / 2.0);
            Canvas.SetTop(grid, slot.AnchorY - tileSize / 2.0);

            return new SubArcNode
            {
                Index = index, Depth = depth, Item = sub, RootVisual = grid,
                ShapeBody = octBody, ActiveOnBadge = activeOnBadge,
                IconPath = iconPath, BadgeLabel = badgeLabel, SizeDot = sizeDot,
                ScaleTf = scaleTf, OffsetTf = offsetTf, Slot = slot,
                OriginX = originX, OriginY = originY, IsActiveTool = isActive, IsToggleKind = isToggleKind,
                DelaySeconds = index * 0.008, FloatPhase = floatPhase
            };
        }
        else
        {
            // MinimalOpen (Default), FloatingBubbles, RealAppIcons -> crisp floating circular or tool-card sub-medallions!
            double tileSize = (slot.IsInnerFold ? 36.0 : (_activeStyle == WheelVisualStyle.FloatingBubbles ? 46.0 : 44.0)) * _activeScale;
            double radius = _activeStyle == WheelVisualStyle.RealAppIcons ? 11.5 * _activeScale : tileSize * 0.5;
            byte bgAlpha = _activeStyle == WheelVisualStyle.FloatingBubbles
                ? (_palette.IsLight ? (byte)230 : (byte)216)
                : (byte)255;

            if (_activeStyle == WheelVisualStyle.FloatingBubbles)
            {
                contentGrid.Children.Insert(0, new Border
                {
                    Width = tileSize * 0.54,
                    Height = tileSize * 0.20,
                    CornerRadius = new CornerRadius(tileSize * 0.18),
                    Background = new SolidColorBrush(Color.FromArgb(_palette.IsLight ? (byte)160 : (byte)48, 255, 255, 255)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3 * _activeScale, 0, 0),
                    IsHitTestVisible = false
                });
            }

            var scaleTf = new ScaleTransform(0.74, 0.74);
            var offsetTf = new TranslateTransform(startOffsetX, startOffsetY);
            var tfGroup = new TransformGroup();
            tfGroup.Children.Add(scaleTf);
            tfGroup.Children.Add(offsetTf);

            var border = new Border
            {
                Width = tileSize,
                Height = tileSize,
                CornerRadius = new CornerRadius(radius),
                Background = new SolidColorBrush(Color.FromArgb(bgAlpha, slotSurface.R, slotSurface.G, slotSurface.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                BorderThickness = new Thickness(1.4),
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = tfGroup,
                Effect = CreateSoftShadow(11, 2, _palette.IsLight ? 0.15 : 0.28),
                Child = contentGrid
            };
            AutomationProperties.SetName(border, sub.Label);
            Canvas.SetLeft(border, slot.AnchorX - tileSize / 2.0);
            Canvas.SetTop(border, slot.AnchorY - tileSize / 2.0);

            return new SubArcNode
            {
                Index = index, Depth = depth, Item = sub, RootVisual = border,
                TileBorder = border, ActiveOnBadge = activeOnBadge,
                IconPath = iconPath, BadgeLabel = badgeLabel, SizeDot = sizeDot,
                ScaleTf = scaleTf, OffsetTf = offsetTf, Slot = slot,
                OriginX = originX, OriginY = originY, IsActiveTool = isActive, IsToggleKind = isToggleKind,
                DelaySeconds = index * 0.008, FloatPhase = floatPhase
            };
        }
    }

    private Grid BuildSubItemContent(
        RingSubItem sub, Color txtCol, Color activeCol, double scale, bool isActive, bool isToggleKind,
        out Path? iconPath, out TextBlock? badgeLabel, out Ellipse? sizeDot, out Border? activeOnBadge)
    {
        iconPath = null;
        badgeLabel = null;
        sizeDot = null;
        activeOnBadge = null;
        var grid = new Grid();
        var contrastRingColor = _palette.IsLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(255, 255, 255);

        if (!string.IsNullOrEmpty(sub.SwatchHex))
        {
            var swatchCol = ParseHex(sub.SwatchHex, Colors.White);
            grid.Children.Add(new Ellipse
            {
                Width = 20 * scale,
                Height = 20 * scale,
                Fill = new SolidColorBrush(swatchCol),
                Stroke = new SolidColorBrush(isActive ? activeCol : (_palette.IsLight ? Color.FromArgb(200, 15, 23, 42) : Color.FromArgb(230, 255, 255, 255))),
                StrokeThickness = isActive ? 2.6 : 1.7,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        else if (sub.SizeDotDiameter > 0)
        {
            double d = Math.Clamp(sub.SizeDotDiameter, 5.0, 19.0) * scale;
            sizeDot = new Ellipse
            {
                Width = d,
                Height = d,
                Fill = new SolidColorBrush(txtCol),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(sizeDot);
        }
        else if (!string.IsNullOrEmpty(sub.IconKey))
        {
            iconPath = new Path
            {
                Data = Geometry.Parse(IconLibrary.GetPath(sub.IconKey, UsesRealAppIcons)),
                Stroke = new SolidColorBrush(txtCol),
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 18 * scale,
                Height = 18 * scale,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(iconPath);
        }
        else
        {
            badgeLabel = new TextBlock
            {
                Text = sub.BadgeText ?? sub.Label[..Math.Min(3, sub.Label.Length)],
                Foreground = new SolidColorBrush(txtCol),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = Math.Max(10.5, 11.2 * scale),
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(badgeLabel);
        }

        // Crisp contrasting-halo indicator dot for nested sub-menus (never disappears on pure black or pure white!)
        if (sub.HasNestedSubItems)
        {
            grid.Children.Add(new Ellipse
            {
                Width = 7.2 * scale,
                Height = 7.2 * scale,
                Fill = new SolidColorBrush(activeCol),
                Stroke = new SolidColorBrush(contrastRingColor),
                StrokeThickness = 1.35,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2.5 * scale, 2.5 * scale, 0)
            });
        }
        else if (isToggleKind)
        {
            var badgeBg = ParseHex(sub.AccentHex ?? _palette.ActiveHighlightHex, activeCol);
            var badgeFg = AppSettings.IsBrightHex(sub.AccentHex ?? _palette.ActiveHighlightHex)
                ? Color.FromRgb(15, 23, 42)
                : Colors.White;
            activeOnBadge = CreateActiveOnBadge(badgeBg, badgeFg, scale * 0.92);
            activeOnBadge.Visibility = isActive ? Visibility.Visible : Visibility.Collapsed;
            grid.Children.Add(activeOnBadge);
        }

        return grid;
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

        double speed = Math.Clamp(_settings.AnimationSpeed, 0.6, 1.8);
        double scaledDt = dt * speed;
        bool reduced = _settings.ReducedMotion;

        if (_isClosingAnimation)
        {
            _ringOpenSpring.Step(0.76, 720.0, 42.0, scaledDt);
            _ringOpacitySpring.Step(0.0, 640.0, 38.0, scaledDt);
            ApplyRingRootTransform();

            if (_ringOpacitySpring.Value <= 0.03)
                FinishHide(_pendingCloseReason);
            return;
        }

        bool anyActive = false;
        bool ambientFloat = UsesFloatingBubblesMotion;
        if (ambientFloat)
        {
            _ambientTimeSeconds += dt;
            anyActive = true; // Smooth ambient floating bubbles animation while wheel is open (0% CPU when closed!)
        }

        if (reduced)
        {
            _ringOpenSpring.Snap(1.0);
            _ringOpacitySpring.Snap(_settings.RingOpacity);
        }
        else
        {
            _ringOpenSpring.Step(1.0, 560.0, 31.0, scaledDt);
            _ringOpacitySpring.Step(_settings.RingOpacity, 480.0, 33.0, scaledDt);
            if (!_ringOpenSpring.IsSettled(1.0) || !_ringOpacitySpring.IsSettled(_settings.RingOpacity))
                anyActive = true;
        }
        ApplyRingRootTransform();

        bool magEnabled = _settings.MagneticPullEnabled && !reduced && _hasPointer;
        double magStrength = Math.Clamp(_settings.MagneticPullStrength, 0.0, 1.0);

        // Center hub spring
        bool centerHovered = _currentHit.Kind == RingHitTester.HitKind.CenterClose;
        bool centerPressed = _penTipDownOnOverlay && centerHovered;
        double centerTargetScale = centerPressed ? 0.94 : (centerHovered ? 1.07 : 1.0);
        var (cPullX, cPullY) = (magEnabled && centerHovered)
            ? RingHitTester.ComputeMagneticPull(_lastPointer.X, _lastPointer.Y, _centerX, _centerY, magStrength, 3.6 * _activeScale)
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
            if (!_centerScaleSpring.IsSettled(centerTargetScale) || !_centerPullXSpring.IsSettled(cPullX, 0.05) || !_centerPullYSpring.IsSettled(cPullY, 0.05))
                anyActive = true;
        }
        _centerHubScale.ScaleX = _centerScaleSpring.Value;
        _centerHubScale.ScaleY = _centerScaleSpring.Value;
        _centerHubPull.X = _centerPullXSpring.Value;
        _centerHubPull.Y = _centerPullYSpring.Value;

        // Main slots: STRICTLY only the single hovered item scales up & pulls magnetically!
        double mainHoverScale = UsesSegmentedWedges ? 1.065 : 1.13;
        double mainMaxPull = UsesSegmentedWedges ? 3.2 : 4.8;
        for (int i = 0; i < _mainNodes.Count; i++)
        {
            var n = _mainNodes[i];
            bool isHovered = _currentHit.Kind == RingHitTester.HitKind.MainBubble && _currentHit.Index == i;
            bool isPressed = _penTipDownOnOverlay && isHovered;

            double targetScale = isPressed ? 0.94 : (isHovered ? mainHoverScale : 1.0);
            var (tx, ty) = (magEnabled && isHovered)
                ? RingHitTester.ComputeMagneticPull(_lastPointer.X, _lastPointer.Y, n.AnchorX, n.AnchorY, magStrength, mainMaxPull * _activeScale)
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
                if (!n.ScaleSpring.IsSettled(targetScale) || !n.PullXSpring.IsSettled(tx, 0.05) || !n.PullYSpring.IsSettled(ty, 0.05))
                    anyActive = true;
            }

            n.ScaleTf.ScaleX = n.ScaleSpring.Value;
            n.ScaleTf.ScaleY = n.ScaleSpring.Value;
            double floatX = ambientFloat ? Math.Cos(_ambientTimeSeconds * 1.45 + n.FloatPhase) * 2.3 * _activeScale : 0.0;
            double floatY = ambientFloat ? Math.Sin(_ambientTimeSeconds * 2.05 + n.FloatPhase) * 3.4 * _activeScale : 0.0;
            n.PullTf.X = n.PullXSpring.Value + floatX;
            n.PullTf.Y = n.PullYSpring.Value + floatY;
        }

        // Level-1 & Level-2 sub-nodes
        if (StepActiveSubNodes(_subNodes, RingHitTester.HitKind.SubBubble, scaledDt, reduced, magEnabled, magStrength, ambientFloat))
            anyActive = true;
        if (StepExitingSubNodes(_exitingSubNodes, ExitingSubRingLayer, scaledDt))
            anyActive = true;
        if (StepActiveSubNodes(_nestedSubNodes, RingHitTester.HitKind.NestedSubBubble, scaledDt, reduced, magEnabled, magStrength, ambientFloat))
            anyActive = true;
        if (StepExitingSubNodes(_exitingNestedSubNodes, ExitingNestedSubRingLayer, scaledDt))
            anyActive = true;

        // Battery optimization: once every spring has settled cleanly, unhook 60/120fps rendering until next stylus input!
        // (For FloatingBubbles, loop stays active ONLY while open and unhooks immediately on FinishHide -> 0% idle CPU!)
        if (!anyActive && !_penTipDownOnOverlay)
        {
            StopRenderLoop();
        }
    }

    private bool StepActiveSubNodes(
        List<SubArcNode> nodes,
        RingHitTester.HitKind hitKind,
        double scaledDt,
        bool reduced,
        bool magEnabled,
        double magStrength,
        bool ambientFloat)
    {
        bool anyActive = ambientFloat;
        double hoverScale = UsesSegmentedWedges ? 1.07 : 1.13;
        double maxPull = UsesSegmentedWedges ? 3.2 : 4.2;

        for (int i = 0; i < nodes.Count; i++)
        {
            var sn = nodes[i];
            sn.AgeSeconds += scaledDt;
            if (!reduced && sn.AgeSeconds < sn.DelaySeconds)
            {
                anyActive = true;
                continue;
            }

            bool isHovered = _currentHit.Kind == hitKind && _currentHit.Index == i;
            bool isPressed = _penTipDownOnOverlay && isHovered;
            double targetScale = isPressed ? 0.94 : (isHovered ? hoverScale : 1.0);
            var (tx, ty) = (magEnabled && isHovered)
                ? RingHitTester.ComputeMagneticPull(_lastPointer.X, _lastPointer.Y, sn.Slot.AnchorX, sn.Slot.AnchorY, magStrength, maxPull * _activeScale)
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
                sn.FanSpring.Step(1.0, 580.0, 32.0, scaledDt);
                sn.ScaleSpring.Step(targetScale, 580.0, 31.0, scaledDt);
                sn.PullXSpring.Step(tx, 460.0, 30.0, scaledDt);
                sn.PullYSpring.Step(ty, 460.0, 30.0, scaledDt);
                if (!sn.FanSpring.IsSettled(1.0) || !sn.ScaleSpring.IsSettled(targetScale) ||
                    !sn.PullXSpring.IsSettled(tx, 0.05) || !sn.PullYSpring.IsSettled(ty, 0.05))
                    anyActive = true;
            }

            ApplySubNodeTransform(sn, ambientFloat ? _ambientTimeSeconds : 0.0, ambientFloat);
            sn.RootVisual.Opacity = Math.Clamp(sn.FanSpring.Value * 1.45, 0.0, 1.0);
        }
        return anyActive;
    }

    private static bool StepExitingSubNodes(List<SubArcNode> exiting, Canvas layer, double scaledDt)
    {
        for (int i = exiting.Count - 1; i >= 0; i--)
        {
            var en = exiting[i];
            en.FanSpring.Step(0.0, 720.0, 38.0, scaledDt);
            en.ScaleSpring.Step(0.68, 720.0, 38.0, scaledDt);
            en.PullXSpring.Step(0.0, 520.0, 30.0, scaledDt);
            en.PullYSpring.Step(0.0, 520.0, 30.0, scaledDt);

            ApplySubNodeTransform(en);
            en.RootVisual.Opacity = Math.Clamp(en.FanSpring.Value, 0.0, 1.0);

            if (en.FanSpring.Value <= 0.04)
            {
                layer.Children.Remove(en.RootVisual);
                exiting.RemoveAt(i);
            }
        }
        return exiting.Count > 0;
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
        NestedSubRingLayer.Opacity = op;
        ExitingNestedSubRingLayer.Opacity = op;
    }

    private static void ApplySubNodeTransform(SubArcNode sn, double ambientSec = 0.0, bool ambientFloat = false)
    {
        double invFan = 1.0 - sn.FanSpring.Value;
        double fx = ambientFloat ? Math.Cos(ambientSec * 1.65 + sn.FloatPhase) * 2.0 * sn.FanSpring.Value : 0.0;
        double fy = ambientFloat ? Math.Sin(ambientSec * 2.20 + sn.FloatPhase) * 2.8 * sn.FanSpring.Value : 0.0;
        sn.OffsetTf.X = (sn.OriginX - sn.Slot.AnchorX) * 0.40 * invFan + sn.PullXSpring.Value + fx;
        sn.OffsetTf.Y = (sn.OriginY - sn.Slot.AnchorY) * 0.40 * invFan + sn.PullYSpring.Value + fy;
        sn.ScaleTf.ScaleX = Math.Clamp(sn.ScaleSpring.Value, 0.35, 1.4);
        sn.ScaleTf.ScaleY = Math.Clamp(sn.ScaleSpring.Value, 0.35, 1.4);
    }

    private void HandleStylusMove(Point pt)
    {
        if (!_isOpen || _isClosingAnimation) return;

        _lastPointer = pt;
        _hasPointer = true;

        var hit = PerformRadialHitTest(pt);
        if (hit != _currentHit)
        {
            var prev = _currentHit;
            _currentHit = hit;
            OnHitChanged(prev, hit);
        }

        // Forgiving corridor + 190ms grace timer so moving Main -> Sub -> Sub-Sub NEVER collapses mid-drag!
        if (_openSubParentIndex >= 0)
        {
            if (hit.Kind is RingHitTester.HitKind.SubBubble or RingHitTester.HitKind.NestedSubBubble ||
                (hit.Kind == RingHitTester.HitKind.MainBubble && hit.Index == _openSubParentIndex) ||
                IsInsideSubCorridor(pt))
            {
                _subCollapseGraceTimer.Stop();
            }
            else if (hit.Kind == RingHitTester.HitKind.None && !_subCollapseGraceTimer.IsEnabled)
            {
                _subCollapseGraceTimer.Start();
            }
        }

        if (_openNestedParentSubIndex >= 0)
        {
            if (hit.Kind == RingHitTester.HitKind.NestedSubBubble ||
                (hit.Kind == RingHitTester.HitKind.SubBubble && hit.Index == _openNestedParentSubIndex) ||
                IsInsideNestedCorridor(pt))
            {
                _nestedCollapseGraceTimer.Stop();
            }
            else if (!_nestedCollapseGraceTimer.IsEnabled)
            {
                _nestedCollapseGraceTimer.Start();
            }
        }

        if (!_settings.ReducedMotion || UsesFloatingBubblesMotion)
            StartRenderLoop();
    }

    private void HandleStylusDown(Point pt)
    {
        if (!_isOpen || _isClosingAnimation) return;

        _lastPointer = pt;
        _hasPointer = true;

        var hit = PerformRadialHitTest(pt);
        if (hit != _currentHit)
        {
            var prev = _currentHit;
            _currentHit = hit;
            OnHitChanged(prev, hit);
        }

        _penTipDownOnOverlay = true;
        _penDownHit = hit;
        if (!_settings.ReducedMotion) StartRenderLoop();
    }

    private void HandleStylusUp(Point pt)
    {
        if (!_isOpen || _isClosingAnimation) return;
        if (!_penTipDownOnOverlay) return;
        _penTipDownOnOverlay = false;

        _lastPointer = pt;
        var upHit = PerformRadialHitTest(pt);
        var finalHit = upHit.Kind != RingHitTester.HitKind.None ? upHit : _penDownHit;
        long elapsed = Environment.TickCount64 - _openedAtMs;

        if (finalHit.Kind == RingHitTester.HitKind.NestedSubBubble && finalHit.Index >= 0 && finalHit.Index < _nestedSubNodes.Count)
        {
            var node = _nestedSubNodes[finalHit.Index];
            TriggerAction(node.Item.Action, node.Item.Label, pulseNode: () => { node.ScaleSpring.Velocity = -4.0; });
        }
        else if (finalHit.Kind == RingHitTester.HitKind.SubBubble && finalHit.Index >= 0 && finalHit.Index < _subNodes.Count)
        {
            var node = _subNodes[finalHit.Index];
            if (node.Item.HasNestedSubItems)
            {
                // Tap-to-Pin: tapping a Level-1 group (e.g. Pen Colors, Pen Size, Line Style, Shapes, Paper Style)
                // pins BOTH L1 and L2 open so navigating into the sub-sub-menu NEVER collapses or switches mid-way!
                // Tapping the same pinned group again unpins it.
                node.ScaleSpring.Velocity = -3.2;
                if (_pinnedNestedParentSubIndex == finalHit.Index && _openNestedParentSubIndex == finalHit.Index)
                {
                    _pinnedNestedParentSubIndex = -1;
                    _pinnedSubParentIndex = -1;
                    ShowSingleHoverLabel(node.Item.Label, "Unpinned", node.Item.SwatchHex ?? _palette.ActiveHighlightHex);
                }
                else
                {
                    _pinnedSubParentIndex = _openSubParentIndex;
                    _pinnedNestedParentSubIndex = finalHit.Index;
                    _subCollapseGraceTimer.Stop();
                    _nestedCollapseGraceTimer.Stop();
                    OpenNestedSubRing(finalHit.Index);
                    ShowSingleHoverLabel(node.Item.Label, "Pinned • Tap item", node.Item.SwatchHex ?? _palette.ActiveHighlightHex);
                }
                if (!_settings.ReducedMotion) StartRenderLoop();
                return;
            }
            TriggerAction(node.Item.Action, node.Item.Label, pulseNode: () => { node.ScaleSpring.Velocity = -4.0; });
        }
        else if (finalHit.Kind == RingHitTester.HitKind.MainBubble && finalHit.Index >= 0 && finalHit.Index < _mainNodes.Count)
        {
            if (elapsed < 60) return;
            var node = _mainNodes[finalHit.Index];
            TriggerAction(node.Item.DirectAction, node.Item.Label, pulseNode: () => { node.ScaleSpring.Velocity = -4.0; });
        }
        else if (finalHit.Kind == RingHitTester.HitKind.CenterClose)
        {
            if (elapsed >= 100) HideRing("center_close");
        }
        else
        {
            // Only dismiss on genuinely OUTSIDE pen taps — NEVER dismiss on an accidental tap inside the center dead-zone!
            double distFromCenter = double.Hypot(pt.X - _centerX, pt.Y - _centerY);
            double outsideThreshold = (RingGeometry.MainRingRadius + RingGeometry.MainBubbleSize * 0.68 + 16.0) * _activeScale;
            if (elapsed >= 100 && distFromCenter >= outsideThreshold)
                HideRing("outside_pen_tap");
        }
    }

    private RingHitTester.HitResult PerformRadialHitTest(Point pt)
    {
        double ringRadius = RingGeometry.MainRingRadius * _activeScale;
        double bubbleSize = RingGeometry.MainBubbleSize * _activeScale;
        bool anyInnerFold = HasInnerFoldedSubArc();

        // Clean center close radius + clean dead-zone gap before main ring inner boundary!
        double centerCloseR = (anyInnerFold || !_settings.ShowCenterReadout ? 26.0 : 48.0) * _activeScale;
        double mainInnerR = Math.Max(centerCloseR + 10.0 * _activeScale, ringRadius - bubbleSize * 0.62);
        double mainOuterR = ringRadius + bubbleSize * 0.68;

        var subSlots = new RingGeometry.SubArcSlot[_subNodes.Count];
        for (int i = 0; i < _subNodes.Count; i++) subSlots[i] = _subNodes[i].Slot;

        var nestedSlots = new RingGeometry.SubArcSlot[_nestedSubNodes.Count];
        for (int i = 0; i < _nestedSubNodes.Count; i++) nestedSlots[i] = _nestedSubNodes[i].Slot;

        return RingHitTester.HitTestRadial(
            pt.X, pt.Y,
            _centerX, _centerY,
            centerCloseRadius: centerCloseR,
            mainInnerRadius: mainInnerR,
            mainOuterRadius: mainOuterR,
            mainCount: _mainNodes.Count,
            subSlots: subSlots,
            nestedSlots: nestedSlots,
            radialPad: 9.0 * _activeScale,
            anglePadDeg: 2.5);
    }

    private bool IsInsideSubCorridor(Point pt)
    {
        if (_openSubParentIndex < 0 || _openSubParentIndex >= _mainNodes.Count) return false;
        var parent = _mainNodes[_openSubParentIndex];
        if (double.Hypot(pt.X - parent.AnchorX, pt.Y - parent.AnchorY) <= 104 * _activeScale)
            return true;

        foreach (var sn in _subNodes)
        {
            if (double.Hypot(pt.X - sn.Slot.AnchorX, pt.Y - sn.Slot.AnchorY) <= 88 * _activeScale)
                return true;
        }

        foreach (var nn in _nestedSubNodes)
        {
            if (double.Hypot(pt.X - nn.Slot.AnchorX, pt.Y - nn.Slot.AnchorY) <= 88 * _activeScale)
                return true;
        }

        // Generous radial corridor cone connecting parent -> Level-1 -> Level-2 across band gaps!
        if (_subNodes.Count > 0)
        {
            double r = double.Hypot(pt.X - _centerX, pt.Y - _centerY);
            double deg = Math.Atan2(pt.Y - _centerY, pt.X - _centerX) * (180.0 / Math.PI);
            double maxOuterR = _nestedSubNodes.Count > 0
                ? _nestedSubNodes.Max(n => n.Slot.OuterR) + 22 * _activeScale
                : _subNodes.Max(s => s.Slot.OuterR) + 22 * _activeScale;
            double minInnerR = (RingGeometry.MainRingRadius - 32.0) * _activeScale;
            if (r >= minInnerR && r <= maxOuterR)
            {
                if (Math.Abs(RingHitTester.ShortestAngleDiffDeg(deg, parent.CenterDeg)) <= 38.0)
                    return true;
                foreach (var sn in _subNodes)
                {
                    if (Math.Abs(RingHitTester.ShortestAngleDiffDeg(deg, sn.Slot.CenterDeg)) <= 22.0)
                        return true;
                }
            }
        }

        return false;
    }

    private bool IsInsideNestedCorridor(Point pt)
    {
        if (_openNestedParentSubIndex < 0 || _openNestedParentSubIndex >= _subNodes.Count || _nestedSubNodes.Count == 0)
            return false;

        var parentSub = _subNodes[_openNestedParentSubIndex];
        if (double.Hypot(pt.X - parentSub.Slot.AnchorX, pt.Y - parentSub.Slot.AnchorY) <= 88 * _activeScale)
            return true;

        foreach (var nn in _nestedSubNodes)
        {
            if (double.Hypot(pt.X - nn.Slot.AnchorX, pt.Y - nn.Slot.AnchorY) <= 86 * _activeScale)
                return true;
        }

        double r = double.Hypot(pt.X - _centerX, pt.Y - _centerY);
        double deg = Math.Atan2(pt.Y - _centerY, pt.X - _centerX) * (180.0 / Math.PI);
        double minR = Math.Min(parentSub.Slot.InnerR, _nestedSubNodes.Min(n => n.Slot.InnerR)) - 14 * _activeScale;
        double maxR = Math.Max(parentSub.Slot.OuterR, _nestedSubNodes.Max(n => n.Slot.OuterR)) + 22 * _activeScale;
        if (r >= minR && r <= maxR)
        {
            if (Math.Abs(RingHitTester.ShortestAngleDiffDeg(deg, parentSub.Slot.CenterDeg)) <= 26.0)
                return true;
            foreach (var nn in _nestedSubNodes)
            {
                if (Math.Abs(RingHitTester.ShortestAngleDiffDeg(deg, nn.Slot.CenterDeg)) <= 20.0)
                    return true;
            }
        }

        return false;
    }

    private bool HasInnerFoldedSubArc()
        => _subNodes.Any(s => s.Slot.IsInnerFold) || _nestedSubNodes.Any(n => n.Slot.IsInnerFold);

    private void OnHitChanged(RingHitTester.HitResult prev, RingHitTester.HitResult curr)
    {
        RefreshAllHighlightStates();

        var borderCol = ParseHex(_palette.BorderHex, Color.FromRgb(82, 101, 130));
        var closeBorder = curr.Kind == RingHitTester.HitKind.CenterClose
            ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
            : new SolidColorBrush(Color.FromArgb(170, borderCol.R, borderCol.G, borderCol.B));

        if (_centerOctagonBody is not null)
            _centerOctagonBody.Stroke = closeBorder;
        else if (_centerHub is not null)
            _centerHub.BorderBrush = closeBorder;

        if (curr.Kind == RingHitTester.HitKind.CenterClose)
        {
            ShowSingleHoverLabel(null, null, null);
            _pendingSubParentIndex = -1;
            _pendingNestedParentSubIndex = -1;
            _subRingHoverTimer.Stop();
            _nestedSubHoverTimer.Stop();
        }
        else if (curr.Kind == RingHitTester.HitKind.MainBubble && curr.Index >= 0 && curr.Index < _mainNodes.Count)
        {
            var n = _mainNodes[curr.Index];
            string primary = n.Item.IsScrollLockSlot
                ? (_scrollZoomLocked ? "Unlock Pen" : "Pen Lock")
                : n.Item.Label;
            string subHint = n.Item.DirectAction.KeepWheelOpen
                ? "Tap repeatedly"
                : (n.Item.SubLabel ?? "Pen tap");

            ShowSingleHoverLabel(primary, subHint, _palette.ActiveHighlightHex);

            _pendingNestedParentSubIndex = -1;
            _nestedSubHoverTimer.Stop();

            if (n.Item.SubItems.Count > 0)
            {
                // If another Level-1/Level-2 branch is tap-pinned, do NOT auto-switch on brief hover brushes!
                if (_pinnedSubParentIndex >= 0 && _pinnedSubParentIndex != curr.Index)
                {
                    _pendingSubParentIndex = -1;
                    _subRingHoverTimer.Stop();
                }
                else if (_openSubParentIndex != curr.Index)
                {
                    _pendingSubParentIndex = curr.Index;
                    _subRingHoverTimer.Stop();
                    _subRingHoverTimer.Start();
                }
            }
            else if (_pinnedSubParentIndex < 0)
            {
                _pendingSubParentIndex = -1;
                _subRingHoverTimer.Stop();
                CloseSubRingAnimated();
            }
        }
        else if (curr.Kind == RingHitTester.HitKind.SubBubble && curr.Index >= 0 && curr.Index < _subNodes.Count)
        {
            var sn = _subNodes[curr.Index];
            string parentTitle = _openSubParentIndex >= 0 && _openSubParentIndex < _mainNodes.Count
                ? _mainNodes[_openSubParentIndex].Item.Label
                : "";
            string accentHex = sn.Item.SwatchHex ?? _palette.ActiveHighlightHex;
            bool isPinnedGroup = _pinnedNestedParentSubIndex == curr.Index && _openNestedParentSubIndex == curr.Index;
            string subHint = sn.Item.HasNestedSubItems
                ? (isPinnedGroup ? "Pinned • Tap item" : $"{parentTitle} › Tap to pin")
                : (sn.Item.Action.KeepWheelOpen ? "Tap repeatedly" : parentTitle);

            ShowSingleHoverLabel(sn.Item.Label, subHint, accentHex);

            if (_pinnedNestedParentSubIndex >= 0 && _pinnedNestedParentSubIndex == _openNestedParentSubIndex && _pinnedNestedParentSubIndex != curr.Index)
            {
                // Respect pinned Level-2 branch: hovering a sibling will NOT yank the pinned sub-sub-menu away!
                _pendingNestedParentSubIndex = -1;
                _nestedSubHoverTimer.Stop();
                _nestedCollapseGraceTimer.Stop();
            }
            else if (sn.Item.HasNestedSubItems)
            {
                _nestedCollapseGraceTimer.Stop();
                if (_openNestedParentSubIndex != curr.Index)
                {
                    // Use longer switch dwell (210ms) when a different Level-2 menu is already open so grazing a neighbor never switches mid-move!
                    int baseHover = Math.Clamp(_settings.SubRingHoverDelayMs, 40, 220);
                    _nestedSubHoverTimer.Interval = TimeSpan.FromMilliseconds(_openNestedParentSubIndex >= 0 ? 210 : Math.Max(45, baseHover - 10));
                    _pendingNestedParentSubIndex = curr.Index;
                    _nestedSubHoverTimer.Stop();
                    _nestedSubHoverTimer.Start();
                }
            }
            else
            {
                _pendingNestedParentSubIndex = -1;
                _nestedSubHoverTimer.Stop();
                // Use grace delay instead of instant collapse so brushing a sibling en route to Level-2 never shuts Level-2!
                if (_openNestedParentSubIndex >= 0 && !_nestedCollapseGraceTimer.IsEnabled)
                    _nestedCollapseGraceTimer.Start();
            }
        }
        else if (curr.Kind == RingHitTester.HitKind.NestedSubBubble && curr.Index >= 0 && curr.Index < _nestedSubNodes.Count)
        {
            var nn = _nestedSubNodes[curr.Index];
            string groupTitle = _openNestedParentSubIndex >= 0 && _openNestedParentSubIndex < _subNodes.Count
                ? _subNodes[_openNestedParentSubIndex].Item.Label
                : "";
            string accentHex = nn.Item.SwatchHex ?? _palette.ActiveHighlightHex;
            string subHint = nn.Item.Action.KeepWheelOpen ? "Tap repeatedly" : groupTitle;

            ShowSingleHoverLabel(nn.Item.Label, subHint, accentHex);
        }
        else
        {
            ShowSingleHoverLabel(null, null, null);
            _pendingSubParentIndex = -1;
            _pendingNestedParentSubIndex = -1;
            _subRingHoverTimer.Stop();
            _nestedSubHoverTimer.Stop();
        }
    }

    /// <summary>
    /// STRICT SINGLE-ITEM HOVER RENDERER:
    /// Only the single _currentHit item receives the bright accent hover fill, accent rim, and inverted contrast icon.
    /// No two items are EVER highlighted simultaneously!
    /// </summary>
    private void RefreshAllHighlightStates()
    {
        var surfCol = ParseHex(_palette.SurfaceHex, Color.FromRgb(28, 36, 52));
        var altCol = ParseHex(_palette.AltSegmentHex, surfCol);
        var baseCol = ParseHex(_palette.BaseHex, Color.FromRgb(19, 25, 36));
        var borderCol = ParseHex(_palette.BorderHex, Color.FromRgb(82, 101, 130));
        var segCol = ParseHex(_palette.SegmentAccentHex, Color.FromRgb(203, 213, 225));
        var activeCol = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(37, 116, 245));
        var activeTxtCol = ParseHex(_palette.ActiveTextHex, Colors.White);
        var normalTxtCol = ParseHex(_palette.TextPrimaryHex, Color.FromRgb(248, 250, 252));

        // 1. Main Ring Nodes
        for (int i = 0; i < _mainNodes.Count; i++)
        {
            var n = _mainNodes[i];
            bool isSingleHover = _currentHit.Kind == RingHitTester.HitKind.MainBubble && _currentHit.Index == i;
            bool isOpenParent = !isSingleHover && _openSubParentIndex == i;
            bool isScrollLocked = n.Item.IsScrollLockSlot && _scrollZoomLocked;
            var hoverCol = isScrollLocked ? Color.FromRgb(245, 158, 11) : activeCol;
            var hoverIconCol = isScrollLocked ? Color.FromRgb(15, 23, 42) : activeTxtCol;
            var nodeSurf = n.IsAltIconSegment ? altCol : surfCol;

            n.IsHighlighted = isSingleHover;

            Color fill = isSingleHover
                ? hoverCol
                : (isOpenParent ? BlendColor(nodeSurf, borderCol, 0.14) : nodeSurf);

            Color stroke = isSingleHover
                ? hoverCol
                : (isScrollLocked
                    ? Color.FromRgb(245, 158, 11)
                    : (n.IsActiveTool
                        ? activeCol
                        : (isOpenParent ? Color.FromArgb(205, borderCol.R, borderCol.G, borderCol.B) : Color.FromArgb(145, borderCol.R, borderCol.G, borderCol.B))));
            double strokeW = isSingleHover ? 2.2 : (n.IsActiveTool ? 2.1 : (isOpenParent ? 1.65 : 1.25));

            if (n.ShapeBody is not null)
            {
                n.ShapeBody.Fill = new SolidColorBrush(fill);
                n.ShapeBody.Stroke = new SolidColorBrush(stroke);
                n.ShapeBody.StrokeThickness = strokeW;
            }
            if (n.OuterTick is not null)
            {
                n.OuterTick.Fill = new SolidColorBrush(isSingleHover
                    ? hoverIconCol
                    : (n.IsAltIconSegment
                        ? Color.FromArgb(225, activeCol.R, activeCol.G, activeCol.B)
                        : Color.FromArgb(165, segCol.R, segCol.G, segCol.B)));
            }
            if (n.TileBorder is not null)
            {
                n.TileBorder.Background = new SolidColorBrush(fill);
                n.TileBorder.BorderBrush = new SolidColorBrush(stroke);
                n.TileBorder.BorderThickness = new Thickness(strokeW);
            }

            // Crisp icon contrast against hover fill vs resting surface
            if (isSingleHover)
            {
                n.IconPath.Stroke = new SolidColorBrush(hoverIconCol);
                if (n.IsGeminiIcon) n.IconPath.Fill = new SolidColorBrush(hoverIconCol);
            }
            else
            {
                var restStroke = isScrollLocked
                    ? Color.FromRgb(245, 158, 11)
                    : (n.IsGeminiIcon ? activeCol : normalTxtCol);
                n.IconPath.Stroke = new SolidColorBrush(restStroke);
                if (n.IsGeminiIcon) n.IconPath.Fill = new SolidColorBrush(Color.FromArgb(225, activeCol.R, activeCol.G, activeCol.B));
            }
        }

        // 2. Level-1 & Level-2 Sub-Arc Nodes
        ApplySubHighlightGroup(_subNodes, RingHitTester.HitKind.SubBubble, _openNestedParentSubIndex, surfCol, baseCol, borderCol, segCol, activeCol, activeTxtCol, normalTxtCol);
        ApplySubHighlightGroup(_nestedSubNodes, RingHitTester.HitKind.NestedSubBubble, -1, surfCol, baseCol, borderCol, segCol, activeCol, activeTxtCol, normalTxtCol);
    }

    private void ApplySubHighlightGroup(
        List<SubArcNode> nodes,
        RingHitTester.HitKind kind,
        int openNestedParent,
        Color surfCol,
        Color baseCol,
        Color borderCol,
        Color segCol,
        Color activeCol,
        Color activeTxtCol,
        Color normalTxtCol)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            var sn = nodes[i];
            bool isSingleHover = _currentHit.Kind == kind && _currentHit.Index == i;
            bool isOpenParent = !isSingleHover && openNestedParent == i;
            sn.IsHighlighted = isSingleHover;

            var restSurf = sn.Depth >= 2 ? BlendColor(baseCol, surfCol, 0.72) : surfCol;
            var activeRimCol = ParseHex(sn.Item.AccentHex ?? _palette.ActiveHighlightHex, activeCol);
            Color fill = isSingleHover
                ? activeCol
                : (isOpenParent ? BlendColor(restSurf, borderCol, 0.16) : restSurf);
            Color stroke = isSingleHover
                ? activeCol
                : (sn.IsActiveTool
                    ? activeRimCol
                    : (isOpenParent ? Color.FromArgb(215, borderCol.R, borderCol.G, borderCol.B) : Color.FromArgb(155, borderCol.R, borderCol.G, borderCol.B)));
            double strokeW = isSingleHover ? 2.2 : (sn.IsActiveTool ? 2.25 : (isOpenParent ? 1.65 : 1.25));

            if (sn.ShapeBody is not null)
            {
                sn.ShapeBody.Fill = new SolidColorBrush(fill);
                sn.ShapeBody.Stroke = new SolidColorBrush(stroke);
                sn.ShapeBody.StrokeThickness = strokeW;
            }
            if (sn.OuterTick is not null)
            {
                sn.OuterTick.Fill = new SolidColorBrush(isSingleHover
                    ? activeTxtCol
                    : (sn.Item.HasNestedSubItems
                        ? Color.FromArgb(215, activeCol.R, activeCol.G, activeCol.B)
                        : Color.FromArgb(150, segCol.R, segCol.G, segCol.B)));
            }
            if (sn.TileBorder is not null)
            {
                sn.TileBorder.Background = new SolidColorBrush(fill);
                sn.TileBorder.BorderBrush = new SolidColorBrush(stroke);
                sn.TileBorder.BorderThickness = new Thickness(strokeW);
            }

            var fgBrush = new SolidColorBrush(isSingleHover ? activeTxtCol : normalTxtCol);
            if (sn.IconPath is not null) sn.IconPath.Stroke = fgBrush;
            if (sn.BadgeLabel is not null) sn.BadgeLabel.Foreground = fgBrush;
            if (sn.SizeDot is not null) sn.SizeDot.Fill = fgBrush;
        }
    }

    private void ShowSingleHoverLabel(string? title, string? subtitle, string? accentHex)
    {
        RefreshCenterHubForInnerFold();

        bool canUseCenter = _settings.ShowCenterReadout
                            && _centerReadoutPanel is not null
                            && _centerCloseGlyph is not null
                            && !HasInnerFoldedSubArc();

        if (string.IsNullOrWhiteSpace(title))
        {
            if (_centerReadoutPanel is not null) _centerReadoutPanel.Visibility = Visibility.Collapsed;
            if (_centerCloseGlyph is not null) _centerCloseGlyph.Visibility = Visibility.Visible;
            TooltipPill.Visibility = Visibility.Collapsed;
            return;
        }

        if (canUseCenter)
        {
            TooltipPill.Visibility = Visibility.Collapsed;
            _centerCloseGlyph!.Visibility = Visibility.Collapsed;
            _centerReadoutPanel!.Visibility = Visibility.Visible;
            if (_centerReadoutTitle is not null)
            {
                _centerReadoutTitle.FontSize = title.Length > 14
                    ? Math.Max(9.6, 10.2 * _activeScale)
                    : (title.Length > 10 ? Math.Max(10.5, 11.2 * _activeScale) : Math.Max(11.4, 12.2 * _activeScale));
                _centerReadoutTitle.LineHeight = _centerReadoutTitle.FontSize * 1.18;
                _centerReadoutTitle.Text = title;
            }
            if (_centerReadoutSub is not null)
            {
                _centerReadoutSub.Text = subtitle ?? "";
                _centerReadoutSub.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_centerReadoutBar is not null)
            {
                var fallbackAccent = ParseHex(_palette.ActiveHighlightHex, Color.FromRgb(37, 116, 245));
                var barCol = ParseHex(accentHex ?? _palette.ActiveHighlightHex, fallbackAccent);
                double lum = (0.299 * barCol.R + 0.587 * barCol.G + 0.114 * barCol.B) / 255.0;
                if ((!_palette.IsLight && lum < 0.24) || (_palette.IsLight && lum > 0.85))
                    barCol = fallbackAccent;
                _centerReadoutBar.Background = new SolidColorBrush(barCol);
            }
        }
        else
        {
            if (_centerReadoutPanel is not null) _centerReadoutPanel.Visibility = Visibility.Collapsed;
            if (_centerCloseGlyph is not null) _centerCloseGlyph.Visibility = Visibility.Visible;
            ShowFallbackTooltip(title, subtitle ?? "", accentHex ?? _palette.ActiveHighlightHex);
        }
    }

    private void RefreshCenterHubForInnerFold()
    {
        if (_centerHub is null) return;

        bool subInsideCenter = HasInnerFoldedSubArc();
        double targetHubSize = (subInsideCenter || !_settings.ShowCenterReadout ? 48.0 : 94.0) * _activeScale;
        if (Math.Abs(_centerHub.Width - targetHubSize) > 0.5)
        {
            _centerHub.Width = targetHubSize;
            _centerHub.Height = targetHubSize;
            double cornerR = _activeStyle == WheelVisualStyle.RealAppIcons ? Math.Min(18.0 * _activeScale, targetHubSize / 2.0) : targetHubSize / 2.0;
            _centerHub.CornerRadius = new CornerRadius(cornerR);
            if (_centerOctagonBody is not null)
                _centerOctagonBody.Data = CreateOctagonGeometry(targetHubSize / 2.0, targetHubSize / 2.0, targetHubSize * 0.5);
            Canvas.SetLeft(_centerHub, _centerX - targetHubSize / 2.0);
            Canvas.SetTop(_centerHub, _centerY - targetHubSize / 2.0);
        }

        if (subInsideCenter && _centerReadoutPanel is not null && _centerCloseGlyph is not null)
        {
            _centerReadoutPanel.Visibility = Visibility.Collapsed;
            _centerCloseGlyph.Visibility = Visibility.Visible;
        }
    }

    private void TriggerAction(RingAction action, string label, Action? pulseNode = null)
    {
        if (action.KeepWheelOpen)
        {
            // Keep wheel open for repeatable taps (Undo, Redo, Prev/Next Page, Zoom, Pen Lock)!
            pulseNode?.Invoke();
            if (!_settings.ReducedMotion) StartRenderLoop();
            ActionSelected?.Invoke(action, label);
            return;
        }

        // Hide immediately before Touch Keyboard or Gemini so our Topmost overlay never interferes with focus/Z-order!
        bool immediateHide = action.Kind is RingActionKind.OpenCompactKeyboard
            or RingActionKind.TextToolWithOptionalKeyboard
            or RingActionKind.GeminiHomeworkHelper;
        HideRing($"selected:{label}", immediate: immediateHide);
        ActionSelected?.Invoke(action, label);
    }

    private bool IsMainItemActive(RingMainItem item)
    {
        if (item.IsScrollLockSlot) return _scrollZoomLocked;
        if (!string.IsNullOrEmpty(item.ActiveMatchDrawingType) &&
            string.Equals(_xournalState.DrawingType, item.ActiveMatchDrawingType, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrEmpty(item.ActiveMatchTool) &&
            string.Equals(_xournalState.Tool, item.ActiveMatchTool, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private bool IsSubItemActive(RingSubItem sub)
    {
        if (!string.IsNullOrEmpty(sub.ActiveMatchToggle))
        {
            return sub.ActiveMatchToggle.ToLowerInvariant() switch
            {
                "pen_fill" => _xournalState.PenFill || (string.Equals(_xournalState.Tool, "pen", StringComparison.OrdinalIgnoreCase) && _xournalState.FillActive),
                "highlighter_fill" => _xournalState.HighlighterFill || (string.Equals(_xournalState.Tool, "highlighter", StringComparison.OrdinalIgnoreCase) && _xournalState.FillActive),
                "setsquare" => _xournalState.Setsquare,
                "compass" => _xournalState.Compass,
                "grid_snap" => _xournalState.GridSnap,
                "rot_snap" => _xournalState.RotSnap,
                "fullscreen" => _xournalState.Fullscreen,
                "sidebar" => _xournalState.SidebarVisible,
                _ => false
            };
        }

        if (!string.IsNullOrEmpty(sub.ActiveMatchDrawingType))
            return MatchesDrawingType(_xournalState.DrawingType, sub.ActiveMatchDrawingType);

        if (!string.IsNullOrEmpty(sub.ActiveMatchLineStyle))
            return string.Equals(_xournalState.PenLineStyle, sub.ActiveMatchLineStyle, StringComparison.OrdinalIgnoreCase);

        if (sub.ActiveMatchColor.HasValue)
        {
            if (string.Equals(sub.ActiveMatchTool, "pen", StringComparison.OrdinalIgnoreCase))
                return _xournalState.PenColor == sub.ActiveMatchColor.Value;
            if (string.Equals(sub.ActiveMatchTool, "highlighter", StringComparison.OrdinalIgnoreCase))
                return _xournalState.HighlighterColor == sub.ActiveMatchColor.Value;
            return _xournalState.Color == sub.ActiveMatchColor.Value;
        }

        if (!string.IsNullOrEmpty(sub.ActiveMatchSize))
        {
            if (string.Equals(sub.ActiveMatchSizeTool, "eraser", StringComparison.OrdinalIgnoreCase))
                return string.Equals(_xournalState.EraserSize, sub.ActiveMatchSize, StringComparison.OrdinalIgnoreCase);
            if (string.Equals(sub.ActiveMatchSizeTool, "highlighter", StringComparison.OrdinalIgnoreCase))
                return string.Equals(_xournalState.HighlighterSize, sub.ActiveMatchSize, StringComparison.OrdinalIgnoreCase);
            return string.Equals(_xournalState.PenSize, sub.ActiveMatchSize, StringComparison.OrdinalIgnoreCase);
        }

        if (!string.IsNullOrEmpty(sub.ActiveMatchEraserType))
            return string.Equals(_xournalState.EraserType, sub.ActiveMatchEraserType, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(sub.ActiveMatchPageBg))
            return string.Equals(_xournalState.PageBg, sub.ActiveMatchPageBg, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(sub.ActiveMatchTool))
            return string.Equals(_xournalState.Tool, sub.ActiveMatchTool, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static bool MatchesDrawingType(string actual, string expected)
    {
        if (string.IsNullOrWhiteSpace(actual) || string.IsNullOrWhiteSpace(expected)) return false;
        if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) return true;

        // Compatibility aliases between Xournal++ 1.3.8 binary strings & saved user layouts
        static string Norm(string s) => s.Trim().ToLowerInvariant() switch
        {
            "shaperecognizer" or "strokerecognizer" or "tool-draw-shape-recognizer" => "strokerecognizer",
            "coordinatesystem" or "drawcoordinatesystem" or "tool-draw-coordinate-system" => "drawcoordinatesystem",
            "doublearrow" or "tool-draw-double-arrow" => "doublearrow",
            _ => s.Trim().ToLowerInvariant()
        };
        return Norm(actual) == Norm(expected);
    }

    private void ShowFallbackTooltip(string primary, string secondary, string accentHex)
    {
        TooltipPrimary.Text = primary;
        TooltipSecondary.Text = secondary;
        TooltipSecondary.Visibility = string.IsNullOrWhiteSpace(secondary) ? Visibility.Collapsed : Visibility.Visible;
        TooltipAccentBar.Background = new SolidColorBrush(ParseHex(accentHex, Color.FromRgb(37, 116, 245)));

        TooltipPill.Visibility = Visibility.Visible;
        TooltipPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = TooltipPill.DesiredSize.Width;
        double h = TooltipPill.DesiredSize.Height;

        double topOffset = RingGeometry.OuterRingExtent * _activeScale + 14;
        double candidateTopY = _centerY - topOffset - h;
        double candidateBottomY = _centerY + topOffset + 14;

        bool subNearTop = _subNodes.Any(s => !s.Slot.IsInnerFold && s.Slot.AnchorY < _centerY - RingGeometry.MainRingRadius * _activeScale * 0.55);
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

    public static StreamGeometry CreateOctagonGeometry(double cx, double cy, double radius)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < 8; i++)
            {
                double a = (22.5 + i * 45.0) * Math.PI / 180.0;
                var pt = new Point(cx + radius * Math.Cos(a), cy + radius * Math.Sin(a));
                if (i == 0) ctx.BeginFigure(pt, isFilled: true, isClosed: true);
                else ctx.LineTo(pt, isStroked: true, isSmoothJoin: true);
            }
        }
        geo.Freeze();
        return geo;
    }

    private static DropShadowEffect CreateSoftShadow(double blur, double depth, double opacity) => new()
    {
        BlurRadius = blur,
        ShadowDepth = depth,
        Opacity = opacity,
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
