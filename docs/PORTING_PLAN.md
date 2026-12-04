# Initial porting plan

## Source assessment

The current Nemo PC application is .NET 9 and consists of:

- NemoPc.Core, a net9.0 library with API, scheduling, session, storage and other domain code. It is the strongest candidate for reuse.
- NemoPc, a net9.0-windows WPF/WinForms application that uses Windows UI APIs and WebView2.
- NemoPc.HostsHelper, a Windows-only privileged helper that edits the Windows hosts file and browser policies.

A Linux port needs a new application shell and Linux-specific services. It is not a Linux build of the existing WPF executable.

## Current implementation

The first implementation branch copies `NemoPc.Core` and its test suite from `moideici/nemo-pc` commit `b00b8f45e68ae491b1a1bcfa812325d6733f1e23` into this repository and retargets the portable core to .NET 10. The Linux app is a new Avalonia desktop shell. Its first user flow connects with an existing Nemo access token, reads the 7-day schedule and review count, starts the day's review or a 25-minute study session, and opens the returned HTTPS exercise URL with `xdg-open`.

Linux settings are stored under `$XDG_CONFIG_HOME/nemo-linux` (or `~/.config/nemo-linux`). The access token itself is stored in Secret Service through `secret-tool`; the JSON settings file stores only a keyring entry id. The app requires an unlocked keyring to persist the token. This makes an explicit Linux security boundary instead of reusing Windows DPAPI.

The app also reuses `SessionScheduler` with automatic desktop locking disabled to show upcoming and active slots in the UI. For a reliable active slot, the user can explicitly start a study session, or opt in to starting planned slots automatically. A user-level `systemd --user` timer checks once per minute while Nemo is closed; the app-open path refreshes the install path and graphical/keyring environment. Session duration is bounded by the planned duration and whole minutes left in the slot, and a private cross-process lease prevents duplicate starts. Handled and attempted slot ids are persisted locally. Warned and handled session ids are persisted in a private file under `$XDG_STATE_HOME/nemo-linux` (or `~/.local/state/nemo-linux`). An upcoming slot also produces a best-effort `notify-send` desktop notification; the in-app notice remains available if Linux notifications are unavailable. An optional XDG autostart desktop entry is written under the user's config directory. The latest started review or study exercise can be explicitly reopened for two hours after an app restart; the app clears this recovery record only when Nemo confirms completion. There is no desktop-wide lock.

ÉcoleDirecte is now wired through the shared `EdService` and `EdReader`: the student connects on this PC, answers any security question themselves, and Nemo reads at its paced six-hour interval. Credentials are encrypted with AES-GCM using a random master key stored in Linux Secret Service; they are not sent to the Nemo server. Only the timetable, homework, and grade snapshot is pushed to the configured Nemo server. If that upload fails, the service retries the pending snapshot without repeating the ÉcoleDirecte read. Forgetting the account removes local credentials and asks the Nemo server to delete this PC's pushed data. The Linux app still needs live-account verification of this flow.

Phiby has a chat panel using the shared `PhibyChat` agent and Gemini/Claude API-key clients or the shared OpenAI ChatGPT subscription device-code client. API keys stay in Secret Service; OpenAI tokens are stored encrypted in a config vault whose key is kept in Secret Service. Conversation history is in memory, and the student can explicitly select a document or course folder and separately enable its read-only tools. Screen capture, Hyprland active-window title, clipboard, Nemo course tools and Internet are opt-in per session; Nemo MCP only exposes read-only calls and is gated by the current permission. Its embedded web viewer uses Avalonia `NativeWebView` with WPE WebKit or WebKitGTK and the shared URL and element policies. Arch users need GTK 3, WebKitGTK 4.1 and libsoup 3, or WPE WebKit; see the [official Linux prerequisites](https://docs.avaloniaui.net/docs/app-development/embedding-web-content#linux). The browser and its DOM interactions have not yet been accepted on Omarchy. Missing desktop tools yield no data. File editing and PC control are unavailable in Linux Phiby. Jacob has an Avalonia panel wired to the shared `JacobEngine`: it reads Nemo homework via read-only MCP, stores task progress locally under the private Nemo data directory, and offers plan/chat using the selected provider. Its chat can separately use opt-in screen, clipboard and one explicitly selected course folder. Text-file edits are optional, require the course-folder and edit permissions, display a preview for a fresh per-change approval, and keep private backups; PC control remains unavailable. For review, the student explicitly chooses a supported file or opts into screen access; a chosen file is exposed only for the explicit review operation. Jacob shows sources, remarks and fix tracking; the explicit “blocked” action adds a review notion to Nemo, and review notifications can focus the associated homework when the notification daemon supports actions. Live account verification and fuller interaction parity remain outstanding.

The app currently selects Avalonia's default Linux X11 backend, which runs through XWayland on Wayland sessions. Native Wayland support remains a separate validation item for Omarchy/Hyprland.

The Linux app now implements the daily study flow, Phiby and Jacob panels, ÉcoleDirecte sync, user-level planned-session startup, a gentle Hyprland focus reminder, and a tray with Home/Phiby/Jacob navigation. Phiby's `/teste-moi` generates a control with QCM, numeric (value and unit) or free answers, hints, a timer and a private local history; free answers are graded by the active professor. The Phiby calculator (button, `Ctrl+K`/`Alt+K`, memory, history, degrees/radians) and the Jacob “Relectures à voir” action are ported as well. The `packaging` folder provides a `nemo-linux-git` PKGBUILD for Omarchy/Arch, and Settings show the installed version, embedded release notes and the `yay`/`paru` update hint. A single-instance Unix socket lets `nemo-linux --phiby` or `--jacob` open the requested section in the running app, and Settings display the matching Hyprland `bind` lines in place of the Windows global hotkey. Script installs update themselves from Settings: the app verifies the published package (size and SHA-256), `scripts/update-linux.sh` swaps the installation, starts the new version with `--self-check`, rolls back if it does not start and relaunches it; package installs stay with `yay`/`paru`. The Windows desktop lock is intentionally replaced by user-controlled reminders and explicit recovery. Website enforcement, complete parity, a native helper, signed releases and remaining desktop details still need implementation; the tray and the update flow still need acceptance testing on Omarchy.

Running the copied suite on Linux also exposed Windows assumptions in tests for path containment, helper installation paths, updater command construction and recent-document discovery. Those tests are separated from the portable Linux test run. Each feature needs an explicit Linux implementation and Linux-specific tests before it is considered ported; simply passing the Windows policy tests on Linux would be misleading.

## Proposed architecture

1. **Domain and API:** reuse or extract portable logic from NemoPc.Core; keep desktop APIs out of this layer.
2. **Linux app:** create a Linux-capable desktop application. Avalonia is the first candidate because it supports Linux and preserves C#/.NET, but WPF controls and window-specific code still need replacement.
3. **Platform services:** define small interfaces for autostart, notifications, credential storage, links, web content and logging. Implement the Linux side using user-level desktop conventions.
4. **Focus behavior:** start with a reversible in-app focus session. Design website blocking as an optional component, and do not claim an unbypassable desktop lock under Wayland.
5. **Omarchy packaging:** provide reproducible Arch packaging and user-session integration after the first functional flow exists.

## Milestones

### M0 — Foundation
- Document the boundary between portable Nemo logic and Windows integrations.
- Identify which NemoPc.Core files can be referenced or extracted without bringing in Windows-only behavior.
- Select the UI and webview approach with a small technical spike.
- **In progress:** Avalonia 12 desktop shell, portable core reuse, Linux Secret Service settings, and upstream core tests.

### M1 — First usable flow
- Start the app and persist Linux user settings.
- Connect to the Nemo service.
- Show the user's schedule and start a review session.
- Handle network errors, expiry and restart without losing session state.

### M2 — Daily desktop use
- Add notifications, user-session autostart, credential storage and logs.
- Package for Omarchy/Arch and provide an uninstall path.
- Verify keyboard navigation, scaling and Wayland/XWayland behavior.

### M3 — Optional focus integrations
- Evaluate browser-level blocking and any privileged service separately.
- Require explicit setup for privileged components, minimize permissions, and make recovery/uninstall clear.
- Keep the base study session functional without system-wide blocking.

## py2x relationship

[py2x](https://github.com/moideici/py2x) translates a typed subset of Python to C++20 and Kotlin. It is not the translator for the existing C# WPF Nemo application. A Linux CI job for py2x would be useful to verify its generated C++/Kotlin on Linux; the Nemo port should remain a separate .NET project.

## Upstream and maintenance

- Windows source: [moideici/nemo-pc](https://github.com/moideici/nemo-pc)
- Python transpiler: [moideici/py2x](https://github.com/moideici/py2x)
- Omarchy manual: [omarchy.org/manual](https://omarchy.org/manual/)
- Avalonia supported platforms: [documentation](https://v11.docs.avaloniaui.net/docs/overview/supported-platforms/)

Changes copied from Windows should identify the upstream revision. Preserve licensing and tests when source files are reused.

The current copied snapshot is `b00b8f45e68ae491b1a1bcfa812325d6733f1e23`; update this pin whenever the core or tests are refreshed. The upstream project has no standalone license file in this snapshot; before redistributing copied source, resolve the repository's license with its owner and add the required attribution/license text here.
