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
var cc = markup.Descendants(ui + "Button").Single(e => (string?)e.Attribute(xaml + "Name") == "SubtitlesButton");
Check((string?)cc.Attribute("Click") == "SubtitlesButtonClicked" &&
    (string?)cc.Attribute("Visibility") == "Collapsed" &&
    (string?)cc.Attribute("HorizontalAlignment") == "Right",
    "Subtitle entry point must be routed and positioned independently of native transport");

// Audio recovery must never replace a valid track or select a nonexistent one.
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(0, -1) is null, "Video-only sources must not select a nonexistent audio track");
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(1, -1) == 0, "Late audio track must be selected");
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(2, 9) == 0, "Removed audio track must recover");
Check(Open_Stream.Services.AudioTrackSelection.FallbackIndex(3, 2) is null, "User-selected audio track must survive buffering");
Console.WriteLine("Player loading, command interop and UI structure regression tests passed");
