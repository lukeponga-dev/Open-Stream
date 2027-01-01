// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Storage;
using Windows.System.Profile;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Open_Stream
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default <see cref="Application"/> class.
    /// </summary>
    sealed partial class App : Application
    {
        // Application-owned composition root; individual player scopes remain isolated.
        internal static Services.PlaybackServices PlaybackDependencies { get; } = new();
        internal static event Action? SavingPlayback;
        /// <summary>
        /// Initialize application XAML and register application-level error handling.
        /// </summary>
        public App()
        {
            // Background thread failures can bypass the XAML exception event.
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                WriteStartupCrash("Background", args.ExceptionObject as Exception);
            InitializeComponent();

            if (IsXbox)
            {
                try
                {
                    ApplicationView.PreferredLaunchWindowingMode = ApplicationViewWindowingMode.FullScreen;
                    RequiresPointerMode = ApplicationRequiresPointerMode.WhenRequested;
                }
                catch (Exception ex)
                {
                    WriteStartupCrash("App.ctor.XboxSetup", ex);
                }
            }

            Suspending += async (_, args) =>
            {
                var deferral = args.SuspendingOperation.GetDeferral();
                try
                {
                    SavingPlayback?.Invoke();
                    await Services.WatchHistoryStore.FlushAsync();
                    Services.DiagnosticsService.Current.Info("lifecycle", "Application suspended");
                }
                finally { deferral.Complete(); }
            };
            Resuming += (_, _) => Services.DiagnosticsService.Current.Info("lifecycle", "Application resumed");

            UnhandledException += (_, args) =>
            {
                if (args.Exception is OperationCanceledException)
                {
                    args.Handled = true;
                    return;
                }

                WriteStartupCrash("App.UnhandledException", args.Exception);
            };

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                WriteStartupCrash("TaskScheduler.UnobservedTaskException", args.Exception);
                args.SetObserved();
            };
        }

        /// <summary>
        /// Handle application launch and initialize the root navigation context.
        /// </summary>
        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            try
            {
                var frame = Window.Current.Content as Frame;
                if (frame is null)
                {
                    frame = new Frame
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        VerticalContentAlignment = VerticalAlignment.Stretch
                    };
                    frame.NavigationFailed += (_, navArgs) =>
                    {
                        WriteStartupCrash($"NavigationFailed:{navArgs.SourcePageType?.Name}", navArgs.Exception);
                    };
                    Window.Current.Content = frame;
                }

                if (frame.Content is null)
                {
                    frame.Navigate(typeof(ShellPage));
                }

                Window.Current.Activate();

                if (IsXbox)
                {
                    try
                    {
                        var view = ApplicationView.GetForCurrentView();
                        view.SetDesiredBoundsMode(ApplicationViewBoundsMode.UseCoreWindow);
                        view.TryEnterFullScreenMode();
                    }
                    catch (Exception ex)
                    {
                        WriteStartupCrash("App.OnLaunched.XboxView", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                WriteStartupCrash("App.OnLaunched", ex);
                throw;
            }
        }

        internal static bool IsXbox
        {
            get
            {
                try
                {
                    return string.Equals(AnalyticsInfo.VersionInfo.DeviceFamily, "Windows.Xbox", StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            }
        }

        // Cache only the page name so background failures never inspect the XAML tree.
        internal static volatile string ActivePage = "Startup";

        /// <summary>
        /// Persist startup failures to local application storage for diagnosis outside the debugger.
        /// </summary>
        internal static void WriteStartupCrash(string stage, Exception? ex)
        {
            try
            {
                var path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "startup_crash.log");
                // Keep one previous log and avoid writing exception messages containing provider URLs.
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                    File.Move(path, path + ".previous", true);
                var text = $"[{DateTime.UtcNow:O}] [{stage}] [{ActivePage}] {ex?.GetType().Name} 0x{ex?.HResult:X8}{Environment.NewLine}{ex?.StackTrace}{Environment.NewLine}";
                File.AppendAllText(path, text);
            }
            catch
            {
                // Ignore secondary file I/O failure during crash
            }
        }
    }
}

