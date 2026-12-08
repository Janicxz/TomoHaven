# Windows packaging and clean-machine checklist

Automated builds are unsigned **GitHub prereleases**, not stable releases. See the [versioning policy](versioning.md). The Actions artifact contains a Windows x64 installer, a portable app ZIP, source for the same commit, the two sample companions, smoke reports, and `SHA256SUMS.txt`. A GitHub sign-in is required to download from Actions; TomoHaven itself requires no account. Install the .NET 10 Desktop Runtime for Windows x64 separately. The app and samples work offline. Setup does not install dependencies, add an autostart entry, or contact a service.

## Installed or portable

- **Installer:** run `TomoHaven-Windows-Setup.exe`. It installs for the current user without elevation and creates a Start menu shortcut. Windows may show a SmartScreen warning because the CI preview is unsigned. Use the checksum manifest to verify the file source.
- **Portable:** extract the inner app ZIP to a writable folder and run `TomoHaven.exe`.
- **Upgrade:** exit TomoHaven from its tray menu, then run the new installer. It reuses the existing install location. Uninstall from Windows Installed apps; preferences remain in LocalAppData under TomoHaven.
- **Samples:** open `Stock-Cat.tomo` as a minimal starter, or `Sentient-Toaster.tomo` for two poses and optional replies. Open a pack under **Settings cog → Companion**, or drop it on the companion card. Companion Studio and settings remain local; no account or generated artwork provider is needed.

## Release verification

CI creates a predecessor fixture and then installs the current package over it. It verifies replacement at the existing path, per-user registration, the Start menu shortcut, two runs of the installed WPF executable, and uninstall cleanup. The same published app generates and reopens both sample archives. This is not a real-machine test of the tray, SmartScreen, or game play.

- [ ] On a clean Windows 11 PC, verify regular interactive setup, tray exit, restart using prior settings, upgrade and uninstall. Watch for orphaned windows and processes.
- [ ] Navigate onboarding, layout and theme settings, Companion Studio, and companion controls using Tab, Shift+Tab, Enter, Esc and underlined accelerators where present. Check the tray fallback for reserved hotkeys.
- [ ] Try different monitor scales and arrangements including a monitor left of the primary. Test Windows high contrast and reduced motion. Verify imported companions, text muting and media behavior while offline.
- [ ] Capture the pre-release idle CPU and private working set with the dashboard both visible and hidden, after warmup. Repeat the same mode, scene and settings in a game with TomoHaven off/on, compare frametime medians and 99th percentiles, and record device, driver, runtime, duration and raw measurements. Use the goals from the [design](desktop-hub-design-v0.6.md) rather than interpreting CI timings as real-PC measurements.
- [ ] Confirm the release license and distribution notices with the project owner. Review [third-party notices](third-party-notices.md). Do not publish a **stable** release until this and the real desktop checks are cleared.
