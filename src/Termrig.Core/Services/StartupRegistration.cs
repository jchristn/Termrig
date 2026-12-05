namespace Termrig.Core.Services
{
    using Microsoft.Win32;
    using System;
    using System.IO;
    using System.Runtime.Versioning;
    using System.Security;
    using System.Text;

    /// <summary>
    /// Per-user "start at login" registration. Termrig starts in the tray (<see cref="TrayArgument"/>) without
    /// showing the Profiles window. No administrative privileges are needed: a LaunchAgent on macOS, an XDG
    /// autostart entry on Linux, and an HKCU Run value on Windows.
    /// </summary>
    public static class StartupRegistration
    {
        #region Public-Members

        /// <summary>
        /// Command-line argument that starts Termrig in the tray without showing the Profiles window.
        /// </summary>
        public const string TrayArgument = "--tray";

        /// <summary>
        /// Platform name for Windows.
        /// </summary>
        public const string Windows = "windows";

        /// <summary>
        /// Platform name for macOS.
        /// </summary>
        public const string MacOS = "macos";

        /// <summary>
        /// Platform name for Linux desktops.
        /// </summary>
        public const string Linux = "linux";

        /// <summary>
        /// Label of the macOS LaunchAgent.
        /// </summary>
        public const string LaunchAgentLabel = "ai.latticetech.termrig.login";

        /// <summary>
        /// Name of the Windows Run value.
        /// </summary>
        public const string WindowsRunValueName = "Termrig";

        #endregion

        #region Private-Members

        private const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ForegroundVariable = "TERMRIG_FOREGROUND";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The current platform's registration kind, or null where start at login is not offered (WSL, other OSes).
        /// </summary>
        /// <returns>Platform name or null.</returns>
        public static string? CurrentPlatform()
        {
            if (OperatingSystem.IsWindows()) return Windows;
            if (OperatingSystem.IsMacOS()) return MacOS;
            if (OperatingSystem.IsLinux())
            {
                // WSL has no login session that reads XDG autostart entries.
                if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("WSL_DISTRO_NAME"))) return null;
                return Linux;
            }

            return null;
        }

        /// <summary>
        /// The file to start at login: the AppImage when running from one, otherwise the running executable.
        /// </summary>
        /// <param name="processPath">Running executable path.</param>
        /// <param name="appImagePath">Value of the APPIMAGE environment variable, if any.</param>
        /// <returns>Launch target, or null if unknown.</returns>
        public static string? ResolveLaunchTarget(string? processPath, string? appImagePath)
        {
            if (!String.IsNullOrWhiteSpace(appImagePath)) return appImagePath;
            if (String.IsNullOrWhiteSpace(processPath)) return null;

            // Under "dotnet run" or "dotnet Termrig.dll" the process is the shared host, which can't start Termrig alone.
            string fileName = processPath.Substring(processPath.LastIndexOfAny(new[] { '/', '\\' }) + 1);
            bool isHost = String.Equals(fileName, "dotnet", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase);
            return isHost ? null : processPath;
        }

        /// <summary>
        /// The registration file for a file-based platform.
        /// </summary>
        /// <param name="platform"><see cref="MacOS"/> or <see cref="Linux"/>.</param>
        /// <param name="home">User home directory.</param>
        /// <returns>Absolute path.</returns>
        public static string RegistrationPath(string platform, string home)
        {
            return platform switch
            {
                MacOS => Path.Combine(home, "Library", "LaunchAgents", LaunchAgentLabel + ".plist"),
                Linux => Path.Combine(home, ".config", "autostart", "termrig.desktop"),
                _ => throw new ArgumentException("Start at login is file-based only on macOS and Linux.", nameof(platform))
            };
        }

        /// <summary>
        /// The registration contents for a platform.
        /// </summary>
        /// <param name="platform">Platform name.</param>
        /// <param name="executable">Launch target from <see cref="ResolveLaunchTarget"/>.</param>
        /// <returns>File contents (macOS, Linux) or the Run value command line (Windows).</returns>
        public static string BuildContent(string platform, string executable)
        {
            if (String.IsNullOrWhiteSpace(executable)) throw new ArgumentNullException(nameof(executable));

            switch (platform)
            {
                case Windows:
                    if (executable.Contains('"')) throw new ArgumentException("The executable path contains a quote.", nameof(executable));
                    return "\"" + executable + "\" " + TrayArgument;

                case MacOS:
                    string? bundle = FindAppBundle(executable);
                    StringBuilder plist = new StringBuilder();
                    plist.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
                    plist.Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n");
                    plist.Append("<plist version=\"1.0\">\n<dict>\n");
                    plist.Append("  <key>Label</key>\n  <string>" + LaunchAgentLabel + "</string>\n");
                    plist.Append("  <key>ProgramArguments</key>\n  <array>\n");
                    if (bundle != null)
                    {
                        // Launch through LaunchServices so the bundle's own environment and Dock identity apply.
                        foreach (string argument in new[] { "/usr/bin/open", "-a", bundle, "--args", TrayArgument })
                            plist.Append("    <string>" + SecurityElement.Escape(argument) + "</string>\n");
                    }
                    else
                    {
                        plist.Append("    <string>" + SecurityElement.Escape(executable) + "</string>\n");
                        plist.Append("    <string>" + TrayArgument + "</string>\n");
                    }

                    plist.Append("  </array>\n");
                    if (bundle == null)
                    {
                        plist.Append("  <key>EnvironmentVariables</key>\n  <dict>\n");
                        plist.Append("    <key>" + ForegroundVariable + "</key>\n    <string>1</string>\n  </dict>\n");
                    }

                    plist.Append("  <key>RunAtLoad</key>\n  <true/>\n");
                    plist.Append("</dict>\n</plist>\n");
                    return plist.ToString();

                case Linux:
                    return "[Desktop Entry]\n" +
                        "Type=Application\n" +
                        "Name=Termrig\n" +
                        "Comment=Open groups of terminal tabs as one workspace\n" +
                        "Exec=env " + ForegroundVariable + "=1 " + DesktopQuote(executable) + " " + TrayArgument + "\n" +
                        "Terminal=false\n" +
                        "X-GNOME-Autostart-enabled=true\n";

                default:
                    throw new ArgumentException("Unsupported startup platform: " + platform, nameof(platform));
            }
        }

        /// <summary>
        /// Whether Termrig is registered to start at login.
        /// </summary>
        /// <param name="platform">Platform name.</param>
        /// <param name="home">User home directory (ignored on Windows).</param>
        /// <returns>True if registered.</returns>
        public static bool IsInstalled(string platform, string home)
        {
            if (platform == Windows)
            {
                if (!OperatingSystem.IsWindows()) return false;
                return ReadWindowsRunValue() != null;
            }

            return File.Exists(RegistrationPath(platform, home));
        }

        /// <summary>
        /// Register Termrig to start at login, replacing any previous registration.
        /// </summary>
        /// <param name="platform">Platform name.</param>
        /// <param name="executable">Launch target from <see cref="ResolveLaunchTarget"/>.</param>
        /// <param name="home">User home directory (ignored on Windows).</param>
        public static void Install(string platform, string executable, string home)
        {
            string content = BuildContent(platform, executable);
            if (platform == Windows)
            {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                WriteWindowsRunValue(content);
                return;
            }

            string path = RegistrationPath(platform, home);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        /// <summary>
        /// Remove Termrig's start-at-login registration, if present.
        /// </summary>
        /// <param name="platform">Platform name.</param>
        /// <param name="home">User home directory (ignored on Windows).</param>
        public static void Remove(string platform, string home)
        {
            if (platform == Windows)
            {
                if (!OperatingSystem.IsWindows()) return;
                DeleteWindowsRunValue();
                return;
            }

            string path = RegistrationPath(platform, home);
            if (File.Exists(path)) File.Delete(path);
        }

        #endregion

        #region Private-Methods

        private static string? FindAppBundle(string executable)
        {
            const string marker = ".app/Contents/MacOS/";
            int index = executable.IndexOf(marker, StringComparison.Ordinal);
            return index < 0 ? null : executable.Substring(0, index + 4);
        }

        private static string DesktopQuote(string value)
        {
            return "\"" + value
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal)
                .Replace("$", "\\$", StringComparison.Ordinal)
                .Replace("`", "\\`", StringComparison.Ordinal)
                .Replace("%", "%%", StringComparison.Ordinal) + "\"";
        }

        [SupportedOSPlatform("windows")]
        private static string? ReadWindowsRunValue()
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(WindowsRunKey, false);
            return key?.GetValue(WindowsRunValueName) as string;
        }

        [SupportedOSPlatform("windows")]
        private static void WriteWindowsRunValue(string commandLine)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(WindowsRunKey, true);
            key.SetValue(WindowsRunValueName, commandLine, RegistryValueKind.String);
        }

        [SupportedOSPlatform("windows")]
        private static void DeleteWindowsRunValue()
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(WindowsRunKey, true);
            key?.DeleteValue(WindowsRunValueName, false);
        }

        #endregion
    }
}
