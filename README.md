# Island for Windows

<img src="assets/island.png" width="96" alt="Island's icon: a dark pill on the sea at dusk">

Island is a small panel for Windows 11 that shows what matters while you work: music, running tasks, notifications, time and the state of your PC. Each display gets its own. Point at it and it opens into one card.

<img src="assets/screenshot-overview.png" width="640" alt="The card with a clock, battery, and processor, memory, display and disk load">
<img src="assets/screenshot-time.png" width="640" alt="The card with a timer, reminders and calendar">

## Download

Get `Island-Setup-0.3.0.exe` from [Releases](https://github.com/hemilrajput/island-windows/releases/latest). It needs Windows 11 x64 and no administrator rights.

**This is an early version, and the setup is not signed.** Windows can warn about it, and Smart App Control can refuse it. Compare its SHA-256 with the `.sha256` file beside it, or build it yourself as shown below.

To remove it, use Windows Settings → Apps → Installed apps → Island.

## What it does

Most of these are off until you turn them on in Island's settings.

- **Several displays.** Each one has its own island, size, position and privacy. An unknown display shows counts only, never names.
- **Music.** See and control what plays, with synced lyrics. YouTube Music and Spotify can open on the card.
- **Notifications.** New messages from other apps appear on the island. For apps you choose, only the app's name is shown.
- **Quick controls.** Volume, brightness, power mode, Wi-Fi, Bluetooth and microphone.
- **PC and time.** Processor, memory and disk load, timer, reminders, calendar and weather.
- **Shelf, clipboard history, notes, screenshots and recordings.**
- **Developer tasks.** Builds and Claude Code sessions report when they finish or need you. See [INTEGRATIONS.md](INTEGRATIONS.md).
- **Its own taskbar (experimental).** Island can lay its taskbar over the one of Windows and puts the original back when it ends.

## Privacy

Island has no account, server or telemetry. It uses the network only for features you turn on: lyrics, weather, your calendar link, websites on the card, music players and the ad blocker's download. [SECURITY.md](SECURITY.md) gives the details.

## Build it

```powershell
dotnet build Island.slnx
dotnet test tests/Island.Core.Tests
dotnet run --project src/Island.Desktop
```

You need the .NET 10 SDK. [SETUP.md](SETUP.md) also explains how to build the setup file. [CONTRIBUTING.md](CONTRIBUTING.md) is the place to start if you want to help.

## Known limits

- Lock, sleep, docking, rotation and a real high contrast theme have not been fully tested. [STATUS.md](STATUS.md) lists what was tested and what was not.
- The own taskbar cannot pin or move icons yet, and shows no unread numbers.

## Documents

| File | Use it for |
|---|---|
| [STATUS.md](STATUS.md) | What is built, with test results |
| [ROADMAP.md](ROADMAP.md) | Engineering tickets and milestones |
| [FEATURE_PLAN.md](FEATURE_PLAN.md) | Each planned feature and its limits |
| [PRODUCT_SCOPE.md](PRODUCT_SCOPE.md) | What belongs in which version |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Projects, data flow and lifetime |
| [MULTI_MONITOR.md](MULTI_MONITOR.md) | Displays, scaling, placement and alert routing |
| [UX_SPEC.md](UX_SPEC.md) | States, keyboard use and design |
| [SETTINGS.md](SETTINGS.md) | The settings file |
| [INTEGRATIONS.md](INTEGRATIONS.md) | The local status protocol |
| [SECURITY.md](SECURITY.md) | Permissions, data and failure cases |
| [TEST_PLAN.md](TEST_PLAN.md) | Test cases and hardware checks |
| [REFERENCES.md](REFERENCES.md) | Sources used |

## License

[MIT](LICENSE). Parts by others are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Island is inspired by NotchPixel, but is an independent project with its own code, name and artwork.
