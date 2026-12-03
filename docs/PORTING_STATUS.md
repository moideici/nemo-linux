# Nemo Linux porting status

This status records what has actually been implemented in the Linux repository. A successful build or copied Core test does not mean that the whole Windows application has been ported.

## Available now

| Area | Linux status | Evidence |
| --- | --- | --- |
| Shared domain/API | NemoPc.Core copied from upstream `b00b8f45e68ae491b1a1bcfa812325d6733f1e23`, retargeted to .NET 10 | Linux build and 1,552 portable upstream tests pass |
| Desktop shell | New Avalonia window; default Linux X11 backend (XWayland on Wayland sessions) | Linux Release build passes; process starts in Kali WSLg |
| Server connection | Link a PC with a one-time code from Nemo settings, or enter an HTTPS server URL and access token manually | Reuses the shared `LinkCode` redemption and API client; tokens stay in the Linux keyring. No live account credentials were used for this validation |
| Credential storage | Token stored through `secret-tool` / Secret Service; settings JSON stores only the keyring item id; config file permissions are restricted | Linux settings tests pass on Windows and Kali Linux |
| Account logout | Explicit disconnect removes the saved settings and token from Secret Service and clears the local resume record | Linux settings tests verify config and keyring removal |
| ÉcoleDirecte | Connects directly from the user's PC, handles the one-choice security question flow, reads timetable/homework/grades through the shared six-hour paced reader, sends snapshots to the configured Nemo server, retries the upload without rereading, and supports forgetting local/server data | The UI explains the administrator account requirement, single security-question attempt, safe cadence and refusal/lock handling. Credentials are encrypted with an AES-GCM key held in Secret Service; Linux tests verify encryption/keyring behavior. Live ÉcoleDirecte and Nemo account verification remains outstanding |
| Phiby | Gemini/Claude API keys and OpenAI ChatGPT subscription device-code login; tests saved provider connections; document, course folder, screen, clipboard, read-only Nemo course tools and Internet are separately opt-in for each session. Its embedded web viewer can search, read pages, and optionally click/type/scroll with per-call policy checks | API keys and refreshed OpenAI tokens stay in Secret Service; OpenAI token data is encrypted in the user config vault using a key held in Secret Service. Jacob uses the selected Phiby provider. Linux tests verify secret handling, default-deny behavior, notification argument construction and the local tool allowlist. Nemo MCP exposes only read-only tools when connected. The WebView uses native Linux WPE WebKit or WebKitGTK; install the documented native libraries to use it. Redirects and top-level navigations are checked by `WebUrlPolicy`; new sites after reading local context ask for confirmation. OpenAI account flow and WebView DOM behavior have not yet been validated on Omarchy |
| Jacob | Homework panel wired to the shared engine: read-only Nemo homework, local task status and steps, plan/chat using the configured Phiby provider, review of an explicitly chosen file or opt-in screenshot with in-app remarks and resolution tracking, and the explicit “blocked” action that adds a review notion to Nemo. Chat can separately receive opt-in screen, clipboard and one explicitly chosen course folder. Review results send a desktop notification when `notify-send` is available; its “Ouvrir” action focuses the reviewed homework when supported by the notification daemon. The model's MCP tools remain read-only | Linux build and the 45 dedicated NemoLinux tests pass; live ÉcoleDirecte/Nemo and provider-account checks remain outstanding. Notifications are best effort. Richer interactions and full parity are still pending |
| Home dashboard and review summary | Displays weekly sessions/answers/accuracy/grade, strengths to keep and topics to reinforce, daily activity, subject trends, recent results, upcoming session/exam and today's due count | Reuses the shared tolerant `/api/me/overview` parser; an older server without the route still shows schedule and review actions. Live account verification remains outstanding |
| Schedule and planned sessions | Reuses `SessionScheduler` reliability/age/pre-warning rules and offers manual start; separate opt-ins control daily-review/slot reminders and automatic start. A user-level `systemd --user` timer runs once per minute only in the logged-in user session; errors notify at most every 15 minutes. Nemo never locks Linux. A private cross-process lease prevents duplicate starts. The app-open path refreshes the timer's executable and graphical/keyring environment | Linux tests cover opt-in and daily-notice persistence, error-notification cooldown, systemd unit syntax, generated unit files and permissions, background warning policy, single-start lease, one-shot attempts and remaining-time limits; live server and Omarchy systemd behavior still need account verification |
| Gentle focus blocking | Optional Omarchy/Hyprland reminder during an active Nemo session for user-entered application or window keywords | Off by default; title/class is compared locally, never logged or sent; at most one generic reminder per ten minutes; user dismisses it to continue, and no other window is closed or moved |
| Desktop notifications | Sends an optional `notify-send` reminder for an upcoming slot; the in-app reminder remains available when desktop notifications are unavailable | Argument construction is tested; delivery depends on the user's notification daemon and `notify-send` |
| Study flow | Starts today's review or an individual due list, offers 15, 25, 40, 60 or 90-minute free sessions, then opens the returned HTTPS URL in the default browser | API client and session URL validation are reused; no live session was started during development |
| Session recovery | Keeps the last started exercise URL privately for up to two hours, offers an explicit resume action after restart, and clears it only when the server confirms completion | Linux store tests cover persistence, expiry, HTTPS validation and file permissions; live account verification remains outstanding |
| User autostart | Optional `~/.config/autostart/nemo-linux.desktop` entry, no system service or elevated permissions | Creation/removal and desktop command escaping are covered by the Linux app tests |
| User install/uninstall | Scripts install a self-contained publish under `~/.local/opt/nemo-linux`, add a desktop menu entry, and uninstall while keeping settings by default | CI smoke tests install, preserve data on normal uninstall, then verify explicit local-data purge; keyring items remain and should be removed from Nemo/keyring |
| Linux diagnostics | In-app searchable recent-error viewer plus JSON report for app/runtime/session, optional command/WebKit availability and error metadata; bounded private local log contains no message or stack trace | Dedicated tests check search/sorting, machine-readable output and that exception messages, paths and common credentials do not enter the log |
| Linux publish | Self-contained `linux-x64` publish, with a managed apphost plus Avalonia native UI libraries; no .NET runtime install required | Publish tested under Kali WSLg; successful GitHub runs upload the `nemo-linux-linux-x64` artifact for 14 days |
| CI | Linux build, portable Core tests and Linux settings tests run on GitHub Actions | Latest run: [Nemo Linux workflow](https://github.com/moideici/nemo-linux/actions); the build artifact is uploaded only after the test suites pass |

## Not ported yet

| Nemo PC area | Remaining Linux work |
| --- | --- |
| Full onboarding and account management | Link-code onboarding and manual token entry are implemented; settings migration, assistant account setup and richer account/settings controls remain |
| Scheduled-session runtime | Implemented for reliable active plan slots through a user-level timer; confirm service activation, browser launch and keyring access on Omarchy, then validate full live session lifecycle and server synchronization |
| Desktop lock and recovery | The Windows forced desktop lock is intentionally replaced, per user direction, with opt-in dismissible focus reminders and explicit resume. Omarchy recovery behavior still needs runtime validation |
| Focus enforcement | Website blocking and broader controls remain absent by design; the user requested a present but gentle blocker, implemented as the opt-in Hyprland reminder described above |
| AI assistants | Complete Phiby settings and richer Jacob interactions; validate OpenAI subscription login, embedded browser and permissions on Omarchy |
| School and homework tools | Validate Jacob against a live ÉcoleDirecte/Nemo account; verify notification actions on Omarchy and port remaining site integrations |
| Desktop integration | Tray, theme/accessibility details and richer diagnostic log content |
| Updates and distribution | CI release artifact is available for testing; reproducible Omarchy/Arch package, automatic upgrade path and version notes remain |
| Platform acceptance | Real Omarchy/Hyprland validation, Wayland/XWayland coverage, scaling, keyboard navigation and a full account-to-session run |

## Final acceptance gate

The requested final test is a complete Nemo workflow on Omarchy with no unhandled errors. It is not met by the current milestone. Before calling the port complete, verify on a clean Omarchy user account:

1. Install, launch, quit, update and uninstall Nemo without elevated permissions or stale files.
2. Connect and restart; confirm the account, settings and secrets remain available without exposing the token in plaintext.
3. Load the schedule, start each supported review/session flow, close/reopen Nemo, and confirm resume/state behavior.
4. Exercise every Windows Nemo feature listed above or explicitly mark a user-approved Linux behavior change. The reduced focus reminder in place of a forced desktop lock is already an approved change.
5. Test normal use, missing network, expired credentials, locked/missing keyring, app crash/restart, Wayland and XWayland; no unhandled exception or unrecoverable desktop state.
6. Pass the Linux CI suite and perform the full end-to-end run on Omarchy itself.
