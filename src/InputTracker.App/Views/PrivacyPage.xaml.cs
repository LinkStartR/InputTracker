namespace InputTracker;

public partial class PrivacyPage : System.Windows.Controls.UserControl
{
    public PrivacyPage() => InitializeComponent();

    internal void Render(CollectionSnapshot snapshot) =>
        PrivacyExplanation.Text = PrivacyDisclosure.For(snapshot);
}
