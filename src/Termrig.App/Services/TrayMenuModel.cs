namespace Termrig.App.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;

    /// <summary>
    /// What a tray menu item does when clicked.
    /// </summary>
    public enum TrayCommand
    {
        /// <summary>Nothing (labels, separators, submenus).</summary>
        None,
        /// <summary>Show the About window.</summary>
        ShowAbout,
        /// <summary>Show the Profiles window.</summary>
        ShowProfiles,
        /// <summary>Open a profile, or bring its open workspace to the front. Argument: profile id.</summary>
        OpenProfile,
        /// <summary>Bring one workspace to the front. Argument: workspace id.</summary>
        FocusWorkspace,
        /// <summary>Bring every workspace to the front.</summary>
        BringAllToFront,
        /// <summary>Close every workspace after one confirmation.</summary>
        CloseAllWorkspaces,
        /// <summary>Create a profile in the Profiles window.</summary>
        NewProfile,
        /// <summary>Create a color scheme.</summary>
        NewColorScheme,
        /// <summary>Edit a color scheme. Argument: scheme name.</summary>
        EditColorScheme,
        /// <summary>Show application settings.</summary>
        ShowSettings,
        /// <summary>Turn start at login on or off.</summary>
        ToggleStartAtLogin,
        /// <summary>Open a web page. Argument: URL.</summary>
        OpenUrl,
        /// <summary>Open the ~/.termrig folder.</summary>
        OpenDataFolder,
        /// <summary>Open the crash log folder.</summary>
        OpenCrashLogs,
        /// <summary>Quit Termrig.</summary>
        Quit
    }

    /// <summary>
    /// Kind of tray menu entry.
    /// </summary>
    public enum TrayMenuEntryKind
    {
        /// <summary>Clickable item, or a disabled label.</summary>
        Item,
        /// <summary>Separator line.</summary>
        Separator,
        /// <summary>Submenu.</summary>
        Submenu
    }

    /// <summary>
    /// One tray menu entry, independent of the UI toolkit so the menu's contents can be tested.
    /// </summary>
    public sealed class TrayMenuEntry
    {
        #region Public-Members

        /// <summary>Entry kind.</summary>
        public TrayMenuEntryKind Kind { get; private set; } = TrayMenuEntryKind.Item;

        /// <summary>Displayed text.</summary>
        public string Header { get; private set; } = String.Empty;

        /// <summary>Command run when clicked.</summary>
        public TrayCommand Command { get; private set; } = TrayCommand.None;

        /// <summary>Command argument (profile id, workspace id, scheme name or URL).</summary>
        public string Argument { get; private set; } = String.Empty;

        /// <summary>Whether the entry can be clicked.</summary>
        public bool IsEnabled { get; private set; } = true;

        /// <summary>Check mark state, or null for an entry without one.</summary>
        public bool? IsChecked { get; private set; } = null;

        /// <summary>Submenu entries.</summary>
        public List<TrayMenuEntry> Children { get; } = new List<TrayMenuEntry>();

        #endregion

        #region Public-Methods

        /// <summary>Create a clickable item.</summary>
        /// <param name="header">Text.</param>
        /// <param name="command">Command.</param>
        /// <param name="argument">Command argument.</param>
        /// <param name="isChecked">Check mark state, or null for none.</param>
        /// <returns>Entry.</returns>
        public static TrayMenuEntry Item(string header, TrayCommand command, string argument = "", bool? isChecked = null)
        {
            return new TrayMenuEntry { Header = header, Command = command, Argument = argument, IsChecked = isChecked };
        }

        /// <summary>Create a disabled label.</summary>
        /// <param name="header">Text.</param>
        /// <returns>Entry.</returns>
        public static TrayMenuEntry Label(string header)
        {
            return new TrayMenuEntry { Header = header, IsEnabled = false };
        }

        /// <summary>Create a separator.</summary>
        /// <returns>Entry.</returns>
        public static TrayMenuEntry Separator()
        {
            return new TrayMenuEntry { Kind = TrayMenuEntryKind.Separator };
        }

        /// <summary>Create a submenu.</summary>
        /// <param name="header">Text.</param>
        /// <param name="children">Entries.</param>
        /// <returns>Entry.</returns>
        public static TrayMenuEntry Submenu(string header, IEnumerable<TrayMenuEntry> children)
        {
            TrayMenuEntry entry = new TrayMenuEntry { Kind = TrayMenuEntryKind.Submenu, Header = header };
            entry.Children.AddRange(children);
            return entry;
        }

        #endregion
    }

    /// <summary>A profile as the tray sees it.</summary>
    /// <param name="Id">Profile id.</param>
    /// <param name="Name">Profile name.</param>
    /// <param name="FolderId">Folder id, or empty at the top level.</param>
    /// <param name="IsOpen">Whether a workspace for it is open.</param>
    public sealed record TrayProfile(string Id, string Name, string FolderId, bool IsOpen);

    /// <summary>A profile folder as the tray sees it.</summary>
    /// <param name="Id">Folder id.</param>
    /// <param name="Name">Folder name.</param>
    public sealed record TrayFolder(string Id, string Name);

    /// <summary>An open workspace window as the tray sees it.</summary>
    /// <param name="Id">Workspace id.</param>
    /// <param name="ProfileName">Name of the profile it was opened from.</param>
    public sealed record TrayWorkspace(string Id, string ProfileName);

    /// <summary>
    /// Everything the tray menu is built from.
    /// </summary>
    public sealed class TrayMenuState
    {
        /// <summary>First, disabled line, such as "Termrig v0.1.2".</summary>
        public string VersionLine { get; set; } = ProductInfo.Name;

        /// <summary>Whether profiles have been loaded yet.</summary>
        public bool IsLoaded { get; set; } = false;

        /// <summary>Profiles in list order.</summary>
        public List<TrayProfile> Profiles { get; set; } = new List<TrayProfile>();

        /// <summary>Folders in list order.</summary>
        public List<TrayFolder> Folders { get; set; } = new List<TrayFolder>();

        /// <summary>Recently opened profile ids, newest first.</summary>
        public List<string> RecentProfileIds { get; set; } = new List<string>();

        /// <summary>Open workspaces in the order they were opened.</summary>
        public List<TrayWorkspace> Workspaces { get; set; } = new List<TrayWorkspace>();

        /// <summary>Color scheme names.</summary>
        public List<string> ColorSchemes { get; set; } = new List<string>();

        /// <summary>Whether start at login is offered on this platform.</summary>
        public bool StartAtLoginSupported { get; set; } = false;

        /// <summary>Whether start at login is on.</summary>
        public bool StartAtLoginEnabled { get; set; } = false;
    }

    /// <summary>
    /// Builds the tray menu's entries from a <see cref="TrayMenuState"/>.
    /// </summary>
    public static class TrayMenuModel
    {
        #region Public-Methods

        /// <summary>
        /// Build the tray menu.
        /// </summary>
        /// <param name="state">Current state.</param>
        /// <returns>Top-level entries.</returns>
        public static List<TrayMenuEntry> Build(TrayMenuState state)
        {
            ArgumentNullException.ThrowIfNull(state);

            List<TrayMenuEntry> menu = new List<TrayMenuEntry>();
            menu.Add(TrayMenuEntry.Label(state.VersionLine));
            if (state.Workspaces.Count > 0)
            {
                menu.Add(TrayMenuEntry.Label(state.Workspaces.Count == 1 ? "1 workspace open" : state.Workspaces.Count + " workspaces open"));
            }

            menu.Add(TrayMenuEntry.Separator());
            menu.Add(TrayMenuEntry.Item("About Termrig", TrayCommand.ShowAbout));
            menu.Add(TrayMenuEntry.Item("Show Profiles", TrayCommand.ShowProfiles));
            menu.Add(TrayMenuEntry.Separator());

            menu.Add(TrayMenuEntry.Submenu("Open Profile", BuildProfileEntries(state)));
            menu.Add(TrayMenuEntry.Submenu("Recent", BuildRecentEntries(state)));
            menu.Add(TrayMenuEntry.Submenu("Open Workspaces", BuildWorkspaceEntries(state)));
            menu.Add(TrayMenuEntry.Item("New Profile…", TrayCommand.NewProfile));
            menu.Add(TrayMenuEntry.Separator());

            menu.Add(TrayMenuEntry.Submenu("Color Schemes", BuildColorSchemeEntries(state)));
            menu.Add(TrayMenuEntry.Item("Settings…", TrayCommand.ShowSettings));
            if (state.StartAtLoginSupported)
            {
                menu.Add(TrayMenuEntry.Item("Start at Login", TrayCommand.ToggleStartAtLogin, isChecked: state.StartAtLoginEnabled));
            }

            menu.Add(TrayMenuEntry.Separator());
            menu.Add(TrayMenuEntry.Submenu("Help", new[]
            {
                TrayMenuEntry.Item("Termrig on GitHub", TrayCommand.OpenUrl, ProductInfo.RepositoryUrl),
                TrayMenuEntry.Item("Changelog", TrayCommand.OpenUrl, ProductInfo.ChangelogUrl),
                TrayMenuEntry.Item("Report an Issue", TrayCommand.OpenUrl, ProductInfo.IssuesUrl),
                TrayMenuEntry.Item("Join the Discord Server", TrayCommand.OpenUrl, ProductInfo.DiscordUrl),
                TrayMenuEntry.Separator(),
                TrayMenuEntry.Item("Open Data Folder", TrayCommand.OpenDataFolder),
                TrayMenuEntry.Item("Open Crash Logs", TrayCommand.OpenCrashLogs)
            }));
            menu.Add(TrayMenuEntry.Separator());
            menu.Add(TrayMenuEntry.Item("Quit Termrig", TrayCommand.Quit));
            return menu;
        }

        /// <summary>
        /// A string that changes whenever the built menu would look or act differently.
        /// </summary>
        /// <param name="entries">Entries.</param>
        /// <returns>Fingerprint.</returns>
        public static string Fingerprint(IEnumerable<TrayMenuEntry> entries)
        {
            StringBuilder builder = new StringBuilder();
            AppendFingerprint(builder, entries);
            return builder.ToString();
        }

        /// <summary>
        /// Display names for open workspaces: the profile name, with " (2)", " (3)" for further windows of the same profile.
        /// </summary>
        /// <param name="workspaces">Workspaces in opening order.</param>
        /// <returns>Names in the same order.</returns>
        public static List<string> WorkspaceNames(IReadOnlyList<TrayWorkspace> workspaces)
        {
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> names = new List<string>();
            foreach (TrayWorkspace workspace in workspaces)
            {
                seen.TryGetValue(workspace.ProfileName, out int count);
                count++;
                seen[workspace.ProfileName] = count;
                names.Add(count == 1 ? workspace.ProfileName : workspace.ProfileName + " (" + count + ")");
            }

            return names;
        }

        #endregion

        #region Private-Methods

        private static List<TrayMenuEntry> BuildProfileEntries(TrayMenuState state)
        {
            if (!state.IsLoaded) return new List<TrayMenuEntry> { TrayMenuEntry.Label("Loading profiles…") };
            if (state.Profiles.Count == 0) return new List<TrayMenuEntry> { TrayMenuEntry.Label("No profiles yet") };

            HashSet<string> folderIds = new HashSet<string>(state.Folders.Select(folder => folder.Id), StringComparer.Ordinal);
            List<TrayMenuEntry> entries = new List<TrayMenuEntry>();

            // Same order as the Profiles window: top-level profiles, then folders.
            foreach (TrayProfile profile in state.Profiles.Where(item => String.IsNullOrWhiteSpace(item.FolderId) || !folderIds.Contains(item.FolderId)))
            {
                entries.Add(ProfileItem(profile));
            }

            foreach (TrayFolder folder in state.Folders)
            {
                List<TrayMenuEntry> children = state.Profiles
                    .Where(item => item.FolderId == folder.Id)
                    .Select(ProfileItem)
                    .ToList();
                if (children.Count == 0) children.Add(TrayMenuEntry.Label("Empty folder"));
                entries.Add(TrayMenuEntry.Submenu(folder.Name, children));
            }

            return entries;
        }

        private static List<TrayMenuEntry> BuildRecentEntries(TrayMenuState state)
        {
            Dictionary<string, TrayProfile> byId = new Dictionary<string, TrayProfile>(StringComparer.Ordinal);
            foreach (TrayProfile profile in state.Profiles) byId.TryAdd(profile.Id, profile);

            List<TrayMenuEntry> entries = state.RecentProfileIds
                .Where(byId.ContainsKey)
                .Distinct(StringComparer.Ordinal)
                .Select(id => ProfileItem(byId[id]))
                .ToList();
            if (entries.Count == 0) entries.Add(TrayMenuEntry.Label("No recent profiles"));
            return entries;
        }

        private static List<TrayMenuEntry> BuildWorkspaceEntries(TrayMenuState state)
        {
            if (state.Workspaces.Count == 0) return new List<TrayMenuEntry> { TrayMenuEntry.Label("No workspaces open") };

            List<string> names = WorkspaceNames(state.Workspaces);
            List<TrayMenuEntry> entries = new List<TrayMenuEntry>();
            for (int i = 0; i < state.Workspaces.Count; i++)
            {
                entries.Add(TrayMenuEntry.Item(names[i], TrayCommand.FocusWorkspace, state.Workspaces[i].Id));
            }

            entries.Add(TrayMenuEntry.Separator());
            entries.Add(TrayMenuEntry.Item("Bring All to Front", TrayCommand.BringAllToFront));
            entries.Add(TrayMenuEntry.Item("Close All Workspaces…", TrayCommand.CloseAllWorkspaces));
            return entries;
        }

        private static List<TrayMenuEntry> BuildColorSchemeEntries(TrayMenuState state)
        {
            List<TrayMenuEntry> entries = state.ColorSchemes
                .Select(name => TrayMenuEntry.Item(name + "…", TrayCommand.EditColorScheme, name))
                .ToList();
            if (entries.Count > 0) entries.Add(TrayMenuEntry.Separator());
            entries.Add(TrayMenuEntry.Item("New Color Scheme…", TrayCommand.NewColorScheme));
            return entries;
        }

        private static TrayMenuEntry ProfileItem(TrayProfile profile)
        {
            // The check mark shows the profile is open; clicking it then brings that workspace forward.
            return TrayMenuEntry.Item(profile.Name, TrayCommand.OpenProfile, profile.Id, profile.IsOpen);
        }

        private static void AppendFingerprint(StringBuilder builder, IEnumerable<TrayMenuEntry> entries)
        {
            foreach (TrayMenuEntry entry in entries)
            {
                builder.Append((int)entry.Kind).Append('\u001f')
                    .Append(entry.Header).Append('\u001f')
                    .Append((int)entry.Command).Append('\u001f')
                    .Append(entry.Argument).Append('\u001f')
                    .Append(entry.IsEnabled ? '1' : '0')
                    .Append(entry.IsChecked == null ? '-' : entry.IsChecked.Value ? '1' : '0');
                if (entry.Children.Count > 0)
                {
                    builder.Append('{');
                    AppendFingerprint(builder, entry.Children);
                    builder.Append('}');
                }

                builder.Append('\u001e');
            }
        }

        #endregion
    }
}
