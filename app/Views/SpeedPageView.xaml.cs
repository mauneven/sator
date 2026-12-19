using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Sator.Views;

public sealed partial class SpeedPageView : UserControl
{
    public SpeedPageView()
    {
        InitializeComponent();
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(SpeedCardDownVal, FontNumeralAlignment.Tabular);
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(SpeedCardUpVal, FontNumeralAlignment.Tabular);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    internal TextBlock DownVal => SpeedCardDownVal;
    internal TextBlock DownTotal => SpeedCardDownTotal;
    internal TextBlock UpVal => SpeedCardUpVal;
    internal TextBlock UpTotal => SpeedCardUpTotal;
    internal TextBlock PeersVal => SpeedCardPeersVal;
    internal TextBlock PeersDetail => SpeedCardPeersDetail;
    internal TextBlock DhtVal => SpeedCardDhtVal;
    internal TextBlock UptimeVal => SpeedCardUptimeVal;
    internal Border ChartHost => FullSpeedChartHost;

    internal void ApplyLocalization()
    {
        SpeedPageTitle.Text = L10n.Get("speed_title");
        SpeedPageSubtitle.Text = L10n.Get("speed_subtitle");
        SpeedCardDownLabel.Text = L10n.Get("col_down");
        SpeedCardUpLabel.Text = L10n.Get("col_up");
        SpeedCardPeersLabel.Text = L10n.Get("speed_peers");
        SpeedCardDhtLabel.Text = L10n.Get("speed_dht_uptime");
    }
}
