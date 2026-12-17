![ExitEcho by Feelven — Small footprint. Big impact.](assets/feelven/exitecho.svg)

# ExitEcho 1.0

**You closed the window. What’s still running?** ExitEcho shows which processes stayed behind and how much memory they use. Leave them running, ignore them next time or close them after confirmation. Auto-close is off by default.

[**Download for Windows x64**](https://github.com/Feel11ng/ExitEcho/releases/download/v1.0.0/ExitEcho-Setup-x64.exe) · [Portable ZIP](https://github.com/Feel11ng/ExitEcho/releases/download/v1.0.0/ExitEcho-x64.zip) · [All downloads](https://github.com/Feel11ng/ExitEcho/releases/tag/v1.0.0) · [**По-русски**](docs/ru.md)

[![ExitEcho 1.0 demo showing a leftover process alert, details, history and game mode](assets/v1/en.gif)](https://raw.githubusercontent.com/Feel11ng/ExitEcho/main/assets/v1/en.mp4)

[Watch with sound · 18s · 1080p60](https://raw.githubusercontent.com/Feel11ng/ExitEcho/main/assets/v1/en.mp4) · [Screenshots](#screenshots) · [Report an issue](https://github.com/Feel11ng/ExitEcho/issues) · [Support Feelven](docs/feelven.md)

The demo and screenshots use the real 1.0 interface with staged DemoApp data.

## Highlights since 0.4.0

| Feature | What changes for you |
| --- | --- |
| Native tray monitor | Close the dashboard and monitoring continues without keeping the full interface loaded. |
| Game mode | Pause alerts and automatic actions while a game is visible. |
| History and analytics | Search past detections and compare resource use over time. |
| Optional rules | Choose exactly which helpers to close, with ten seconds to cancel. |
| Updates | Installed copies can verify and apply updates when you exit the tray. |

[Full 1.0 release notes](https://github.com/Feel11ng/ExitEcho/releases/tag/v1.0.0) · [Version history](CHANGELOG.md) · [AlternativeTo](https://alternativeto.net/software/exitecho/about/)

Tested on Windows 11. Windows 10 and physical low-memory PCs remain unverified. The x86 build is experimental. Windows executables are unsigned.

## Installing 1.0

Choose the per-user installer for your architecture or unpack the complete portable folder. Run ExitEcho.exe. Exit from the tray before replacing an older build or uninstalling. A previous portable copy stays in its own folder. Re-enable startup from the new location if necessary.

Optional update checks are under Settings → About. When enabled, opening the dashboard checks the architecture-specific signed release feed and caches successful checks for a day. A dot on Settings indicates a newer version. Open the GitHub release from Settings and check the package before installing. Installed copies have a separate switch for automatic updates. With consent, a per-user helper checks GitHub after startup and daily, downloads a signed package and replaces the files after you exit from the tray. The next launch uses the new version. Closing only the dashboard leaves monitoring active. Turn off automatic updates to cancel a staged package. Download and run the installer once to move from 0.9.18. Portable copies keep notification-only updates. Updates require the matching assets on a published stable release.

## Support

[**Support Feelven · Поддержать разработчика**](https://github.com/Feel11ng/ExitEcho/blob/main/docs/feelven.md)

ExitEcho is free. If it helped you, you can support development, [report a bug](https://github.com/Feel11ng/ExitEcho/issues) or star the repository.

## Code signing policy

ExitEcho's SignPath Foundation application was not approved. The current EXE remains **unsigned**. See the [code signing policy](docs/CODE_SIGNING.md) for the proposed signing process and privacy details.

## What it does

- Watches visible apps already open at startup and apps you open later and waits after their last visible window closes before reporting leftovers.
- Shows each remaining process's name, PID, and RAM. **End leftovers** is manual and requires confirmation.
- Keeps a local exit history. **Ignore app** suppresses alerts for an entire app; **Ignore process** excludes one process for that app while leaving other processes visible.
- Runs in the tray with pause and resume controls and a single GUI instance.
- Supports six theme choices (System default, Light, Dark, OLED Black, Graphite, and Midnight) and 27 UI locales. Settings cover theme, language (or the Windows default), optional startup, notifications, and detection delay.

## Screenshots

| Overview | Light theme |
| --- | --- |
| ![Overview](assets/v1/en/home.png) | ![Light theme](assets/v1/en/light.png) |

| Game mode | History |
| --- | --- |
| ![Game mode](assets/v1/en/game.png) | ![History](assets/v1/en/history.png) |

| Process details | Settings |
| --- | --- |
| ![Process details](assets/v1/en/details.png) | ![Settings](assets/v1/en/settings.png) |

**Notification**

![Notification](assets/v1/en/notice.png)

## Install and use

Download the portable ZIP from [GitHub Releases](https://github.com/Feel11ng/ExitEcho/releases/latest), extract it, and run `ExitEcho.exe`. No installer or administrator rights are needed.

**First run in 1.0** — Run ExitEcho.exe. The native tray monitor observes visible apps, including those already open. Close the last window of an app and wait for the notification delay. The dashboard runs in a separate process and can exit while monitoring continues. Older releases may require reopening the app after starting ExitEcho.

A notification leads to **Details**, where you can inspect processes, ignore one process, or end the listed leftovers after confirmation. Use **Ignore** on the notification to ignore the whole app. Manage both kinds of rules under Ignored apps. You can pause monitoring from the tray or main window. The default notification delay is eight seconds. Settings allows 3–60 seconds. If a surviving process transfers at least 1 MiB after the last visible window disappears, ExitEcho allows five additional seconds. Details shows a hint about recent I/O or a possible background app. These signals do not prove that an app is syncing, updating or stuck.

Before acting, ExitEcho checks the process identity, session, critical flag and visible windows. A previously observed window that is still hidden receives a normal close request. ExitEcho does not escalate if that request is ignored. For a process without its tracked window, confirmation may lead to forced termination and loss of unsaved data. Skipped processes and exits that cannot be confirmed within two seconds do not count as successful.

## Animation performance

Settings → Animations defaults to Auto. Eco shows static illustrations and removes decorative transitions. Monitoring, notifications, history and game detection remain available. Full enables movement when Windows allows animations. Changes are saved for the next launch.

Auto chooses Eco for a software adapter, remote desktop, a low graphics tier, up to two logical processors, up to 4 GiB available to the runtime, or a missing hardware probe. It checks once per launch. Keep ExitEcho.Motion.dll beside ExitEcho.exe for hardware detection and DirectComposition in the x64 package. Full can use WPF if the native module is unavailable.

The experimental x86 build uses WPF and defaults to Eco. Extract the entire folder. Both portable packages include the runtime.

The 1.0 x64 and x86 editions use a native C++ tray monitor. Keep ExitEcho.UI.exe and all DLLs beside ExitEcho.exe. The UI starts for windows and detections, and exits when notifications, countdowns and metric sampling are finished. ARM64 and direct dotnet builds use the managed monitor. A native snapshot or tray initialization failure also selects the managed fallback.

Build the native packages with PowerShell 7, MSVC desktop tools, the Windows SDK and .NET 10. Use a clean output directory. Rebuild the shared core without a platform override before cross-publishing.

```powershell
dotnet build ExitEcho.Core -c Release -t:Rebuild
./ExitEcho.Native/publish.ps1 -Arch x86 -OutputDir release/native-x86
dotnet publish ExitEcho.App -c Release -r win-arm64 --self-contained true -p:PublishSingleFile=true
```

The optional x64 module is built automatically with the Visual Studio C++ desktop tools and Windows SDK. Pass `-p:DisableNativeMotion=true` to build without it.

## Navigation

Use Ctrl+1 through Ctrl+5 for Overview, History, Analytics, Game mode and Settings. Ctrl+F opens the application search in History. When the window is narrow, hover over a navigation icon to see its label. The Overview totals cover the last seven days of retained history.

## Game mode and process information

Open **Game mode** in the sidebar and turn it on. It is off by default. ExitEcho recognizes common Steam, Epic Games, Xbox, GOG Galaxy and Ubisoft library folder patterns and lets you add exact game EXE paths. Removing a manual path does not override folder recognition. A visible game window pauses alerts and auto-close, including a pending countdown. Other detections still go to History. They are not automatically acted on later.

After a game closes, the usual delay applies. ExitEcho can identify a surviving recognized launcher from the observed parent chain and named direct launcher helpers. These shared processes are for inspection only. The End button and automatic rules skip them. Recognition uses paths, names and process ancestry. Custom libraries, launchers that detach, very short-lived intermediaries and protected processes can lead to missing or incorrect classifications.

Click **Process info** next to a process in Details for its role, relationship, start time, executable path, version, file description, company and embedded Authenticode status. The file is inspected locally when the panel opens. Company and description come from the file and can be inaccurate. Windows checks the current on-disk file using cached trust information without online revocation checks. Catalog-only signatures are not evaluated. This is not a malware scan.

## Analytics

Open **Analytics** on the main window. Select CPU, RAM, GPU, Disk or Network for a live graph of this PC. Hover over the chart for times and values. The default period is the last seven days. The one, seven, thirty day and all-time controls filter the totals and ranked list within the 200 retained events. Pick an app for its latest event or select a specific entry in History.

Event charts cover the related processes still running after the window disappears. CPU is a share of the whole computer. RAM is the summed working set, GPU is the busiest engine, I/O is combined read and write throughput (including non-disk I/O), and TCP is the number of established IPv4 and IPv6 connections. Disk and Network rates are PC-wide. Network rates combine bytes received and sent across interfaces, including virtual interfaces. Missing counters appear as a dash.

Samples are collected about once every two seconds for a minute, or longer while viewing a selected active event. The latest 31 readings are saved locally when collection ends. Pause stops collection. PC-wide readings are only shown live. There is no continuous machine recording. Previous releases have no per-process completion totals or saved graphs. The memory estimate adds working sets observed before verified exits. It can include shared pages or repeated use of the same memory and does not measure a net improvement in available RAM.

## Optional auto-close

Auto-close is off by default. In Details, choose **Auto-close**, review both executable paths and enable only the intended pair. A prompt also appears once after three successful manual closures of the same pair. It never gives consent for you. The rule applies on a future detection. Disable or delete a rule under Settings → Auto-close → Manage.

A visible countdown gives you ten seconds to cancel. Monitoring and notifications must be on. Pausing, changing a rule, ignoring the app or reopening its window cancels a pending action. If another countdown is already open, the new group is left for manual review. Other safeguards include a fresh identity check, a check for other visible instances, and a check for changes in the target's I/O counters. A skipped target can still be reviewed manually.

A hidden application window receives a normal close request only. An orphaned helper without a tracked window may be forcibly terminated after the countdown. This can lose unsaved work. Only enable rules for helpers you recognize and can safely interrupt. A path is not a signature, and replacing an executable at the same path does not invalidate its rule. Windows-directory executables, network paths and missing paths are ineligible. History labels confirmed automatic exits separately.

## Uninstall the portable app

1. Exit ExitEcho from its tray icon. If you enabled **Start with Windows**, turn it off in Settings first; this removes ExitEcho's per-user startup entry.
2. Delete the folder where you extracted `ExitEcho.exe`. There is no installer to run.
3. If you also want to remove your local settings, exit history, and ignored-app rules, delete `%LOCALAPPDATA%\ExitEcho`. Leave this folder in place if you want to keep that data.

If the app has already been deleted while **Start with Windows** was enabled, remove only the `ExitEcho` value from `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` (for example, with `reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v ExitEcho /f`).

## CLI and building

The CLI is built separately from source and remains in English:

```text
exitecho watch
exitecho run "<path-to-exe>" [args]
```

Build on Windows 11 x64 with the .NET 10 SDK. Windows 10 runtime support depends on the edition and servicing channel; ExitEcho has not been tested there:

```powershell
dotnet restore ExitEcho.sln
dotnet build ExitEcho.sln -c Release -p:PlatformTarget=x64
./ExitEcho.Native/publish.ps1 -Arch x64 -OutputDir release/native-x64
```

Run process guards with `dotnet run --project tests/ExitEchoMonitorTests -c Release -- guards`. Omit `-- guards` for the interactive desktop scenarios, which create temporary test windows and child processes.

The desktop UI checks require an interactive Windows session and run locally with
`dotnet run --project tests/ExitEchoIgnoreUiHost/ExitEchoIgnoreUiHost.csproj -c Debug`.

Run the local game and signature scenarios with `dotnet run --project tests/ExitEchoGamingTests -c Release`. They use local fixtures rather than installed games.

Run the sampler checks with `dotnet run --project tests/ExitEchoAnalyticsTests -c Release`. They exercise a local loopback connection and a temporary file.

## Privacy

All settings and history stay local. The automation.json file contains application and process paths, successful manual closure counts and rule preferences. No account or telemetry. The Support button opens Feelven on GitHub in your default browser. Payments are handled outside ExitEcho. Optional update checks contact GitHub for signed version metadata when opening the dashboard. They are disabled by default. Automatic installation after exit requires separate opt-in in the installed edition. See the [privacy policy](docs/CODE_SIGNING.md#privacy-policy) for details.

## Limitations

ExitEcho observes apps with visible top-level windows, so it may miss inaccessible, short-lived, or detached processes. It cannot tell whether background activity is intentional; some apps continue running by design. Automatic actions require an explicitly enabled rule. Process ignore rules use the app's EXE path when available. A rule based only on the app name is less precise and is labeled in the UI.

See the [changelog](CHANGELOG.md), [third-party notices](THIRD_PARTY_NOTICES.md), and [MIT license](LICENSE). Created by **Feel11ng**.
