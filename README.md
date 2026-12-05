<p align="center">
  <img src="src/Termrig.App/Assets/termrig-logo.svg" alt="Termrig logo" width="128" height="128" />
</p>

# Termrig

**NOTE: Termrig is in ALPHA v0.1.2 and subject to change.**

Is it pretty?  NO.  Is it flashy?  NO.  Is it a runway model?  NO.

It's none of that.  It's Termrig, a desktop terminal profile manager, allowing you to create profiles with groups of tabs, each with their own configuration and startup scripts.  Termrig is designed to allow you to quickly open a collection of terminal tabs together as a grouped atomic unit to rapidly reproduce workspaces for development and operational workflows.

Why did I build it and what problem am I trying to solve? I wanted a simple way to restart a series of tabs for software development against a given software asset, i.e. open a terminal for the source directory, spawn an agent harness in another, another terminal tab for the logs directory, and yet another for the docker directory.  I set up a profile with a series of tabs defined within, and launch the profile.

## Install

Download the installer for your platform from the
[latest release](https://github.com/jchristn/Termrig/releases/latest):

| Platform | File |
|----------|------|
| Windows | `termrig-<version>-win-x64-setup.exe` (or `-win-arm64-setup.exe`) |
| macOS | `termrig-<version>-osx-arm64.pkg` for Apple Silicon, `-osx-x64.pkg` for Intel (or the `.dmg`) |
| Debian / Ubuntu | `termrig_<version>_amd64.deb` (or `_arm64.deb`) |
| Fedora / RHEL | `termrig-<version>-1.x86_64.rpm` (or `.aarch64.rpm`) |
| Any Linux | `termrig-<version>-x86_64.AppImage` (or `-aarch64.AppImage`) |

The installers are self-contained (no .NET needed), add Termrig to the Start menu, Applications, or application menu
so you can pin it, and put the `trig` command on `PATH`.

> **Termrig is free, open-source software and is not code-signed** (signing certificates are an ongoing cost we
> choose not to pass on). Your operating system may warn that the developer is unidentified. That warning doesn't
> mean the download is damaged; to confirm a file is the one published, check it against `SHA256SUMS`.
>
> - **macOS** shows *"Termrig" Not Opened*: click **Done** (not Move to Trash), open **System Settings > Privacy &
>   Security**, click **Open Anyway** next to *"Termrig" was blocked to protect your Mac*, and confirm with your
>   password. Control-click > Open no longer works on macOS 15 and later.
> - **Windows** shows *Windows protected your PC*: click **More info**, then **Run anyway**.
> - **Linux** shows no prompt: `sudo apt install ./termrig_<version>_amd64.deb` (keep the `./`).

[INSTALL.md](INSTALL.md) has every format, the full steps for each prompt, uninstalling, and checksum verification.

### Install from source

To build and install from source instead, use the script for your platform in the
[`packaging`](packaging/README.md) directory, then pin the installed app to your Dock or taskbar:

| Platform | Install script | Guide |
|----------|----------------|-------|
| macOS | `./packaging/macos/build-app.sh` | [Installing on macOS](INSTALLING_ON_MAC.md) |
| Windows | `powershell -ExecutionPolicy Bypass -File packaging\windows\build-app.ps1` | [Installing on Windows](INSTALLING_ON_WINDOWS.md) |
| Linux | `./packaging/linux/build-app.sh` | [Installing on Linux](INSTALLING_ON_LINUX.md) |

The guides cover prerequisites, where the app is installed, pinning, updating
and uninstalling. Remove a source install with `remove-tool` before switching to a release installer.

Your profiles and settings are stored in `~/.termrig/` (`%USERPROFILE%\.termrig\`
on Windows) and are kept when you uninstall.

## Run from Source (Development)

`go.sh` and `go.bat` build and run Termrig straight from the repository. They
do not install the app, so don't pin the window they open to your Dock or
taskbar; use the [install scripts](#install) for that.

Windows:

```powershell
git clone https://github.com/jchristn/Termrig
cd Termrig
go.bat
```

Mac/Linux:

```sh
git clone https://github.com/jchristn/Termrig
cd Termrig
chmod +x go.sh && ./go.sh
```

## Legacy Developer Command

Termrig can still be installed from the repository as a developer-only .NET
global tool named `trig`.

Install on Windows:

```powershell
git clone https://github.com/jchristn/Termrig
cd Termrig
install-tool.bat
```

Install on Mac/Linux:

```sh
git clone https://github.com/jchristn/Termrig
cd Termrig
chmod +x install-tool.sh && ./install-tool.sh
```

These scripts also build and install the desktop app, as described in the
install guides above.

After installation, run Termrig from any terminal:

```sh
trig
```

The `trig` command starts the Termrig desktop app and relinquishes the terminal so you can keep using that terminal window.

Remove on Windows:

```powershell
remove-tool.bat
```

Remove on Mac/Linux:

```sh
chmod +x remove-tool.sh && ./remove-tool.sh
```

### Per-OS scripts

`scripts/<os>/` holds the same five scripts for `macos`, `linux`, `windows`
(`.bat`), `wsl` (WSL 1) and `wsl2` (WSL 2). Each installs both the `trig`
command and the desktop app for that platform, and refuses to run while
Termrig is running:

| Script | What it does |
| --- | --- |
| `install-tool` | Builds and installs `trig` and the app. Fails if already installed. |
| `reinstall-tool` | Rebuilds and replaces both. Works when nothing is installed. |
| `remove-tool` | Removes everything `install-tool` installed. Succeeds when nothing is installed. |
| `run` | Rebuilds the installed app and opens it. |
| `kill-termrig` | Stops every Termrig and `trig` process you are running. |

Run them from another terminal, not from a Termrig tab: while Termrig is
running they refuse, and `kill-termrig` would close the tab it runs in.

Termrig is a desktop app, so under WSL 2 it needs WSLg for its window, and under
WSL 1 it needs an X server with `DISPLAY` set. On Linux and WSL it also needs the
X11 and fontconfig libraries, which WSL distros and minimal images don't include.
The install and run scripts install them for you with `sudo apt-get` (or
`dnf`), which may ask for your password. Without them `trig` fails with
`Unable to load shared library 'libICE.so.6'`. See
[Installing on Linux](INSTALLING_ON_LINUX.md#desktop-libraries) and
[WSL](INSTALLING_ON_LINUX.md#wsl).

## Features

- Multi-tab terminal profiles for saving and reopening complete workspaces.
- PTY-backed tabbed terminal workspace.
- Cross-platform shell support for PowerShell, `cmd.exe`, and `bash`.
- Per-tab configuration for shell type, name, starting directory, startup script, font, and color scheme.
- Profile management for creating, renaming, deleting, saving, and opening profiles.
- Tab management for adding, editing, closing, renaming, and reordering tabs.
- Profile-wide and tab-level font settings.
- Global color scheme management with custom schemes and built-in defaults.
- Workspace-level profile saving.
- Local JSON-backed configuration under `~/.termrig/`.
- A tray (menu bar) menu on Windows, macOS, and Linux: open any profile, reopen recent ones, jump between or close open workspaces, edit color schemes, turn on start at login, and reach the About window and help links.

## Tray Menu

The Termrig icon in the system tray (the menu bar on macOS) lists:

- The running version, and how many workspaces are open.
- **About Termrig** and **Show Profiles**. On Windows and Linux, a left click on the icon also shows the Profiles window.
- **Open Profile**: every profile, with folders as submenus. A check mark means the profile is open; choosing it brings that workspace to the front instead of opening a second copy.
- **Recent**: the last five profiles opened.
- **Open Workspaces**: each open workspace window, **Bring All to Front**, and **Close All Workspaces…** (one confirmation for all of them).
- **New Profile…**, **Color Schemes** (edit a scheme or create one), and **Settings…**.
- **Start at Login** (Windows, macOS, and Linux desktops; not WSL): starts Termrig in the tray without opening the Profiles window, through an HKCU `Run` value on Windows, `~/Library/LaunchAgents/ai.latticetech.termrig.login.plist` on macOS, or `~/.config/autostart/termrig.desktop` on Linux. Started this way, Termrig keeps running in the tray when its windows are closed; quit it from the tray. Run `Termrig --tray` to start the same way by hand.
- **Help**: GitHub, the changelog, issue reporting, Discord, and the data and crash log folders.
- **Quit Termrig**.

Closing the Profiles window hides it, so the tray can show it again. When no Profiles or workspace window is left, Termrig quits as before, unless it was started in the tray.

## Benefits

- Recreate complex terminal workspaces in one action.
- Keep project-specific directories, shells, startup scripts, fonts, and colors attached to the profile that needs them.
- Separate saved profile configuration from live workspace activity, so closing a terminal tab does not destroy the saved profile.
- Use the same workflow across Windows, macOS, and Linux with host-appropriate shell support.
- Keep configuration portable and inspectable through JSON files under `~/.termrig/`.

## Use Cases

- Open a full development environment with one tab per service, repository, or tool.
- Keep operational runbooks as repeatable terminal profiles.
- Switch between client, project, or incident workspaces without manually recreating directories and shells.
- Start shells with profile-specific setup commands or scripts.
- Maintain different font and color settings for focused workflows, accessibility needs, or demos.

## Configuration

Termrig stores user data under `~/.termrig/`.

- `profiles.json` stores saved terminal profiles and their tabs.
- `color-schemes.json` stores editable global color schemes.
- `settings.json` stores application-wide preferences and the tray's recent profiles (`RecentProfileIds`).

In **Profile Settings → Tab layout**, choose **Scroll** (the default) or **Multiple rows**. Multiple rows wrap tabs to the workspace width without a horizontal scrollbar. The profile JSON property is `WrapTabs` (default `false`). Changes apply to open workspaces.

In the Profiles window, **Application settings → Update unfocused windows** controls whether visible background windows keep updating at a reduced frame rate. It is enabled by default and applies immediately to open workspaces. Turn it off to pause updates until a window is focused. Minimized windows and hidden tabs remain paused either way. The JSON property is `UpdateUnfocusedWindows`.

You can manually edit these JSON files while Termrig is closed. If Termrig is open, save operations from the app may overwrite manual edits.

## Crash Logs

Termrig writes application and terminal tab crash logs under `~/.termrig/crashes/`.

Crash log filenames use this format:

```text
yyyyMMdd-HHmmss-{profilename}-{tabname}.log
```

To retrieve crash logs:

Windows PowerShell:

```powershell
Get-ChildItem "$env:USERPROFILE\.termrig\crashes"
```

Mac/Linux:

```sh
ls -la ~/.termrig/crashes/
```

Include the relevant `.log` file when filing a bug report.

## Build and Test

```powershell
dotnet restore src/Termrig.slnx
dotnet build src/Termrig.slnx
dotnet run --project src/Test.Automated/Test.Automated.csproj --framework net10.0
dotnet test src/Test.Xunit/Test.Xunit.csproj
dotnet test src/Test.Nunit/Test.Nunit.csproj
dotnet test src/Test.Terminal/Test.Terminal.csproj
dotnet test src/Test.Publisher/Test.Publisher.csproj
```

Release installers are built by `src/Termrig.Publisher` from `publisher.json`; see [RELEASING.md](RELEASING.md).

Termrig targets .NET 10 and uses Avalonia 12.1 for the desktop UI, Porta.Pty 2.x for
pseudo-terminal process hosting, and Wcwidth 4.x for Unicode cell-width calculation.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

Termrig is licensed under the MIT license. See [LICENSE.md](LICENSE.md).

## Issues and Discussions

Use the GitHub repository to report problems or suggest improvements:

- File bugs and enhancement requests in [GitHub Issues](https://github.com/jchristn/Termrig/issues).
- Use [GitHub Discussions](https://github.com/jchristn/Termrig/discussions) for questions, ideas, and design discussion.
