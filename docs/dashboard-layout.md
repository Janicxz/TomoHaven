# Dashboard layout

On first launch, choose a display, starter profile and layout. Choose **Utility only** to keep the dashboard companion-free. **Layout settings** reopens the editor; each menu supports Tab and arrow keys. You can move widgets by changing the slot assignments, change the split or scale, and reset the template before saving. Activity-driven profile behavior is separate (#4) and editable theme palettes are tracked in #19.

Advanced: edit `%LOCALAPPDATA%\TomoHaven\layout.json` against [layout.schema.json](layout.schema.json). The app also checks that nonempty widgets are unique and at least one slot is populated. A valid edit replaces the layout after a short debounce. Invalid or missing settings leave the last valid layout running. If the file is still invalid at restart, TomoHaven uses its last-known-good local backup or the built-in default.

A saved monitor uses Windows' per-monitor [device interface](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumdisplaydevicesw) when available, otherwise its GDI device name. If the selected display is absent, the dashboard falls back to primary without changing the saved choice. Docking/troubleshooting and mixed-DPI results still need physical testing, especially on systems reporting only a GDI identifier.
