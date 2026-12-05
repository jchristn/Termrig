namespace Termrig.App.Services
{
    using Avalonia.Controls;
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The tray icon's native menu. It is rebuilt in place from <see cref="TrayMenuModel"/> whenever the state it
    /// shows changes, and before it opens where the platform says so.
    /// </summary>
    internal sealed class TrayMenu
    {
        #region Private-Members

        private readonly Func<TrayMenuState> _GetState;
        private readonly Action<TrayCommand, string> _Execute;
        private string _Fingerprint = String.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Create the tray menu.
        /// </summary>
        /// <param name="getState">Reads the current state.</param>
        /// <param name="execute">Runs a clicked command.</param>
        internal TrayMenu(Func<TrayMenuState> getState, Action<TrayCommand, string> execute)
        {
            _GetState = getState ?? throw new ArgumentNullException(nameof(getState));
            _Execute = execute ?? throw new ArgumentNullException(nameof(execute));
            Menu.NeedsUpdate += delegate { Refresh(); };
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// The menu attached to the tray icon. It is updated in place and never replaced.
        /// </summary>
        internal NativeMenu Menu { get; } = new NativeMenu();

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Rebuild the menu if anything it shows has changed.
        /// </summary>
        internal void Refresh()
        {
            List<TrayMenuEntry> entries = TrayMenuModel.Build(_GetState());
            string fingerprint = TrayMenuModel.Fingerprint(entries);
            if (Menu.Items.Count > 0 && fingerprint == _Fingerprint) return;

            _Fingerprint = fingerprint;
            Menu.Items.Clear();
            foreach (TrayMenuEntry entry in entries)
            {
                Menu.Items.Add(Convert(entry));
            }
        }

        #endregion

        #region Private-Methods

        private NativeMenuItemBase Convert(TrayMenuEntry entry)
        {
            if (entry.Kind == TrayMenuEntryKind.Separator) return new NativeMenuItemSeparator();

            NativeMenuItem item = new NativeMenuItem(EscapeHeader(entry.Header)) { IsEnabled = entry.IsEnabled };
            if (entry.Kind == TrayMenuEntryKind.Submenu)
            {
                NativeMenu submenu = new NativeMenu();
                foreach (TrayMenuEntry child in entry.Children)
                {
                    submenu.Items.Add(Convert(child));
                }

                item.Menu = submenu;
                return item;
            }

            if (entry.IsChecked.HasValue)
            {
                item.ToggleType = MenuItemToggleType.CheckBox;
                item.IsChecked = entry.IsChecked.Value;
            }

            if (entry.Command != TrayCommand.None)
            {
                TrayCommand command = entry.Command;
                string argument = entry.Argument;
                item.Click += delegate { _Execute(command, argument); };
            }

            return item;
        }

        /// <summary>
        /// Native menus on every platform treat "_" as an access-key marker and drop it; double it so names such
        /// as "api_dev" show as typed.
        /// </summary>
        /// <param name="header">Text.</param>
        /// <returns>Escaped text.</returns>
        internal static string EscapeHeader(string header)
        {
            return header.Replace("_", "__", StringComparison.Ordinal);
        }

        #endregion
    }
}
