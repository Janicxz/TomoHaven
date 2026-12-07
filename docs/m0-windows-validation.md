# Windows feasibility checks

The hosted build runs the packaged WPF entry point and verifies a real window open/hide/restore cycle, PNG decoding and oversized-header rejection, a rendered synthetic reaction, native counters, and exit. It does **not** substitute for validation against a real user desktop. Record the Windows edition/build, GPU, monitor layout/scales, and exact artifact commit for each run.

| Scenario | Expected | Physical result |
|---|---|---|
| Win+D, then restore | Ordinary dashboard is hidden with ordinary windows; tray/hotkey can restore it. | Pending |
| 100% primary and 150% secondary, including a monitor left of primary | Dashboard fills the selected work area; text is readable and WPF scales correctly. | Pending |
| Unplug/reconnect selected monitor | Fall back to the primary work area, then return to the selected device if Windows reports the same device name. | Pending |
| Already-registered hotkey | Report conflict and keep tray controls working. | Pending |
| Fullscreen foreground app | Dashboard never requests topmost status or focus when opening; verify for both borderless and exclusive fullscreen. | Pending |
| Exit while dashboard is hidden | Tray disappears, process ends and the hotkey can be registered again. | Pending |

Measure idle CPU and private bytes for five minutes with the stock pose and dashboard visible; repeat hidden. The proposed budgets are hypotheses, not benchmark results. With no other TomoHaven instance running:

```powershell
$p = Start-Process .\artifacts\app\TomoHaven.exe -PassThru
Start-Sleep -Seconds 10
$before = Get-Process -Id $p.Id
$clock = [Diagnostics.Stopwatch]::StartNew()
$private = 1..60 | ForEach-Object {
  Start-Sleep -Seconds 5
  (Get-Process -Id $p.Id).PrivateMemorySize64
}
$after = Get-Process -Id $p.Id
[pscustomobject]@{
  MeanCpuPercent = 100 * ($after.CPU - $before.CPU) / $clock.Elapsed.TotalSeconds / [Environment]::ProcessorCount
  MeanPrivateMiB = ($private | Measure-Object -Average).Average / 1MB
  PeakPrivateMiB = ($private | Measure-Object -Maximum).Maximum / 1MB
}
```

The display identifier is session-only for M0. Persistence is tracked in #3; Explorer layering and peek are tracked separately in #2. The CPU provider uses Windows system times and has not been validated on hosts spanning multiple processor groups.
