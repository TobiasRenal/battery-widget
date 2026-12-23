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
