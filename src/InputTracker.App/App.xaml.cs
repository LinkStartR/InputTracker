using System.Windows;
using System.IO;
using System.Diagnostics;
using InputTracker.Input;
using InputTracker.Input.Win32;
using InputTracker.Storage;

namespace InputTracker;

public partial class App : System.Windows.Application, IAppOfflineRestoreRuntime
{
    private SingleInstanceGuard? _singleInstance;
    private TrayIconController? _trayIcon;
    private InputCaptureService? _capture;
    private CollectionController? _collection;
    private StorageService? _storage;
    private AppStorageCoordinator? _storageCoordinator;
    private PortableSystemEventBridge? _systemEvents;
    private AppStorageDataToolsController? _dataTools;
    private StorageLayout? _storageLayout;
    private PortableSettingsStore? _settings;
    private bool _disposeStorageOnExit = true;
    private InputCaptureService? _releasedCaptureForRestore;
    private readonly AppOfflineRestoreLifecycleGate _offlineRestoreLifecycle = new();
    private readonly AppExitSequence _explicitExit = new();
    private Exception? _explicitExitCleanupError;
    private bool _restartRequested;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool selfCheck = e.Args.Contains("--self-check", StringComparer.OrdinalIgnoreCase);
        bool holdSmoke = e.Args.Contains("--hold-smoke", StringComparer.OrdinalIgnoreCase);
        bool startup = e.Args.Contains(StartupShortcutManager.StartupArgument, StringComparer.OrdinalIgnoreCase);
        bool nonInteractive = selfCheck || holdSmoke || startup;

        _singleInstance = SingleInstanceGuard.TryAcquireForExecutable();
        if (!_singleInstance.IsPrimary)
        {
            if (!nonInteractive)
            {
                System.Windows.MessageBox.Show(
                    "InputTracker 已在运行。请从任务栏的通知区域打开。",
                    "InputTracker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            Shutdown(2);
            return;
        }

        DirectoryProbeResult directory = ProgramDirectoryProbe.Check(AppContext.BaseDirectory);
        if (selfCheck)
        {
            Shutdown(directory.IsWritable ? 0 : 3);
            return;
        }

        if (holdSmoke)
        {
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Shutdown(0);
            return;
        }

        using Process process = Process.GetCurrentProcess();
        bool boosted = startup && TryChangePriority(process, ProcessPriorityClass.Normal, ProcessPriorityClass.AboveNormal);
        try
        {
            await StartApplicationAsync(directory, startup);
        }
        finally
        {
            if (boosted) TryChangePriority(process, ProcessPriorityClass.AboveNormal, ProcessPriorityClass.Normal);
        }
    }

    private static bool TryChangePriority(Process process, ProcessPriorityClass expected, ProcessPriorityClass desired)
    {
        try
        {
            process.Refresh();
            if (process.PriorityClass != expected) return false;
            process.PriorityClass = desired;
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private async Task StartApplicationAsync(DirectoryProbeResult directory, bool background)
    {
        bool collectionConsentGranted = false;
        string? consentError = null;
        if (directory.IsWritable)
        {
            try
            {
                _settings = new PortableSettingsStore(AppContext.BaseDirectory);
                collectionConsentGranted = background
                    ? _settings.Load().CollectionConsentGranted
                    : FirstRunConsent.EnsureGranted(_settings, new WpfPortableConsentPrompt());
            }
            catch (Exception error)
            {
                consentError = error.Message;
            }
        }

        if (background && !collectionConsentGranted)
        {
            Shutdown(3);
            return;
        }

        string? storageStartupError = null;
        DashboardViewModel? dashboard = null;
        bool gamepadAutoStart = false;
        bool gamepadAutoDetect = false;
        if (directory.IsWritable && collectionConsentGranted)
        {
            try
            {
                _storageLayout = StorageLayout.Create(AppContext.BaseDirectory);
                _storage = StorageService.Open(_storageLayout);
                Guid calibrationSession = Guid.NewGuid();
                _storage.Start(TimeCalibrationSegment.Capture(calibrationSession, SystemStorageClock.Instance));
                PortableSettings gamepadSettings = _settings!.Load();
                IReadOnlyList<StorageDeviceInfo> knownDevices = _storage.ListDevices();
                gamepadAutoDetect = GamepadStartupPolicy.ShouldAutoDetect(
                    gamepadSettings, knownDevices, _storage.GetGamepadConfiguration);
                _storageCoordinator = new AppStorageCoordinator(
                    new StorageServiceWriter(_storage), calibrationSession, _settings,
                    mouseActivityEnabled: gamepadSettings.MouseActivityConsentGranted);
                gamepadAutoStart = GamepadStartupPolicy.ShouldAutoStart(
                    gamepadSettings, knownDevices, _storage.GetGamepadConfiguration);
                _storageCoordinator.InitializeGamepadCapture(gamepadAutoStart);
                _storageCoordinator.EnsureReady();
                _capture = new InputCaptureService(
                    _storageCoordinator,
                    options: null,
                    RawInputHostFactory.Instance,
                    new RawDeviceInfoProvider(),
                    _storageCoordinator);
                dashboard = new DashboardViewModel(new StorageDashboardDataSource(_storage));
            }
            catch (Exception error)
            {
                storageStartupError = error.Message;
                _storage?.Dispose();
                _storage = null;
            }
        }

        IInputCaptureControl? collectionControl = _capture is not null && _storageCoordinator is not null
            ? new PersistingCaptureControl(_capture, _storageCoordinator)
            : null;
        _collection = new CollectionController(
            directory,
            collectionControl,
            storageStartupError,
            collectionConsentGranted,
            consentError);
        string executablePath = Environment.ProcessPath
            ?? Path.Combine(AppContext.BaseDirectory, "InputTracker.exe");
        StartupShortcutManager? startup = CreateStartupShortcutManager(executablePath);
        _dataTools = _storage is not null && collectionControl is not null
            ? new AppStorageDataToolsController(
                new StorageServiceDataTools(_storage),
                collectionControl,
                directory.DirectoryPath)
            : null;
        var window = new MainWindow(
            _collection, directory, dashboard, startup, _dataTools,
            _storageCoordinator, _capture, _storage, _settings);

        _trayIcon = new TrayIconController(
            _collection,
            showWindow: () => ShowWindow(window),
            exitApplication: () => TryExplicitExit(window));

        window.MinimizeToTrayRequested += (_, _) => window.Hide();
        _collection.RestartRequested += () => TryExplicitExit(window, restart: true);
        window.ExitRequested += (_, _) => TryExplicitExit(window);
        window.OfflineRestoreRequested += async (_, request) =>
        {
            if (!_offlineRestoreLifecycle.TryBeginRestore())
            {
                return;
            }

            var coordinator = new AppOfflineRestoreCoordinator(this, Stopwatch.GetTimestamp);
            await coordinator.ExecuteAsync(request.Lease);
        };
        MainWindow = window;
        if (!background) window.Show();

        if (_capture is not null)
        {
            try
            {
                try
                {
                    _systemEvents = new PortableSystemEventBridge(
                        window,
                        new PortablePauseController(collectionControl!),
                        (operation, error) => window.Dispatcher.BeginInvoke(
                            () => _collection.HandleCaptureControlException(operation, error)));
                    _collection.SetUserPausedAsync = _systemEvents.SetUserPausedAsync;
                }
                catch (Exception error)
                {
                    _collection.HandlePreCaptureStartException("设置锁屏自动暂停", error);
                    return;
                }

                if (gamepadAutoStart || gamepadAutoDetect)
                    await _capture.SetGamepadCaptureEnabledAsync(true);
                await _capture.StartAsync();
            }
            catch (Exception error)
            {
                _collection.HandleCaptureControlException("开始记录", error);
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        bool normalResourceCleanup = _offlineRestoreLifecycle.AllowsNormalExitResourceCleanup;
        try
        {
            Func<Task>? stopCapture = !normalResourceCleanup || (_capture is null && _systemEvents is null)
                ? null
                : () => StopCaptureAndSystemEventsAsync(_capture, _systemEvents);
            if (_explicitExitCleanupError is Exception cleanupError)
            {
                stopCapture = () => Task.FromException(cleanupError);
            }

            AppShutdown.Run(
                stopCapture,
                normalResourceCleanup && _disposeStorageOnExit ? _storage : null,
                _collection,
                _trayIcon,
                _singleInstance);

            // The previous writer and the single-instance mutex must both be released first.
            if (_restartRequested && normalResourceCleanup && Environment.ProcessPath is string path)
            {
                try
                {
                    using var next = Process.Start(new ProcessStartInfo(path)
                    {
                        WorkingDirectory = AppContext.BaseDirectory,
                        UseShellExecute = false
                    });
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    System.Windows.MessageBox.Show("请手动打开 InputTracker。", "重启失败");
                }
            }
        }
        finally
        {
            UiThemeController.StopFollowingSystem();
            base.OnExit(e);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (e.Cancel)
        {
            return;
        }

        if (MainWindow is MainWindow window)
        {
            if (_offlineRestoreLifecycle.RestoreActive)
            {
                window.PrepareForOfflineRestore();
                window.PrepareForSessionEnding();
                if (_offlineRestoreLifecycle.TryRequestShutdown()) Shutdown(0);
                return;
            }
            _disposeStorageOnExit = _dataTools?.BeginSessionEnding(TimeSpan.FromSeconds(2)) ?? true;
            window.PrepareForSessionEnding();
        }

        Shutdown(0);
    }

    private static void ShowWindow(Window window)
    {
        if (window.Dispatcher.HasShutdownStarted
            || window.Dispatcher.HasShutdownFinished)
        {
            return;
        }

        window.Show();
        window.WindowState = WindowState.Normal;
        window.Activate();
    }

    private bool TryExplicitExit(MainWindow window, bool restart = false)
    {
        InputCaptureService? capture = null;
        PortableSystemEventBridge? systemEvents = null;
        return _explicitExit.TryBegin(
            acquireExit: () =>
            {
                if (_dataTools is null || _dataTools.TryBeginExplicitExit()) return true;
                window.ShowDataToolExitBlocked();
                return false;
            },
            prepareUi: () =>
            {
                window.PrepareForExplicitExit();
                capture = _capture;
                _capture = null;
                systemEvents = _systemEvents;
                _systemEvents = null;
                _trayIcon?.PrepareForApplicationExit();
                window.Hide();
            },
            cleanupAsync: () => PrepareExplicitExitResourcesAsync(capture, systemEvents),
            finish: error =>
            {
                _restartRequested = restart && error is null;
                _explicitExitCleanupError = error;
                Shutdown(0);
            });
    }

    private static async Task PrepareExplicitExitResourcesAsync(
        InputCaptureService? capture,
        PortableSystemEventBridge? systemEvents)
    {
        try
        {
            await StopCaptureAndSystemEventsAsync(capture, systemEvents);
        }
        catch (Exception error)
        {
            throw new AggregateException("InputTracker pre-shutdown cleanup failed.", error);
        }
    }

    private static StartupShortcutManager? CreateStartupShortcutManager(string executablePath)
    {
        string startupDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        return string.IsNullOrWhiteSpace(startupDirectory)
            ? null
            : new StartupShortcutManager(executablePath, startupDirectory);
    }

    private static async Task StopCaptureAndSystemEventsAsync(
        InputCaptureService? capture,
        PortableSystemEventBridge? systemEvents)
    {
        Exception? first = null;
        try
        {
            systemEvents?.Dispose();
        }
        catch (Exception error)
        {
            first = error;
        }

        try
        {
            if (capture is not null) await capture.DisposeAsync();
        }
        catch (Exception error)
        {
            first ??= error;
        }

        if (first is not null)
        {
            throw new AggregateException(
                "System lifecycle notification and capture cleanup completed with a failure.", first);
        }
    }

    async ValueTask IAppOfflineRestoreRuntime.QuiesceUiAsync()
    {
        if (MainWindow is not MainWindow window)
            throw new InvalidOperationException("Offline restore requires the active MainWindow lifecycle owner.");
        window.PrepareForOfflineRestore();
        await Task.CompletedTask;
    }

    void IAppOfflineRestoreRuntime.ReleaseSystemEventBridge()
    {
        PortableSystemEventBridge owner = AppOfflineRestoreOwnership.Take(ref _systemEvents)
            ?? throw new InvalidOperationException("System event bridge ownership was unavailable during offline restore.");
        owner.Dispose();
    }

    async ValueTask IAppOfflineRestoreRuntime.ReleaseCaptureAsync()
    {
        InputCaptureService owner = AppOfflineRestoreOwnership.Take(ref _capture)
            ?? throw new InvalidOperationException("Capture ownership was unavailable during offline restore.");
        _releasedCaptureForRestore = owner;
        await owner.DisposeAsync();
    }

    DiagnosticsSnapshot IAppOfflineRestoreRuntime.CaptureDiagnostics =>
        _releasedCaptureForRestore?.Diagnostics
        ?? throw new InvalidOperationException("Capture diagnostics were unavailable after owner release.");

    StorageServiceHealth IAppOfflineRestoreRuntime.StorageHealth =>
        _storage?.Health
        ?? throw new InvalidOperationException("Storage ownership was unavailable during offline restore.");

    void IAppOfflineRestoreRuntime.StopStorage(long monotonicTimestamp)
    {
        StorageService owner = _storage
            ?? throw new InvalidOperationException("Storage ownership was unavailable during offline restore stop.");
        owner.Stop(monotonicTimestamp);
    }

    void IAppOfflineRestoreRuntime.ReleaseStorageOwner()
    {
        StorageService owner = AppOfflineRestoreOwnership.Take(ref _storage)
            ?? throw new InvalidOperationException("Storage ownership was unavailable during offline restore disposal.");
        _storageCoordinator = null;
        _dataTools = null;
        _disposeStorageOnExit = false;
        owner.Dispose();
    }

    Task<StorageRestoreResult> IAppOfflineRestoreRuntime.RestoreOfflineAsync(string relativeBackupPath)
    {
        StorageLayout layout = _storageLayout
            ?? throw new InvalidOperationException("The startup Storage layout is unavailable for offline restore.");
        return Task.Run(() => StorageOfflineRestore.RestoreOffline(layout, relativeBackupPath));
    }

    bool IAppOfflineRestoreRuntime.IsRecoveryRequired =>
        File.Exists(AppOfflineRestorePaths.GetJournalPath(AppContext.BaseDirectory));

    void IAppOfflineRestoreRuntime.PublishStatus(AppOfflineRestoreStatus status)
    {
        _collection?.HandleOfflineRestoreStatus(status);
        if (MainWindow is MainWindow window) window.ShowOfflineRestoreStatus(status);
    }

    void IAppOfflineRestoreRuntime.RequestShutdown()
    {
        if (!_offlineRestoreLifecycle.TryRequestShutdown()) return;
        if (MainWindow is MainWindow window) window.PrepareForExplicitExit();
        Shutdown(0);
    }
}
