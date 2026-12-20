using System.Windows;

namespace InputTracker;

public partial class SettingsPage : System.Windows.Controls.UserControl
{
    private StartupShortcutManager? _startup;

    public SettingsPage() => InitializeComponent();

    internal void Configure(StartupShortcutManager? startup, DirectoryProbeResult directory)
    {
        _startup = startup;
        DirectoryText.Text = directory.DirectoryPath;
        RefreshStartupState();
    }

    private void EnableStartupButton_Click(object sender, RoutedEventArgs e) => ChangeStartup(enable: true);

    private void DisableStartupButton_Click(object sender, RoutedEventArgs e) => ChangeStartup(enable: false);

    private void LightThemeButton_Click(object sender, RoutedEventArgs e) => ApplyTheme(UiThemeKind.Light);

    private void DarkThemeButton_Click(object sender, RoutedEventArgs e) => ApplyTheme(UiThemeKind.Dark);

    private void SystemThemeButton_Click(object sender, RoutedEventArgs e) => ApplyTheme(UiThemeKind.System);

    private void ApplyTheme(UiThemeKind theme)
    {
        UiThemeController.Apply(System.Windows.Application.Current.Resources, theme);
        ThemeStatusText.Text = theme switch
        {
            UiThemeKind.System => "外观随 Windows 设置切换",
            UiThemeKind.Dark => "正在使用深色外观",
            _ => "正在使用浅色外观"
        };
        SystemThemeButton.Style = (Style)FindResource(
            theme == UiThemeKind.System ? "SoftButtonStyle" : "QuietButtonStyle");
        LightThemeButton.Style = (Style)FindResource(
            theme == UiThemeKind.Light ? "SoftButtonStyle" : "QuietButtonStyle");
        DarkThemeButton.Style = (Style)FindResource(
            theme == UiThemeKind.Dark ? "SoftButtonStyle" : "QuietButtonStyle");
    }

    private void ChangeStartup(bool enable)
    {
        if (_startup is null) return;
        try
        {
            if (enable) _startup.Enable();
            else _startup.Disable();
            RefreshStartupState();
        }
        catch (Exception error)
        {
            StartupStatusText.Text = $"无法更改开机启动设置：{error.Message}";
        }
    }

    private void RefreshStartupState()
    {
        if (_startup is null)
        {
            EnableStartupButton.IsEnabled = false;
            DisableStartupButton.IsEnabled = false;
            StartupStatusText.Text = "找不到 Windows 启动文件夹，暂时无法设置开机启动。";
            return;
        }

        EnableStartupButton.IsEnabled = true;
        DisableStartupButton.IsEnabled = true;

        try
        {
            StartupStatusText.Text = _startup.IsEnabled
                ? "开机启动已开启。"
                : "开机启动已关闭。";
        }
        catch (Exception error)
        {
            StartupStatusText.Text = $"无法读取开机启动状态：{error.Message}";
        }
    }
}
