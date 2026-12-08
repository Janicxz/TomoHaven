# TomoHaven

An open-source personal dashboard with customizable widgets, activity profiles and companions that bring your desktop to life. This repository currently contains the **M1 preview**, not a stable release. See the [design proposal](docs/desktop-hub-design-v0.6.md) and [desktop validation checklist](docs/m0-windows-validation.md).

## Try a Windows build

Get the newest **Preview build** from [GitHub Releases](https://github.com/Janicxz/TomoHaven/releases). Choose the per-user installer or portable ZIP. Every green push to `main` publishes a preview with matching source, sample companions, and SHA-256 checksums. [Windows Actions runs](https://github.com/Janicxz/TomoHaven/actions/workflows/windows.yml) also keep the build and smoke-test reports (GitHub sign-in required). Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) if needed. Windows 11 x64 is the target; Windows 10 compatibility has not been evaluated. See [installation and Windows validation](docs/windows-packaging.md) and [versioning and releases](docs/versioning.md).

TomoHaven opens as a compact right-hand sidebar. Pick a theme, display, profile and layout on first launch. Dark **Cyberpunk** is preselected; **OLED Black**, **Midnight Blue**, **Amber Terminal**, light and Windows system colors are available too. The companion, clock and live system stats share one window. Use the **settings cog** for layout, appearance, profiles and companion setup, or pick **Utility only** to hide the companion. Drag the grip at the top to move the sidebar. Check **Always on top** next to the cog to keep the cards above other windows. The gaps between cards are transparent outside Windows high contrast. Calendar options live inside the calendar. **Ctrl+Shift+F12** or the tray icon shows or hides the sidebar. There is no account, cloud provider, Explorer integration, or experimental shell-layer mode in this preview.

Create or customize a character in **Companion Studio**, then save or share it as a `.tomo` package. See the [companion package and wizard guide](docs/minion-packages.md). Legacy `.minion` packs still import.

Click the companion for a fresh read of available CPU, RAM, GPU and dedicated VRAM. It calls out active high-use thresholds without waiting for a background alert, and respects your companion text and quiet settings.

## Build locally

With the .NET 10 SDK on Windows:

```powershell
dotnet publish src/TomoHaven/TomoHaven.csproj -c Release -r win-x64 --self-contained false -o artifacts/app
```

PRs and every push to `main` test the published executable, installer lifecycle, and sample packs before uploading a build. Artifacts expire after 30 days.
