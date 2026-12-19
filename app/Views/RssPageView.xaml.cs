using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Sator.Views;

public sealed partial class RssPageView : UserControl
{
    public event RoutedEventHandler? AddFeedClicked;
    public event RoutedEventHandler? RefreshAllClicked;
    public event RoutedEventHandler? AddRuleClicked;

    public RssPageView()
    {
        InitializeComponent();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    internal Button AddFeedBtn => RssAddFeedBtn;
    internal StackPanel FeedsList => RssFeedsList;
    internal StackPanel RulesList => RssRulesList;
    internal StackPanel ArticlesList => RssArticlesList;

    internal void ApplyLocalization()
    {
        RssPageTitle.Text = L10n.Get("rss_title");
        RssPageSubtitle.Text = L10n.Get("rss_subtitle");
        RssAddFeedBtn.Content = L10n.Get("rss_add_feed");
        RssRefreshAllBtn.Content = L10n.Get("rss_refresh_all");
        RssAddRuleBtn.Content = L10n.Get("rss_add_rule");
        RssFeedsHeader.Text = L10n.Get("rss_feeds");
        RssRulesHeader.Text = L10n.Get("rss_rules");
    }

    private void RssAddFeedBtn_Click(object sender, RoutedEventArgs e) => AddFeedClicked?.Invoke(sender, e);
    private void RssRefreshAllBtn_Click(object sender, RoutedEventArgs e) => RefreshAllClicked?.Invoke(sender, e);
    private void RssAddRuleBtn_Click(object sender, RoutedEventArgs e) => AddRuleClicked?.Invoke(sender, e);
}
