# Desktop Hub

**Product and technical design | v0.6 | 8 December 2026**  
**Status:** Proposal for review · Working title, not a cleared product name

**v0.6 merged proposal:** Retains v0.4's desktop hub vision and competitive research, adopts v0.5's native-first architecture, convention imports, high-resolution poses, slot layouts, hot reload and deterministic companion scheduler. Restores a small AI creation wizard, optional companions, CPU/RAM top processes, manual game launcher, local tasks and monitor brightness; retains automatic game discovery and cloud providers as staged expansion. Adds optional edge-perching and separates persistent conditions from transient reactions.

**Release vocabulary:** P0 = first functional public MVP (M1); P1 = initial public expansion (M2); P2 = integrations and advanced customization (M3); P3 = ecosystem/longer-term work (M4). M0 is a feasibility spike, not a feature-complete release. A priority is a delivery decision, not a deletion of product scope.

## 1. Product vision

A free, open-source Windows desktop hub that turns unused desktop space or a second monitor into an adaptable, personal information and control surface. Users arrange widgets, switch activity profiles, launch common actions and create a personalized animated companion (a “minion”) that responds to real events.

**Positioning:** Rainmeter-style customization, Stream Deck-style actions, and a desktop pet that users can make their own with AI. The product is useful without a minion, and a minion is useful without paid AI or an internet connection once imported.

**Public-facing pitch:** Your desktop, your rules, your little sidekick. Create your own companion, see what matters, and switch your desktop to fit your day.

Target users: everyday Windows users, gamers with a second display, remote workers, students, customization enthusiasts and people who enjoy virtual pets. Programming integrations are optional rather than the default identity.

Principles: no mandatory account, no subscription to the application, no mandatory telemetry, useful defaults, low resource use, accessible interaction, and a local-first architecture. An external provider may have its own fees or usage limits.

## 2. First-run experience and layout

The installer launches a simple wizard: choose a monitor, select a starter profile and layout template, and optionally create or adopt a minion. Users can skip all integrations and companions. A working clock, calendar and system overview should appear in under two minutes (proposed target, excluding time in external AI tools).

| Display mode | Delivery | Behaviour |
|---|---|---|
| Dashboard | P0 | Borderless, non-topmost dedicated full-screen or work-area-sized window on a chosen display. |
| Desktop | P1 after M0 spike | Transparent widgets below ordinary app windows, with graceful fallback to dashboard when shell layering cannot be maintained. |
| Overlay / window-edge peek | P1 after M0 spike | Opt-in floating minion or selected widget, anchored to a monitor edge or active window; never required for dashboard operation. |

Ship 3–4 adaptable grid templates (sidekick + columns, center stage, compact sidebar, utility-only). Settings allow widget assignment per slot, monitor selection, accent, opacity, font and widget scaling. The minion is a special optional widget, not a required stage. Templates can be populated entirely with utilities. Store normalized geometry/slot proportions and stable monitor identity, independent of display index. Provide keyboard-accessible slot selection and moving a minion between slots in edit mode; free drag/resize/snap canvas, duplicate widgets, undo/redo and arbitrary positioning are P2, not required in P0.

`layout.json` and `layout.schema.json` provide an advanced configuration path with per-profile overrides. Watch local files using `FileSystemWatcher`, debounce/coalesce changes, parse and validate off the UI thread, then atomically apply the last valid layout. Self-writes must not trigger reload loops. Bad edits retain the last-known-good state with a clear warning. Handle high DPI, monitor unplug/reconnect, Explorer restart and reset-layout recovery.

**Peek mode:** prototype `SetWinEventHook` for foreground/location changes with out-of-context callbacks, a message loop and clean unhooking [23]. Filter to the current eligible top-level window, debounce motion, ignore own windows and do not cover window controls. Use the actual visible window bounds and monitor work area. Hide for fullscreen games, secure desktop, excluded apps, minimized windows or unsupported conditions. Click-through mode cannot receive ordinary hover/click events: use a bounded, low-rate cursor-proximity check for optional peek animation, or toggle interactive hit testing via tray/hotkey. Never take focus from games. Dragging in peek mode detaches/repositions the minion or changes its anchor only in explicit interactive mode. If tracking is unreliable, use a fixed monitor-edge anchor. Do not promise stable shell integration until tested.

## 3. Activity profiles and actions

Profiles define widget layout, selected monitors, notification policy, hotkey/action mappings, and minion behaviour. Ship these editable presets:

| Profile | Suggested widgets | Quick actions |
|---|---|---|
| Everyday | Calendar, weather, inbox, tasks, minion, clock | Mail, browser, files, calculator |
| Gaming | Manual launcher (P1), installed-game discovery (P2), pinned/recent games, CPU/GPU/VRAM, top processes, minion, media | Launch game, replay capture, screenshot, mute mic, output device |
| Work / Study | Agenda, inbox, tasks, timer, notes | Documents, meeting app, focus timer, quiet mode |
| Programmer | System load, timer, optional repository widget | Editor, terminal, browser, project shortcuts |
| Relax | Weather, media, ambient minion, clock | Music, volume, night light, entertainment |

Switch manually from the tray, widget or global hotkey (P0); schedules and application-triggered rules follow in P1/P2. Profiles may optionally apply explicitly configured brightness and audio presets (P1); restore the prior value only if it has not been changed manually since the profile applied it. Manual override takes precedence until explicitly released; debounce automatic switches, remember the previous profile, and offer a game-safe policy. Profiles can share widgets or override settings. Do not silently run actions when switching profiles unless configured. Imported packs never acquire action permissions.

Actions: open a program/file/folder/URL, invoke a registered global hotkey, toggle widgets, switch profiles, control media or audio devices where supported, start a timer, or trigger a minion reaction. Allow ordered action sequences with error reporting in a later release. Optional explicit script execution must show the exact command and require user approval; never grant imported packages shell execution by default. Display shortcut conflicts and offer remapping. Confirm destructive or privileged actions; never silently terminate a process.

## 4. Built-in widgets and priorities

All built-ins use shared provider interfaces and emit typed local events. A disabled widget does not keep its own poller running; the event engine can explicitly subscribe to a needed shared provider even without a visible tile.

| Widget | Required behaviour | Priority |
|---|---|---|
| Clock and calendar | Month/agenda, ISO week numbers, Monday-first option, locale/time zone, today highlight | P0 |
| System overview | Aggregate CPU/RAM/GPU/VRAM where measurable, compact history, unavailable indicators | P0 |
| Mini Task Manager | Top CPU and RAM consumers, sort, refresh, open Task Manager; advanced GPU/VRAM process ranking and app grouping later | P0 basic / P2 advanced |
| Quick actions | Buttons, profile-specific shortcuts, global hotkey conflicts; application and URL launching | P0 |
| Minion | Optional companion, AI wizard, imports, daily routines, weighted activity variants, optional text, mouse reactions, event rules | P0 |
| Media & audio | Windows media sessions, playback controls, mic mute and output switching where supported | P0; per-app mixer/beat analysis P2 |
| Timer | Countdown and focus timer | P0 |
| Local tasks and notes | Checklists, due dates, pins, reminders, quick capture and calendar agenda; no account | P1 |
| Game launcher | Manual entries, search, recent launches, pinned favorites | P1 |
| Display controls | Per-monitor hardware brightness, linked sliders, profile presets, hotkeys | P1 |
| Weather | Conditions/forecast, feels-like, location, units, stale/offline label | P1 |
| Local event pipe | Per-user ACL-protected CLI/named pipe for external integrations | P1 |
| Game discovery | Steam/Epic installed-library adapters and observed external launches, then GOG/Xbox/others or Playnite | P2 |
| Calendar sync | Read-only Google Calendar and Outlook/Microsoft 365; multiple accounts | P2 |
| Unified inbox | Counts, sender, subject, received time, open in provider; hide previews | P2 |
| Task synchronization | Google Tasks and Microsoft To Do; Keep reminders via Tasks; provider capability labels | P2 |
| Extended sensors / network | Temperatures, disk/network stats, connectivity and optional per-app audio | P1/P2 |
| Additional widgets | Photo frame, RSS, device battery, file shelf, clipboard, activity routines and universal search | P2/P3 |
| Third-party widgets | Sandboxed web widgets, optional community catalog and AI-assisted widget creation | P3 |

The calendar uses ISO 8601 week-year calculations, including December/January boundaries and week 53. Finnish holidays and name days are optional localization modules; verify redistribution rights for name-day datasets. Support all-day and multi-day events, daylight-saving changes, month navigation, color-coded calendars and an agenda. Add local reminders before cloud event editing.

### Tasks and notes

A configurable task widget supports Today, Upcoming, All, and individual lists (e.g. shopping, chores, work). Users can add, edit, check off, reorder and archive tasks directly, choose a default list per profile, display progress, and link due tasks to the calendar agenda. A global quick-add hotkey opens a small capture dialog without switching applications. Local sticky notes and checklists work without an account or network. Local tasks can carry a due date, optional timed reminder, priority and simple recurring schedule; repeated reminders respect quiet hours. Store durable task/list records locally (SQLite is a candidate), with stable IDs, backups and JSON export/import. No task content is included in layout exports by default.

Optional providers: Google Tasks, Microsoft To Do, and a Google Keep shortcut. Show source/account badges, sync state, and provider-specific capabilities; allow local and remote lists side by side or a combined Today view. A remote-backed task belongs to one provider; do not silently replicate it into other services. Start with read-only synchronization, then add opt-in two-way create/edit/complete operations with a durable offline mutation queue, retry/backoff, conflict resolution, deletion confirmation and duplicate prevention. Do not silently drop unsupported fields or overwrite external changes. Local-only metadata stays separate from synchronized fields. Provider credentials remain in the native integration service.

Google Keep's official API targets enterprise use and is not a suitable general consumer-account note sync foundation [16]. Keep reminders are available in Google Tasks [17], but Keep notes and checklist contents are not thereby synchronized. Offer a link to Keep and investigate authorized enterprise integration separately, without scraping or unofficial credential-based APIs. Google Tasks supports OAuth task/list operations [18]; its API does not expose a writable time-of-day in the due field, so local timed reminders must be labeled local-only, and recurring behavior must be capability-tested. Microsoft To Do supports delegated personal-account task access via Microsoft Graph [19]. Request task permissions separately from email/calendar permissions.

Minion events: `task.due_soon`, `task.overdue`, `task.completed`, `task.list_completed`. Default reactions use counts or generic messages, never private task titles; provide quiet-hours, cooldown and opt-out controls. Example: the minion celebrates when a shopping list is finished or gently reminds the user about a chore. Avoid guilt-based reminders or gamification that penalizes incomplete tasks.

### Unified game launcher

Gaming profile includes a compact launcher widget with Pinned, Recently played and All installed views. Pinned games remain above recents and can be reordered, unpinned or added from searchable library results. Search matches title and storefront; offer a configurable number of recent games, optional cover/icon or compact list view, storefront badges and running status. The same game appears only once per view; keep separate storefront installations distinguishable rather than merging ambiguous titles. A global quick-launch hotkey can open the same search. Persist pins and history locally across restarts; support per-profile favorites and a clear-history action.

P2 discovers installed Steam and Epic Games titles without requiring account login, using read-only local launcher metadata. Steam discovery follows libraryfolders.vdf and appmanifest files across drives; Epic discovery reads local .item manifests. These formats are implementation details, not stable vendor API contracts; isolate parsers, tolerate missing or malformed data, exclude incomplete installs and non-game entries where reliably identifiable, and test fixtures [22]. Refresh on demand and periodically, with bounded/debounced file notifications. Preserve pins when a game is removed or a drive disconnects, mark unavailable, and offer rescan or removal. P1 manual shortcuts support standalone games and other launchers. Pinned games and search work before discovery exists; record a launch request separately from confirmed process start, and label recents as recently launched from the hub if external observation is not available. Launch through validated storefront-specific URI or client action (or an explicitly user-selected executable), leaving sign-in, DRM, installation, updates and cloud saves to the original client. Never execute arbitrary commands supplied by imported metadata. No elevated privileges or broad disk scanning by default.

Recents record successful observed game starts where possible, not merely button clicks. Track known game processes using conservative matching and optional process observation; support launches outside the hub when detectable. Do not equate launcher or updater processes with game sessions. Display unknown state when identification fails; first-run historical import is optional and source-dependent, never fabricate play history. Local history can later support session duration and last-played timestamps. Optional GOG, Xbox, EA, Ubisoft and Battle.net adapters follow compatibility testing; investigate Playnite integration before rebuilding broad coverage. Owned-but-uninstalled titles, game purchasing, patching and cloud-save management are outside the launcher scope.

Events: `game.launch_requested`, `game.started`, `game.exited`, `game.pinned`. Optional rules switch to Gaming on observed start and restore the previous profile after the last tracked game exits, respecting manual override and debounce. A minion can cheer at launch or welcome the user back; these are local, opt-in and suppressible during play. Do not show game names in notifications or external event payloads when privacy settings disallow it.

Mini Task Manager is deliberately not a replacement for Windows Task Manager. Present CPU usage based on elapsed time and logical processor count, and label RAM measurement consistently (e.g. private working set). P0 lists individual processes (CPU and clearly labelled working set or private memory), with a top-five/top-ten selector and an Open Task Manager shortcut. Sample CPU deltas over actual elapsed time and logical processor count, handle PID reuse, exited or inaccessible processes and dispose handles. Group multi-process apps and expose expansion in P2 if needed. For GPU and dedicated video memory use Windows performance counters or ETW after a compatibility spike, account for multiple adapters, and show unavailable rather than false zero. Avoid summing GPU-engine percentages incorrectly. Sensor access varies by hardware and permission; do not require administrator rights for basic operation. Add process termination only after explicit confirmation and protected-process handling, if ever.

### Display brightness and profiles (P1)

Use a native `DisplayManager` provider for physical brightness via Windows monitor configuration APIs (`GetPhysicalMonitorsFromHMONITOR`, capability query, `GetMonitorBrightness`, `SetMonitorBrightness`; release handles) [24]. DDC/CI support varies by display, connection and firmware; probe and show unavailable rather than a fake working slider. Evaluate WMI for supported internal laptop panels. Normalize the actual min/max range to 0–100%, debounce slider writes, perform I/O off the UI thread, serialize commands per monitor and report failures. No polling/writes at animation frequency. Re-enumerate on topology changes.

Offer per-monitor and linked sliders, optional day/night or Gaming presets, global brightness actions, and explicit profile application/restoration. Do not overwrite manual changes or restore a stale value after reconnect. Offer a reset/recovery action. Never turn off all displays automatically; contrast, input switching, power controls and scheduled dimming are later opt-in capabilities. Test unsupported DDC/CI, disabled monitor settings, dock/disconnect and readback mismatch. PowerToys Power Display and Twinkle Tray are specialist comparators [25].

## 5. Signature feature: AI-assisted Minion Studio

The studio is a creation tool, not a mandatory chatbot. A minion can be a pet, fantasy creature, robot, anime character, original mascot, or a stylized version of a user-supplied image. Users who prefer a professional desktop may disable companions entirely.

### 5.1 Creation wizard (P0, deliberately lightweight)

1. Choose a name, art style, description, optional reference image and personality. Skip to a stock companion or existing artwork at any time.
2. **Create with AI:** build a provider-neutral prompt, copy it and optionally open ChatGPT or another image generator. The user manually chooses what to upload and imports the resulting file. No scraping, account-token sharing, or automatic use of a ChatGPT subscription as API access.
3. Import one transparent PNG as `idle.png` (or convert supported formats using an explicit decoder). Show live preview, fit/crop, scale, baseline/anchor adjustment and background warning. A single pose is sufficient to finish. Do not require background matting, grid slicing or animation editing in P0.
4. Add optional poses independently with an image reference prompt for each; map through filename conventions or a state dropdown. Preview idle, sleep, happy, curious, gaming, warning and other available states. Missing poses use a safe fallback.
5. Choose a starter routine and personality, set speech on/off/frequency, edit text lines and select simple event/pointer mappings. Offer a second AI prompt for a schema-valid manifest/dialogue pack. Advanced weights, cooldowns and timing can be edited in JSON initially; a full visual timeline, grid editor and advanced rule editor are P2. A small synthetic event preview is P0.
6. Export a portable `.minion` ZIP containing versioned data, art and optional manifest. Local privacy, account details and mute overrides are excluded by default.

### 5.2 AI art and data format

**Default display stage:** 400×600 logical pixels (2:3), resizable with monitor DPI. This is not a mandatory source image resolution. Support higher-resolution input with bounded decoded dimensions, cache/resample to the needed render size, retain originals within package limits. Fifteen decoded 400×600 RGBA images alone occupy about 14.4 MB (13.7 MiB), excluding textures and decoder overhead; load on demand.

Three levels: single still pose with optional procedural breathing/sway; multiple independent poses and crossfades; optional PNG frame sequences with bounded timings. PNG is the baseline; WebP/GIF playback requires explicit decoder/animation support and compatibility tests (P2). Sprite sheets can be imported through a later optional slicer; individual poses are preferred for art fidelity. No mandatory animation or perfect AI consistency.

Example hero prompt: “Create one full-body vertical 2:3 illustration of [description], in [style]. Transparent background if supported, clear silhouette, complete feet and hands inside the canvas, no text, scenery, borders or cast shadows. Neutral idle pose with consistent costume, proportions and colors.”

Example follow-up prompt: “Using the supplied hero image as a visual reference, preserve character identity, costume, palette, scale and baseline. Create ONE full-body [sleep/gaming/warning/etc.] pose, same 2:3 framing and transparent background. Do not add text or change the character design.”

Prompt outputs may have inconsistent proportions or opaque backgrounds; show preview and permit regenerate/import of individual replacements. Optional local background removal is P2/P3. Provide a prompt that includes the shipped `minion.schema.json` and asks for data-only JSON with existing state IDs and no scripts. Validate it before import.

**Convention-first imports:** accept a folder or `.minion` ZIP via drag/drop, including packages from `%LOCALAPPDATA%/DesktopHub/minions/`. Recognize `idle.png` (required minimum), `idle-2.png`, `happy.png`, `curious.png`, `gaming.png`, `music.png`, `sleep.png`, `warning.png`, `mic-muted.png`, `read.png`, `peek.png` and numbered variants. Unknown filenames are ignored with diagnostics until explicitly mapped. Default weights equal; optional `minion.json` overrides mappings, anchors, routines, dialogue, interactions and rules. Hot-reload manifest and assets with validation and atomic last-known-good replacement. A single `idle.png` must remain a fully usable minion. Packages are data-only.

### 5.3 Behaviour model

The minion is a small autonomous desktop character, not just a notification avatar. Its activity continues when no external events arrive. Every companion has a configurable personality expressed through routines, animation choices, optional text, and interactions. All core behaviour works offline; an AI subscription, account or model is not needed at runtime.

Use a layered state machine: a baseline activity selected from the current routine, temporary reactions to events or pointer interactions, and user overrides. States may include idle, sleep, happy, curious, working, gaming, music, mail, reminder, warning, offline and relax. Character authors can define additional states with stable IDs. A robot can recharge instead of sleeping; a cat can nap during the day. Do not require human activities or an exhaustive asset library.

#### 5.3.1 Daily routines and spontaneous activity (P0)

| Context | Illustrative activity |
|---|---|
| Morning | Wake, stretch, drink coffee |
| Afternoon | Read, wander, play with an object |
| Gaming profile | Play a handheld console or watch the game |
| Music playing | Listen or dance |
| Evening | Relax or watch something |
| Late night | Yawn, change to a sleeping pose |
| System idle | Nap or recharge |
| User returns | Wake and optionally greet |

A routine contains local-time windows, applicable profiles, optional idle/activity conditions, and weighted activity pools. Provide editable starter defaults and an option to disable schedules entirely. P0 supports starter selection and JSON overrides; a visual timeline editor is P2. Windows may span midnight; use local wall time for schedule selection and monotonic elapsed time for durations and cooldowns. Reevaluate after profile change, system resume, time-zone change or crossing a schedule boundary. Do not replay all missed activities after sleep. Resolve overlapping windows by explicit priority and a stable tie-break; fall back to a general idle pool when no routine matches. User-pinned activities and manual pause override routine selection.

Example default idle pool (relative weights, normalized among currently eligible entries):

| Activity | Weight | Example dwell time |
|---|---:|---|
| Relax | 35 | 30–90 s |
| Read | 25 | 30–120 s |
| Look around | 20 | 5–15 s |
| Drink coffee | 15 | 10–30 s |
| Rare special animation | 5 | 5–15 s |

Select at activity boundaries, not on every rendering frame. Each entry supports minimum/maximum duration, weight, cooldown, optional time/profile restrictions and a no-immediate-repeat preference. If multiple animations exist for a state, select a weighted variant with its own cooldown; avoid immediate repeats when alternatives exist. Rare activities may have longer cooldowns. Missing assets are excluded from selection or mapped to a safe fallback; a one-image character must remain usable. Use an injectable clock and seeded random source in tests; normal use can vary naturally across sessions. Optional wandering, multi-minion interaction and scene decoration are later extensions, not MVP requirements.

#### 5.3.2 Dialogue and speech controls (P0)

Companions can show short text bubbles spontaneously, in response to a click, at routine transitions, or on external events. The user can author lines, select a bundled personality or import an AI-generated data-only dialogue pack. Every line is editable; support weighted alternatives, contextual tags, per-line cooldowns, optional variables from an allowlist, and a fallback when a variable is unavailable. Render as plain text, never executable markup.

Example Shodan lines: idle: “I am observing your questionable workflow.”; task completed: “A rare victory for organic life.”; click: “Yes? I was busy doing absolutely nothing.”; bedtime: “Even superior intelligences require downtime.”

Provide a global dialogue-off switch, per-minion and per-profile overrides, speech-frequency presets (off, rare, normal, frequent), bubble duration/size, quiet hours, and separate controls for spontaneous and event dialogue. Explicit disable always wins. The companion must continue to animate and react silently when text is off. Quiet hours and gaming/streaming privacy can suppress speech independently of animation. Avoid stacked bubbles: one active bubble per minion, bounded pending messages, stale-message expiry and a shared rate limit. Dismiss on click if configured. Optional text-to-speech or sounds may be added later with independent opt-in, mute and volume controls; text is sufficient for MVP.

Private mail subjects, task titles, calendar names, screenshots and process details are never inserted into default dialogue. Any optional contextual data requires explicit permission and respects profile privacy. Keep dialogue local by default. AI-generated text is imported, reviewed and stored locally, not requested at every reaction.

#### 5.3.3 Mouse interactions and positioning (P0)

| Interaction | Default or configurable behaviour |
|---|---|
| Single click | Look toward user, greet or play a short reaction |
| Double click | Special animation or configured benign reaction |
| Right click | Companion context menu: settings, pause, hide, dialogue toggle, click-through |
| Hover / pointer exit | Brief curiosity reaction, then return to baseline |
| Repeated clicks | Optional progressively different reactions, e.g. surprise then annoyance |
| Drag | P0 edit-mode slot reassignment; P1 peek detach/reposition; optional picked-up pose |
| Drop | Settle at new slot/anchor, play optional landing pose |
| No interaction | Resume scheduled or randomized activity |

Allow users to edit or disable each reaction, including repeated-click behaviour. Distinguish single from double click and dragging using Windows timing/distance thresholds; do not emit both click reactions for one double-click unless configured. Debounce hover events and bound repeated-click counters; reset after inactivity. Dragging must not trigger clicks or move a locked widget. Persist the selected slot or, for P1 peek, its valid monitor-edge anchor. Free desktop placement is P2. In desktop mode use hit testing so transparent space does not unnecessarily capture input; provide click-through mode and a tray/hotkey escape from it. Avoid stealing keyboard focus or intercepting game input. Overlay mode is opt-in. Keyboard-accessible settings and an explicit interact action provide alternatives to mouse-only controls. Do not allow imported character packages to invoke arbitrary native actions.

#### 5.3.4 Event arbitration and animation lifecycle (P0)

| Event | Example reaction |
|---|---|
| Mail received | Carries an envelope; no private content by default |
| Appointment due soon | Points at calendar, optional reminder |
| Gaming profile starts | Holds controller |
| CPU/GPU threshold exceeded | Looks concerned; warning with metric if permitted |
| Music starts | Dances or listens |
| Weather forecast changes | Uses umbrella or warm clothing if available |
| No interaction for a while | Sleeps or reads |
| Task due or completed | Gentle reminder or celebration, respecting privacy and quiet hours |
| External app emits event | Plays a mapped animation, e.g. clip saved |

Arbitration: user pause/hide and privacy restrictions first; active drag/manual interaction next; high-priority reminder or warning; ordinary event reaction; persistent context; routine/idle activity. Store current conditions (profile, mic mute, media playback, sustained high load) separately from transient events (click, task completion, timer). Apply explicit enter/exit updates, context priorities and deterministic tie-breaks. On completion, interruption, resume or context change, recompute the eligible baseline from current conditions, then current routine; never restore a stale pose. A persistent mute badge may coexist with a warning animation. Warnings must not rely on minion dialogue alone. Priorities are configurable within safe bounds. Coalesce identical bursts, apply threshold hysteresis, cooldowns and maximum reaction duration, and drop expired queued events. A higher-priority permitted reaction can interrupt a lower-priority one; when it finishes, reevaluate the current routine and resume an eligible baseline activity rather than replaying an obsolete state. A persistent condition should not retrigger on every telemetry sample. User interaction cannot bypass privacy or globally disabled dialogue. The companion is not a replacement for important OS or calendar notifications.

Support static poses and bounded PNG frame sequences; optionally add other animated image formats at P2. Keep a consistent anchor between poses; use explicit transitions when assets exist and a simple cut otherwise. Animation loops have bounded FPS, independent activity durations and cancellation on state change. Reduce motion or pause rendering when hidden, idle or gaming according to user settings; timers must not create event floods after resuming. Limit active decoded assets and release unused images. A static pose remains available for accessibility and low-power mode.

#### 5.3.5 Behaviour configuration and testing

P0 Settings exposes name, appearance, scale, basic pose mapping, starter routines, editable dialogue lines, frequency, quiet hours, speech disable, click reaction presets and preview buttons. A synthetic event preview can fire a click, profile switch, high load or timer event without reading personal information or performing actions. Advanced routines, priorities, variants and custom rules use the documented schema and AI-assisted JSON prompt; a full GUI with timeline, weights, cooldown sliders and visual rule builder is P2. Ship a complete offline sample pack and a single-image sample. Reset/export/import and invalid-state diagnostics are required.

Optional future AI dialogue can use explicit user-provided API keys or a local model. It must be off by default, display cost and privacy implications, and never automatically send emails, calendar titles, process lists or screenshots to a model. ChatGPT app subscriptions and API billing are separate [11].

### 5.4 Proposed minion package contract

```json
{
  "schemaVersion": 2,
  "id": "example.shodan",
  "name": "Shodan",
  "author": "Local creator",
  "license": "User-owned assets; redistribution not granted",
  "anchor": {
    "x": 0.5,
    "y": 1.0
  },
  "states": {
    "idle": {
      "variants": [
        {
          "file": "assets/idle.png",
          "weight": 3
        },
        {
          "file": "assets/idle-alt.png",
          "weight": 1
        }
      ],
      "loop": true
    },
    "read": {
      "file": "assets/read.png",
      "fallback": "idle"
    },
    "happy": {
      "file": "assets/happy.png",
      "durationMs": 2200
    },
    "sleep": {
      "file": "assets/sleep.png",
      "fallback": "idle"
    },
    "curious": {
      "file": "assets/curious.png",
      "durationMs": 1800
    },
    "warning": {
      "file": "assets/warning.png",
      "fallback": "idle",
      "durationMs": 4000
    },
    "gaming": {
      "file": "assets/gaming.png",
      "fallback": "idle"
    },
    "mic_muted": {
      "file": "assets/mic-muted.png",
      "fallback": "idle"
    },
    "peek": {
      "file": "assets/peek.png",
      "fallback": "idle"
    }
  },
  "routines": [
    {
      "id": "night",
      "priority": 10,
      "startLocal": "23:00",
      "endLocal": "07:00",
      "activities": [
        {
          "state": "sleep",
          "weight": 1,
          "durationSec": [
            60,
            180
          ]
        }
      ]
    },
    {
      "id": "default",
      "priority": 0,
      "activities": [
        {
          "state": "idle",
          "weight": 3,
          "durationSec": [
            30,
            90
          ]
        },
        {
          "state": "read",
          "weight": 1,
          "durationSec": [
            30,
            120
          ]
        }
      ]
    }
  ],
  "dialoguePools": {
    "greeting": [
      {
        "text": "Yes?",
        "weight": 2
      },
      {
        "text": "I was busy doing nothing.",
        "weight": 1
      }
    ],
    "mail": [
      {
        "text": "You have mail.",
        "weight": 1
      }
    ],
    "high_load": [
      {
        "text": "Your fans are working overtime.",
        "weight": 1
      }
    ]
  },
  "interactions": [
    {
      "event": "pointer.click",
      "state": "curious",
      "dialoguePool": "greeting",
      "cooldownMs": 3000
    }
  ],
  "rules": [
    {
      "event": "mail.received",
      "state": "happy",
      "priority": 20,
      "cooldownMs": 60000,
      "dialoguePool": "mail"
    },
    {
      "event": "system.high_load",
      "state": "warning",
      "priority": 30,
      "cooldownMs": 60000,
      "dialoguePool": "high_load"
    }
  ],
  "$schema": "./minion.schema.json",
  "canvas": {
    "width": 400,
    "height": 600
  },
  "contexts": [
    {
      "condition": "profile.gaming",
      "state": "gaming",
      "priority": 10
    },
    {
      "condition": "comms.mic_muted",
      "state": "mic_muted",
      "priority": 15
    }
  ]
}
```

This is illustrative, not a frozen schema. The `contexts` field represents persistent boolean conditions; event rules are transient. Every reference must resolve to a declared state; unknown state references are validation errors in explicit manifests. A declared non-idle state with a missing optional asset follows its fallback chain or implicit `idle`; missing required idle art rejects the pack. In convention mode omit absent states and resolve unavailable standard reactions to idle. Never let a hot reload remove the running last-known-good instance. Define version migration from the earlier proposed single-file state format; keep global/per-instance dialogue, quiet hours and permissions outside packages. Validate types, IDs, state references, fallback cycles, weights, durations, time windows, paths, decoded image dimensions, frame counts, package size and schema versions; reject path traversal, symlinks, archive bombs, unexpected executables and unknown privileged actions. Bound dialogue length, pool counts, timers and event queues. Include asset provenance and optional attribution metadata. The user can test reactions with synthetic events before enabling real data sources. Imported packs remain declarative and cannot execute code or change system settings.

## 6. Technical architecture

Recommended starting point: C#/.NET 10 LTS, WPF, MVVM and x64 Windows 11; assess Windows 10 compatibility separately instead of promising it. This is a proposed choice, not a hard requirement. A single tray-hosted process is enough for the native MVP. Use interfaces around Windows-specific providers and do not introduce a background service unless needed.

| Module | Responsibility |
|---|---|
| DesktopHost | Tray lifecycle, windows, monitor/DPI discovery, z-order, edit mode |
| LayoutEngine | Template slots, widget registry, profiles, themes, schema validation, hot reload; future free positioning |
| WidgetRuntime | Native views, scheduler, visibility, refresh and isolation |
| Telemetry | Shared sampling, hardware/process providers, rolling history |
| EventBus / Rules | Typed events, conditions, debounce, cooldown, action routing |
| MinionRuntime | Animation renderer, activity scheduler, weighted random selection, event arbitration, dialogue, pointer interaction, importer/editor and simulation |
| Integrations | Calendar, mail, weather, media and optional external adapters |
| GameLibrary | Read-only discovery adapters, normalized installed catalog, pins, launch actions and recent history |
| DisplayManager | DDC/CI/WMI capability probe, asynchronous hardware brightness and profile restoration (P1) |
| Actions | Hotkey registration, trusted OS actions, consent and audit |
| Storage | Versioned JSON layouts, cache, secrets abstraction, migrations |
| Settings | Onboarding, accounts, privacy, troubleshooting, accessibility |

Native WPF for low-cost widgets and pose rendering. Use one shared sampler per provider, adaptive refresh, cached/frozen images and bounded animation timers. WinEvent tracking and DDC/CI are isolated adapters, not dependencies of the companion scheduler. Use WPF native image sequences initially; no browser or background service needed for P0. Later evaluate WebView2 for optional custom HTML/CSS/JS widgets: WPF transparency and native child-window composition can be problematic, so test before committing; consider a composition controller or separate host. Avoid a WebView per simple widget. Never expose raw native bridge access to arbitrary webpages; restrict origins, navigation, permissions and messages. Arbitrary JS widgets are a separate trust boundary, unlike data-only minion packs.

Window integration: `SetWindowPos(HWND_BOTTOM)` can place a top-level window at the bottom but does not permanently pin it [12]. Use borderless dashboard mode first. Prototype bottom-most and desktop icon layering, click-through and focus behaviour with Win+D, taskbar, Explorer restarts, virtual desktops and multi-monitor DPI. Do not continually hammer z-order. Explorer `WorkerW` techniques are not a stable public wallpaper contract; keep them optional, with graceful fallback. Do not use global keyboard hooks when registered hotkeys suffice.

Events use a versioned envelope: type, UTC timestamp, source, correlation ID and bounded typed payload. A rule engine accepts declarative conditions (threshold, time window, current profile) and allowed actions. Apply hysteresis and sampling for noisy signals. Local app integration can use per-user ACL-protected named pipes with a versioned protocol and rate limits; do not bind an unauthenticated control endpoint to the network. JVT/SharpCap integrations are examples, not dependencies.

Persistence: `%LOCALAPPDATA%/DesktopHub` for cache and logs, per-user settings in an appropriate app-data folder. Atomic JSON writes and schema migrations; retain backup of last valid layout and minion manifest; debounce hot reloads and keep last valid state on invalid input. SQLite optional for long-lived metric/event histories. Profile exports exclude secrets, mail, calendar caches and private notes by default. Store OAuth credentials using Windows-protected storage and use provider SDKs where possible.

## 7. Internet services and privacy

Google Calendar/Gmail: provider adapter using installed-app OAuth with system browser and PKCE where supported, least-privilege delegated scopes. Calendar read-only first; inbox count and metadata only initially. Gmail metadata/read scopes can be restricted and may require verification before general release; do not bypass by requesting broad IMAP access [13]. Developer test-account support is not the same as production approval. Make the public Gmail feature contingent on compliance, privacy policy and provider approval.

Outlook/Microsoft 365: Microsoft Graph delegated OAuth (MSAL); start with basic mail/calendar permissions where sufficient [14]. Support personal and work/school accounts where allowed. Enterprise administrators may block consent. Show connection state, last sync, reconnect and disconnect. Initially deep-link to messages/events in the original provider; editing and sending are out of MVP.

Weather: provider abstraction with user-entered city or coordinates, configurable refresh (e.g. 15–30 minutes), attribution and cached forecasts. Open-Meteo is a candidate; its free hosted endpoint has non-commercial usage limits and commercial service terms differ from data licensing [15]. Confirm terms before distribution. No exact location required.

Privacy: no telemetry by default, no secret keys or tokens inside widget packages, redact logs, hide mail subjects and event names in gaming/streaming profile, disable private data in minion events by default, clear caches on disconnect. Imported widgets cannot access private integrations without explicit permissions. Handle offline, timeout, token expiration and rate limits with stale labels and exponential backoff; local features remain functional.

## 8. Competitive landscape

Research snapshot carried forward from v0.4 (7 December 2026); v0.5 comparator additions are marked for verification. This merge does not independently re-test or re-verify the older competitor claims. Comparison based on public product documentation and repositories, not hands-on testing. A capability not advertised is not proof of absence. Pricing/licensing and feature sets can change.

| Product | Evidence of overlap | Opportunity / caveat |
|---|---|---|
| Themia [1] | Native Windows widgets, email/calendar, transparent layouts, keyboard shortcuts | Direct competitor; Elastic License 2.0 source-available rather than OSI open source. Does not establish that our minion/profile combination is unique. |
| Delta Widgets [2] | Open-source visual widget builder, dynamic data, custom web content, optional BYOK AI widget assistant | Strongest open-source overlap. Do not market AI widget generation as novel. Focus on simpler everyday presets and companion creation/import. |
| Monitor Flows [3] | Second-monitor dashboards, customizable widgets, multi-monitor workspaces | Strong dashboard alternative; free/paid plans. Differentiate by local-first open source and companion event workflow. |
| Rainmeter [4] | Open-source desktop skins, monitoring and customization | Mature ecosystem; competing on skin quantity is unrealistic. Focus on first-run usability and activity profiles. |
| Lively Wallpaper [5] | Open-source animated desktop backgrounds | Complementary; users can keep their existing wallpaper engine. Avoid full wallpaper playback scope initially. |
| DeskSprite [6] | AI-generated personal desktop pets from reference photos and interactive animations | Direct challenge to personalization claims. Differentiate by bring-your-own-generator prompts, editable event rules and dashboard integration. |
| OpenPet [7] | Local-first extensible Windows pets, deterministic behaviours | Direct overlap with the companion runtime. Consider interoperable formats if licenses permit. |
| desktop-pet [8] | AI-generated personal sprite sheets and state-based desktop companion | AI sprite creation is already demonstrated by other projects. Our importer/editor and ordinary user workflows must be better. |
| deskq [9] | Sprite-driven Windows pet, scripted state machine, local agent event API and optional model chat | Strong technical overlap. Visual configuration and integration with profiles/widgets are the intended distinction. |
| Desktop Mate (v0.5 comparator; verify licensing/import limitations) | Window-perching animated companions | Benchmark window-edge experience; avoid unsupported claims about demand or custom imports. |
| VPet-Simulator (v0.5 comparator; verify current feature/license details) | Desktop companion / pet simulation | Compare routine depth and customization. |
| Twinkle Tray / PowerToys Power Display [25] | Hardware brightness and monitor controls | Complementary; reuse proven interaction patterns and avoid recreating every monitor setting. |
| Stream Deck [10] | Actions, profiles, shortcuts, integration ecosystem | Complementary control surface; prioritize software-only profiles and ordinary PC users. |
| Playnite [20] | Open-source unified PC game library, installed and owned games, launcher integrations | Strong specialist alternative; consider interoperability rather than replicating the entire library manager. |
| GOG GALAXY [21] | Unified games, launcher and saved favorites/views | Game launching is established; differentiate through compact dashboard/profile integration. |

**Market conclusion:** This is a crowded adjacent market. No verified claim of being the first AI-personalized desktop companion or the first AI widget engine is warranted. The strongest product hypothesis is that users want one free, approachable home for daily information and actions, made personal through a companion they create and teach to react. Validate it through prototypes and actual competitor trials before committing to a large engine. Evaluate existing open-source projects for reusable components and license compatibility; do not copy source-available code without permission.

**Launch demonstration:** show a stock desktop, create a custom companion with a copied prompt, import a single portrait and optionally add poses, then switch from Everyday to Gaming. Demonstrate a real calendar reminder, mail event (synthetic if accounts are not connected) and high-load reaction. The demo should convey the whole value proposition within a minute. Invite users to share minion packages or short videos of their layouts. A community gallery can come later; no centralized account system is needed for launch.

## 9. Development milestones and acceptance criteria

| Phase | Deliverable | Exit criteria |
|---|---|---|
| M0 / feasibility | WPF dashboard, monitor selection, hotkey, native telemetry, one-image pose loader, shell/peek spike | Document Win+D, mixed DPI, reconnect, fullscreen handling, CPU/memory baseline and safe fallback. One synthetic event triggers a companion. |
| M1 / first public MVP (P0) | Slot layout Settings, validated hot reload, profiles, quick actions/audio, clock/calendar with week numbers, timer, aggregate resources and top CPU/RAM processes, lightweight AI creation wizard, folder/ZIP imports, offline routine/dialogue/interaction runtime, sample packs and installer | Clean install useful without account; companion optional; create one-image minion without code/API key; deterministic tests for states, privacy, routines and missing assets; safe import/export and restart recovery. |
| M2 / practical expansion (P1) | Local tasks/notes, manual game launcher with pins/recents/search, weather, monitor brightness, local event pipe, optional desktop/peek modes after successful spike | Offline task persistence and reminders; launcher requests vs confirmed starts distinguishable; unsupported monitors handled safely; weather stale indicator; event pipe validated; shell modes pass compatibility tests or remain disabled. |
| M3 / integrations and customization (P2) | Installed Steam/Epic discovery, observed game starts, Google/Microsoft calendar/mail/tasks, advanced GPU process metrics, free layout and minion editors, optional animated format support | Independent provider gates, manifest fixtures, offline/cache/conflict tests, OAuth compliance and consent; no requirement to ship all connectors together. |
| M4 / ecosystem (P3) | Sandboxed web widgets, AI-assisted widget creation, community packages, optional local/BYOK model integrations | Explicit security and performance review; user demand and retention evidence; no mandatory account or central service. |

M1 is intentionally smaller than v0.4's first release; M2 is the first broadly useful expansion. Do not block M1 on DDC/CI, OAuth, game discovery, shell integration, a full visual editor or a community gallery. Split work into independent modules and gate experimental capabilities behind feature flags. Installer/update, accessibility, error recovery and sample documentation are part of each public release, not postponed until all features exist. No calendar estimate is committed; use M0 results to size work.

### Non-functional targets (proposed, unmeasured)

- On a reference Windows 11 PC, with static native widgets and an idle minion, aim for average CPU use below 1% of total system capacity and private memory below 150 MB over a five-minute idle test; report CPU/GPU/memory separately for web widgets and multiple companions. These are engineering budgets, not current benchmarks.
- Sample hardware/process metrics approximately every 1–2 seconds, adapt to visibility and user preferences, and share snapshots rather than duplicating polling. Slow down hidden widgets; optionally cap minion animation at 15–30 FPS and pause occluded widgets.
- Gaming mode should remain responsive without measurably harming frame pacing. Compare baseline game runs with dashboard enabled and disabled; report frame-time percentiles and test variance. Do not claim zero overhead.
- Layout and profiles must restore after a clean restart or crash. Failed widgets or remote services must not crash the shell. Provide a safe mode that disables third-party widgets and a reset-layout action.
- Support keyboard navigation, high-DPI scaling, reduced motion, muted sounds, high contrast, localization (English and Finnish suggested first), and accessible alternatives to color-only warnings.

### Core acceptance tests

Run each test at the milestone where its feature ships; P2/P3 tests are not M1 release blockers.

1. Install on a clean Windows machine; no cloud login is needed to use built-in local widgets.
2. Assign widgets to template slots on two displays with different DPI; restart, unplug/reconnect the secondary display, verify recovery and invalid layout hot reload. Free positioning tests belong to P2.
3. Switch gaming and everyday profiles via keyboard and tray; check that action bindings and notification rules change consistently.
4. Check calendar against ISO week boundaries (e.g. 1 January 2027 belongs to 2026-W53); test DST and time-zone transitions.
5. Import one transparent portrait, a valid multi-pose folder and malformed ZIP; preview scale/anchor, test missing optional asset fallback, export/import, reject unsafe archives. Grid slicing tests belong to P2.
6. Trigger synthetic mail, warning, idle and profile events; verify rule priority, cooldown, quiet hours and fallback.
7. Verify CPU and RAM top-process telemetry against Task Manager with matching sampling and measurement definitions; test PID reuse and unavailable counters. Advanced GPU process tests belong to P2.
8. Check weather offline, API throttling and expired credentials; no blocking UI or misleading stale data.
9. Confirm connected account data and tokens never appear in exported layouts, third-party packages, diagnostic logs or default minion dialogue.
10. Test startup, exit, uninstall, update and Explorer restart; no stuck windows or orphaned processes.
11. Create and complete tasks offline, restore them after restart, and verify due-date/calendar display, minion events and privacy controls. For connected task lists, test offline edits, conflicts, duplicates, expired credentials and unsupported fields; verify Keep reminders are not presented as full Keep note synchronization.

12. Discover installed Steam games on multiple drives and Epic games, including malformed manifests; test manual entries, search, pin ordering, restart persistence, unavailable games, launch handoff and recent history from detectable external launches. Verify no launcher credentials are needed, no unintended commands execute, and automatic profile/minion rules honor privacy and manual override.

13. Use a simulated clock across midnight, daylight-saving changes, sleep/resume and profile switches; verify the correct routine, safe fallback and no backlog of missed activities.
14. With a seeded random source, verify weighted activity/variant eligibility, duration bounds, cooldowns, no-repeat preference and missing-asset fallback. Test a single-image companion without animation assets.
15. Test single/double click, hover, repeated clicks, slot repositioning, lock and click-through on multiple monitors; for P1 peek verify dragging/detaching and proximity vs real hit testing; confirm no focus stealing, duplicate reactions or inaccessible settings. Verify tray/hotkey recovery.
16. Disable dialogue globally and per minion/profile; test quiet hours, rate limits, privacy and optional dismissal. All configured visual reactions must still work when silent. Confirm no private data in default or exported dialogue.
17. Interrupt idle with a reminder and mouse reaction; change profile and mic state during the interruption, verify current-context reevaluation, priorities, bounded queues, stale-event expiry and no animation or timer leaks. Test reduced motion and a long offline session.
18. Import a valid routine/dialogue pack and malformed variants (invalid state references, fallback cycles, oversized images, unbounded timing and invalid weights); verify clear validation errors, migration and preservation of local mute/privacy settings.

19. P0: copy AI prompts, import a single portrait, configure text and preview synthetic events without cloud access. Confirm utility-only layout functions with companion disabled.
20. P1: test brightness range normalization, linked/unlinked sliders, unsupported DDC/CI, manual override before profile exit, reconnect and failed readback. Ensure slow display I/O never blocks the UI.
21. P1: manual launcher search, pin/reorder, recent request history, invalid shortcut and persistence; P2 adds manifest discovery and observed external game starts.
22. P1: peek window follows eligible window or monitor edge without focus theft; ignores own windows, fullscreen/secure desktop and exclusions; click-through receives no regular pointer events; verify tray recovery.
23. P0: valid layout/minion hot reload preserves instance privacy; invalid edits keep last-known-good state; no reload loops, handles or unbounded decoded images. Verify manifest references, fallback cycles and persistent context clearing.

## 10. Scope boundaries, risks and decisions

Not MVP: replacement Windows shell, full wallpaper video engine, general AI chatbot, full email client, game store/download manager, remote PC control, mandatory cloud backend, arbitrary native plugins, marketplace, voice cloning, 3D avatar rigging, multi-agent assistants or macOS/Linux builds. Integrate with existing wallpaper tools instead of recreating them.

| Risk | Mitigation |
|---|---|
| Existing widget and AI-pet competition | Test prompt-to-minion usability and the combined workflow with users early |
| OS z-order and transparency behaviour | Dashboard-first implementation, isolated Windows host spike, safe fallback |
| AI art inconsistency | Pose-based minimum, independent images, one-image fallback, optional later grid editor |
| Companion becomes repetitive or intrusive | Weighted routines and variants, cooldowns, independent dialogue controls, click-through, reduced motion and pause |
| OAuth verification and provider cost | Local MVP first; production integrations separately gated, provider abstraction |
| Resource use and gaming impact | Shared polling, native rendering, adaptive FPS, real benchmark targets |
| Untrusted packages and actions | Data-only minion format, bounded import, permissioned widgets, action consent |
| Scope creep | Ship P0 before practical expansions; preserve P1–P3 as backlog rather than MVP commitments |

Open decisions for the owner: final product name and license (GPL-3.0-or-later is a candidate consistent with a copyleft project; MIT/Apache-2.0 if permissive adoption matters), Windows 10 support, native-only versus optional web rendering, whether to permit third-party scripts, initial companion art style, weather provider, and whether to invest in public Gmail verification. Check licenses of dependencies and demo artwork before release. This document proposes choices; it does not represent an implemented or tested application.

## 11. Sources and implementation references

References 1–22 are carried forward from v0.4; references 23–25 were added during this merge. Competitor claims carried over from prior drafts remain to be independently validated. Competitor descriptions reflect publicly stated capabilities rather than independent benchmarks.

1. Themia: [product](https://themia.app/), [source and license](https://github.com/crazy-rabbit-software/themia), [privacy and data](https://themia.app/pl/docs/privacy-and-data).
2. Delta Widgets: [documentation](https://docs.deltawidgets.com/), [repository](https://github.com/amaan-mohib/delta-widgets).
3. Monitor Flows: [product](https://www.monitorflows.com/), [plans](https://www.monitorflows.com/pricing).
4. Rainmeter: [official website](https://www.rainmeter.net/), [repository](https://github.com/rainmeter/rainmeter).
5. Lively Wallpaper: [repository](https://github.com/lively-community/lively).
6. DeskSprite: [official website](https://desksprite.com/).
7. OpenPet: [repository](https://github.com/Tiyatrotist/OpenPet).
8. desktop-pet: [repository](https://github.com/ristar-h/desktop-pet).
9. deskq: [repository](https://github.com/kobatolin/deskq).
10. Stream Deck: [Elgato website](https://www.elgato.com/).
11. OpenAI: [ChatGPT Plus and separate API billing](https://help.openai.com/en/articles/6950777-what-is-chatgpt-plus), [billing distinction](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform).
12. Microsoft: [SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos).
13. Google: [Gmail scopes](https://developers.google.com/workspace/gmail/api/auth/scopes), [restricted scope verification](https://developers.google.com/identity/protocols/oauth2/production-readiness/restricted-scope-verification).
14. Microsoft: [Graph permissions](https://learn.microsoft.com/en-us/graph/permissions-reference).
15. Open-Meteo: [weather API and usage conditions](https://open-meteo.com/).

16. Google Keep API: [official overview](https://developers.google.com/workspace/keep/api/guides).
17. Google Keep reminders: [Google Tasks Help](https://support.google.com/tasks/answer/16540694).
18. Google Tasks: [OAuth scopes](https://developers.google.com/workspace/tasks/auth), [task fields and due-date limitations](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks).
19. Microsoft To Do: [list permissions](https://learn.microsoft.com/en-us/graph/api/todo-list-lists?view=graph-rest-1.0), [create task permissions](https://learn.microsoft.com/en-us/graph/api/todotasklist-post-tasks?view=graph-rest-1.0).

20. Playnite: [official product site](https://playnite.link/), [source](https://github.com/JosefNemec/Playnite), [game library and launch documentation](https://api.playnite.link/docs/manual/library/games/faq.html).
21. GOG GALAXY: [official product site](https://www.gog.com/galaxy).
22. Local game discovery implementation examples (not official storefront contracts): [game-install-finder](https://github.com/beallio/game-install-finder), [Cabinet](https://github.com/Rakejogers/cabinet).

23. Microsoft: [SetWinEventHook](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook), [WinEvent constants](https://learn.microsoft.com/en-us/windows/win32/winauto/event-constants).
24. Microsoft: [Monitor configuration functions](https://learn.microsoft.com/en-us/windows/desktop/Monitor/monitor-configuration-functions), [GetMonitorBrightness](https://learn.microsoft.com/en-us/windows/win32/api/highlevelmonitorconfigurationapi/nf-highlevelmonitorconfigurationapi-getmonitorbrightness), [GetMonitorCapabilities](https://learn.microsoft.com/en-us/windows/win32/api/highlevelmonitorconfigurationapi/nf-highlevelmonitorconfigurationapi-getmonitorcapabilities).
25. [PowerToys Power Display](https://learn.microsoft.com/en-us/windows/powertoys/power-display), [Twinkle Tray](https://github.com/xanderfrangos/twinkle-tray).

**Merge provenance:** v0.4 (original design) and Gemini's supplied v0.5 (lean runtime proposal). New scope and sequencing above are proposed decisions, not implemented or benchmarked features. Final product name, license, weather service, provider approvals and shell compatibility remain open.
