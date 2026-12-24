// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Xml.Linq;
using Open_Stream.Models;
using Open_Stream.ViewModels;
using Windows.UI.Xaml;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var library = new LibraryViewModel();
var notifications = new List<string?>();
library.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

// Do not flash an empty message before the first library refresh has finished.
Check(library.EmptyVisibility == Visibility.Collapsed, "Unloaded library must hide empty notice");
library.UpdateItemCount(12);
Check(library.EmptyVisibility == Visibility.Collapsed, "Saved titles must hide empty notice");
library.UpdateItemCount(0);
Check(library.EmptyVisibility == Visibility.Visible, "Removing the final title must reveal empty notice");
library.UpdateItemCount(1);
Check(library.EmptyVisibility == Visibility.Collapsed, "Adding or syncing a title must hide empty notice");
Check(notifications.Count == 2 && notifications.All(name => name == nameof(library.EmptyVisibility)),
    "Empty state changes must notify the compiled XAML binding");

// Catch the original bug: a static TextBlock bypassing the view model's calculated state.
using var stream = typeof(LibraryViewModel).Assembly.GetManifestResourceStream("MainPage.xaml")!;
var markup = XDocument.Load(stream);
XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
var notice = markup.Descendants(ui + "TextBlock").Single(element =>
    (string?)element.Attribute(x + "Name") == "EmptyLibraryText");
Check((string?)notice.Attribute("Visibility") == "{x:Bind ViewModel.Library.EmptyVisibility, Mode=OneWay}",
    "The library notice must observe the calculated visibility");
// Refresh populates Items through the injected loader and drives the empty state.
var saved = new List<MetaItem> { new() { Id = "tt1", Type = "movie" }, new() { Id = "tt2", Type = "series" } };
var refreshing = new LibraryViewModel(() => saved);
refreshing.Refresh();
Check(refreshing.Items.Count == 2 && refreshing.EmptyVisibility == Visibility.Collapsed,
    "Refresh must populate Items and hide the empty notice");
var first = refreshing.Items[0];
refreshing.Refresh(preserveUnchangedItems: true);
Check(ReferenceEquals(first, refreshing.Items[0]),
    "Preserving refresh must leave unchanged items (and focus) intact");
saved.Clear();
refreshing.Refresh();
Check(refreshing.Items.Count == 0 && refreshing.EmptyVisibility == Visibility.Visible,
    "Refreshing an emptied library must reveal the empty notice");

// Playback Lab URL validation lives in the view model.
Check(refreshing.TryParseDirectUrl(out var fixture) && fixture!.Scheme == "https",
    "Default Playback Lab fixture URL must validate");
refreshing.DirectUrl = "not a url";
Check(!refreshing.TryParseDirectUrl(out _), "Non-URL Playback Lab input must be rejected");
refreshing.DirectUrl = "ftp://example.com/movie.mp4";
Check(!refreshing.TryParseDirectUrl(out _), "Non-HTTP Playback Lab URL must be rejected");

Console.WriteLine("Library empty-state regression tests passed");