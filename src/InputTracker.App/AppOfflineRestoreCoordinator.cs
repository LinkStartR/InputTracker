using InputTracker.Input;
using InputTracker.Storage;
using System.IO;

namespace InputTracker;

internal enum AppOfflineRestorePhase
{
    Restoring = 0,
    SucceededAwaitExit = 1,
    FailedAwaitExit = 2,
    RecoveryRequired = 3
}

internal sealed record AppOfflineRestoreStatus(
    AppOfflineRestorePhase Phase,
    string Message,
    string? PreRestoreBackupPath,
    bool CaptureConfirmedClosed);

internal interface IAppOfflineRestoreRuntime
{
    ValueTask QuiesceUiAsync();
    void ReleaseSystemEventBridge();
    ValueTask ReleaseCaptureAsync();
    DiagnosticsSnapshot CaptureDiagnostics { get; }
    StorageServiceHealth StorageHealth { get; }
    void StopStorage(long monotonicTimestamp);
    void ReleaseStorageOwner();
    Task<StorageRestoreResult> RestoreOfflineAsync(string relativeBackupPath);
    bool IsRecoveryRequired { get; }
    void PublishStatus(AppOfflineRestoreStatus status);
    void RequestShutdown();
}

internal sealed class AppOfflineRestoreCoordinator(
    IAppOfflineRestoreRuntime runtime,
    Func<long> monotonicTimestamp)
{
    private readonly IAppOfflineRestoreRuntime _runtime = runtime
        ?? throw new ArgumentNullException(nameof(runtime));
    private readonly Func<long> _monotonicTimestamp = monotonicTimestamp
        ?? throw new ArgumentNullException(nameof(monotonicTimestamp));

    public async Task ExecuteAsync(AppStorageDataToolsController.RestoreLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        AppOfflineRestoreRequest request = lease.Consume();
        Exception? firstError = null;
        bool restoreAllowed = true;
        bool captureConfirmedClosed = false;

        async ValueTask RunAsync(Func<ValueTask> action)
        {
            try
            {
                await action();
            }
            catch (Exception error)
            {
                firstError ??= error;
                restoreAllowed = false;
            }
        }

        void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                firstError ??= error;
                restoreAllowed = false;
            }
        }

        try
        {
            await RunAsync(_runtime.QuiesceUiAsync);
            Run(() => _runtime.PublishStatus(new AppOfflineRestoreStatus(
                AppOfflineRestorePhase.Restoring,
                "正在停止记录并关闭数据文件。恢复期间不会记录新的按键。",
                null,
                CaptureConfirmedClosed: false)));
            Run(_runtime.ReleaseSystemEventBridge);
            await RunAsync(_runtime.ReleaseCaptureAsync);
            Run(() =>
            {
                DiagnosticsSnapshot diagnostics = _runtime.CaptureDiagnostics;
                if (diagnostics.IngressOpen || diagnostics.RawInputRegistered)
                {
                    throw new InvalidOperationException(
                        "Raw Input teardown diagnostics remained open; offline restore was refused.");
                }
                captureConfirmedClosed = true;
            });

            StorageServiceHealth? storageBeforeStop = null;
            Run(() => storageBeforeStop = _runtime.StorageHealth);
            if (storageBeforeStop?.State is StorageServiceState.Running or StorageServiceState.Paused)
            {
                Run(() => _runtime.StopStorage(_monotonicTimestamp()));
            }
            else
            {
                firstError ??= new InvalidOperationException(
                    "Storage was not in a stoppable state at the offline restore boundary.");
                restoreAllowed = false;
            }

            Run(() =>
            {
                StorageServiceHealth health = _runtime.StorageHealth;
                if (health.State != StorageServiceState.Stopped || health.AcceptingWrites)
                {
                    throw new InvalidOperationException(
                        "Storage did not reach Stopped with writes rejected; offline restore was refused.");
                }
            });
            Run(_runtime.ReleaseStorageOwner);

            if (restoreAllowed)
            {
                try
                {
                    StorageRestoreResult result = await _runtime.RestoreOfflineAsync(request.RelativePath);
                    Run(() => _runtime.PublishStatus(new AppOfflineRestoreStatus(
                        AppOfflineRestorePhase.SucceededAwaitExit,
                        "备份已恢复。InputTracker 即将退出，请重新打开应用查看数据。",
                        result.PreRestoreBackup.Path,
                        CaptureConfirmedClosed: true)));
                }
                catch (Exception error)
                {
                    firstError ??= error;
                    bool recoveryRequired;
                    try { recoveryRequired = _runtime.IsRecoveryRequired; }
                    catch { recoveryRequired = true; }
                    Run(() => _runtime.PublishStatus(new AppOfflineRestoreStatus(
                        recoveryRequired
                            ? AppOfflineRestorePhase.RecoveryRequired
                            : AppOfflineRestorePhase.FailedAwaitExit,
                        recoveryRequired
                            ? $"恢复中断。下次启动时，应用会先尝试修复未完成的恢复操作。{error.Message}"
                            : $"恢复失败。应用将退出，本次不会继续记录。{error.Message}",
                        null,
                        CaptureConfirmedClosed: true)));
                }
            }
            else
            {
                Run(() => _runtime.PublishStatus(new AppOfflineRestoreStatus(
                    AppOfflineRestorePhase.FailedAwaitExit,
                    $"无法完成恢复准备，尚未开始替换数据。应用将退出。{firstError?.Message}",
                    null,
                    captureConfirmedClosed)));
            }
        }
        finally
        {
            _runtime.RequestShutdown();
        }
    }
}

internal static class AppOfflineRestoreOwnership
{
    public static T? Take<T>(ref T? owner) where T : class =>
        Interlocked.Exchange(ref owner, null);
}

internal sealed class AppOfflineRestoreLifecycleGate
{
    private int _restoreActive;
    private int _shutdownRequested;

    public bool TryBeginRestore() => Interlocked.Exchange(ref _restoreActive, 1) == 0;
    public bool RestoreActive => Volatile.Read(ref _restoreActive) != 0;
    public bool AllowsNormalExitResourceCleanup => !RestoreActive;
    public bool TryRequestShutdown() => Interlocked.Exchange(ref _shutdownRequested, 1) == 0;
}

internal static class AppOfflineRestorePaths
{
    public static string GetJournalPath(string programDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(programDirectory);
        return Path.Combine(Path.GetFullPath(programDirectory), "data", "restore-journal.json");
    }
}
