using InputTracker.Input;
using InputTracker.Storage;
using System.IO;

namespace InputTracker;

internal interface IAppStorageDataTools
{
    StorageServiceHealth Health { get; }
    StorageExportArtifact ExportKeyboardCsv(StorageKeyboardPeriodResult period, string relativePath);
    StorageExportArtifact ExportKeyboardHeatmapPng(
        StorageKeyboardPeriodResult period, string relativePath, int width, int height);
    StorageBackupArtifact CreateBackup(string relativePath);
    Task<StorageDeletionPreview> PreviewDeletionAsync(
        Guid deviceId, StorageUtcRange range, CancellationToken token);
    StorageDeletionResult ExecuteDeletion(
        StorageDeletionPreview preview, string confirmationToken, string preDeletionBackupRelativePath);
    Task<StorageDeletionBatchPreview> PreviewDeletionBatchAsync(
        Guid keyboardDeviceId, Guid mouseDeviceId, StorageUtcRange range, CancellationToken token) =>
        throw new NotSupportedException("Combined deletion is not implemented by this storage adapter.");
    StorageDeletionBatchResult ExecuteDeletionBatch(
        StorageDeletionBatchPreview preview, string confirmationToken, string preDeletionBackupRelativePath) =>
        throw new NotSupportedException("Combined deletion is not implemented by this storage adapter.");
    IReadOnlyList<StorageDeviceInfo> ListDevices();
}

internal sealed class StorageServiceDataTools(StorageService service) : IAppStorageDataTools
{
    public StorageServiceHealth Health => service.Health;
    public StorageExportArtifact ExportKeyboardCsv(StorageKeyboardPeriodResult period, string relativePath) =>
        service.ExportKeyboardCsv(period, relativePath);
    public StorageExportArtifact ExportKeyboardHeatmapPng(
        StorageKeyboardPeriodResult period, string relativePath, int width, int height) =>
        service.ExportKeyboardHeatmapPng(period, relativePath, width, height);
    public StorageBackupArtifact CreateBackup(string relativePath) => service.CreateBackup(relativePath);
    public Task<StorageDeletionPreview> PreviewDeletionAsync(
        Guid deviceId, StorageUtcRange range, CancellationToken token) =>
        service.PreviewDeletionAsync(deviceId, range, token);
    public StorageDeletionResult ExecuteDeletion(
        StorageDeletionPreview preview, string confirmationToken, string preDeletionBackupRelativePath) =>
        service.ExecuteDeletion(preview, confirmationToken, preDeletionBackupRelativePath);
    public Task<StorageDeletionBatchPreview> PreviewDeletionBatchAsync(
        Guid keyboardDeviceId, Guid mouseDeviceId, StorageUtcRange range, CancellationToken token) =>
        service.PreviewDeletionBatchAsync(keyboardDeviceId, mouseDeviceId, range, token);
    public StorageDeletionBatchResult ExecuteDeletionBatch(
        StorageDeletionBatchPreview preview, string confirmationToken, string preDeletionBackupRelativePath) =>
        service.ExecuteDeletionBatch(preview, confirmationToken, preDeletionBackupRelativePath);
    public IReadOnlyList<StorageDeviceInfo> ListDevices() => service.ListDevices();
}

internal sealed record StorageDataToolsExportResult(
    StorageExportArtifact Csv,
    StorageExportArtifact Png);

internal sealed class StorageDeletionDisplay
{
    internal StorageDeletionDisplay(
        StorageDeletionPreview preview,
        StorageDeviceKind deviceKind,
        string status)
    {
        Preview = preview;
        DeviceKind = deviceKind;
        Status = status;
    }

    internal StorageDeletionPreview Preview { get; }
    public Guid DeviceId => Preview.DeviceId;
    public StorageDeviceKind DeviceKind { get; }
    public StorageUtcRange UtcRange => Preview.UtcRange;
    public long KeyboardAggregateCount => Preview.KeyboardAggregateCount;
    public long KeyboardPressCount => Preview.KeyboardPressCount;
    public long KeyboardHoldDurationMicroseconds => Preview.KeyboardHoldDurationMicroseconds;
    public long MouseButtonAggregateCount => Preview.MouseButtonAggregateCount;
    public long MouseButtonPressCount => Preview.MouseButtonPressCount;
    public long GamepadAggregateCount => Preview.GamepadAggregateCount;
    public long GamepadPressCount => Preview.GamepadPressCount;
    public long AggregateCount => DeviceKind switch
    {
        StorageDeviceKind.Keyboard => KeyboardAggregateCount,
        StorageDeviceKind.Mouse => MouseButtonAggregateCount,
        StorageDeviceKind.Gamepad => GamepadAggregateCount,
        _ => 0
    };
    public long PressCount => DeviceKind == StorageDeviceKind.Keyboard
        ? KeyboardPressCount : DeviceKind == StorageDeviceKind.Mouse ? MouseButtonPressCount : GamepadPressCount;
    public bool CanExecute =>
        (Preview.Capability is StorageDeletionCapability.ExactKeyboardDailyAggregates
            or StorageDeletionCapability.ExactMouseButtonDailyAggregates
            or StorageDeletionCapability.ExactGamepadDailyAggregates)
        && AggregateCount > 0;
    public string Status { get; }

    public override string ToString() =>
        $"StorageDeletionDisplay {{ DeviceId = {DeviceId}, DeviceKind = {DeviceKind}, UtcRange = {UtcRange}, KeyboardAggregateCount = {KeyboardAggregateCount}, CanExecute = {CanExecute}, Status = {Status} }}";
}

internal sealed class StorageDeletionBatchDisplay
{
    internal StorageDeletionBatchDisplay(StorageDeletionBatchPreview preview, string status)
    {
        Preview = preview;
        Status = status;
    }

    internal StorageDeletionBatchPreview Preview { get; }
    public long KeyboardPressCount => Preview.KeyboardPressCount;
    public long MouseButtonPressCount => Preview.MouseButtonPressCount;
    public bool CanExecute =>
        Preview.Capability == StorageDeletionCapability.ExactKeyboardAndMouseDailyAggregates
        && Preview.KeyboardAggregateCount + Preview.MouseButtonAggregateCount > 0;
    public string Status { get; }
}

internal sealed record RestoreSelection(
    string RelativePath,
    bool Confirmed,
    bool CanExecute,
    string Status);

internal sealed record AppOfflineRestoreRequest(string RelativePath);

internal sealed class AppStorageDataToolsController
{
    private const int HeatmapWidth = 1440;
    private const int HeatmapHeight = 900;
    private readonly IAppStorageDataTools _storage;
    private readonly IInputCaptureControl _capture;
    private readonly string _programDirectory;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly object _lifecycleGate = new();
    private object? _preparedDeletion;
    private bool _closing;

    public AppStorageDataToolsController(
        IAppStorageDataTools storage,
        IInputCaptureControl capture,
        string programDirectory,
        Func<DateTimeOffset>? clock = null)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _capture = capture ?? throw new ArgumentNullException(nameof(capture));
        ArgumentException.ThrowIfNullOrWhiteSpace(programDirectory);
        _programDirectory = Path.GetFullPath(programDirectory);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public Task<StorageDataToolsExportResult> ExportKeyboardAsync(
        StorageKeyboardPeriodResult period,
        CancellationToken cancellationToken = default) => RunExclusiveAsync(
            () => Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                string suffix = Timestamp();
                StorageExportArtifact csv = _storage.ExportKeyboardCsv(
                    period, Path.Combine("data", "exports", $"keyboard-{suffix}.csv"));
                StorageExportArtifact png = _storage.ExportKeyboardHeatmapPng(
                    period, Path.Combine("data", "exports", $"keyboard-{suffix}.png"),
                    HeatmapWidth, HeatmapHeight);
                return new StorageDataToolsExportResult(csv, png);
            }, cancellationToken), cancellationToken);

    public async Task<StorageBackupArtifact> CreateBackupAsync(CancellationToken cancellationToken = default)
    {
        return await RunExclusiveAsync(async () =>
        {
            if ((_capture.CurrentStatus.PauseReasons & PauseReason.User) == 0)
            {
                throw new InvalidOperationException("创建备份前，请手动暂停记录。备份完成后可点击“继续记录”。");
            }

            StorageServiceHealth health = _storage.Health;
            if (health.State != StorageServiceState.Paused || health.AcceptingWrites)
            {
                throw new InvalidOperationException("Storage did not reach a safe paused backup boundary.");
            }

            return await Task.Run(
                () => _storage.CreateBackup(Path.Combine(
                    "backups", $"InputTracker-{Timestamp()}.itbackup")),
                cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StorageDeletionDisplay> PreviewDeletionAsync(
        Guid deviceId,
        StorageDeviceKind expectedKind,
        StorageUtcRange range,
        CancellationToken cancellationToken = default)
    {
        if (expectedKind is not StorageDeviceKind.Keyboard and not StorageDeviceKind.Mouse and not StorageDeviceKind.Gamepad)
            throw new InvalidDataException("删除目标类型无效。");

        return await RunExclusiveAsync(async () =>
        {
            EnsureUserPausedAtSafeStorageBoundary("删除预览");
            StorageDeviceInfo? device = _storage.ListDevices()
                .SingleOrDefault(value => value.DeviceId == deviceId);
            if (device is null || device.Kind != expectedKind)
            {
                throw new InvalidDataException("找不到匹配的设备，请重新选择。");
            }

            StorageDeletionPreview preview = await _storage.PreviewDeletionAsync(
                deviceId, range, cancellationToken).ConfigureAwait(false);
            if (preview.DeviceId != deviceId || preview.UtcRange != range)
            {
                throw new InvalidDataException("Storage returned a deletion preview for a different device or range.");
            }
            string status = preview.Capability switch
            {
                StorageDeletionCapability.BlockedByCurrentFormat =>
                    preview.KeyboardAggregateCount + preview.MouseButtonAggregateCount == 0
                        ? "所选设备在这段时间内没有可删除的记录。"
                        : "只能按完整的统计日删除记录。请调整日期范围后重试，现有数据未更改。",
                StorageDeletionCapability.ExactKeyboardDailyAggregates =>
                    $"将删除 {preview.KeyboardPressCount:N0} 次按键（{preview.KeyboardAggregateCount:N0} 条统计），执行前会自动备份。",
                StorageDeletionCapability.ExactMouseButtonDailyAggregates =>
                    $"将删除 {preview.MouseButtonPressCount:N0} 次鼠标按键（{preview.MouseButtonAggregateCount:N0} 条统计），执行前会自动备份。",
                StorageDeletionCapability.ExactGamepadDailyAggregates =>
                    $"将删除 {preview.GamepadPressCount:N0} 次手柄按键及摇杆推动（{preview.GamepadAggregateCount:N0} 条统计，含时长），执行前会自动备份。",
                _ => "暂时无法确认可删除的记录，数据未更改。"
            };
            var display = new StorageDeletionDisplay(preview, expectedKind, status);
            _preparedDeletion = display;
            return display;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StorageDeletionResult> ExecutePreparedDeletionAsync(
        StorageDeletionDisplay display,
        bool finalConfirmed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(display);
        return await RunExclusiveAsync(() => Task.Run(() =>
        {
            if (!finalConfirmed)
                throw new InvalidOperationException("请确认要删除的记录。");
            EnsureUserPausedAtSafeStorageBoundary("删除");
            if (!ReferenceEquals(Interlocked.Exchange(ref _preparedDeletion, null), display))
                throw new InvalidOperationException("删除预览已失效，请重新查看范围后再确认。");
            if (!display.CanExecute)
                throw new InvalidOperationException(display.Status);

            return _storage.ExecuteDeletion(
                display.Preview,
                display.Preview.Token,
                Path.Combine("backups", $"before-delete-{Timestamp()}.itbackup"));
        }, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StorageDeletionBatchDisplay> PreviewDeletionBatchAsync(
        Guid keyboardDeviceId,
        Guid mouseDeviceId,
        StorageUtcRange range,
        CancellationToken cancellationToken = default)
    {
        return await RunExclusiveAsync(async () =>
        {
            EnsureUserPausedAtSafeStorageBoundary("删除预览");
            IReadOnlyList<StorageDeviceInfo> devices = _storage.ListDevices();
            if (!devices.Any(value => value.DeviceId == keyboardDeviceId && value.Kind == StorageDeviceKind.Keyboard)
                || !devices.Any(value => value.DeviceId == mouseDeviceId && value.Kind == StorageDeviceKind.Mouse))
            {
                throw new InvalidDataException("请选择一台键盘和一只鼠标。");
            }

            StorageDeletionBatchPreview preview = await _storage.PreviewDeletionBatchAsync(
                keyboardDeviceId, mouseDeviceId, range, cancellationToken).ConfigureAwait(false);
            if (preview.KeyboardDeviceId != keyboardDeviceId
                || preview.MouseDeviceId != mouseDeviceId
                || preview.UtcRange != range)
            {
                throw new InvalidDataException("Storage returned a combined deletion preview for different targets.");
            }
            string status = preview.Capability == StorageDeletionCapability.ExactKeyboardAndMouseDailyAggregates
                ? $"将删除 {preview.KeyboardPressCount:N0} 次键盘按键和 {preview.MouseButtonPressCount:N0} 次鼠标按键，执行前会自动备份。"
                : preview.KeyboardAggregateCount + preview.MouseButtonAggregateCount == 0
                    ? "当前日期范围内没有可删除的键盘或鼠标按键记录。"
                    : "只能按完整的统计日删除记录。请调整日期范围后重试，现有数据未更改。";
            var display = new StorageDeletionBatchDisplay(preview, status);
            _preparedDeletion = display;
            return display;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StorageDeletionBatchResult> ExecutePreparedDeletionBatchAsync(
        StorageDeletionBatchDisplay display,
        bool finalConfirmed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(display);
        return await RunExclusiveAsync(() => Task.Run(() =>
        {
            if (!finalConfirmed)
                throw new InvalidOperationException("请确认要删除的记录。");
            EnsureUserPausedAtSafeStorageBoundary("删除");
            if (!ReferenceEquals(Interlocked.Exchange(ref _preparedDeletion, null), display))
                throw new InvalidOperationException("删除预览已失效，请重新查看范围后再确认。");
            if (!display.CanExecute)
                throw new InvalidOperationException(display.Status);

            return _storage.ExecuteDeletionBatch(
                display.Preview,
                display.Preview.Token,
                Path.Combine("backups", $"before-delete-{Timestamp()}.itbackup"));
        }, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private void EnsureUserPausedAtSafeStorageBoundary(string operationName)
    {
        InputCaptureStatus capture = _capture.CurrentStatus;
        if (capture.State != InputCaptureState.Paused
            || (capture.PauseReasons & PauseReason.User) == 0)
        {
            throw new InvalidOperationException($"{operationName}前，请点击窗口顶部的“暂停记录”。");
        }

        StorageServiceHealth storage = _storage.Health;
        if (storage.State != StorageServiceState.Paused || storage.AcceptingWrites)
        {
            throw new InvalidOperationException($"记录尚未完全暂停，请稍后重试。");
        }
    }

    private RestoreSelection ValidateRestoreSelectionCore(string selectedPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedPath);
        string fullPath = Path.GetFullPath(selectedPath);
        string relative = Path.GetRelativePath(_programDirectory, fullPath);
        if (relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative)
            || !string.Equals(Path.GetExtension(fullPath), ".itbackup", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("恢复文件必须是程序目录内的 .itbackup 文件。");
        }

        ValidateNoReparseChain(fullPath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("恢复文件不存在。", fullPath);
        return new RestoreSelection(
            relative,
            Confirmed: false,
            CanExecute: false,
            "备份已验证。确认恢复前，现有数据不会改变。");
    }

    private RestoreLease TransferToRestoreCore(RestoreSelection selection, bool finalConfirmed)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!finalConfirmed)
            throw new InvalidOperationException("请再次确认是否恢复备份。");

        InputCaptureStatus capture = _capture.CurrentStatus;
        if (capture.State != InputCaptureState.Paused
            || (capture.PauseReasons & PauseReason.User) == 0)
        {
            throw new InvalidOperationException(
                "恢复备份前，请手动暂停记录。锁屏或休眠时的自动暂停不适用。");
        }

        StorageServiceHealth storage = _storage.Health;
        if (storage.State != StorageServiceState.Paused || storage.AcceptingWrites)
        {
            throw new InvalidOperationException(
                "本地数据仍在写入，请稍后再恢复备份。");
        }

        lock (_lifecycleGate)
        {
            if (_closing)
                throw new InvalidOperationException("InputTracker 正在退出，不再接受恢复请求。");
            _closing = true;
        }

        return new RestoreLease(new AppOfflineRestoreRequest(selection.RelativePath));
    }

    public RestoreInteraction TryBeginInteraction()
    {
        if (!_operationGate.Wait(0))
            throw new InvalidOperationException("正在处理其他数据，请稍后重试。");
        lock (_lifecycleGate)
        {
            if (_closing)
            {
                _operationGate.Release();
                throw new InvalidOperationException("InputTracker 正在退出，不再接受新的数据操作。");
            }
            return new RestoreInteraction(this);
        }
    }

    public bool TryBeginExplicitExit()
    {
        lock (_lifecycleGate)
        {
            if (_closing) return false;
            _closing = true;
            if (!_operationGate.Wait(0))
            {
                _closing = false;
                return false;
            }
            return true;
        }
    }

    public bool BeginSessionEnding(TimeSpan timeout)
    {
        if (timeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        lock (_lifecycleGate) _closing = true;
        return _operationGate.Wait(timeout);
    }

    public bool IsClosing
    {
        get { lock (_lifecycleGate) return _closing; }
    }

    private async Task<T> RunExclusiveAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ThrowIfClosing();
        if (!await _operationGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("正在处理其他数据，请稍后重试。");
        }

        try
        {
            return await operation().ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private void ThrowIfClosing()
    {
        lock (_lifecycleGate)
        {
            if (_closing) throw new InvalidOperationException("InputTracker 正在退出，不再接受新的数据操作。");
        }
    }

    internal sealed class RestoreInteraction(AppStorageDataToolsController owner) : IDisposable
    {
        private AppStorageDataToolsController? _owner = owner;
        private RestoreSelection? _validatedSelection;

        public RestoreSelection Validate(string selectedPath)
        {
            AppStorageDataToolsController current = _owner
                ?? throw new ObjectDisposedException(nameof(RestoreInteraction));
            if (_validatedSelection is not null)
                throw new InvalidOperationException("每次只能验证一个备份文件。");
            current.ThrowIfClosing();
            return _validatedSelection = current.ValidateRestoreSelectionCore(selectedPath);
        }

        public RestoreLease TransferToRestore(RestoreSelection selection, bool finalConfirmed)
        {
            AppStorageDataToolsController current = _owner
                ?? throw new ObjectDisposedException(nameof(RestoreInteraction));
            if (!ReferenceEquals(selection, _validatedSelection))
                throw new InvalidOperationException("请重新选择并验证要恢复的备份。");
            RestoreLease lease = current.TransferToRestoreCore(selection, finalConfirmed);
            _owner = null;
            _validatedSelection = null;
            return lease;
        }

        public void Dispose()
        {
            AppStorageDataToolsController? current = Interlocked.Exchange(ref _owner, null);
            current?._operationGate.Release();
        }
    }

    internal sealed class RestoreLease(AppOfflineRestoreRequest request)
    {
        private AppOfflineRestoreRequest? _request = request;

        public AppOfflineRestoreRequest Consume() => Interlocked.Exchange(ref _request, null)
            ?? throw new InvalidOperationException("本次恢复已提交，请勿重复操作。");
    }

    private string Timestamp() => _clock().UtcDateTime.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);

    private void ValidateNoReparseChain(string filePath)
    {
        string current = _programDirectory;
        if (!Directory.Exists(current) || (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("找不到程序文件夹，或该文件夹是链接。");
        foreach (string part in Path.GetRelativePath(
            _programDirectory, Path.GetDirectoryName(filePath)!).Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (!Directory.Exists(current) || (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("备份所在的文件夹不存在，或路径中包含链接。");
        }
        if (File.Exists(filePath) && (File.GetAttributes(filePath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("请选择原始备份文件，不能使用链接。");
    }
}
