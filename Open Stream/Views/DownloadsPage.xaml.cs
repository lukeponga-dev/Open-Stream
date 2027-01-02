// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Models;
using Open_Stream.Services;
using Open_Stream.ViewModels;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;
using Windows.Media.Core;

namespace Open_Stream.Views;

internal sealed record PendingDownload(Uri Source, string Title);

public sealed partial class DownloadsPage : Page
{
    private readonly DownloadsViewModel model = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private CancellationTokenSource life = new();
    private PendingDownload? pending;
    private bool busy, allowed;
    private DownloadItem? Current => model.Items.ElementAtOrDefault(Jobs.SelectedIndex);

    public DownloadsPage()
    {
        InitializeComponent();
        timer.Tick += Refresh;
    }

    // Stack the server fields when the page is too narrow for one connection row.
    private void DownloadsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var width = Math.Max(1, e.NewSize.Width);
        var compact = width < 720;
        // Keep Downloads controls inside the TV-safe area used by the other Xbox pages.
        if (App.IsXbox && Frame?.Tag is ShellPage tv)
            DownloadsRoot.Padding = new Thickness(16, tv.TvInsets.Top, tv.TvInsets.Right, tv.TvInsets.Bottom);
        else
            DownloadsRoot.Padding = new Thickness(compact ? 16 : 32);
        DownloadsHeading.FontSize = compact ? 26 : 34;
        ConnectBar.ColumnDefinitions[1].Width = compact ? new GridLength(0) : new GridLength(210);
        ConnectBar.ColumnDefinitions[2].Width = compact ? new GridLength(0) : GridLength.Auto;
        Grid.SetColumn(Address, 0);
        Grid.SetRow(Address, 0);
        Grid.SetColumnSpan(Address, compact ? 3 : 1);
        Grid.SetColumn(Token, compact ? 0 : 1);
        Grid.SetRow(Token, compact ? 1 : 0);
        Grid.SetColumnSpan(Token, compact ? 3 : 1);
        Grid.SetColumn(Save, compact ? 0 : 2);
        Grid.SetRow(Save, compact ? 2 : 0);
        Grid.SetColumnSpan(Save, compact ? 3 : 1);
        Save.HorizontalAlignment = compact ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        DownloadActions.Orientation = width < 420 ? Orientation.Vertical : Orientation.Horizontal;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        life = new();
        var ct = life.Token;
        pending = e.Parameter as PendingDownload;
        Address.Text = DownloadService.Server.Address;
        Save.IsEnabled = false;
        try
        {
            var access = await DownloadService.HasAccess();
            if (ct.IsCancellationRequested) return;
            allowed = Save.IsEnabled = access;
            if (!access) { Notice.Text = "Downloads require Open Stream Premium."; return; }
            if (pending != null)
            {
                Add.Content = "Download " + pending.Title + " from " + pending.Source.Host;
                Add.Visibility = Visibility.Visible;
            }
            await Update();
        }
        catch { Notice.Text = "Could not check the Store licence."; }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        timer.Stop();
        life.Cancel();
        Video.Source = null;
        Overlay.Visibility = Visibility.Collapsed;
    }

    private void Selected(object sender, SelectionChangedEventArgs e)
    {
        var command = Current == null ? null : DownloadsViewModel.Command(Current.Status);
        Run.Content = command ?? "Select a download";
        Run.IsEnabled = command != null;
        CancelJob.IsEnabled = command is "pause" or "resume";
    }

    private async void Connect(object sender, RoutedEventArgs e)
    {
        if (!allowed || busy) return;
        try { DownloadService.Server.Save(Address.Text, Token.Password); Token.Password = ""; }
        catch { Notice.Text = "Check the HTTPS address and server token."; return; }
        Jobs.Items.Clear();
        await Update();
    }

    private async void Refresh(object? sender, object e) => await Update();
    private async void Enqueue(object sender, RoutedEventArgs e) => await Update("add");
    private async void Execute(object sender, RoutedEventArgs e) => await Update(Run.Content as string);
    private async void Cancel(object sender, RoutedEventArgs e) => await Update("cancel");
    internal bool CloseOverlay()
    {
        if (Overlay.Visibility != Visibility.Visible) return false;
        CloseVideo(CloseVideoButton, new RoutedEventArgs());
        return true;
    }

    private void DownloadsPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.GamepadB or VirtualKey.Escape && CloseOverlay())
            e.Handled = true;
    }

    private void CloseVideo(object sender, RoutedEventArgs e)
    {
        Video.Source = null;
        Overlay.Visibility = Visibility.Collapsed;
        Run.Focus(FocusState.Keyboard);
    }

    // Ignore overlapping polls and never automatically retry a mutation.
    private async Task Update(string? action = null)
    {
        var ct = life.Token;
        if (!allowed || busy || ct.IsCancellationRequested) return;
        if (DownloadService.Server.Address == "") { Notice.Text = "Connect your download server first."; return; }
        busy = true;
        timer.Stop();
        try
        {
            if (action == "add" && pending != null)
            {
                await DownloadService.Queue.Add(pending.Source, pending.Title, ct);
                pending = null;
                Add.Visibility = Visibility.Collapsed;
            }
            else if (action != null && Current is { } job)
            {
                var result = await DownloadService.Queue.Action(job, action, ct);
                if (action == "play" && !ct.IsCancellationRequested)
                {
                    var ticket = result.GetProperty("ticket").GetGuid();
                    Video.Source = MediaSource.CreateFromUri(new Uri(DownloadService.Server.Address + "/media/" + ticket));
                    Overlay.Visibility = Visibility.Visible;
                    CloseVideoButton.Focus(FocusState.Keyboard);
                }
            }
            var id = Current?.Id;
            await model.Refresh(ct);
            if (ct.IsCancellationRequested) return;
            while (Jobs.Items.Count > model.Items.Length) Jobs.Items.RemoveAt(Jobs.Items.Count - 1);
            for (int i = 0; i < model.Items.Length; i++)
            {
                var label = DownloadsViewModel.Label(model.Items[i]);
                if (i == Jobs.Items.Count) Jobs.Items.Add(label);
                else if (!Equals(Jobs.Items[i], label)) Jobs.Items[i] = label;
            }
            Jobs.SelectedIndex = model.Items.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(model.Items, j => j.Id == id));
            Selected(Jobs, null!);
            Notice.Text = model.Items.Length == 0 ? "No downloads yet. Choose Download on a direct stream." : "Server queue";
            timer.Start();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (System.Net.Http.HttpRequestException ex) { Notice.Text = $"Request failed {ex.StatusCode}. Check connection, token and allowed sources."; }
        catch { Notice.Text = "Could not update downloads. Check the server settings and refresh."; }
        finally { busy = false; }
    }
}
