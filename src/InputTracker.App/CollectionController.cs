using InputTracker.Input;

namespace InputTracker;

public enum CollectionMode
{
    NotCollecting,
    Starting,
    Collecting,
    Paused,
    IntegrityFault,
    ControlUncertain,
    StartFailed,
    StorageStartFailed,
    ConsentRequired,
    RejectedProgramDirectory,
    Restoring,
    RestoreSucceededAwaitExit,
    RestoreFailedAwaitExit,
    RestoreRecoveryRequired,
    RestoreControlUncertainAwaitExit
}

public sealed record CollectionSnapshot(
    CollectionMode Mode,
    string Label,
    string Explanation,
    bool CanPause,
    bool CanResume)
{
    public bool CanRestart => Mode is CollectionMode.IntegrityFault or CollectionMode.StartFailed
        or CollectionMode.StorageStartFailed or CollectionMode.ControlUncertain;
    public string ResumeLabel => CanRestart ? "重新记录" : "继续记录";
}

public sealed class CollectionController : IDisposable
{
    private readonly IInputCaptureControl? _capture;
    private readonly SynchronizationContext? _synchronizationContext;
    private bool _offlineRestoreActive;

    public CollectionController(
        DirectoryProbeResult directory,
        IInputCaptureControl? capture = null,
        string? storageStartupError = null,
        bool collectionConsentGranted = true,
        string? consentError = null)
    {
        _capture = capture;
        _synchronizationContext = SynchronizationContext.Current;
        if (!directory.IsWritable)
        {
            Current = Rejected(directory.Error ?? "程序目录不可写。");
        }
        else if (!collectionConsentGranted)
        {
            Current = new CollectionSnapshot(
                CollectionMode.ConsentRequired,
                "未授权",
                consentError is null
                    ? "重启应用并授权后即可开始统计。确认前不会接收键盘或鼠标活动。"
                    : $"无法读取授权设置，当前不会接收键盘或鼠标活动。请检查程序文件夹中的 {PortableSettingsStore.FileName}。{consentError}",
                CanPause: false,
                CanResume: false);
        }
        else if (!string.IsNullOrWhiteSpace(storageStartupError))
        {
            Current = new CollectionSnapshot(
                CollectionMode.StorageStartFailed,
                "数据打不开",
                $"暂时无法打开本地数据，原有文件已保留。{storageStartupError}",
                CanPause: false,
                CanResume: false);
        }
        else if (capture is null)
        {
            Current = NotCollecting();
        }
        else
        {
            capture.StatusChanged += Capture_StatusChanged;
            Current = FromCapture(capture.CurrentStatus);
        }
    }

    public event EventHandler<CollectionSnapshot>? Changed;
    internal event Action? RestartRequested;

    internal Func<bool, Task>? SetUserPausedAsync { get; set; }

    public CollectionSnapshot Current { get; private set; }

    public void HandleCaptureControlException(string operation, Exception error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(error);

        InputCaptureStatus? status = _capture?.CurrentStatus;
        if (status?.State is InputCaptureState.IntegrityFault or InputCaptureState.StartFailed)
        {
            Capture_StatusChanged(this, status);
            return;
        }

        DiagnosticsSnapshot? diagnostics = _capture?.Diagnostics;
        bool captureClosed = diagnostics is not null
            && !diagnostics.IngressOpen
            && !diagnostics.RawInputRegistered;
        Set(captureClosed
            ? new CollectionSnapshot(
                CollectionMode.IntegrityFault,
                "已停止",
                $"{operation}失败，后台接收已经关闭。{error.Message}",
                CanPause: false,
                CanResume: false)
            : Uncertain(operation, error.Message));
    }

    public void HandlePreCaptureStartException(string operation, Exception error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(error);
        Set(new CollectionSnapshot(
            CollectionMode.StartFailed,
            "启动失败",
            $"{operation}失败，当前没有接收键盘或鼠标活动。{error.Message}",
            CanPause: false,
            CanResume: false));
    }

    public async Task PauseAsync()
    {
        if (Current.Mode == CollectionMode.RejectedProgramDirectory)
        {
            return;
        }

        if (_capture is null)
        {
            Set(new CollectionSnapshot(
                CollectionMode.Paused,
                "已暂停",
                "键盘和鼠标统计已暂停。",
                CanPause: false,
                CanResume: true));
            return;
        }

        if (SetUserPausedAsync is not null) await SetUserPausedAsync(true);
        else await _capture.SetPauseReasonAsync(PauseReason.User, true);
    }

    public async Task ResumeAsync()
    {
        if (Current.CanRestart && !_offlineRestoreActive)
        {
            RestartRequested?.Invoke();
            return;
        }

        if (Current.Mode == CollectionMode.RejectedProgramDirectory)
        {
            return;
        }

        if (_capture is null)
        {
            Set(NotCollecting());
            return;
        }

        if (!Current.CanResume) return;
        if (SetUserPausedAsync is not null) await SetUserPausedAsync(false);
        else await new PortablePauseController(_capture).HandleAsync(PortableSystemEvent.UserResume);

        if (!_offlineRestoreActive && Current.CanResume &&
            _capture.CurrentStatus is { State: InputCaptureState.Paused } status &&
            (status.PauseReasons & (PauseReason.SessionLocked | PauseReason.SystemSuspend)) != 0)
        {
            Set(Current with { Explanation = "尚未确认解锁，稍后重试。" });
        }
    }

    internal void HandleOfflineRestoreStatus(AppOfflineRestoreStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        _offlineRestoreActive = true;
        Set(status.Phase switch
        {
            AppOfflineRestorePhase.Restoring => new CollectionSnapshot(
                CollectionMode.Restoring,
                "正在停止记录 · 准备恢复",
                $"正在停止后台记录，请稍候。{status.Message}",
                CanPause: false,
                CanResume: false),
            AppOfflineRestorePhase.SucceededAwaitExit => new CollectionSnapshot(
                CollectionMode.RestoreSucceededAwaitExit,
                "恢复成功 · 正在退出",
                status.Message,
                CanPause: false,
                CanResume: false),
            AppOfflineRestorePhase.RecoveryRequired => new CollectionSnapshot(
                CollectionMode.RestoreRecoveryRequired,
                "恢复中断 · 正在退出",
                $"下次启动时将检查数据是否完整。{status.Message}",
                CanPause: false,
                CanResume: false),
            AppOfflineRestorePhase.FailedAwaitExit when !status.CaptureConfirmedClosed => new CollectionSnapshot(
                CollectionMode.RestoreControlUncertainAwaitExit,
                "恢复准备失败 · 正在退出",
                $"无法确认后台接收是否完全关闭；InputTracker 正在退出，也不会重新开始记录。{status.Message}",
                CanPause: false,
                CanResume: false),
            _ => new CollectionSnapshot(
                CollectionMode.RestoreFailedAwaitExit,
                "恢复失败 · 正在退出",
                status.Message,
                CanPause: false,
                CanResume: false)
        });
    }

    public void Dispose()
    {
        if (_capture is not null)
        {
            _capture.StatusChanged -= Capture_StatusChanged;
        }
    }

    private void Capture_StatusChanged(object? sender, InputCaptureStatus status)
    {
        if (_offlineRestoreActive) return;
        if (_synchronizationContext is not null && SynchronizationContext.Current != _synchronizationContext)
        {
            _synchronizationContext.Post(_ =>
            {
                if (!_offlineRestoreActive) Set(FromCapture(status));
            }, null);
            return;
        }

        Set(FromCapture(status));
    }

    private void Set(CollectionSnapshot snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(this, snapshot);
    }

    private static CollectionSnapshot NotCollecting() => new(
        CollectionMode.NotCollecting,
        "未开始记录",
        "尚未开始统计键盘和鼠标。",
        CanPause: true,
        CanResume: false);

    private CollectionSnapshot FromCapture(InputCaptureStatus status) => status.State switch
    {
        InputCaptureState.Starting => new CollectionSnapshot(
            CollectionMode.Starting,
            "准备中",
            "正在连接键盘和鼠标…",
            CanPause: false,
            CanResume: false),
        InputCaptureState.Running => new CollectionSnapshot(
            CollectionMode.Collecting,
            "记录中",
            "数据仅存于本机程序目录。",
            CanPause: true,
            CanResume: false),
        InputCaptureState.Paused => new CollectionSnapshot(
            CollectionMode.Paused,
            "已暂停",
            FormatReasons(status.PauseReasons),
            CanPause: false,
            CanResume: status.PauseReasons != PauseReason.None),
        InputCaptureState.IntegrityFault => CaptureFault(status),
        InputCaptureState.StartFailed => new CollectionSnapshot(
            CollectionMode.StartFailed,
            "记录启动失败",
            $"当前没有接收键盘或鼠标活动。{status.Error}",
            CanPause: false,
            CanResume: false),
        InputCaptureState.Stopping => new CollectionSnapshot(
            CollectionMode.Paused,
            "正在停止",
            "正在保存最后一批记录…",
            CanPause: false,
            CanResume: false),
        _ => NotCollecting()
    };

    private CollectionSnapshot CaptureFault(InputCaptureStatus status)
    {
        DiagnosticsSnapshot? diagnostics = _capture?.Diagnostics;
        if (diagnostics is null || diagnostics.IngressOpen || diagnostics.RawInputRegistered)
        {
            return Uncertain("记录异常后的停止操作", status.Error);
        }

        return new CollectionSnapshot(
            CollectionMode.IntegrityFault,
            "已停止",
            status.Error ?? "记录中断",
            CanPause: false,
            CanResume: false);
    }

    private static CollectionSnapshot Uncertain(string operation, string? error) => new(
        CollectionMode.ControlUncertain,
        "记录状态不确定",
        $"{operation}失败，后台可能仍在接收活动。请退出 InputTracker。{error}",
        CanPause: false,
        CanResume: false);

    private static string FormatReasons(PauseReason reasons)
    {
        var labels = new List<string>(3);
        if ((reasons & PauseReason.User) != 0) labels.Add("手动暂停");
        if ((reasons & PauseReason.SessionLocked) != 0) labels.Add("锁屏暂停");
        if ((reasons & PauseReason.SystemSuspend) != 0) labels.Add("休眠暂停");
        return labels.Count == 0 ? "未知" : string.Join("、", labels);
    }

    private static CollectionSnapshot Rejected(string error) => new(
        CollectionMode.RejectedProgramDirectory,
        "目录不可写",
        $"当前程序文件夹不能写入。InputTracker 不会把数据改存到 AppData 或其他位置。{Environment.NewLine}{error}",
        CanPause: false,
        CanResume: false);
}
