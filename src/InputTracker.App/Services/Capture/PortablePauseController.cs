using InputTracker.Input;

namespace InputTracker;

internal enum PortableSystemEvent
{
    SessionLocked,
    SessionUnlocked,
    SystemSuspending,
    SystemResumed,
    CheckSession,
    UserPause,
    UserResume
}

internal sealed class PortablePauseController(IInputCaptureControl capture, Func<bool>? isUnlocked = null)
{
    private const PauseReason SystemReasons = PauseReason.SessionLocked | PauseReason.SystemSuspend;
    public bool NeedsSessionCheck => capture.CurrentStatus is { State: InputCaptureState.Paused } status
        && (status.PauseReasons & SystemReasons) != 0;

    private async ValueTask ResumeAsync(bool manual, CancellationToken cancellationToken)
    {
        InputCaptureStatus status = capture.CurrentStatus;
        if (status.State != InputCaptureState.Paused) return;
        PauseReason reasons = status.PauseReasons;
        if ((reasons & SystemReasons) != 0)
        {
            bool unlocked = isUnlocked?.Invoke() ?? WindowsSession.IsActiveAndUnlocked();
            if (!unlocked) return;
            if ((reasons & PauseReason.SystemSuspend) != 0)
                await capture.SetPauseReasonAsync(PauseReason.SystemSuspend, false, cancellationToken);
            if ((reasons & PauseReason.SessionLocked) != 0)
                await capture.SetPauseReasonAsync(PauseReason.SessionLocked, false, cancellationToken);
        }

        if (manual && (reasons & PauseReason.User) != 0)
            await capture.SetPauseReasonAsync(PauseReason.User, false, cancellationToken);
    }

    public ValueTask HandleAsync(PortableSystemEvent value, CancellationToken cancellationToken = default) => value switch
    {
        PortableSystemEvent.SessionLocked => capture.SetPauseReasonAsync(PauseReason.SessionLocked, true, cancellationToken),
        PortableSystemEvent.SessionUnlocked => capture.SetPauseReasonAsync(PauseReason.SessionLocked, false, cancellationToken),
        PortableSystemEvent.SystemSuspending => capture.SetPauseReasonAsync(PauseReason.SystemSuspend, true, cancellationToken),
        PortableSystemEvent.SystemResumed => capture.SetPauseReasonAsync(PauseReason.SystemSuspend, false, cancellationToken),
        PortableSystemEvent.CheckSession => ResumeAsync(false, cancellationToken),
        PortableSystemEvent.UserResume => ResumeAsync(true, cancellationToken),
        PortableSystemEvent.UserPause => capture.SetPauseReasonAsync(PauseReason.User, true, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };
}
