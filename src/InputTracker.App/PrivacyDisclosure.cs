namespace InputTracker;

internal static class PrivacyDisclosure
{
    public static string For(CollectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        string liveState = snapshot.Mode switch
        {
            CollectionMode.Collecting => "正在统计键盘和鼠标。",
            CollectionMode.StartFailed => "启动失败，未记录键鼠操作。",
            CollectionMode.RejectedProgramDirectory => "程序目录不可写，未开始记录。",
            CollectionMode.StorageStartFailed => "本地数据无法打开，因此没有开始记录。",
            CollectionMode.Restoring => "正在停止记录…",
            CollectionMode.RestoreControlUncertainAwaitExit => "准备恢复时遇到问题，无法确认记录是否完全停止；InputTracker 正在退出。",
            CollectionMode.Paused or CollectionMode.IntegrityFault
                or CollectionMode.RestoreSucceededAwaitExit
                or CollectionMode.RestoreFailedAwaitExit
                or CollectionMode.RestoreRecoveryRequired => "键鼠统计已停止。",
            CollectionMode.ControlUncertain => "暂时无法确认记录状态。请退出 InputTracker 以停止后台记录。",
            CollectionMode.Starting => "准备中，暂未计数。",
            _ => "未记录键鼠操作。"
        };

        return liveState;
    }
}
