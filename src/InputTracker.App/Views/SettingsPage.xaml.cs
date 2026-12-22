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
        catch (Exception)
        {
            StartupStatusText.Text = "无法更改启动设置";
        }
    }

    private void RefreshStartupState()
    {
        if (_startup is null)
        {
            EnableStartupButton.IsEnabled = false;
            DisableStartupButton.IsEnabled = false;
            DisableStartupButton.Visibility = Visibility.Collapsed;
            StartupStatusText.Text = "找不到 Windows 启动文件夹。";
            return;
        }

        EnableStartupButton.IsEnabled = true;
        DisableStartupButton.IsEnabled = true;

        try
        {
            bool enabled = _startup.IsEnabled;
            StartupStatusText.Text = enabled ? "已开启" : "已关闭";
            EnableStartupButton.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
            DisableStartupButton.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception)
        {
            StartupStatusText.Text = "无法读取启动设置";
        }
    }
}
