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
    private const string PaletteDragFormat = "TatchiPenRingu.PaletteAction";
    private const string SlotDragFormat = "TatchiPenRingu.RingSlot";

    private sealed record SlotDragPayload(int MainIdx, int SubIdx, int NestedIdx);

    private sealed record PaletteActionEntry(
        string Category,
        string Label,
        string IconKey,
        RingActionKind Kind,
        string Command = "",
        string Arg1 = "",
        string? SwatchHex = null,
        double SizeDot = 0,
        bool KeepOpen = false,
        string? ActiveMatchToggle = null,
        string? ActiveMatchLineStyle = null,
        string? ActiveMatchDrawingType = null);

    private readonly AppSettings _settings;
    private readonly InputHookService _inputHook;
    private readonly XournalBridgeService _bridge;
    private readonly ScrollZoomLockService _scrollLock;
    private readonly TouchKeyboardService _keyboard;
    private readonly AutoUpdateService _updater;

    private List<RingMainItem> _workingLayout;
    private HwndSource? _hwndSource;
    private IntPtr _hIconSmall;
    private IntPtr _hIconBig;
    private bool _suppressUiEvents = true;
    private bool _allowRealClose;
    private bool _capturingSelShortcut;
    private bool _capturingSelGeminiShortcut;
    private bool _autoDetectingFirstButton;
    private int _activePageIndex;
    private int _lastLoggedHidMask = -1;
    private uint _lastLoggedPenFlags = uint.MaxValue;
    private UpdateCheckResult? _latestUpdateCheck;
    private int _triggerCount;

    // Visual Ring Editor selection state (supports Main, Level-1 Sub, and Level-2 Nested directly inside the preview!)
    private int _selMainIndex;
    private int _selSubIndex = -1;
    private int _selNestedIndex = -1;
    private string _activePaletteCategory = "All";
    private Point _dragStartPoint;
    private PaletteActionEntry? _pendingDragEntry;
    private readonly List<PaletteActionEntry> _paletteCatalog;
    private List<Win32.RunningAppInfo> _runningAppsCache = [];

    public event Action? OpenDemoCanvasRequested;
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
        _paletteCatalog = BuildPaletteCatalog();

        InitializeComponent();
        WheelAccentColorPicker.ColorChanged += OnColorWheelChanged;
        WheelAccentColorPicker.ColorCommitted += OnColorWheelCommitted;

        VersionBadge.Text = $"v{AppPaths.CurrentVersion}";
        UpdateVersionLine.Text = $"Installed Version: v{AppPaths.CurrentVersion}  •  {AppPaths.CopyrightNotice}  •  {AppPaths.LicenseName}";

        InitializeEditorControls();
        RefreshRunningApps();
        ApplyThemeResources();
        RefreshAllUi();
        SelectEditorNode(0, -1, -1);
        SelectTab(0);
        _suppressUiEvents = false;

        PreviewKeyDown += OnWindowPreviewKeyDown;
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => UpdateResponsiveLayouts();
        Activated += (_, _) => SyncStartupCheckboxFromWindows();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) CancelAutoDetectBind();
        };

        _inputHook.LivePenSnapshotReceived += OnLiveHidPenSnapshot;
    }

    public void AllowClose() => _allowRealClose = true;

    private void RefreshDynamicBrandingIcon()
    {
        try
        {
            bool isLight = _settings.IsEffectiveAppLightTheme();
            var bmp = DynamicIconRenderer.RenderWpfBitmapSource(_settings.WheelAccentColorHex, isLight, 128);
            Icon = bmp;
            HeaderAppIcon.Source = bmp;

            // Also update native Win32 WM_SETICON (ICON_SMALL + ICON_BIG) so the Windows 11 Taskbar & Alt+Tab icons
            // live-recolor immediately whenever the accent color or Light/Dark mode changes (with strict DestroyIcon cleanup)!
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                IntPtr newSmall = IntPtr.Zero;
                IntPtr newBig = IntPtr.Zero;
                try
                {
                    using (var bmpSm = DynamicIconRenderer.RenderGdiBitmap(_settings.WheelAccentColorHex, isLight, 32))
                        newSmall = bmpSm.GetHicon();
                    using (var bmpLg = DynamicIconRenderer.RenderGdiBitmap(_settings.WheelAccentColorHex, isLight, 128))
                        newBig = bmpLg.GetHicon();

                    Win32.SendMessage(hwnd, Win32.WM_SETICON, new IntPtr(Win32.ICON_SMALL), newSmall);
                    Win32.SendMessage(hwnd, Win32.WM_SETICON, new IntPtr(Win32.ICON_BIG), newBig);

                    if (_hIconSmall != IntPtr.Zero) Win32.DestroyIcon(_hIconSmall);
                    if (_hIconBig != IntPtr.Zero) Win32.DestroyIcon(_hIconBig);
                    _hIconSmall = newSmall;
                    _hIconBig = newBig;
                }
                catch
                {
                    if (newSmall != IntPtr.Zero && newSmall != _hIconSmall) Win32.DestroyIcon(newSmall);
                    if (newBig != IntPtr.Zero && newBig != _hIconBig) Win32.DestroyIcon(newBig);
                }
            }
        }
        catch { }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_hIconSmall != IntPtr.Zero) { Win32.DestroyIcon(_hIconSmall); _hIconSmall = IntPtr.Zero; }
        if (_hIconBig != IntPtr.Zero) { Win32.DestroyIcon(_hIconBig); _hIconBig = IntPtr.Zero; }
        base.OnClosed(e);
    }

    /// <summary>
    /// Live Light/Dark Mode + Accent Color Wheel + Concept B Dynamic Icon updater across the Studio UI.
    /// </summary>
    public void ApplyThemeResources()
    {
        bool light = _settings.IsEffectiveAppLightTheme();
        var accent = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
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

        RefreshDynamicBrandingIcon();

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
        SyncAccentSwatches(_settings.WheelAccentColorHex);
        BuildPaletteCategoryChips();
        RenderPaletteItems();
    }

    private void UpdateResponsiveLayouts()
    {
        double w = ActualWidth;
        if (w <= 0) return;

        // 1. Appearance Page: stack preview above controls when narrow (< 930px)
        bool stackAppearance = w < 930;
        if (AppearancePreviewCard is not null && AppearanceControlsStack is not null)
        {
            if (stackAppearance)
            {
                AppColLeft.Width = new GridLength(1, GridUnitType.Star);
                AppColGap.Width = new GridLength(0);
                AppColRight.Width = new GridLength(0);
                Grid.SetRow(AppearancePreviewCard, 0);
                Grid.SetColumn(AppearancePreviewCard, 0);
                Grid.SetRow(AppearanceControlsStack, 1);
                Grid.SetColumn(AppearanceControlsStack, 0);
                WheelStylesUniformGrid.Columns = w < 820 ? 1 : 2;
            }
            else
            {
                AppColLeft.Width = new GridLength(286);
                AppColGap.Width = new GridLength(14);
                AppColRight.Width = new GridLength(1, GridUnitType.Star);
                Grid.SetRow(AppearancePreviewCard, 0);
                Grid.SetColumn(AppearancePreviewCard, 0);
                Grid.SetRow(AppearanceControlsStack, 0);
                Grid.SetColumn(AppearanceControlsStack, 2);
                WheelStylesUniformGrid.Columns = 2;
            }
        }

        // 2. Stylus & Pen Lock Page: stack vertically when narrow (< 940px) so pills/log never squish!
        bool stackStylus = w < 940;
        if (StylusLeftStack is not null && StylusTesterCard is not null)
        {
            if (stackStylus)
            {
                StyColLeft.Width = new GridLength(1, GridUnitType.Star);
                StyColGap.Width = new GridLength(0);
                StyColRight.Width = new GridLength(0);
                Grid.SetRow(StylusLeftStack, 0);
                Grid.SetColumn(StylusLeftStack, 0);
                Grid.SetRow(StylusTesterCard, 1);
                Grid.SetColumn(StylusTesterCard, 0);
                StylusTesterCard.Margin = new Thickness(0, 14, 0, 0);
            }
            else
            {
                StyColLeft.Width = new GridLength(1.0, GridUnitType.Star);
                StyColGap.Width = new GridLength(14);
                StyColRight.Width = new GridLength(1.05, GridUnitType.Star);
                Grid.SetRow(StylusLeftStack, 0);
                Grid.SetColumn(StylusLeftStack, 0);
                Grid.SetRow(StylusTesterCard, 0);
                Grid.SetColumn(StylusTesterCard, 2);
                StylusTesterCard.Margin = new Thickness(0);
            }
        }

        // 3. Visual Ring Editor: stack Ring Preview cleanly on TOP and Palette + Properties BELOW when narrow (< 980px)!
        bool stackEditor = w < 980;
        if (EditorPreviewCard is not null && EditorRightStack is not null)
        {
            if (stackEditor)
            {
                EdColLeft.Width = new GridLength(1, GridUnitType.Star);
                EdColGap.Width = new GridLength(0);
                EdColRight.Width = new GridLength(0);
                Grid.SetRow(EditorPreviewCard, 0);
                Grid.SetColumn(EditorPreviewCard, 0);
                Grid.SetRow(EditorRightStack, 1);
                Grid.SetColumn(EditorRightStack, 0);
            }
            else
            {
                EdColLeft.Width = new GridLength(1.05, GridUnitType.Star);
                EdColGap.Width = new GridLength(14);
                EdColRight.Width = new GridLength(1.0, GridUnitType.Star);
                Grid.SetRow(EditorPreviewCard, 0);
                Grid.SetColumn(EditorPreviewCard, 0);
                Grid.SetRow(EditorRightStack, 0);
                Grid.SetColumn(EditorRightStack, 2);
            }
        }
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
        if (_activePageIndex != 1) CancelAutoDetectBind();

        PageAppearance.Visibility = _activePageIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageStylus.Visibility = _activePageIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageEditor.Visibility = _activePageIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = _activePageIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = _activePageIndex == 4 ? Visibility.Visible : Visibility.Collapsed;

        HighlightNavButtons();

        if (_activePageIndex == 0) RenderStyleStudioPreview();
        if (_activePageIndex == 2) RenderEditorPreview();
        if (_activePageIndex == 3)
        {
            SyncStartupCheckboxFromWindows();
            RefreshRunningApps();
        }
        UpdateResponsiveLayouts();
    }

    private void HighlightNavButtons()
    {
        if (NavAppearance is null) return;
        Button[] navBtns = [NavAppearance, NavStylus, NavEditor, NavSettings, NavAbout];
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

    private void OpenDemoCanvas_Click(object sender, RoutedEventArgs e)
        => OpenDemoCanvasRequested?.Invoke();

    public void RecordTrigger()
    {
        _triggerCount++;
        Dispatcher.BeginInvoke(RefreshOverviewStatus);
    }

    public void SetSetupSummary(XournalSetupResult result)
    {
        Dispatcher.BeginInvoke(() => BridgeStatusText.Text = result.Message);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
        ApplyThemeResources();
        UpdateResponsiveLayouts();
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
                InspectPenPointerMessage(msg, wParam);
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

    private void SyncStartupCheckboxFromWindows()
    {
        if (ChkStartWithWindows is null) return;
        bool winEnabled = StartupManager.IsEnabled();
        if (_settings.StartWithWindows != winEnabled)
        {
            _settings.StartWithWindows = winEnabled;
            _settings.Save();
        }

        _suppressUiEvents = true;
        ChkStartWithWindows.IsChecked = winEnabled;
        if (LblStartupSyncStatus is not null)
            LblStartupSyncStatus.Text = StartupManager.GetSyncStatusDescription();
        _suppressUiEvents = false;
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
            RefreshCustomSwatchesPanel();

            // Stylus & Touch Lock (Page 1)
            var activeGesture = _settings.TriggerGesture == StylusTriggerGesture.DoubleRightClick
                ? StylusTriggerGesture.HoverShortPress
                : _settings.TriggerGesture;
            SelectComboByTag(CmbTriggerGesture, activeGesture.ToString());
            UpdateMappedButtonBadge();

            // Settings (Page 3)
            bool startupEnabled = StartupManager.IsEnabled();
            _settings.StartWithWindows = startupEnabled;
            ChkStartWithWindows.IsChecked = startupEnabled;
            LblStartupSyncStatus.Text = StartupManager.GetSyncStatusDescription();
            ChkAutoKeyboardText.IsChecked = _settings.AutoOpenCompactKeyboardOnText;
            ChkAutoCheckUpdates.IsChecked = _settings.AutoCheckUpdatesOnStartup;
            ChkShowUpdatePopups.IsChecked = !_settings.SuppressUpdatePopups;
            BtnResetIgnoredUpdate.Visibility = !string.IsNullOrWhiteSpace(_settings.IgnoredUpdateVersion)
                ? Visibility.Visible : Visibility.Collapsed;

            TxtGeminiAutoSaveFolder.Text = _settings.ResolveGeminiAutoSaveFolder();
            TxtGeminiPdfExportFolder.Text = _settings.ResolveGeminiPdfExportFolder();
            ChkGeminiStartNewChatGlobal.IsChecked = _settings.GeminiStartNewChat;
            TxtGeminiNewChatGlobal.Text = string.IsNullOrWhiteSpace(_settings.GeminiNewChatShortcut) ? "Ctrl+Shift+O" : _settings.GeminiNewChatShortcut;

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
            ? $"Stylus Ready • Event-Driven HID • 0% Idle CPU ({_triggerCount} opens)"
            : "Stylus Standby • Waiting for HID Pen Digitizer";
        HookStatusText.Foreground = new SolidColorBrush(hidOk
            ? Color.FromRgb(16, 185, 129)
            : Color.FromRgb(245, 158, 11));

        var st = _bridge.LastState;
        BridgeStatusText.Text = st.BridgeResponded
            ? $"Xournal++ Bridge: Synced ({st.Tool})  •  Actions run: {_bridge.TotalActionsExecuted}"
            : "Xournal++ Bridge: Installed & Ready";

        string rulerNote = _scrollLock.IsRulerActive ? " • Ruler Touch Pass-Through Active" : "";
        ScrollLockStatusText.Text = _scrollLock.IsLocked
            ? $"Touch Lock: ON (Scrollbar + Canvas Shield{rulerNote})"
            : "Touch Lock: OFF";
        if (_scrollLock.IsLocked)
            ScrollLockStatusText.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        else
            ScrollLockStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

        BtnToggleScrollLock.Content = _scrollLock.IsLocked ? "Disable Touch Lock" : "Enable Touch Lock";
    }

    // =========================================================================
    // Page 0: Appearance, 6 Wheel Styles, Color Wheel & Custom Swatches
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
        ApplyUnifiedAccentColor(hex, syncWheelControl: false, autoSaveCustomSwatch: false);
    }

    private void OnColorWheelCommitted(Color color, string hex)
    {
        if (_suppressUiEvents) return;
        ApplyUnifiedAccentColor(hex, syncWheelControl: false, autoSaveCustomSwatch: true);
    }

    private void QuickAccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex) return;
        ApplyUnifiedAccentColor(hex, syncWheelControl: true, autoSaveCustomSwatch: false);
    }

    private void SaveCurrentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.RecordCustomColorSwatch(_settings.WheelAccentColorHex))
        {
            _settings.Save();
            RefreshCustomSwatchesPanel();
        }
    }

    private void ColorBrightness_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || WheelAccentColorPicker is null || LblColorBrightness is null) return;
        LblColorBrightness.Text = $"{(int)Math.Round(SldColorBrightness.Value * 100)}%";
        WheelAccentColorPicker.SetBrightness(SldColorBrightness.Value, raiseEvent: true);
    }

    private void ApplyUnifiedAccentColor(string hex, bool syncWheelControl, bool autoSaveCustomSwatch)
    {
        string cleanHex = InputSanitizer.SanitizeHexColor(hex, "#4C9AFF").ToUpperInvariant();
        _settings.WheelAccentColorHex = cleanHex;
        if (autoSaveCustomSwatch)
            _settings.RecordCustomColorSwatch(cleanHex);
        _settings.Save();

        if (syncWheelControl)
        {
            _suppressUiEvents = true;
            WheelAccentColorPicker.SetColorFromHex(cleanHex, raiseEvent: false);
            SldColorBrightness.Value = Math.Clamp(WheelAccentColorPicker.Brightness, 0.35, 1.0);
            LblColorBrightness.Text = $"{(int)Math.Round(SldColorBrightness.Value * 100)}%";
            _suppressUiEvents = false;
        }

        if (autoSaveCustomSwatch) RefreshCustomSwatchesPanel();
        ApplyThemeResources();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    private void RefreshCustomSwatchesPanel()
    {
        if (CustomSwatchesPanel is null || LblNoCustomSwatches is null) return;
        CustomSwatchesPanel.Children.Clear();

        var swatches = _settings.CustomColorSwatches ?? [];
        LblNoCustomSwatches.Visibility = swatches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (string hex in swatches)
        {
            string captured = hex;
            var col = ActionRingWindow.ParseHex(hex, Color.FromRgb(0x4C, 0x9A, 0xFF));
            bool isSelected = string.Equals(hex, _settings.WheelAccentColorHex, StringComparison.OrdinalIgnoreCase);

            var btn = new Button
            {
                Width = 30,
                Height = 30,
                MinHeight = 30,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 7, 6),
                Cursor = Cursors.Hand,
                ToolTip = $"{hex}  (Click to apply • Right-click to remove)",
                Background = new SolidColorBrush(col),
                BorderBrush = isSelected ? Brushes.White : (Brush)Resources["BorderStrong"],
                BorderThickness = new Thickness(isSelected ? 2.4 : 1.3),
                Style = (Style)Resources["SecondaryBtn"]
            };
            btn.Click += (_, _) => ApplyUnifiedAccentColor(captured, syncWheelControl: true, autoSaveCustomSwatch: false);
            btn.MouseRightButtonUp += (_, ev) =>
            {
                if (_settings.RemoveCustomColorSwatch(captured))
                {
                    _settings.Save();
                    RefreshCustomSwatchesPanel();
                }
                ev.Handled = true;
            };
            CustomSwatchesPanel.Children.Add(btn);
        }
    }

    private void SyncAccentSwatches(string hex)
    {
        var brush = new SolidColorBrush(ActionRingWindow.ParseHex(hex, Color.FromRgb(0x4C, 0x9A, 0xFF)));
        if (ActiveColorChip is not null) ActiveColorChip.Background = brush;
        if (LblSelectedColorHex is not null) LblSelectedColorHex.Text = $"{hex.ToUpperInvariant()}  •  All 6 styles + Live App Icon";
        if (DotStyleMinimal is not null) DotStyleMinimal.Background = brush;
        if (DotStyleFloating is not null) DotStyleFloating.Background = brush;
        if (DotStyleRealIcons is not null) DotStyleRealIcons.Background = brush;
        if (DotStyleSegmented is not null) DotStyleSegmented.Background = brush;
        if (DotStylePrecision is not null) DotStylePrecision.Background = brush;
        if (DotStyleIcon is not null) DotStyleIcon.Background = brush;
    }

    private void ResetWheelStyle_Click(object sender, RoutedEventArgs e)
    {
        _settings.WheelThemeMode = AppThemeMode.System;
        _settings.WheelStyle = WheelVisualStyle.MinimalOpen;
        _settings.WheelAccentColorHex = "#4C9AFF";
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
            (BtnStyleFloating, WheelVisualStyle.FloatingBubbles),
            (BtnStyleRealIcons, WheelVisualStyle.RealAppIcons),
            (BtnStyleSegmented, WheelVisualStyle.SegmentedArc),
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
            WheelVisualStyle.FloatingBubbles => "Floating Bubbles",
            WheelVisualStyle.RealAppIcons => "Real App Icons",
            WheelVisualStyle.SegmentedArc => "Segmented Arc",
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
        RenderStaticWheelPreview(StylePreviewCanvas, selectedIndex: 0);
    }

    private void RenderStaticWheelPreview(Canvas canvas, int selectedIndex)
    {
        canvas.Children.Clear();
        double cx = canvas.Width / 2.0;
        double cy = canvas.Height / 2.0;
        double r = 95.0;
        double tileSz = 36.0;
        double segInnerR = r - 22.0;
        double segOuterR = r + 25.0;

        var normStyle = AppSettings.NormalizeWheelStyle(_settings.WheelStyle);
        bool useReal = normStyle == WheelVisualStyle.RealAppIcons;
        var pal = _settings.ResolveWheelPalette();
        var baseCol = ActionRingWindow.ParseHex(pal.BaseHex, Color.FromRgb(19, 25, 36));
        var surfCol = ActionRingWindow.ParseHex(pal.SurfaceHex, Color.FromRgb(28, 36, 52));
        var altCol = ActionRingWindow.ParseHex(pal.AltSegmentHex, surfCol);
        var borderCol = ActionRingWindow.ParseHex(pal.BorderHex, Color.FromRgb(82, 101, 130));
        var segCol = ActionRingWindow.ParseHex(pal.SegmentAccentHex, Color.FromRgb(203, 213, 225));
        var actCol = ActionRingWindow.ParseHex(pal.ActiveHighlightHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
        var actTxtCol = ActionRingWindow.ParseHex(pal.ActiveTextHex, Colors.White);
        var txtCol = ActionRingWindow.ParseHex(pal.TextPrimaryHex, Colors.White);

        DrawPreviewBackdrop(canvas, cx, cy, r, segInnerR, segOuterR, 1.0, normStyle, pal, baseCol, borderCol, actCol);

        int count = Math.Max(1, _workingLayout.Count);
        double sliceDeg = 360.0 / count;
        double gapDeg = normStyle == WheelVisualStyle.SegmentedArc ? 4.0 : 2.8;

        for (int i = 0; i < _workingLayout.Count; i++)
        {
            var item = _workingLayout[i];
            var pt = RingGeometry.GetMainSlotCenter(cx, cy, i, count, r);
            bool sel = i == selectedIndex;
            bool isAlt = pal.AlternatingIconSegments && (i % 2 == 1);
            var nodeSurf = isAlt ? altCol : surfCol;
            var icon = BuildPreviewIcon(item.IconKey, item.ResolveIconPath(useReal), sel, actCol, actTxtCol, txtCol, 15.5);

            DrawPreviewMainNode(canvas, cx, cy, pt.X, pt.Y, i, count, segInnerR, segOuterR, tileSz, sliceDeg, gapDeg, 1.0,
                normStyle, pal, nodeSurf, borderCol, segCol, actCol, actTxtCol, sel, isAlt, item.SubItems.Count > 0, icon, item.Label, onClick: null);
        }

        DrawPreviewCenterHub(canvas, cx, cy, 1.0, normStyle, baseCol, borderCol, actCol, txtCol,
            selectedIndex >= 0 && selectedIndex < _workingLayout.Count ? _workingLayout[selectedIndex].Label : "Close");
    }

    private static void DrawPreviewBackdrop(
        Canvas canvas, double cx, double cy, double r, double segInnerR, double segOuterR, double s,
        WheelVisualStyle normStyle, WheelPalette pal, Color baseCol, Color borderCol, Color actCol)
    {
        if (normStyle == WheelVisualStyle.IconSignature)
        {
            var housing = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(cx, cy), segOuterR + 4.5 * s, segOuterR + 4.5 * s),
                new EllipseGeometry(new Point(cx, cy), segInnerR - 3 * s, segInnerR - 3 * s));
            canvas.Children.Add(new Path
            {
                Data = housing,
                Fill = new SolidColorBrush(baseCol),
                Stroke = new SolidColorBrush(Color.FromArgb(145, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = 1.2
            });
        }
        else if (normStyle == WheelVisualStyle.FloatingBubbles)
        {
            var halo = new Ellipse
            {
                Width = r * 2.0, Height = r * 2.0,
                Stroke = new SolidColorBrush(Color.FromArgb(85, actCol.R, actCol.G, actCol.B)),
                StrokeThickness = 1.2,
                StrokeDashArray = [3, 5]
            };
            Canvas.SetLeft(halo, cx - r);
            Canvas.SetTop(halo, cy - r);
            canvas.Children.Add(halo);
        }
        else if (normStyle == WheelVisualStyle.RealAppIcons)
        {
            var band = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(cx, cy), r + 11 * s, r + 11 * s),
                new EllipseGeometry(new Point(cx, cy), r - 11 * s, r - 11 * s));
            canvas.Children.Add(new Path { Data = band, Fill = new SolidColorBrush(Color.FromArgb(100, baseCol.R, baseCol.G, baseCol.B)) });
        }
    }

    private static Path BuildPreviewIcon(string? iconKey, string pathData, bool selected, Color actCol, Color actTxtCol, Color txtCol, double size)
    {
        bool isGemini = string.Equals(iconKey, "gemini", StringComparison.OrdinalIgnoreCase);
        var strokeCol = selected ? actTxtCol : (isGemini ? actCol : txtCol);
        return new Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = new SolidColorBrush(strokeCol),
            Fill = isGemini ? new SolidColorBrush(strokeCol) : Brushes.Transparent,
            StrokeThickness = isGemini ? 1.0 : 1.75,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static FrameworkElement DrawPreviewMainNode(
        Canvas canvas, double cx, double cy, double px, double py, int i, int count,
        double segInnerR, double segOuterR, double tileSz, double sliceDeg, double gapDeg, double s,
        WheelVisualStyle normStyle, WheelPalette pal, Color nodeSurf, Color borderCol, Color segCol,
        Color actCol, Color actTxtCol, bool sel, bool isAlt, bool hasSub, Path icon, string tooltip, Action? onClick)
    {
        var contrastDotBorder = pal.IsLight ? Color.FromRgb(15, 23, 42) : Colors.White;

        Grid WrapWithSubDot(UIElement inner)
        {
            var g = new Grid();
            if (normStyle == WheelVisualStyle.FloatingBubbles)
            {
                g.Children.Add(new Border
                {
                    Width = tileSz * 0.54,
                    Height = tileSz * 0.22,
                    CornerRadius = new CornerRadius(tileSz * 0.2),
                    Background = new SolidColorBrush(Color.FromArgb(pal.IsLight ? (byte)160 : (byte)52, 255, 255, 255)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2.5 * s, 0, 0),
                    IsHitTestVisible = false
                });
            }
            g.Children.Add(inner);
            if (hasSub)
            {
                g.Children.Add(new Ellipse
                {
                    Width = 5.8 * s,
                    Height = 5.8 * s,
                    Fill = new SolidColorBrush(sel ? actTxtCol : actCol),
                    Stroke = new SolidColorBrush(contrastDotBorder),
                    StrokeThickness = 1.0,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2.5 * s, 2.5 * s, 0),
                    IsHitTestVisible = false
                });
            }
            return g;
        }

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
                StrokeThickness = sel ? 1.9 : 1.0,
                Cursor = onClick is not null ? Cursors.Hand : Cursors.Arrow,
                ToolTip = tooltip,
                AllowDrop = onClick is not null
            };
            if (onClick is not null) wedge.MouseLeftButtonDown += (_, _) => onClick();
            canvas.Children.Add(wedge);

            var tickColor = sel ? actTxtCol : (isAlt ? Color.FromArgb(225, actCol.R, actCol.G, actCol.B) : Color.FromArgb(165, segCol.R, segCol.G, segCol.B));
            canvas.Children.Add(new Path
            {
                Data = ActionRingWindow.CreateAnnularArcGeometry(cx, cy, segOuterR - 3.6 * s, segOuterR, sDeg + 0.5, eDeg - 0.5),
                Fill = new SolidColorBrush(tickColor),
                IsHitTestVisible = false
            });

            var holder = new Border { Width = 28 * s, Height = 28 * s, Child = WrapWithSubDot(icon), IsHitTestVisible = false };
            Canvas.SetLeft(holder, px - holder.Width / 2.0);
            Canvas.SetTop(holder, py - holder.Height / 2.0);
            canvas.Children.Add(holder);
            return wedge;
        }
        else if (normStyle == WheelVisualStyle.PrecisionDials)
        {
            var oct = new Path
            {
                Data = ActionRingWindow.CreateOctagonGeometry(tileSz / 2.0, tileSz / 2.0, tileSz * 0.52),
                Fill = new SolidColorBrush(sel ? actCol : nodeSurf),
                Stroke = new SolidColorBrush(sel ? actCol : Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                StrokeThickness = sel ? 1.9 : 1.2
            };
            var g = new Grid { Width = tileSz, Height = tileSz, Cursor = onClick is not null ? Cursors.Hand : Cursors.Arrow, ToolTip = tooltip, AllowDrop = onClick is not null };
            g.Children.Add(oct);
            g.Children.Add(WrapWithSubDot(icon));
            if (onClick is not null) g.MouseLeftButtonDown += (_, _) => onClick();
            Canvas.SetLeft(g, px - tileSz / 2.0);
            Canvas.SetTop(g, py - tileSz / 2.0);
            canvas.Children.Add(g);
            return g;
        }
        else
        {
            double cornerR = normStyle == WheelVisualStyle.RealAppIcons ? 9.5 * s : tileSz * 0.5;
            var tile = new Border
            {
                Width = tileSz,
                Height = tileSz,
                CornerRadius = new CornerRadius(cornerR),
                Background = new SolidColorBrush(sel ? actCol : nodeSurf),
                BorderBrush = new SolidColorBrush(sel ? actCol : Color.FromArgb(165, borderCol.R, borderCol.G, borderCol.B)),
                BorderThickness = new Thickness(sel ? 2.1 : 1.25),
                Cursor = onClick is not null ? Cursors.Hand : Cursors.Arrow,
                ToolTip = tooltip,
                AllowDrop = onClick is not null,
                Child = WrapWithSubDot(icon)
            };
            if (onClick is not null) tile.MouseLeftButtonDown += (_, _) => onClick();
            Canvas.SetLeft(tile, px - tileSz / 2.0);
            Canvas.SetTop(tile, py - tileSz / 2.0);
            canvas.Children.Add(tile);
            return tile;
        }
    }

    private void DrawPreviewCenterHub(Canvas canvas, double cx, double cy, double s, WheelVisualStyle normStyle, Color baseCol, Color borderCol, Color actCol, Color txtCol, string label)
    {
        double hubD = (_settings.ShowCenterReadout ? 66.0 : 38.0) * s;
        UIElement hubChild;
        if (_settings.ShowCenterReadout && !string.IsNullOrWhiteSpace(label))
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new Border
            {
                Width = 18 * s, Height = 2.5, CornerRadius = new CornerRadius(1.2),
                Background = new SolidColorBrush(actCol), Margin = new Thickness(0, 0, 0, 3)
            });
            sp.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(txtCol),
                FontSize = Math.Max(8.8, 10.0 * s),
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
                StrokeThickness = 1.9,
                Width = 12 * s, Height = 12 * s, Stretch = Stretch.Uniform
            };
        }

        double hubCorner = normStyle == WheelVisualStyle.RealAppIcons ? 14 * s : hubD / 2.0;
        var hub = new Border
        {
            Width = hubD, Height = hubD, CornerRadius = new CornerRadius(hubCorner),
            Background = new SolidColorBrush(baseCol),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, borderCol.R, borderCol.G, borderCol.B)),
            BorderThickness = new Thickness(1.3),
            Child = hubChild
        };
        Canvas.SetLeft(hub, cx - hubD / 2.0);
        Canvas.SetTop(hub, cy - hubD / 2.0);
        canvas.Children.Add(hub);
    }

    // =========================================================================
    // Page 1: Smart HP MPP 2.0 Stylus Binding, Ruler-Safe Touch Lock & Live Telemetry
    // =========================================================================
    private void UpdateMappedButtonBadge()
    {
        if (LblMappedFirstUsage is null) return;
        ushort u = _settings.FirstButtonHidUsage == 0 ? Win32.HID_USAGE_BARREL_SWITCH : _settings.FirstButtonHidUsage;
        LblMappedFirstUsage.Text = Win32.FormatHidUsageName(u);

        var activeBorder = (Brush)Resources["AccentBrush"];
        var activeBg = (Brush)Resources["AccentSoftBrush"];
        var idleBorder = (Brush)Resources["BorderStrong"];
        var idleBg = (Brush)Resources["BgInput"];

        if (BtnQuickBarrel1 is not null)
        {
            bool match = u == Win32.HID_USAGE_BARREL_SWITCH;
            BtnQuickBarrel1.BorderBrush = match ? activeBorder : idleBorder;
            BtnQuickBarrel1.Background = match ? activeBg : idleBg;
        }
        if (BtnQuickInvert is not null)
        {
            bool match = u == Win32.HID_USAGE_INVERT;
            BtnQuickInvert.BorderBrush = match ? activeBorder : idleBorder;
            BtnQuickInvert.Background = match ? activeBg : idleBg;
        }
    }

    private void QuickBindUsage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex) return;
        string clean = hex.Replace("0x", "", StringComparison.OrdinalIgnoreCase);
        if (!ushort.TryParse(clean, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out ushort usage))
            return;

        CancelAutoDetectBind();
        _settings.TriggerButton = StylusTriggerButton.FirstBarrelButton;
        _settings.FirstButtonHidUsage = usage;
        _settings.Save();
        _inputHook.ApplySettings();
        UpdateMappedButtonBadge();
        TxtAutoDetectHint.Text = $"Bound trigger to {Win32.FormatHidUsageName(usage)} — hover your stylus and press it to open the wheel!";
    }

    private void TriggerConfig_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;

        var gestureTag = (CmbTriggerGesture.SelectedItem as ComboBoxItem)?.Tag as string;
        if (Enum.TryParse<StylusTriggerGesture>(gestureTag, out var gesture))
            _settings.TriggerGesture = gesture;

        _settings.Save();
        _inputHook.ApplySettings();
        SettingsChanged?.Invoke();
    }

    private void AutoDetectFirstButton_Click(object sender, RoutedEventArgs e)
    {
        if (_autoDetectingFirstButton)
        {
            CancelAutoDetectBind();
            return;
        }

        _autoDetectingFirstButton = true;
        _inputHook.LiveTesterCaptureActive = true;
        BtnAutoDetectFirst.Content = "Press Stylus Button Now... (Cancel)";
        TxtAutoDetectHint.Text = "Hover your stylus over the screen and press the barrel button you want to bind (Tip off screen)...";
        AppendTesterLog("[BIND] Waiting for any stylus button press while hovering...");
    }

    private void CancelAutoDetectBind()
    {
        if (!_autoDetectingFirstButton) return;
        _autoDetectingFirstButton = false;
        _inputHook.LiveTesterCaptureActive = false;
        if (BtnAutoDetectFirst is not null) BtnAutoDetectFirst.Content = "1-Tap Bind Pen Button";
    }

    private void ResetFirstUsage_Click(object sender, RoutedEventArgs e)
    {
        CancelAutoDetectBind();
        _settings.TriggerButton = StylusTriggerButton.FirstBarrelButton;
        _settings.FirstButtonHidUsage = Win32.HID_USAGE_BARREL_SWITCH;
        _settings.TriggerGesture = StylusTriggerGesture.HoverShortPress;
        _settings.Save();
        _inputHook.ApplySettings();
        RefreshAllUi();
        TxtAutoDetectHint.Text = "Reset trigger to default Barrel 1 (0x44) with Hover Short Press.";
    }

    private void ClearTesterLog_Click(object sender, RoutedEventArgs e) => LstTesterLog.Items.Clear();

    private void OnLiveHidPenSnapshot(HidPenSnapshot snap)
    {
        if (!IsVisible || _activePageIndex != 1) return;

        Dispatcher.BeginInvoke(() =>
        {
            SetPillState(PillInRange, TxtPillInRange, snap.InRange, "#10B981");
            SetPillState(PillTip, TxtPillTip, snap.TipDown, "#F59E0B");
            SetPillState(PillBarrel1, TxtPillBarrel1, snap.Barrel1Down, _settings.WheelAccentColorHex);
            SetPillState(PillInvert, TxtPillInvert, snap.InvertDown, "#A78BFA");
            SetPillState(PillEraser, TxtPillEraser, snap.EraserDown, "#F43F5E");

            if (snap.Barrel2Down && PillBarrel2.Visibility != Visibility.Visible)
                PillBarrel2.Visibility = Visibility.Visible;
            if (PillBarrel2.Visibility == Visibility.Visible)
                SetPillState(PillBarrel2, TxtPillBarrel2, snap.Barrel2Down, "#38BDF8");

            // 1-Tap Auto-Bind any real stylus button while hovering (fixes HP MPP 2.0 0x44 & 0x3C mapping!)
            if (_autoDetectingFirstButton && snap.InRange && !snap.TipDown)
            {
                ushort detected = 0;
                foreach (var u in snap.ActiveUsages)
                {
                    if (u is not Win32.HID_USAGE_IN_RANGE and not Win32.HID_USAGE_TIP_SWITCH)
                    {
                        detected = u;
                        break;
                    }
                }

                if (detected != 0)
                {
                    _autoDetectingFirstButton = false;
                    _inputHook.LiveTesterCaptureActive = false;
                    _settings.TriggerButton = StylusTriggerButton.FirstBarrelButton;
                    _settings.FirstButtonHidUsage = detected;
                    _settings.Save();
                    _inputHook.ApplySettings();

                    BtnAutoDetectFirst.Content = "1-Tap Bind Pen Button";
                    UpdateMappedButtonBadge();
                    TxtAutoDetectHint.Text = $"Bound! {Win32.FormatHidUsageName(detected)} is now your active radial wheel trigger.";
                    AppendTesterLog($"[BIND OK] Bound wheel trigger -> {Win32.FormatHidUsageName(detected)}");
                }
            }

            string usageList = snap.ActiveUsages.Length > 0
                ? string.Join(", ", snap.ActiveUsages.Select(Win32.FormatHidUsageName))
                : "None (Stylus out of range)";
            LblLiveHidUsages.Text = $"Live HID: {usageList}";

            bool matched = snap.InRange && _inputHook.TriggerEngine.EvaluateTargetButtonDown(in snap);
            LblTriggerMatchStatus.Text = matched ? "Trigger: MATCHED!" : (snap.InRange ? "Trigger: Hovering" : "Trigger: Idle");
            LblTriggerMatchStatus.Foreground = matched
                ? new SolidColorBrush(Color.FromRgb(16, 185, 129))
                : (Brush)Resources["TextMuted"];

            int mask = (snap.InRange ? 1 : 0) | (snap.TipDown ? 2 : 0) | (snap.Barrel1Down ? 4 : 0) |
                       (snap.Barrel2Down ? 8 : 0) | (snap.EraserDown ? 16 : 0) | (snap.InvertDown ? 32 : 0);
            if (mask != _lastLoggedHidMask)
            {
                _lastLoggedHidMask = mask;
                AppendTesterLog($"[HID] {usageList}  {(matched ? "<-- TRIGGER" : "")}");
            }
        });
    }

    private void SetPillState(Border pill, TextBlock label, bool active, string accentHex)
    {
        if (active)
        {
            var col = ActionRingWindow.ParseHex(accentHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
            pill.Background = new SolidColorBrush(ActionRingWindow.BlendColor(Color.FromRgb(16, 22, 34), col, _settings.IsEffectiveAppLightTheme() ? 0.20 : 0.35));
            pill.BorderBrush = new SolidColorBrush(col);
            label.Foreground = (Brush)Resources["TextPrimary"];
        }
        else
        {
            pill.Background = (Brush)Resources["BgInput"];
            pill.BorderBrush = (Brush)Resources["BorderSubtle"];
            label.Foreground = (Brush)Resources["TextMuted"];
        }
    }

    private void AppendTesterLog(string line)
    {
        var entry = $"{DateTime.Now:HH:mm:ss.fff}  {line}";
        LstTesterLog.Items.Insert(0, entry);
        while (LstTesterLog.Items.Count > 45)
            LstTesterLog.Items.RemoveAt(LstTesterLog.Items.Count - 1);
    }

    private async void ToggleScrollLock_Click(object sender, RoutedEventArgs e)
    {
        await _scrollLock.ToggleAsync();
        RefreshOverviewStatus();
        SettingsChanged?.Invoke();
    }

    private void RepairBridge_Click(object sender, RoutedEventArgs e)
    {
        var result = XournalConfigManager.EnsureBridgeInstalledAndEnabled();
        BridgeStatusText.Text = result.Message;
    }

    // =========================================================================
    // Page 2: Visual Click-and-Drag Ring & Sub-Menu Editor
    // =========================================================================
    private void InitializeEditorControls()
    {
        CmbSelActionKind.Items.Clear();
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Xournal++ Tool / Action", Tag = RingActionKind.XournalCommand });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Text Tool (+ Compact Keyboard)", Tag = RingActionKind.TextToolWithOptionalKeyboard });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Gemini AI Helper (Save + PDF + Drive + Alt+G)", Tag = RingActionKind.GeminiHomeworkHelper });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Open Web URL or Desktop App", Tag = RingActionKind.OpenUrlOrApp });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Custom Keyboard Shortcut", Tag = RingActionKind.CustomShortcut });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Toggle Touch & Scroll Lock", Tag = RingActionKind.ToggleScrollZoomLock });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Open Compact Floating Keyboard", Tag = RingActionKind.OpenCompactKeyboard });
        CmbSelActionKind.Items.Add(new ComboBoxItem { Content = "Windows Clipboard History (Win+V)", Tag = RingActionKind.OpenClipboardHistory });

        CmbSelIcon.Items.Clear();
        CmbSelIcon.Items.Add(new ComboBoxItem { Content = "(Swatch / Size / None)", Tag = "" });
        foreach (var icon in IconLibrary.All)
            CmbSelIcon.Items.Add(new ComboBoxItem { Content = icon.DisplayName, Tag = icon.Key });

        CmbSelXournalPreset.Items.Clear();
        foreach (var preset in XournalActionCatalog.All)
            CmbSelXournalPreset.Items.Add(new ComboBoxItem { Content = preset.DisplayName, Tag = preset });

        BuildPaletteCategoryChips();
        RenderPaletteItems();
    }

    private static List<PaletteActionEntry> BuildPaletteCatalog()
    {
        var list = new List<PaletteActionEntry>
        {
            // Pen & Colors
            new("Pen & Colors", "Pen (Freehand)", "pen", RingActionKind.XournalCommand, "pen"),
            new("Pen & Colors", "Black Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0x000000", "#14181F"),
            new("Pen & Colors", "Dark Blue Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0x002e99", "#002E99"),
            new("Pen & Colors", "Light Blue Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0x64baff", "#64BAFF"),
            new("Pen & Colors", "Red Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0xed5353", "#ED5353"),
            new("Pen & Colors", "Dark Green Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0x3a9104", "#3A9104"),
            new("Pen & Colors", "Orange Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0xffa154", "#FFA154"),
            new("Pen & Colors", "Purple Ink", "palette", RingActionKind.XournalCommand, "pen_color", "0xcd9ef7", "#CD9EF7"),
            new("Pen & Colors", "Pen Fine", "pen_size", RingActionKind.XournalCommand, "pen_size", "fine", SizeDot: 7, KeepOpen: true),
            new("Pen & Colors", "Pen Medium", "pen_size", RingActionKind.XournalCommand, "pen_size", "medium", SizeDot: 11, KeepOpen: true),
            new("Pen & Colors", "Pen Thick", "pen_size", RingActionKind.XournalCommand, "pen_size", "thick", SizeDot: 15, KeepOpen: true),
            new("Pen & Colors", "Solid Line", "line_solid", RingActionKind.XournalCommand, "pen_line_style", "plain", KeepOpen: true, ActiveMatchLineStyle: "plain"),
            new("Pen & Colors", "Dashed Line", "line_dashed", RingActionKind.XournalCommand, "pen_line_style", "dash", KeepOpen: true, ActiveMatchLineStyle: "dash"),
            new("Pen & Colors", "Dash-Dot Line", "line_dashdot", RingActionKind.XournalCommand, "pen_line_style", "dashdot", KeepOpen: true, ActiveMatchLineStyle: "dashdot"),
            new("Pen & Colors", "Dotted Line", "line_dotted", RingActionKind.XournalCommand, "pen_line_style", "dot", KeepOpen: true, ActiveMatchLineStyle: "dot"),
            new("Pen & Colors", "Fill / Bucket", "fill_bucket", RingActionKind.XournalCommand, "toggle_pen_fill", "", KeepOpen: true, ActiveMatchToggle: "pen_fill"),
            new("Pen & Colors", "Highlighter Yellow", "highlighter", RingActionKind.XournalCommand, "highlighter", "0xffff00", "#FFF133"),
            new("Pen & Colors", "Highlighter Fill", "hl_fill", RingActionKind.XournalCommand, "toggle_highlighter_fill", "", KeepOpen: true, ActiveMatchToggle: "highlighter_fill"),
            new("Pen & Colors", "Laser Pointer", "laser", RingActionKind.XournalCommand, "laser_pen"),

            // Eraser
            new("Eraser", "Eraser", "eraser", RingActionKind.XournalCommand, "eraser"),
            new("Eraser", "Delete Stroke", "eraser_stroke", RingActionKind.XournalCommand, "eraser_mode", "delete_stroke"),
            new("Eraser", "Standard Eraser", "eraser_standard", RingActionKind.XournalCommand, "eraser_mode", "standard"),
            new("Eraser", "Whiteout Cover", "eraser_whiteout", RingActionKind.XournalCommand, "eraser_mode", "whiteout"),
            new("Eraser", "Eraser Fine", "size_ring", RingActionKind.XournalCommand, "eraser_size", "fine", SizeDot: 7, KeepOpen: true),
            new("Eraser", "Eraser Medium", "size_ring", RingActionKind.XournalCommand, "eraser_size", "medium", SizeDot: 12, KeepOpen: true),
            new("Eraser", "Eraser Thick", "size_ring", RingActionKind.XournalCommand, "eraser_size", "thick", SizeDot: 17, KeepOpen: true),

            // Rulers & Shapes
            new("Rulers & Shapes", "Straight Line", "ruler", RingActionKind.XournalCommand, "draw_line", ActiveMatchDrawingType: "line"),
            new("Rulers & Shapes", "Set-Square", "setsquare", RingActionKind.XournalCommand, "setsquare", ActiveMatchToggle: "setsquare"),
            new("Rulers & Shapes", "Compass", "compass", RingActionKind.XournalCommand, "compass", ActiveMatchToggle: "compass"),
            new("Rulers & Shapes", "Rectangle", "rect", RingActionKind.XournalCommand, "draw_rect", ActiveMatchDrawingType: "rectangle"),
            new("Rulers & Shapes", "Ellipse / Circle", "ellipse", RingActionKind.XournalCommand, "draw_ellipse", ActiveMatchDrawingType: "ellipse"),
            new("Rulers & Shapes", "Arrow", "arrow", RingActionKind.XournalCommand, "draw_arrow", ActiveMatchDrawingType: "arrow"),
            new("Rulers & Shapes", "Double Arrow", "double_arrow", RingActionKind.XournalCommand, "draw_double_arrow", ActiveMatchDrawingType: "doubleArrow"),
            new("Rulers & Shapes", "Spline Curve", "spline", RingActionKind.XournalCommand, "draw_spline", ActiveMatchDrawingType: "spline"),
            new("Rulers & Shapes", "Coordinate Axes", "coords", RingActionKind.XournalCommand, "draw_coords", ActiveMatchDrawingType: "drawCoordinateSystem"),
            new("Rulers & Shapes", "Auto Shape Rec", "shape_rec", RingActionKind.XournalCommand, "draw_shape_rec", ActiveMatchDrawingType: "strokeRecognizer"),
            new("Rulers & Shapes", "Grid Snap", "grid_snap", RingActionKind.XournalCommand, "toggle_grid_snap", KeepOpen: true, ActiveMatchToggle: "grid_snap"),
            new("Rulers & Shapes", "Rotation Snap", "rot_snap", RingActionKind.XournalCommand, "toggle_rot_snap", KeepOpen: true, ActiveMatchToggle: "rot_snap"),

            // Select & Tools
            new("Select & Tools", "Box Select", "select_rect", RingActionKind.XournalCommand, "select_rect"),
            new("Select & Tools", "Lasso Select", "lasso", RingActionKind.XournalCommand, "select_lasso"),
            new("Select & Tools", "Select Object", "cursor", RingActionKind.XournalCommand, "select_object"),
            new("Select & Tools", "Select All", "select_all", RingActionKind.XournalCommand, "select_all"),
            new("Select & Tools", "Vertical Space", "vertical_space", RingActionKind.XournalCommand, "vertical_space"),
            new("Select & Tools", "Hand / Pan", "hand", RingActionKind.XournalCommand, "hand"),
            new("Select & Tools", "Insert Image", "image", RingActionKind.XournalCommand, "image"),

            // Pages & View
            new("Pages & View", "New Page After", "page_new", RingActionKind.XournalCommand, "page_new_after", KeepOpen: true),
            new("Pages & View", "Previous Page", "page_prev", RingActionKind.XournalCommand, "page_prev", KeepOpen: true),
            new("Pages & View", "Next Page", "page_next", RingActionKind.XournalCommand, "page_next", KeepOpen: true),
            new("Pages & View", "Lined Paper", "paper_lined", RingActionKind.XournalCommand, "page_bg", "lined"),
            new("Pages & View", "Graph Paper", "paper_graph", RingActionKind.XournalCommand, "page_bg", "graph"),
            new("Pages & View", "Dotted Paper", "paper_dotted", RingActionKind.XournalCommand, "page_bg", "dotted"),
            new("Pages & View", "Plain White", "paper_plain", RingActionKind.XournalCommand, "page_bg", "plain"),
            new("Pages & View", "Toggle Sidebar", "sidebar", RingActionKind.XournalCommand, "toggle_sidebar", KeepOpen: true, ActiveMatchToggle: "sidebar"),
            new("Pages & View", "Fullscreen", "fullscreen", RingActionKind.XournalCommand, "toggle_fullscreen", ActiveMatchToggle: "fullscreen"),
            new("Pages & View", "Zoom Fit", "zoom_fit", RingActionKind.XournalCommand, "zoom_fit", KeepOpen: true),
            new("Pages & View", "Zoom In", "zoom_in", RingActionKind.XournalCommand, "zoom_in", KeepOpen: true),
            new("Pages & View", "Zoom Out", "zoom_out", RingActionKind.XournalCommand, "zoom_out", KeepOpen: true),
            new("Pages & View", "Save (Ctrl+S)", "save", RingActionKind.XournalCommand, "save"),
            new("Pages & View", "Export PDF", "export_pdf", RingActionKind.XournalCommand, "export_pdf"),

            // Text & Edit
            new("Text & Edit", "Text (T) + Keyboard", "text", RingActionKind.TextToolWithOptionalKeyboard, "text"),
            new("Text & Edit", "Compact Keyboard", "keyboard", RingActionKind.OpenCompactKeyboard),
            new("Text & Edit", "LaTeX Formula", "latex", RingActionKind.XournalCommand, "latex"),
            new("Text & Edit", "Undo", "undo", RingActionKind.XournalCommand, "undo", KeepOpen: true),
            new("Text & Edit", "Redo", "redo", RingActionKind.XournalCommand, "redo", KeepOpen: true),
            new("Text & Edit", "Cut", "cut", RingActionKind.XournalCommand, "cut"),
            new("Text & Edit", "Copy", "copy", RingActionKind.XournalCommand, "copy"),
            new("Text & Edit", "Paste", "paste", RingActionKind.XournalCommand, "paste"),
            new("Text & Edit", "Clipboard (Win+V)", "clipboard", RingActionKind.OpenClipboardHistory),

            // Gemini & System
            new("Gemini & System", "Gemini AI Helper", "gemini", RingActionKind.GeminiHomeworkHelper),
            new("Gemini & System", "Touch & Scroll Lock", "lock_open", RingActionKind.ToggleScrollZoomLock, KeepOpen: true),
            new("Gemini & System", "Custom Shortcut", "bolt", RingActionKind.CustomShortcut),
            new("Gemini & System", "Web Link / App", "globe", RingActionKind.OpenUrlOrApp)
        };
        return list;
    }

    private void BuildPaletteCategoryChips()
    {
        if (PaletteCategoryBar is null) return;
        PaletteCategoryBar.Children.Clear();

        string[] cats = ["All", "Pen & Colors", "Eraser", "Rulers & Shapes", "Select & Tools", "Pages & View", "Text & Edit", "Gemini & System"];
        var activeBg = (Brush)Resources["AccentBrush"];
        var activeFg = (Brush)Resources["AccentTextOnFill"];
        var idleBg = (Brush)Resources["BgInput"];
        var idleFg = (Brush)Resources["TextSecondary"];
        var idleBorder = (Brush)Resources["BorderSubtle"];

        foreach (string cat in cats)
        {
            string captured = cat;
            bool isSel = string.Equals(_activePaletteCategory, cat, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Content = cat,
                MinHeight = 27,
                Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 5, 5),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Style = (Style)Resources["SecondaryBtn"],
                Background = isSel ? activeBg : idleBg,
                Foreground = isSel ? activeFg : idleFg,
                BorderBrush = isSel ? activeBg : idleBorder
            };
            btn.Click += (_, _) =>
            {
                _activePaletteCategory = captured;
                BuildPaletteCategoryChips();
                RenderPaletteItems();
            };
            PaletteCategoryBar.Children.Add(btn);
        }
    }

    private void PaletteSearch_Changed(object sender, TextChangedEventArgs e) => RenderPaletteItems();

    private void RenderPaletteItems()
    {
        if (PaletteItemsWrap is null) return;
        PaletteItemsWrap.Children.Clear();

        string query = (TxtPaletteSearch?.Text ?? "").Trim();
        bool useReal = AppSettings.NormalizeWheelStyle(_settings.WheelStyle) == WheelVisualStyle.RealAppIcons;
        var txtCol = ((SolidColorBrush)Resources["TextPrimary"]).Color;
        var accentCol = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(0x4C, 0x9A, 0xFF));

        var filtered = _paletteCatalog.Where(entry =>
        {
            bool catOk = _activePaletteCategory == "All" || string.Equals(entry.Category, _activePaletteCategory, StringComparison.OrdinalIgnoreCase);
            if (!catOk) return false;
            if (string.IsNullOrEmpty(query)) return true;
            return entry.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   entry.Category.Contains(query, StringComparison.OrdinalIgnoreCase);
        });

        foreach (var entry in filtered)
        {
            var captured = entry;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            if (!string.IsNullOrEmpty(entry.SwatchHex))
            {
                sp.Children.Add(new Ellipse
                {
                    Width = 13, Height = 13,
                    Fill = new SolidColorBrush(ActionRingWindow.ParseHex(entry.SwatchHex, Colors.White)),
                    Stroke = (Brush)Resources["BorderStrong"],
                    StrokeThickness = 1.2,
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else if (entry.SizeDot > 0)
            {
                double d = Math.Clamp(entry.SizeDot * 0.72, 5, 13);
                sp.Children.Add(new Ellipse
                {
                    Width = d, Height = d,
                    Fill = new SolidColorBrush(txtCol),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else
            {
                var p = BuildPreviewIcon(entry.IconKey, IconLibrary.GetPath(entry.IconKey, useReal), false, accentCol, Colors.White, txtCol, 14);
                p.Margin = new Thickness(0, 0, 7, 0);
                sp.Children.Add(p);
            }

            sp.Children.Add(new TextBlock
            {
                Text = entry.Label,
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Resources["TextPrimary"],
                VerticalAlignment = VerticalAlignment.Center
            });

            var chip = new Border
            {
                Background = (Brush)Resources["BgInput"],
                BorderBrush = (Brush)Resources["BorderSubtle"],
                BorderThickness = new Thickness(1.1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                ToolTip = $"{entry.Label} — Click to assign to selected slot, or drag & drop directly onto any wheel slice or sub-item!",
                Child = sp
            };

            chip.MouseEnter += (_, _) => chip.BorderBrush = (Brush)Resources["AccentBrush"];
            chip.MouseLeave += (_, _) => chip.BorderBrush = (Brush)Resources["BorderSubtle"];
            chip.PreviewMouseLeftButtonDown += (_, ev) =>
            {
                _dragStartPoint = ev.GetPosition(null);
                _pendingDragEntry = captured;
            };
            chip.PreviewMouseMove += (_, ev) =>
            {
                if (ev.LeftButton == MouseButtonState.Pressed && _pendingDragEntry is not null)
                {
                    var cur = ev.GetPosition(null);
                    if (Math.Abs(cur.X - _dragStartPoint.X) > 6 || Math.Abs(cur.Y - _dragStartPoint.Y) > 6)
                    {
                        var payload = _pendingDragEntry;
                        _pendingDragEntry = null;
                        DragDrop.DoDragDrop(chip, new DataObject(PaletteDragFormat, payload), DragDropEffects.Copy);
                    }
                }
            };
            chip.MouseLeftButtonUp += (_, _) =>
            {
                if (_pendingDragEntry is not null)
                {
                    var payload = _pendingDragEntry;
                    _pendingDragEntry = null;
                    ApplyPaletteEntryToTarget(payload, _selMainIndex, _selSubIndex, _selNestedIndex);
                }
            };

            PaletteItemsWrap.Children.Add(chip);
        }
    }

    private void SelectEditorNode(int mainIdx, int subIdx, int nestedIdx)
    {
        if (_workingLayout.Count == 0) return;
        _selMainIndex = Math.Clamp(mainIdx, 0, _workingLayout.Count - 1);
        var main = _workingLayout[_selMainIndex];

        if (subIdx >= 0 && subIdx < main.SubItems.Count)
        {
            _selSubIndex = subIdx;
            var sub = main.SubItems[_selSubIndex];
            _selNestedIndex = (nestedIdx >= 0 && nestedIdx < sub.SubItems.Count) ? nestedIdx : -1;
        }
        else
        {
            _selSubIndex = -1;
            _selNestedIndex = -1;
        }

        LoadSelectedNodeIntoInspector();
        RenderEditorPreview();
    }

    /// <summary>
    /// Visual Interactive Ring Preview for the Ring Editor:
    /// - Shows NO item-count numbers like (6) or (4)!
    /// - Clicking any main slice immediately opens &amp; displays its Level-1 sub-menu visually inside the preview!
    /// - Clicking any Level-1 sub-item with nested items opens &amp; displays its Level-2 sub-sub-menu inside the preview!
    /// - Every slice, sub-item, nested item, and the "+" add-sub badge accepts live Drag-and-Drop from the Actions Palette!
    /// </summary>
    private void RenderEditorPreview()
    {
        if (EditorPreviewCanvas is null || _workingLayout.Count == 0) return;

        var pal = _settings.ResolveWheelPalette();
        if (EditorPreviewBackdrop is not null)
            EditorPreviewBackdrop.Background = new SolidColorBrush(pal.IsLight ? Color.FromRgb(233, 239, 248) : Color.FromRgb(12, 17, 26));

        var canvas = EditorPreviewCanvas;
        canvas.Children.Clear();

        double cx = canvas.Width / 2.0;
        double cy = canvas.Height / 2.0;
        double s = 0.72;
        double r = 104.0 * s;
        double tileSz = 38.0 * s;
        double segInnerR = r - 22.0 * s;
        double segOuterR = r + 24.0 * s;

        var normStyle = AppSettings.NormalizeWheelStyle(_settings.WheelStyle);
        bool useReal = normStyle == WheelVisualStyle.RealAppIcons;
        var baseCol = ActionRingWindow.ParseHex(pal.BaseHex, Color.FromRgb(19, 25, 36));
        var surfCol = ActionRingWindow.ParseHex(pal.SurfaceHex, Color.FromRgb(28, 36, 52));
        var altCol = ActionRingWindow.ParseHex(pal.AltSegmentHex, surfCol);
        var borderCol = ActionRingWindow.ParseHex(pal.BorderHex, Color.FromRgb(82, 101, 130));
        var segCol = ActionRingWindow.ParseHex(pal.SegmentAccentHex, Color.FromRgb(203, 213, 225));
        var actCol = ActionRingWindow.ParseHex(pal.ActiveHighlightHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
        var actTxtCol = ActionRingWindow.ParseHex(pal.ActiveTextHex, Colors.White);
        var txtCol = ActionRingWindow.ParseHex(pal.TextPrimaryHex, Colors.White);

        DrawPreviewBackdrop(canvas, cx, cy, r, segInnerR, segOuterR, s, normStyle, pal, baseCol, borderCol, actCol);

        int count = _workingLayout.Count;
        double sliceDeg = 360.0 / count;
        double gapDeg = normStyle == WheelVisualStyle.SegmentedArc ? 4.0 : 2.8;

        for (int i = 0; i < count; i++)
        {
            int capMain = i;
            var item = _workingLayout[i];
            var pt = RingGeometry.GetMainSlotCenter(cx, cy, i, count, r);
            bool sel = i == _selMainIndex && _selSubIndex < 0;
            bool isOpenParent = i == _selMainIndex && _selSubIndex >= 0;
            bool isAlt = pal.AlternatingIconSegments && (i % 2 == 1);
            var nodeSurf = isOpenParent ? ActionRingWindow.BlendColor(surfCol, actCol, 0.25) : (isAlt ? altCol : surfCol);
            var icon = BuildPreviewIcon(item.IconKey, item.ResolveIconPath(useReal), sel, actCol, actTxtCol, txtCol, 15 * s);

            var elem = DrawPreviewMainNode(canvas, cx, cy, pt.X, pt.Y, i, count, segInnerR, segOuterR, tileSz, sliceDeg, gapDeg, s,
                normStyle, pal, nodeSurf, borderCol, segCol, actCol, actTxtCol, sel, isAlt, item.SubItems.Count > 0, icon,
                item.Label, onClick: () => SelectEditorNode(capMain, -1, -1));

            AttachDropTarget(elem, capMain, -1, -1);
        }

        // Visual Level-1 Sub-Menu Expansion right inside the preview for the selected main slice (+ drop slot to append!)
        var selectedMain = _workingLayout[_selMainIndex];
        double parentDeg = -90.0 + _selMainIndex * sliceDeg;

        int l1CountWithAdd = selectedMain.SubItems.Count + (selectedMain.SubItems.Count < 10 ? 1 : 0);
        if (l1CountWithAdd > 0)
        {
            var l1Slots = RingGeometry.GetConcentricSubArcs(
                cx, cy, parentDeg, l1CountWithAdd, depth: 1,
                8, 8, canvas.Width - 16, canvas.Height - 16, scale: s * 0.78, allowInnerFold: false);

            for (int j = 0; j < selectedMain.SubItems.Count && j < l1Slots.Count; j++)
            {
                int capSub = j;
                var sub = selectedMain.SubItems[j];
                var slot = l1Slots[j];
                bool isSel = _selSubIndex == j && _selNestedIndex < 0;
                bool isOpenParent = _selSubIndex == j && _selNestedIndex >= 0;
                var badge = DrawPreviewSubBubble(canvas, slot.AnchorX, slot.AnchorY, 31.0 * s, sub, useReal, pal, surfCol, borderCol, actCol, actTxtCol, txtCol, isSel, isOpenParent,
                    () => SelectEditorNode(_selMainIndex, capSub, -1));
                AttachDropTarget(badge, _selMainIndex, capSub, -1);
            }

            // Crisp "+" drop-to-append bubble so users can drag any action straight from the palette onto "+" to add a new sub-item!
            if (selectedMain.SubItems.Count < 10 && selectedMain.SubItems.Count < l1Slots.Count)
            {
                var addSlot = l1Slots[selectedMain.SubItems.Count];
                double addSz = 26.0 * s;
                var addBtn = new Border
                {
                    Width = addSz, Height = addSz, CornerRadius = new CornerRadius(addSz / 2.0),
                    Background = new SolidColorBrush(Color.FromArgb(140, surfCol.R, surfCol.G, surfCol.B)),
                    BorderBrush = new SolidColorBrush(actCol),
                    BorderThickness = new Thickness(1.3),
                    Cursor = Cursors.Hand,
                    AllowDrop = true,
                    ToolTip = "Click or drag & drop any action here to append a new sub-item",
                    Child = new TextBlock
                    {
                        Text = "+", Foreground = new SolidColorBrush(actCol),
                        FontSize = 13, FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, -1, 0, 0)
                    }
                };
                addBtn.MouseLeftButtonDown += (_, ev) => { AddChildToSelected_Click(addBtn, new RoutedEventArgs()); ev.Handled = true; };
                AttachAppendDropTarget(addBtn, _selMainIndex, -1);
                Canvas.SetLeft(addBtn, addSlot.AnchorX - addSz / 2.0);
                Canvas.SetTop(addBtn, addSlot.AnchorY - addSz / 2.0);
                canvas.Children.Add(addBtn);
            }

            // Visual Level-2 Nested Sub-Menu Expansion when a Level-1 group is clicked!
            if (_selSubIndex >= 0 && _selSubIndex < selectedMain.SubItems.Count &&
                selectedMain.SubItems[_selSubIndex].HasNestedSubItems &&
                _selSubIndex < l1Slots.Count)
            {
                var selSub = selectedMain.SubItems[_selSubIndex];
                var l2Slots = RingGeometry.GetConcentricSubArcs(
                    cx, cy, l1Slots[_selSubIndex].CenterDeg, selSub.SubItems.Count, depth: 2,
                    8, 8, canvas.Width - 16, canvas.Height - 16, scale: s * 0.74, allowInnerFold: false);

                for (int k = 0; k < selSub.SubItems.Count && k < l2Slots.Count; k++)
                {
                    int capNested = k;
                    var nested = selSub.SubItems[k];
                    var nSlot = l2Slots[k];
                    bool isSel = _selNestedIndex == k;
                    var badge = DrawPreviewSubBubble(canvas, nSlot.AnchorX, nSlot.AnchorY, 27.5 * s, nested, useReal, pal, baseCol, borderCol, actCol, actTxtCol, txtCol, isSel, false,
                        () => SelectEditorNode(_selMainIndex, _selSubIndex, capNested));
                    AttachDropTarget(badge, _selMainIndex, _selSubIndex, capNested);
                }
            }
        }

        string centerLabel = GetSelectedDisplayLabel();
        DrawPreviewCenterHub(canvas, cx, cy, s * 0.96, normStyle, baseCol, borderCol, actCol, txtCol, centerLabel);
        LblEditorBreadcrumb.Text = BuildSelectionBreadcrumb();
    }

    private static Border DrawPreviewSubBubble(
        Canvas canvas, double x, double y, double sz, RingSubItem sub, bool useReal,
        WheelPalette pal, Color surfCol, Color borderCol, Color actCol, Color actTxtCol, Color txtCol,
        bool isSel, bool isOpenParent, Action onClick)
    {
        var grid = new Grid();
        if (!string.IsNullOrEmpty(sub.SwatchHex))
        {
            grid.Children.Add(new Ellipse
            {
                Width = sz * 0.56, Height = sz * 0.56,
                Fill = new SolidColorBrush(ActionRingWindow.ParseHex(sub.SwatchHex, Colors.White)),
                Stroke = new SolidColorBrush(pal.IsLight ? Color.FromRgb(15, 23, 42) : Colors.White),
                StrokeThickness = 1.2
            });
        }
        else if (sub.SizeDotDiameter > 0)
        {
            double d = Math.Clamp(sub.SizeDotDiameter * 0.62, 4, sz * 0.55);
            grid.Children.Add(new Ellipse
            {
                Width = d, Height = d,
                Fill = new SolidColorBrush(isSel ? actTxtCol : txtCol)
            });
        }
        else if (!string.IsNullOrEmpty(sub.IconKey))
        {
            grid.Children.Add(BuildPreviewIcon(sub.IconKey, IconLibrary.GetPath(sub.IconKey, useReal), isSel, actCol, actTxtCol, txtCol, sz * 0.54));
        }
        else
        {
            grid.Children.Add(new TextBlock
            {
                Text = sub.BadgeText ?? sub.Label[..Math.Min(2, sub.Label.Length)],
                Foreground = new SolidColorBrush(isSel ? actTxtCol : txtCol),
                FontSize = 8.5, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        if (sub.HasNestedSubItems)
        {
            grid.Children.Add(new Ellipse
            {
                Width = 5.5, Height = 5.5,
                Fill = new SolidColorBrush(isSel ? actTxtCol : actCol),
                Stroke = new SolidColorBrush(pal.IsLight ? Color.FromRgb(15, 23, 42) : Colors.White),
                StrokeThickness = 1.0,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1.5, 1.5, 0)
            });
        }

        var fill = isSel ? actCol : (isOpenParent ? ActionRingWindow.BlendColor(surfCol, actCol, 0.28) : surfCol);
        var border = new Border
        {
            Width = sz, Height = sz, CornerRadius = new CornerRadius(sz / 2.0),
            Background = new SolidColorBrush(fill),
            BorderBrush = new SolidColorBrush(isSel || isOpenParent ? actCol : borderCol),
            BorderThickness = new Thickness(isSel ? 2.0 : 1.2),
            Cursor = Cursors.Hand,
            ToolTip = sub.Label,
            AllowDrop = true,
            Child = grid
        };
        border.MouseLeftButtonDown += (_, ev) => { onClick(); ev.Handled = true; };
        Canvas.SetLeft(border, x - sz / 2.0);
        Canvas.SetTop(border, y - sz / 2.0);
        canvas.Children.Add(border);
        return border;
    }

    private void AttachDropTarget(FrameworkElement elem, int mainIdx, int subIdx, int nestedIdx)
    {
        Point slotDragStart = default;
        bool slotDragArmed = false;

        elem.PreviewMouseLeftButtonDown += (_, ev) =>
        {
            slotDragStart = ev.GetPosition(null);
            slotDragArmed = true;
        };
        elem.PreviewMouseMove += (_, ev) =>
        {
            if (slotDragArmed && ev.LeftButton == MouseButtonState.Pressed)
            {
                var cur = ev.GetPosition(null);
                if (Math.Abs(cur.X - slotDragStart.X) > 7 || Math.Abs(cur.Y - slotDragStart.Y) > 7)
                {
                    slotDragArmed = false;
                    DragDrop.DoDragDrop(elem, new DataObject(SlotDragFormat, new SlotDragPayload(mainIdx, subIdx, nestedIdx)), DragDropEffects.Move);
                }
            }
        };
        elem.PreviewMouseLeftButtonUp += (_, _) => slotDragArmed = false;

        Brush? prevBorder = null;
        elem.DragEnter += (_, ev) =>
        {
            if (ev.Data.GetDataPresent(PaletteDragFormat) || ev.Data.GetDataPresent(SlotDragFormat))
            {
                if (elem is Border b) { prevBorder = b.BorderBrush; b.BorderBrush = Brushes.White; }
                else if (elem is Shape sh) { prevBorder = sh.Stroke; sh.Stroke = Brushes.White; }
            }
        };
        elem.DragLeave += (_, _) =>
        {
            if (prevBorder is not null)
            {
                if (elem is Border b) b.BorderBrush = prevBorder;
                else if (elem is Shape sh) sh.Stroke = prevBorder;
                prevBorder = null;
            }
        };
        elem.DragOver += (_, ev) =>
        {
            if (ev.Data.GetDataPresent(PaletteDragFormat))
                ev.Effects = DragDropEffects.Copy;
            else if (ev.Data.GetDataPresent(SlotDragFormat))
                ev.Effects = DragDropEffects.Move;
            else
                ev.Effects = DragDropEffects.None;
            ev.Handled = true;
        };
        elem.Drop += (_, ev) =>
        {
            if (ev.Data.GetData(PaletteDragFormat) is PaletteActionEntry entry)
            {
                ApplyPaletteEntryToTarget(entry, mainIdx, subIdx, nestedIdx);
                ev.Handled = true;
            }
            else if (ev.Data.GetData(SlotDragFormat) is SlotDragPayload src)
            {
                SwapOrReorderSlots(src, new SlotDragPayload(mainIdx, subIdx, nestedIdx));
                ev.Handled = true;
            }
        };
    }

    private void AttachAppendDropTarget(Border addBtn, int mainIdx, int parentSubIdx)
    {
        addBtn.DragOver += (_, ev) =>
        {
            ev.Effects = ev.Data.GetDataPresent(PaletteDragFormat) ? DragDropEffects.Copy : DragDropEffects.None;
            ev.Handled = true;
        };
        addBtn.Drop += (_, ev) =>
        {
            if (ev.Data.GetData(PaletteDragFormat) is PaletteActionEntry entry && mainIdx >= 0 && mainIdx < _workingLayout.Count)
            {
                var main = _workingLayout[mainIdx];
                if (parentSubIdx < 0)
                {
                    main.SubItems.Add(new RingSubItem { Id = "sub_" + Guid.NewGuid().ToString("N")[..6], Label = entry.Label });
                    ApplyPaletteEntryToTarget(entry, mainIdx, main.SubItems.Count - 1, -1);
                }
                else if (parentSubIdx < main.SubItems.Count)
                {
                    var sub = main.SubItems[parentSubIdx];
                    sub.SubItems.Add(new RingSubItem { Id = "nsub_" + Guid.NewGuid().ToString("N")[..6], Label = entry.Label });
                    ApplyPaletteEntryToTarget(entry, mainIdx, parentSubIdx, sub.SubItems.Count - 1);
                }
                ev.Handled = true;
            }
        };
    }

    private void SwapOrReorderSlots(SlotDragPayload src, SlotDragPayload dst)
    {
        if (src == dst) return;
        // Main-to-Main swap/reorder
        if (src.SubIdx < 0 && dst.SubIdx < 0 &&
            src.MainIdx >= 0 && src.MainIdx < _workingLayout.Count &&
            dst.MainIdx >= 0 && dst.MainIdx < _workingLayout.Count)
        {
            (_workingLayout[src.MainIdx], _workingLayout[dst.MainIdx]) = (_workingLayout[dst.MainIdx], _workingLayout[src.MainIdx]);
            SelectEditorNode(dst.MainIdx, -1, -1);
            EditorStatusText.Text = $"Swapped '{_workingLayout[dst.MainIdx].Label}' and '{_workingLayout[src.MainIdx].Label}' — click Save & Apply to apply.";
        }
        // Level-1 sibling swap/reorder
        else if (src.MainIdx == dst.MainIdx && src.SubIdx >= 0 && dst.SubIdx >= 0 && src.NestedIdx < 0 && dst.NestedIdx < 0 &&
                 src.MainIdx >= 0 && src.MainIdx < _workingLayout.Count)
        {
            var subs = _workingLayout[src.MainIdx].SubItems;
            if (src.SubIdx < subs.Count && dst.SubIdx < subs.Count)
            {
                (subs[src.SubIdx], subs[dst.SubIdx]) = (subs[dst.SubIdx], subs[src.SubIdx]);
                SelectEditorNode(dst.MainIdx, dst.SubIdx, -1);
                EditorStatusText.Text = $"Reordered sub-item '{subs[dst.SubIdx].Label}' — click Save & Apply to apply.";
            }
        }
        // Level-2 sibling swap/reorder
        else if (src.MainIdx == dst.MainIdx && src.SubIdx == dst.SubIdx && src.NestedIdx >= 0 && dst.NestedIdx >= 0 &&
                 src.MainIdx >= 0 && src.MainIdx < _workingLayout.Count &&
                 src.SubIdx >= 0 && src.SubIdx < _workingLayout[src.MainIdx].SubItems.Count)
        {
            var nested = _workingLayout[src.MainIdx].SubItems[src.SubIdx].SubItems;
            if (src.NestedIdx < nested.Count && dst.NestedIdx < nested.Count)
            {
                (nested[src.NestedIdx], nested[dst.NestedIdx]) = (nested[dst.NestedIdx], nested[src.NestedIdx]);
                SelectEditorNode(dst.MainIdx, dst.SubIdx, dst.NestedIdx);
                EditorStatusText.Text = $"Reordered nested item '{nested[dst.NestedIdx].Label}' — click Save & Apply to apply.";
            }
        }
    }

    private void ApplyPaletteEntryToTarget(PaletteActionEntry entry, int mainIdx, int subIdx, int nestedIdx)
    {
        if (mainIdx < 0 || mainIdx >= _workingLayout.Count) return;

        var newAction = new RingAction
        {
            Kind = entry.Kind,
            Command = entry.Command,
            Arg1 = entry.Arg1,
            KeepWheelOpen = entry.KeepOpen,
            ForceCompactKeyboard = entry.Kind == RingActionKind.TextToolWithOptionalKeyboard,
            Shortcut = entry.Kind == RingActionKind.CustomShortcut ? "Ctrl+S" : "",
            UrlOrApp = entry.Kind == RingActionKind.OpenUrlOrApp ? "https://gemini.google.com" : "",
            GeminiShortcut = "Alt+G",
            GeminiStartNewChat = true,
            GeminiNewChatShortcut = _settings.GeminiNewChatShortcut,
            GeminiPrompt = RingAction.DefaultGeminiHomeworkPrompt
        };

        if (subIdx < 0)
        {
            var m = _workingLayout[mainIdx];
            m.Label = entry.Label;
            m.IconKey = entry.IconKey;
            m.IsScrollLockSlot = entry.Kind == RingActionKind.ToggleScrollZoomLock;
            m.DirectAction = newAction;
            SelectEditorNode(mainIdx, -1, -1);
        }
        else if (nestedIdx < 0 && subIdx < _workingLayout[mainIdx].SubItems.Count)
        {
            var s = _workingLayout[mainIdx].SubItems[subIdx];
            s.Label = entry.Label;
            s.IconKey = string.IsNullOrEmpty(entry.SwatchHex) && entry.SizeDot <= 0 ? entry.IconKey : null;
            s.SwatchHex = entry.SwatchHex;
            s.SizeDotDiameter = entry.SizeDot;
            s.ActiveMatchToggle = entry.ActiveMatchToggle;
            s.ActiveMatchLineStyle = entry.ActiveMatchLineStyle;
            s.ActiveMatchDrawingType = entry.ActiveMatchDrawingType;
            s.Action = newAction;
            SelectEditorNode(mainIdx, subIdx, -1);
        }
        else if (subIdx < _workingLayout[mainIdx].SubItems.Count &&
                 nestedIdx >= 0 && nestedIdx < _workingLayout[mainIdx].SubItems[subIdx].SubItems.Count)
        {
            var n = _workingLayout[mainIdx].SubItems[subIdx].SubItems[nestedIdx];
            n.Label = entry.Label;
            n.IconKey = string.IsNullOrEmpty(entry.SwatchHex) && entry.SizeDot <= 0 ? entry.IconKey : null;
            n.SwatchHex = entry.SwatchHex;
            n.SizeDotDiameter = entry.SizeDot;
            n.ActiveMatchToggle = entry.ActiveMatchToggle;
            n.ActiveMatchLineStyle = entry.ActiveMatchLineStyle;
            n.ActiveMatchDrawingType = entry.ActiveMatchDrawingType;
            n.Action = newAction;
            SelectEditorNode(mainIdx, subIdx, nestedIdx);
        }

        EditorStatusText.Text = $"Assigned '{entry.Label}' cleanly! Click Save & Apply when done.";
        RenderStyleStudioPreview();
    }

    private string GetSelectedDisplayLabel()
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return "";
        var m = _workingLayout[_selMainIndex];
        if (_selSubIndex >= 0 && _selSubIndex < m.SubItems.Count)
        {
            var s = m.SubItems[_selSubIndex];
            if (_selNestedIndex >= 0 && _selNestedIndex < s.SubItems.Count)
                return s.SubItems[_selNestedIndex].Label;
            return s.Label;
        }
        return m.Label;
    }

    private string BuildSelectionBreadcrumb()
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return "Selected: None";
        var m = _workingLayout[_selMainIndex];
        if (_selSubIndex >= 0 && _selSubIndex < m.SubItems.Count)
        {
            var s = m.SubItems[_selSubIndex];
            if (_selNestedIndex >= 0 && _selNestedIndex < s.SubItems.Count)
                return $"Selected: {m.Label}  ›  {s.Label}  ›  {s.SubItems[_selNestedIndex].Label}";
            return $"Selected: {m.Label}  ›  {s.Label}";
        }
        return $"Selected: {m.Label}";
    }

    private (string Label, string? IconKey, RingAction Action)? GetSelectedNodeTuple()
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return null;
        var m = _workingLayout[_selMainIndex];
        if (_selSubIndex >= 0 && _selSubIndex < m.SubItems.Count)
        {
            var s = m.SubItems[_selSubIndex];
            if (_selNestedIndex >= 0 && _selNestedIndex < s.SubItems.Count)
            {
                var n = s.SubItems[_selNestedIndex];
                return (n.Label, n.IconKey, n.Action);
            }
            return (s.Label, s.IconKey, s.Action);
        }
        return (m.Label, m.IconKey, m.DirectAction);
    }

    private void LoadSelectedNodeIntoInspector()
    {
        var tuple = GetSelectedNodeTuple();
        if (tuple is null) return;
        var (label, iconKey, action) = tuple.Value;

        _suppressUiEvents = true;
        try
        {
            LblInspectorHeader.Text = _selNestedIndex >= 0
                ? "SELECTED LEVEL-2 SUB-ITEM PROPERTIES"
                : (_selSubIndex >= 0 ? "SELECTED LEVEL-1 SUB-ITEM PROPERTIES" : "SELECTED MAIN SLICE PROPERTIES");

            TxtSelLabel.Text = label;
            SelectComboByTag(CmbSelIcon, iconKey ?? "");
            SelectComboByTag(CmbSelActionKind, action.Kind);
            ChkSelKeepOpen.IsChecked = action.KeepWheelOpen;

            int pIdx = XournalActionCatalog.FindIndex(action.Command, action.Arg1);
            CmbSelXournalPreset.SelectedIndex = pIdx >= 0 ? pIdx : 0;

            TxtSelShortcut.Text = action.Shortcut;
            TxtSelUrlOrApp.Text = action.UrlOrApp;
            TxtSelWindowMatch.Text = action.WindowMatch;

            ChkSelGeminiSaveFirst.IsChecked = action.SaveBeforeGemini;
            ChkSelGeminiNewChat.IsChecked = action.GeminiStartNewChat;
            ChkSelGeminiAutoSend.IsChecked = action.GeminiAutoSend;
            TxtSelGeminiShortcut.Text = string.IsNullOrWhiteSpace(action.GeminiShortcut) ? "Alt+G" : action.GeminiShortcut;
            TxtSelGeminiNewChatShortcut.Text = string.IsNullOrWhiteSpace(action.GeminiNewChatShortcut) ? "Ctrl+Shift+O" : action.GeminiNewChatShortcut;
            TxtSelGeminiPrompt.Text = string.IsNullOrWhiteSpace(action.GeminiPrompt) ? RingAction.DefaultGeminiHomeworkPrompt : action.GeminiPrompt;

            UpdateSelectedActionPanels(action.Kind);
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void UpdateSelectedActionPanels(RingActionKind kind)
    {
        PanelSelXournalPreset.Visibility = kind is RingActionKind.XournalCommand or RingActionKind.TextToolWithOptionalKeyboard
            ? Visibility.Visible : Visibility.Collapsed;
        PanelSelShortcut.Visibility = kind == RingActionKind.CustomShortcut ? Visibility.Visible : Visibility.Collapsed;
        PanelSelUrlOrApp.Visibility = kind == RingActionKind.OpenUrlOrApp ? Visibility.Visible : Visibility.Collapsed;
        PanelSelGeminiHelper.Visibility = kind == RingActionKind.GeminiHomeworkHelper ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectedProp_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents) return;
        var tuple = GetSelectedNodeTuple();
        if (tuple is null) return;
        var action = tuple.Value.Action;

        string newLabel = string.IsNullOrWhiteSpace(TxtSelLabel.Text) ? "Action" : TxtSelLabel.Text.Trim();
        string? newIcon = (CmbSelIcon.SelectedItem as ComboBoxItem)?.Tag as string;

        action.KeepWheelOpen = ChkSelKeepOpen.IsChecked == true;
        action.Shortcut = TxtSelShortcut.Text.Trim();
        action.UrlOrApp = TxtSelUrlOrApp.Text.Trim();
        action.WindowMatch = TxtSelWindowMatch.Text.Trim();
        action.SaveBeforeGemini = ChkSelGeminiSaveFirst.IsChecked == true;
        action.GeminiStartNewChat = ChkSelGeminiNewChat.IsChecked == true;
        action.GeminiAutoSend = ChkSelGeminiAutoSend.IsChecked == true;
        action.GeminiShortcut = string.IsNullOrWhiteSpace(TxtSelGeminiShortcut.Text) ? "Alt+G" : TxtSelGeminiShortcut.Text.Trim();
        action.GeminiNewChatShortcut = string.IsNullOrWhiteSpace(TxtSelGeminiNewChatShortcut.Text) ? "Ctrl+Shift+O" : TxtSelGeminiNewChatShortcut.Text.Trim();
        action.GeminiPrompt = string.IsNullOrWhiteSpace(TxtSelGeminiPrompt.Text) ? RingAction.DefaultGeminiHomeworkPrompt : TxtSelGeminiPrompt.Text.Trim();

        var m = _workingLayout[_selMainIndex];
        if (_selSubIndex < 0)
        {
            m.Label = newLabel;
            if (!string.IsNullOrWhiteSpace(newIcon)) m.IconKey = newIcon;
        }
        else if (_selNestedIndex < 0)
        {
            var s = m.SubItems[_selSubIndex];
            s.Label = newLabel;
            s.IconKey = string.IsNullOrWhiteSpace(newIcon) ? null : newIcon;
            if (!string.IsNullOrWhiteSpace(s.IconKey)) { s.SwatchHex = null; s.SizeDotDiameter = 0; }
        }
        else
        {
            var n = m.SubItems[_selSubIndex].SubItems[_selNestedIndex];
            n.Label = newLabel;
            n.IconKey = string.IsNullOrWhiteSpace(newIcon) ? null : newIcon;
            if (!string.IsNullOrWhiteSpace(n.IconKey)) { n.SwatchHex = null; n.SizeDotDiameter = 0; }
        }

        RenderEditorPreview();
        RenderStyleStudioPreview();
    }

    private void SelectedActionKind_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        var tuple = GetSelectedNodeTuple();
        if (tuple is null) return;
        if ((CmbSelActionKind.SelectedItem as ComboBoxItem)?.Tag is not RingActionKind kind) return;

        var action = tuple.Value.Action;
        action.Kind = kind;
        if (_selSubIndex < 0) _workingLayout[_selMainIndex].IsScrollLockSlot = kind == RingActionKind.ToggleScrollZoomLock;

        if (kind == RingActionKind.TextToolWithOptionalKeyboard)
        {
            action.Command = "text";
            action.ForceCompactKeyboard = true;
        }
        else if (kind == RingActionKind.GeminiHomeworkHelper)
        {
            if (string.IsNullOrWhiteSpace(action.GeminiShortcut)) action.GeminiShortcut = "Alt+G";
            if (string.IsNullOrWhiteSpace(action.GeminiNewChatShortcut)) action.GeminiNewChatShortcut = "Ctrl+Shift+O";
            if (string.IsNullOrWhiteSpace(action.GeminiPrompt)) action.GeminiPrompt = RingAction.DefaultGeminiHomeworkPrompt;
        }

        UpdateSelectedActionPanels(kind);
        RenderEditorPreview();
    }

    private void SelectedXournalPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        var tuple = GetSelectedNodeTuple();
        if (tuple is null) return;
        if ((CmbSelXournalPreset.SelectedItem as ComboBoxItem)?.Tag is not XournalActionPreset preset) return;

        var action = tuple.Value.Action;
        action.Command = preset.Command;
        action.Arg1 = preset.Arg1;
        action.KeepWheelOpen = preset.DefaultKeepOpen;
        _suppressUiEvents = true;
        ChkSelKeepOpen.IsChecked = preset.DefaultKeepOpen;
        _suppressUiEvents = false;
        RenderEditorPreview();
    }

    private void AddMainSlice_Click(object sender, RoutedEventArgs e)
    {
        if (_workingLayout.Count >= 12)
        {
            EditorStatusText.Text = "Keep the main ring compact (at most 12 slices — use sub-menus for extra tools).";
            return;
        }

        _workingLayout.Add(new RingMainItem
        {
            Label = "New Slice",
            IconKey = "bolt",
            AccentHex = _settings.WheelAccentColorHex,
            DirectAction = new RingAction { Kind = RingActionKind.XournalCommand, Command = "pen" }
        });
        SelectEditorNode(_workingLayout.Count - 1, -1, -1);
        RenderStyleStudioPreview();
    }

    private void AddChildToSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return;
        var m = _workingLayout[_selMainIndex];

        if (_selSubIndex < 0)
        {
            m.SubItems.Add(new RingSubItem
            {
                Label = "New Sub-Item",
                IconKey = "bolt",
                Action = new RingAction { Kind = RingActionKind.XournalCommand, Command = "undo", KeepWheelOpen = true }
            });
            SelectEditorNode(_selMainIndex, m.SubItems.Count - 1, -1);
        }
        else if (_selSubIndex < m.SubItems.Count)
        {
            var s = m.SubItems[_selSubIndex];
            s.SubItems.Add(new RingSubItem
            {
                Label = "New Nested Item",
                IconKey = "bolt",
                Action = new RingAction { Kind = RingActionKind.XournalCommand, Command = "pen" }
            });
            SelectEditorNode(_selMainIndex, _selSubIndex, s.SubItems.Count - 1);
        }
    }

    private void MoveSelectedPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return;
        var m = _workingLayout[_selMainIndex];
        if (_selSubIndex < 0 && _selMainIndex > 0)
        {
            (_workingLayout[_selMainIndex - 1], _workingLayout[_selMainIndex]) = (_workingLayout[_selMainIndex], _workingLayout[_selMainIndex - 1]);
            SelectEditorNode(_selMainIndex - 1, -1, -1);
        }
        else if (_selSubIndex > 0 && _selNestedIndex < 0)
        {
            (m.SubItems[_selSubIndex - 1], m.SubItems[_selSubIndex]) = (m.SubItems[_selSubIndex], m.SubItems[_selSubIndex - 1]);
            SelectEditorNode(_selMainIndex, _selSubIndex - 1, -1);
        }
        else if (_selSubIndex >= 0 && _selNestedIndex > 0)
        {
            var list = m.SubItems[_selSubIndex].SubItems;
            (list[_selNestedIndex - 1], list[_selNestedIndex]) = (list[_selNestedIndex], list[_selNestedIndex - 1]);
            SelectEditorNode(_selMainIndex, _selSubIndex, _selNestedIndex - 1);
        }
    }

    private void MoveSelectedNext_Click(object sender, RoutedEventArgs e)
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return;
        var m = _workingLayout[_selMainIndex];
        if (_selSubIndex < 0 && _selMainIndex < _workingLayout.Count - 1)
        {
            (_workingLayout[_selMainIndex + 1], _workingLayout[_selMainIndex]) = (_workingLayout[_selMainIndex], _workingLayout[_selMainIndex + 1]);
            SelectEditorNode(_selMainIndex + 1, -1, -1);
        }
        else if (_selSubIndex >= 0 && _selNestedIndex < 0 && _selSubIndex < m.SubItems.Count - 1)
        {
            (m.SubItems[_selSubIndex + 1], m.SubItems[_selSubIndex]) = (m.SubItems[_selSubIndex], m.SubItems[_selSubIndex + 1]);
            SelectEditorNode(_selMainIndex, _selSubIndex + 1, -1);
        }
        else if (_selSubIndex >= 0 && _selNestedIndex >= 0 && _selNestedIndex < m.SubItems[_selSubIndex].SubItems.Count - 1)
        {
            var list = m.SubItems[_selSubIndex].SubItems;
            (list[_selNestedIndex + 1], list[_selNestedIndex]) = (list[_selNestedIndex], list[_selNestedIndex + 1]);
            SelectEditorNode(_selMainIndex, _selSubIndex, _selNestedIndex + 1);
        }
    }

    private void DeleteSelectedNode_Click(object sender, RoutedEventArgs e)
    {
        if (_selMainIndex < 0 || _selMainIndex >= _workingLayout.Count) return;
        var m = _workingLayout[_selMainIndex];

        if (_selSubIndex < 0)
        {
            if (_workingLayout.Count <= 3)
            {
                EditorStatusText.Text = "At least 3 main slices are required.";
                return;
            }
            _workingLayout.RemoveAt(_selMainIndex);
            SelectEditorNode(Math.Max(0, _selMainIndex - 1), -1, -1);
        }
        else if (_selNestedIndex < 0 && _selSubIndex < m.SubItems.Count)
        {
            m.SubItems.RemoveAt(_selSubIndex);
            SelectEditorNode(_selMainIndex, -1, -1);
        }
        else if (_selSubIndex < m.SubItems.Count && _selNestedIndex >= 0 && _selNestedIndex < m.SubItems[_selSubIndex].SubItems.Count)
        {
            m.SubItems[_selSubIndex].SubItems.RemoveAt(_selNestedIndex);
            SelectEditorNode(_selMainIndex, _selSubIndex, -1);
        }
        RenderStyleStudioPreview();
    }

    private void CaptureSelShortcut_Click(object sender, RoutedEventArgs e)
    {
        _capturingSelShortcut = true;
        _capturingSelGeminiShortcut = false;
        BtnCaptureSelShortcut.Content = "Press keys...";
    }

    private void CaptureSelGeminiShortcut_Click(object sender, RoutedEventArgs e)
    {
        _capturingSelGeminiShortcut = true;
        _capturingSelShortcut = false;
        BtnCaptureSelGeminiShortcut.Content = "...";
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingSelShortcut && !_capturingSelGeminiShortcut) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        e.Handled = true;
        var mods = Keyboard.Modifiers;
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(FormatKeyName(key));
        string combo = string.Join("+", parts);

        if (_capturingSelShortcut)
        {
            _capturingSelShortcut = false;
            BtnCaptureSelShortcut.Content = "Record Keys";
            TxtSelShortcut.Text = combo;
        }
        else if (_capturingSelGeminiShortcut)
        {
            _capturingSelGeminiShortcut = false;
            BtnCaptureSelGeminiShortcut.Content = "Rec";
            TxtSelGeminiShortcut.Text = combo;
        }
    }

    private void SaveLayout_Click(object sender, RoutedEventArgs e)
    {
        if (!RingLayoutStore.ValidateLayout(_workingLayout, out var err))
        {
            EditorStatusText.Text = $"Validation blocked: {err}";
            return;
        }

        RingLayoutStore.Save(_workingLayout);
        var cloned = _workingLayout.Select(i => i.Clone()).ToList();
        LayoutSaved?.Invoke(cloned);
        EditorStatusText.Text = $"Saved & applied {_workingLayout.Count} slices cleanly!";
        RenderStyleStudioPreview();
        RenderEditorPreview();
    }

    private void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        _workingLayout = RingLayoutStore.ResetToDefaults();
        SelectEditorNode(0, -1, -1);
        LayoutSaved?.Invoke(_workingLayout.Select(i => i.Clone()).ToList());
        EditorStatusText.Text = "Reset to clean v3.0.0 Xournal++ defaults.";
        RenderStyleStudioPreview();
    }

    // =========================================================================
    // Page 3: Settings (Theme, Two-Way Startup, Gemini Folders, Running Apps)
    // =========================================================================
    private void SettingCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;

        bool wantStartup = ChkStartWithWindows.IsChecked == true;
        if (_settings.StartWithWindows != wantStartup || StartupManager.IsEnabled() != wantStartup)
        {
            StartupManager.SetEnabled(wantStartup);
            _settings.StartWithWindows = StartupManager.IsEnabled();
            LblStartupSyncStatus.Text = StartupManager.GetSyncStatusDescription();
        }

        _settings.AutoOpenCompactKeyboardOnText = ChkAutoKeyboardText.IsChecked == true;
        _settings.AutoCheckUpdatesOnStartup = ChkAutoCheckUpdates.IsChecked == true;
        _settings.SuppressUpdatePopups = ChkShowUpdatePopups.IsChecked != true;
        _settings.GeminiStartNewChat = ChkGeminiStartNewChatGlobal.IsChecked == true;
        _settings.ShowCenterReadout = ChkShowCenterReadout.IsChecked == true;
        _settings.ReducedMotion = ChkReducedMotion.IsChecked == true;

        _settings.Save();
        _inputHook.ApplySettings();
        RenderStyleStudioPreview();
        RenderEditorPreview();
        SettingsChanged?.Invoke();
    }

    private void SliderSetting_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || LblRingScale is null) return;
        _settings.RingScale = Math.Round(SldRingScale.Value, 2);
        LblRingScale.Text = $"{_settings.RingScale:0.00}x";
        _settings.Save();
        HighlightActiveWheelStyleCard();
        SettingsChanged?.Invoke();
    }

    private void ResetIgnoredUpdate_Click(object sender, RoutedEventArgs e)
    {
        _settings.IgnoredUpdateVersion = "";
        _settings.SuppressUpdatePopups = false;
        _settings.Save();
        RefreshAllUi();
    }

    private void GeminiFolders_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (InputSanitizer.TryValidateAutoSaveFolder(TxtGeminiAutoSaveFolder.Text, out var normSave, out _))
        {
            _settings.GeminiAutoSaveFolder = normSave;
            TxtGeminiAutoSaveFolder.Text = normSave;
        }
        else
        {
            TxtGeminiAutoSaveFolder.Text = _settings.ResolveGeminiAutoSaveFolder();
        }

        if (InputSanitizer.TryValidateAutoSaveFolder(TxtGeminiPdfExportFolder.Text, out var normPdf, out _))
        {
            _settings.GeminiPdfExportFolder = normPdf;
            TxtGeminiPdfExportFolder.Text = normPdf;
        }
        else
        {
            TxtGeminiPdfExportFolder.Text = _settings.ResolveGeminiPdfExportFolder();
        }

        string nc = (TxtGeminiNewChatGlobal.Text ?? "").Trim();
        if (KeyboardSender.TryParseShortcut(nc, out var p) && !(p.Win && p.Key == 'R'))
            _settings.GeminiNewChatShortcut = nc;
        else
            TxtGeminiNewChatGlobal.Text = _settings.GeminiNewChatShortcut;

        _settings.Save();
    }

    private void BrowseGeminiAutoSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        var chosen = BrowseFolderDialog("Select Google Drive-synced Xournal++ .xopp save folder", _settings.ResolveGeminiAutoSaveFolder());
        if (chosen is not null)
        {
            _settings.GeminiAutoSaveFolder = chosen;
            _settings.Save();
            TxtGeminiAutoSaveFolder.Text = chosen;
        }
    }

    private void ResetGeminiAutoSaveFolder_Click(object sender, RoutedEventArgs e)
    {
        _settings.GeminiAutoSaveFolder = "";
        _settings.Save();
        TxtGeminiAutoSaveFolder.Text = _settings.ResolveGeminiAutoSaveFolder();
    }

    private void BrowseGeminiPdfExportFolder_Click(object sender, RoutedEventArgs e)
    {
        var chosen = BrowseFolderDialog("Select PDF export folder for Gemini AI", _settings.ResolveGeminiPdfExportFolder());
        if (chosen is not null)
        {
            _settings.GeminiPdfExportFolder = chosen;
            _settings.Save();
            TxtGeminiPdfExportFolder.Text = chosen;
        }
    }

    private void ResetGeminiPdfExportFolder_Click(object sender, RoutedEventArgs e)
    {
        _settings.GeminiPdfExportFolder = "";
        _settings.Save();
        TxtGeminiPdfExportFolder.Text = _settings.ResolveGeminiPdfExportFolder();
    }

    private static string? BrowseFolderDialog(string description, string initialPath)
    {
        try
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = description,
                UseDescriptionForTitle = true,
                SelectedPath = initialPath
            };
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK &&
                InputSanitizer.TryValidateAutoSaveFolder(dlg.SelectedPath, out var normalized, out _))
            {
                return normalized;
            }
        }
        catch { }
        return null;
    }

    private void ActivationMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        _settings.ActivationMode = CmbActivationMode.SelectedIndex switch
        {
            0 => AppActivationMode.XournalOnly,
            1 => AppActivationMode.AllowedAppsOnly,
            _ => AppActivationMode.Everywhere
        };
        PanelAllowedApps.Visibility = _settings.ActivationMode == AppActivationMode.AllowedAppsOnly
            ? Visibility.Visible : Visibility.Collapsed;
        if (PanelAllowedApps.Visibility == Visibility.Visible) RefreshRunningApps();
        _settings.Save();
        SettingsChanged?.Invoke();
    }

    private void RunningApps_DropDownOpened(object? sender, EventArgs e) => RefreshRunningApps();
    private void RefreshRunningApps_Click(object sender, RoutedEventArgs e) => RefreshRunningApps();

    private void RefreshRunningApps()
    {
        try
        {
            _runningAppsCache = Win32.EnumerateVisibleRunningApps();
            CmbRunningApps.Items.Clear();
            foreach (var app in _runningAppsCache)
            {
                string shortTitle = app.WindowTitle.Length > 42 ? app.WindowTitle[..39] + "..." : app.WindowTitle;
                CmbRunningApps.Items.Add(new ComboBoxItem
                {
                    Content = $"{app.ProcessName}  —  {shortTitle}",
                    Tag = app.ProcessName
                });
            }
            if (CmbRunningApps.Items.Count > 0) CmbRunningApps.SelectedIndex = 0;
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
        TxtNewAllowedApp.Clear();
    }

    private void AddRunningApp_Click(object sender, RoutedEventArgs e)
    {
        if ((CmbRunningApps.SelectedItem as ComboBoxItem)?.Tag is not string raw) return;
        var name = AppSettings.NormalizeProcName(raw);
        if (!InputSanitizer.IsValidProcessName(name)) return;
        if (!_settings.AllowedProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            _settings.AllowedProcessNames.Add(name);
            _settings.Save();
            LstAllowedApps.ItemsSource = null;
            LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
        }
    }

    private void RemoveAllowedApp_Click(object sender, RoutedEventArgs e)
    {
        if (LstAllowedApps.SelectedItem is not string sel) return;
        _settings.AllowedProcessNames.Remove(sel);
        if (_settings.AllowedProcessNames.Count == 0) _settings.AllowedProcessNames.Add("xournalpp");
        _settings.Save();
        LstAllowedApps.ItemsSource = null;
        LstAllowedApps.ItemsSource = _settings.AllowedProcessNames;
    }

    private async void OpenKeyboard_Click(object sender, RoutedEventArgs e)
        => await _keyboard.OpenFloatingCompactKeyboardAsync();

    // =========================================================================
    // Page 4: About, Updates & Legal
    // =========================================================================
    public async Task TriggerUpdateCheckAsync()
    {
        BtnCheckUpdates.IsEnabled = false;
        BtnInstallUpdate.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "Checking GitHub Releases securely over HTTPS...";

        _latestUpdateCheck = await _updater.CheckForUpdatesAsync();
        UpdateStatusText.Text = _latestUpdateCheck.Message;
        BtnCheckUpdates.IsEnabled = true;

        if (_latestUpdateCheck.UpdateAvailable &&
            (!string.IsNullOrWhiteSpace(_latestUpdateCheck.DownloadUrl) || !string.IsNullOrWhiteSpace(_latestUpdateCheck.InstallerUrl)))
        {
            BtnInstallUpdate.Content = $"Install Verified Update v{_latestUpdateCheck.LatestVersion}";
            BtnInstallUpdate.Visibility = Visibility.Visible;
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await TriggerUpdateCheckAsync();

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdateCheck is null || !_latestUpdateCheck.UpdateAvailable) return;
        BtnInstallUpdate.IsEnabled = false;
        BtnCheckUpdates.IsEnabled = false;

        var progress = new Progress<string>(msg => UpdateStatusText.Text = msg);
        var result = await _updater.DownloadStageAndLaunchUpdaterAsync(_latestUpdateCheck, progress);
        UpdateStatusText.Text = result.Message;

        if (result.Success && result.RequiresRestart)
        {
            await Task.Delay(700);
            AllowClose();
            Application.Current.Shutdown(0);
            return;
        }

        BtnInstallUpdate.IsEnabled = true;
        BtnCheckUpdates.IsEnabled = true;
    }

    private void OpenReleases_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/releases");
    private void OpenRepo_Click(object sender, RoutedEventArgs e) => OpenSafeUrl(AppPaths.GitHubRepoUrl);
    private void OpenLicense_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/LICENSE");
    private void OpenPrivacy_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/PRIVACY.md");
    private void OpenSecurity_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/SECURITY.md");
    private void OpenContributing_Click(object sender, RoutedEventArgs e) => OpenSafeUrl($"{AppPaths.GitHubRepoUrl}/blob/main/CONTRIBUTING.md");

    private static void OpenSafeUrl(string url)
    {
        if (!InputSanitizer.TryValidateTrustedGitHubHttpsUrl(url, out var uri)) return;
        try { Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true }); } catch { }
    }

    // =========================================================================
    // Helpers & Window Close (Minimize to Tray cleanly)
    // =========================================================================
    private static void SelectComboByTag(ComboBox combo, object? tag)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && Equals(item.Tag, tag))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static string FormatKeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        Key.OemPlus => "+",
        Key.OemMinus => "-",
        Key.Return => "Enter",
        Key.Escape => "Esc",
        Key.Prior => "PageUp",
        Key.Next => "PageDown",
        _ => key.ToString()
    };

    protected override void OnClosing(CancelEventArgs e)
    {
        CancelAutoDetectBind();
        if (!_allowRealClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _inputHook.LivePenSnapshotReceived -= OnLiveHidPenSnapshot;
        base.OnClosing(e);
    }
}
