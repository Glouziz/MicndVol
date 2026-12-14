# MicndVol

[Русский](README.md) · English

MicndVol is a Windows 10 and 11 tray utility for choosing audio devices and adjusting microphone and speaker volume.

- Choose your microphone, speakers, or headphones from the tray.
- Adjust input and output volume independently.
- Lock microphone volume to restore it if another application changes it. The lock resets when you switch microphones or exit.
- Use light or dark mode based on your Windows settings.

## Download and use

Download **MicndVol.exe** from the [latest release](https://github.com/Glouziz/MicndVol/releases/latest) and run it. The same executable includes both languages. MicndVol uses Russian when the Windows display language is Russian and English for other display languages.

Click the microphone icon near the clock to open or hide the panel. If the icon is hidden, look in the tray overflow. Right-click it to check for updates or exit.

To start MicndVol when you sign in, put a shortcut to the executable in the Windows Startup folder. Enter `shell:startup` in the File Explorer address bar to open that folder.

## Updates

MicndVol checks GitHub Releases after startup. You can also select **Check for updates** from the tray menu. Installation requires your approval, verifies the downloaded file, and keeps your settings.

## Build from source

On Windows, run `./build.ps1 -Version 1.0.2` from PowerShell. The executable and SHA-256 checksum are written to `dist`.
