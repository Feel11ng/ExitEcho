![ExitEcho by Feelven — Small footprint. Big impact.](assets/feelven/exitecho.svg)

# ExitEcho

[Download for Windows](https://github.com/Feel11ng/ExitEcho/releases/latest) &nbsp; · &nbsp; [Screenshots](#screenshots) &nbsp; · &nbsp; [Report an issue](https://github.com/Feel11ng/ExitEcho/issues) &nbsp; · &nbsp; [Support Feelven](https://github.com/Feel11ng/ExitEcho/blob/main/docs/feelven.md)

**See what keeps running after you close a window.**

ExitEcho runs in the Windows tray. When an app leaves processes behind, you can inspect their memory usage and decide what to keep, ignore or close.

![ExitEcho demonstration: a demo app closes and ExitEcho detects remaining processes](assets/demo.gif)

[Watch the full 32-second demo](assets/demo.mp4)

The DemoApp sequence is staged using real WPF screens. ExitEcho's termination of two local test processes was verified.

**Windows 11 x64 tested.** Windows 10 x64 compatibility has not been verified.  [AlternativeTo](https://alternativeto.net/software/exitecho/about/).

## Support

[**Support Feelven · Поддержать разработчика**](https://github.com/Feel11ng/ExitEcho/blob/main/docs/feelven.md)

ExitEcho is free. If it helped you, you can support development, [report a bug](https://github.com/Feel11ng/ExitEcho/issues) or star the repository.

## Code signing policy

ExitEcho's SignPath Foundation application was not approved. The current EXE remains **unsigned**. See the [code signing policy](docs/CODE_SIGNING.md) for the proposed signing process and privacy details.

## What it does

- Watches apps you open normally and waits after their last visible window closes before reporting leftovers.
- Shows each remaining process's name, PID, and RAM. **End leftovers** is manual and requires confirmation.
- Keeps a local exit history. **Ignore app** suppresses alerts for an entire app; **Ignore process** excludes one process for that app while leaving other processes visible.
- Runs in the tray with pause and resume controls and a single GUI instance.
- Supports six theme choices (System default, Light, Dark, OLED Black, Graphite, and Midnight) and 27 UI languages. Settings cover theme, language (or the Windows default), optional startup, notifications, and detection delay.

## Screenshots

| Main window | Notification |
| --- | --- |
| ![ExitEcho main window in OLED Black](assets/screenshots/main.png) | ![ExitEcho leftover notification in OLED Black](assets/screenshots/notification.png) |
| Details | Settings |
| ![ExitEcho process details in OLED Black](assets/screenshots/details.png) | ![ExitEcho settings in OLED Black](assets/screenshots/settings.png) |

The demo uses real ExitEcho windows from the staged DemoApp test.

## Install and use

Download the portable ZIP from [GitHub Releases](https://github.com/Feel11ng/ExitEcho/releases/latest), extract it, and run `ExitEcho.exe`. No installer or administrator rights are needed.

**First run:** Start ExitEcho before opening the app you want to check. If that app already has a window open, quit it fully (use **Quit** or **Exit** from its tray menu if needed), then open it again while ExitEcho is running. ExitEcho skips windows that were already open when monitoring started. Close the app’s last window as usual and give ExitEcho about eight seconds at the default setting. It only shows a notification if it finds related processes still running.

ExitEcho starts in the tray and monitors in the background. Open it from the tray icon. A notification leads to **Details**, where you can inspect processes, ignore one process, or end the listed leftovers after confirmation. Use **Ignore** on the notification to ignore the whole app. Manage both kinds of rules under Ignored apps. You can pause monitoring from the tray or main window. The default notification delay is eight seconds; Settings allows 3–60 seconds.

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
dotnet publish ExitEcho.App/ExitEcho.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PlatformTarget=x64
```

The desktop UI checks require an interactive Windows session and run locally with
`dotnet run --project tests/ExitEchoIgnoreUiHost/ExitEchoIgnoreUiHost.csproj -c Debug`.

## Privacy

All settings and history stay local. No account, telemetry, or network requests. See the [privacy policy](docs/CODE_SIGNING.md#privacy-policy) for details.

## Limitations

ExitEcho observes apps with visible top-level windows, so it may miss inaccessible, short-lived, or detached processes. It cannot tell whether background activity is intentional; some apps continue running by design. It never ends processes automatically. Process ignore rules use the app's EXE path when available. A rule based only on the app name is less precise and is labeled in the UI.

See the [changelog](CHANGELOG.md), [third-party notices](THIRD_PARTY_NOTICES.md), and [MIT license](LICENSE). Created by **Feel11ng**.
