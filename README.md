# Nemo Linux

Nemo for Linux desktops, starting with Omarchy (Arch Linux, Hyprland and Wayland).

This repository starts the Linux port as a separate desktop application. The Windows application remains at [moideici/nemo-pc](https://github.com/moideici/nemo-pc). The Linux app will reuse platform-neutral Nemo logic where that remains appropriate and will implement Linux desktop integration explicitly.

## Status

**Linux application port in progress.** The Avalonia desktop shell now reuses the platform-neutral Nemo PC core and groups Home, ÉcoleDirecte, Phiby, Jacob and Settings into separate tabs. Its home dashboard summarizes weekly activity, subject trends, recent results, planned sessions and today's review count. Study sessions can be targeted by topic and optional class notes prepared by Phiby; ordinary Nemo sessions and due-list reviews remain available. ÉcoleDirecte schedule/homework/grade sync, Phiby Gemini/Claude/OpenAI providers and Jacob homework planning/chat/review are also included. Jacob has an optional per-homework focus timer, can use the active Phiby provider or Claude/ChatGPT in a visible WebView, and the latter uses Nemo's outbound, permission-checked PC bridge. Jacob exposes a “Je suis bloqué” action to add a review notion to Nemo, and can optionally review a finished assignment automatically, using only sources the student has already allowed. Jacob also supports opt-in text-file changes in the chosen course folder, with a preview and a separate approval for every change. Phiby exposes `/teste-moi` for a generated control (QCM, numeric or free answers) with hints, a timer and a private local history. ÉcoleDirecte credentials, pending school snapshots, Phiby API keys and OpenAI device-code tokens stay encrypted with a key held in Linux Secret Service. Website login cookies stay in a private local WebView profile and can be removed from Jacob. Assistant access to a chosen file, course folder, screen, clipboard, Nemo courses and homework is optional and session scoped. Live account verification and broader feature parity remain in progress.

The app appearance can follow the system theme or be set to light or dark; the choice is stored in the user's private config directory.

The Linux port now includes the main study, Phiby/Jacob, ÉcoleDirecte, schedule and resume flows. Website enforcement, desktop-wide locking, full feature parity, account validation and Omarchy acceptance remain in progress. Nemo does not claim to make an unbypassable desktop lock.

During a study session, Omarchy/Hyprland users can optionally enable **Blocage léger** and provide their own application/window keywords. Nemo checks the active window locally and sends a gentle reminder no more than once every ten minutes. Closing the notification continues normally; Nemo never closes or moves the other window. This setting is off by default and stores its keyword list in a private local config file.

You can separately opt in to planned-session and daily-review reminders while Nemo is closed. A user-level `systemd --user` timer runs only while the user session is active. Automatic session start has its own opt-in, so reminders do not start a session. The app refreshes the timer's executable and environment when it opens. Nemo never locks the desktop; live systemd and browser-launch behavior still needs Omarchy verification.

Nemo uses a single running instance. A second launch with `--phiby`, `--jacob`, `--ecole` or `--settings` sends the section to the instance already open (through a private Unix socket under `$XDG_RUNTIME_DIR`), then exits. On Omarchy/Hyprland, bind it like the Windows global shortcut:

```conf
bind = SUPER, P, exec, nemo-linux --phiby
bind = SUPER, J, exec, nemo-linux --jacob
```

The Settings tab shows these lines with a copy button. If you installed with the script instead of the package, use `~/.local/opt/nemo-linux/NemoLinux` as the command.

## Updating

A script installation (`~/.local/opt/nemo-linux`) updates itself from the **Settings → Nouveautés et mise à jour** panel, like the Windows app: Nemo reads the release manifest, downloads the package, checks its size and SHA-256, then `scripts/update-linux.sh` swaps the installation, starts the new version with `--self-check` and relaunches it. If the new version does not start, the previous one is put back and the result is announced at the next launch. A package installation (`/opt/nemo-linux`) is updated by the package manager (`yay -Syu nemo-linux-git` or `paru -Syu`), and Nemo says so instead of touching system files.

The manifest is read from `https://github.com/moideici/nemo-linux/releases/latest/download/manifest.json`; set `NEMO_LINUX_UPDATE_MANIFEST` to point at another address (a local server, for example). `scripts/make-release-manifest.sh <zip> <version>` writes a manifest for a published build.

Phiby also has the calculator of the Windows app: the **Calculatrice** button in the Phiby panel, or `Ctrl+K` / `Alt+K`, opens it. It uses the same safe parser as the core (never `eval`), keeps a memory and the four last calculations, and switches between degrees and radians. Jacob counts the reviews that have not been read yet and opens the first one with the **Relectures à voir** button.

## Run from source

- .NET 10 SDK
- A Linux graphical session (X11 or Wayland)
- `libsecret`'s `secret-tool` and an unlocked Secret Service keyring (for example GNOME Keyring)
- `notify-send` for desktop reminders (optional; the in-app reminder still works without it)
- OpenAI subscription sign-in requires device-code authentication to be enabled in ChatGPT security settings; Nemo opens the verification page and renews stored tokens through the keyring-backed encrypted vault
- `grim` for optional Wayland screen capture, `hyprctl` for the active-window title on Hyprland, and `wl-clipboard` (`wl-paste`) or `xclip` for clipboard access; each capability is separately opt-in and unavailable if its command is missing
- `gtk3`, `webkit2gtk-4.1` and `libsoup3` for Phiby's optional web viewer and Jacob's Claude/ChatGPT site mode; Avalonia can use `wpewebkit` when installed instead. Phiby's browser stays disabled until the student enables Internet; Jacob's browser opens only after choosing a site provider. See the [official Linux WebView prerequisites](https://docs.avaloniaui.net/docs/app-development/embedding-web-content#linux).

From the repository root, run `dotnet run --project src/NemoLinux`. On first launch, enter the HTTPS Nemo server URL and your Nemo access token. The token is stored in the Linux Secret Service keyring; the settings file contains only the server URL and a keyring entry id. If no keyring is available, Nemo reports the error and does not save the token. Use **Déconnecter et supprimer le jeton** to clear the saved account. Session recovery links are held with user-only permissions for at most two hours.

To install a self-contained publish for the current user, run `scripts/install-linux.sh <published-folder>` (for example `scripts/install-linux.sh work/publish-linux-x64`). It installs under `~/.local/opt/nemo-linux` and adds an Education menu entry; no root access is used. Uninstall with `scripts/uninstall-linux.sh`. This keeps settings and study state. `scripts/uninstall-linux.sh --purge-data` also removes local config/state files; Secret Service entries remain in the desktop keyring and can be removed from Nemo before uninstalling.

### Omarchy/Arch package

The `packaging` folder contains a `nemo-linux-git` PKGBUILD. On Omarchy or Arch, build and install it with:

```bash
cd packaging
makepkg -si
```

It installs the self-contained app under `/opt/nemo-linux`, adds `/usr/bin/nemo-linux` and the Education menu entry. Update later with `yay -Syu nemo-linux-git` (or `paru -Syu`) once the package is published, or rebuild from the repository with `makepkg -si`. Settings show the installed version, embedded release notes and the update hint. `scripts/check-packaging.sh` validates the packaging files offline and runs in CI; it does not require `makepkg`.

For troubleshooting, expand **Diagnostic Linux**, generate the JSON report and save it from the file picker. It contains app/runtime/session information, checks for optional Linux commands and WebKit, and recent error types from a small private local log. The log omits exception messages and stack traces; the report omits server addresses, identifiers, homework, files, conversations and credential values.

Each successful GitHub Actions run publishes a downloadable `nemo-linux-linux-x64` artifact for 14 days. Download and extract that artifact, then pass its folder to `scripts/install-linux.sh` to install it for your current Linux user.

Run the portable upstream core tests with `dotnet test tests/NemoPc.Tests -c Release --settings tests/linux.runsettings`. Run Linux settings tests with `dotnet test tests/NemoLinux.Tests -c Release`. The Windows-only source and packaging checks are excluded because this repository does not include the Windows UI/helper. Windows-path, Windows-updater and Windows-helper policy tests are excluded from the Linux run; Linux-specific replacements belong with the Linux integrations that implement those features.

Run the complete offline verification with `./scripts/test-linux.py --report nemo-linux-test-report.json`. This executable runs the Release build, both test suites, a self-contained Linux x64 publish, the install/uninstall smoke test and the update/rollback smoke test. It emits the same machine-readable JSON to stdout and the report file, including test counts and failure output. Add `--publish-output ./artifacts/nemo-linux` to keep the Linux app after verification. It needs Python 3.10+ and the .NET 10 SDK, but no Nemo, ÉcoleDirecte or AI-provider account. Set `NEMO_DOTNET` if the `dotnet` executable is outside `PATH`.

Upstream source and licensing details for the reused core and tests are recorded in [the porting plan](docs/PORTING_PLAN.md).

## Direction

- Keep business rules and network contracts in shared, platform-neutral .NET code where practical.
- Build a Linux-capable UI; evaluate Avalonia before committing to the UI framework.
- Use Linux user-session conventions for configuration, secrets, autostart, notifications, logs and packaging.
- Treat focus enforcement and website blocking as separate, optional integrations.
- Validate on Omarchy and document any assumptions about Wayland, XWayland and Hyprland.

See [the porting plan](docs/PORTING_PLAN.md) for the initial architecture and milestones.
See [the porting status and final acceptance gate](docs/PORTING_STATUS.md) for implemented behavior and remaining work.
See [the manual Omarchy validation checklist](docs/OMARCHY_VALIDATION.md) for the checks to run together on a real Omarchy machine.
