namespace Test.Terminal
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Termrig.App.Services;
    using Termrig.Core.Models;
    using Termrig.Core.Services;
    using Xunit;

    public sealed class TrayMenuTests
    {
        private static TrayMenuState SampleState()
        {
            return new TrayMenuState
            {
                VersionLine = "Termrig v9.9.9",
                IsLoaded = true,
                Profiles = new List<TrayProfile>
                {
                    new TrayProfile("p1", "scratch", "", false),
                    new TrayProfile("p2", "api-dev", "f1", true),
                    new TrayProfile("p3", "k8s-prod", "f2", false),
                    new TrayProfile("p4", "orphan", "missing-folder", false)
                },
                Folders = new List<TrayFolder> { new TrayFolder("f1", "Work"), new TrayFolder("f2", "Infra"), new TrayFolder("f3", "Empty") },
                RecentProfileIds = new List<string> { "p3", "deleted", "p2" },
                Workspaces = new List<TrayWorkspace> { new TrayWorkspace("w1", "api-dev"), new TrayWorkspace("w2", "api-dev") },
                ColorSchemes = new List<string> { "Campbell", "Solarized" },
                StartAtLoginSupported = true,
                StartAtLoginEnabled = true
            };
        }

        private static TrayMenuEntry Find(IEnumerable<TrayMenuEntry> entries, string header)
        {
            return entries.Single(entry => entry.Header == header);
        }

        private static List<string> Headers(IEnumerable<TrayMenuEntry> entries)
        {
            return entries.Select(entry => entry.Kind == TrayMenuEntryKind.Separator ? "-" : entry.Header).ToList();
        }

        [Fact]
        public void TopLevelFollowsTheProposedLayout()
        {
            List<TrayMenuEntry> menu = TrayMenuModel.Build(SampleState());
            Assert.Equal(new[]
            {
                "Termrig v9.9.9", "2 workspaces open", "-",
                "About Termrig", "Show Profiles", "-",
                "Open Profile", "Recent", "Open Workspaces", "New Profile…", "-",
                "Color Schemes", "Settings…", "Start at Login", "-",
                "Help", "-",
                "Quit Termrig"
            }, Headers(menu));
            Assert.False(menu[0].IsEnabled);
            Assert.False(menu[1].IsEnabled);
            Assert.True(Find(menu, "Start at Login").IsChecked);
            Assert.Equal(TrayCommand.Quit, Find(menu, "Quit Termrig").Command);
        }

        [Fact]
        public void WorkspaceCountAndStartAtLoginAreHiddenWhenNotApplicable()
        {
            TrayMenuState state = SampleState();
            state.Workspaces.Clear();
            state.StartAtLoginSupported = false;
            List<string> headers = Headers(TrayMenuModel.Build(state));
            Assert.DoesNotContain(headers, header => header.Contains("workspace", StringComparison.Ordinal) && header.EndsWith("open", StringComparison.Ordinal));
            Assert.DoesNotContain("Start at Login", headers);

            state.Workspaces.Add(new TrayWorkspace("w1", "x"));
            Assert.Contains("1 workspace open", Headers(TrayMenuModel.Build(state)));
        }

        [Fact]
        public void OpenProfileListsTopLevelProfilesThenFolders()
        {
            TrayMenuEntry open = Find(TrayMenuModel.Build(SampleState()), "Open Profile");
            Assert.Equal(new[] { "scratch", "orphan", "Work", "Infra", "Empty" }, Headers(open.Children));

            TrayMenuEntry work = Find(open.Children, "Work");
            Assert.Equal(TrayMenuEntryKind.Submenu, work.Kind);
            TrayMenuEntry apiDev = Assert.Single(work.Children);
            Assert.Equal(TrayCommand.OpenProfile, apiDev.Command);
            Assert.Equal("p2", apiDev.Argument);
            Assert.True(apiDev.IsChecked);
            Assert.False(Find(open.Children, "scratch").IsChecked);
            Assert.False(Assert.Single(Find(open.Children, "Empty").Children).IsEnabled);
        }

        [Fact]
        public void OpenProfileShowsLoadingAndEmptyStates()
        {
            TrayMenuState state = new TrayMenuState();
            Assert.Equal("Loading profiles…", Assert.Single(Find(TrayMenuModel.Build(state), "Open Profile").Children).Header);
            state.IsLoaded = true;
            TrayMenuEntry empty = Assert.Single(Find(TrayMenuModel.Build(state), "Open Profile").Children);
            Assert.Equal("No profiles yet", empty.Header);
            Assert.False(empty.IsEnabled);
        }

        [Fact]
        public void RecentSkipsDeletedProfilesAndKeepsOrder()
        {
            TrayMenuEntry recent = Find(TrayMenuModel.Build(SampleState()), "Recent");
            Assert.Equal(new[] { "k8s-prod", "api-dev" }, Headers(recent.Children));

            TrayMenuState state = SampleState();
            state.RecentProfileIds.Clear();
            Assert.Equal("No recent profiles", Assert.Single(Find(TrayMenuModel.Build(state), "Recent").Children).Header);
        }

        [Fact]
        public void OpenWorkspacesNumbersRepeatedProfilesAndOffersBulkActions()
        {
            TrayMenuEntry workspaces = Find(TrayMenuModel.Build(SampleState()), "Open Workspaces");
            Assert.Equal(new[] { "api-dev", "api-dev (2)", "-", "Bring All to Front", "Close All Workspaces…" }, Headers(workspaces.Children));
            Assert.Equal("w2", workspaces.Children[1].Argument);
            Assert.Equal(TrayCommand.FocusWorkspace, workspaces.Children[1].Command);

            TrayMenuState state = SampleState();
            state.Workspaces.Clear();
            Assert.Equal("No workspaces open", Assert.Single(Find(TrayMenuModel.Build(state), "Open Workspaces").Children).Header);
        }

        [Fact]
        public void ColorSchemesEditEachSchemeAndCreateNew()
        {
            TrayMenuEntry schemes = Find(TrayMenuModel.Build(SampleState()), "Color Schemes");
            Assert.Equal(new[] { "Campbell…", "Solarized…", "-", "New Color Scheme…" }, Headers(schemes.Children));
            Assert.Equal("Solarized", schemes.Children[1].Argument);
            Assert.Equal(TrayCommand.EditColorScheme, schemes.Children[1].Command);
        }

        [Fact]
        public void HelpLinksPointAtTheRepository()
        {
            TrayMenuEntry help = Find(TrayMenuModel.Build(SampleState()), "Help");
            Assert.Equal(new[] { "Termrig on GitHub", "Changelog", "Report an Issue", "Join the Discord Server", "-", "Open Data Folder", "Open Crash Logs" }, Headers(help.Children));
            Assert.All(help.Children.Where(entry => entry.Command == TrayCommand.OpenUrl),
                entry => Assert.StartsWith("https://", entry.Argument, StringComparison.Ordinal));
        }

        [Fact]
        public void FingerprintChangesOnlyWhenTheMenuChanges()
        {
            string first = TrayMenuModel.Fingerprint(TrayMenuModel.Build(SampleState()));
            Assert.Equal(first, TrayMenuModel.Fingerprint(TrayMenuModel.Build(SampleState())));

            TrayMenuState opened = SampleState();
            opened.Profiles[0] = opened.Profiles[0] with { IsOpen = true };
            Assert.NotEqual(first, TrayMenuModel.Fingerprint(TrayMenuModel.Build(opened)));

            TrayMenuState toggled = SampleState();
            toggled.StartAtLoginEnabled = false;
            Assert.NotEqual(first, TrayMenuModel.Fingerprint(TrayMenuModel.Build(toggled)));
        }
    }

    public sealed class RecentProfilesTests
    {
        [Fact]
        public void RecordMovesToFrontWithoutDuplicatesAndCaps()
        {
            List<string> recent = RecentProfiles.Record(new[] { "a", "b", "c", "d", "e" }, "c");
            Assert.Equal(new[] { "c", "a", "b", "d", "e" }, recent);

            recent = RecentProfiles.Record(recent, "f");
            Assert.Equal(new[] { "f", "c", "a", "b", "d" }, recent);
            Assert.Equal(new[] { "x" }, RecentProfiles.Record(null, "x"));
            Assert.Throws<ArgumentNullException>(() => RecentProfiles.Record(null, " "));
        }

        [Fact]
        public void PruneDropsMissingProfiles()
        {
            Assert.Equal(new[] { "b", "a" }, RecentProfiles.Prune(new[] { "b", "gone", "a", "b" }, new[] { "a", "b", "c" }));
            Assert.Empty(RecentProfiles.Prune(null, new[] { "a" }));
        }

        [Fact]
        public async Task RecentProfilesSurviveASettingsRoundTrip()
        {
            string directory = Path.Combine(Path.GetTempPath(), "termrig-recent-" + Guid.NewGuid());
            try
            {
                ApplicationSettingsStore store = new ApplicationSettingsStore(directory);
                ApplicationSettings settings = new ApplicationSettings { UpdateUnfocusedWindows = false };
                settings.RecentProfileIds = RecentProfiles.Record(settings.RecentProfileIds, "p1");
                await store.SaveAsync(settings);

                ApplicationSettings loaded = await new ApplicationSettingsStore(directory).LoadAsync();
                Assert.Equal(new[] { "p1" }, loaded.RecentProfileIds);
                Assert.False(loaded.UpdateUnfocusedWindows);

                ApplicationSettings copy = loaded.Clone();
                copy.RecentProfileIds.Add("p2");
                Assert.Single(loaded.RecentProfileIds);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task OlderSettingsFilesLoadWithAnEmptyRecentList()
        {
            string directory = Path.Combine(Path.GetTempPath(), "termrig-recent-" + Guid.NewGuid());
            try
            {
                Directory.CreateDirectory(directory);
                await File.WriteAllTextAsync(Path.Combine(directory, "settings.json"), "{\"UpdateUnfocusedWindows\": true}");
                Assert.Empty((await new ApplicationSettingsStore(directory).LoadAsync()).RecentProfileIds);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }
    }

    public sealed class StartupRegistrationTests : IDisposable
    {
        private readonly string _home = Path.Combine(Path.GetTempPath(), "termrig-startup-" + Guid.NewGuid());

        [Fact]
        public void MacOSBundleLaunchesThroughOpenWithTrayArgument()
        {
            string plist = StartupRegistration.BuildContent(StartupRegistration.MacOS, "/Applications/Termrig.app/Contents/MacOS/Termrig");
            Assert.Contains("<string>/usr/bin/open</string>", plist, StringComparison.Ordinal);
            Assert.Contains("<string>/Applications/Termrig.app</string>", plist, StringComparison.Ordinal);
            Assert.Contains("<string>--args</string>", plist, StringComparison.Ordinal);
            Assert.Contains("<string>--tray</string>", plist, StringComparison.Ordinal);
            Assert.Contains("<key>RunAtLoad</key>", plist, StringComparison.Ordinal);
            Assert.DoesNotContain("TERMRIG_FOREGROUND", plist, StringComparison.Ordinal);
        }

        [Fact]
        public void MacOSLooseExecutableRunsInTheForeground()
        {
            string plist = StartupRegistration.BuildContent(StartupRegistration.MacOS, "/Users/me/tools/Termrig & co/Termrig");
            Assert.Contains("<string>/Users/me/tools/Termrig &amp; co/Termrig</string>", plist, StringComparison.Ordinal);
            Assert.Contains("TERMRIG_FOREGROUND", plist, StringComparison.Ordinal);
            Assert.DoesNotContain("/usr/bin/open", plist, StringComparison.Ordinal);
        }

        [Fact]
        public void LinuxEntryQuotesTheExecutable()
        {
            string entry = StartupRegistration.BuildContent(StartupRegistration.Linux, "/opt/My \"Apps\"/Termrig$1");
            Assert.Contains("Exec=env TERMRIG_FOREGROUND=1 \"/opt/My \\\"Apps\\\"/Termrig\\$1\" --tray", entry, StringComparison.Ordinal);
            Assert.StartsWith("[Desktop Entry]", entry, StringComparison.Ordinal);
        }

        [Fact]
        public void WindowsRunValueQuotesTheExecutable()
        {
            Assert.Equal("\"C:\\Program Files\\Termrig\\Termrig.exe\" --tray",
                StartupRegistration.BuildContent(StartupRegistration.Windows, "C:\\Program Files\\Termrig\\Termrig.exe"));
        }

        [Theory]
        [InlineData("macos")]
        [InlineData("linux")]
        public void InstallAndRemoveRoundTrip(string platform)
        {
            Assert.False(StartupRegistration.IsInstalled(platform, _home));
            StartupRegistration.Install(platform, "/usr/bin/Termrig", _home);
            Assert.True(StartupRegistration.IsInstalled(platform, _home));
            Assert.True(File.Exists(StartupRegistration.RegistrationPath(platform, _home)));
            StartupRegistration.Remove(platform, _home);
            Assert.False(StartupRegistration.IsInstalled(platform, _home));
            StartupRegistration.Remove(platform, _home);
        }

        [Fact]
        public void LaunchTargetPrefersAppImageAndRejectsTheDotnetHost()
        {
            Assert.Equal("/home/me/Termrig.AppImage", StartupRegistration.ResolveLaunchTarget("/tmp/.mount/Termrig", "/home/me/Termrig.AppImage"));
            Assert.Equal("/usr/bin/Termrig", StartupRegistration.ResolveLaunchTarget("/usr/bin/Termrig", null));
            Assert.Null(StartupRegistration.ResolveLaunchTarget("/usr/local/share/dotnet/dotnet", null));
            Assert.Null(StartupRegistration.ResolveLaunchTarget("C:\\Program Files\\dotnet\\dotnet.exe", ""));
            Assert.Null(StartupRegistration.ResolveLaunchTarget(null, null));
        }

        public void Dispose()
        {
            if (Directory.Exists(_home)) Directory.Delete(_home, recursive: true);
        }
    }

    public sealed class ProductInfoTests
    {
        [Fact]
        public void ProductInfoMatchesPublisherManifest()
        {
            string? directory = AppContext.BaseDirectory;
            while (directory != null && !File.Exists(Path.Combine(directory, "publisher.json")))
                directory = Path.GetDirectoryName(directory);
            Assert.NotNull(directory);

            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!, "publisher.json")));
            JsonElement project = manifest.RootElement.GetProperty("project");
            Assert.Equal(ProductInfo.Tagline, project.GetProperty("tagline").GetString());
            Assert.Equal(ProductInfo.Copyright, project.GetProperty("copyright").GetString());
            Assert.Equal(ProductInfo.License, project.GetProperty("license").GetString());
            Assert.Equal(ProductInfo.RepositoryUrl, project.GetProperty("repositoryUrl").GetString());
        }

        [Fact]
        public void VersionHasNoSourceRevisionSuffix()
        {
            Assert.DoesNotContain("+", ProductInfo.Version, StringComparison.Ordinal);
            Assert.Equal("Termrig v" + ProductInfo.Version, ProductInfo.VersionLine);
            Assert.StartsWith("Termrig " + ProductInfo.Version, ProductInfo.VersionReport, StringComparison.Ordinal);
        }
    }
}
