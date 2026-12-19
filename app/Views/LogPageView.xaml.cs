using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Sator.Views;

public sealed partial class LogPageView : UserControl
{
    public event RoutedEventHandler? ClearLogsClicked;

    public LogPageView()
    {
        InitializeComponent();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    internal StackPanel EntriesList => LogEntriesList;

    internal void ApplyLocalization()
    {
        LogPageTitle.Text = L10n.Get("nav_log");
        LogPageSubtitle.Text = L10n.Get("log_subtitle");
        ClearLogsBtn.Content = L10n.Get("btn_clear_log");
    }

    private void ClearLogsBtn_Click(object sender, RoutedEventArgs e) => ClearLogsClicked?.Invoke(sender, e);
}
