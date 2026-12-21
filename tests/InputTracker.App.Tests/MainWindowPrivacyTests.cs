namespace InputTracker.App.Tests;

public sealed class MainWindowPrivacyTests
{
    [Theory]
    [InlineData(CollectionMode.Collecting, "正在统计键盘和鼠标")]
    [InlineData(CollectionMode.StartFailed, "启动失败，未记录键鼠操作")]
    [InlineData(CollectionMode.RejectedProgramDirectory, "程序目录不可写，未开始记录")]
    [InlineData(CollectionMode.Restoring, "正在停止记录")]
    [InlineData(CollectionMode.RestoreControlUncertainAwaitExit, "无法确认记录是否完全停止")]
    public void PrivacyBoundaryMatchesVisibleCollectionState(CollectionMode mode, string expectedState)
    {
        var snapshot = new CollectionSnapshot(mode, "status", "explanation", false, false);

        string disclosure = PrivacyDisclosure.For(snapshot);

        Assert.Contains(expectedState, disclosure);
        Assert.DoesNotContain("Storage 尚未接通", disclosure);
        Assert.DoesNotContain("按设备", disclosure);
        Assert.DoesNotContain("不保存", disclosure);
        Assert.DoesNotContain("不查看", disclosure);
        Assert.DoesNotContain("不会记录", disclosure);
        Assert.DoesNotContain("轨迹", disclosure);
    }

    [Fact]
    public void PrivacyCardIsRenderedFromTheCurrentSnapshot()
    {
        string repositoryRoot = FindRepositoryRoot();
        string xaml = File.ReadAllText(Path.Combine(
            repositoryRoot,
            "src",
            "InputTracker.App",
            "Views", "PrivacyPage.xaml"));
        string codeBehind = File.ReadAllText(Path.Combine(
            repositoryRoot,
            "src",
            "InputTracker.App",
            "Views", "PrivacyPage.xaml.cs"));

        Assert.Contains("x:Name=\"PrivacyExplanation\"", xaml);
        Assert.DoesNotContain("当前版本会在后台接收", xaml);
        Assert.Contains("按设备和日期统计各键次数、按住时长", xaml);
        Assert.Contains("按设备统计各键次数", xaml);
        Assert.Contains("PrivacyExplanation.Text = PrivacyDisclosure.For(snapshot)", codeBehind);
    }

    [Fact]
    public void PortableControlsDiscloseStartupAndUninstallBoundaries()
    {
        string repositoryRoot = FindRepositoryRoot();
        string xaml = File.ReadAllText(Path.Combine(repositoryRoot, "src", "InputTracker.App", "Views", "SettingsPage.xaml"));
        string code = File.ReadAllText(Path.Combine(repositoryRoot, "src", "InputTracker.App", "Views", "SettingsPage.xaml.cs"));

        Assert.Contains("启用开机启动", xaml);
        Assert.Contains("关闭开机启动", xaml);
        Assert.Contains("数据保存在程序文件夹内", xaml);
        Assert.Contains("再删除整个文件夹", xaml);
        Assert.Contains("_startup.Enable()", code);
        Assert.Contains("_startup.Disable()", code);

        string consent = File.ReadAllText(Path.Combine(repositoryRoot, "src", "InputTracker.App", "Views/Dialogs/ConsentWindow.xaml"));
        Assert.Contains("键盘按设备和日期统计各按键的次数与按住时长", consent);
        Assert.Contains("鼠标按设备统计各按键的次数", consent);
        Assert.Contains("Content=\"同意并开始记录\"", consent);
        Assert.Contains("Content=\"暂不开始\"", consent);
        Assert.Contains("同意后开始统计", consent);
        Assert.DoesNotContain("不保存", consent);
        Assert.DoesNotContain("不会记录", consent);
        Assert.DoesNotContain("轨迹", consent);
    }

    [Fact]
    public void RestoreUiRequiresFinalDestructiveConfirmationAndRaisesRequestOnlyAfterLeaseTransfer()
    {
        string repositoryRoot = FindRepositoryRoot();
        string xaml = File.ReadAllText(Path.Combine(repositoryRoot, "src", "InputTracker.App", "Views", "DataToolsPage.xaml"));
        string code = File.ReadAllText(Path.Combine(repositoryRoot, "src", "InputTracker.App", "Views", "DataToolsPage.xaml.cs"));

        Assert.Contains("恢复本地备份", xaml);
        Assert.Contains("当前记录会停止", code);
        Assert.Contains("现有数据将被替换", code);
        Assert.Contains("自动生成恢复前备份", code);
        Assert.Contains("无论恢复成功还是失败，应用都会退出", code);
        Assert.Contains("TransferToRestore", code);
        Assert.Contains("OfflineRestoreRequested?.Invoke", code);
        string window = File.ReadAllText(Path.Combine(repositoryRoot, "src", "InputTracker.App", "MainWindow.xaml.cs"));
        Assert.Contains("_dashboardRefreshTimer.Stop()", window);
        Assert.Contains("MousePage.IsEnabled = false", window);
        Assert.Contains("SetDataToolsEnabled(false)", code);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "InputTracker.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate InputTracker.sln from the test output directory.");
    }
}
