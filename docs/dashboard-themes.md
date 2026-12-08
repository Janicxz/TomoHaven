# Dashboard themes

Open **Theme settings** on the dashboard. TomoHaven starts with **System**, which follows Windows. **Soft light** and **Cyberpunk** are also included; Cyberpunk uses near-black backgrounds and purple borders, headings, focus outlines, and charts.

Start from a preset and edit the five colors, base font, or size. Use six-digit hex colors such as `#C384FF`. The app shows a sample and previews valid changes on the dashboard. Enter a name to save a custom theme. This does not change the preset. To go back to a preset, select it and leave the custom name empty. To update a custom theme, use its existing name.

**Apply only to [profile]** stores a profile override; otherwise the selected theme becomes the default and any override for that profile is cleared. **Clear profile override** previews the global theme; save to keep the change. Cancel restores the original look.

Text must have 4.5:1 contrast against the background and widget surface. Accents and card borders have a 3:1 floor against their relevant backgrounds. Native input surfaces retain Windows control colors. The font list reflects installed fonts; unavailable fonts fall back to the Windows message font. The font size is the base size; fixed headings and large readouts keep their intended scale.

Windows high contrast always takes precedence. Custom themes remain saved but are not rendered while high contrast is on. Themes are stored locally in `themes.json` alongside layout preferences and are not exported with Minion artwork.
