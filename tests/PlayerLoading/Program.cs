// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Globalization;
using System.Xml.Linq;
using Open_Stream.ViewModels;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

// Episode boundaries must never wrap to the first item or guess an unknown ID.
string[] queueIds = { "show:1:9", "show:2:1" };
Check(Open_Stream.Services.InterfacePreferences.NextEpisode(queueIds,queueIds[0]) == queueIds[1], "Next season");
Check(Open_Stream.Services.InterfacePreferences.NextEpisode(queueIds,queueIds[1]) == null, "End of series");
Check(Open_Stream.Services.InterfacePreferences.NextEpisode(queueIds,"unknown") == null, "No guessed episode");
Check(Open_Stream.Services.InterfacePreferences.Rating("8.5") > Open_Stream.Services.InterfacePreferences.Rating("N/A"), "Ratings order");
Check(Open_Stream.Services.InterfacePreferences.Rating("NaN") == -1, "NaN rating");
Check(Open_Stream.Services.InterfacePreferences.Year("2025-09-21") == 2025, "ISO release date");
Check(Open_Stream.Services.InterfacePreferences.Year(null) == 0, "Unknown release date");

var state = new PlayerViewModel();
var notifications = new List<string?>();
state.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

// A remote service may provide no progress value during preparation.
state.SetLoadingProgress(null, "Player buffer", "Waiting for data");
Check(state.LoadingIndeterminate && state.LoadingProgress == 0 &&
    state.LoadingProgressLabel == "Waiting for data", "Unknown progress must be indeterminate");

// A local startup buffer or native player can provide actual progress.
state.SetLoadingProgress(35.4, "Initial buffer", "Waiting");
Check(!state.LoadingIndeterminate && state.LoadingProgress == 35.4 &&
    state.LoadingProgressLabel == "Initial buffer 35%", "Measured progress was not displayed");
Check(notifications.Contains(nameof(state.LoadingIndeterminate)) &&
    notifications.Contains(nameof(state.LoadingProgress)) &&
    notifications.Contains(nameof(state.LoadingProgressLabel)), "Progress changes must notify XAML bindings");

state.SetLoadingProgress(125, "Player buffer", "Waiting");
Check(state.LoadingProgress == 100, "Progress must be bounded to 100%");
state.SetLoadingProgress(-5, "Player buffer", "Waiting");
Check(state.LoadingProgress == 0, "Progress must not be negative");

// A new operation must not retain a previous operation's percentage.
state.SetLoadingProgress(null, "Player buffer", "Opening media");
Check(state.LoadingIndeterminate && state.LoadingProgress == 0 &&
    state.LoadingProgressLabel == "Opening media", "Loading stage retained stale progress");

state.SetLoadingProgress(double.NaN, "Player buffer", "Unknown");
Check(state.LoadingIndeterminate, "NaN cannot be displayed as progress");
state.SetLoadingProgress(double.PositiveInfinity, "Player buffer", "Unknown");
Check(state.LoadingIndeterminate, "Infinity cannot be displayed as progress");

// Regression: native XAML must not marshal managed RelayCommand instances through Button.Command.
// Scalar loading values still use compiled bindings, while routed clicks execute commands in managed code.
using var markupStream = typeof(PlayerViewModel).Assembly.GetManifestResourceStream("PlayerPage.xaml")
    ?? throw new InvalidOperationException("Player XAML regression fixture is missing");
var markup = XDocument.Load(markupStream);
XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
var callbacks = new Dictionary<string, string>
{
    ["BackSourcesButton"] = "BackCommandClicked",
    ["PlayPauseButton"] = "PlayPauseClicked",
    ["RewindButton"] = "RewindClicked",
    ["ForwardButton"] = "ForwardClicked",
    ["MuteButton"] = "MuteCommandClicked"
};
foreach (var (name, callback) in callbacks)
{
    var button = markup.Descendants(ui + "Button").Single(e => (string?)e.Attribute(xaml + "Name") == name);
    Check(button.Attribute("Command") is null && (string?)button.Attribute("Click") == callback,
        $"{name} must execute its command without WinRT marshalling");
}
var title = markup.Descendants(ui + "TextBlock").Single(e => (string?)e.Attribute(xaml + "Name") == "LoadingTitle");
Check((string?)title.Attribute("Text") == "{x:Bind ViewModel.Title, Mode=OneWay}", "Loading title must retain its compiled binding");

// Keep all essential loading information visible through compiled scalar bindings.
var loading = markup.Descendants(ui + "Grid").Single(e => (string?)e.Attribute(xaml + "Name") == "LoadingArtwork");
foreach (var property in new[] { "LoadingStage", "LoadingDetail", "LoadingProgressLabel", "LoadingElapsed" })
    Check(loading.Descendants(ui + "TextBlock").Any(e => (string?)e.Attribute("Text") == $"{{x:Bind ViewModel.{property}, Mode=OneWay}}"),
        $"Loading screen lost the {property} binding");
var progress = loading.Descendants(ui + "ProgressBar").Single();
Check((string?)progress.Attribute("Value") == "{x:Bind ViewModel.LoadingProgress, Mode=OneWay}"
    && (string?)progress.Attribute("IsIndeterminate") == "{x:Bind ViewModel.LoadingIndeterminate, Mode=OneWay}",
    "Loading indicator must retain measured and unknown progress support");
var hint = loading.Descendants(ui + "TextBlock").Single(e => (string?)e.Attribute(xaml + "Name") == "LoadingFailureHint");
Check((string?)hint.Attribute("Visibility") == "Collapsed", "Failure hint must not appear during normal loading");

// Six speed buttons need bounded rows, not a single overflowing horizontal strip.
var speedGrid = markup.Descendants(ui + "Grid").Single(e => (string?)e.Attribute(xaml + "Name") == "PlaybackSpeedOptions");
Check(speedGrid.Descendants(ui + "RowDefinition").Count() * speedGrid.Descendants(ui + "ColumnDefinition").Count() >= 6,
    "Playback speed grid must have room for all six choices");
Check(markup.Descendants(ui + "Button").Any(e => (string?)e.Attribute("Click") == "ClosePlaybackOptionsClicked"),
    "Playback options need a visible close action");

var rebuffer = markup.Descendants(ui + "Border").Single(e => (string?)e.Attribute(xaml + "Name") == "RebufferIndicator");
Check((string?)rebuffer.Attribute("IsHitTestVisible") == "False" &&
    (string?)rebuffer.Attribute("Visibility") == "Collapsed" &&
    rebuffer.Descendants(ui + "ProgressRing").Any(), "Rebuffer indicator must be non-interactive and hidden by default");
var subtitleSurface = markup.Descendants(ui + "Border").Single(e => (string?)e.Attribute(xaml + "Name") == "ExternalSubtitleSurface");
Check((string?)subtitleSurface.Attribute("IsHitTestVisible") == "False", "Subtitles must not steal controller focus");
// The custom 10-foot chrome replaces native transport controls.
var player = markup.Descendants(ui + "MediaPlayerElement").Single(e => (string?)e.Attribute(xaml + "Name") == "Player");
Check((string?)player.Attribute("AreTransportControlsEnabled") == "False" && (string?)player.Attribute("IsTabStop") == "True",
    "Native transport controls must stay disabled and the video must accept focus when the chrome hides");
var chrome = markup.Descendants(ui + "Grid").Single(e => (string?)e.Attribute(xaml + "Name") == "PlayerChrome");
Check((string?)chrome.Attribute("Visibility") == "Collapsed", "Playback chrome must be hidden until media is ready");
var controls = chrome.Descendants(ui + "Grid").Single(e => (string?)e.Attribute(xaml + "Name") == "PlaybackControls");
foreach (var (name, callback) in new Dictionary<string, string>
{
    ["RewindButton"] = "RewindClicked",
    ["PlayPauseButton"] = "PlayPauseClicked",
    ["ForwardButton"] = "ForwardClicked",
    ["SubtitlesButton"] = "SubtitlesButtonClicked",
    ["OptionsButton"] = "OptionsButtonClicked",
    ["MuteButton"] = "MuteCommandClicked"
})
{
    var button = controls.Descendants(ui + "Button").SingleOrDefault(e => (string?)e.Attribute(xaml + "Name") == name);
    Check(button is not null && (string?)button.Attribute("Click") == callback && button.Attribute("Command") is null,
        $"{name} must be a routed transport-bar button");
    Check(!string.IsNullOrWhiteSpace((string?)button!.Attribute(XName.Get("AutomationProperties.Name"))),
        $"Icon-only {name} needs an accessible name");
}
Check(controls.Descendants(ui + "Slider").Any(e => (string?)e.Attribute(xaml + "Name") == "PlaybackProgressSlider"),
    "Seek slider must live in the transport bar");
var header = markup.Descendants(ui + "StackPanel").Single(e => (string?)e.Attribute(xaml + "Name") == "HeaderBar");
Check(!IsInside(header, "PlayerChrome") && header.Descendants(ui + "Button").Any(e => (string?)e.Attribute(xaml + "Name") == "BackSourcesButton"),
    "Back must stay outside the chrome so it remains reachable while loading");
var statusOverlay = header.Descendants(ui + "Border").Single(e => (string?)e.Attribute(xaml + "Name") == "StatusOverlay");
Check((string?)statusOverlay.Attribute("IsHitTestVisible") == "False", "Title header must not intercept input");

static bool IsInside(XElement element, string ancestorName) =>
    element.Ancestors().Any(a => (string?)a.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == ancestorName);

// Icon glyphs follow playback state.
var glyphs = new PlayerViewModel();
Check(glyphs.PlayPauseGlyph == PlayerViewModel.PauseGlyph && glyphs.MuteGlyph == PlayerViewModel.VolumeGlyph,
    "Transport glyphs must default to the playing, unmuted state");
glyphs.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
glyphs.PlayPauseGlyph = PlayerViewModel.PlayGlyph;
glyphs.MuteGlyph = PlayerViewModel.MutedGlyph;
Check(notifications.Contains(nameof(glyphs.PlayPauseGlyph)) && notifications.Contains(nameof(glyphs.MuteGlyph)),
    "Glyph changes must notify XAML bindings");

// Audio recovery must never replace a valid track or select a nonexistent one.
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(0, -1) is null, "Video-only sources must not select a nonexistent audio track");
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(1, -1) == 0, "Late audio track must be selected");
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(2, 9) == 0, "Removed audio track must recover");
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(3, 2) is null, "User-selected audio track must survive buffering");
Check(!Open_Stream.Services.StreamAudioSupport.PreferSoftwareAudio(
    "https://open-stream-certification.vercel.app/media/BigBuckBunny_320x180.mp4", null, null, null, null),
    "Authorised AAC MP4 fixtures must stay on the native decoder");
Check(!Open_Stream.Services.StreamAudioSupport.PreferSoftwareAudio(
    "https://stremio.tail2b8f8b.ts.net/stream/file.mp4", "Episode.mp4", null, null, null),
    "A ts.net host must not be treated as an MPEG-TS container");
Check(Open_Stream.Services.StreamAudioSupport.PreferSoftwareAudio(
    "https://example.test/stream", "Episode.DDP2.0.mp4", null, null, null),
    "DDP labels must start with software audio even in MP4");
Check(Open_Stream.Services.StreamAudioSupport.PreferSoftwareAudio(
    "https://example.test/stream", "Night.Of.The.Living.Dead.1968.1080p.WEB-DL.DDP2.0.H.264.mkv", null, null, null),
    "DDP MKV streams must start with software audio");
Check(Open_Stream.Services.StreamAudioSupport.PreferSoftwareAudio(
    "https://example.test/file.mkv", null, null, null, null),
    "Matroska URLs must start with software audio");
Check(!Open_Stream.Services.StreamAudioSupport.NativeSubtypeNeedsSoftware("AAC"),
    "Native AAC must not force a software retry");
Check(Open_Stream.Services.StreamAudioSupport.NativeSubtypeNeedsSoftware("EAC3"),
    "Native EAC3 must request a software retry");
Check(!Open_Stream.Services.StreamAudioSupport.NativeSubtypeNeedsSoftware(null),
    "Unknown native subtypes must wait for a later audio notification");
foreach (var (width, columns) in new[] { (320, 1), (479, 1), (480, 2), (759, 2), (760, 3), (1280, 3) })
    Check(Open_Stream.Services.TvLayout.DiscoverColumns(width) == columns, $"Discover filters at {width}px");

// Discover is denser than Home: at 1280 effective pixels, sixteen titles wrap into seven, seven and two.
Check(Open_Stream.Services.TvLayout.DiscoverRowEdges(6, 16, 1280) == (true, false), "Up should reach filters");
Check(Open_Stream.Services.TvLayout.DiscoverRowEdges(13, 16, 1280) == (false, false), "Keep navigation inside middle rows");
Check(Open_Stream.Services.TvLayout.DiscoverRowEdges(14, 16, 1280) == (false, true), "Partial final row should reach Load more");
Check(Open_Stream.Services.TvLayout.DiscoverRowEdges(0, 1, 720) == (true, true), "Single poster needs both exits");

foreach (var width in new[] { 280d, 320d, 480d, 720d, 960d, 1280d, 1920d })
{
    var columns = Open_Stream.Services.TvLayout.GetDiscoverGridColumnCount(width);
    var cardWidth = Open_Stream.Services.TvLayout.GetDiscoverGridCardWidth(width);
    Check(columns >= Open_Stream.Services.TvLayout.GetHomeGridColumnCount(width), "Discover should remain at least as dense as Home");
    Check(cardWidth > 0 && columns * cardWidth <= width + 0.01, "Discover posters must fit the viewport");
}

// A short window or a zoomed-in TV should retain the full poster grid.
Check(!Open_Stream.Services.TvLayout.FitsDiscoverPreview(1019, 720), "Hide preview at narrow widths");
Check(!Open_Stream.Services.TvLayout.FitsDiscoverPreview(1280, 489), "Hide preview on short screens");
Check(Open_Stream.Services.TvLayout.FitsDiscoverPreview(1020, 490), "Show preview when both dimensions fit");
Check(!Open_Stream.Services.TvLayout.FitsDiscoverPreview(double.NaN, 720), "Ignore unmeasured viewports");

var wideHero = Open_Stream.Services.TvLayout.GetDetailsHeroLayout(1280, 720);
Check(wideHero.ShowPoster && !wideHero.StackActions && wideHero.TitleSize >= 36, "Wide details should show a poster and large title");
Check(wideHero.PosterHeight >= 260 && wideHero.CopyWidth <= 780, "Wide details hero should stay cinematic and readable");
var seriesHero = Open_Stream.Services.TvLayout.GetDetailsHeroLayout(1280, 720, true);
Check(seriesHero.ShowPoster && seriesHero.PosterHeight < wideHero.PosterHeight && seriesHero.SynopsisLines == 2,
    "Series details should keep a shorter hero so the title and episodes stay on screen");
var narrowHero = Open_Stream.Services.TvLayout.GetDetailsHeroLayout(560, 480);
Check(!narrowHero.ShowPoster && narrowHero.StackActions, "Narrow details should stack actions and hide the poster");
Check(narrowHero.SynopsisLines == 2, "Short details windows should keep a compact synopsis");
Check(Open_Stream.Services.TvLayout.GetDetailsHeroLayout(double.NaN, 720).TitleSize >= 28, "Unmeasured details still get a readable title");

// Exercise window widths in effective pixels; wrapped posters must fit available space.
foreach (var (width, expectedColumns) in new[] { (280d, 1), (320d, 2), (480d, 3), (720d, 4), (960d, 4), (1280d, 5) })
{
    var columns = Open_Stream.Services.TvLayout.GetHomeGridColumnCount(width);
    var cardWidth = Open_Stream.Services.TvLayout.GetHomeGridCardWidth(width);
    Check(columns == expectedColumns, $"Unexpected grid column count at {width}px");
    Check(cardWidth > 0 && columns * cardWidth + (columns - 1) * 28 <= width + 0.01,
        $"Poster grid overflow at {width}px");
}
// Check Xbox effective pixels, including the 200% scale of a 1080p display.
foreach (var (width, height) in new[] { (960d, 540d), (1280d, 720d), (1920d, 1080d) })
{
    var (horizontal, vertical) = Open_Stream.Services.TvLayout.XboxInsets(width, height);
    Check(horizontal >= width * 0.05 && vertical >= height * 0.05, "Xbox overscan");
    var (button, gap) = Open_Stream.Services.TvLayout.XboxRailLayout(height - 2 * vertical, 8);
    Check(button >= 44 && gap >= 6 && 44 + 8 * button + 7 * gap <= height - 2 * vertical + 0.01,
        $"All eight navigation targets should fit at {width}px");
    var shelf = width - 2 * horizontal - 68 - 16;
    var card = Open_Stream.Services.TvLayout.XboxShelfWidth(shelf);
    Check(card >= 180 && Math.Abs(shelf / card - Math.Round(shelf / card)) < 0.01,
        $"Home should show complete cards at {width}px");
}
foreach (var height in new[] { 360d, 480d, 640d, 800d })
{
    var (button, gap) = Open_Stream.Services.TvLayout.DesktopRailLayout(height, 8);
    Check(button >= 44 && gap >= 4, $"Desktop rail targets stay usable at {height}px");
    if (height >= 400)
        Check(8 * button + 7 * gap <= height + 0.01, $"Desktop rail should fit eight destinations at {height}px");
}
// Interface zoom must reflow the viewport instead of resizing content outside the screen.
foreach (var zoom in new[] { 75, 100, 125, 150, 175 })
{
    var (width, height) = Open_Stream.Services.InterfacePreferences.LayoutViewport(1920, 1080, zoom);
    Check(Math.Abs(width * zoom / 100 - 1920) < 0.01 && Math.Abs(height * zoom / 100 - 1080) < 0.01,
        $"Zoom {zoom}% should fit the physical viewport");
}
Check(Open_Stream.Services.InterfacePreferences.NormalizeZoom(999) == 100, "Invalid stored zoom must reset");
Check(Open_Stream.Services.InterfacePreferences.NormalizeTheme("Unknown") == "System", "Invalid stored theme must reset");
Check(Open_Stream.Services.InterfacePreferences.NormalizeTheme("Light") == "Light", "Light theme should survive");
Check(Open_Stream.Services.InterfacePreferences.IncludesCatalog(null, "movies"), "Automatic Spotlight includes all");
Check(!Open_Stream.Services.InterfacePreferences.IncludesCatalog(new HashSet<string>(), "movies"), "Empty Spotlight excludes all");
Check(Open_Stream.Services.InterfacePreferences.IncludesCatalog(new HashSet<string> { "series" }, "series"), "Selected catalogue included");
Check(!Open_Stream.Services.InterfacePreferences.IncludesCatalog(new HashSet<string> { "series" }, "movies"), "Unselected catalogue excluded");

Console.WriteLine("Player loading, command interop, responsive layout and UI structure regression tests passed");
