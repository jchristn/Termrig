namespace Termrig.App.Services
{
    using System;
    using System.Reflection;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Product facts shown by the About window, the tray and the Help menus. The tagline, copyright, license and
    /// repository match publisher.json; a test keeps them in step.
    /// </summary>
    public static class ProductInfo
    {
        #region Public-Members

        /// <summary>Product name.</summary>
        public const string Name = "Termrig";

        /// <summary>One-line description.</summary>
        public const string Tagline = "Open groups of terminal tabs as one workspace";

        /// <summary>Author.</summary>
        public const string Author = "Joel Christner";

        /// <summary>Copyright line.</summary>
        public const string Copyright = "Copyright (c) 2026 Joel Christner";

        /// <summary>License name.</summary>
        public const string License = "MIT";

        /// <summary>Source repository.</summary>
        public const string RepositoryUrl = "https://github.com/jchristn/Termrig";

        /// <summary>Repository URL without the scheme, for display.</summary>
        public const string RepositoryDisplay = "github.com/jchristn/Termrig";

        /// <summary>Issue tracker.</summary>
        public const string IssuesUrl = RepositoryUrl + "/issues";

        /// <summary>Changelog.</summary>
        public const string ChangelogUrl = RepositoryUrl + "/blob/main/CHANGELOG.md";

        /// <summary>Releases.</summary>
        public const string ReleasesUrl = RepositoryUrl + "/releases";

        /// <summary>Third-party notices.</summary>
        public const string ThirdPartyNoticesUrl = RepositoryUrl + "/blob/main/THIRD-PARTY-NOTICES.md";

        /// <summary>License text.</summary>
        public const string LicenseUrl = RepositoryUrl + "/blob/main/LICENSE.md";

        /// <summary>Discord invitation.</summary>
        public const string DiscordUrl = "https://discord.gg/tRAN8HgvK5";

        /// <summary>
        /// Running version without the source revision suffix, such as "0.1.2".
        /// </summary>
        public static string Version
        {
            get
            {
                Assembly assembly = typeof(ProductInfo).Assembly;
                string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (String.IsNullOrWhiteSpace(version)) version = assembly.GetName().Version?.ToString(3) ?? "unknown";

                // Strip the "+<commit>" source revision suffix the SDK appends.
                int plus = version.IndexOf('+');
                return plus > 0 ? version.Substring(0, plus) : version;
            }
        }

        /// <summary>
        /// The tray's first line, such as "Termrig v0.1.2".
        /// </summary>
        public static string VersionLine
        {
            get
            {
                return Name + " v" + Version;
            }
        }

        /// <summary>
        /// Operating system and architecture, such as "macOS arm64".
        /// </summary>
        public static string Platform
        {
            get
            {
                string os = OperatingSystem.IsWindows() ? "Windows"
                    : OperatingSystem.IsMacOS() ? "macOS"
                    : OperatingSystem.IsLinux() ? "Linux"
                    : RuntimeInformation.OSDescription;
                return os + " " + RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
            }
        }

        /// <summary>
        /// Text copied by About's Copy Version Info, for bug reports.
        /// </summary>
        public static string VersionReport
        {
            get
            {
                return Name + " " + Version + Environment.NewLine +
                    "OS: " + RuntimeInformation.OSDescription + " (" + RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant() + ")" + Environment.NewLine +
                    "Runtime: " + RuntimeInformation.FrameworkDescription;
            }
        }

        #endregion
    }
}
