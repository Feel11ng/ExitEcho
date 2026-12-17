# Changelog

## v1.0.3

- New Feelven installer with animated branding, one-click setup, real progress and a classic wizard for custom installation.

## v1.0.2

- On the first launch after an update, sync the name and version in Windows Installed apps for the matching installation only.
- Retry background update timeouts after 15 and 60 seconds. Check consent again before each retry. Notification checks also retry timeouts twice.
- These changes take effect once the new tray host starts. The 1.0.1 client still handles the initial download.

## v1.0.1

- Added a voluntary support link above Pause in the navigation rail. Compact mode keeps the heart and tooltip. The About link remains available.
- Hover or focus fills the heart and lights the background. Activation gives a short pulse. Eco and reduced motion use static feedback.

## v1.0.0

- Added a voluntary Feelven support link in Settings → About. Only a click opens the GitHub page in your browser.

- Installed editions can opt in to daily signed package checks. Changes take effect after exiting the tray. The next launch uses the new files.
- Keep the existing notification-only option for portable copies and existing preferences. New installations do not enable automatic updates by default.
- Verify architecture, version, RSA-PSS signature, SHA-256, file list and size before replacement. Restore backups on a failed commit.

## v0.9.18

- Reuse frozen WPF drawing resources without changing the animation clock or the 2x artwork.
- Complete missing navigation and game strings, wrap long settings labels and improve screen reader labels.
- Add per-user setup packages and optional signed update checks. Installation is manual.

## v0.9.17

- Allow the one-time startup memory release once DirectComposition runs independently. Skip software animation frames, scene transitions, input and active work.
- Keep WPF layers strongly referenced only while needed. Reuse pause layers for eight seconds during rapid mode changes and release them on unload.
- Preserve the original artwork, motion timings and rendering resolution. Windows may load released pages again during interaction.

## v0.9.16

- Decode lossless animation layers on demand. Retain the original WPF sampling grid and animation timings, with smaller DirectComposition surfaces.
- Release expired native report references during long UI sessions.
- Wait for a rendered countdown, recheck desktop availability during the countdown and exclude known shared game launchers and helpers from automatic rules even when game mode is disabled.
- Reject noncanonical rule paths. Regenerate motion assets with dotnet run --project tests/MotionAssets -c Release -- --write from the repository root.

## v0.9.15

- Open directly on a single click, deduplicate double clicks, overlap settings loading with WPF startup and precompile ExitEcho assemblies in portable builds.
- Compute dashboard totals without sorting and free the animation upload buffer immediately.
- Reclaim startup pages once when the dashboard is idle and static. Skip active animations, games, dialogs, sampling and countdowns. Memory can grow on subsequent interaction.

## v0.9.14

- Move the tray, process snapshots and window tracking to a native host on x64 and x86. Use the existing managed fallback when the native snapshot or tray initialization fails.
- Open the WPF interface on demand and exit it after active work finishes. Preserve window placement, session count, settings, history and the native tray during the switch.
- Recheck process identity, visible windows, paths and automation rules in the managed worker. Both versions can miss processes that appear and exit between snapshots.

## v0.9.13

- Read image and memory information from one process handle, with a fallback for restricted processes. Skip RAM queries for newly visible windows. Reuse path buffers and support long paths.
- Avoid sorting process trees to find a parent. Reuse scratch space for history cleanup and final window checks. Keep the existing monitoring frequency and safety checks.

## v0.9.12

- Start the monitor, game detection and native tray menu independently of WPF. Pause and resume directly in the tray.
- Load the desktop interface for the first window, detection or error. Keep one monitor and pass pending events to the UI on the same thread.
- Defer loading ignored rules until the interface initializes, before any detection is reviewed. A warning about an unreadable file now appears at that point.

## v0.9.11

- Reuse process names and GPU counter buffers. Skip system-wide performance counters while charts are hidden. Keep monitoring individual applications.
- Reuse two drawing surfaces while preparing animated layers for DirectComposition.

## v0.9.10

- Reduce resident memory on tray-only startup without opening the dashboard. Ask Windows to trim the working set after initialization and once after runtime warm-up if still idle.
- Skip pending startup work when the interface opens. Avoid trimming during a game, active sampling, or an automatic countdown. The existing ten-second cleanup after closing windows is unchanged.

## v0.9.9

- Save the main window bounds before the native handle is destroyed so the chosen size survives reopening.
- After the last window closes, release cached UI resources and ask Windows to trim the working set once following 10 seconds of inactivity. The process monitor continues running.
- Cancel pending cleanup when a window opens. Defer cleanup while gaming, sampling charts or running a countdown. Recreate visual resources before displaying the next window or notification.

## v0.9.8

- Reuse the window scan buffers within each monitoring loop. Clear identities before every scan and keep independent checks for closing windows and automation.
- Reuse process sets in the polling fallback. Resolve executable names only for newly observed identities.
- Keep tiered compilation with dynamic profile collection disabled to reduce memory growth after repeated dashboard opens. No layout or animation changes.

## v0.9.7

- Start monitoring without loading the dashboard XAML, theme dictionaries or history. Use the Windows shell for the tray icon and create its menu on demand, with a WinForms fallback.
- Release the dashboard and unsubscribe its events on close. Recreate it at its previous position and size. Reclaim unused textures and icons when idle.
- Use WPF software rendering when the x64 graphics probe confirms a software adapter. Other adapters keep the Windows default.
- Replace periodic second-launch checks with a registered wait. Use generated JSON metadata for settings, localization and ignored rules.

## v0.9.6

- Added Auto, Eco and Full animation preferences in 27 languages. Software graphics defaults to static artwork without large animation textures.
- Deferred main window creation until first use. Minimized analytics skips live chart sampling while required history captures continue.
- Added experimental self-contained win-x86 and win-arm64 builds.

## v0.9.5

- Moved continuous wave and controller movement to Windows DirectComposition on supported hardware.
- Removed the permanent UI-thread status pulse. Hidden and minimized panels release the composition target.
- Retained WPF rendering as a fallback. Keep ExitEcho.Motion.dll beside ExitEcho.exe for the accelerated path.

## v0.9.4

- Synchronized the overview and game animations with WPF rendering. Cached wave layers and controller geometry to reduce work on each frame.
- Limited decorative motion after a long frame so a busy UI does not make the animation jump ahead.

## v0.9.3

- Animated the signal, game controller and lighting, mode changes, selected section, counters, plot reveal and ranking bars.
- Added motion feedback to cards, buttons and toggles. The illustration clock stops while hidden, minimized, paused or off-page and respects Windows animation preferences.

## v0.9.2

- Rebuilt the main window around five in-place sections and an adaptive navigation rail.
- Added a seven-day overview, searchable app history, a dedicated game panel and native vector illustrations.
- Kept pause and resume accessible from every section.

## v0.9.1

- Added distinct illustrated monitoring, gaming and paused states, with a matching game section in Settings.
- Updated the dashboard controls, history, notifications, analytics and process details.

## v0.9.0

- Refreshed the dashboard, status illustration, settings, history and notifications across six theme options.
- Added process names and IDs to manual confirmation, a visible countdown bar and a named process information button.
- Improved keyboard focus, history navigation and reduced continuous animation.

## v0.8.0

- Added optional game detection, a manual EXE list and a quiet period for notifications and auto-close.
- Added game history labels and protected launcher reports linked by process ancestry.
- Added a process information panel with local embedded signature verification, signer information and file properties.
- Removed the duplicate auto-close settings row and added gaming and signature checks.

## v0.7.0

- Added local analytics, live PC and app charts, historical event graphs, period filters and app rankings.
- Count confirmed exits and estimated memory for manual, automatic and mixed actions without counting the same event twice.
- Stop sampling on pause, cap each graph at 31 points and expire graphs with their history entries.
- Added real counter, I/O, loopback and PID identity checks. Updated all 27 languages.

## v0.6.0

- Added opt-in auto-close by application path, target path and process role. Enable in Details or after three matching manual closures.
- Added rule management in Settings, a ten-second cancel window and automatic exit labels in History.
- Added checks for activity during countdown, reopening, cancellation, visible instances, missing paths and unreadable rule files. A hidden app gets a close request only. An orphaned background helper may be forcibly stopped under an enabled rule.
- Added rule persistence, matching, activity and real child process tests. Updated all 27 languages.

## v0.5.0

- Monitor existing windows and repeated hide/show cycles. Treat independent visible process trees separately.
- Allow a five-second grace period after substantial I/O. Show background and I/O hints and a data-loss warning in 27 languages.
- Use native snapshots when WMI events are unavailable, reduce idle scans and index stop events by PID.
- Recheck identity, critical status, session and windows before acting. Request a graceful close for a previously seen hidden window. Count verified exits only.
- Offer a separate runtime-dependent package and add process guard and desktop integration tests.

## v0.4.0

- Moved the app, Core, CLI, and test projects to .NET 10 and unified their version metadata.
- Added OLED Black, Graphite, and Midnight alongside the existing system, light, and dark theme choices.
- Smoothed interruptible Pause/Resume, status, notification, and section transitions, with Reduced Motion support.
- Added a compact recent-activity card and truthful event status steps in History and Details.
- Fixed MainWindow spacing and ignored-app expansion so content does not overlap the Pause control.
- Strengthened CI with functional ignore/legacy JSON tests, portable publish, and version checks.

## v0.3.0

- Deduplicated notifications for the same app and updated open notifications with fresh process data.
- Limited visible notifications to three, queued additional notifications, and smoothly repositioned cards when space opens.
- Added Reduced Motion support and refined native UI animations.
- Fixed opening History and cleaned up the Main, Notification, Details, and Settings UI.

## v0.2.0

- Added app-scoped process ignore rules alongside existing whole-app ignore rules.
- Added per-process Ignore actions in Details and management of both rule types under Ignored apps.
- Remaining processes stay visible after a process is ignored; End leftovers acts only on visible processes.
- Preserved existing ignored-app settings when loading older `ignored.json` files.
- Clarified when an app-name-only rule is less precise because its executable path is unavailable.

## v0.1.0

- Passive monitoring of visible Windows apps and related processes, with a configurable delay after the last window closes
- Leftover notifications with local app icons, process names, PIDs, and RAM details
- Optional manual termination with confirmation and a completion result
- Local exit history (up to 200 events) and a per-app ignore list
- Settings for language, theme, Windows startup, notifications, and notification delay
- Light and dark themes with the updated ExitEcho interface and logo
- UI localization in 27 languages, including Arabic and Hebrew right-to-left layouts
- System tray controls, pause and resume, and single-instance protection
- CLI `run` and `watch` modes
