// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Xml.Linq;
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
Console.WriteLine("Library empty-state regression tests passed");