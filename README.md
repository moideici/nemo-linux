# Nemo Linux

Nemo for Linux desktops, starting with Omarchy (Arch Linux, Hyprland and Wayland).

This repository starts the Linux port as a separate desktop application. The Windows application remains at [moideici/nemo-pc](https://github.com/moideici/nemo-pc). The Linux app will reuse platform-neutral Nemo logic where that remains appropriate and will implement Linux desktop integration explicitly.

## Status

**Planning and porting foundation.** No Linux application build is published yet.

The first functional milestone is a user-level study session: launch Nemo, connect to the Nemo service, show the schedule, and start a review session. The initial milestone does not promise to lock the entire desktop or prevent a user from bypassing the application.

A first spike is in [essai-avalonia](essai-avalonia/README.md) (in French): an exercise page in a
locked full screen on X11. The current target is Linux Mint 27 Xfce, ahead of Omarchy. Session
generation through the Claude or ChatGPT websites will not be ported: a Claude routine does it.

## Direction

- Keep business rules and network contracts in shared, platform-neutral .NET code where practical.
- Build a Linux-capable UI; evaluate Avalonia before committing to the UI framework.
- Use Linux user-session conventions for configuration, secrets, autostart, notifications, logs and packaging.
- Treat focus enforcement and website blocking as separate, optional integrations.
- Validate on Omarchy and document any assumptions about Wayland, XWayland and Hyprland.

See [the porting plan](docs/PORTING_PLAN.md) for the initial architecture and milestones.
