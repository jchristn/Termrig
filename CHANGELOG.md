# Changelog

## [Unreleased]

## [0.1.2] - 2026-12-04

- The tray (menu bar) icon now appears on Windows and Linux as well as macOS, and its menu goes beyond Show and Quit. It shows the version and the number of open workspaces, and offers About, Show Profiles, **Open Profile** (folders as submenus; a check mark means open, and choosing an open profile brings its workspace forward), **Recent** (the last five profiles opened), **Open Workspaces** (jump to one, Bring All to Front, or Close All Workspaces with a single confirmation), New Profile, **Color Schemes** (edit or create), Settings, **Start at Login**, Help links (GitHub, changelog, issues, Discord, data folder, crash logs), and Quit. On Windows and Linux a left click shows the Profiles window. See "Tray Menu" in the README.
- Added **Start at Login**: Termrig starts in the tray without opening the Profiles window (`Termrig --tray`) and stays running there until you quit it. It registers through an HKCU `Run` value on Windows, a LaunchAgent on macOS, and an XDG autostart entry on Linux; it is not offered on WSL or under `dotnet run`.
- Redesigned the About window: logo, name, tagline, version with OS and architecture, author, clickable links to the GitHub repository, Discord, the MIT license, and third-party notices, the copyright line, and a **Copy Version Info** button for bug reports. It opens from the tray, the macOS application menu, and a new About button in the Profiles window header.
- Closing the Profiles window now hides it instead of destroying it, so the tray and the macOS Dock icon can bring it back. Termrig still quits when no Profiles or workspace window is left, unless it was started in the tray.
- Added **Changelog** to the macOS Help menu.
- Fixed underscores disappearing from profile, folder, and workspace names in native menus (`api_dev` showed as `apidev`).

## [0.1.1] - 2026-11-20

- Added native installers on GitHub Releases for Windows, macOS, and Linux on x64 and arm64: Inno Setup `.exe` and a portable `.zip` for Windows, `.pkg`, `.dmg`, and `.tar.gz` for macOS, and `.deb`, `.rpm`, AppImage, and `.tar.gz` for Linux, with one `SHA256SUMS`. The installers add Termrig to the Start menu, Applications, or application menu and put the `trig` command on `PATH`. They are built by `src/Termrig.Publisher` from `publisher.json`, locally with `build-installers.sh` or `build-installers.bat` and in CI by `.github/workflows/release.yml` on a `v<version>` tag. See `INSTALL.md`.
- The installers identify Termrig as `ai.latticetech.termrig` (macOS bundle and package, Linux menu entry and icons) and name Lattice AI, LLC as the publisher. The build-from-source scripts keep `com.jchristn.Termrig`, so remove a source install with `remove-tool` before installing a package.

- Linux and WSL: the install, reinstall and run scripts (repository root, `scripts/linux/`, `scripts/wsl/`, `scripts/wsl2/`) now check for the X11 and fontconfig libraries Termrig's window loads (`libICE.so.6`, `libSM.so.6`, `libX11.so.6`, `libfontconfig.so.1` and others) before building, and install any that are missing with `sudo apt-get` or `sudo dnf` (`TERMRIG_NO_DEPS=1` only reports them). If they can't be installed, install and reinstall still finish and print the command to run, and `run` stops. When one is missing at startup, Termrig prints the same command and exits instead of crashing with `DllNotFoundException`. Documented in "Desktop libraries" in `INSTALLING_ON_LINUX.md`.

- Added live profile-name filtering, including matches in collapsed folders, with Escape and a clear button to reset the filter.

- Fixed copying wrapped terminal output inserting newlines inside long values and joining separate lines.
- Fixed shell prompts overwriting output without a trailing newline by preserving spaces that wrap past the terminal margin.

- macOS source runs now refresh and launch `/Applications/Termrig.app` (falling back to `~/Applications`), removing stale copies so Spotlight opens the current build.
- Added macOS install, reinstall, and run entry points under `scripts/macos/`.
- Added install, reinstall, remove, and run entry points under `scripts/linux/`, `scripts/windows/`, `scripts/wsl/` and `scripts/wsl2/`, plus `scripts/macos/remove-tool.sh`. The WSL scripts drop Windows PATH entries, check for CRLF checkouts, need WSLg on WSL 2 and stop with a clear message on WSL 1.
- Rewrote every `scripts/<os>/` script (macOS, Linux, Windows, WSL, WSL 2) as a self-contained implementation with the same steps everywhere: `install-tool` fails if Termrig is already installed, `reinstall-tool` and `remove-tool` tolerate a missing install, all refuse while Termrig is running, and `-h`/`--help` and unexpected arguments are handled. Added `kill-termrig` on every platform. WSL 1 installs now work and `run` needs an X server with `DISPLAY` set.
- Fixed `remove-tool.sh` and `remove-tool.bat` reporting "not installed" and exiting with success when uninstalling the tool failed, and `remove-tool.bat` missing a desktop shortcut in a OneDrive-redirected Desktop folder.
- Fixed `install-tool.bat` exiting with success when uninstalling the old tool failed, and `go.bat` failing when run from outside the repository root.
- Preserve the existing Finder app if ad-hoc signing fails.
- Added the application-wide “Update unfocused windows” preference in the Profiles window, enabled by default. Visible background terminals render at a reduced rate; minimized windows and hidden tabs remain paused.

- Updated NuGet dependencies:
  - Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter, Avalonia.Controls.ColorPicker 12.0.2 -> 12.1.3
  - CommunityToolkit.Mvvm 8.2.1 -> 8.4.2
  - Porta.Pty 1.0.7 -> 2.2.3
  - Wcwidth 3.0.0 -> 4.0.1 (XTerm.NET)
  - Touchstone.Core / Cli / XunitAdapter / NunitAdapter 0.1.12 -> 0.2.0
  - Microsoft.NET.Test.Sdk 17.14.1 -> 18.10.1
  - xunit.runner.visualstudio 3.1.4 -> 4.0.0
  - NUnit 4.3.2 -> 5.0.0, NUnit.Analyzers 4.7.0 -> 4.15.0, NUnit3TestAdapter 5.0.0 -> 6.3.0
  - coverlet.collector 6.0.4 -> 10.1.0
- Added dependency compatibility tests covering Unicode cell-width calculation and PTY process spawning.

## [0.1.0]

- Initial Avalonia MVP.
- Added profile persistence under `~/.termrig`.
- Added shell detection and launch-plan support for `cmd.exe`, PowerShell, and bash.
- Added tabbed PTY terminal workspace and profile save flow.
