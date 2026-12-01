using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using TatchiPenRingu.Core;
using TatchiPenRingu.Input;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;
using TatchiPenRingu.Services;

namespace TatchiPenRingu.UI;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly InputHookService _inputHook;
    private readonly XournalBridgeService _bridge;
    private readonly ScrollZoomLockService _scrollLock;
    private readonly TouchKeyboardService _keyboard;
    private readonly AutoUpdateService _updater;

    private List<RingMainItem> _workingLayout;
    private HwndSource? _hwndSource;
    private bool _suppressUiEvents = true;
    private bool _allowRealClose;
    private bool _capturingMainShortcut;
    private bool _capturingSubShortcut;
    private bool _capturingNestedSubShortcut;
    private bool _autoDetectingFirstButton;
    private int _activePageIndex;
    private int _lastLoggedHidMask = -1;
    private uint _lastLoggedPenFlags = uint.MaxValue;
    private UpdateCheckResult? _latestUpdateCheck;
    private int _triggerCount;

    private static readonly SolidColorBrush PillIdleBg = new(Color.FromRgb(15, 20, 29));
    private static readonly SolidColorBrush PillIdleBorder = new(Color.FromRgb(50, 65, 89));
    private static readonly SolidColorBrush PillIdleFg = new(Color.FromRgb(167, 185, 208));

    private static readonly SolidColorBrush PillActiveBg = new(Color.FromRgb(19, 43, 74));
    private static readonly SolidColorBrush PillActiveBorder = new(Color.FromRgb(30, 144, 255));
    private static readonly SolidColorBrush PillActiveFg = new(Color.FromRgb(147, 197, 253));

    private static readonly SolidColorBrush PillWarnBg = new(Color.FromRgb(64, 40, 16));
    private static readonly SolidColorBrush PillWarnBorder = new(Color.FromRgb(245, 158, 11));
    private static readonly SolidColorBrush PillWarnFg = new(Color.FromRgb(253, 230, 138));

    public event Action? TestRingRequested;
    public event Action? SettingsChanged;
    public event Action<List<RingMainItem>>? LayoutSaved;

    public MainWindow(
        AppSettings settings,
        List<RingMainItem> currentLayout,
        InputHookService inputHook,
        XournalBridgeService bridge,
        ScrollZoomLockService scrollLock,
        TouchKeyboardService keyboard,
        AutoUpdateService updater)
    {
        _suppressUiEvents = true;
        _settings = settings;
        _workingLayout = currentLayout.Select(i => i.Clone()).ToList();
        _inputHook = inputHook;
        _bridge = bridge;
        _scrollLock = scrollLock;
        _keyboard = keyboard;
        _updater = updater;

        InitializeComponent();
        LoadWindowBrandingIcon();

        WheelAccentColorPicker.ColorChanged += OnColorWheelChanged;

        VersionBadge.Text = $"v{AppPaths.CurrentVersion}";
        UpdateVersionLine.Text = $"Installed Version: v{AppPaths.CurrentVersion}  •  {AppPaths.CopyrightNotice}  •  {AppPaths.LicenseName}";

        InitializeEditorDropdowns();
        RefreshRunningApps();
        RefreshAllUi();
        PopulateMainSlicesList(selectIndex: 0);
        SelectTab(0);
        _suppressUiEvents = false;

        PreviewKeyDown += OnWindowPreviewKeyDown;
        SourceInitialized += OnSourceInitialized;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) StopLiveTesterCapture();
        };

        _inputHook.LivePenSnapshotReceived += OnLiveHidPenSnapshot;
    }

    public void AllowClose() => _allowRealClose = true;

    private void LoadWindowBrandingIcon()
    {
        try
        {
            using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("TatchiPenRingu.Resources.TatchiPenRingu.png");
            if (stream is null) return;

            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.StreamSource = stream;
            bmp.EndInit();
            bmp.Freeze();

            Icon = bmp;
            HeaderAppIcon.Source = bmp;
        }
        catch { }
    }

    public void SelectTab(int index)
    {
        _activePageIndex = Math.Clamp(index, 0, 5);
        if (_activePageIndex != 1) StopLiveTesterCapture();

        PageOverview.Visibility = _activePageIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageStylus.Visibility = _activePageIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageWheelStyle.Visibility = _activePageIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        PageEditor.Visibility = _activePageIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        PageGeneral.Visibility = _activePageIndex == 4 ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = _activePageIndex == 5 ? Visibility.Visible : Visibility.Collapsed;

        Button[] navBtns = [NavOverview, NavStylus, NavWheelStyle, NavEditor, NavGeneral, NavAbout];
        for (int i = 0; i < navBtns.Length; i++)
        {
            bool active = i == _activePageIndex;
            navBtns[i].Background = active ? new SolidColorBrush(Color.FromRgb(22, 46, 78)) : Brushes.Transparent;
            navBtns[i].BorderBrush = active ? new SolidColorBrush(Color.FromRgb(30, 144, 255)) : Brushes.Transparent;
            navBtns[i].Foreground = active ? Brushes.White : new SolidColorBrush(Color.FromRgb(200, 212, 228));
        }

        if (_activePageIndex == 2) RenderStyleStudioPreview();
        if (_activePageIndex == 3) RenderEditorPreview();
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && int.TryParse(s, out int idx))
            SelectTab(idx);
    }

    public void RecordTrigger()
    {
        _triggerCount++;
        Dispatcher.BeginInvoke(RefreshOverviewStatus);
    }

    public void SetSetupSummary(XournalSetupResult result)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var backupInfo = string.IsNullOrWhiteSpace(result.BackupPath)
                ? "Existing backup safe."
                : $"Latest backup: {result.BackupPath}";
            XournalBackupText.Text = $"{result.Message}\n{backupInfo}";
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is Win32.WM_POINTERENTER or Win32.WM_POINTERUPDATE or Win32.WM_POINTERDOWN or Win32.WM_POINTERUP or Win32.WM_POINTERLEAVE)
        {
            if (IsVisible && _activePageIndex == 1)
            {
                InspectPenPointerMessage(msg, wParam);
            }
        }
        return IntPtr.Zero;
    }

    private void InspectPenPointerMessage(int msg, IntPtr wParam)
    {
        try
        {
            uint pointerId = Win32.GetPointerIdFromWParam(wParam);
            if (!Win32.GetPointerType(pointerId, out int pointerType))
                return;

            // Strictly inspect PT_PEN only inside Stylus Tester
            if (!Win32.IsStrictlyPenPointerType(pointerType))
                return;

            if (!Win32.GetPointerPenInfo(pointerId, out var penInfo))
                return;

            string msgName = msg switch
            {
                Win32.WM_POINTERENTER => "ENTER",
                Win32.WM_POINTERDOWN => "DOWN",
                Win32.WM_POINTERUP => "UP",
                Win32.WM_POINTERLEAVE => "LEAVE",
                _ => "HOVER"
            };

            var flags = new List<string>();
            if ((penInfo.penFlags & Win32.PEN_FLAG_BARREL) != 0) flags.Add("BARREL");
            if ((penInfo.penFlags & Win32.PEN_FLAG_ERASER) != 0) flags.Add("ERASER");
            if ((penInfo.penFlags & Win32.PEN_FLAG_INVERTED) != 0) flags.Add("INVERTED");
            string flagText = flags.Count > 0 ? string.Join(" + ", flags) : "NONE";

            LblPointerPenInfo.Text =
                $"PT_PEN ({msgName})  |  Flags: {flagText}  |  Pressure: {penInfo.pressure}/1024  |  Tilt: ({penInfo.tiltX}°, {penInfo.tiltY}°)";
            LblPointerPenInfo.Foreground = flags.Count > 0 ? PillActiveFg : new SolidColorBrush(Color.FromRgb(226, 232, 240));

            if (msg is Win32.WM_POINTERDOWN or Win32.WM_POINTERUP || penInfo.penFlags != _lastLoggedPenFlags)
            {
                _lastLoggedPenFlags = penInfo.penFlags;
                AppendTesterLog($"[PT_PEN {msgName}] flags={flagText} pressure={penInfo.pressure} tilt=({penInfo.tiltX},{penInfo.tiltY})");
            }
        }
        catch { }
    }

    public void RefreshAllUi()
    {
        _suppressUiEvents = true;
        try
        {
            // Stylus Trigger (Page 1)
            HighlightActiveTriggerButtonCard();
            var activeGesture = _settings.TriggerGesture == StylusTriggerGesture.DoubleRightClick
                ? StylusTriggerGesture.HoverShortPress
                : _settings.TriggerGesture;
            SelectComboByTag(CmbTriggerGesture, activeGesture.ToString());
            UpdateMappedButtonBadge();

            SldShortPressMax.Value = Math.Clamp(_settings.HoverShortPressMaxMs, 180, 800);
            SldHoldTrigger.Value = Math.Clamp(_settings.HoldTriggerMs, 120, 600);
            SldHoverArm.Value = Math.Clamp(_settings.HoverHoldArmWindowMs, 280, 850);
            SldSubDelay.Value = Math.Clamp(_settings.SubRingHoverDelayMs, 40, 260);
            ChkTriggersEnabled.IsChecked = _settings.TriggersEnabled;

            // Wheel Style + Interactive Color Wheel (Page 2)
            WheelAccentColorPicker.SetColorFromHex(_settings.WheelAccentColorHex, raiseEvent: false);
            SldColorBrightness.Value = Math.Clamp(WheelAccentColorPicker.Brightness, 0.35, 1.0);
            LblColorBrightness.Text = $"{(int)Math.Round(SldColorBrightness.Value * 100)}%";
            SyncAccentSwatches(_settings.WheelAccentColorHex);

            SldRingScale.Value = Math.Clamp(_settings.RingScale, 0.80, 1.35);
            SldRingOpacity.Value = Math.Clamp(_settings.RingOpacity, 0.70, 1.00);
            SldAnimSpeed.Value = Math.Clamp(_settings.AnimationSpeed, 0.60, 1.60);
            SldMagPull.Value = Math.Clamp(_settings.MagneticPullStrength, 0.0, 1.0);
            UpdateSliderLabels();

            ChkShowCenterReadout.IsChecked = _settings.ShowCenterReadout;
            ChkShowCompactLabels.IsChecked = _settings.ShowCompactLabels;
            ChkHighContrastBorders.IsChecked = _settings.HighContrastBorders;
            ChkMagneticPull.IsChecked = _settings.MagneticPullEnabled;
            ChkReducedMotion.IsChecked = _settings.ReducedMotion;

            HighlightActiveWheelStyleCard();

            // General & Apps (Page 4)
            ChkStartWithWindows.IsChecked = StartupManager.IsEnabled();
            ChkAutoKeyboardText.IsChecked = _settings.AutoOpenCompactKeyboardOnText;
            ChkFallbackHotkey.IsChecked = _settings.EnableFallbackHotkey;
            ChkAutoCheckUpdates.IsChecked = _settings.AutoCheckUpdatesOnStartup;

            CmbActivationMode.SelectedIndex = _settings.ActivationMode switch
            {
                AppActivationMode.XournalOnly => 0,
                AppActivationMode.AllowedAppsOnly => 1,
                _ => 2
            };
            PanelAllowedApps.Visibility = _settings.ActivationMode == AppActivationMode.AllowedAppsOnly
                ? Visibility.Visible : Visibility.Collapsed;

            LstAllowedApps.ItemsSource = null;
            LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
        }
        finally
        {
            _suppressUiEvents = false;
        }

        RefreshOverviewStatus();
        RenderStyleStudioPreview();
        RenderEditorPreview();
    }

    public void RefreshOverviewStatus()
    {
        bool hidOk = _inputHook.IsHidPenActive;
        HookStatusText.Text = hidOk
            ? "Stylus Input: Active (Strictly PT_PEN / HID Raw Pen • Zero Keylogger)"
            : "Stylus Input: Standby (Waiting for HID Pen Digitizer)";
        HookStatusText.Foreground = new SolidColorBrush(hidOk
            ? Color.FromRgb(52, 211, 153)
            : Color.FromRgb(248, 113, 113));

        if (!_settings.TriggersEnabled)
        {
            HeaderStatusText.Text = "Stylus Triggers Paused";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        }
        else if (_scrollLock.IsLocked)
        {
            HeaderStatusText.Text = "Scroll & Zoom Locked";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        }
        else if (hidOk)
        {
            HeaderStatusText.Text = "Stylus HID Ready";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        }
        else
        {
            HeaderStatusText.Text = "Standby";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(248, 113, 113));
        }

        string btnLabel = _settings.TriggerButton switch
        {
            StylusTriggerButton.FirstBarrelButton => $"Front Side ({Win32.FormatHidUsageName(_settings.FirstButtonHidUsage)})",
            StylusTriggerButton.BackEraserButton => "Back Side / Eraser Button",
            StylusTriggerButton.TopCapButton => $"Top / Cap ({Win32.FormatHidUsageName(_settings.TopButtonHidUsage)})",
            StylusTriggerButton.BothButtons => "Both Side Buttons",
            StylusTriggerButton.AnyBarrelButton => "Any Side Button",
            _ => "Front Side Button"
        };
        string gestureLabel = _settings.TriggerGesture switch
        {
            StylusTriggerGesture.HoverHold => $"Hover Hold ({_settings.HoldTriggerMs} ms)",
            StylusTriggerGesture.HoverDoubleTap => "Hover Double-Tap",
            _ => "Hover Short Press"
        };
        TriggerSummaryText.Text = $"Trigger: {btnLabel}  •  {gestureLabel}";
        TriggerHowToText.Text = _settings.TriggerGesture switch
        {
            StylusTriggerGesture.HoverHold =>
                $"Stylus-Only Wheel: Hover above Xournal++ and hold {btnLabel} for {_settings.HoldTriggerMs} ms. Touching the screen cancels so normal writing stays untouched, and mouse/finger input is always ignored.",
            StylusTriggerGesture.HoverDoubleTap =>
                $"Stylus-Only Wheel: Hover above Xournal++ and double-tap {btnLabel} to open the wheel at your pen tip. Mouse clicks and finger taps are completely ignored.",
            _ =>
                $"Stylus-Only Wheel: Hover above Xournal++ and short-press {btnLabel} to open the wheel at your pen tip. Your back button stays free as the eraser, and mouse/finger input never triggers or interacts with the wheel."
        };

        var st = _bridge.LastState;
        BridgeStatusText.Text = st.BridgeResponded
            ? $"Xournal++ Bridge: Synced ({st.Tool})"
            : "Xournal++ Bridge: Installed & Ready";

        ActivationModeSummaryText.Text = _settings.ActivationMode switch
        {
            AppActivationMode.XournalOnly => "Activation: Xournal++ Only",
            AppActivationMode.AllowedAppsOnly => $"Activation: {_settings.AllowedProcessNames.Count} Selected App(s)",
            _ => "Activation: Everywhere (All Apps)"
        };

        ScrollLockStatusText.Text = _scrollLock.IsLocked
            ? (_scrollLock.IsHardwareTouchTaskReady
                ? "Scroll & Zoom: LOCKED (Hardware Finger Mute + Wheel)"
                : "Scroll & Zoom: LOCKED (Wheel + Zoom/Page Anchor)")
            : "Scroll & Zoom: Unlocked";
        ScrollLockStatusText.Foreground = new SolidColorBrush(_scrollLock.IsLocked
            ? Color.FromRgb(251, 191, 36)
            : Color.FromRgb(214, 224, 238));

        BtnToggleScrollLock.Content = _scrollLock.IsLocked ? "Unlock Scroll & Zoom" : "Lock Scroll & Zoom";
        BtnSetupTouchHardware.Content = _scrollLock.IsHardwareTouchTaskReady
            ? "Hardware Finger Mute: Ready"
            : "Enable Hardware Finger Mute (1-Time UAC)";

        if (!string.IsNullOrWhiteSpace(_scrollLock.DetectedTouchScreenId))
        {
            TouchHardwareInfoText.Text = _scrollLock.IsHardwareTouchTaskReady
                ? "Hardware finger-touch mute is configured (zero UAC prompts when toggling). Finger/palm scrolling & zooming are blocked cleanly with zero bounce-back while your stylus AND Xournal++ rulers (Setsquare & Compass) remain 100% active."
                : "Zero-Admin Wheel/Trackpad + Xournal++ Zoom/Page Anchor Lock works out of the box. For full zero-bounce driver-level finger mute (keeping your stylus & Xournal++ rulers 100% active), run the optional 1-time UAC setup below.";
        }

        string startupState = StartupManager.IsEnabled() ? "Enabled" : "Disabled";
        TriggerStatsText.Text = $"Triggers: {_triggerCount} • Actions: {_bridge.TotalActionsExecuted}  |  Startup: {startupState}";
    }

    private void UpdateSliderLabels()
    {
        LblRingScale.Text = $"{SldRingScale.Value:0.00}x";
        LblRingOpacity.Text = $"{(int)Math.Round(SldRingOpacity.Value * 100)}%";
        LblAnimSpeed.Text = $"{SldAnimSpeed.Value:0.00}x";
        LblMagPull.Text = $"{(int)Math.Round(SldMagPull.Value * 100)}%";
        LblShortPressMax.Text = $"{(int)SldShortPressMax.Value} ms";
        LblHoldTrigger.Text = $"{(int)SldHoldTrigger.Value} ms";
        LblHoverArm.Text = $"{(int)SldHoverArm.Value} ms";
        LblSubDelay.Text = $"{(int)SldSubDelay.Value} ms";
    }

    // =========================================================================
    // Wheel Visual Customizations Studio + Interactive Color Wheel (Page 2)
    // =========================================================================
    private void WheelStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<WheelVisualStyle>(tag, out var style)) return;

        _settings.WheelStyle = style;
        _settings.Save();

        HighlightActiveWheelStyleCard();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    private void OnColorWheelChanged(Color color, string hex)
    {
        if (_suppressUiEvents) return;
        ApplyUnifiedAccentColor(hex, syncWheelControl: false);
    }

    private void QuickAccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex) return;
        ApplyUnifiedAccentColor(hex, syncWheelControl: true);
    }

    private void ColorBrightness_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || WheelAccentColorPicker is null || LblColorBrightness is null) return;
        LblColorBrightness.Text = $"{(int)Math.Round(SldColorBrightness.Value * 100)}%";
        WheelAccentColorPicker.SetBrightness(SldColorBrightness.Value, raiseEvent: true);
    }

    private void ApplyUnifiedAccentColor(string hex, bool syncWheelControl)
    {
        string cleanHex = InputSanitizer.SanitizeHexColor(hex, "#2574F5");
        _settings.WheelAccentColorHex = cleanHex;
        _settings.Save();

        if (syncWheelControl)
        {
            _suppressUiEvents = true;
            WheelAccentColorPicker.SetColorFromHex(cleanHex, raiseEvent: false);
            SldColorBrightness.Value = Math.Clamp(WheelAccentColorPicker.Brightness, 0.35, 1.0);
            LblColorBrightness.Text = $"{(int)Math.Round(SldColorBrightness.Value * 100)}%";
            _suppressUiEvents = false;
        }

        SyncAccentSwatches(cleanHex);
        HighlightActiveWheelStyleCard();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    private void SyncAccentSwatches(string hex)
    {
        var brush = new SolidColorBrush(ActionRingWindow.ParseHex(hex, Color.FromRgb(37, 116, 245)));
        if (ActiveColorChip is not null) ActiveColorChip.Background = brush;
        if (SwatchClassicAccent is not null) SwatchClassicAccent.Background = brush;
        if (SwatchIconAccent is not null) SwatchIconAccent.Background = brush;
        if (SwatchPrecisionAccent is not null) SwatchPrecisionAccent.Background = brush;
        if (SwatchDaylightAccent is not null) SwatchDaylightAccent.Background = brush;
        if (SwatchMinimalAccent is not null) SwatchMinimalAccent.Background = brush;
    }

    private void ResetWheelStyle_Click(object sender, RoutedEventArgs e)
    {
        _settings.WheelStyle = WheelVisualStyle.ClassicSegmented;
        _settings.WheelAccentColorHex = "#2574F5";
        _settings.RingScale = 1.05;
        _settings.RingOpacity = 0.97;
        _settings.AnimationSpeed = 1.0;
        _settings.MagneticPullEnabled = true;
        _settings.MagneticPullStrength = 0.72;
        _settings.ShowCenterReadout = true;
        _settings.ShowCompactLabels = false;
        _settings.HighContrastBorders = false;
        _settings.ReducedMotion = false;
        _settings.Save();
        RefreshAllUi();
        SettingsChanged?.Invoke();
    }

    private void HighlightActiveWheelStyleCard()
    {
        if (BtnStyleClassic is null) return;
        var accentCol = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(37, 116, 245));

        (Button Btn, WheelVisualStyle Style)[] map =
        [
            (BtnStyleClassic, WheelVisualStyle.ClassicSegmented),
            (BtnStyleIcon, WheelVisualStyle.IconStyle),
            (BtnStylePrecision, WheelVisualStyle.PrecisionTiles),
            (BtnStyleDaylight, WheelVisualStyle.DaylightHighContrast),
            (BtnStyleMinimal, WheelVisualStyle.MinimalOpen)
        ];

        foreach (var (btn, style) in map)
        {
            bool active = _settings.WheelStyle == style;
            btn.BorderBrush = new SolidColorBrush(active ? accentCol : Color.FromRgb(47, 61, 85));
            btn.Background = new SolidColorBrush(active ? Color.FromRgb(21, 41, 68) : Color.FromRgb(19, 25, 36));
        }

        string styleName = _settings.WheelStyle switch
        {
            WheelVisualStyle.ClassicSegmented => "Classic Segmented",
            WheelVisualStyle.IconStyle => "Icon Style",
            WheelVisualStyle.PrecisionTiles => "Precision Tiles",
            WheelVisualStyle.DaylightHighContrast => "Daylight High-Contrast",
            _ => "Minimal Open"
        };
        LblActiveStyleSummary.Text = $"{styleName}  •  {_settings.RingScale:0.00}x  •  {(int)Math.Round(_settings.RingOpacity * 100)}%";
    }

    private void RenderStyleStudioPreview()
    {
        if (StylePreviewCanvas is null) return;
        var pal = _settings.ResolveWheelPalette();
        StylePreviewBackdrop.Background = new SolidColorBrush(pal.IsLight ? Color.FromRgb(220, 228, 240) : Color.FromRgb(11, 14, 20));
        RenderWheelMiniature(StylePreviewCanvas, selectedIndex: 0, onSliceClick: null, previewScaleFactor: 1.0);
    }

    private void RenderEditorPreview()
    {
        if (EditorPreviewCanvas is null) return;
        int sel = MainSlicesList is not null ? MainSlicesList.SelectedIndex : 0;
        RenderWheelMiniature(EditorPreviewCanvas, selectedIndex: sel, onSliceClick: idx => MainSlicesList!.SelectedIndex = idx, previewScaleFactor: 0.78);
    }

    private void RenderWheelMiniature(Canvas canvas, int selectedIndex, Action<int>? onSliceClick, double previewScaleFactor)
    {
        canvas.Children.Clear();
        double cx = canvas.Width / 2.0;
        double cy = canvas.Height / 2.0;
        double r = 95.0 * previewScaleFactor;
        double tileSz = 34.0 * previewScaleFactor;
        double segInnerR = r - 23.0 * previewScaleFactor;
        double segOuterR = r + 26.0 * previewScaleFactor;

        var pal = _settings.ResolveWheelPalette();
        var baseCol = ActionRingWindow.ParseHex(pal.BaseHex, Color.FromRgb(22, 27, 35));
        var surfCol = ActionRingWindow.ParseHex(pal.SurfaceHex, Color.FromRgb(32, 39, 52));
        var altCol = ActionRingWindow.ParseHex(pal.AltSegmentHex, surfCol);
        var segCol = ActionRingWindow.ParseHex(pal.SegmentAccentHex, Color.FromRgb(200, 211, 224));
        var actCol = ActionRingWindow.ParseHex(pal.ActiveHighlightHex, Color.FromRgb(37, 116, 245));
        var txtCol = ActionRingWindow.ParseHex(pal.TextPrimaryHex, Colors.White);

        canvas.Opacity = Math.Clamp(_settings.RingOpacity, 0.70, 1.0);

        bool segmented = _settings.WheelStyle is WheelVisualStyle.ClassicSegmented or WheelVisualStyle.IconStyle or WheelVisualStyle.DaylightHighContrast;

        if (_settings.WheelStyle != WheelVisualStyle.MinimalOpen)
        {
            var housing = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(cx, cy), segOuterR + 5 * previewScaleFactor, segOuterR + 5 * previewScaleFactor),
                new EllipseGeometry(new Point(cx, cy), segInnerR - 3 * previewScaleFactor, segInnerR - 3 * previewScaleFactor));
            canvas.Children.Add(new Path
            {
                Data = housing,
                Fill = new SolidColorBrush(baseCol),
                Stroke = new SolidColorBrush(Color.FromArgb(_settings.HighContrastBorders ? (byte)235 : (byte)145, segCol.R, segCol.G, segCol.B)),
                StrokeThickness = _settings.HighContrastBorders ? 2.0 : 1.2
            });
        }

        int count = Math.Max(1, _workingLayout.Count);
        double sliceDeg = 360.0 / count;
        double gapDeg = count >= 10 ? 2.6 : 3.4;

        for (int i = 0; i < _workingLayout.Count; i++)
        {
            var item = _workingLayout[i];
            var pt = RingGeometry.GetMainSlotCenter(cx, cy, i, count, r);
            bool sel = i == selectedIndex;
            bool isAlt = pal.AlternatingIconSegments && (i % 2 == 1);
            var nodeSurf = isAlt ? altCol : surfCol;
            bool isGemini = string.Equals(item.IconKey, "gemini", StringComparison.OrdinalIgnoreCase);

            var icon = new Path
            {
                Data = Geometry.Parse(item.ResolveIconPath()),
                Stroke = isGemini ? new SolidColorBrush(actCol) : new SolidColorBrush(txtCol),
                Fill = isGemini ? new SolidColorBrush(actCol) : Brushes.Transparent,
                StrokeThickness = isGemini ? 0.8 : 1.75,
                Width = 15 * previewScaleFactor,
                Height = 15 * previewScaleFactor,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            int cap = i;
            if (segmented)
            {
                double midDeg = -90.0 + i * sliceDeg;
                double sDeg = midDeg - (sliceDeg - gapDeg) * 0.5;
                double eDeg = midDeg + (sliceDeg - gapDeg) * 0.5;

                var wedge = new Path
                {
                    Data = ActionRingWindow.CreateAnnularArcGeometry(cx, cy, segInnerR, segOuterR, sDeg, eDeg),
                    Fill = new SolidColorBrush(sel ? ActionRingWindow.BlendColor(nodeSurf, actCol, 0.34) : nodeSurf),
                    Stroke = new SolidColorBrush(sel ? actCol : Color.FromArgb(_settings.HighContrastBorders ? (byte)225 : (byte)95, segCol.R, segCol.G, segCol.B)),
                    StrokeThickness = sel || _settings.HighContrastBorders ? 1.8 : 1.0,
                    Cursor = onSliceClick is not null ? Cursors.Hand : Cursors.Arrow,
                    ToolTip = item.Label
                };
                if (onSliceClick is not null) wedge.MouseLeftButtonDown += (_, _) => onSliceClick(cap);
                canvas.Children.Add(wedge);

                var tickColor = sel ? actCol : (isAlt ? Color.FromArgb(225, actCol.R, actCol.G, actCol.B) : Color.FromArgb(180, segCol.R, segCol.G, segCol.B));
                var tick = new Path
                {
                    Data = ActionRingWindow.CreateAnnularArcGeometry(cx, cy, segOuterR - 4 * previewScaleFactor, segOuterR, sDeg + 0.5, eDeg - 0.5),
                    Fill = new SolidColorBrush(tickColor),
                    IsHitTestVisible = false
                };
                canvas.Children.Add(tick);

                var holder = new Border { Width = 26 * previewScaleFactor, Height = 26 * previewScaleFactor, Child = icon, IsHitTestVisible = false };
                Canvas.SetLeft(holder, pt.X - holder.Width / 2.0);
                Canvas.SetTop(holder, pt.Y - holder.Height / 2.0);
                canvas.Children.Add(holder);
            }
            else
            {
                var tile = new Border
                {
                    Width = tileSz,
                    Height = tileSz,
                    CornerRadius = new CornerRadius((_settings.WheelStyle == WheelVisualStyle.PrecisionTiles ? 10 : tileSz * 0.5) * previewScaleFactor),
                    Background = new SolidColorBrush(sel ? ActionRingWindow.BlendColor(nodeSurf, actCol, 0.34) : nodeSurf),
                    BorderBrush = new SolidColorBrush(sel ? actCol : Color.FromArgb(_settings.HighContrastBorders ? (byte)225 : (byte)110, segCol.R, segCol.G, segCol.B)),
                    BorderThickness = new Thickness(sel || _settings.HighContrastBorders ? 2.0 : 1.1),
                    Cursor = onSliceClick is not null ? Cursors.Hand : Cursors.Arrow,
                    ToolTip = item.Label,
                    Child = icon
                };
                if (onSliceClick is not null) tile.MouseLeftButtonDown += (_, _) => onSliceClick(cap);
                Canvas.SetLeft(tile, pt.X - tileSz / 2.0);
                Canvas.SetTop(tile, pt.Y - tileSz / 2.0);
                canvas.Children.Add(tile);
            }
        }

        // Center hub miniature
        double hubD = (_settings.ShowCenterReadout ? 68.0 : 38.0) * previewScaleFactor;
        UIElement hubChild;
        if (_settings.ShowCenterReadout && selectedIndex >= 0 && selectedIndex < _workingLayout.Count)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new Border
            {
                Width = 18 * previewScaleFactor,
                Height = 2.5,
                CornerRadius = new CornerRadius(1.2),
                Background = new SolidColorBrush(actCol),
                Margin = new Thickness(0, 0, 0, 3)
            });
            sp.Children.Add(new TextBlock
            {
                Text = _workingLayout[selectedIndex].Label,
                Foreground = new SolidColorBrush(txtCol),
                FontSize = Math.Max(9.0, 10.5 * previewScaleFactor),
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = hubD - 10
            });
            hubChild = sp;
        }
        else
        {
            hubChild = new Path
            {
                Data = Geometry.Parse("M6 6 L18 18 M18 6 L6 18"),
                Stroke = new SolidColorBrush(txtCol),
                StrokeThickness = 2.0,
                Width = 12 * previewScaleFactor,
                Height = 12 * previewScaleFactor,
                Stretch = Stretch.Uniform
            };
        }

        var hub = new Border
        {
            Width = hubD,
            Height = hubD,
            CornerRadius = new CornerRadius(hubD / 2.0),
            Background = new SolidColorBrush(baseCol),
            BorderBrush = new SolidColorBrush(Color.FromArgb(145, segCol.R, segCol.G, segCol.B)),
            BorderThickness = new Thickness(1.4),
            Child = hubChild
        };
        Canvas.SetLeft(hub, cx - hubD / 2.0);
        Canvas.SetTop(hub, cy - hubD / 2.0);
        canvas.Children.Add(hub);
    }

    // =========================================================================
    // Live Stylus Trigger & Tester (Page 1)
    // =========================================================================
    private void TriggerButtonCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string bTag) return;
        if (!Enum.TryParse<StylusTriggerButton>(bTag, out var trig)) return;

        _settings.TriggerButton = trig;
        _settings.Save();
        _inputHook.ApplySettings();
        HighlightActiveTriggerButtonCard();
        UpdateMappedButtonBadge();
        SettingsChanged?.Invoke();
        RefreshOverviewStatus();
    }

    private void HighlightActiveTriggerButtonCard()
    {
        if (BtnTrigFrontSide is null) return;
        (Button Btn, StylusTriggerButton Trig)[] map =
        [
            (BtnTrigFrontSide, StylusTriggerButton.FirstBarrelButton),
            (BtnTrigBackSide, StylusTriggerButton.BackEraserButton),
            (BtnTrigTopCap, StylusTriggerButton.TopCapButton),
            (BtnTrigBothSide, StylusTriggerButton.BothButtons)
        ];

        foreach (var (btn, trig) in map)
        {
            bool active = _settings.TriggerButton == trig;
            btn.BorderBrush = new SolidColorBrush(active ? Color.FromRgb(37, 116, 245) : Color.FromRgb(47, 61, 85));
            btn.Background = new SolidColorBrush(active ? Color.FromRgb(21, 41, 68) : Color.FromRgb(19, 25, 36));
        }
    }

    private void UpdateMappedButtonBadge()
    {
        if (LblMappedFirstUsage is null) return;
        LblMappedFirstUsage.Text = _settings.TriggerButton switch
        {
            StylusTriggerButton.TopCapButton => Win32.FormatHidUsageName(_settings.TopButtonHidUsage == 0 ? Win32.HID_USAGE_INVERT : _settings.TopButtonHidUsage),
            StylusTriggerButton.BackEraserButton => "Eraser / Barrel 2 (0x45 / 0x5A)",
            StylusTriggerButton.BothButtons => "Barrel 1 + Back Button",
            _ => Win32.FormatHidUsageName(_settings.FirstButtonHidUsage == 0 ? Win32.HID_USAGE_BARREL_SWITCH : _settings.FirstButtonHidUsage)
        };
    }

    private void TriggerConfig_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || _settings is null || CmbTriggerGesture is null) return;

        if (CmbTriggerGesture.SelectedItem is ComboBoxItem gi && gi.Tag is string gTag &&
            Enum.TryParse<StylusTriggerGesture>(gTag, out var gest))
        {
            _settings.TriggerGesture = gest;
        }

        _settings.Save();
        _inputHook.ApplySettings();
        SettingsChanged?.Invoke();
        RefreshOverviewStatus();
    }

    private void ToggleLiveCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_inputHook.LiveTesterCaptureActive && !_autoDetectingFirstButton)
        {
            StopLiveTesterCapture();
        }
        else
        {
            _autoDetectingFirstButton = false;
            _inputHook.LiveTesterCaptureActive = true;
            UpdateLiveCaptureButtons();
            AppendTesterLog("[TEST MODE ON] Stylus wheel triggers paused while inspecting HID & PT_PEN events.");
        }
    }

    private void AutoDetectFirstButton_Click(object sender, RoutedEventArgs e)
    {
        if (_autoDetectingFirstButton)
        {
            StopLiveTesterCapture();
            TxtAutoDetectHint.Text = "Auto-detect cancelled. Your current First Button mapping was kept.";
            return;
        }

        _autoDetectingFirstButton = true;
        _inputHook.LiveTesterCaptureActive = true;
        UpdateLiveCaptureButtons();
        TxtAutoDetectHint.Text = "Listening... Hover your stylus over the screen and press ONLY your first barrel button.";
        TxtAutoDetectHint.Foreground = PillActiveFg;
        AppendTesterLog("[AUTO-DETECT] Waiting for next stylus barrel button press...");
    }

    private void ResetFirstUsage_Click(object sender, RoutedEventArgs e)
    {
        _autoDetectingFirstButton = false;
        _settings.TriggerButton = StylusTriggerButton.FirstBarrelButton;
        _settings.FirstButtonHidUsage = Win32.HID_USAGE_BARREL_SWITCH;
        _settings.TopButtonHidUsage = Win32.HID_USAGE_INVERT;
        _settings.Save();
        _inputHook.ApplySettings();
        HighlightActiveTriggerButtonCard();
        UpdateMappedButtonBadge();
        TxtAutoDetectHint.Text = "Reset to Front Side Button (Barrel 1, 0x44).";
        TxtAutoDetectHint.Foreground = PillIdleFg;
        UpdateLiveCaptureButtons();
        RefreshOverviewStatus();
    }

    private void ClearTesterLog_Click(object sender, RoutedEventArgs e)
    {
        LstTesterLog.Items.Clear();
        _lastLoggedHidMask = -1;
        _lastLoggedPenFlags = uint.MaxValue;
    }

    private void StopLiveTesterCapture()
    {
        _autoDetectingFirstButton = false;
        if (_inputHook is not null)
        {
            _inputHook.LiveTesterCaptureActive = false;
            _inputHook.ResetState();
        }
        UpdateLiveCaptureButtons();
    }

    private void UpdateLiveCaptureButtons()
    {
        if (BtnToggleLiveCapture is null || BtnAutoDetectFirst is null) return;
        bool active = _inputHook.LiveTesterCaptureActive;
        BtnToggleLiveCapture.Content = active && !_autoDetectingFirstButton ? "Stop Safe Test Mode" : "Start Safe Test Mode";
        BtnAutoDetectFirst.Content = _autoDetectingFirstButton ? "Listening... (Cancel)" : "Auto-Detect Button";
    }

    private void OnLiveHidPenSnapshot(HidPenSnapshot snap)
    {
        if (!IsVisible || _activePageIndex != 1) return;

        Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible || _activePageIndex != 1) return;

            SetHidPill(PillInRange, TxtPillInRange, snap.InRange, warn: false);
            SetHidPill(PillTip, TxtPillTip, snap.TipDown, warn: true);
            SetHidPill(PillBarrel1, TxtPillBarrel1, snap.Barrel1Down, warn: false);
            SetHidPill(PillBarrel2, TxtPillBarrel2, snap.Barrel2Down, warn: false);
            SetHidPill(PillEraser, TxtPillEraser, snap.EraserDown, warn: true);
            SetHidPill(PillInvert, TxtPillInvert, snap.InvertDown, warn: true);

            string usagesText = snap.ActiveUsages is { Length: > 0 }
                ? string.Join(", ", snap.ActiveUsages.Select(Win32.FormatHidUsageName))
                : "None (Stylus out of range)";
            string posText = snap.HasScreenPosition ? $"  •  Pen Tip: ({snap.ScreenX}, {snap.ScreenY})" : "";
            LblLiveHidUsages.Text = $"HID Pen: {usagesText}{posText}";

            bool matchesTrigger = _inputHook.TriggerEngine.EvaluateTargetButtonDown(in snap);
            LblTriggerMatchStatus.Text = matchesTrigger ? "Trigger Match: ACTIVE" : "Trigger Match: Idle";
            LblTriggerMatchStatus.Foreground = matchesTrigger ? PillActiveFg : PillIdleFg;

            if (_autoDetectingFirstButton && snap.InRange && snap.ActiveUsages is { Length: > 0 })
            {
                ushort detected = 0;
                foreach (ushort u in snap.ActiveUsages)
                {
                    if (u != Win32.HID_USAGE_IN_RANGE && u != Win32.HID_USAGE_TIP_SWITCH)
                    {
                        detected = u;
                        break;
                    }
                }

                if (detected != 0)
                {
                    _autoDetectingFirstButton = false;
                    _inputHook.LiveTesterCaptureActive = false;
                    _inputHook.ResetState();

                    if (detected == Win32.HID_USAGE_INVERT)
                    {
                        _settings.TopButtonHidUsage = detected;
                        _settings.TriggerButton = StylusTriggerButton.TopCapButton;
                    }
                    else if (detected == Win32.HID_USAGE_ERASER || detected == Win32.HID_USAGE_SECONDARY_BARREL)
                    {
                        _settings.TriggerButton = StylusTriggerButton.BackEraserButton;
                    }
                    else
                    {
                        _settings.FirstButtonHidUsage = detected;
                        _settings.TriggerButton = StylusTriggerButton.FirstBarrelButton;
                    }

                    _settings.Save();
                    _inputHook.ApplySettings();

                    HighlightActiveTriggerButtonCard();
                    UpdateMappedButtonBadge();

                    string name = Win32.FormatHidUsageName(detected);
                    TxtAutoDetectHint.Text = $"Detected & bound pen button: {name}.";
                    TxtAutoDetectHint.Foreground = PillActiveFg;
                    UpdateLiveCaptureButtons();
                    RefreshOverviewStatus();
                    AppendTesterLog($"[AUTO-DETECTED] Bound Trigger → {_settings.TriggerButton} ({name})");
                }
            }

            int mask = (snap.InRange ? 1 : 0) | (snap.TipDown ? 2 : 0) | (snap.Barrel1Down ? 4 : 0)
                     | (snap.Barrel2Down ? 8 : 0) | (snap.EraserDown ? 16 : 0) | (snap.InvertDown ? 32 : 0);
            if (mask != _lastLoggedHidMask)
            {
                _lastLoggedHidMask = mask;
                AppendTesterLog($"[HID Pen] {usagesText}{(matchesTrigger ? "  ★ TRIGGER MATCH" : "")}");
            }
        });
    }

    private static void SetHidPill(Border border, TextBlock label, bool active, bool warn)
    {
        border.Background = active ? (warn ? PillWarnBg : PillActiveBg) : PillIdleBg;
        border.BorderBrush = active ? (warn ? PillWarnBorder : PillActiveBorder) : PillIdleBorder;
        label.Foreground = active ? (warn ? PillWarnFg : PillActiveFg) : PillIdleFg;
    }

    private void AppendTesterLog(string line)
    {
        LstTesterLog.Items.Insert(0, $"{DateTime.Now:HH:mm:ss.fff}  {line}");
        while (LstTesterLog.Items.Count > 80)
            LstTesterLog.Items.RemoveAt(LstTesterLog.Items.Count - 1);
    }

    // =========================================================================
    // Ring & Sub-Menu Editor (Page 3)
    // =========================================================================
    private void InitializeEditorDropdowns()
    {
        var actionKindItems = new (RingActionKind Kind, string Label)[]
        {
            (RingActionKind.XournalCommand, "Xournal++ Action"),
            (RingActionKind.OpenUrlOrApp, "Open URL / App (e.g. Gemini)"),
            (RingActionKind.CustomShortcut, "Custom Keyboard Shortcut"),
            (RingActionKind.ToggleScrollZoomLock, "Toggle Scroll & Zoom Lock"),
            (RingActionKind.OpenCompactKeyboard, "Open Floating Compact Keyboard"),
            (RingActionKind.OpenClipboardHistory, "Clipboard History (Win+V)"),
            (RingActionKind.TextToolWithOptionalKeyboard, "Text Tool + Floating Compact Keyboard")
        };

        foreach (var (kind, label) in actionKindItems)
        {
            CmbMainActionKind.Items.Add(new ComboBoxItem { Content = label, Tag = kind });
            CmbSubActionKind.Items.Add(new ComboBoxItem { Content = label, Tag = kind });
            CmbNestedSubActionKind.Items.Add(new ComboBoxItem { Content = label, Tag = kind });
        }

        CmbSubIcon.Items.Add(new ComboBoxItem { Content = "(None / Use Swatch or Dot)", Tag = "" });
        CmbNestedSubIcon.Items.Add(new ComboBoxItem { Content = "(None / Use Swatch or Dot)", Tag = "" });
        foreach (var ic in IconLibrary.All)
        {
            CmbMainIcon.Items.Add(new ComboBoxItem { Content = ic.DisplayName, Tag = ic.Key });
            CmbSubIcon.Items.Add(new ComboBoxItem { Content = ic.DisplayName, Tag = ic.Key });
            CmbNestedSubIcon.Items.Add(new ComboBoxItem { Content = ic.DisplayName, Tag = ic.Key });
        }

        foreach (var preset in XournalActionCatalog.All)
        {
            CmbMainXournalPreset.Items.Add(new ComboBoxItem { Content = preset.DisplayName, Tag = preset });
            CmbSubXournalPreset.Items.Add(new ComboBoxItem { Content = preset.DisplayName, Tag = preset });
            CmbNestedSubXournalPreset.Items.Add(new ComboBoxItem { Content = preset.DisplayName, Tag = preset });
        }
    }

    private void PopulateMainSlicesList(int selectIndex)
    {
        _suppressUiEvents = true;
        try
        {
            MainSlicesList.Items.Clear();
            for (int i = 0; i < _workingLayout.Count; i++)
            {
                var item = _workingLayout[i];
                string subTag = item.SubItems.Count > 0 ? $"  ({item.SubItems.Count} sub)" : "";
                MainSlicesList.Items.Add($"{i + 1}. {item.Label}{subTag}");
            }
            if (_workingLayout.Count > 0)
                MainSlicesList.SelectedIndex = Math.Clamp(selectIndex, 0, _workingLayout.Count - 1);
        }
        finally
        {
            _suppressUiEvents = false;
        }

        LoadSelectedMainIntoInspector();
        RenderEditorPreview();
    }

    private RingMainItem? SelectedMain =>
        MainSlicesList.SelectedIndex >= 0 && MainSlicesList.SelectedIndex < _workingLayout.Count
            ? _workingLayout[MainSlicesList.SelectedIndex] : null;

    private RingSubItem? SelectedSub =>
        SelectedMain is not null && SubItemsList.SelectedIndex >= 0 && SubItemsList.SelectedIndex < SelectedMain.SubItems.Count
            ? SelectedMain.SubItems[SubItemsList.SelectedIndex] : null;

    private RingSubItem? SelectedNestedSub =>
        SelectedSub is not null && NestedSubItemsList.SelectedIndex >= 0 && NestedSubItemsList.SelectedIndex < SelectedSub.SubItems.Count
            ? SelectedSub.SubItems[NestedSubItemsList.SelectedIndex] : null;

    private void MainSlicesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        LoadSelectedMainIntoInspector();
        RenderEditorPreview();
    }

    private void LoadSelectedMainIntoInspector()
    {
        var item = SelectedMain;
        if (item is null) return;

        _suppressUiEvents = true;
        try
        {
            TxtMainLabel.Text = item.Label;
            TxtMainSubLabel.Text = item.SubLabel ?? "";
            TxtMainAccent.Text = item.AccentHex;
            TxtMainShortcut.Text = item.DirectAction.Shortcut;
            TxtMainUrlOrApp.Text = item.DirectAction.UrlOrApp;
            TxtMainWindowMatch.Text = item.DirectAction.WindowMatch;

            SelectComboByTag(CmbMainActionKind, item.DirectAction.Kind);
            SelectComboByTag(CmbMainIcon, item.IconKey);
            SelectXournalPreset(CmbMainXournalPreset, item.DirectAction.Command, item.DirectAction.Arg1);
            UpdateMainActionVisibility(item.DirectAction.Kind);

            PopulateSubItemsList(selectIndex: 0);
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void PopulateSubItemsList(int selectIndex)
    {
        var main = SelectedMain;
        SubItemsList.Items.Clear();
        if (main is null) return;

        for (int i = 0; i < main.SubItems.Count; i++)
        {
            var s = main.SubItems[i];
            string nestedTag = s.HasNestedSubItems ? $"  › ({s.SubItems.Count})" : "";
            SubItemsList.Items.Add($"{i + 1}. {s.Label}{nestedTag}");
        }

        if (main.SubItems.Count > 0)
        {
            SubItemsList.SelectedIndex = Math.Clamp(selectIndex, 0, main.SubItems.Count - 1);
            PanelSubInspector.IsEnabled = true;
            LoadSelectedSubIntoInspector();
        }
        else
        {
            PanelSubInspector.IsEnabled = false;
            TxtSubLabel.Text = "";
            TxtSubShortcut.Text = "";
            TxtSubUrlOrApp.Text = "";
            TxtSubWindowMatch.Text = "";
            TxtSubSwatch.Text = "";
            TxtSubBadge.Text = "";
            TxtSubSizeDot.Text = "";
            PopulateNestedSubItemsList(selectIndex: 0);
        }
    }

    private void SubItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        LoadSelectedSubIntoInspector();
    }

    private void LoadSelectedSubIntoInspector()
    {
        var sub = SelectedSub;
        if (sub is null)
        {
            PanelSubInspector.IsEnabled = false;
            PopulateNestedSubItemsList(selectIndex: 0);
            return;
        }

        bool prev = _suppressUiEvents;
        _suppressUiEvents = true;
        try
        {
            PanelSubInspector.IsEnabled = true;
            TxtSubLabel.Text = sub.Label;
            TxtSubShortcut.Text = sub.Action.Shortcut;
            TxtSubUrlOrApp.Text = sub.Action.UrlOrApp;
            TxtSubWindowMatch.Text = sub.Action.WindowMatch;
            TxtSubSwatch.Text = sub.SwatchHex ?? "";
            TxtSubBadge.Text = sub.BadgeText ?? "";
            TxtSubSizeDot.Text = sub.SizeDotDiameter > 0 ? sub.SizeDotDiameter.ToString("0.#") : "";

            SelectComboByTag(CmbSubActionKind, sub.Action.Kind);
            SelectComboByTag(CmbSubIcon, sub.IconKey ?? "");
            SelectXournalPreset(CmbSubXournalPreset, sub.Action.Command, sub.Action.Arg1);
            UpdateSubActionVisibility(sub.Action.Kind);
            PopulateNestedSubItemsList(selectIndex: 0);
        }
        finally
        {
            _suppressUiEvents = prev;
        }
    }

    private void PopulateNestedSubItemsList(int selectIndex)
    {
        var parentSub = SelectedSub;
        NestedSubItemsList.Items.Clear();

        if (parentSub is null)
        {
            CardNestedSubEditor.IsEnabled = false;
            LblNestedSubHeader.Text = "LEVEL-2 NESTED SUB-MENU ITEMS";
            PanelNestedSubInspector.IsEnabled = false;
            ClearNestedSubFields();
            return;
        }

        CardNestedSubEditor.IsEnabled = true;
        LblNestedSubHeader.Text = $"LEVEL-2 NESTED ITEMS INSIDE '{parentSub.Label.ToUpperInvariant()}'";

        for (int i = 0; i < parentSub.SubItems.Count; i++)
            NestedSubItemsList.Items.Add($"{i + 1}. {parentSub.SubItems[i].Label}");

        if (parentSub.SubItems.Count > 0)
        {
            NestedSubItemsList.SelectedIndex = Math.Clamp(selectIndex, 0, parentSub.SubItems.Count - 1);
            PanelNestedSubInspector.IsEnabled = true;
            LoadSelectedNestedSubIntoInspector();
        }
        else
        {
            PanelNestedSubInspector.IsEnabled = false;
            ClearNestedSubFields();
        }
    }

    private void ClearNestedSubFields()
    {
        TxtNestedSubLabel.Text = "";
        TxtNestedSubShortcut.Text = "";
        TxtNestedSubUrlOrApp.Text = "";
        TxtNestedSubWindowMatch.Text = "";
        TxtNestedSubSwatch.Text = "";
        TxtNestedSubBadge.Text = "";
        TxtNestedSubSizeDot.Text = "";
    }

    private void NestedSubItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        LoadSelectedNestedSubIntoInspector();
    }

    private void LoadSelectedNestedSubIntoInspector()
    {
        var nested = SelectedNestedSub;
        if (nested is null)
        {
            PanelNestedSubInspector.IsEnabled = false;
            ClearNestedSubFields();
            return;
        }

        bool prev = _suppressUiEvents;
        _suppressUiEvents = true;
        try
        {
            PanelNestedSubInspector.IsEnabled = true;
            TxtNestedSubLabel.Text = nested.Label;
            TxtNestedSubShortcut.Text = nested.Action.Shortcut;
            TxtNestedSubUrlOrApp.Text = nested.Action.UrlOrApp;
            TxtNestedSubWindowMatch.Text = nested.Action.WindowMatch;
            TxtNestedSubSwatch.Text = nested.SwatchHex ?? "";
            TxtNestedSubBadge.Text = nested.BadgeText ?? "";
            TxtNestedSubSizeDot.Text = nested.SizeDotDiameter > 0 ? nested.SizeDotDiameter.ToString("0.#") : "";

            SelectComboByTag(CmbNestedSubActionKind, nested.Action.Kind);
            SelectComboByTag(CmbNestedSubIcon, nested.IconKey ?? "");
            SelectXournalPreset(CmbNestedSubXournalPreset, nested.Action.Command, nested.Action.Arg1);
            UpdateNestedSubActionVisibility(nested.Action.Kind);
        }
        finally
        {
            _suppressUiEvents = prev;
        }
    }

    private void MainField_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || SelectedMain is null) return;
        var m = SelectedMain;
        m.Label = string.IsNullOrWhiteSpace(TxtMainLabel.Text) ? "Action" : TxtMainLabel.Text.Trim();
        m.SubLabel = TxtMainSubLabel.Text.Trim();
        m.AccentHex = string.IsNullOrWhiteSpace(TxtMainAccent.Text) ? "#1E90FF" : TxtMainAccent.Text.Trim();
        m.DirectAction.Shortcut = TxtMainShortcut.Text.Trim();
        m.DirectAction.UrlOrApp = TxtMainUrlOrApp.Text.Trim();
        m.DirectAction.WindowMatch = TxtMainWindowMatch.Text.Trim();
        if (CmbMainIcon.SelectedItem is ComboBoxItem ic && ic.Tag is string key)
            m.IconKey = key;

        int idx = MainSlicesList.SelectedIndex;
        _suppressUiEvents = true;
        string subTag = m.SubItems.Count > 0 ? $"  ({m.SubItems.Count} sub)" : "";
        MainSlicesList.Items[idx] = $"{idx + 1}. {m.Label}{subTag}";
        MainSlicesList.SelectedIndex = idx;
        _suppressUiEvents = false;
        RenderEditorPreview();
    }

    private void MainActionKind_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || SelectedMain is null) return;
        if (CmbMainActionKind.SelectedItem is ComboBoxItem ci && ci.Tag is RingActionKind kind)
        {
            SelectedMain.DirectAction.Kind = kind;
            SelectedMain.IsScrollLockSlot = kind == RingActionKind.ToggleScrollZoomLock;
            UpdateMainActionVisibility(kind);
        }
    }

    private void MainXournalPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || SelectedMain is null) return;
        if (CmbMainXournalPreset.SelectedItem is ComboBoxItem ci && ci.Tag is XournalActionPreset preset)
        {
            SelectedMain.DirectAction.Command = preset.Command;
            SelectedMain.DirectAction.Arg1 = preset.Arg1;
        }
    }

    private void SubField_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || SelectedSub is null) return;
        var s = SelectedSub;
        s.Label = string.IsNullOrWhiteSpace(TxtSubLabel.Text) ? "Sub Action" : TxtSubLabel.Text.Trim();
        s.Action.Shortcut = TxtSubShortcut.Text.Trim();
        s.Action.UrlOrApp = TxtSubUrlOrApp.Text.Trim();
        s.Action.WindowMatch = TxtSubWindowMatch.Text.Trim();
        s.SwatchHex = string.IsNullOrWhiteSpace(TxtSubSwatch.Text) ? null : TxtSubSwatch.Text.Trim();
        s.BadgeText = string.IsNullOrWhiteSpace(TxtSubBadge.Text) ? null : TxtSubBadge.Text.Trim();
        s.SizeDotDiameter = double.TryParse(TxtSubSizeDot.Text, out double d) && d > 0 ? Math.Clamp(d, 4, 24) : 0;

        if (CmbSubIcon.SelectedItem is ComboBoxItem ic && ic.Tag is string key)
            s.IconKey = string.IsNullOrWhiteSpace(key) ? null : key;

        int idx = SubItemsList.SelectedIndex;
        _suppressUiEvents = true;
        string nestedTag = s.HasNestedSubItems ? $"  › ({s.SubItems.Count})" : "";
        SubItemsList.Items[idx] = $"{idx + 1}. {s.Label}{nestedTag}";
        SubItemsList.SelectedIndex = idx;
        LblNestedSubHeader.Text = $"LEVEL-2 NESTED ITEMS INSIDE '{s.Label.ToUpperInvariant()}'";
        _suppressUiEvents = false;
        RenderEditorPreview();
    }

    private void SubActionKind_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || SelectedSub is null) return;
        if (CmbSubActionKind.SelectedItem is ComboBoxItem ci && ci.Tag is RingActionKind kind)
        {
            SelectedSub.Action.Kind = kind;
            UpdateSubActionVisibility(kind);
        }
    }

    private void SubXournalPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || SelectedSub is null) return;
        if (CmbSubXournalPreset.SelectedItem is ComboBoxItem ci && ci.Tag is XournalActionPreset preset)
        {
            SelectedSub.Action.Command = preset.Command;
            SelectedSub.Action.Arg1 = preset.Arg1;
        }
    }

    private void NestedSubField_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || SelectedNestedSub is null) return;
        var ns = SelectedNestedSub;
        ns.Label = string.IsNullOrWhiteSpace(TxtNestedSubLabel.Text) ? "Nested Action" : TxtNestedSubLabel.Text.Trim();
        ns.Action.Shortcut = TxtNestedSubShortcut.Text.Trim();
        ns.Action.UrlOrApp = TxtNestedSubUrlOrApp.Text.Trim();
        ns.Action.WindowMatch = TxtNestedSubWindowMatch.Text.Trim();
        ns.SwatchHex = string.IsNullOrWhiteSpace(TxtNestedSubSwatch.Text) ? null : TxtNestedSubSwatch.Text.Trim();
        ns.BadgeText = string.IsNullOrWhiteSpace(TxtNestedSubBadge.Text) ? null : TxtNestedSubBadge.Text.Trim();
        ns.SizeDotDiameter = double.TryParse(TxtNestedSubSizeDot.Text, out double d) && d > 0 ? Math.Clamp(d, 4, 24) : 0;

        if (CmbNestedSubIcon.SelectedItem is ComboBoxItem ic && ic.Tag is string key)
            ns.IconKey = string.IsNullOrWhiteSpace(key) ? null : key;

        int idx = NestedSubItemsList.SelectedIndex;
        _suppressUiEvents = true;
        NestedSubItemsList.Items[idx] = $"{idx + 1}. {ns.Label}";
        NestedSubItemsList.SelectedIndex = idx;
        _suppressUiEvents = false;
    }

    private void NestedSubActionKind_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || SelectedNestedSub is null) return;
        if (CmbNestedSubActionKind.SelectedItem is ComboBoxItem ci && ci.Tag is RingActionKind kind)
        {
            SelectedNestedSub.Action.Kind = kind;
            UpdateNestedSubActionVisibility(kind);
        }
    }

    private void NestedSubXournalPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || SelectedNestedSub is null) return;
        if (CmbNestedSubXournalPreset.SelectedItem is ComboBoxItem ci && ci.Tag is XournalActionPreset preset)
        {
            SelectedNestedSub.Action.Command = preset.Command;
            SelectedNestedSub.Action.Arg1 = preset.Arg1;
        }
    }

    private void UpdateMainActionVisibility(RingActionKind kind)
    {
        PanelMainXournalPreset.Visibility = kind is RingActionKind.XournalCommand or RingActionKind.TextToolWithOptionalKeyboard
            ? Visibility.Visible : Visibility.Collapsed;
        PanelMainShortcut.Visibility = kind == RingActionKind.CustomShortcut
            ? Visibility.Visible : Visibility.Collapsed;
        PanelMainUrlOrApp.Visibility = kind == RingActionKind.OpenUrlOrApp
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateSubActionVisibility(RingActionKind kind)
    {
        PanelSubXournalPreset.Visibility = kind is RingActionKind.XournalCommand or RingActionKind.TextToolWithOptionalKeyboard
            ? Visibility.Visible : Visibility.Collapsed;
        PanelSubShortcut.Visibility = kind == RingActionKind.CustomShortcut
            ? Visibility.Visible : Visibility.Collapsed;
        PanelSubUrlOrApp.Visibility = kind == RingActionKind.OpenUrlOrApp
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateNestedSubActionVisibility(RingActionKind kind)
    {
        PanelNestedSubXournalPreset.Visibility = kind is RingActionKind.XournalCommand or RingActionKind.TextToolWithOptionalKeyboard
            ? Visibility.Visible : Visibility.Collapsed;
        PanelNestedSubShortcut.Visibility = kind == RingActionKind.CustomShortcut
            ? Visibility.Visible : Visibility.Collapsed;
        PanelNestedSubUrlOrApp.Visibility = kind == RingActionKind.OpenUrlOrApp
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddMainSlice_Click(object sender, RoutedEventArgs e)
    {
        if (_workingLayout.Count >= 14)
        {
            EditorStatusText.Text = "Maximum 14 main segments recommended for comfortable stylus tapping.";
            return;
        }
        _workingLayout.Add(new RingMainItem
        {
            Id = "custom_" + Guid.NewGuid().ToString("N")[..6],
            Label = "New Action",
            SubLabel = "Custom",
            IconKey = "bolt",
            AccentHex = "#1E90FF",
            DirectAction = new RingAction { Kind = RingActionKind.CustomShortcut, Shortcut = "Ctrl+S" }
        });
        PopulateMainSlicesList(_workingLayout.Count - 1);
    }

    private void MoveMainUp_Click(object sender, RoutedEventArgs e)
    {
        int i = MainSlicesList.SelectedIndex;
        if (i <= 0) return;
        (_workingLayout[i - 1], _workingLayout[i]) = (_workingLayout[i], _workingLayout[i - 1]);
        PopulateMainSlicesList(i - 1);
    }

    private void MoveMainDown_Click(object sender, RoutedEventArgs e)
    {
        int i = MainSlicesList.SelectedIndex;
        if (i < 0 || i >= _workingLayout.Count - 1) return;
        (_workingLayout[i + 1], _workingLayout[i]) = (_workingLayout[i], _workingLayout[i + 1]);
        PopulateMainSlicesList(i + 1);
    }

    private void DeleteMainSlice_Click(object sender, RoutedEventArgs e)
    {
        int i = MainSlicesList.SelectedIndex;
        if (i < 0 || _workingLayout.Count <= 3)
        {
            EditorStatusText.Text = "Keep at least 3 segments on the main wheel.";
            return;
        }
        _workingLayout.RemoveAt(i);
        PopulateMainSlicesList(Math.Min(i, _workingLayout.Count - 1));
    }

    private void AddSubItem_Click(object sender, RoutedEventArgs e)
    {
        var main = SelectedMain;
        if (main is null) return;
        if (main.SubItems.Count >= 12)
        {
            EditorStatusText.Text = "Maximum 12 sub-items per segment recommended.";
            return;
        }
        main.SubItems.Add(new RingSubItem
        {
            Id = "sub_" + Guid.NewGuid().ToString("N")[..6],
            Label = "New Sub-Item",
            IconKey = "bolt",
            AccentHex = main.AccentHex,
            Action = new RingAction { Kind = RingActionKind.XournalCommand, Command = "pen" }
        });
        int mainIdx = MainSlicesList.SelectedIndex;
        PopulateMainSlicesList(mainIdx);
        PopulateSubItemsList(main.SubItems.Count - 1);
    }

    private void MoveSubUp_Click(object sender, RoutedEventArgs e)
    {
        var main = SelectedMain;
        int i = SubItemsList.SelectedIndex;
        if (main is null || i <= 0) return;
        (main.SubItems[i - 1], main.SubItems[i]) = (main.SubItems[i], main.SubItems[i - 1]);
        PopulateSubItemsList(i - 1);
        RenderEditorPreview();
    }

    private void MoveSubDown_Click(object sender, RoutedEventArgs e)
    {
        var main = SelectedMain;
        int i = SubItemsList.SelectedIndex;
        if (main is null || i < 0 || i >= main.SubItems.Count - 1) return;
        (main.SubItems[i + 1], main.SubItems[i]) = (main.SubItems[i], main.SubItems[i + 1]);
        PopulateSubItemsList(i + 1);
        RenderEditorPreview();
    }

    private void DeleteSubItem_Click(object sender, RoutedEventArgs e)
    {
        var main = SelectedMain;
        int i = SubItemsList.SelectedIndex;
        if (main is null || i < 0 || i >= main.SubItems.Count) return;
        main.SubItems.RemoveAt(i);
        int mainIdx = MainSlicesList.SelectedIndex;
        PopulateMainSlicesList(mainIdx);
        PopulateSubItemsList(Math.Min(i, main.SubItems.Count - 1));
    }

    private void AddNestedSubItem_Click(object sender, RoutedEventArgs e)
    {
        var parentSub = SelectedSub;
        if (parentSub is null) return;
        if (parentSub.SubItems.Count >= 10)
        {
            EditorStatusText.Text = "Maximum 10 nested sub-items per sub-menu recommended.";
            return;
        }
        parentSub.SubItems.Add(new RingSubItem
        {
            Id = "nsub_" + Guid.NewGuid().ToString("N")[..6],
            Label = "New Nested Item",
            IconKey = "bolt",
            AccentHex = parentSub.AccentHex ?? _settings.WheelAccentColorHex,
            Action = new RingAction { Kind = RingActionKind.XournalCommand, Command = "pen" }
        });
        int subIdx = SubItemsList.SelectedIndex;
        PopulateSubItemsList(subIdx);
        PopulateNestedSubItemsList(parentSub.SubItems.Count - 1);
    }

    private void MoveNestedSubUp_Click(object sender, RoutedEventArgs e)
    {
        var parentSub = SelectedSub;
        int i = NestedSubItemsList.SelectedIndex;
        if (parentSub is null || i <= 0) return;
        (parentSub.SubItems[i - 1], parentSub.SubItems[i]) = (parentSub.SubItems[i], parentSub.SubItems[i - 1]);
        PopulateNestedSubItemsList(i - 1);
    }

    private void MoveNestedSubDown_Click(object sender, RoutedEventArgs e)
    {
        var parentSub = SelectedSub;
        int i = NestedSubItemsList.SelectedIndex;
        if (parentSub is null || i < 0 || i >= parentSub.SubItems.Count - 1) return;
        (parentSub.SubItems[i + 1], parentSub.SubItems[i]) = (parentSub.SubItems[i], parentSub.SubItems[i + 1]);
        PopulateNestedSubItemsList(i + 1);
    }

    private void DeleteNestedSubItem_Click(object sender, RoutedEventArgs e)
    {
        var parentSub = SelectedSub;
        int i = NestedSubItemsList.SelectedIndex;
        if (parentSub is null || i < 0 || i >= parentSub.SubItems.Count) return;
        parentSub.SubItems.RemoveAt(i);
        int subIdx = SubItemsList.SelectedIndex;
        PopulateSubItemsList(subIdx);
        PopulateNestedSubItemsList(Math.Min(i, parentSub.SubItems.Count - 1));
    }

    private void SaveLayout_Click(object sender, RoutedEventArgs e)
    {
        if (!RingLayoutStore.ValidateLayout(_workingLayout, out var validationError))
        {
            EditorStatusText.Text = $"Cannot save: {validationError}";
            EditorStatusText.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            return;
        }

        var saved = _workingLayout.Select(i => i.Clone()).ToList();
        RingLayoutStore.Save(saved);
        LayoutSaved?.Invoke(saved);
        EditorStatusText.Foreground = PillActiveFg;
        EditorStatusText.Text = $"Validated & saved {saved.Count} segments cleanly! Your stylus wheel is updated immediately.";
    }

    private void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(
            "Reset all segments and sub-menus back to the default TatchiPen Ringu layout (including Gemini)?",
            AppPaths.AppDisplayName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

        _workingLayout = RingLayoutStore.ResetToDefaults();
        LayoutSaved?.Invoke(_workingLayout.Select(i => i.Clone()).ToList());
        PopulateMainSlicesList(0);
        EditorStatusText.Text = "Restored default TatchiPen Ringu layout.";
    }

    private void CaptureMainShortcut_Click(object sender, RoutedEventArgs e)
    {
        _capturingMainShortcut = true;
        _capturingSubShortcut = false;
        _capturingNestedSubShortcut = false;
        BtnCaptureMainShortcut.Content = "Press keys...";
    }

    private void CaptureSubShortcut_Click(object sender, RoutedEventArgs e)
    {
        _capturingSubShortcut = true;
        _capturingMainShortcut = false;
        _capturingNestedSubShortcut = false;
        BtnCaptureSubShortcut.Content = "Press...";
    }

    private void CaptureNestedSubShortcut_Click(object sender, RoutedEventArgs e)
    {
        _capturingNestedSubShortcut = true;
        _capturingMainShortcut = false;
        _capturingSubShortcut = false;
        BtnCaptureNestedSubShortcut.Content = "Press...";
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingMainShortcut && !_capturingSubShortcut && !_capturingNestedSubShortcut) return;

        Key k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        e.Handled = true;
        var parts = new List<string>();
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(FormatKeyName(k));

        string chord = string.Join("+", parts);
        if (_capturingMainShortcut)
        {
            _capturingMainShortcut = false;
            BtnCaptureMainShortcut.Content = "Record Keys";
            TxtMainShortcut.Text = chord;
        }
        else if (_capturingSubShortcut)
        {
            _capturingSubShortcut = false;
            BtnCaptureSubShortcut.Content = "Record";
            TxtSubShortcut.Text = chord;
        }
        else if (_capturingNestedSubShortcut)
        {
            _capturingNestedSubShortcut = false;
            BtnCaptureNestedSubShortcut.Content = "Record";
            TxtNestedSubShortcut.Text = chord;
        }
    }

    private static string FormatKeyName(Key k)
    {
        string s = k.ToString();
        if (s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1])) return s[1].ToString();
        return s;
    }

    // =========================================================================
    // Sliders, Checkboxes & General App Activation (Pages 1, 2, 4)
    // =========================================================================
    private void SliderSetting_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || _settings is null || SldSubDelay is null || SldHoverArm is null || SldShortPressMax is null || SldRingScale is null) return;
        _settings.RingScale = Math.Round(SldRingScale.Value, 2);
        _settings.RingOpacity = Math.Round(SldRingOpacity.Value, 2);
        _settings.AnimationSpeed = Math.Round(SldAnimSpeed.Value, 2);
        _settings.MagneticPullStrength = Math.Round(SldMagPull.Value, 2);
        _settings.HoverShortPressMaxMs = (int)Math.Round(SldShortPressMax.Value);
        _settings.HoldTriggerMs = (int)Math.Round(SldHoldTrigger.Value);
        _settings.HoverHoldArmWindowMs = (int)Math.Round(SldHoverArm.Value);
        _settings.SubRingHoverDelayMs = (int)Math.Round(SldSubDelay.Value);
        UpdateSliderLabels();
        HighlightActiveWheelStyleCard();
        RenderStyleStudioPreview();
        _settings.Save();
        _inputHook.ApplySettings();
        SettingsChanged?.Invoke();
        RefreshOverviewStatus();
    }

    private void SettingCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || _settings is null || ChkAutoCheckUpdates is null || ChkFallbackHotkey is null || ChkShowCenterReadout is null) return;
        _settings.ShowCenterReadout = ChkShowCenterReadout.IsChecked == true;
        _settings.ShowCompactLabels = ChkShowCompactLabels.IsChecked == true;
        _settings.HighContrastBorders = ChkHighContrastBorders.IsChecked == true;
        _settings.MagneticPullEnabled = ChkMagneticPull.IsChecked == true;
        _settings.ReducedMotion = ChkReducedMotion.IsChecked == true;
        _settings.TriggersEnabled = ChkTriggersEnabled.IsChecked == true;
        _settings.StartWithWindows = ChkStartWithWindows.IsChecked == true;
        _settings.AutoOpenCompactKeyboardOnText = ChkAutoKeyboardText.IsChecked == true;
        _settings.EnableFallbackHotkey = ChkFallbackHotkey.IsChecked == true;
        _settings.AutoCheckUpdatesOnStartup = ChkAutoCheckUpdates.IsChecked == true;
        _settings.Save();
        _inputHook.ApplySettings();
        StartupManager.SetEnabled(_settings.StartWithWindows);
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
        RefreshOverviewStatus();
    }

    private void ActivationMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (CmbActivationMode.SelectedItem is ComboBoxItem ci && ci.Tag is string tag && Enum.TryParse<AppActivationMode>(tag, out var mode))
        {
            _settings.ActivationMode = mode;
            _settings.Save();
            PanelAllowedApps.Visibility = mode == AppActivationMode.AllowedAppsOnly ? Visibility.Visible : Visibility.Collapsed;
            SettingsChanged?.Invoke();
            RefreshOverviewStatus();
        }
    }

    private void RefreshRunningApps()
    {
        try
        {
            var names = Process.GetProcesses()
                .Where(p => p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.ProcessName))
                .Select(p => p.ProcessName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
                .ToList();
            CmbRunningApps.ItemsSource = names;
            if (names.Count > 0) CmbRunningApps.SelectedIndex = 0;
        }
        catch { }
    }

    private void AddAllowedApp_Click(object sender, RoutedEventArgs e)
    {
        var name = AppSettings.NormalizeProcName(TxtNewAllowedApp.Text);
        if (!InputSanitizer.IsValidProcessName(name)) return;
        if (!_settings.AllowedProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            _settings.AllowedProcessNames.Add(name);
            _settings.Save();
            LstAllowedApps.ItemsSource = null;
            LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
            RefreshOverviewStatus();
        }
        TxtNewAllowedApp.Text = "";
    }

    private void AddRunningApp_Click(object sender, RoutedEventArgs e)
    {
        if (CmbRunningApps.SelectedItem is not string name || string.IsNullOrWhiteSpace(name)) return;
        if (!_settings.AllowedProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            _settings.AllowedProcessNames.Add(name);
            _settings.Save();
            LstAllowedApps.ItemsSource = null;
            LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
            RefreshOverviewStatus();
        }
    }

    private void RemoveAllowedApp_Click(object sender, RoutedEventArgs e)
    {
        if (LstAllowedApps.SelectedItem is not string name) return;
        _settings.AllowedProcessNames.RemoveAll(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        LstAllowedApps.ItemsSource = null;
        LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
        RefreshOverviewStatus();
    }

    // =========================================================================
    // Overview, Updates & Legal Actions
    // =========================================================================
    public async Task TriggerUpdateCheckAsync()
    {
        BtnCheckUpdates.IsEnabled = false;
        BtnInstallUpdate.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = $"Checking GitHub Releases ({AppPaths.GitHubOwner}/{AppPaths.GitHubRepo})...";
        try
        {
            var res = await _updater.CheckForUpdatesAsync();
            _latestUpdateCheck = res;
            UpdateStatusText.Text = res.Message;
            if (res.UpdateAvailable && (!string.IsNullOrWhiteSpace(res.DownloadUrl) || !string.IsNullOrWhiteSpace(res.InstallerUrl)))
            {
                BtnInstallUpdate.Content = $"Install v{res.LatestVersion}";
                BtnInstallUpdate.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            BtnCheckUpdates.IsEnabled = true;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        StopLiveTesterCapture();
        if (!_allowRealClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        StopLiveTesterCapture();
        try { _inputHook.LivePenSnapshotReceived -= OnLiveHidPenSnapshot; } catch { }
        try { _hwndSource?.RemoveHook(WndProc); } catch { }
        base.OnClosed(e);
    }

    private void TestRing_Click(object sender, RoutedEventArgs e) => TestRingRequested?.Invoke();
    private void GoToTester_Click(object sender, RoutedEventArgs e) => SelectTab(1);
    private void GoToWheelStyle_Click(object sender, RoutedEventArgs e) => SelectTab(2);
    private void GoToEditor_Click(object sender, RoutedEventArgs e) => SelectTab(3);

    private async void ToggleScrollLock_Click(object sender, RoutedEventArgs e)
    {
        await _scrollLock.ToggleAsync();
        RefreshOverviewStatus();
    }

    private async void SetupTouchHardware_Click(object sender, RoutedEventArgs e)
    {
        BtnSetupTouchHardware.IsEnabled = false;
        try
        {
            var (_, msg) = await _scrollLock.InstallHardwareTouchTasksWithUacAsync();
            TouchHardwareInfoText.Text = msg;
            RefreshOverviewStatus();
        }
        finally
        {
            BtnSetupTouchHardware.IsEnabled = true;
        }
    }

    private void RepairBridge_Click(object sender, RoutedEventArgs e)
        => SetSetupSummary(XournalConfigManager.EnsureBridgeInstalledAndEnabled());

    private async void OpenKeyboard_Click(object sender, RoutedEventArgs e)
        => await _keyboard.OpenFloatingCompactKeyboardAsync();

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        => await TriggerUpdateCheckAsync();

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdateCheck is null) return;
        BtnInstallUpdate.IsEnabled = false;
        BtnCheckUpdates.IsEnabled = false;
        try
        {
            var progress = new Progress<string>(msg => UpdateStatusText.Text = msg);
            var apply = await _updater.DownloadStageAndLaunchUpdaterAsync(_latestUpdateCheck, progress);
            UpdateStatusText.Text = apply.Message;
            if (apply.RequiresRestart)
            {
                await Task.Delay(500);
                Application.Current.Shutdown(0);
            }
        }
        finally
        {
            BtnInstallUpdate.IsEnabled = true;
            BtnCheckUpdates.IsEnabled = true;
        }
    }

    private static void OpenSafeUrl(string url)
    {
        try
        {
            if (InputSanitizer.TryValidateTrustedGitHubHttpsUrl(url, out var uri) && uri is not null)
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch { }
    }

    private void OpenRepo_Click(object sender, RoutedEventArgs e) => OpenSafeUrl(AppPaths.GitHubRepoUrl);
    private void OpenReleases_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/releases");
    private void OpenLicense_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/LICENSE");
    private void OpenPrivacy_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/PRIVACY.md");
    private void OpenSecurity_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/SECURITY.md");
    private void OpenContributing_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/CONTRIBUTING.md");

    private static void SelectComboByTag(ComboBox combo, object tagValue)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem ci && Equals(ci.Tag, tagValue))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static void SelectXournalPreset(ComboBox combo, string cmd, string arg1)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem ci && ci.Tag is XournalActionPreset p &&
                string.Equals(p.Command, cmd, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.Arg1, arg1 ?? "", StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }
}
