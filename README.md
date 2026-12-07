# TomoHaven

An open-source personal dashboard with customizable widgets, activity profiles and companions that bring your desktop to life. This repository currently contains the **M0 feasibility prototype**, not the public MVP. See the [design proposal](docs/desktop-hub-design-v0.6.md) and [desktop validation checklist](docs/m0-windows-validation.md).

## Try a Windows build

Open [Windows build](https://github.com/Janicxz/TomoHaven/actions/workflows/windows.yml), choose a green run on `main`, and download its Windows x64 artifact (GitHub sign-in is required for Actions artifact downloads). The artifact contains a portable ZIP, a matching source ZIP, a SHA-256 manifest, and the smoke-test report. Extract the inner ZIP and run `TomoHaven.exe`. Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) if it is not already installed. Windows 11 x64 is the target; Windows 10 compatibility has not been evaluated.

The dashboard is borderless and stays below normal foreground windows. Pick a display, profile and template on first launch, or open [Layout settings](docs/dashboard-layout.md) to change them. Choose **Utility only** to hide the companion. Use **Ctrl+Shift+F12** or the tray icon to show or hide it. Open a local PNG or use the stock pose, and choose **Test reaction**. There is no account, cloud provider, Explorer integration, or shell-layer mode in M0.

## Build locally

With the .NET 10 SDK on Windows:

```powershell
dotnet publish src/TomoHaven/TomoHaven.csproj -c Release -r win-x64 --self-contained false -o artifacts/app
```

PRs and every push to `main` run the published executable's WPF smoke test before uploading a build. Artifacts expire after 30 days.
