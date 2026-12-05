namespace Termrig.App.Views
{
    using Avalonia.Controls;
    using Avalonia.Interactivity;
    using Avalonia.Input;
    using Avalonia.Media;
    using Avalonia.Threading;
    using Avalonia.VisualTree;
    using Iciclecreek.Terminal;
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Termrig.App.Models;
    using Termrig.App.Services;
    using Termrig.Core;
    using Termrig.Core.Models;
    using Termrig.Core.Services;
    using XTerm.Restore;

    /// <summary>
    /// Tabbed terminal workspace window.
    /// </summary>
    public partial class TerminalWorkspaceWindow : Window
    {
        #region Private-Members

        private readonly TerminalProfile _Profile;
        private readonly ProfileStore _ProfileStore;
        private readonly ShellCatalog _ShellCatalog;
        private readonly CrashLogStore _CrashLogStore = new CrashLogStore();
        private readonly TerminalRestoreStore _TerminalRestoreStore = new TerminalRestoreStore();
        private readonly List<ColorScheme> _ColorSchemes;
        private readonly List<TerminalSession> _Sessions = new List<TerminalSession>();
        // Terminal-control -> session index so per-output/per-event handlers resolve their session in
        // O(1) instead of scanning every tab on each PTY output event.
        private readonly Dictionary<TerminalControl, TerminalSession> _SessionsByTerminal = new Dictionary<TerminalControl, TerminalSession>();
        private TerminalSession? _SelectedSession = null;
        private bool _UpdateUnfocusedWindows = true;
        private TerminalSession? _DraggedSession = null;
        private Control? _DropTargetHeader = null;
        private bool _IsClosingWorkspace = false;
        private bool _IsCloseConfirmationOpen = false;
        private bool _IsTerminalCloseConfirmationOpen = false;
        private bool _HasConfirmedWorkspaceClose = false;
        private bool _SuppressNextShortcutTextInput = false;
        private const double TerminalFontZoomStep = 1;
        private const double MinimumTerminalFontSize = 8;
        private const double MaximumTerminalFontSize = 36;
        private const string AttentionIndicatorTag = "TerminalAttentionIndicator";
        private static readonly TimeSpan RestoreSaveDebounce = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan ShellReadyQuietPeriod = TimeSpan.FromMilliseconds(200);
        private static readonly TimeSpan ShellReadyTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ShellReadyPollInterval = TimeSpan.FromMilliseconds(25);

        #endregion

        #region Public-Members

        /// <summary>
        /// Profile name for this workspace.
        /// </summary>
        public string ProfileName
        {
            get
            {
                return _Profile.Name;
            }
        }

        /// <summary>
        /// Profile identifier for this workspace.
        /// </summary>
        public string ProfileId
        {
            get
            {
                return _Profile.Id;
            }
        }

        /// <summary>
        /// Runtime workspace instance identifier.
        /// </summary>
        public string WorkspaceId { get; }

        /// <summary>
        /// Number of open tabs.
        /// </summary>
        public int TabCount
        {
            get
            {
                return _Sessions.Count;
            }
        }

        /// <summary>Whether this workspace may paint while unfocused.</summary>
        public bool UpdateUnfocusedWindows
        {
            get => _UpdateUnfocusedWindows;
            set
            {
                _UpdateUnfocusedWindows = value;
                UpdateRenderActivation();
            }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate the terminal workspace window for the XAML loader.
        /// </summary>
        public TerminalWorkspaceWindow()
            : this(new TerminalProfile { Name = "Default" }, new ProfileStore(), new ShellCatalog(), ColorSchemeCatalog.GetSchemes())
        {
        }

        /// <summary>
        /// Instantiate the terminal workspace window.
        /// </summary>
        /// <param name="profile">Profile to open.</param>
        /// <param name="profileStore">Profile store used for save operations.</param>
        /// <param name="shellCatalog">Shell catalog.</param>
        /// <param name="colorSchemes">Available color schemes.</param>
        /// <exception cref="ArgumentNullException">Thrown when required inputs are null.</exception>
        public TerminalWorkspaceWindow(TerminalProfile profile, ProfileStore profileStore, ShellCatalog shellCatalog, List<ColorScheme> colorSchemes)
            : this(profile, profileStore, shellCatalog, colorSchemes, Guid.NewGuid().ToString("N"))
        {
        }

        /// <summary>
        /// Instantiate the terminal workspace window.
        /// </summary>
        /// <param name="profile">Profile to open.</param>
        /// <param name="profileStore">Profile store used for save operations.</param>
        /// <param name="shellCatalog">Shell catalog.</param>
        /// <param name="colorSchemes">Available color schemes.</param>
        /// <param name="workspaceId">Runtime workspace instance identifier.</param>
        /// <exception cref="ArgumentNullException">Thrown when required inputs are null.</exception>
        public TerminalWorkspaceWindow(TerminalProfile profile, ProfileStore profileStore, ShellCatalog shellCatalog, List<ColorScheme> colorSchemes, string workspaceId)
        {
            ArgumentNullException.ThrowIfNull(profile);
            ArgumentNullException.ThrowIfNull(profileStore);
            ArgumentNullException.ThrowIfNull(shellCatalog);
            ArgumentNullException.ThrowIfNull(colorSchemes);
            if (String.IsNullOrWhiteSpace(workspaceId)) throw new ArgumentNullException(nameof(workspaceId));

            _Profile = profile;
            _ProfileStore = profileStore;
            _ShellCatalog = shellCatalog;
            _ColorSchemes = colorSchemes;
            WorkspaceId = workspaceId;

            InitializeComponent();
            ApplyTabLayout();
            Title = profile.Name + " | Termrig Workspace";
            TitleText.Text = profile.Name;
            WireEvents();
            BuildMacOSMenu();
            LaunchProfile();
        }

        #endregion

        #region Private-Methods

        /// <summary>
        /// Close the workspace without its own confirmation prompt, after the caller has confirmed.
        /// </summary>
        public void CloseConfirmed()
        {
            _HasConfirmedWorkspaceClose = true;
            Close();
        }

        /// <summary>
        /// Bring the workspace to the front, restoring it if minimized.
        /// </summary>
        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
        }

        /// <summary>
        /// Applies the profile's tab layout without restarting any terminal sessions.
        /// </summary>
        public void ApplyTabLayout()
        {
            TabHeaderScroller.HorizontalScrollBarVisibility = _Profile.WrapTabs
                ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        }

        private void WireEvents()
        {
            AddTabButton.Click += OnAddTabClicked;
            EditTabButton.Click += OnEditTabClicked;
            SaveProfileButton.Click += OnSaveProfileClicked;
            AddHandler(KeyDownEvent, OnWindowPreviewKeyDown, RoutingStrategies.Tunnel, true);
            AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Bubble, true);
            AddHandler(TextInputEvent, OnWindowTextInput, RoutingStrategies.Tunnel, true);
            Opened += OnWorkspaceOpened;
            Activated += OnWorkspaceActivated;
            Deactivated += OnWorkspaceDeactivated;
            PropertyChanged += (_, e) =>
            {
                if (e.Property == WindowStateProperty || e.Property == IsActiveProperty)
                    UpdateRenderActivation();
            };
            Closing += OnWindowClosing;
            DragDrop.SetAllowDrop(TerminalTabHeaders, true);
            DragDrop.AddDragOverHandler(TerminalTabHeaders, OnTabHeadersDragOver);
            DragDrop.AddDropHandler(TerminalTabHeaders, OnTabHeadersDrop);
            DragDrop.AddDragLeaveHandler(TerminalTabHeaders, OnTabHeadersDragLeave);
        }

        private void BuildMacOSMenu()
        {
            NativeMenuItem fileMenu = MacOSMenu.CreateSubmenu("File",
                MacOSMenu.CreateItem("New Tab…", delegate { OnAddTabClicked(this, new RoutedEventArgs()); }, MacOSMenu.Cmd(Key.T)),
                MacOSMenu.CreateAsyncItem("Duplicate Tab", DuplicateSelectedTabAsync),
                MacOSMenu.CreateItem("Tab Settings…", delegate { OnEditTabClicked(this, new RoutedEventArgs()); }, MacOSMenu.Cmd(Key.OemComma)),
                new NativeMenuItemSeparator(),
                MacOSMenu.CreateItem("Save Profile", delegate { OnSaveProfileClicked(this, new RoutedEventArgs()); }, MacOSMenu.Cmd(Key.S)),
                new NativeMenuItemSeparator(),
                MacOSMenu.CreateAsyncItem("Close Tab", ConfirmAndCloseSelectedTabAsync, MacOSMenu.Cmd(Key.W)),
                MacOSMenu.CreateItem("Close Workspace", Close, MacOSMenu.Cmd(Key.W, KeyModifiers.Shift)));

            NativeMenuItem editMenu = MacOSMenu.CreateSubmenu("Edit",
                MacOSMenu.CreateAsyncItem("Copy", CopySelectedTerminalTextAsync, MacOSMenu.Cmd(Key.C)),
                MacOSMenu.CreateAsyncItem("Paste", PasteIntoSelectedTerminalAsync, MacOSMenu.Cmd(Key.V)),
                new NativeMenuItemSeparator(),
                MacOSMenu.CreateItem("Clear Scrollback", ClearSelectedTerminalScrollback, MacOSMenu.Cmd(Key.K)));

            NativeMenuItem viewMenu = MacOSMenu.CreateSubmenu("View",
                MacOSMenu.CreateItem("Bigger", delegate { AdjustSelectedTerminalFontSize(TerminalFontZoomStep); }, MacOSMenu.Cmd(Key.OemPlus)),
                MacOSMenu.CreateItem("Smaller", delegate { AdjustSelectedTerminalFontSize(-TerminalFontZoomStep); }, MacOSMenu.Cmd(Key.OemMinus)),
                MacOSMenu.CreateItem("Default Font Size", ResetSelectedTerminalFontSize, MacOSMenu.Cmd(Key.D0)),
                new NativeMenuItemSeparator(),
                MacOSMenu.CreateItem("Show Next Tab", delegate { SelectAdjacentSession(1); }, MacOSMenu.Cmd(Key.OemCloseBrackets, KeyModifiers.Shift)),
                MacOSMenu.CreateItem("Show Previous Tab", delegate { SelectAdjacentSession(-1); }, MacOSMenu.Cmd(Key.OemOpenBrackets, KeyModifiers.Shift)));

            MacOSMenu.ApplyWindowMenu(this, fileMenu, editMenu, viewMenu);
        }

        private async Task DuplicateSelectedTabAsync()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            await DuplicateSessionTabAsync(session).ConfigureAwait(true);
        }

        private async Task CopySelectedTerminalTextAsync()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null || !session.Terminal.HasSelection) return;

            string selectedText = session.Terminal.GetSelectedText();
            if (String.IsNullOrEmpty(selectedText)) return;

            if (Clipboard != null)
            {
                DataTransfer data = new DataTransfer();
                data.Add(DataTransferItem.CreateText(selectedText));
                await Clipboard.SetDataAsync(data).ConfigureAwait(true);
            }

            session.Terminal.ClearSelection();
        }

        private async Task PasteIntoSelectedTerminalAsync()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            await PasteIntoTerminalAsync(session.Terminal).ConfigureAwait(true);
        }

        private void ClearSelectedTerminalScrollback()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            session.Terminal.ClearScrollback();
            session.Terminal.RequestRenderInvalidate();
        }

        private void AdjustSelectedTerminalFontSize(double delta)
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            AdjustTerminalFontSize(session, delta);
        }

        private void ResetSelectedTerminalFontSize()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            SetTerminalFontSize(session, session.RuntimeDefaultFontSize);
        }

        private void SelectAdjacentSession(int offset)
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null || _Sessions.Count < 2) return;

            int index = _Sessions.IndexOf(session);
            int next = ((index + offset) % _Sessions.Count + _Sessions.Count) % _Sessions.Count;
            SelectSession(_Sessions[next]);
        }

        private void LaunchProfile()
        {
            bool isFirstTab = true;
            foreach (TerminalTabProfile tab in _Profile.Tabs)
            {
                AddTerminalTab(tab, true, isFirstTab);
                isFirstTab = false;
            }
        }

        private void OnWorkspaceOpened(object? sender, EventArgs e)
        {
            _ = LaunchAllSessionsAsync();
        }

        private void OnWorkspaceActivated(object? sender, EventArgs e)
        {
            // The window is visible again: resume painting the selected terminal (background tabs
            // stay paused). Parsing never stopped, so this repaints current state faithfully.
            // NOTE: WindowBase.HandleActivated raises Activated (this handler) and only sets
            // IsActive = true AFTERWARD, so IsActive is still false here. We must treat the window as
            // active explicitly; otherwise the selected terminal stays paused until the next tab switch,
            // leaving a blank terminal (that still accepts input) on first open / re-activation.
            UpdateRenderActivation(assumeActive: true);

            TerminalSession? selectedSession = GetSelectedSession();
            ClearAttention(selectedSession);

            if (selectedSession == null) return;

            // Restore keyboard focus. A synchronous Focus() during window activation is futile:
            // WindowBase.HandleActivated raises Activated (this handler) and THEN synchronously calls
            // FocusManager.SetFocusScope, which restores the scope's remembered focused element and
            // overwrites anything we focus here. Worse, alt-tabbing into the window delivers a native
            // WM_SETFOCUS after WM_ACTIVATE whose restoration can run after a single deferred retry —
            // so the terminal ends up visually selected but NOT holding keyboard focus, silently
            // ignoring typing until the tab is reselected. (A mouse click is rescued by the pointer-
            // press focus retry; alt-tab has no such follow-up event.) We therefore re-assert focus
            // across the activation settle window, stopping as soon as the terminal holds focus so we
            // never fight a legitimate later focus move.
            FocusTerminal(selectedSession);
            ReassertActivationFocus(selectedSession, DispatcherPriority.Input, remainingAttempts: 3);
        }

        /// <summary>
        /// Re-asserts keyboard focus on the given session's terminal after window activation, retrying
        /// across dispatcher turns until the terminal actually holds focus (or attempts run out). This
        /// defeats Avalonia's activation focus restoration and any late WM_SETFOCUS-driven restore that
        /// would otherwise steal focus from the selected terminal on alt-tab.
        /// </summary>
        private void ReassertActivationFocus(TerminalSession session, DispatcherPriority priority, int remainingAttempts)
        {
            Dispatcher.UIThread.Post(delegate
            {
                // Bail if the window deactivated again or the user switched tabs in the meantime.
                if (!IsActive || GetSelectedSession() != session) return;

                if (session.Terminal.IsTerminalInputFocused)
                {
                    session.Terminal.RequestRenderInvalidate();
                    return;
                }

                FocusTerminal(session);
                session.Terminal.RequestRenderInvalidate();

                // Focus may not stick yet if a restoration message is still pending; try again on a
                // later, lower-priority turn so we run after it. Self-terminates once focus lands.
                if (remainingAttempts > 1)
                {
                    ReassertActivationFocus(session, DispatcherPriority.Background, remainingAttempts - 1);
                }
            }, priority);
        }

        private async Task LaunchAllSessionsAsync()
        {
            foreach (TerminalSession session in _Sessions.ToList())
            {
                await LaunchTerminalAsync(session, session.LaunchPlan).ConfigureAwait(true);
            }

            FocusSelectedTerminal();
        }

        private TerminalSession AddTerminalTab(TerminalTabProfile tab, bool isProfileMember, bool selectTab = true, int? insertIndex = null)
        {
            ShellLaunchPlan plan = _ShellCatalog.BuildLaunchPlan(tab);
            ColorScheme scheme = tab.ColorSchemeOverride ?? _Profile.GlobalColorScheme;

            TerminalControl terminal = new TerminalControl
            {
                BufferSize = ResolveTerminalBufferSize(tab),
                Background = Brush.Parse(scheme.Background),
                Foreground = Brush.Parse(scheme.Foreground),
                Focusable = true,
                IsHitTestVisible = false,
                Opacity = 0,
                Process = String.Empty,
                Options = BuildTerminalOptions(tab)
            };
            ApplyTerminalAppearance(terminal, _Profile, tab, scheme);
            terminal.IsRenderPaused = _SelectedSession != null && !selectTab;

            TerminalSession session = new TerminalSession
            {
                TabProfile = tab,
                Terminal = terminal,
                IsProfileMember = isProfileMember,
                LaunchPlan = plan,
                RuntimeDefaultFontSize = terminal.FontSize
            };

            session.Header = BuildTabHeader(session);
            WireTerminalSessionEvents(session);
            int targetIndex = insertIndex.HasValue ? Math.Clamp(insertIndex.Value, 0, _Sessions.Count) : _Sessions.Count;
            _Sessions.Insert(targetIndex, session);
            _SessionsByTerminal[terminal] = session;
            TerminalTabHeaders.Children.Insert(targetIndex, session.Header);
            TerminalSurface.Children.Add(terminal);
            if (selectTab || _SelectedSession == null)
            {
                SelectSession(session);
            }

            return session;
        }

        private async Task LaunchTerminalAsync(TerminalSession session, ShellLaunchPlan plan)
        {
            if (session.IsLaunchRequested) return;
            session.IsLaunchRequested = true;

            try
            {
                await ApplyRestoreSnapshotIfAvailableAsync(session).ConfigureAwait(true);
                session.LastOutputTimestamp = 0;
                await session.Terminal.LaunchProcess(plan.StartingDirectory, plan.Executable, plan.Arguments.ToArray()).ConfigureAwait(true);
                if (session.IsClosingByTermrig) return;
                await RunStartupCommandsAsync(session, plan.StartupCommands).ConfigureAwait(true);
                if (_SelectedSession == session)
                {
                    FocusTerminal(session);
                }
            }
            catch (Exception exception)
            {
                bool wasSelected = _SelectedSession == session;
                TerminalTabHeaders.Children.Remove(session.Header);
                TerminalSurface.Children.Remove(session.Terminal);
                _Sessions.Remove(session);
                _SessionsByTerminal.Remove(session.Terminal);
                UnwireTerminalSessionEvents(session);
                if (wasSelected)
                {
                    _SelectedSession = null;
                    if (_Sessions.Count > 0) SelectSession(_Sessions[0]);
                }

                WriteTerminalCrashLog(session.TabProfile, "Terminal launch failed.", BuildLaunchFailureDetails(session.TabProfile, plan, exception));
                ShowTerminalLaunchError(session.TabProfile, plan, exception);
            }
        }

        private async void OnSaveProfileClicked(object? sender, RoutedEventArgs e)
        {
            CaptureCurrentDirectories();
            await _ProfileStore.UpsertAsync(_Profile, CancellationToken.None).ConfigureAwait(true);
        }

        private async void OnAddTabClicked(object? sender, RoutedEventArgs e)
        {
            TerminalTabEditorWindow editor = new TerminalTabEditorWindow(null, _ShellCatalog.GetSupportedShells(), _ColorSchemes);
            TerminalTabProfile? tab = await editor.ShowDialog<TerminalTabProfile?>(this).ConfigureAwait(true);
            if (tab == null) return;
            TerminalProfileDefaults.ApplyShellFontDefaults(_Profile, tab.Shell);
            TerminalSession session = AddTerminalTab(tab, false);
            await LaunchTerminalAsync(session, session.LaunchPlan).ConfigureAwait(true);
        }

        private async void OnEditTabClicked(object? sender, RoutedEventArgs e)
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;

            await EditSessionTabAsync(session).ConfigureAwait(true);
        }

        private async Task EditSessionTabAsync(TerminalSession session)
        {
            Int32 index = _Sessions.IndexOf(session);
            if (index < 0 || index >= _Sessions.Count) return;

            TerminalTabEditorWindow editor = new TerminalTabEditorWindow(session.TabProfile, _ShellCatalog.GetSupportedShells(), _ColorSchemes);
            TerminalTabProfile? updated = await editor.ShowDialog<TerminalTabProfile?>(this).ConfigureAwait(true);
            if (updated == null) return;

            bool preserveConfiguredStartingDirectory =
                session.PreserveConfiguredStartingDirectory ||
                !StartingDirectoriesMatch(session.TabProfile.StartingDirectory, updated.StartingDirectory);
            Int32 profileIndex = _Profile.Tabs.IndexOf(session.TabProfile);
            if (profileIndex >= 0)
            {
                _Profile.Tabs[profileIndex] = updated;
            }

            session.TabProfile = updated;
            session.LaunchPlan = _ShellCatalog.BuildLaunchPlan(updated);
            session.PreserveConfiguredStartingDirectory = preserveConfiguredStartingDirectory;
            TerminalProfileDefaults.ApplyShellFontDefaults(_Profile, updated.Shell);
            ApplyTerminalAppearance(session.Terminal, _Profile, updated, updated.ColorSchemeOverride ?? _Profile.GlobalColorScheme);
            ReplaceTabHeader(session);
            if (updated.RestoreScrollbackEnabled)
            {
                QueueRestoreSnapshotSave(session);
            }
            else
            {
                _ = _TerminalRestoreStore.DeleteAsync(_Profile, updated, CancellationToken.None);
            }
        }

        private void CaptureCurrentDirectories()
        {
            foreach (TerminalSession session in _Sessions)
            {
                CaptureSessionDirectory(session);
            }
        }

        private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
        {
            if (_IsClosingWorkspace) return;

            if (!_HasConfirmedWorkspaceClose)
            {
                e.Cancel = true;
                if (_IsCloseConfirmationOpen) return;

                _IsCloseConfirmationOpen = true;
                WorkspaceCloseConfirmationWindow confirmation = new WorkspaceCloseConfirmationWindow(_Profile.Name, _Sessions.Count);
                bool confirmed = await confirmation.ShowDialog<bool>(this).ConfigureAwait(true);
                _IsCloseConfirmationOpen = false;
                if (!confirmed) return;

                _HasConfirmedWorkspaceClose = true;
                Close();
                return;
            }

            _IsClosingWorkspace = true;
            await SaveAllRestoreSnapshotsAsync().ConfigureAwait(true);
            foreach (TerminalSession session in _Sessions.ToList())
            {
                session.IsClosingByTermrig = true;
                UnwireTerminalSessionEvents(session);
                QueueTerminalKill(session);
            }

            _Sessions.Clear();
            _SessionsByTerminal.Clear();
        }

        private void OnTerminalProcessExited(object? sender, ProcessExitedEventArgs e)
        {
            if (!(sender is TerminalControl terminal)) return;

            TerminalSession? session = GetSessionForTerminal(terminal);
            if (session == null) return;
            SaveRestoreSnapshotNow(session);
            if (session.IsClosingByTermrig) return;
            if (e.ExitCode == 0) return;

            string details =
                "Terminal process exited unexpectedly." + Environment.NewLine +
                "Profile: " + _Profile.Name + Environment.NewLine +
                "Tab: " + session.TabProfile.Name + Environment.NewLine +
                "Shell: " + session.TabProfile.Shell + Environment.NewLine +
                "Exit code: " + e.ExitCode + Environment.NewLine +
                "Directory: " + session.TabProfile.StartingDirectory + Environment.NewLine +
                "Startup script: " + session.TabProfile.StartupScript;
            WriteTerminalCrashLog(session.TabProfile, "Terminal process exited with non-zero exit code.", details);
        }

        private async void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (OperatingSystem.IsMacOS()) return;
            if (e.Key != Key.W) return;
            if (e.KeyModifiers != KeyModifiers.Control) return;

            e.Handled = true;
            await ConfirmAndCloseSelectedTabAsync().ConfigureAwait(true);
        }

        private void OnWindowTextInput(object? sender, TextInputEventArgs e)
        {
            if (!_SuppressNextShortcutTextInput) return;

            _SuppressNextShortcutTextInput = false;
            if (e.Text != "+" && e.Text != "=" && e.Text != "-") return;
            e.Handled = true;
        }

        private async void OnWindowPreviewKeyDown(object? sender, KeyEventArgs e)
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;

            Key macShortcut = GetMacTerminalShortcut(e, OperatingSystem.IsMacOS());
            if (macShortcut != Key.None)
            {
                // Keep Command presses from clearing the terminal selection before
                // the native menu or a Command shortcut can use it.
                if (macShortcut == Key.LWin || macShortcut == Key.RWin)
                {
                    e.Handled = true;
                    return;
                }

                if (macShortcut == Key.C)
                {
                    e.Handled = true;
                    await CopySelectedTerminalTextAsync().ConfigureAwait(true);
                    return;
                }

                if (macShortcut == Key.V)
                {
                    e.Handled = true;
                    await PasteIntoTerminalAsync(session.Terminal).ConfigureAwait(true);
                    return;
                }
            }

            if (TryHandleTerminalControlShortcut(session, e))
            {
                return;
            }

            if (e.Key == Key.V && (e.KeyModifiers & KeyModifiers.Control) == KeyModifiers.Control)
            {
                e.Handled = true;
                await PasteIntoTerminalAsync(session.Terminal).ConfigureAwait(true);
                return;
            }

            bool hasSelection = session.Terminal.HasSelection;
            if (!hasSelection) return;

            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                e.Handled = true;
                return;
            }

            if (e.Key != Key.C) return;
            if ((e.KeyModifiers & KeyModifiers.Control) != KeyModifiers.Control) return;

            string selectedText = session.Terminal.GetSelectedText();
            if (String.IsNullOrEmpty(selectedText)) return;

            e.Handled = true;
            TopLevel? topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.Clipboard != null)
            {
                DataTransfer data = new DataTransfer();
                data.Add(DataTransferItem.CreateText(selectedText));
                await topLevel.Clipboard.SetDataAsync(data).ConfigureAwait(true);
            }

            session.Terminal.ClearSelection();
        }

        private static Key GetMacTerminalShortcut(KeyEventArgs e, bool isMacOS)
        {
            if (!isMacOS || (e.KeyModifiers & KeyModifiers.Meta) == 0) return Key.None;
            if (e.Key == Key.LWin || e.Key == Key.RWin) return e.Key;
            if (e.KeyModifiers == KeyModifiers.Meta && (e.Key == Key.C || e.Key == Key.V)) return e.Key;
            return Key.None;
        }

        private static int? GetTerminalFontSizeChange(KeyEventArgs e, bool isMacOS)
        {
            KeyModifiers shortcutModifier = isMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
            if ((e.KeyModifiers & shortcutModifier) == 0 || (e.KeyModifiers & KeyModifiers.Alt) != 0) return null;
            if (IsIncreaseFontKey(e)) return 1;
            if (IsDecreaseFontKey(e)) return -1;
            if (IsResetFontKey(e)) return 0;
            return null;
        }

        private bool TryHandleTerminalControlShortcut(TerminalSession session, KeyEventArgs e)
        {
            int? change = GetTerminalFontSizeChange(e, OperatingSystem.IsMacOS());
            if (!change.HasValue) return false;

            e.Handled = true;
            _SuppressNextShortcutTextInput = true;
            if (change.Value == 0)
            {
                SetTerminalFontSize(session, session.RuntimeDefaultFontSize);
            }
            else
            {
                AdjustTerminalFontSize(session, change.Value * TerminalFontZoomStep);
            }
            return true;
        }

        private static bool IsIncreaseFontKey(KeyEventArgs e)
        {
            return
                e.Key == Key.OemPlus ||
                e.Key == Key.Add ||
                e.PhysicalKey == PhysicalKey.Equal ||
                e.PhysicalKey == PhysicalKey.NumPadAdd ||
                e.KeySymbol == "+" ||
                e.KeySymbol == "=";
        }

        private static bool IsDecreaseFontKey(KeyEventArgs e)
        {
            return
                e.Key == Key.OemMinus ||
                e.Key == Key.Subtract ||
                e.PhysicalKey == PhysicalKey.Minus ||
                e.PhysicalKey == PhysicalKey.NumPadSubtract ||
                e.KeySymbol == "-";
        }

        private static bool IsResetFontKey(KeyEventArgs e)
        {
            return
                e.Key == Key.D0 ||
                e.Key == Key.NumPad0 ||
                e.PhysicalKey == PhysicalKey.Digit0 ||
                e.PhysicalKey == PhysicalKey.NumPad0;
        }

        private void AdjustTerminalFontSize(TerminalSession session, double delta)
        {
            SetTerminalFontSize(session, session.Terminal.FontSize + delta);
        }

        private void SetTerminalFontSize(TerminalSession session, double fontSize)
        {
            double clamped = Math.Clamp(fontSize, MinimumTerminalFontSize, MaximumTerminalFontSize);
            session.Terminal.FontSize = clamped;
            UpdateProfileFontSize(session, clamped);
            session.Terminal.ClearVisibleLineCaches();
            session.Terminal.RequestRenderInvalidate();
        }

        private void UpdateProfileFontSize(TerminalSession session, double fontSize)
        {
            session.TabProfile.FontSize = fontSize;

            if (session.IsProfileMember)
            {
                _ = _ProfileStore.UpsertAsync(_Profile, CancellationToken.None);
            }
        }

        private Control BuildTabHeader(TerminalSession session)
        {
            Border container = new Border
            {
                BorderBrush = Brush.Parse("#35424F"),
                BorderThickness = new Avalonia.Thickness(1, 1, 1, 0),
                CornerRadius = new Avalonia.CornerRadius(3, 3, 0, 0),
                Padding = new Avalonia.Thickness(5, 1),
                Background = Brush.Parse("#121820"),
                MinHeight = 22
            };
            container.Tag = session;
            container.PointerPressed += OnTabHeaderPointerPressed;
            container.ContextRequested += OnTabHeaderContextRequested;
            container.DoubleTapped += OnTabHeaderDoubleTapped;

            StackPanel panel = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                Spacing = 4
            };

            TextBlock attentionIndicator = new TextBlock
            {
                Text = "!",
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse("#F85149"),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Width = 8,
                IsVisible = session.HasAttention,
                Tag = AttentionIndicatorTag
            };
            ToolTip.SetTip(attentionIndicator, "Terminal bell");
            panel.Children.Add(attentionIndicator);

            TextBlock title = new TextBlock
            {
                Text = session.TabProfile.Name,
                FontSize = 10,
                Foreground = Brush.Parse("#E6EDF3"),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Tag = session
            };
            panel.Children.Add(title);

            if (!session.IsProfileMember)
            {
                Button profileButton = new Button
                {
                    Content = "*",
                    Classes = { "icon" },
                    Width = 20,
                    Height = 18,
                    MinHeight = 18,
                    MinWidth = 18,
                    FontSize = 9,
                    Tag = session
                };
                ToolTip.SetTip(profileButton, "Profile actions");
                profileButton.Click += OnUnsavedTabMenuClicked;
                panel.Children.Add(profileButton);
            }

            Button closeButton = new Button
            {
                Content = "X",
                Classes = { "icon" },
                Width = 20,
                Height = 18,
                MinHeight = 18,
                MinWidth = 18,
                FontSize = 9,
                Tag = session
            };
            ToolTip.SetTip(closeButton, "Close tab");
            closeButton.Click += OnCloseTabClicked;
            panel.Children.Add(closeButton);

            container.Child = panel;
            return container;
        }

        private async void OnTabHeaderDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is Control source && (source is Button || source.FindAncestorOfType<Button>() != null)) return;
            if (!(sender is Control control)) return;
            if (!(control.Tag is TerminalSession session)) return;

            SelectSession(session);
            await EditSessionTabAsync(session).ConfigureAwait(true);
        }

        private void OnTabHeaderContextRequested(object? sender, ContextRequestedEventArgs e)
        {
            if (!(sender is Control control)) return;
            if (!(control.Tag is TerminalSession session)) return;

            SelectSession(session);
            BuildTabHeaderContextMenu(session).Open(control);
            e.Handled = true;
        }

        private ContextMenu BuildTabHeaderContextMenu(TerminalSession session)
        {
            return new ContextMenu
            {
                ItemsSource = new MenuItem[]
                {
                    CreateAsyncMenuItem("Duplicate", async delegate { await DuplicateSessionTabAsync(session).ConfigureAwait(true); })
                }
            };
        }

        private static MenuItem CreateAsyncMenuItem(string header, Func<Task> onClick)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += async delegate { await onClick().ConfigureAwait(true); };
            return item;
        }

        private async void OnTabHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is Control source && (source is Button || source.FindAncestorOfType<Button>() != null)) return;
            if (!(sender is Control control)) return;
            if (!(control.Tag is TerminalSession session)) return;
            if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;

            SelectSession(session);
            _DraggedSession = session;
            MarkDraggedHeader(session);
            try
            {
                DataTransfer data = new DataTransfer();
                data.Add(DataTransferItem.CreateText("termrig-workspace-tab:" + _Sessions.IndexOf(session)));
                await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move).ConfigureAwait(true);
            }
            finally
            {
                ClearHeaderDragVisuals();
                _DraggedSession = null;
            }
        }

        private void OnTabHeadersDragOver(object? sender, DragEventArgs e)
        {
            e.DragEffects = _DraggedSession != null ? DragDropEffects.Move : DragDropEffects.None;
            MarkDropTargetHeader(GetTabHeaderDropTarget(e), e.DragEffects != DragDropEffects.None);
            e.Handled = true;
        }

        private async void OnTabHeadersDrop(object? sender, DragEventArgs e)
        {
            if (_DraggedSession == null) return;

            Int32 sourceIndex = _Sessions.IndexOf(_DraggedSession);
            if (sourceIndex < 0) return;

            Int32 targetIndex = GetTabHeaderDropIndex(e);
            _Sessions.RemoveAt(sourceIndex);
            TerminalTabHeaders.Children.Remove(_DraggedSession.Header);
            if (sourceIndex < targetIndex) targetIndex--;
            targetIndex = Math.Clamp(targetIndex, 0, _Sessions.Count);
            _Sessions.Insert(targetIndex, _DraggedSession);
            TerminalTabHeaders.Children.Insert(targetIndex, _DraggedSession.Header);
            SelectSession(_DraggedSession);
            await PersistProfileTabOrderAsync().ConfigureAwait(true);
            ClearDropTargetHeader();
            e.Handled = true;
        }

        private void OnTabHeadersDragLeave(object? sender, DragEventArgs e)
        {
            ClearDropTargetHeader();
        }

        private Int32 GetTabHeaderDropIndex(DragEventArgs e)
        {
            if (e.Source is Control source)
            {
                Control? current = source;
                while (current != null)
                {
                    if (current is Border border && border.Tag is TerminalSession session)
                    {
                        Int32 index = _Sessions.IndexOf(session);
                        if (index < 0) return _Sessions.Count;
                        return e.GetPosition(border).X > border.Bounds.Width / 2 ? index + 1 : index;
                    }

                    current = current.GetVisualParent() as Control;
                }
            }

            return _Sessions.Count;
        }

        private Control? GetTabHeaderDropTarget(DragEventArgs e)
        {
            if (e.Source is Control source)
            {
                Control? current = source;
                while (current != null)
                {
                    if (current is Border border && border.Tag is TerminalSession)
                    {
                        return border;
                    }

                    current = current.GetVisualParent() as Control;
                }
            }

            return null;
        }

        private void MarkDraggedHeader(TerminalSession session)
        {
            if (session.Header is Control header)
            {
                header.Opacity = 0.55;
                header.Cursor = new Cursor(StandardCursorType.SizeAll);
            }
        }

        private void MarkDropTargetHeader(Control? header, bool isValidTarget)
        {
            if (!isValidTarget || header == null || (_DraggedSession != null && header == _DraggedSession.Header))
            {
                ClearDropTargetHeader();
                return;
            }

            if (_DropTargetHeader == header) return;

            ClearDropTargetHeader();
            _DropTargetHeader = header;
            header.Opacity = 0.78;
            header.Cursor = new Cursor(StandardCursorType.SizeAll);
        }

        private void ClearHeaderDragVisuals()
        {
            if (_DraggedSession?.Header is Control header)
            {
                header.Opacity = 1;
                header.Cursor = null;
            }

            ClearDropTargetHeader();
        }

        private void ClearDropTargetHeader()
        {
            if (_DropTargetHeader == null) return;
            if (_DropTargetHeader != _DraggedSession?.Header) _DropTargetHeader.Opacity = 1;
            _DropTargetHeader.Cursor = null;
            _DropTargetHeader = null;
        }

        private async Task DuplicateSessionTabAsync(TerminalSession session)
        {
            Int32 sessionIndex = _Sessions.IndexOf(session);
            if (sessionIndex < 0) return;

            CaptureSessionDirectory(session);
            TerminalTabProfile duplicate = session.TabProfile.CloneForDuplicate();
            TerminalProfileDefaults.ApplyShellFontDefaults(_Profile, duplicate.Shell);

            Int32 profileIndex = _Profile.Tabs.IndexOf(session.TabProfile);
            if (profileIndex >= 0)
            {
                _Profile.Tabs.Insert(profileIndex + 1, duplicate);
            }
            else
            {
                _Profile.Tabs.Add(duplicate);
            }

            TerminalSession duplicateSession = AddTerminalTab(duplicate, true, true, sessionIndex + 1);
            CaptureCurrentDirectories();
            await _ProfileStore.UpsertAsync(_Profile, CancellationToken.None).ConfigureAwait(true);
            await LaunchTerminalAsync(duplicateSession, duplicateSession.LaunchPlan).ConfigureAwait(true);
        }

        private async Task PersistProfileTabOrderAsync()
        {
            List<TerminalTabProfile> reorderedTabs = _Sessions
                .Where(item => item.IsProfileMember)
                .Select(item => item.TabProfile)
                .ToList();
            if (reorderedTabs.Count < 1) return;

            List<TerminalTabProfile> existingTabs = _Profile.Tabs.ToList();
            Int32 insertIndex = existingTabs
                .Select((item, index) => new { item, index })
                .Where(item => reorderedTabs.Contains(item.item))
                .Select(item => item.index)
                .DefaultIfEmpty(0)
                .Min();

            _Profile.Tabs.RemoveAll(item => reorderedTabs.Contains(item));
            insertIndex = Math.Clamp(insertIndex, 0, _Profile.Tabs.Count);
            _Profile.Tabs.InsertRange(insertIndex, reorderedTabs);
            CaptureCurrentDirectories();
            await _ProfileStore.UpsertAsync(_Profile, CancellationToken.None).ConfigureAwait(true);
        }

        private void OnUnsavedTabMenuClicked(object? sender, RoutedEventArgs e)
        {
            if (!(sender is Control control)) return;
            if (!(control.Tag is TerminalSession session)) return;

            ContextMenu menu = new ContextMenu();
            MenuItem addItem = new MenuItem
            {
                Header = "Add to profile",
                Tag = session
            };
            addItem.Click += OnAddTransientTabToProfileClicked;
            menu.Items.Add(addItem);
            control.ContextMenu = menu;
            menu.Open(control);
        }

        private async void OnAddTransientTabToProfileClicked(object? sender, RoutedEventArgs e)
        {
            if (!(sender is Control control)) return;
            if (!(control.Tag is TerminalSession session)) return;
            if (session.IsProfileMember) return;

            CaptureSessionDirectory(session);
            _Profile.Tabs.Add(session.TabProfile);
            session.IsProfileMember = true;
            ReplaceTabHeader(session);
            await _ProfileStore.UpsertAsync(_Profile, CancellationToken.None).ConfigureAwait(true);
        }

        private void OnCloseTabClicked(object? sender, RoutedEventArgs e)
        {
            if (!(sender is Control control)) return;
            if (!(control.Tag is TerminalSession session)) return;

            CloseSession(session);
        }

        private async Task ConfirmAndCloseSelectedTabAsync()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            if (_IsTerminalCloseConfirmationOpen) return;

            _IsTerminalCloseConfirmationOpen = true;
            bool confirmed = false;
            try
            {
                DeleteConfirmationWindow confirmation = new DeleteConfirmationWindow(
                    "Close terminal",
                    "Close active terminal?",
                    "This will close \"" + session.TabProfile.Name + "\" and stop its terminal session.",
                    "Close terminal");

                confirmed = await confirmation.ShowDialog<bool>(this).ConfigureAwait(true);
            }
            finally
            {
                _IsTerminalCloseConfirmationOpen = false;
            }

            if (!confirmed) return;

            bool willCloseWorkspace = _Sessions.Count == 1;
            CloseSession(session, willCloseWorkspace);
        }

        private void CloseSession(TerminalSession session, bool workspaceCloseAlreadyConfirmed = false)
        {
            if (_IsClosingWorkspace) return;
            int removedIndex = _Sessions.IndexOf(session);
            SaveRestoreSnapshotNow(session);
            session.IsClosingByTermrig = true;
            UnwireTerminalSessionEvents(session);

            _Sessions.Remove(session);
            _SessionsByTerminal.Remove(session.Terminal);
            TerminalTabHeaders.Children.Remove(session.Header);
            TerminalSurface.Children.Remove(session.Terminal);
            QueueTerminalKill(session);

            if (_Sessions.Count < 1)
            {
                if (workspaceCloseAlreadyConfirmed)
                {
                    _HasConfirmedWorkspaceClose = true;
                }

                Close();
                return;
            }

            if (_SelectedSession == session)
            {
                int nextIndex = Math.Clamp(removedIndex, 0, _Sessions.Count - 1);
                SelectSession(_Sessions[nextIndex]);
            }
            else
            {
                UpdateTabHeaderStates();
            }
        }

        private void SelectSession(TerminalSession session)
        {
            if (!_Sessions.Contains(session)) return;
            _SelectedSession = session;
            session.HasAttention = false;

            bool renderActive = IsWorkspaceRenderActive();
            foreach (TerminalSession item in _Sessions)
            {
                bool selected = item == session;
                item.Terminal.IsRenderForeground = IsActive;
                item.Terminal.IsRenderPaused = ShouldPauseRendering(renderActive, selected);
                item.Terminal.Opacity = selected ? 1 : 0;
                item.Terminal.IsHitTestVisible = selected;
                item.Terminal.SetValue(Panel.ZIndexProperty, selected ? 1 : 0);
            }

            UpdateTabHeaderStates();
            FocusTerminal(session);
        }

        private void OnWorkspaceDeactivated(object? sender, EventArgs e)
        {
            // Reevaluate the application preference when focus moves to another window.
            UpdateRenderActivation();
        }

        /// <summary>
        /// Whether this workspace may render, accounting for minimization and the global preference.
        /// </summary>
        /// <param name="assumeActive">
        /// Treat the window as active regardless of <see cref="Window.IsActive"/>. Required when called
        /// from the <c>Activated</c> handler, because Avalonia raises that event before it sets
        /// <c>IsActive = true</c>.
        /// </param>
        private bool IsWorkspaceRenderActive(bool assumeActive = false)
        {
            return CanRenderWorkspace(assumeActive || IsActive, WindowState == WindowState.Minimized,
                UpdateUnfocusedWindows);
        }

        /// <summary>
        /// Applies the current activation state to every terminal's <c>IsRenderPaused</c> flag.
        /// </summary>
        /// <param name="assumeActive">See <see cref="IsWorkspaceRenderActive(bool)"/>.</param>
        private void UpdateRenderActivation(bool assumeActive = false)
        {
            bool renderActive = IsWorkspaceRenderActive(assumeActive);
            TerminalSession? selected = _SelectedSession;
            foreach (TerminalSession item in _Sessions)
            {
                item.Terminal.IsRenderForeground = assumeActive || IsActive;
                item.Terminal.IsRenderPaused = ShouldPauseRendering(renderActive, item == selected);
            }
        }

        internal static bool CanRenderWorkspace(bool isActive, bool isMinimized, bool updateUnfocusedWindows)
        {
            return !isMinimized && (isActive || updateUnfocusedWindows);
        }

        /// <summary>
        /// Decides whether a terminal should defer painting: a terminal renders only when its window
        /// is eligible to render and it is the selected tab; otherwise it pauses.
        /// </summary>
        /// <param name="windowRenderActive">Whether the owning window is eligible to render.</param>
        /// <param name="isSelectedTab">Whether the terminal is the selected tab in its window.</param>
        /// <returns>True to pause rendering; false to render.</returns>
        internal static bool ShouldPauseRendering(bool windowRenderActive, bool isSelectedTab)
        {
            return !windowRenderActive || !isSelectedTab;
        }

        private void FocusSelectedTerminal()
        {
            TerminalSession? session = GetSelectedSession();
            if (session == null) return;
            FocusTerminal(session);
        }

        private TerminalSession? GetSelectedSession()
        {
            return _SelectedSession;
        }

        private void ReplaceTabHeader(TerminalSession session)
        {
            int index = _Sessions.IndexOf(session);
            if (index < 0) return;

            TerminalTabHeaders.Children.Remove(session.Header);
            session.Header = BuildTabHeader(session);
            TerminalTabHeaders.Children.Insert(index, session.Header);
            UpdateTabHeaderStates();
        }

        private void UpdateTabHeaderStates()
        {
            foreach (TerminalSession session in _Sessions)
            {
                if (session.Header is Border border)
                {
                    bool selected = session == _SelectedSession;
                    border.Background = Brush.Parse(selected ? "#1F6FEB" : session.HasAttention ? "#27161A" : "#121820");
                    border.BorderBrush = Brush.Parse(selected ? "#58A6FF" : session.HasAttention ? "#F85149" : "#35424F");
                    SetAttentionIndicatorVisibility(border, session.HasAttention);
                }
            }
        }

        private static void SetAttentionIndicatorVisibility(Border header, bool isVisible)
        {
            if (!(header.Child is StackPanel panel)) return;

            foreach (Control child in panel.Children)
            {
                if (child.Tag as string == AttentionIndicatorTag)
                {
                    child.IsVisible = isVisible;
                    return;
                }
            }
        }

        private void OnTerminalBellRang(object? sender, RoutedEventArgs e)
        {
            TerminalSession? session = FindSessionForTerminalEvent(sender, e);
            if (session == null) return;

            if (session == _SelectedSession && IsActive)
            {
                ClearAttention(session);
            }
            else
            {
                MarkAttention(session);
            }

            e.Handled = true;
        }

        private TerminalSession? FindSessionForTerminalEvent(object? sender, RoutedEventArgs e)
        {
            if (sender is TerminalControl terminal)
            {
                return GetSessionForTerminal(terminal);
            }

            if (e.Source is TerminalControl sourceTerminal)
            {
                return GetSessionForTerminal(sourceTerminal);
            }

            if (e.Source is Control sourceControl)
            {
                TerminalControl? parentTerminal = sourceControl.FindAncestorOfType<TerminalControl>();
                if (parentTerminal != null)
                {
                    return GetSessionForTerminal(parentTerminal);
                }
            }

            return null;
        }

        /// <summary>
        /// Resolves the session that owns a terminal control in O(1), or null if unknown.
        /// </summary>
        private TerminalSession? GetSessionForTerminal(TerminalControl? terminal)
        {
            if (terminal == null) return null;
            return _SessionsByTerminal.TryGetValue(terminal, out TerminalSession? session) ? session : null;
        }

        private void MarkAttention(TerminalSession session)
        {
            if (session.HasAttention) return;

            session.HasAttention = true;
            UpdateTabHeaderStates();
        }

        private void ClearAttention(TerminalSession? session)
        {
            if (session == null) return;
            if (!session.HasAttention) return;

            session.HasAttention = false;
            UpdateTabHeaderStates();
        }

        private void WireTerminalSessionEvents(TerminalSession session)
        {
            session.Terminal.ProcessExited += OnTerminalProcessExited;
            session.Terminal.OutputReceived += OnTerminalOutputReceived;
            TerminalView.AddBellRangHandler(session.Terminal, OnTerminalBellRang);
        }

        private void UnwireTerminalSessionEvents(TerminalSession session)
        {
            session.Terminal.ProcessExited -= OnTerminalProcessExited;
            session.Terminal.OutputReceived -= OnTerminalOutputReceived;
            TerminalView.RemoveBellRangHandler(session.Terminal, OnTerminalBellRang);
        }

        private void OnTerminalOutputReceived(object? sender, EventArgs e)
        {
            if (!(sender is TerminalControl terminal)) return;

            TerminalSession? session = GetSessionForTerminal(terminal);
            if (session == null) return;
            session.LastOutputTimestamp = Stopwatch.GetTimestamp();
            QueueRestoreSnapshotSave(session);
        }

        private static void FocusTerminal(TerminalSession session)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                session.Terminal.FocusTerminalInput();
                return;
            }

            Dispatcher.UIThread.Post(
                () => session.Terminal.FocusTerminalInput(),
                DispatcherPriority.Input);
        }

        private static async Task PasteIntoTerminalAsync(TerminalControl terminal)
        {
            await terminal.PasteAsync().ConfigureAwait(true);
        }

        private async Task RunStartupCommandsAsync(TerminalSession session, List<string> startupCommands)
        {
            if (startupCommands.Count < 1) return;

            try
            {
                await WaitForShellReadyAsync(session).ConfigureAwait(true);
                foreach (string command in startupCommands)
                {
                    if (session.IsClosingByTermrig) return;
                    await SendToTerminalAsync(session.Terminal, command + "\r").ConfigureAwait(true);
                    await Task.Delay(50).ConfigureAwait(true);
                }
            }
            catch (Exception exception)
            {
                WriteTerminalCrashLog(session.TabProfile, "Terminal startup script failed.", exception.ToString());
            }
        }

        /// <summary>
        /// Wait until the shell has drawn its prompt, approximated as output followed by a quiet period.
        /// Typing before the line editor starts makes the PTY echo the command above the prompt.
        /// </summary>
        private static async Task WaitForShellReadyAsync(TerminalSession session)
        {
            long started = Stopwatch.GetTimestamp();
            while (!session.IsClosingByTermrig && Stopwatch.GetElapsedTime(started) < ShellReadyTimeout)
            {
                long lastOutput = session.LastOutputTimestamp;
                if (lastOutput != 0 && Stopwatch.GetElapsedTime(lastOutput) >= ShellReadyQuietPeriod) return;
                await Task.Delay(ShellReadyPollInterval).ConfigureAwait(true);
            }
        }

        private static async Task SendToTerminalAsync(TerminalControl terminal, string text)
        {
            await terminal.SendTextAsync(text, CancellationToken.None).ConfigureAwait(true);
        }

        private void QueueTerminalKill(TerminalSession session)
        {
            _ = Task.Run(delegate
            {
                try
                {
                    KillTerminalProcess(session.Terminal);
                }
                catch (Exception exception)
                {
                    WriteTerminalCrashLog(session.TabProfile, "Terminal close failed.", exception.ToString());
                }
            });
        }

        private static void KillTerminalProcess(TerminalControl terminal)
        {
            terminal.TerminateSession();
        }

        private void CaptureSessionDirectory(TerminalSession session)
        {
            if (session.PreserveConfiguredStartingDirectory) return;
            if (!String.IsNullOrWhiteSpace(session.Terminal.CurrentDirectory))
            {
                session.TabProfile.StartingDirectory = session.Terminal.CurrentDirectory;
            }
        }

        private static bool StartingDirectoriesMatch(string? first, string? second)
        {
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return String.Equals(first ?? String.Empty, second ?? String.Empty, comparison);
        }

        private static void ApplyTerminalAppearance(TerminalControl terminal, TerminalProfile profile, TerminalTabProfile tab, ColorScheme scheme)
        {
            string fontFamily = tab.FontFamily ?? profile.FontFamily ?? GetDefaultTerminalFontFamily();
            double fontSize = tab.FontSize ?? profile.FontSize ?? Constants.DefaultTerminalFontSize;
            ApplyFontFamily(terminal, fontFamily);
            terminal.FontSize = fontSize;
            terminal.BufferSize = ResolveTerminalBufferSize(tab);
            terminal.Options = BuildTerminalOptions(tab);
            terminal.Background = Brush.Parse(scheme.Background);
            terminal.Foreground = Brush.Parse(scheme.Foreground);
            terminal.RecordPtyOutput = tab.RecordPtyOutput;
            terminal.PtyRecordingDirectory = tab.PtyRecordingDirectory;
        }

        private static int ResolveTerminalBufferSize(TerminalTabProfile tab)
        {
            return tab.ScrollbackBufferSize ?? Constants.DefaultTerminalBufferSize;
        }

        private static int ResolveRestoreLineLimit(TerminalTabProfile tab)
        {
            return tab.RestoreScrollbackLineLimit ?? Constants.DefaultTerminalRestoreLineLimit;
        }

        /// <summary>
        /// Clear the scrollback history of an open profile tab and delete its saved restore snapshot.
        /// </summary>
        /// <param name="tabId">Tab identifier.</param>
        /// <returns>True if the tab is open in this workspace.</returns>
        public async Task<bool> ClearTabHistoryAsync(string tabId)
        {
            TerminalSession? session = _Sessions.FirstOrDefault(item => item.IsProfileMember && item.TabProfile.Id == tabId);
            if (session == null) return false;

            session.Terminal.ClearScrollback();
            Interlocked.Exchange(ref session.RestoreSaveDirty, 0);
            await _TerminalRestoreStore.DeleteAsync(_Profile, session.TabProfile, CancellationToken.None).ConfigureAwait(true);
            return true;
        }

        private async Task ApplyRestoreSnapshotIfAvailableAsync(TerminalSession session)
        {
            if (!session.IsProfileMember)
                return;

            if (!session.TabProfile.RestoreScrollbackEnabled)
            {
                await _TerminalRestoreStore.DeleteAsync(_Profile, session.TabProfile, CancellationToken.None).ConfigureAwait(false);
                return;
            }

            TerminalBufferSnapshot? snapshot = await _TerminalRestoreStore
                .LoadAsync(_Profile, session.TabProfile, CancellationToken.None)
                .ConfigureAwait(false);
            if (snapshot == null)
                return;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                session.Terminal.ApplyRestoreSnapshot(snapshot);
            });
        }

        private void QueueRestoreSnapshotSave(TerminalSession session)
        {
            if (!session.IsProfileMember)
                return;

            Interlocked.Exchange(ref session.RestoreSaveDirty, 1);
            if (Interlocked.CompareExchange(ref session.RestoreSaveScheduled, 1, 0) == 0)
            {
                _ = SaveRestoreSnapshotAfterQuietPeriodAsync(session);
            }
        }

        private async Task SaveRestoreSnapshotAfterQuietPeriodAsync(TerminalSession session)
        {
            try
            {
                while (!session.IsClosingByTermrig)
                {
                    await Task.Delay(RestoreSaveDebounce).ConfigureAwait(false);
                    if (Interlocked.Exchange(ref session.RestoreSaveDirty, 0) == 0)
                        return;

                    await SaveRestoreSnapshotAsync(session, CancellationToken.None).ConfigureAwait(false);

                    if (Volatile.Read(ref session.RestoreSaveDirty) == 0)
                        return;
                }
            }
            catch (Exception exception)
            {
                WriteTerminalCrashLog(session.TabProfile, "Terminal restore snapshot save failed.", exception.ToString());
            }
            finally
            {
                Interlocked.Exchange(ref session.RestoreSaveScheduled, 0);
                if (!session.IsClosingByTermrig &&
                    Volatile.Read(ref session.RestoreSaveDirty) != 0 &&
                    Interlocked.CompareExchange(ref session.RestoreSaveScheduled, 1, 0) == 0)
                {
                    _ = SaveRestoreSnapshotAfterQuietPeriodAsync(session);
                }
            }
        }

        private void SaveRestoreSnapshotNow(TerminalSession session)
        {
            if (!session.IsProfileMember)
                return;

            Interlocked.Exchange(ref session.RestoreSaveDirty, 0);
            _ = SaveRestoreSnapshotAsync(session, CancellationToken.None);
        }

        private async Task SaveAllRestoreSnapshotsAsync()
        {
            foreach (TerminalSession session in _Sessions.ToList())
            {
                if (!session.IsProfileMember) continue;
                Interlocked.Exchange(ref session.RestoreSaveDirty, 0);
                await SaveRestoreSnapshotAsync(session, CancellationToken.None).ConfigureAwait(true);
            }
        }

        private async Task SaveRestoreSnapshotAsync(TerminalSession session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!session.IsProfileMember)
                return;

            if (!session.TabProfile.RestoreScrollbackEnabled)
            {
                await _TerminalRestoreStore.DeleteAsync(_Profile, session.TabProfile, token).ConfigureAwait(false);
                return;
            }

            int lineLimit = ResolveRestoreLineLimit(session.TabProfile);
            TerminalBufferSnapshot? snapshot = session.Terminal.ExportRestoreSnapshot(lineLimit);

            if (snapshot == null)
                return;

            string workingDirectory = session.Terminal.CurrentDirectory ?? session.TabProfile.StartingDirectory;
            await _TerminalRestoreStore
                .SaveAsync(_Profile, session.TabProfile, snapshot, lineLimit, workingDirectory, token)
                .ConfigureAwait(false);
        }

        private static XTerm.Options.TerminalOptions BuildTerminalOptions(TerminalTabProfile tab)
        {
            return new XTerm.Options.TerminalOptions
            {
                ConvertEol = !OperatingSystem.IsWindows(),
                Scrollback = ResolveTerminalBufferSize(tab),
                TermName = "xterm-256color",
                TrimSelectionTrailingWhitespace = tab.TrimSelectionTrailingWhitespace
            };
        }

        private static void ApplyFontFamily(TerminalControl terminal, string fontFamily)
        {
            try
            {
                terminal.FontFamily = TerminalFonts.Resolve(fontFamily);
            }
            catch (FormatException)
            {
            }
        }

        private static string GetDefaultTerminalFontFamily()
        {
            return TerminalFonts.DefaultFamilyName;
        }

        private async void ShowTerminalLaunchError(TerminalTabProfile tab, ShellLaunchPlan plan, Exception exception)
        {
            string details = BuildLaunchFailureDetails(tab, plan, exception);
            TextPromptWindow prompt = new TextPromptWindow(
                "Terminal launch failed",
                "Could not open tab \"" + tab.Name + "\"",
                details);
            await prompt.ShowDialog<string?>(this).ConfigureAwait(true);
        }

        private void WriteTerminalCrashLog(TerminalTabProfile tab, string summary, string details)
        {
            _CrashLogStore.Write(_Profile.Name, tab.Name, summary, details);
        }

        private static string BuildLaunchFailureDetails(TerminalTabProfile tab, ShellLaunchPlan plan, Exception exception)
        {
            return
                "Tab: " + tab.Name + Environment.NewLine +
                "Executable: " + plan.Executable + Environment.NewLine +
                "Directory: " + plan.StartingDirectory + Environment.NewLine +
                "Args: " + String.Join(" ", plan.Arguments) + Environment.NewLine +
                "Error: " + exception;
        }

        #endregion
    }
}
