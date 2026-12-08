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

See the [manifest schema](minion.schema.json). Anchors position the fitted image within the empty space on each axis (0 is left or top, 1 is right or bottom). Defaults are full fit, centered horizontally and aligned at the bottom. Weights default to 1; this build exposes them as package metadata for the upcoming routine engine, not as random playback. Version 1 accepts still poses without references between states. There are no frame timings, fallback cycles, executable fields, commands, sounds, or remote URLs to configure.

Export makes a flat ZIP with a `.minion` extension from the current validated snapshot. Keep the approved PNGs and optional manifest at the archive root; ZIP64, archive comments, nested directories, links and network locations are unsupported. Caps: 32 entries, 32 MiB compressed and expanded, 64 KiB for the manifest, 12 MiB and 8 MP per image, 4,096 pixels per side, and 16 MP total across resolved poses. The app reads entries without extracting them. Companion text can be muted on this PC; that setting is never imported or exported. Packages contain only artwork and data. Nothing is uploaded.
