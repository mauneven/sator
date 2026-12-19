using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Sator.Views;

public sealed partial class SettingsPageView : UserControl
{
    public event RoutedEventHandler? BrowseSaveClicked;
    public event RoutedEventHandler? BrowseWatchClicked;
    public event RoutedEventHandler? LoadPublicTrackersClicked;
    public event RoutedEventHandler? ApplyTrackersAllClicked;
    public event SelectionChangedEventHandler? LanguageSelectionChanged;
    public event RoutedEventHandler? StartupToggled;
    public event RoutedEventHandler? RegisterAssocClicked;
    public event RoutedEventHandler? SaveSettingsClicked;

    public SettingsPageView()
    {
        InitializeComponent();
    }

    internal TextBox SavePathBox => SetSavePathBox;
    internal TextBox WatchFolderBox => SetWatchFolderBox;
    internal ToggleSwitch WatchEnabledToggle => SetWatchEnabledToggle;
    internal ToggleSwitch StartPausedToggle => SetStartPausedToggle;
    internal NumberBox MaxRatioBox => SetMaxRatioBox;
    internal NumberBox MaxSeedMinsBox => SetMaxSeedMinsBox;
    internal NumberBox GlobalDownBox => SetGlobalDownBox;
    internal NumberBox GlobalUpBox => SetGlobalUpBox;
    internal NumberBox AltDownBox => SetAltDownBox;
    internal NumberBox AltUpBox => SetAltUpBox;
    internal ToggleSwitch AltSchedToggle => SetAltSchedToggle;
    internal NumberBox PortBox => SetPortBox;
    internal NumberBox MaxPeersBox => SetMaxPeersBox;
    internal ToggleSwitch UpnpToggle => SetUpnpToggle;
    internal ToggleSwitch DhtToggle => SetDhtToggle;
    internal ToggleSwitch UtpToggle => SetUtpToggle;
    internal ToggleSwitch LsdToggle => SetLsdToggle;
    internal TextBox ProxyBox => SetProxyBox;
    internal TextBox BlocklistBox => SetBlocklistBox;
    internal ToggleSwitch RssAutoToggle => SetRssAutoToggle;
    internal TextBox DefaultTrackersBox => SetDefaultTrackersBox;
    internal TextBlock TrackersFeedback => SetTrackersFeedback;
    internal ComboBox LanguageBox => SetLanguageBox;
    internal ToggleSwitch StartupToggle => SetStartupToggle;
    internal ToggleSwitch CloseToTrayToggle => SetCloseToTrayToggle;
    internal ToggleSwitch ConfirmDeleteToggle => SetConfirmDeleteToggle;
    internal ToggleSwitch NotifyToggle => SetNotifyToggle;
    internal Button SaveButton => SaveSettingsBtn;
    internal TextBlock SavedHint => SettingsSavedHint;
    internal StackPanel AppearanceHost => SettingsAppearanceHost;

    internal void ApplyLocalization()
    {
        SettingsPageTitle.Text = L10n.Get("nav_settings");
        SettingsPageSubtitle.Text = L10n.Get("set_subtitle");
        SetDownloadsHeader.Text = L10n.Get("set_downloads_hdr");
        SetSavePathLabel.Text = L10n.Get("set_save_path");
        SetBrowseSaveBtn.Content = L10n.Get("btn_browse");
        SetWatchFolderLabel.Text = L10n.Get("set_watch_folder");
        SetBrowseWatchBtn.Content = L10n.Get("btn_browse");
        SetWatchEnabledLabel.Text = L10n.Get("set_watch_enabled");
        SetStartPausedLabel.Text = L10n.Get("set_start_paused");
        SetMaxRatioLabel.Text = L10n.Get("set_max_ratio");
        SetMaxSeedMinsLabel.Text = L10n.Get("set_max_seed_mins");
        SetSpeedHeader.Text = L10n.Get("set_speed_hdr");
        SetGlobalDownLabel.Text = L10n.Get("set_global_down");
        SetGlobalUpLabel.Text = L10n.Get("set_global_up");
        SetAltDownLabel.Text = L10n.Get("set_alt_down");
        SetAltUpLabel.Text = L10n.Get("set_alt_up");
        SetAltSchedLabel.Text = L10n.Get("set_alt_sched");
        SetConnectionHeader.Text = L10n.Get("set_conn_hdr");
        SetPortLabel.Text = L10n.Get("set_port");
        SetMaxPeersLabel.Text = L10n.Get("set_max_peers");
        SetUpnpLabel.Text = L10n.Get("set_upnp");
        SetDhtLabel.Text = L10n.Get("set_dht");
        SetUtpLabel.Text = L10n.Get("set_utp");
        SetLsdLabel.Text = L10n.Get("set_lsd");
        SetProxyLabel.Text = L10n.Get("set_proxy");
        SetBlocklistLabel.Text = L10n.Get("set_blocklist");
        SetRssAutoLabel.Text = L10n.Get("set_rss_auto");
        SetTrackersHeader.Text = L10n.Get("set_trackers_hdr");
        SetTrackersDesc.Text = L10n.Get("set_trackers_desc");
        SetLoadPublicTrackersBtn.Content = L10n.Get("set_load_public_trackers");
        SetApplyTrackersAllBtn.Content = L10n.Get("set_apply_trackers_all");
        SetBehaviorHeader.Text = L10n.Get("set_behavior_hdr");
        SetLanguageLabel.Text = L10n.Get("set_language");
        SetStartupLabel.Text = L10n.Get("set_startup");
        SetCloseToTrayLabel.Text = L10n.Get("set_close_tray");
        SetConfirmDeleteLabel.Text = L10n.Get("set_confirm_del");
        SetNotifyLabel.Text = L10n.Get("set_notify");
        RegisterAssocBtn.Content = L10n.Get("set_assoc_btn");
        SaveSettingsBtn.Content = L10n.Get("btn_save");
    }

    private void SetBrowseSaveBtn_Click(object sender, RoutedEventArgs e) => BrowseSaveClicked?.Invoke(sender, e);
    private void SetBrowseWatchBtn_Click(object sender, RoutedEventArgs e) => BrowseWatchClicked?.Invoke(sender, e);
    private void SetLoadPublicTrackersBtn_Click(object sender, RoutedEventArgs e) => LoadPublicTrackersClicked?.Invoke(sender, e);
    private void SetApplyTrackersAllBtn_Click(object sender, RoutedEventArgs e) => ApplyTrackersAllClicked?.Invoke(sender, e);
    private void SetLanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => LanguageSelectionChanged?.Invoke(sender, e);
    private void SetStartupToggle_Toggled(object sender, RoutedEventArgs e) => StartupToggled?.Invoke(sender, e);
    private void RegisterAssocBtn_Click(object sender, RoutedEventArgs e) => RegisterAssocClicked?.Invoke(sender, e);
    private void SaveSettingsBtn_Click(object sender, RoutedEventArgs e) => SaveSettingsClicked?.Invoke(sender, e);
}
