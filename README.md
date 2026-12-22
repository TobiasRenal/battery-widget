# Battery Widget

A Windows desktop widget built with C# and WPF. It shows laptop charge, estimated battery time, and battery levels for connected Bluetooth devices.

## Run locally

Use Windows 10 version 2004 or later and the .NET 10 SDK or a compatible newer SDK. Windows 11 supports the rounded backdrop blur. Other configurations use a translucent background.

```powershell
dotnet run
```

Only one instance runs per Windows session. If a copy is already running, exit it from the notification area before starting a development build.

## Controls

- Drag to move the widget. Release near an edge or corner to snap into place.
- Right-click to change the theme, size, position lock, click-through mode, or launch-at-login preference.
- Press **Ctrl + Alt + Shift + B** to toggle visibility or **Ctrl + Alt + Shift + P** to toggle click-through when the shortcuts are available.
- Click **Matikan klik tembus** to restore mouse interaction. Right-click the green battery icon in the Windows notification area and select **Keluar dari Battery Widget** to quit.

Settings are stored in `%LOCALAPPDATA%\BatteryWidget\settings.json`. Launch at login is optional and uses the current executable path.

## Battery readings

The ring turns yellow at 20–40% and red below 20%. It stays green while charging. Time estimates vary with power usage. Bluetooth readings depend on what the device and Windows expose. A dash means no reading is available.
