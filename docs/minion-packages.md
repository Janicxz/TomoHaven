# Minion packages

Open a folder or `.minion` archive in the dashboard's Companion card, or drop it on the card. The smallest package is a folder containing a single `idle.png`. Transparency is recommended but not required. The preview selector shows each resolved pose. To inspect a package's placement, change its scale and anchor in `minion.json` while the source stays open. Invalid edits leave the last valid preview visible. A new source or an unavailable watch does not automatically replace content on restart.

Recognized filenames: `idle.png`, `happy.png`, `curious.png`, `gaming.png`, `music.png`, `sleep.png`, `warning.png`, `mic-muted.png`, `read.png` and `peek.png`. Add variants such as `idle-2.png` and `sleep-3.png`. Unmapped PNGs with valid names are reported and omitted on export. State names in the manifest can map them explicitly.

```json
{
  "version": 1,
  "scale": 0.8,
  "anchorX": 0.5,
  "anchorY": 1,
  "poses": [
    { "file": "idle-2.png", "state": "idle", "weight": 3 },
    { "file": "nap.png", "state": "sleep" }
  ]
}
```

See the [manifest schema](minion.schema.json). Anchors position the fitted image within the empty space on each axis (0 is left or top, 1 is right or bottom). Defaults are full fit, centered horizontally and aligned at the bottom. Weights default to 1. The runtime uses them when picking variants, avoiding an immediate repeat where alternatives exist. Select a pose to pin it for inspection; uncheck **Hold selected pose** to return to automatic behavior. Version 1 accepts still poses without references between states. There are no frame timings, fallback cycles, executable fields, commands, sounds, or remote URLs to configure.

Export makes a flat ZIP with a `.minion` extension from the current validated snapshot. Keep the approved PNGs and optional manifest at the archive root; ZIP64, archive comments, nested directories, links and network locations are unsupported. Caps: 32 entries, 32 MiB compressed and expanded, 64 KiB for the manifest, 12 MiB and 8 MP per image, 4,096 pixels per side, and 16 MP total across resolved poses. The app reads entries without extracting them. Companion text can be muted on this PC; that setting is never imported or exported. Packages contain only artwork and data. Nothing is uploaded.

## Companion behavior

The Minion rotates through built-in activities according to local time and the active profile, and can nap after five minutes without input. Click and hover can interrupt with a short reaction. One-image packages still work; missing states fall back to idle. Test reaction and pointer responses are rate-limited. If you suspend Windows or hide the dashboard, old reactions aren't replayed.

Use **Companion behavior** to pause for this session, toggle pointer and visual reactions, turn on occasional idle chatter, reduce effects, or enable privacy mode. The **Hide companion text on this PC** switch disables all dialogue without disabling poses. Quiet hours default to 22:00–07:00 local time, and profiles can independently suppress text. Motion preferences honor the Windows animation setting. Preferences are local and not part of exported packs.

The runtime understands a persistent microphone-muted state, but the live Windows microphone provider is tracked separately in #7; this build doesn't read or change microphone state. Resource reactions are tracked in #20. User-authored routines, animations and dialogue packs aren't enabled by this release.
