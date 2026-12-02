# Nemo Linux

Nemo for Linux desktops, starting with Omarchy (Arch Linux, Hyprland and Wayland).

This repository starts the Linux port as a separate desktop application. The Windows application remains at [moideici/nemo-pc](https://github.com/moideici/nemo-pc). The Linux app will reuse platform-neutral Nemo logic where that remains appropriate and will implement Linux desktop integration explicitly.

## Status

**Linux application port in progress.** The Avalonia desktop shell now reuses the platform-neutral Nemo PC core. It can connect to the Nemo service, display the weekly schedule and today's review count, start a review or a specific due list, show in-app and best-effort desktop notices for upcoming slots, manually start a current planned slot within its remaining time, request a 25-minute study session in the system browser, resume the latest session after restart, disconnect and remove its keyring token, and optionally add a user-level XDG autostart entry. This is not a complete port of Nemo PC.

The Windows app's study, AI assistant, focus controls, screen lock, updater and privileged host-file integrations are not all available in this repository yet. The Linux app does not claim to make a desktop-wide lock or prevent bypassing the app.

## Run from source

- .NET 10 SDK
- A Linux graphical session (X11 or Wayland)
- `libsecret`'s `secret-tool` and an unlocked Secret Service keyring (for example GNOME Keyring)
- `notify-send` for desktop reminders (optional; the in-app reminder still works without it)

From the repository root, run `dotnet run --project src/NemoLinux`. On first launch, enter the HTTPS Nemo server URL and your Nemo access token. The token is stored in the Linux Secret Service keyring; the settings file contains only the server URL and a keyring entry id. If no keyring is available, Nemo reports the error and does not save the token. Use **Déconnecter et supprimer le jeton** to clear the saved account. Session recovery links are held with user-only permissions for at most two hours.

Run the portable upstream core tests with `dotnet test tests/NemoPc.Tests -c Release --settings tests/linux.runsettings`. Run Linux settings tests with `dotnet test tests/NemoLinux.Tests -c Release`. The Windows-only source and packaging checks are excluded because this repository does not include the Windows UI/helper. Windows-path, Windows-updater and Windows-helper policy tests are excluded from the Linux run; Linux-specific replacements belong with the Linux integrations that implement those features.

Upstream source and licensing details for the reused core and tests are recorded in [the porting plan](docs/PORTING_PLAN.md).

## Direction

- Keep business rules and network contracts in shared, platform-neutral .NET code where practical.
- Build a Linux-capable UI; evaluate Avalonia before committing to the UI framework.
- Use Linux user-session conventions for configuration, secrets, autostart, notifications, logs and packaging.
- Treat focus enforcement and website blocking as separate, optional integrations.
- Validate on Omarchy and document any assumptions about Wayland, XWayland and Hyprland.

See [the porting plan](docs/PORTING_PLAN.md) for the initial architecture and milestones.
See [the porting status and final acceptance gate](docs/PORTING_STATUS.md) for implemented behavior and remaining work.
