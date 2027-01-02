# Deck Sensor History

Version 0.2.0 preview. Press a live Stream Deck sensor to open its local Windows chart. The plugin includes its own sensor reader and tray viewer. No separate dashboard download is needed.

[Download the plugin preview](../../releases) · [Sensor support](#sensor-support)

![Dashboard preview with synthetic readings](preview.png)

## Install

1. Use Windows 10 or newer, x64, .NET Framework 4.8 and Stream Deck 6.5 or newer.
2. Download the **.streamDeckPlugin** asset from Releases and open it with Stream Deck. The plugin is distributed directly on GitHub.
3. Find **Deck Sensor History** in the actions list. Drag a reading to an empty key. Let the viewer collect a few samples, then press the key to open its chart. Your existing pages are left alone.

Twelve actions are available. If a key shows **N/A**, check **Sensor sources** in the viewer. **DELAYED** marks a reading older than six seconds. **OFFLINE** replaces the number when no valid frame has arrived for over twelve seconds or when the timestamp is too far ahead of the system clock. Pressing the key can reopen the viewer. The app starts in the tray with the plugin and may stay open after Stream Deck closes. Exit it from the tray before uninstalling or updating the plugin.

The plugin uses the Stream Deck application's loopback WebSocket and reads only its own numeric snapshot in `%LOCALAPPDATA%\DeckSensorHistory\live.csv`. The keys only open sensor graphs. No keyboard macros, clipboard actions, app launch buttons or hardware adjustments are included.

## Sensor support

No HWiNFO64, iCUE, Armoury Crate, administrator prompt or bundled kernel driver is required for basic monitoring. Availability depends on hardware and drivers. A dash means unavailable. Zero can be a real reading.

| Source | Readings |
| --- | --- |
| Windows | CPU load, RAM usage, CPU power and aggregate frequency where the counters exist |
| NVIDIA driver | First adapter load, GPU temperature, power and fan target RPM when supported |
| Optional [Libre Hardware Monitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | Recognized CPU package temperature, two DIMM temperatures, chassis fan and selected GPU fallback readings through its local WMI provider |

For CPU temperature, run Libre Hardware Monitor with its [WMI provider](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LibreHardwareMonitor.Windows.Forms/TestScripts/basicwmi.py) available. Allow up to 30 seconds for detection. Names and support vary. No generic thermal-zone reading is presented as CPU temperature. Eight of twelve readings were available on the test PC without the optional provider. The optional mapping was tested with sample data only.

## Looking back after a shutdown

Select a tile and a time range. **Previous session** shows ten minutes ending at the last complete record before the current launch. This becomes available after a restart with saved data. Gaps indicate missing samples. The graph cannot identify why a PC shut down.

Samples are taken every three seconds. A disk flush is requested every twelve seconds. Power loss may cost recent samples. Daily CSV files stay in `%LOCALAPPDATA%\DeckSensorHistory\history`. The app retains the current UTC date and the previous 27. Copy a log elsewhere before it expires if you need it for troubleshooting. Charts use local time. No analytics, cloud upload, window titles, game names or hardware serial numbers are recorded.

**To tray** keeps logging. When hidden or minimized, the viewer releases its chart cache and pauses graph updates. The three-second readings and key feed continue. Restore the viewer or press a sensor key to reload the chart from disk. Close the window or choose **Exit** from the tray to stop. Exit before updating. To remove local data, close the app and remove its own folder under LocalAppData.

## Build and verification

Run `.\Build.ps1` from Windows PowerShell with .NET Framework 4.8 and the 64-bit framework compiler available. It generates icons, builds the executable and runs offline checks for sensor mapping, 28-day retention, incomplete log records and history across sessions. Offline checks cover all 12 key routes, chart retirement and restoration, image rendering, clock changes, delayed and stale feeds, and argument filtering. No physical key press was tested for this release.

To package the generated folder shown by the build, use the [Elgato CLI](https://docs.elgato.com/streamdeck/cli/commands/pack/) with `streamdeck pack <folder.sdPlugin>`. The preview passed CLI packaging checks.

This is a Windows x64 preview by CyberDad. The binaries are unsigned. Source and MIT license are included in this repository. Independent project, unaffiliated with hardware and software vendors. Please keep private logs and local file paths out of public issues.
