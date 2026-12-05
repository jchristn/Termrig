namespace Termrig.App
{
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.ApplicationLifetimes;
    using Avalonia.Markup.Xaml;
    using Avalonia.Platform;
    using Avalonia.Threading;
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Termrig.App.Services;
    using Termrig.Core;
    using Termrig.Core.Services;
    using Termrig.App.Views;

    /// <summary>
    /// Termrig application bootstrapper.
    /// </summary>
    public partial class App : Application
    {
        #region Private-Members

        private readonly CrashLogStore _CrashLogStore = new CrashLogStore();
        private TermrigCommandServer? _CommandServer = null;
        private MainWindow? _MainWindow = null;
        private bool _CrashDetected = false;
        private IClassicDesktopStyleApplicationLifetime? _Desktop = null;
        private TrayMenu? _TrayMenu = null;
        private AboutWindow? _AboutWindow = null;
        private bool _TrayResident = false;

        #endregion

        /// <summary>
        /// Initialize application XAML.
        /// </summary>
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
            MacOSMenu.ApplyApplicationMenu(this);
            RegisterCrashHandlers();
        }

        /// <summary>
        /// Complete framework initialization.
        /// </summary>
        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                _Desktop = desktop;
                string[] args = desktop.Args ?? Array.Empty<string>();
                CommandLineCommand.TryParse(args, out CommandLineCommand? startupCommand);

                // Started at login: stay in the tray without showing the Profiles window, and keep running when
                // every window is closed.
                _TrayResident = args.Contains(StartupRegistration.TrayArgument, StringComparer.Ordinal);

                // Quitting is decided in ShutdownIfIdle, so closing the Profiles window can hide it instead.
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                MacOSDockIcon.TryApply();
                CreateTrayIcon();
                RegisterReopenHandler();

                if (_TrayResident)
                {
                    // Assigned after the lifetime starts, which would otherwise show it.
                    Dispatcher.UIThread.Post(delegate
                    {
                        desktop.MainWindow = CreateMainWindow(startupCommand);
                    });
                }
                else
                {
                    SplashWindow? splash = null;
                    splash = new SplashWindow(delegate
                    {
                        MainWindow main = CreateMainWindow(startupCommand);
                        desktop.MainWindow = main;
                        main.Show();
                        splash?.Close();
                    });
                    desktop.MainWindow = splash;
                }

                desktop.Exit += delegate
                {
                    if (!_CrashDetected && _MainWindow != null)
                    {
                        try
                        {
                            _MainWindow.MarkCleanShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
                        }
                        catch (Exception exception)
                        {
                            _CrashLogStore.Write("Termrig", "application", "Workspace recovery clean shutdown update failed.", exception.ToString());
                        }
                    }

                    _CommandServer?.Dispose();
                };
            }

            base.OnFrameworkInitializationCompleted();
        }

        /// <summary>
        /// Show and activate the Profiles window.
        /// </summary>
        internal void ShowMainWindow()
        {
            _MainWindow?.ShowAndActivate();
        }

        /// <summary>
        /// Show the About window, or bring it forward if it is already open.
        /// </summary>
        internal void ShowAbout()
        {
            if (_AboutWindow != null)
            {
                _AboutWindow.Activate();
                return;
            }

            AboutWindow about = new AboutWindow();
            _AboutWindow = about;
            about.Closed += delegate { _AboutWindow = null; };
            about.Show();
            about.Activate();
        }

        private MainWindow CreateMainWindow(CommandLineCommand? startupCommand)
        {
            MainWindow main = new MainWindow();
            _MainWindow = main;
            main.TrayStateChanged += delegate { _TrayMenu?.Refresh(); };
            // Checked after the closing window has left the lifetime's window list; shutting down from inside
            // its Closed event is cancelled because that window still counts as open.
            main.Dismissed += delegate { Dispatcher.UIThread.Post(ShutdownIfIdle, DispatcherPriority.Background); };
            main.WorkspaceClosed += delegate { Dispatcher.UIThread.Post(ShutdownIfIdle, DispatcherPriority.Background); };
            StartCommandServer();
            if (startupCommand != null && String.Equals(startupCommand.Verb, "open", StringComparison.Ordinal))
            {
                _ = main.OpenProfileByNameAsync(startupCommand.ProfileName);
            }

            return main;
        }

        private void ShutdownIfIdle()
        {
            // Same as before the tray grew: Termrig quits when its last window closes, unless it was started
            // in the tray, where it stays until Quit.
            if (_TrayResident || _MainWindow == null) return;
            if (_MainWindow.IsVisible || _MainWindow.WorkspaceCount > 0) return;
            _Desktop?.TryShutdown();
        }

        private void RegisterReopenHandler()
        {
            // macOS: clicking the Dock icon while no window is showing brings the Profiles window back.
            IActivatableLifetime? activatable = TryGetFeature(typeof(IActivatableLifetime)) as IActivatableLifetime;
            if (activatable == null) return;

            activatable.Activated += delegate (object? sender, ActivatedEventArgs e)
            {
                if (e.Kind != ActivationKind.Reopen || _MainWindow == null) return;
                if (_MainWindow.IsVisible || _MainWindow.WorkspaceCount > 0) return;
                ShowMainWindow();
            };
        }

        private void CreateTrayIcon()
        {
            try
            {
                _TrayMenu = new TrayMenu(GetTrayState, ExecuteTrayCommand);
                _TrayMenu.Refresh();

                // macOS draws a monochrome template image in the menu bar; other trays get the color logo.
                string asset = OperatingSystem.IsMacOS() ? "termrig-tray.png" : "termrig-logo.png";
                TrayIcon trayIcon = new TrayIcon
                {
                    Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Termrig/Assets/" + asset))),
                    ToolTipText = ProductInfo.Name,
                    Menu = _TrayMenu.Menu,
                    IsVisible = true
                };
                if (OperatingSystem.IsMacOS()) MacOSProperties.SetIsTemplateIcon(trayIcon, true);

                // Windows and Linux: a left click shows the Profiles window; the menu is on right click.
                trayIcon.Clicked += delegate
                {
                    if (!OperatingSystem.IsMacOS()) ShowMainWindow();
                };

                TrayIcon.SetIcons(this, new TrayIcons { trayIcon });
            }
            catch (Exception exception)
            {
                // A desktop without a tray (some Linux and WSL sessions) still gets the Profiles window.
                _CrashLogStore.Write("Termrig", "application", "Tray icon could not be created.", exception.ToString());
            }
        }

        private TrayMenuState GetTrayState()
        {
            TrayMenuState state = _MainWindow?.GetTrayState() ?? new TrayMenuState { VersionLine = ProductInfo.VersionLine };
            string? platform = StartupRegistration.CurrentPlatform();
            string? target = GetStartupLaunchTarget();
            state.StartAtLoginSupported = platform != null && target != null;
            if (state.StartAtLoginSupported)
            {
                try
                {
                    state.StartAtLoginEnabled = StartupRegistration.IsInstalled(platform!, GetHomeDirectory());
                }
                catch (Exception)
                {
                    state.StartAtLoginEnabled = false;
                }
            }

            return state;
        }

        private void ExecuteTrayCommand(TrayCommand command, string argument)
        {
            switch (command)
            {
                case TrayCommand.ShowAbout:
                    ShowAbout();
                    break;
                case TrayCommand.ShowProfiles:
                    ShowMainWindow();
                    break;
                case TrayCommand.OpenProfile:
                    RunTrayAction("Open profile from the tray failed.", async delegate
                    {
                        if (_MainWindow == null) return;
                        if (!await _MainWindow.OpenOrFocusProfileAsync(argument).ConfigureAwait(true)) ShowMainWindow();
                    });
                    break;
                case TrayCommand.FocusWorkspace:
                    _MainWindow?.FocusWorkspace(argument);
                    break;
                case TrayCommand.BringAllToFront:
                    _MainWindow?.BringAllWorkspacesToFront();
                    break;
                case TrayCommand.CloseAllWorkspaces:
                    RunTrayAction("Close all workspaces failed.", async delegate
                    {
                        if (_MainWindow != null) await _MainWindow.CloseAllWorkspacesAsync().ConfigureAwait(true);
                    });
                    break;
                case TrayCommand.NewProfile:
                    ShowMainWindow();
                    _MainWindow?.BeginNewProfile();
                    break;
                case TrayCommand.NewColorScheme:
                    RunTrayAction("New color scheme from the tray failed.", async delegate
                    {
                        if (_MainWindow == null) return;
                        ShowMainWindow();
                        await _MainWindow.NewColorSchemeFromTrayAsync().ConfigureAwait(true);
                    });
                    break;
                case TrayCommand.EditColorScheme:
                    RunTrayAction("Edit color scheme from the tray failed.", async delegate
                    {
                        if (_MainWindow == null) return;
                        ShowMainWindow();
                        await _MainWindow.EditColorSchemeFromTrayAsync(argument).ConfigureAwait(true);
                    });
                    break;
                case TrayCommand.ShowSettings:
                    ShowMainWindow();
                    _MainWindow?.ShowSettingsView();
                    break;
                case TrayCommand.ToggleStartAtLogin:
                    ToggleStartAtLogin();
                    break;
                case TrayCommand.OpenUrl:
                    RunTrayAction("Opening a link failed.", delegate
                    {
                        MacOSMenu.OpenUrl(argument);
                        return Task.CompletedTask;
                    });
                    break;
                case TrayCommand.OpenDataFolder:
                    RunTrayAction("Opening the data folder failed.", delegate
                    {
                        string path = Path.Combine(GetHomeDirectory(), Constants.ApplicationDirectoryName);
                        Directory.CreateDirectory(path);
                        MacOSMenu.OpenFolder(path);
                        return Task.CompletedTask;
                    });
                    break;
                case TrayCommand.OpenCrashLogs:
                    RunTrayAction("Opening the crash log folder failed.", delegate
                    {
                        Directory.CreateDirectory(_CrashLogStore.DirectoryPath);
                        MacOSMenu.OpenFolder(_CrashLogStore.DirectoryPath);
                        return Task.CompletedTask;
                    });
                    break;
                case TrayCommand.Quit:
                    _Desktop?.TryShutdown();
                    break;
            }
        }

        private void ToggleStartAtLogin()
        {
            string? platform = StartupRegistration.CurrentPlatform();
            string? target = GetStartupLaunchTarget();
            if (platform == null || target == null) return;

            try
            {
                string home = GetHomeDirectory();
                if (StartupRegistration.IsInstalled(platform, home)) StartupRegistration.Remove(platform, home);
                else StartupRegistration.Install(platform, target, home);
            }
            catch (Exception exception)
            {
                _CrashLogStore.Write("Termrig", "application", "Start at login could not be changed.", exception.ToString());
            }

            _TrayMenu?.Refresh();
        }

        private async void RunTrayAction(string failureSummary, Func<Task> action)
        {
            try
            {
                await action().ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                _CrashLogStore.Write("Termrig", "application", failureSummary, exception.ToString());
            }
        }

        private static string? GetStartupLaunchTarget()
        {
            return StartupRegistration.ResolveLaunchTarget(Environment.ProcessPath, Environment.GetEnvironmentVariable("APPIMAGE"));
        }

        private static string GetHomeDirectory()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        private void RegisterCrashHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private void StartCommandServer()
        {
            if (_CommandServer != null) return;
            _CommandServer = new TermrigCommandServer(HandleCommandAsync);
            _CommandServer.Start();
        }

        private Task<bool> HandleCommandAsync(CommandLineCommand command)
        {
            return Dispatcher.UIThread.InvokeAsync(async delegate
            {
                if (_MainWindow == null) return false;
                if (String.Equals(command.Verb, "open", StringComparison.Ordinal))
                {
                    return await _MainWindow.OpenProfileByNameAsync(command.ProfileName).ConfigureAwait(true);
                }

                if (String.Equals(command.Verb, "close", StringComparison.Ordinal))
                {
                    return _MainWindow.CloseProfileWorkspaces(command.ProfileName);
                }

                return false;
            });
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            _CrashDetected = true;
            Exception? exception = e.ExceptionObject as Exception;
            string details = exception == null ? e.ExceptionObject?.ToString() ?? "Unknown application crash." : exception.ToString();
            ApplicationCrashLogWriter.TryWrite("Unhandled application exception.", details);
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            _CrashLogStore.Write("Termrig", "application", "Unobserved task exception.", e.Exception.ToString());
            e.SetObserved();
        }
    }
}
