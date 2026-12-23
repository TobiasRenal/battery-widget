# Glance

A Windows desktop widget built with C# and WPF. It shows laptop charge, estimated battery time, and battery levels for connected Bluetooth devices.

## Run locally

Use Windows 10 version 2004 or later and the .NET 10 SDK or a compatible newer SDK. Windows 11 supports the rounded backdrop blur. Other configurations use a translucent background.

```powershell
dotnet run
```

Only one instance runs per Windows session. If a copy is already running, exit it from the notification area before starting a development build.

## Controls

- Drag to move the widget. Release near an edge or corner to snap into place.
- Right-click the widget or its tray icon for the same quick controls. Choose **Pengaturan…** to open settings or **Perbarui baterai** to refresh laptop and Bluetooth readings immediately.
- Hover over the Glance tray icon for battery levels. Left-click to hide or show the widget.
- Enable **Tema → Ikuti tema Windows** to follow the Windows app color mode. Switching it off restores your last manual theme.
- Press **Ctrl + Alt + Shift + B** to toggle visibility or **Ctrl + Alt + Shift + P** to toggle click-through when the shortcuts are available.
- Click **Matikan klik tembus** to restore mouse interaction. Right-click the blue Glance icon in the Windows notification area and select **Keluar dari Glance** to quit.

Settings are stored in `%LOCALAPPDATA%\BatteryWidget\settings.json`. Launch at login is optional and uses the current executable path.

## Battery readings

The ring turns yellow at 20–40% and red below 20%. It stays green while charging. Time estimates vary with power usage. Bluetooth readings depend on what the device and Windows expose. A dash means no reading is available.

## Performance checks

Run the isolated Release probe from PowerShell on Windows. Keep the session unlocked and the widget visible. The probe has separate settings, shows a temporary widget, and closes itself when done.

```powershell
.\tools\Measure-Glance.ps1 -Seconds 100 -Cycles 40
```

The probe warms up for six seconds, samples the process every ten seconds and records counters under `bin\Perf-*\bin\Run\metrics.csv`. Compare runs on the same machine, power source and connected devices. CPU is expressed as a percentage of one logical processor. Total working set includes shared pages. Private commit includes nonresident memory. For runs of at least 70 seconds, the script also tries to sample private working set around 65 seconds using Windows performance counters.

After idle sampling, each cycle adds and removes two simulated device tiles. The probe requests garbage collection every ten cycles to compare retained managed memory and checks that the first removed tile can be collected. It also checks monitoring during hide and restore. These collections only run in the test copy. No Bluetooth pairing or physical disconnect is performed.

For an extended idle check, run `.\tools\Measure-Glance.ps1 -Seconds 3600 -Cycles 0`. This skips the simulated workload. Review the CSV for growth in private commit, managed heap and handle count. Power reads and Bluetooth scans are activity counters and do not measure energy use.

See [local performance results](PERFORMANCE.md) for measurements and limitations.
