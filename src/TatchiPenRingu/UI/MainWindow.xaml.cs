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
    private bool _capturingMainGeminiShortcut;
    private bool _capturingSubShortcut;
    private bool _capturingNestedSubShortcut;
    private bool _autoDetectingFirstButton;
    private int _activePageIndex;
    private int _lastLoggedHidMask = -1;
    private uint _lastLoggedPenFlags = uint.MaxValue;
    private UpdateCheckResult? _latestUpdateCheck;
    private int _triggerCount;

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
        ApplyThemeResources();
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

    /// <summary>
    /// Live Light Mode / Dark Mode + Accent Color Wheel dynamic resource switcher across the entire Settings UI.
    /// </summary>
    public void ApplyThemeResources()
    {
        bool light = _settings.IsEffectiveAppLightTheme();
        var accent = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(37, 116, 245));
        bool brightAccent = AppSettings.IsBrightHex(_settings.WheelAccentColorHex);

        void SetBrush(string key, Color col) => Resources[key] = new SolidColorBrush(col);

        if (light)
        {
            SetBrush("BgCanvas", Color.FromRgb(243, 246, 251));
            SetBrush("BgRail", Color.FromRgb(234, 240, 248));
            SetBrush("BgCard", Color.FromRgb(255, 255, 255));
            SetBrush("BgInput", Color.FromRgb(248, 250, 253));
            SetBrush("BgHover", Color.FromRgb(230, 238, 249));
            SetBrush("BorderSubtle", Color.FromRgb(203, 213, 225));
            SetBrush("BorderStrong", Color.FromRgb(148, 163, 184));
            SetBrush("AccentSoftBrush", ActionRingWindow.BlendColor(Colors.White, accent, 0.14));
            SetBrush("TextPrimary", Color.FromRgb(15, 23, 42));
            SetBrush("TextSecondary", Color.FromRgb(51, 65, 85));
            SetBrush("TextMuted", Color.FromRgb(100, 116, 139));
            SetBrush("DangerBg", Color.FromRgb(254, 242, 242));
            SetBrush("DangerBorder", Color.FromRgb(248, 113, 113));
            SetBrush("DangerFg", Color.FromRgb(185, 28, 28));
        }
        else
        {
            SetBrush("BgCanvas", Color.FromRgb(11, 15, 23));
            SetBrush("BgRail", Color.FromRgb(16, 22, 34));
            SetBrush("BgCard", Color.FromRgb(20, 28, 43));
            SetBrush("BgInput", Color.FromRgb(13, 19, 30));
            SetBrush("BgHover", Color.FromRgb(28, 39, 59));
            SetBrush("BorderSubtle", Color.FromRgb(38, 51, 74));
            SetBrush("BorderStrong", Color.FromRgb(71, 93, 130));
            SetBrush("AccentSoftBrush", ActionRingWindow.BlendColor(Color.FromRgb(16, 22, 34), accent, 0.24));
            SetBrush("TextPrimary", Color.FromRgb(248, 250, 252));
            SetBrush("TextSecondary", Color.FromRgb(203, 213, 225));
            SetBrush("TextMuted", Color.FromRgb(148, 163, 184));
            SetBrush("DangerBg", Color.FromRgb(53, 25, 34));
            SetBrush("DangerBorder", Color.FromRgb(159, 59, 77));
            SetBrush("DangerFg", Color.FromRgb(254, 205, 211));
        }

        SetBrush("AccentBrush", accent);
        SetBrush("AccentTextOnFill", brightAccent ? Color.FromRgb(15, 23, 42) : Colors.White);

        // Sync native Windows 11 titlebar theme
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int darkVal = light ? 0 : 1;
                Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));
            }
        }
        catch { }

        HighlightThemeButtons();
        HighlightNavButtons();
        HighlightActiveWheelStyleCard();
        HighlightActiveTriggerButtonCard();
        SyncAccentSwatches(_settings.WheelAccentColorHex);
    }

    private void HighlightThemeButtons()
    {
        var accentBrush = (Brush)Resources["AccentBrush"];
        var accentFg = (Brush)Resources["AccentTextOnFill"];
        var mutedFg = (Brush)Resources["TextSecondary"];

        void StyleTriple(Button? btnSys, Button? btnDark, Button? btnLight, AppThemeMode active)
        {
            if (btnSys is not null)
            {
                btnSys.Background = active == AppThemeMode.System ? accentBrush : Brushes.Transparent;
                btnSys.Foreground = active == AppThemeMode.System ? accentFg : mutedFg;
            }
            if (btnDark is not null)
            {
                btnDark.Background = active == AppThemeMode.Dark ? accentBrush : Brushes.Transparent;
                btnDark.Foreground = active == AppThemeMode.Dark ? accentFg : mutedFg;
            }
            if (btnLight is not null)
            {
                btnLight.Background = active == AppThemeMode.Light ? accentBrush : Brushes.Transparent;
                btnLight.Foreground = active == AppThemeMode.Light ? accentFg : mutedFg;
            }
        }

        StyleTriple(BtnThemeSystem, BtnThemeDark, BtnThemeLight, _settings.ThemeMode);
        StyleTriple(BtnWheelThemeSystem, BtnWheelThemeDark, BtnWheelThemeLight, _settings.WheelThemeMode);
    }

    public void RefreshForSystemThemeChange()
    {
        if (_settings.ThemeMode == AppThemeMode.System || _settings.WheelThemeMode == AppThemeMode.System)
        {
            ApplyThemeResources();
            RenderStyleStudioPreview();
            RenderEditorPreview();
            SettingsChanged?.Invoke();
        }
    }

    private void ThemeMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<AppThemeMode>(tag, out var mode)) return;
        if (_settings.ThemeMode == mode) return;

        _settings.ThemeMode = mode;
        _settings.Save();
        ApplyThemeResources();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    private void WheelThemeMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<AppThemeMode>(tag, out var mode)) return;
        if (_settings.WheelThemeMode == mode) return;

        _settings.WheelThemeMode = mode;
        _settings.Save();
        HighlightThemeButtons();
        HighlightActiveWheelStyleCard();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    public void SelectTab(int index)
    {
        _activePageIndex = Math.Clamp(index, 0, 4);
        if (_activePageIndex != 1) StopLiveTesterCapture();

        PageAppearance.Visibility = _activePageIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageStylus.Visibility = _activePageIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageEditor.Visibility = _activePageIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        PageApps.Visibility = _activePageIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = _activePageIndex == 4 ? Visibility.Visible : Visibility.Collapsed;

        HighlightNavButtons();

        if (_activePageIndex == 0) RenderStyleStudioPreview();
        if (_activePageIndex == 2) RenderEditorPreview();
    }

    private void HighlightNavButtons()
    {
        if (NavAppearance is null) return;
        Button[] navBtns = [NavAppearance, NavStylus, NavEditor, NavApps, NavAbout];
        var activeBg = (Brush)Resources["AccentSoftBrush"];
        var activeBorder = (Brush)Resources["AccentBrush"];
        var activeFg = (Brush)Resources["TextPrimary"];
        var idleFg = (Brush)Resources["TextSecondary"];

        for (int i = 0; i < navBtns.Length; i++)
        {
            bool active = i == _activePageIndex;
            navBtns[i].Background = active ? activeBg : Brushes.Transparent;
            navBtns[i].BorderBrush = active ? activeBorder : Brushes.Transparent;
            navBtns[i].Foreground = active ? activeFg : idleFg;
        }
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
            BridgeStatusText.Text = result.Message;
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
        ApplyThemeResources();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_SETTINGCHANGE)
        {
            Dispatcher.BeginInvoke(RefreshForSystemThemeChange);
        }
        else if (msg is Win32.WM_POINTERENTER or Win32.WM_POINTERUPDATE or Win32.WM_POINTERDOWN or Win32.WM_POINTERUP or Win32.WM_POINTERLEAVE)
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
            if (!Win32.GetPointerType(pointerId, out int pointerType) || !Win32.IsStrictlyPenPointerType(pointerType))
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

            LblPointerPenInfo.Text = $"PT_PEN ({msgName})  |  Flags: {flagText}  |  Pressure: {penInfo.pressure}/1024  |  Tilt: ({penInfo.tiltX}°, {penInfo.tiltY}°)";
            LblPointerPenInfo.Foreground = flags.Count > 0 ? (Brush)Resources["AccentBrush"] : (Brush)Resources["TextPrimary"];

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
            // Appearance & Wheel (Page 0)
            WheelAccentColorPicker.SetColorFromHex(_settings.WheelAccentColorHex, raiseEvent: false);
            SldColorBrightness.Value = Math.Clamp(WheelAccentColorPicker.Brightness, 0.35, 1.0);
            LblColorBrightness.Text = $"{(int)Math.Round(SldColorBrightness.Value * 100)}%";
            SldRingScale.Value = Math.Clamp(_settings.RingScale, 0.80, 1.35);
            LblRingScale.Text = $"{SldRingScale.Value:0.00}x";
            ChkShowCenterReadout.IsChecked = _settings.ShowCenterReadout;
            ChkReducedMotion.IsChecked = _settings.ReducedMotion;

            // Stylus & Pen Lock (Page 1)
            var activeGesture = _settings.TriggerGesture == StylusTriggerGesture.DoubleRightClick
                ? StylusTriggerGesture.HoverShortPress
                : _settings.TriggerGesture;
            SelectComboByTag(CmbTriggerGesture, activeGesture.ToString());
            UpdateMappedButtonBadge();
            ChkTriggersEnabled.IsChecked = _settings.TriggersEnabled;

            // Apps & Startup (Page 3)
            ChkStartWithWindows.IsChecked = StartupManager.IsEnabled();
            ChkAutoKeyboardText.IsChecked = _settings.AutoOpenCompactKeyboardOnText;
            ChkFallbackHotkey.IsChecked = _settings.EnableFallbackHotkey;
            ChkAutoCheckUpdates.IsChecked = _settings.AutoCheckUpdatesOnStartup;
            if (TxtGeminiAutoSaveFolder is not null)
                TxtGeminiAutoSaveFolder.Text = _settings.ResolveGeminiAutoSaveFolder();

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

            ApplyThemeResources();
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
            ? $"Stylus Ready (Event-Driven HID • 0% Idle CPU • {_triggerCount} opens)"
            : "Stylus Standby (Waiting for HID Pen Digitizer)";
        HookStatusText.Foreground = new SolidColorBrush(hidOk
            ? Color.FromRgb(16, 185, 129)
            : Color.FromRgb(245, 158, 11));

        if (!_settings.TriggersEnabled)
        {
            HeaderStatusText.Text = "Triggers Paused";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        }
        else if (_scrollLock.IsLocked)
        {
            HeaderStatusText.Text = "Pen Locked";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        }
        else if (hidOk)
        {
            HeaderStatusText.Text = "Stylus Ready";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        }
        else
        {
            HeaderStatusText.Text = "Standby";
            HeaderStatusDot.Fill = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        }

        var st = _bridge.LastState;
        BridgeStatusText.Text = st.BridgeResponded
            ? $"Xournal++ Bridge: Synced ({st.Tool})  •  Actions run: {_bridge.TotalActionsExecuted}"
            : "Xournal++ Bridge: Installed & Ready";

        ScrollLockStatusText.Text = _scrollLock.IsLocked
            ? (_scrollLock.IsHardwareTouchTaskReady
                ? "Pen Lock: ACTIVE (Hardware Finger Mute • Zero Snap-Back)"
                : "Pen Lock: ACTIVE (PT_TOUCH Finger Shield • Zero Snap-Back)")
            : "Pen Lock: Unlocked";
        if (_scrollLock.IsLocked)
            ScrollLockStatusText.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        else
            ScrollLockStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

        BtnToggleScrollLock.Content = _scrollLock.IsLocked ? "Unlock Pen Lock" : "Enable Pen Lock";
        BtnSetupTouchHardware.Content = _scrollLock.IsHardwareTouchTaskReady
            ? "Hardware Finger Mute: Ready"
            : "Hardware Finger Mute (1-Time UAC)";

        TouchHardwareInfoText.Text = _scrollLock.IsHardwareTouchTaskReady
            ? "Hardware finger-touch mute is ready (0 UAC prompts). Finger scrolling & pinch-zooming are completely muted while stylus writing and moving/rotating Xournal++ rulers stay 100% smooth."
            : "PT_TOUCH Finger Shield blocks finger scrolling and pinch-zooming with zero snap-back right out of the box, while stylus writing and moving/rotating Xournal++ rulers stay 100% smooth.";
    }

    // =========================================================================
    // Appearance, 6 Wheel Styles & Fixed Color Wheel (Page 0)
    // =========================================================================
    private void WheelStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<WheelVisualStyle>(tag, out var style)) return;

        _settings.WheelStyle = AppSettings.NormalizeWheelStyle(style);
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

        ApplyThemeResources();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    private void SyncAccentSwatches(string hex)
    {
        var brush = new SolidColorBrush(ActionRingWindow.ParseHex(hex, Color.FromRgb(37, 116, 245)));
        if (ActiveColorChip is not null) ActiveColorChip.Background = brush;
        if (LblSelectedColorHex is not null) LblSelectedColorHex.Text = $"{hex.ToUpperInvariant()}  •  Applied across all 6 styles";
        if (DotStyleMinimal is not null) DotStyleMinimal.Background = brush;
        if (DotStyleSoftPills is not null) DotStyleSoftPills.Background = brush;
        if (DotStyleSegmented is not null) DotStyleSegmented.Background = brush;
        if (DotStyleOrbit is not null) DotStyleOrbit.Background = brush;
        if (DotStylePrecision is not null) DotStylePrecision.Background = brush;
        if (DotStyleIcon is not null) DotStyleIcon.Background = brush;
    }

    private void ResetWheelStyle_Click(object sender, RoutedEventArgs e)
    {
        _settings.ThemeMode = AppThemeMode.System;
        _settings.WheelThemeMode = AppThemeMode.System;
        _settings.WheelStyle = WheelVisualStyle.MinimalOpen;
        _settings.WheelAccentColorHex = "#2574F5";
        _settings.RingScale = 1.05;
        _settings.ShowCenterReadout = true;
        _settings.ReducedMotion = false;
        _settings.Save();
        RefreshAllUi();
        SettingsChanged?.Invoke();
    }

    private void HighlightActiveWheelStyleCard()
    {
        if (BtnStyleMinimal is null) return;
        var normStyle = AppSettings.NormalizeWheelStyle(_settings.WheelStyle);
        var activeBorder = (Brush)Resources["AccentBrush"];
        var activeBg = (Brush)Resources["AccentSoftBrush"];
        var idleBorder = (Brush)Resources["BorderSubtle"];
        var idleBg = (Brush)Resources["BgInput"];

        (Button Btn, WheelVisualStyle Style)[] map =
        [
            (BtnStyleMinimal, WheelVisualStyle.MinimalOpen),
            (BtnStyleSoftPills, WheelVisualStyle.SoftPills),
            (BtnStyleSegmented, WheelVisualStyle.SegmentedArc),
            (BtnStyleOrbit, WheelVisualStyle.OrbitNodes),
            (BtnStylePrecision, WheelVisualStyle.PrecisionDials),
            (BtnStyleIcon, WheelVisualStyle.IconSignature)
        ];

        foreach (var (btn, style) in map)
        {
            bool active = normStyle == style;
            btn.BorderBrush = active ? activeBorder : idleBorder;
            btn.Background = active ? activeBg : idleBg;
        }

        string styleName = normStyle switch
        {
            WheelVisualStyle.MinimalOpen => "Minimal Open",
            WheelVisualStyle.SoftPills => "Soft Pills",
            WheelVisualStyle.SegmentedArc => "Segmented Arc",
            WheelVisualStyle.OrbitNodes => "Orbit Nodes",
            WheelVisualStyle.PrecisionDials => "Precision Dials",
            _ => "Icon Signature"
        };
        string themeLabel = _settings.WheelThemeMode switch
        {
            AppThemeMode.System => _settings.IsEffectiveWheelLightTheme() ? "System (Light)" : "System (Dark)",
            AppThemeMode.Light => "Light",
            _ => "Dark"
        };
        LblActiveStyleSummary.Text = $"{styleName}  •  {themeLabel}  •  {_settings.RingScale:0.00}x";
    }

    private void RenderStyleStudioPreview()
    {
        if (StylePreviewCanvas is null) return;
        var pal = _settings.ResolveWheelPalette();
        StylePreviewBackdrop.Background = new SolidColorBrush(pal.IsLight ? Color.FromRgb(233, 239, 248) : Color.FromRgb(12, 17, 26));
        RenderWheelMiniature(StylePreviewCanvas, selectedIndex: 0, onSliceClick: null, previewScaleFactor: 1.0);
    }

    private void RenderEditorPreview()
    {
        if (EditorPreviewCanvas is null) return;
        var pal = _settings.ResolveWheelPalette();
        if (EditorPreviewBackdrop is not null)
            EditorPreviewBackdrop.Background = new SolidColorBrush(pal.IsLight ? Color.FromRgb(233, 239, 248) : Color.FromRgb(12, 17, 26));
        int sel = MainSlicesList is not null ? MainSlicesList.SelectedIndex : 0;
        RenderWheelMiniature(EditorPreviewCanvas, selectedIndex: sel, onSliceClick: idx => MainSlicesList!.SelectedIndex = idx, previewScaleFactor: 0.78);
    }

    private void RenderWheelMiniature(Canvas canvas, int selectedIndex, Action<int>? onSliceClick, double previewScaleFactor)
    {
        canvas.Children.Clear();
        double cx = canvas.Width / 2.0;
        double cy = canvas.Height / 2.0;
        double r = 95.0 * previewScaleFactor;
        double tileSz = 35.0 * previewScaleFactor;
        double segInnerR = r - 22.0 * previewScaleFactor;
        double segOuterR = r + 25.0 * previewScaleFactor;

        var normStyle = AppSettings.NormalizeWheelStyle(_settings.WheelStyle);
        var pal = _settings.ResolveWheelPalette();
        var baseCol = ActionRingWindow.ParseHex(pal.BaseHex, Color.FromRgb(19, 25, 36));
        var surfCol = ActionRingWindow.ParseHex(pal.SurfaceHex, Color.FromRgb(28, 36, 52));
        var altCol = ActionRingWindow.ParseHex(pal.AltSegmentHex, surfCol);
        var borderCol = ActionRingWindow.ParseHex(pal.BorderHex, Color.FromRgb(82, 101, 130));
        var segCol = ActionRingWindow.ParseHex(pal.SegmentAccentHex, Color.FromRgb(203, 213, 225));
        var actCol = ActionRingWindow.ParseHex(pal.ActiveHighlightHex, Color.FromRgb(37, 116, 245));
        var actTxtCol = ActionRingWindow.ParseHex(pal.ActiveTextHex, Colors.White);
        var txtCol = ActionRingWindow.ParseHex(pal.TextPrimaryHex, Colors.White);

        // Style-specific backdrop
        if (normStyle == WheelVisualStyle.IconSignature)
        {
            var housing = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(cx, cy), segOuterR + 4.5 * previewScaleFactor, segOuterR + 4.5 * previewScaleFactor),
                new EllipseGeometry(new Point(cx, cy), segInnerR - 3 * previewScaleFactor, segInnerR - 3 * previewScaleFactor));
            canvas.Children.Add(new Path
            {
                Data = housing,
                Fill = new SolidColorBrush(baseCol),
                Stroke = new SolidColorBrush(Color.FromArgb(145, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.2
            });
        }
        else if (normStyle == WheelVisualStyle.OrbitNodes)
        {
            var track = new Ellipse
            {
                Width = r * 2.0, Height = r * 2.0,
                Stroke = new SolidColorBrush(Color.FromArgb(140, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.3
            };
            Canvas.SetLeft(track, cx - r);
            Canvas.SetTop(track, cy - r);
            canvas.Children.Add(track);
        }
        else if (normStyle == WheelVisualStyle.SoftPills)
        {
            var band = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(cx, cy), r + 11 * previewScaleFactor, r + 11 * previewScaleFactor),
                new EllipseGeometry(new Point(cx, cy), r - 11 * previewScaleFactor, r - 11 * previewScaleFactor));
            canvas.Children.Add(new Path { Data = band, Fill = new SolidColorBrush(Color.FromArgb(100, baseCol.R, baseCol.G, baseCol.B)) });
        }

        int count = Math.Max(1, _workingLayout.Count);
        double sliceDeg = 360.0 / count;
        double gapDeg = normStyle == WheelVisualStyle.SegmentedArc ? 4.0 : 2.8;

        for (int i = 0; i < _workingLayout.Count; i++)
        {
            var item = _workingLayout[i];
            var pt = RingGeometry.GetMainSlotCenter(cx, cy, i, count, r);
            bool sel = i == selectedIndex; // Strict single-item highlight in preview too!
            bool isAlt = pal.AlternatingIconSegments && (i % 2 == 1);
            var nodeSurf = isAlt ? altCol : surfCol;
            bool isGemini = string.Equals(item.IconKey, "gemini", StringComparison.OrdinalIgnoreCase);

            var iconColor = sel ? actTxtCol : (isGemini ? actCol : txtCol);
            var icon = new Path
            {
                Data = Geometry.Parse(item.ResolveIconPath()),
                Stroke = new SolidColorBrush(iconColor),
                Fill = isGemini ? new SolidColorBrush(iconColor) : Brushes.Transparent,
                StrokeThickness = isGemini ? 0.9 : 1.75,
                Width = 15 * previewScaleFactor,
                Height = 15 * previewScaleFactor,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            int cap = i;
            if (normStyle is WheelVisualStyle.SegmentedArc or WheelVisualStyle.IconSignature)
            {
                double midDeg = -90.0 + i * sliceDeg;
                double sDeg = midDeg - (sliceDeg - gapDeg) * 0.5;
                double eDeg = midDeg + (sliceDeg - gapDeg) * 0.5;

                var wedge = new Path
                {
                    Data = ActionRingWindow.CreateAnnularArcGeometry(cx, cy, segInnerR, segOuterR, sDeg, eDeg),
                    Fill = new SolidColorBrush(sel ? actCol : nodeSurf),
                    Stroke = new SolidColorBrush(sel ? actCol : Color.FromArgb(145, borderCol.R, borderCol.G, borderCol.B)),
                    StrokeThickness = sel ? 1.8 : 1.0,
                    Cursor = onSliceClick is not null ? Cursors.Hand : Cursors.Arrow,
                    ToolTip = item.Label
                };
                if (onSliceClick is not null) wedge.MouseLeftButtonDown += (_, _) => onSliceClick(cap);
                canvas.Children.Add(wedge);

                var tickColor = sel ? actTxtCol : (isAlt ? Color.FromArgb(225, actCol.R, actCol.G, actCol.B) : Color.FromArgb(165, segCol.R, segCol.G, segCol.B));
                canvas.Children.Add(new Path
                {
                    Data = ActionRingWindow.CreateAnnularArcGeometry(cx, cy, segOuterR - 3.6 * previewScaleFactor, segOuterR, sDeg + 0.5, eDeg - 0.5),
                    Fill = new SolidColorBrush(tickColor),
                    IsHitTestVisible = false
                });

                var holder = new Border { Width = 26 * previewScaleFactor, Height = 26 * previewScaleFactor, Child = icon, IsHitTestVisible = false };
                Canvas.SetLeft(holder, pt.X - holder.Width / 2.0);
                Canvas.SetTop(holder, pt.Y - holder.Height / 2.0);
                canvas.Children.Add(holder);
            }
            else if (normStyle == WheelVisualStyle.PrecisionDials)
            {
                var oct = new Path
                {
                    Data = ActionRingWindow.CreateOctagonGeometry(tileSz / 2.0, tileSz / 2.0, tileSz * 0.52),
                    Fill = new SolidColorBrush(sel ? actCol : nodeSurf),
                    Stroke = new SolidColorBrush(sel ? actCol : Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                    StrokeThickness = sel ? 1.8 : 1.2
                };
                var g = new Grid { Width = tileSz, Height = tileSz, Cursor = onSliceClick is not null ? Cursors.Hand : Cursors.Arrow, ToolTip = item.Label };
                g.Children.Add(oct);
                g.Children.Add(icon);
                if (onSliceClick is not null) g.MouseLeftButtonDown += (_, _) => onSliceClick(cap);
                Canvas.SetLeft(g, pt.X - tileSz / 2.0);
                Canvas.SetTop(g, pt.Y - tileSz / 2.0);
                canvas.Children.Add(g);
            }
            else
            {
                double cornerR = normStyle == WheelVisualStyle.SoftPills ? 10.5 * previewScaleFactor : tileSz * 0.5;
                var tile = new Border
                {
                    Width = tileSz,
                    Height = tileSz,
                    CornerRadius = new CornerRadius(cornerR),
                    Background = new SolidColorBrush(sel ? actCol : nodeSurf),
                    BorderBrush = new SolidColorBrush(sel ? actCol : Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                    BorderThickness = new Thickness(sel ? 2.0 : 1.2),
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
        double hubD = (_settings.ShowCenterReadout ? 66.0 : 38.0) * previewScaleFactor;
        UIElement hubChild;
        if (_settings.ShowCenterReadout && selectedIndex >= 0 && selectedIndex < _workingLayout.Count)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new Border
            {
                Width = 18 * previewScaleFactor, Height = 2.5,
                CornerRadius = new CornerRadius(1.2),
                Background = new SolidColorBrush(actCol),
                Margin = new Thickness(0, 0, 0, 3)
            });
            sp.Children.Add(new TextBlock
            {
                Text = _workingLayout[selectedIndex].Label,
                Foreground = new SolidColorBrush(txtCol),
                FontSize = Math.Max(9.0, 10.2 * previewScaleFactor),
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
                Width = 12 * previewScaleFactor, Height = 12 * previewScaleFactor,
                Stretch = Stretch.Uniform
            };
        }

        if (normStyle == WheelVisualStyle.PrecisionDials)
        {
            var g = new Grid { Width = hubD, Height = hubD };
            g.Children.Add(new Path
            {
                Data = ActionRingWindow.CreateOctagonGeometry(hubD / 2.0, hubD / 2.0, hubD * 0.5),
                Fill = new SolidColorBrush(baseCol),
                Stroke = new SolidColorBrush(Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.4
            });
            g.Children.Add(hubChild);
            Canvas.SetLeft(g, cx - hubD / 2.0);
            Canvas.SetTop(g, cy - hubD / 2.0);
            canvas.Children.Add(g);
        }
        else
        {
            var hub = new Border
            {
                Width = hubD, Height = hubD,
                CornerRadius = new CornerRadius(normStyle == WheelVisualStyle.SoftPills ? 16 * previewScaleFactor : hubD / 2.0),
                Background = new SolidColorBrush(baseCol),
                BorderBrush = new SolidColorBrush(Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                BorderThickness = new Thickness(1.4),
                Child = hubChild
            };
            Canvas.SetLeft(hub, cx - hubD / 2.0);
            Canvas.SetTop(hub, cy - hubD / 2.0);
            canvas.Children.Add(hub);
        }
    }

    // =========================================================================
    // Stylus Trigger, Pen Lock & Live Tester (Page 1)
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
        var activeBorder = (Brush)Resources["AccentBrush"];
        var activeBg = (Brush)Resources["AccentSoftBrush"];
        var idleBorder = (Brush)Resources["BorderSubtle"];
        var idleBg = (Brush)Resources["BgInput"];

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
            btn.BorderBrush = active ? activeBorder : idleBorder;
            btn.Background = active ? activeBg : idleBg;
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
            AppendTesterLog("[TEST MODE ON] Wheel triggers paused while inspecting HID & PT_PEN events.");
        }
    }

    private void AutoDetectFirstButton_Click(object sender, RoutedEventArgs e)
    {
        if (_autoDetectingFirstButton)
        {
            StopLiveTesterCapture();
            TxtAutoDetectHint.Text = "Auto-detect cancelled.";
            return;
        }

        _autoDetectingFirstButton = true;
        _inputHook.LiveTesterCaptureActive = true;
        UpdateLiveCaptureButtons();
        TxtAutoDetectHint.Text = "Listening... Hover your stylus and press any side or top button once.";
        AppendTesterLog("[AUTO-DETECT] Waiting for stylus button press...");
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
        TxtAutoDetectHint.Text = "Reset to Front Side Button (0x44).";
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
        BtnAutoDetectFirst.Content = _autoDetectingFirstButton ? "Listening... (Cancel)" : "Auto-Detect Pen Button";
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
                : "None (out of range)";
            string posText = snap.HasScreenPosition ? $"  •  ({snap.ScreenX}, {snap.ScreenY})" : "";
            LblLiveHidUsages.Text = $"HID Pen: {usagesText}{posText}";

            bool matchesTrigger = _inputHook.TriggerEngine.EvaluateTargetButtonDown(in snap);
            LblTriggerMatchStatus.Text = matchesTrigger ? "Match: ACTIVE" : "Match: Idle";
            LblTriggerMatchStatus.Foreground = matchesTrigger ? (Brush)Resources["AccentBrush"] : (Brush)Resources["TextMuted"];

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
                    TxtAutoDetectHint.Text = $"Bound trigger button to {name}.";
                    UpdateLiveCaptureButtons();
                    RefreshOverviewStatus();
                    AppendTesterLog($"[AUTO-DETECTED] Bound → {_settings.TriggerButton} ({name})");
                }
            }

            int mask = (snap.InRange ? 1 : 0) | (snap.TipDown ? 2 : 0) | (snap.Barrel1Down ? 4 : 0)
                     | (snap.Barrel2Down ? 8 : 0) | (snap.EraserDown ? 16 : 0) | (snap.InvertDown ? 32 : 0);
            if (mask != _lastLoggedHidMask)
            {
                _lastLoggedHidMask = mask;
                AppendTesterLog($"[HID Pen] {usagesText}{(matchesTrigger ? "  ★ MATCH" : "")}");
            }
        });
    }

    private void SetHidPill(Border border, TextBlock label, bool active, bool warn)
    {
        if (active)
        {
            border.Background = warn ? new SolidColorBrush(Color.FromArgb(55, 245, 158, 11)) : (Brush)Resources["AccentSoftBrush"];
            border.BorderBrush = warn ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : (Brush)Resources["AccentBrush"];
            label.Foreground = warn ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : (Brush)Resources["TextPrimary"];
        }
        else
        {
            border.Background = (Brush)Resources["BgInput"];
            border.BorderBrush = (Brush)Resources["BorderSubtle"];
            label.Foreground = (Brush)Resources["TextMuted"];
        }
    }

    private void AppendTesterLog(string line)
    {
        LstTesterLog.Items.Insert(0, $"{DateTime.Now:HH:mm:ss.fff}  {line}");
        while (LstTesterLog.Items.Count > 60)
            LstTesterLog.Items.RemoveAt(LstTesterLog.Items.Count - 1);
    }

    // =========================================================================
    // Visual Ring & Nested Sub-Menu Editor (Page 2)
    // =========================================================================
    private void InitializeEditorDropdowns()
    {
        var actionKindItems = new (RingActionKind Kind, string Label)[]
        {
            (RingActionKind.XournalCommand, "Xournal++ Action"),
            (RingActionKind.GeminiHomeworkHelper, "Smart Gemini AI Homework Helper"),
            (RingActionKind.OpenUrlOrApp, "Open URL / App"),
            (RingActionKind.CustomShortcut, "Custom Keyboard Shortcut"),
            (RingActionKind.ToggleScrollZoomLock, "Toggle Pen Lock"),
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
                string subTag = item.SubItems.Count > 0 ? $"  ({item.SubItems.Count})" : "";
                string stayTag = item.DirectAction.KeepWheelOpen ? "  ↻" : "";
                MainSlicesList.Items.Add($"{i + 1}. {item.Label}{subTag}{stayTag}");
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
            ChkMainKeepOpen.IsChecked = item.DirectAction.KeepWheelOpen;
            TxtMainShortcut.Text = item.DirectAction.Shortcut;
            TxtMainUrlOrApp.Text = item.DirectAction.UrlOrApp;
            TxtMainWindowMatch.Text = item.DirectAction.WindowMatch;

            ChkMainGeminiSaveFirst.IsChecked = item.DirectAction.SaveBeforeGemini;
            ChkMainGeminiAutoSend.IsChecked = item.DirectAction.GeminiAutoSend;
            TxtMainGeminiShortcut.Text = string.IsNullOrWhiteSpace(item.DirectAction.GeminiShortcut) ? "Alt+G" : item.DirectAction.GeminiShortcut;
            TxtMainGeminiPrompt.Text = string.IsNullOrWhiteSpace(item.DirectAction.GeminiPrompt) ? RingAction.DefaultGeminiHomeworkPrompt : item.DirectAction.GeminiPrompt;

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
            string nestedTag = s.HasNestedSubItems ? $" › ({s.SubItems.Count})" : "";
            string stayTag = s.Action.KeepWheelOpen ? " ↻" : "";
            SubItemsList.Items.Add($"{i + 1}. {s.Label}{nestedTag}{stayTag}");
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
            ChkSubKeepOpen.IsChecked = false;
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
            ChkSubKeepOpen.IsChecked = sub.Action.KeepWheelOpen;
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
        {
            var ns = parentSub.SubItems[i];
            string stayTag = ns.Action.KeepWheelOpen ? " ↻" : "";
            NestedSubItemsList.Items.Add($"{i + 1}. {ns.Label}{stayTag}");
        }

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
        ChkNestedSubKeepOpen.IsChecked = false;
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
            ChkNestedSubKeepOpen.IsChecked = nested.Action.KeepWheelOpen;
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
        m.DirectAction.KeepWheelOpen = ChkMainKeepOpen.IsChecked == true;
        m.DirectAction.Shortcut = TxtMainShortcut.Text.Trim();
        m.DirectAction.UrlOrApp = TxtMainUrlOrApp.Text.Trim();
        m.DirectAction.WindowMatch = TxtMainWindowMatch.Text.Trim();
        m.DirectAction.SaveBeforeGemini = ChkMainGeminiSaveFirst.IsChecked == true;
        m.DirectAction.GeminiAutoSend = ChkMainGeminiAutoSend.IsChecked == true;
        m.DirectAction.GeminiShortcut = string.IsNullOrWhiteSpace(TxtMainGeminiShortcut.Text) ? "Alt+G" : TxtMainGeminiShortcut.Text.Trim();
        m.DirectAction.GeminiPrompt = string.IsNullOrWhiteSpace(TxtMainGeminiPrompt.Text) ? RingAction.DefaultGeminiHomeworkPrompt : TxtMainGeminiPrompt.Text.Trim();

        if (CmbMainIcon.SelectedItem is ComboBoxItem ic && ic.Tag is string key)
            m.IconKey = key;

        int idx = MainSlicesList.SelectedIndex;
        _suppressUiEvents = true;
        string subTag = m.SubItems.Count > 0 ? $"  ({m.SubItems.Count})" : "";
        string stayTag = m.DirectAction.KeepWheelOpen ? "  ↻" : "";
        MainSlicesList.Items[idx] = $"{idx + 1}. {m.Label}{subTag}{stayTag}";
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
            SelectedMain.DirectAction.KeepWheelOpen = preset.DefaultKeepOpen;
            _suppressUiEvents = true;
            ChkMainKeepOpen.IsChecked = preset.DefaultKeepOpen;
            _suppressUiEvents = false;
        }
    }

    private void SubField_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || SelectedSub is null) return;
        var s = SelectedSub;
        s.Label = string.IsNullOrWhiteSpace(TxtSubLabel.Text) ? "Sub Action" : TxtSubLabel.Text.Trim();
        s.Action.KeepWheelOpen = ChkSubKeepOpen.IsChecked == true;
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
        string nestedTag = s.HasNestedSubItems ? $" › ({s.SubItems.Count})" : "";
        string stayTag = s.Action.KeepWheelOpen ? " ↻" : "";
        SubItemsList.Items[idx] = $"{idx + 1}. {s.Label}{nestedTag}{stayTag}";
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
            SelectedSub.Action.KeepWheelOpen = preset.DefaultKeepOpen;
            _suppressUiEvents = true;
            ChkSubKeepOpen.IsChecked = preset.DefaultKeepOpen;
            _suppressUiEvents = false;
        }
    }

    private void NestedSubField_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || SelectedNestedSub is null) return;
        var ns = SelectedNestedSub;
        ns.Label = string.IsNullOrWhiteSpace(TxtNestedSubLabel.Text) ? "Nested Action" : TxtNestedSubLabel.Text.Trim();
        ns.Action.KeepWheelOpen = ChkNestedSubKeepOpen.IsChecked == true;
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
        string stayTag = ns.Action.KeepWheelOpen ? " ↻" : "";
        NestedSubItemsList.Items[idx] = $"{idx + 1}. {ns.Label}{stayTag}";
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
            SelectedNestedSub.Action.KeepWheelOpen = preset.DefaultKeepOpen;
            _suppressUiEvents = true;
            ChkNestedSubKeepOpen.IsChecked = preset.DefaultKeepOpen;
            _suppressUiEvents = false;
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
        PanelMainGeminiHelper.Visibility = kind == RingActionKind.GeminiHomeworkHelper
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
            AccentHex = _settings.WheelAccentColorHex,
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
            AccentHex = _settings.WheelAccentColorHex,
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
    }

    private void MoveSubDown_Click(object sender, RoutedEventArgs e)
    {
        var main = SelectedMain;
        int i = SubItemsList.SelectedIndex;
        if (main is null || i < 0 || i >= main.SubItems.Count - 1) return;
        (main.SubItems[i + 1], main.SubItems[i]) = (main.SubItems[i], main.SubItems[i + 1]);
        PopulateSubItemsList(i + 1);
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
            EditorStatusText.Text = "Maximum 10 nested sub-items recommended.";
            return;
        }
        parentSub.SubItems.Add(new RingSubItem
        {
            Id = "nsub_" + Guid.NewGuid().ToString("N")[..6],
            Label = "New Nested Item",
            IconKey = "bolt",
            AccentHex = _settings.WheelAccentColorHex,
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
        EditorStatusText.Foreground = (Brush)Resources["AccentBrush"];
        EditorStatusText.Text = $"Saved {saved.Count} segments cleanly — your stylus wheel is updated immediately.";
    }

    private void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(
            "Reset all segments and sub-menus back to the default TatchiPen Ringu v2.0 layout?",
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
        ClearShortcutCaptures();
        _capturingMainShortcut = true;
        BtnCaptureMainShortcut.Content = "Press keys...";
    }

    private void CaptureMainGeminiShortcut_Click(object sender, RoutedEventArgs e)
    {
        ClearShortcutCaptures();
        _capturingMainGeminiShortcut = true;
        BtnCaptureMainGeminiShortcut.Content = "Press...";
    }

    private void CaptureSubShortcut_Click(object sender, RoutedEventArgs e)
    {
        ClearShortcutCaptures();
        _capturingSubShortcut = true;
        BtnCaptureSubShortcut.Content = "Press...";
    }

    private void CaptureNestedSubShortcut_Click(object sender, RoutedEventArgs e)
    {
        ClearShortcutCaptures();
        _capturingNestedSubShortcut = true;
        BtnCaptureNestedSubShortcut.Content = "Press...";
    }

    private void ClearShortcutCaptures()
    {
        _capturingMainShortcut = false;
        _capturingMainGeminiShortcut = false;
        _capturingSubShortcut = false;
        _capturingNestedSubShortcut = false;
        if (BtnCaptureMainShortcut is not null) BtnCaptureMainShortcut.Content = "Record Keys";
        if (BtnCaptureMainGeminiShortcut is not null) BtnCaptureMainGeminiShortcut.Content = "Record";
        if (BtnCaptureSubShortcut is not null) BtnCaptureSubShortcut.Content = "Record";
        if (BtnCaptureNestedSubShortcut is not null) BtnCaptureNestedSubShortcut.Content = "Record";
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingMainShortcut && !_capturingMainGeminiShortcut && !_capturingSubShortcut && !_capturingNestedSubShortcut)
            return;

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

        if (_capturingMainShortcut) TxtMainShortcut.Text = chord;
        else if (_capturingMainGeminiShortcut) TxtMainGeminiShortcut.Text = chord;
        else if (_capturingSubShortcut) TxtSubShortcut.Text = chord;
        else if (_capturingNestedSubShortcut) TxtNestedSubShortcut.Text = chord;

        ClearShortcutCaptures();
    }

    private static string FormatKeyName(Key k)
    {
        string s = k.ToString();
        if (s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1])) return s[1].ToString();
        return s;
    }

    // =========================================================================
    // Essential Sliders, Checkboxes & Per-App Activation
    // =========================================================================
    private void SliderSetting_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || _settings is null || SldRingScale is null) return;
        _settings.RingScale = Math.Round(SldRingScale.Value, 2);
        LblRingScale.Text = $"{SldRingScale.Value:0.00}x";
        HighlightActiveWheelStyleCard();
        RenderStyleStudioPreview();
        _settings.Save();
        SettingsChanged?.Invoke();
    }

    private void SettingCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || _settings is null || ChkAutoCheckUpdates is null || ChkShowCenterReadout is null) return;
        _settings.ShowCenterReadout = ChkShowCenterReadout.IsChecked == true;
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
        }
    }

    private void GeminiAutoSaveFolder_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || TxtGeminiAutoSaveFolder is null) return;
        string raw = TxtGeminiAutoSaveFolder.Text.Trim();
        if (InputSanitizer.TryValidateAutoSaveFolder(raw, out var normalized, out _))
        {
            _settings.GeminiAutoSaveFolder = normalized;
            TxtGeminiAutoSaveFolder.Text = normalized;
            _settings.Save();
        }
        else
        {
            TxtGeminiAutoSaveFolder.Text = _settings.ResolveGeminiAutoSaveFolder();
        }
    }

    private void BrowseGeminiAutoSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose Gemini Silent Auto-Save Folder for Xournal++ Notes",
            InitialDirectory = GeminiHelperService.ResolveAndEnsureAutoSaveFolder(_settings.GeminiAutoSaveFolder)
        };
        if (dlg.ShowDialog(this) == true && InputSanitizer.TryValidateAutoSaveFolder(dlg.FolderName, out var normalized, out _))
        {
            _settings.GeminiAutoSaveFolder = normalized;
            TxtGeminiAutoSaveFolder.Text = normalized;
            _settings.Save();
        }
    }

    private void ResetGeminiAutoSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        _settings.GeminiAutoSaveFolder = "";
        _settings.Save();
        TxtGeminiAutoSaveFolder.Text = _settings.ResolveGeminiAutoSaveFolder();
    }

    private void RemoveAllowedApp_Click(object sender, RoutedEventArgs e)
    {
        if (LstAllowedApps.SelectedItem is not string name) return;
        _settings.AllowedProcessNames.RemoveAll(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        LstAllowedApps.ItemsSource = null;
        LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
    }

    // =========================================================================
    // Updates, Actions & Safe Links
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
