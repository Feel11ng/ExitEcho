![ExitEcho · Windows process monitor](assets/readme/en.png)

<p align="center">
  <a href="https://github.com/Feel11ng/ExitEcho/releases/latest/download/ExitEcho-Setup-x64.exe"><img src="assets/readme/en-setup.png" alt="Windows x64 installer" width="243"></a> &nbsp; <a href="https://github.com/Feel11ng/ExitEcho/releases/latest/download/ExitEcho-x64.zip"><img src="assets/readme/en-zip.png" alt="Portable ZIP x64" width="194"></a> &nbsp; <a href="docs/ru.md"><img src="assets/readme/en-lang.png" alt="По-русски" width="136"></a>
</p>

ExitEcho shows which processes keep running after you close a Windows app and how much RAM each uses. **You decide what to close.**

[Website](https://feel11ng.github.io/ExitEcho/) · [Quick start](#get-started) · [New in 1.0.3](https://github.com/Feel11ng/ExitEcho/releases/tag/v1.0.3) · [Screenshots](#gallery) · [All downloads](https://github.com/Feel11ng/ExitEcho/releases/latest) · [Support Feelven](docs/feelven.md)

<p align="center">
  <a href="https://raw.githubusercontent.com/Feel11ng/ExitEcho/main/assets/v1/en.mp4"><img src="assets/v1/en.gif" width="640" alt="ExitEcho alert, process details, history and game mode"></a>
  <br>
  <a href="https://raw.githubusercontent.com/Feel11ng/ExitEcho/main/assets/v1/en.mp4">Watch with sound</a> · 18 s · 1080p60 · DemoApp sample data
</p>

<a name="get-started"></a>

## <img src="assets/readme/start.png" width="26" alt="" align="absmiddle"> Quick start

1. **Start ExitEcho.** On a 64-bit PC, run the [x64 installer](https://github.com/Feel11ng/ExitEcho/releases/latest/download/ExitEcho-Setup-x64.exe) or extract the [entire portable ZIP](https://github.com/Feel11ng/ExitEcho/releases/latest/download/ExitEcho-x64.zip) and open `ExitEcho.exe`.
2. **Close an app’s last window.** If related processes stay in memory, expect a notification after about eight seconds.
3. **Open Details.** Check the process names and RAM use. Leave a process running, ignore it next time, or confirm that you want to close it.

> [!TIP]
> Closing the ExitEcho dashboard keeps the tray monitor running. To stop it, choose **Exit** from the tray icon next to the clock.

Tested on Windows 11. Windows 10 and physical low-memory PCs remain untested. The [x86 build](https://github.com/Feel11ng/ExitEcho/releases/latest) is experimental. Windows executables are [unsigned](docs/CODE_SIGNING.md).

## <img src="assets/readme/new.png" width="26" alt="" align="absmiddle"> What’s new

| Version | What changed |
| :--- | :--- |
| [**1.0.3**](https://github.com/Feel11ng/ExitEcho/releases/tag/v1.0.3) | The new installer shows live extraction progress. Install in one click or use the classic wizard to customize setup. |
| [1.0.2](https://github.com/Feel11ng/ExitEcho/releases/tag/v1.0.2) | Windows now shows the updated version in Installed apps. Background updates retry timeouts after 15 and 60 seconds. |
| [1.0.1](https://github.com/Feel11ng/ExitEcho/releases/tag/v1.0.1) | The sidebar now has a support button. Every feature remains free. |

[Full changelog](CHANGELOG.md)

<details>
<summary><strong>Preview the 1.0.3 installer · Russian UI</strong></summary>

![ExitEcho Setup 1.0.3](assets/readme/installer.png)

</details>

<a name="gallery"></a>

## <img src="assets/readme/screens.png" width="26" alt="" align="absmiddle"> Screenshots

Six themes, 27 languages and a native C++ tray monitor. Review earlier detections in History or compare memory use in Analytics.

| Overview | Light theme |
| --- | --- |
| ![Overview](assets/v1/en/home.png) | ![Light theme](assets/v1/en/light.png) |

| Game mode | History |
| --- | --- |
| ![Game mode](assets/v1/en/game.png) | ![History](assets/v1/en/history.png) |

| Process details | Settings |
| --- | --- |
| ![Process details](assets/v1/en/details.png) | ![Settings](assets/v1/en/settings.png) |

<details>
<summary><strong>View the notification</strong></summary>

![Notification](assets/v1/en/notice.png)

</details>

## <img src="assets/readme/help.png" width="26" alt="" align="absmiddle"> Common questions

<details>
<summary><strong>What happens while I play?</strong></summary>

Game mode pauses alerts and automatic actions while a game is visible. You can still review events in History. Add a game manually if it isn’t detected.

</details>

<details>
<summary><strong>Can ExitEcho close a process automatically?</strong></summary>

Only if you enable a rule. You have ten seconds to cancel. A background process may still be syncing files, and forcing it to stop can lose unsaved work. [How rules work](docs/guide.md#optional-auto-close)

</details>

<details>
<summary><strong>How do I update?</strong></summary>

Open **Settings → About**. Installed copies can apply verified updates after you exit from the tray. Portable copies can notify you when a new release is available. Both options are off by default. [Update guide](docs/guide.md#installation-and-updates)

</details>

<details>
<summary><strong>Where does my data go?</strong></summary>

Settings, history and rules stay on your PC. No account or telemetry. Optional update checks contact GitHub. [Privacy policy](docs/CODE_SIGNING.md#privacy-policy)

</details>

<details>
<summary><strong>Why didn’t I get an alert?</strong></summary>

Check pause, game mode and your ignore list. ExitEcho watches visible windows and may miss short-lived, detached or inaccessible processes. [Detection limits](docs/guide.md#limitations)

</details>

<details>
<summary><strong>How do I remove the portable version?</strong></summary>

Disable startup, exit from the tray and delete the extracted folder. Keep `%LOCALAPPDATA%\ExitEcho` to preserve settings and history. [Removal guide](docs/guide.md#uninstall-the-portable-app)

</details>

## <img src="assets/readme/code.png" width="26" alt="" align="absmiddle"> Project resources

[User guide](docs/guide.md) · [Build & test](docs/guide.md#cli-and-building) · [Report an issue](https://github.com/Feel11ng/ExitEcho/issues) · [MIT](LICENSE) · [Notices](THIRD_PARTY_NOTICES.md) · [AlternativeTo](https://alternativeto.net/software/exitecho/about/)

<p align="center">
  <a href="docs/feelven.md"><img src="assets/readme/heart.png" width="22" alt=""> <strong>Support Feelven</strong></a> · ExitEcho by <a href="https://github.com/Feel11ng">Feel11ng</a>
</p>
