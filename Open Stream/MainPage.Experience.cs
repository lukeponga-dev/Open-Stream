// Open Stream | GPL-3.0-only
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.System;
using Open_Stream.Services;
using Open_Stream.Models;
namespace Open_Stream;

public sealed partial class MainPage
{
    // Build each group from the current account snapshot without firing change handlers.
    private void BuildExperiencePreferences()
    {
        foreach (var panel in new[]{Options2,Options3,Options4,Options5,Options6,Options7,Options8,Options9})
            while (panel.Children.Count > 0 && panel.Children.Last() is FrameworkElement { Tag: "dynamic" })
                panel.Children.RemoveAt(panel.Children.Count - 1);
        void Note(StackPanel panel, string text) => panel.Children.Add(new TextBlock {
            Tag = "dynamic", Text = text, Style = (Style)Resources["DiscoverCaptionStyle"], Margin = new Thickness(0,4,0,4) });
        void ActionButton(StackPanel panel, string label, RoutedEventHandler action)
        {
            var button = new Button { Tag = "dynamic", Content = label, Style = (Style)Application.Current.Resources["TvButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 17 };
            button.Click += action;
            panel.Children.Add(button);
        }
        void Pick(StackPanel panel, string key, string label, params string[] choices)
        {
            // Use the same label/value alignment as Interface, even after a live zoom change.
            var row = new Grid { Tag = "dynamic", RowSpacing = 6, ColumnSpacing = 16, Padding = new Thickness(0,4,0,4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var title = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontSize = 18, VerticalAlignment = VerticalAlignment.Center };
            var box = new ComboBox { Style = (Style)Resources["DiscoverPickerStyle"],
                ItemsSource = choices, SelectedIndex = Math.Max(0,Array.IndexOf(choices, Experience.Get(key))) };
            box.SelectionChanged += (_, _) => {
                if (box.SelectedItem is not string value) return;
                Experience.Set(key,value);
                if (key == "Motion") UpdateMotion();
                if (key == "Contrast") Shell?.ApplyInterfacePreferences();
                if (key == "Avatar") UpdateProfileDisplayName(ProfileNameText.Text);
            };
            Windows.UI.Xaml.Automation.AutomationProperties.SetLabeledBy(box,title);
            row.Children.Add(title);
            row.Children.Add(box);
            row.SizeChanged += (_,args) => {
                bool stacked = args.NewSize.Width < 460;
                Grid.SetColumn(box, stacked ? 0 : 1);
                Grid.SetRow(box, stacked ? 1 : 0);
                box.Width = stacked ? double.NaN : 194;
                row.ColumnSpacing = stacked ? 0 : 16;
            };
            if (panel.Children.Count > 0)
                panel.Children.Add(new Border { Tag = "dynamic", Height = 1, Background = ThemePalette.Brush("SubtleBorderBrush",ActualTheme) });
            panel.Children.Add(row);
        }
        Pick(Options2,"Resume","Resume saved position","On","Off");
        Pick(Options2,"Autoplay","Play next episode after 10 seconds","Off","On");
        Pick(Options2,"Recovery","Try another source on failure","Off","On");
        Pick(Options2,"Quality","Preferred quality","Auto","4K","1080p","720p");
        Note(Options2,"Autoplay and recovery use the same source type as your selection.");
        string[] languages = { "Default", "English","Spanish","French","German","Portuguese","Italian","Japanese" };
        Pick(Options3,"Audio","Preferred audio language",languages);
        Note(Options3,"Use Options during playback to switch tracks or try compatibility audio.");
        Pick(Options4,"Captions","Preferred add-on subtitles",new[]{"Manual"}.Concat(languages.Skip(1)).ToArray());
        Pick(Options4,"Size","Text size","Medium","Small","Large","Extra large");
        Pick(Options4,"Colour","Text colour","White","Yellow","Cyan");
        Pick(Options4,"Background","Background","Dim","Clear","Black");
        Pick(Options4,"Delay","Delay in milliseconds","0","-2000","-1000","-500","-250","250","500","1000","2000");
        Note(Options4,"Style and timing apply to add-on subtitles. Embedded captions use system settings.");
        Note(Options5,$"Cache {PrototypeSettings.GetStreamingCache()}  ·  Torrent profile {PrototypeSettings.GetTorrentProfile()}");
        Note(Options5,"Buffer progress appears during playback when the source reports it.");
        ActionButton(Options6,"Sync Stremio add-ons",(s,e)=> { ShowAddons(s,e); SyncAddonsFromPage(s,e); });
        ActionButton(Options7,"Switch profile",(s,e)=> { ShowAccount(s,e); if (_isSignedIn) SwitchStremioProfile(s,e); });
        Pick(Options7,"Avatar","Local profile badge","Initials","Star","Diamond","Circle");
        Pick(Options8,"Contrast","High contrast","Off","On");
        Pick(Options8,"Motion","Reduce motion","Off","On");
        ActionButton(Options8,"Larger interface (125%)",(s,e)=> { InterfaceZoomPicker.SelectedIndex = 2; DisplayPreferences(0,true); });
        ActionButton(Options8,"System high contrast",async (_,_)=> await LaunchPreferenceAsync("ms-settings:easeofaccess-highcontrast"));
        var version = Windows.ApplicationModel.Package.Current.Id.Version;
        Note(Options9,$"Open Stream  {version.Major}.{version.Minor}.{version.Build}.{version.Revision}");
        ActionButton(Options9,"Open Microsoft Store for updates",async (_,_)=> await LaunchPreferenceAsync("ms-windows-store://pdp/?ProductId=9MTFZRW9BB6L"));
    }

    private async System.Threading.Tasks.Task LaunchPreferenceAsync(string uri)
    {
        try { if (await Launcher.LaunchUriAsync(new Uri(uri))) return; }
        catch (Exception ex) { DiagnosticsService.Current.Warn("settings",ex.GetType().Name); }
        await ShowErrorAsync("Unavailable","This device cannot open that page. Use system settings or the Store directly.");
    }

    // Persist opaque catalogue identifiers only. Unavailable providers retain their settings.
    private static string[] ShelfKeys(string key) => Experience.Get(key).Split(',',StringSplitOptions.RemoveEmptyEntries);
    private async void ArrangeHome(object sender, RoutedEventArgs e)
    {
        var snapshot = CatalogConfigurationKey();
        var owner = (Button)sender;
        owner.IsEnabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var catalogues = await GetInstalledCatalogsAsync(timeout.Token);
            if (snapshot != CatalogConfigurationKey() || SettingsPanel.Visibility != Visibility.Visible) return;
            var order = ShelfKeys("Order").ToList();
            var hidden = ShelfKeys("Hidden").ToHashSet();
            var list = new StackPanel { Spacing = 6 };
            foreach (var option in catalogues.DistinctBy(c => c.SelectionKey).OrderBy(c => ShelfRank(order,c.SelectionKey)).Take(50))
            {
                var row = new Grid { Tag = option.SelectionKey };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var check = new CheckBox { Content = new TextBlock {Text = option.Label+" ("+option.Catalog.Type+")",TextWrapping=TextWrapping.Wrap},
                    IsChecked = !hidden.Contains(option.SelectionKey), HorizontalAlignment = HorizontalAlignment.Stretch };
                var up = new Button { Content = "Move up", MinHeight = 44 };
                up.Click += (_,_) => {
                    int index = list.Children.IndexOf(row);
                    if (index <= 0) return;
                    list.Children.RemoveAt(index); list.Children.Insert(index-1,row); up.Focus(FocusState.Keyboard);
                };
                Grid.SetColumn(up,1); row.Children.Add(check); row.Children.Add(up); list.Children.Add(row);
            }
            if (list.Children.Count == 0) { SpotlightSettingsStatus.Text = "No catalogues available."; return; }
            var dialog = new ContentDialog { Title = "Visible Home shelves", RequestedTheme = ActualTheme,
                Content = new ScrollViewer {Content = list,MaxHeight = 360}, PrimaryButtonText="Save",SecondaryButtonText="Reset",CloseButtonText="Cancel" };
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.None || snapshot != CatalogConfigurationKey()) return;
            var keys = new List<string>();
            foreach (Grid row in list.Children)
            {
                var key = (string)row.Tag;
                keys.Add(key);
                if (((CheckBox)row.Children[0]).IsChecked == true) hidden.Remove(key); else hidden.Add(key);
            }
            Experience.Set("Order",result == ContentDialogResult.Secondary ? "" : string.Join(",",keys));
            Experience.Set("Hidden",result == ContentDialogResult.Secondary ? "" : string.Join(",",hidden.Take(50)));
            InvalidateSpotlight();
            SpotlightSettingsStatus.Text = "Home shelves updated.";
        }
        catch (Exception ex) { DiagnosticsService.Current.Warn("shelves",ex.GetType().Name); SpotlightSettingsStatus.Text = "Unable to load shelves. Try again."; }
        finally { owner.IsEnabled=true; }
    }
    private static int ShelfRank(List<string> order,string key) => order.Contains(key) ? order.IndexOf(key) : int.MaxValue;

    private Windows.UI.Xaml.Media.Animation.Storyboard? _pulse;
    private void UpdateMotion()
    {
        _pulse?.Stop();
        if (Experience.On("Motion") || HomeLoadingPanel.Visibility != Visibility.Visible || HomePanel.Visibility != Visibility.Visible) return;
        var pulse = new Windows.UI.Xaml.Media.Animation.DoubleAnimation { From=1,To=0.5,
            Duration = new Duration(TimeSpan.FromMilliseconds(850)), AutoReverse=true,
            RepeatBehavior=Windows.UI.Xaml.Media.Animation.RepeatBehavior.Forever };
        Windows.UI.Xaml.Media.Animation.Storyboard.SetTarget(pulse,MovieSkeletons);
        Windows.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(pulse,"Opacity");
        _pulse = new Windows.UI.Xaml.Media.Animation.Storyboard();
        _pulse.Children.Add(pulse); _pulse.Begin();
    }
}