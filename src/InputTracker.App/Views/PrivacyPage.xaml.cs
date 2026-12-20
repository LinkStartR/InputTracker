namespace InputTracker;

public partial class PrivacyPage : System.Windows.Controls.UserControl
{
    public PrivacyPage() => InitializeComponent();

    internal void Render(CollectionSnapshot snapshot)
    {
        PrivacyExplanation.Text = PrivacyDisclosure.For(snapshot);
        FaultDetails.Visibility = snapshot.CanRestart ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        FaultMessage.Text = snapshot.CanRestart ? snapshot.Explanation : string.Empty;
        if (!snapshot.CanRestart) FaultDetails.IsExpanded = false;
    }
}
