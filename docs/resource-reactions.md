# Resource reactions

In the Companion card, open **Companion behavior → Resource reactions…**. Enable just the resources you want: CPU, RAM, GPU utilization, or dedicated VRAM used. Choose a high threshold, a minimum duration, the companion pose, and an optional line of dialogue. The preview uses the currently loaded Minion; unmapped states fall back to idle. The preview in the settings dialog deliberately shows the drafted line even when actual reactions are muted.

GPU and VRAM use the shared Windows adapter counters. The last alert identifies the resource and the adapter's counter ID. VRAM is measured in MiB used because reliable capacity is not available from this sampler. Each adapter is tracked independently; unreadable counters stay unavailable, not zero. Mixed driver and physical GPU behavior should still be validated on real PCs.

A brief spike or a sample gap doesn't count as sustained load. After an alert, utilization must drop below 90% of the configured threshold to rearm, and each resource and adapter has a 60-second cooldown. Rules are off until enabled. By default **Gaming** suppresses GPU and VRAM alerts only; CPU, RAM and pointer reactions still work. Quiet hours, the current profile's text preference, privacy and the global text switch apply to real dialogue without disabling poses. No process names are passed to the companion, kept in its preferences, or sent anywhere.

The sampler keeps working with the system overview hidden if an active companion needs it. In that case it skips the top-process scan. Hiding or minimizing the dashboard stops sampling; alerts do not accumulate while away. Preferences stay on the PC and are not exported with Minion artwork.
