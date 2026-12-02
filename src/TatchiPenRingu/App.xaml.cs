using System.Windows;
using TatchiPenRingu.Core;
using TatchiPenRingu.Input;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;
using TatchiPenRingu.Services;
using TatchiPenRingu.UI;

namespace TatchiPenRingu;

public partial class App : Application
{
    static App()
    {
        try
        {
            // Enforce true Per-Monitor DPI v2 BEFORE any WPF/Win32 window is created (0 WFO0003 warnings!)
            Win32.SetProcessDpiAwarenessContext(Win32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        }
        catch { }
    }
    private SingleInstanceGuard? _instanceGuard;
    private AppSettings? _settings;
    private List<RingMainItem> _ringLayout = [];
    private InputHookService? _inputHook;
    private XournalBridgeService? _bridge;
    private TouchKeyboardService? _touchKeyboard;
    private ClipboardService? _clipboard;
    private AppLauncherService? _appLauncher;
    private GeminiHelperService? _geminiHelper;
    private ScrollZoomLockService? _scrollLock;
    private AutoUpdateService? _updater;
    private ActionRingWindow? _ringWindow;
    private MainWindow? _mainWindow;
    private DemoCanvasWindow? _demoCanvas;
    private TrayIconService? _trayIcon;

    private IntPtr _targetForegroundHwnd;
    private bool _isPrimaryInstance;
    private XournalSetupResult? _setupResult;
    private int _triggerCount;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.Equals("--healthcheck", StringComparison.OrdinalIgnoreCase)))
        {
            Shutdown(RunHealthcheck());
            return;
        }

        _instanceGuard = new SingleInstanceGuard();
        if (!_instanceGuard.TryAcquire())
        {
            SingleInstanceGuard.SignalExistingInstance("SHOW_SETTINGS");
            Shutdown(0);
            return;
        }
        _isPrimaryInstance = true;

        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            AppLogger.Error("Unhandled domain exception", ex.ExceptionObject as Exception);
            EmergencyCleanup();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => EmergencyCleanup();
        DispatcherUnhandledException += (_, ex) =>
        {
            AppLogger.Error("Unhandled dispatcher exception", ex.Exception);
            _ringWindow?.HideRing("exception_failsafe", immediate: true);
            _inputHook?.ResetState();
            KeyboardSender.ReleaseAllHeldModifiers();
            ex.Handled = true;
        };

        AppPaths.EnsureDirectories();
        bool isFirstRun = !System.IO.File.Exists(AppPaths.SettingsFile);
        _settings = AppSettings.Load();

        // Two-way Windows Startup sync (Run + Explorer\StartupApproved\Run)
        bool windowsStartupEnabled = StartupManager.IsEnabled();
        if (isFirstRun)
        {
            _settings.StartWithWindows = windowsStartupEnabled;
            _settings.Save();
        }
        else if (windowsStartupEnabled)
        {
            _settings.StartWithWindows = true;
            StartupManager.SetEnabled(true);
        }
        else if (_settings.StartWithWindows)
        {
            // User disabled TatchiPen Ringu in Windows Settings / Task Manager — honor that choice!
            _settings.StartWithWindows = false;
            _settings.Save();
        }

        _ringLayout = RingLayoutStore.Load();
        AppLogger.Info($"{AppPaths.AppDisplayName} v{AppPaths.CurrentVersion} starting (args={string.Join(' ', e.Args)})");

        _setupResult = XournalConfigManager.EnsureBridgeInstalledAndEnabled();

        _bridge = new XournalBridgeService();
        _touchKeyboard = new TouchKeyboardService();
        _clipboard = new ClipboardService();
        _appLauncher = new AppLauncherService();
        _geminiHelper = new GeminiHelperService();
        _updater = new AutoUpdateService();

        _inputHook = new InputHookService(Dispatcher, _settings);
        _scrollLock = new ScrollZoomLockService(_settings, _inputHook, Dispatcher, _bridge);
        await _scrollLock.InitializeAsync();

        _ringWindow = new ActionRingWindow(_settings, _ringLayout);
        _ringWindow.ActionSelected += OnRingActionSelected;
        _ringWindow.NativePenPointerObserved += (sx, sy, ts) => _inputHook?.RecordNativePenScreenPosition(sx, sy, ts);
        _ringWindow.RingDismissed += reason =>
        {
            if (_inputHook is not null)
            {
                _inputHook.IsRingVisible = false;
                _inputHook.ResetState();
            }
            AppLogger.Info($"Ring dismissed ({reason})");
        };

        _trayIcon = new TrayIconService(_settings.WheelAccentColorHex, _settings.IsEffectiveAppLightTheme());
        _trayIcon.OpenSettingsRequested += () => ShowMainWindow(tabIndex: 0);
        _trayIcon.OpenDemoCanvasRequested += OpenDemoCanvas;
        _trayIcon.OpenTesterRequested += () => ShowMainWindow(tabIndex: 1);
        _trayIcon.OpenEditorRequested += () => ShowMainWindow(tabIndex: 2);
        _trayIcon.TestRingRequested += ShowTestRingAtCursor;
        _trayIcon.ToggleScrollLockRequested += async () =>
        {
            if (_scrollLock is null || _settings is null) return;
            bool locked = await _scrollLock.ToggleAsync(_targetForegroundHwnd);
            _trayIcon.UpdateState(locked, _settings.TriggersEnabled);
            _ = _mainWindow?.Dispatcher.BeginInvoke(() => _mainWindow.RefreshOverviewStatus());
        };
        _trayIcon.OpenKeyboardRequested += async () =>
        {
            if (_touchKeyboard is not null) await _touchKeyboard.OpenFloatingCompactKeyboardAsync(_targetForegroundHwnd);
        };
        _trayIcon.ToggleTriggersRequested += () =>
        {
            if (_settings is null || _scrollLock is null) return;
            _settings.TriggersEnabled = !_settings.TriggersEnabled;
            _settings.Save();
            _trayIcon.UpdateState(_scrollLock.IsLocked, _settings.TriggersEnabled);
            _mainWindow?.RefreshAllUi();
        };
        _trayIcon.CheckUpdatesRequested += async () =>
        {
            ShowMainWindow(tabIndex: 4);
            if (_mainWindow is not null) await _mainWindow.TriggerUpdateCheckAsync();
        };
        _trayIcon.ExitRequested += () =>
        {
            _mainWindow?.AllowClose();
            Shutdown(0);
        };

        _bridge.StateUpdated += st =>
        {
            // Keep ruler-aware Touch Lock and live wheel active-state badges synced in real time!
            _scrollLock?.UpdateXournalState(st);
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_ringWindow is not null && _ringWindow.IsRingOpen && !IsDemoTargetActive())
                    _ringWindow.UpdateLiveState(st, _scrollLock?.IsLocked ?? false);
                _mainWindow?.RefreshOverviewStatus();
            });
        };

        _scrollLock.LockStateChanged += locked =>
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                _trayIcon?.UpdateState(locked, _settings.TriggersEnabled);
                if (!IsDemoTargetActive())
                    _ringWindow?.UpdateLiveState(_bridge.LastState, locked);
                _mainWindow?.RefreshOverviewStatus();
            });
        };

        _inputHook.RingTriggerRequested += OnRingTriggerRequested;
        _inputHook.EmergencyDismissRequested += reason =>
        {
            bool immediate = reason.StartsWith("power_", StringComparison.Ordinal) || reason.StartsWith("session_", StringComparison.Ordinal);
            _ringWindow?.HideRing(reason, immediate);
            if (immediate) _scrollLock?.EmergencyUnlockSync(reason);
        };
        _inputHook.ForegroundWindowChanged += async hwnd =>
        {
            if (_scrollLock is not null)
            {
                await _scrollLock.OnForegroundChangedAsync(hwnd);
            }
        };
        _inputHook.PenHoverMovedWhileRingOpen += (sx, sy, _) =>
        {
            _ringWindow?.UpdateFromHidPenHover(sx, sy);
        };

        _instanceGuard.MessageReceived += msg =>
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (msg == "SHOW_SETTINGS") ShowMainWindow(0);
                else if (msg == "SHOW_TESTER") ShowMainWindow(1);
                else if (msg == "SHOW_STYLE") ShowMainWindow(0);
                else if (msg == "SHOW_EDITOR") ShowMainWindow(2);
                else if (msg == "SHOW_DEMO") OpenDemoCanvas();
                else if (msg == "SHOW_RING") ShowTestRingAtCursor();
            });
        };

        _inputHook.Start();
        _trayIcon.UpdateState(_scrollLock.IsLocked, _settings.TriggersEnabled);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized) ShowMainWindow(0);

        if (e.Args.Any(a => a.Equals("--show-ring", StringComparison.OrdinalIgnoreCase)))
        {
            ShowTestRingAtCursor();
        }

        if (_settings.AutoCheckUpdatesOnStartup)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(8));
                var check = await _updater.CheckForUpdatesAsync();
                if (_settings is not null && UpdateNotificationWindow.ShouldShowPopup(_settings, check))
                {
                    _ = Dispatcher.BeginInvoke(() => ShowQuietUpdatePopup(check));
                }
            });
        }
    }

    private void ShowQuietUpdatePopup(UpdateCheckResult check)
    {
        if (_settings is null) return;
        var popup = new UpdateNotificationWindow(_settings, check);
        popup.ChoiceSelected += async (choice, res) =>
        {
            if (choice == UpdatePopupChoice.UpdateNow)
            {
                ShowMainWindow(tabIndex: 4);
                if (_mainWindow is not null)
                    await _mainWindow.TriggerUpdateCheckAsync();
            }
            else if (choice == UpdatePopupChoice.IgnoreVersion)
            {
                _settings.IgnoredUpdateVersion = res.LatestVersion;
                _settings.Save();
            }
            else if (choice == UpdatePopupChoice.DontShowAgain)
            {
                _settings.SuppressUpdatePopups = true;
                _settings.Save();
                _mainWindow?.RefreshAllUi();
            }
        };
        popup.Show();
    }

    private bool IsDemoTargetActive()
        => _demoCanvas is not null && _demoCanvas.IsVisible &&
           (_targetForegroundHwnd == _demoCanvas.Hwnd || Win32.GetForegroundWindow() == _demoCanvas.Hwnd);

    private void OpenDemoCanvas()
    {
        if (_settings is null || _inputHook is null) return;

        if (_demoCanvas is not null && _demoCanvas.IsLoaded)
        {
            _demoCanvas.ApplyTheme();
            if (!_demoCanvas.IsVisible) _demoCanvas.Show();
            _demoCanvas.Activate();
            return;
        }

        _demoCanvas = new DemoCanvasWindow(_settings);
        if (_mainWindow is not null && _mainWindow.IsVisible)
            _demoCanvas.Owner = _mainWindow;

        _demoCanvas.OpenDemoWheelRequested += (sx, sy) =>
        {
            if (_demoCanvas is not null)
                OnRingTriggerRequested(sx, sy, _demoCanvas.Hwnd, "demo_canvas_button");
        };
        _demoCanvas.Closed += (_, _) =>
        {
            if (_inputHook is not null) _inputHook.DemoCanvasHwnd = IntPtr.Zero;
            _demoCanvas = null;
        };

        _demoCanvas.Show();
        _demoCanvas.Activate();
        _inputHook.DemoCanvasHwnd = _demoCanvas.Hwnd;
    }

    private void OnRingTriggerRequested(int screenX, int screenY, IntPtr fgHwnd, string reason)
    {
        if (_ringWindow is null || _inputHook is null || _bridge is null || _scrollLock is null)
            return;

        _targetForegroundHwnd = fgHwnd;
        _inputHook.IsRingVisible = true;

        bool isDemo = _demoCanvas is not null && _demoCanvas.IsVisible && fgHwnd == _demoCanvas.Hwnd;
        var state = isDemo ? _demoCanvas!.DemoState : _bridge.LastState;
        bool locked = isDemo ? _demoCanvas!.DemoTouchLocked : _scrollLock.IsLocked;

        _ringWindow.ShowAtScreenPoint(screenX, screenY, state, locked);
        _inputHook.RingOverlayHwnd = _ringWindow.Hwnd;
        _triggerCount++;
        _mainWindow?.RecordTrigger();
        bool isXournal = Win32.IsXournalWindow(fgHwnd);
        if (isXournal && !isDemo)
        {
            // Non-blocking background state sync so ON badges (Fill, Setsquare, Compass, Shape Rec, Line Style)
            // reflect even changes the user clicked directly on Xournal++'s own toolbar!
            _ = Task.Run(() => _bridge.SyncStateAsync(fgHwnd));
        }
        AppLogger.Info($"Ring opened (reason={reason}, demo={isDemo}, xournalTarget={isXournal})");
    }

    private void ShowTestRingAtCursor()
    {
        Win32.GetCursorPos(out var pt);
        var fg = Win32.GetForegroundWindow();
        OnRingTriggerRequested(pt.X, pt.Y, fg, "manual_test");
    }

    private MainWindow EnsureMainWindow()
    {
        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow(_settings!, _ringLayout, _inputHook!, _bridge!, _scrollLock!, _touchKeyboard!, _updater!);
            if (_setupResult is not null) _mainWindow.SetSetupSummary(_setupResult);
            for (int i = 0; i < _triggerCount; i++) _mainWindow.RecordTrigger();
            _mainWindow.OpenDemoCanvasRequested += OpenDemoCanvas;
            _mainWindow.SettingsChanged += () =>
            {
                if (_settings is null || _scrollLock is null) return;
                _trayIcon?.UpdateAccentAndTheme(_settings.WheelAccentColorHex, _settings.IsEffectiveAppLightTheme());
                _trayIcon?.UpdateState(_scrollLock.IsLocked, _settings.TriggersEnabled);
                _demoCanvas?.ApplyTheme();
            };
            _mainWindow.LayoutSaved += newItems =>
            {
                _ringLayout = newItems;
                _ringWindow?.UpdateItems(_ringLayout);
                AppLogger.Info($"Ring layout updated in memory ({_ringLayout.Count} slices).");
            };
        }
        return _mainWindow;
    }

    private void ShowMainWindow(int tabIndex)
    {
        var win = EnsureMainWindow();
        win.SelectTab(tabIndex);
        win.RefreshAllUi();
        if (!win.IsVisible) win.Show();
        if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
        win.Activate();
    }

    private async void OnRingActionSelected(RingAction action, string label)
    {
        if (_bridge is null || _touchKeyboard is null || _clipboard is null || _appLauncher is null || _geminiHelper is null || _scrollLock is null || _settings is null)
            return;

        // Route Demo Canvas wheel selections cleanly into the interactive Demo Canvas!
        if (_demoCanvas is not null && _demoCanvas.IsVisible && _targetForegroundHwnd == _demoCanvas.Hwnd)
        {
            _demoCanvas.ApplySimulatedAction(action, label);
            if (action.KeepWheelOpen)
                _ringWindow?.UpdateLiveState(_demoCanvas.DemoState, _demoCanvas.DemoTouchLocked);
            return;
        }

        // Wait briefly after pointer-up so stylus release settles cleanly before dispatching shortcuts or Shell UI
        await Task.Delay(action.KeepWheelOpen ? 20 : 35);

        try
        {
            switch (action.Kind)
            {
                case RingActionKind.XournalCommand:
                    await _bridge.ExecuteCommandAsync(_targetForegroundHwnd, action.Command, action.Arg1, action.Arg2);
                    if (action.KeepWheelOpen)
                        _ = Dispatcher.BeginInvoke(() => _ringWindow?.UpdateLiveState(_bridge.LastState, _scrollLock.IsLocked));
                    break;

                case RingActionKind.CustomShortcut:
                    await _bridge.ExecuteCustomShortcutAsync(_targetForegroundHwnd, action.Shortcut);
                    break;

                case RingActionKind.OpenUrlOrApp:
                    await _appLauncher.OpenUrlOrAppAsync(action.UrlOrApp, action.WindowMatch);
                    break;

                case RingActionKind.GeminiHomeworkHelper:
                    await _geminiHelper.RunHomeworkHelperAsync(
                        _targetForegroundHwnd,
                        action,
                        _bridge,
                        configuredAutoSaveFolder: _settings.ResolveGeminiAutoSaveFolder(),
                        configuredPdfExportFolder: _settings.ResolveGeminiPdfExportFolder(),
                        overrideStartNewChat: action.GeminiStartNewChat && _settings.GeminiStartNewChat,
                        overrideNewChatShortcut: string.IsNullOrWhiteSpace(action.GeminiNewChatShortcut)
                            ? _settings.GeminiNewChatShortcut
                            : action.GeminiNewChatShortcut);
                    break;

                case RingActionKind.ToggleScrollZoomLock:
                    // Silent, zero-black-screen, zero-balloon-spam Touch Lock toggle!
                    await _scrollLock.ToggleAsync(_targetForegroundHwnd);
                    break;

                case RingActionKind.OpenCompactKeyboard:
                    await _touchKeyboard.OpenFloatingCompactKeyboardAsync(_targetForegroundHwnd);
                    break;

                case RingActionKind.OpenClipboardHistory:
                    await _clipboard.OpenClipboardHistoryAsync(_targetForegroundHwnd);
                    break;

                case RingActionKind.TextToolWithOptionalKeyboard:
                    await _bridge.ExecuteCommandAsync(_targetForegroundHwnd, action.Command, action.Arg1, action.Arg2);
                    if (action.ForceCompactKeyboard || _settings.AutoOpenCompactKeyboardOnText)
                    {
                        await Task.Delay(55);
                        await _touchKeyboard.OpenFloatingCompactKeyboardAsync(_targetForegroundHwnd);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Ring action '{label}' failed", ex);
        }
        finally
        {
            KeyboardSender.ReleaseAllHeldModifiers();
            _ = _mainWindow?.Dispatcher.BeginInvoke(() => _mainWindow.RefreshOverviewStatus());
        }
    }

    private static int RunHealthcheck()
    {
        try
        {
            AppPaths.EnsureDirectories();
            var items = DefaultRingLayout.CreateDefaultItems();
            if (items.Count < 8) return 2;
            var engine = new StylusTriggerEngine();
            if (!engine.IsIdle) return 3;
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private void OnSystemUserPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color)
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_settings is not null)
                    _trayIcon?.UpdateAccentAndTheme(_settings.WheelAccentColorHex, _settings.IsEffectiveAppLightTheme());
                _mainWindow?.RefreshForSystemThemeChange();
                _demoCanvas?.ApplyTheme();
            });
        }
    }

    private void EmergencyCleanup()
    {
        try { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged; } catch { }
        try { _scrollLock?.EmergencyUnlockSync("exit_cleanup"); } catch { }
        try { _inputHook?.Dispose(); } catch { }
        try { KeyboardSender.ReleaseAllHeldModifiers(); } catch { }
        try { _trayIcon?.Dispose(); } catch { }
        try { _instanceGuard?.Dispose(); } catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_isPrimaryInstance)
        {
            AppLogger.Info($"{AppPaths.AppDisplayName} exiting cleanly...");
            _mainWindow?.AllowClose();
            EmergencyCleanup();
        }
        base.OnExit(e);
    }
}
