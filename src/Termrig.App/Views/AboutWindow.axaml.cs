namespace Termrig.App.Views
{
    using Avalonia.Controls;
    using Avalonia.Input;
    using Avalonia.Input.Platform;
    using Avalonia.Threading;
    using System;
    using Termrig.App.Services;

    /// <summary>
    /// About dialog, shown from the tray, the macOS application menu and the Profiles window.
    /// </summary>
    public partial class AboutWindow : Window
    {
        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate the about dialog.
        /// </summary>
        public AboutWindow()
        {
            InitializeComponent();
            NameText.Text = ProductInfo.Name;
            TaglineText.Text = ProductInfo.Tagline;
            VersionText.Text = "Version " + ProductInfo.Version + " · " + ProductInfo.Platform;
            AuthorText.Text = "by " + ProductInfo.Author;
            CopyrightText.Text = ProductInfo.Copyright;

            SetLink(RepositoryLink, ProductInfo.RepositoryDisplay, ProductInfo.RepositoryUrl);
            SetLink(DiscordLink, null, ProductInfo.DiscordUrl);
            SetLink(LicenseLink, ProductInfo.License + " License", ProductInfo.LicenseUrl);
            SetLink(NoticesLink, null, ProductInfo.ThirdPartyNoticesUrl);

            CopyVersionButton.Click += OnCopyVersionClicked;
            CloseButton.Click += delegate { Close(); };
            KeyDown += OnKeyDown;
        }

        #endregion

        #region Private-Methods

        private static void SetLink(HyperlinkButton link, string? text, string url)
        {
            if (text != null) link.Content = text;
            link.NavigateUri = new Uri(url);
        }

        private async void OnCopyVersionClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            IClipboard? clipboard = Clipboard;
            if (clipboard == null) return;

            await clipboard.SetTextAsync(ProductInfo.VersionReport).ConfigureAwait(true);
            CopyVersionButton.Content = "Copied";
            DispatcherTimer.RunOnce(delegate { CopyVersionButton.Content = "Copy Version Info"; }, TimeSpan.FromSeconds(1.5));
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }

        #endregion
    }
}
