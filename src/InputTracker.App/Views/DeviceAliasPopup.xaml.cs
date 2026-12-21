using System.Windows;
using System.Windows.Input;

namespace InputTracker;

public partial class DeviceAliasPopup : System.Windows.Controls.UserControl
{
    public DeviceAliasPopup() => InitializeComponent();

    internal event EventHandler? Opening;
    internal event EventHandler? SaveRequested;
    internal event EventHandler? ResetRequested;
    internal bool IsOpen => Popup.IsOpen;
    internal string DefaultName { set => DefaultNameText.Text = value; }
    internal string Alias { get => AliasInput.Text; set => AliasInput.Text = value; }
    internal string Status { set => StatusText.Text = value; }
    internal void SetEnabled(bool enabled, bool canReset)
    {
        AliasInput.IsEnabled = enabled;
        SaveButton.IsEnabled = enabled;
        ResetButton.IsEnabled = enabled && canReset;
    }
    internal void Close() => Popup.IsOpen = false;

    private void Anchor_Click(object sender, RoutedEventArgs e)
    {
        Opening?.Invoke(this, EventArgs.Empty);
        Popup.IsOpen = true;
        AliasInput.Focus();
        AliasInput.SelectAll();
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    private void Save_Click(object sender, RoutedEventArgs e) => SaveRequested?.Invoke(this, EventArgs.Empty);
    private void Reset_Click(object sender, RoutedEventArgs e) => ResetRequested?.Invoke(this, EventArgs.Empty);
    private void Popup_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        else if (e.Key == Key.Enter && SaveButton.IsEnabled) { SaveRequested?.Invoke(this, EventArgs.Empty); e.Handled = true; }
    }
}
