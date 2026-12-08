# Media and audio on Windows

In **Layout settings**, assign **Media and audio** to a slot. To keep the default dashboard unchanged, this widget is not assigned automatically. The widget shows the current Windows media session and only enables transport buttons its provider reports as supported. The player can refuse an action or disappear in the meantime, and apps that don't publish a Windows media session won't appear.

The widget shows the default microphone and output. **Mute microphone** or **Unmute microphone** changes the Windows default capture endpoint after a click. It can affect other apps and is not a promise about physical mute indicators, other inputs, or exclusive streams. TomoHaven rechecks the input ID and mute state before changing it, so it doesn't deliberately target a replacement device using stale UI state. **Choose output in Windows…** opens Windows Sound settings so you can select the output there. TomoHaven observes the new default; it does not use undocumented interfaces to change the system default directly.

Only a visible Media and audio widget starts the provider. There is one polling loop; hiding, minimizing, or removing the widget drops stale updates and the companion's old mute state. The companion receives only the known/muted flag from the widget, not a title, artist, source app, or device name. The provider does not capture audio, write media history, or send metadata to another service. The microphone action does not need to turn on recording.

Windows CI checks hidden polling, changed endpoint IDs, disabled commands, and a read-only Core Audio probe. Real media players, microphone toggling, Bluetooth/USB handoff and Windows Sound output switching still need an interactive Windows test.

API references: [Windows media sessions](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager), [Core Audio endpoint volume](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudioendpointvolume), and [Windows Settings URI reference](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings-app).
