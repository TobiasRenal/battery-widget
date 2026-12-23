# Glance

A Windows desktop widget app built with C# and WPF. Choose any combination of a battery monitor, a calendar with tasks, and a weather forecast.

## Typography

Glance uses SF Pro Text and SF Pro Display when installed locally. Otherwise it uses bundled [Inter 4.1](https://github.com/rsms/inter/releases/tag/v4.1) under the [SIL Open Font License](Fonts/LICENSE.txt). Restart Glance after changing system fonts.

## Run locally

Use Windows 10 version 2004 or later and the .NET 10 SDK or a compatible newer SDK. Windows 11 supports the rounded backdrop blur. Other configurations use a translucent background.

```powershell
dotnet run
```

Only one instance runs per Windows session. If a copy is already running, exit it from the notification area before starting a development build.

## Weather

Enable **Pilih widget → Cuaca**, then right-click the weather widget and use **Pilih kota…** or **Ganti kota…** to select the city shared with Calendar. Under **Tampilan cuaca**, choose **Ringkasan** for the maximum hourly precipitation probability over six hours and current wind, **Matahari** for the next sunrise or sunset, **Per jam** for six upcoming hours, or **Lima hari** for the forecast starting today. The cards use local city time, °C and km/h. The standalone widget refreshes every 15 minutes from [Open-Meteo](https://open-meteo.com/). If a request fails, the last reading is marked offline and retried after ten minutes.

## Choose desktop widgets

Right-click any widget or the Glance tray icon and open **Pilih widget**. Toggle **Baterai**, **Cuaca**, and **Kalender dan tugas** independently. The same switches are in **Pengaturan → Widget di desktop**. Glance remembers the selection and positions. If all widgets are hidden, use the tray menu to restore them. For a fresh launch with the calendar enabled, run `dotnet run -- --add-calendar`.

Widgets follow the pointer freely while dragging. Release to snap the top-left corner to the nearest invisible grid point, spaced every 96 logical pixels from a 12-pixel inset on each monitor. The right and bottom edges are also valid stops. Locked positions and the gap between adjacent widgets take priority over grid alignment.

Release near another widget to snap to its edge before the desktop grid. The other widget stays still during the drag. Drop directly over it to make room automatically. Glance leaves 12 logical pixels between them and follows the main direction of your drag. Drag horizontally for side-by-side placement or vertically to stack. If the preferred side is full, Glance uses another available side. A locked widget stays put, so the widget you release takes an available slot instead. Both widgets need enough space in the monitor work area.

### Calendar and tasks

- Drag the header or empty background to move the calendar. The calendar keeps its right and bottom alignment when resized. Use **Kunci posisi** to lock it independently. Hovering or opening its menu brings it to full opacity. The theme follows the Glance theme setting.
- Change **Ukuran kalender** from the context menu or Settings. Choose **Lebar** for the month grid and weather, **Tanggal** for a small date and weather card, **Agenda** for a small daily task list, or **Lengkap** for the combined month and tasks. The calendar layout is saved separately from the battery size.
- Use the month arrows and select a date. Task dates have amber highlights in the wide view and dots in the full view. The selected date carries over between layouts. Click the large date, the small agenda header or **Hari ini** to return to today.
- Click **Pilih kota** or **Kota cuaca** to search for a city. Type at least two characters for automatic suggestions, then use the arrow keys and Enter to select a result. The search sends city names to [Open-Meteo Geocoding](https://open-meteo.com/en/docs/geocoding-api). The weather views send the selected city coordinates to [Open-Meteo](https://open-meteo.com/en/docs) for the high and low today in °C, even when another date is selected. The calendar refreshes hourly while displayed. **Hapus kota** clears the saved selection. Weather data by [Open-Meteo](https://open-meteo.com/).
- Click **+** to add a title, date and local time or select **Sepanjang hari**. Click the circle to toggle completion. Click a task title to edit, reschedule or delete it.
- Tasks are stored locally in `%LOCALAPPDATA%\BatteryWidget\agenda.json`. Hiding the calendar or resetting widget preferences preserves the tasks. There is no external calendar sync or reminder service.

## Battery controls

Drag an edge or corner to switch between three fixed sizes in logical pixels. Small (200 × 200) shows a 2×2 grid of rings. Medium (412 × 200) shows rings with percentages in one row. Large (412 × 412) spans two rows and lists names, percentages and battery bars. Hover over rings for details. When position is locked, resize from the edges opposite the anchored corner. Choose **Ukuran baterai → Besar** for the device list, or **Sedang** to restore the default size.

- Drag to move the widget. Release near an edge or corner to snap into place.
- Right-click a widget for its own layout, position lock and hide controls. Choose **Perbarui baterai** on Battery, **Tambah tugas…** on Calendar, or **Ganti kota…** on Weather. Open **Pengaturan…** for theme, startup and reset. Right-click the tray icon for widget selection, battery click-through, settings and exit.
- Hover over the Glance tray icon for battery levels. Left-click to hide or show the battery widget.
- Enable **Pengaturan → Ikuti tema Windows** to follow the Windows app color mode. Switching it off restores your last manual theme.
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
