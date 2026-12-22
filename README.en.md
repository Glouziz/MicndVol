# MicndVol

**[Download MicndVol 1.1.1 for Windows x64](https://github.com/Glouziz/MicndVol/releases/download/v1.1.1/MicndVol.exe)**

[Русский](README.md) · English

MicndVol is a Windows 10 and 11 tray utility for choosing audio devices and adjusting microphone and speaker volume.

- Choose your microphone, speakers, or headphones from the tray.
- Adjust input and output volume independently.
- Save volume and microphone lock settings per device. MicndVol restores saved levels at startup and when you switch devices.
- Use light or dark mode based on your Windows settings.

## Installation on Windows 10 and 11 x64

**Upgrading from 1.0.3 or 1.1.0.** Choose Check for updates in the tray menu and complete setup. For manual installation, follow the steps below. Launch the installed app from Start. The `.sha256` file is optional for verifying the download.

1. Exit the previous version from the tray menu and run `MicndVol.exe`. Setup installs to `%LOCALAPPDATA%\Programs\MicndVol` and creates a Start menu shortcut.
2. Select voice processing during setup or install VB-CABLE later from **Processing**. Approve the driver installation as administrator and restart Windows afterward. [VB-CABLE by VB-Audio](https://www.vb-cable.com/) is donationware. Contributions are welcome.
3. Open the microphone icon near the clock or under **∧**. On **Audio**, select your physical microphone and headphones or speakers. These normally become the Windows defaults. With MicndVol as the Windows input, changing the microphone only switches the processing source. For echo cancellation, choose the output that plays the call.
4. On **Processing**, enable echo cancellation for speaker bleed, noise suppression for background noise, or both. Wait for **Processing active**.
5. In your game or call app, select **Microphone (MicndVol)** or the input shown on **Processing**. Keep your physical playback device selected. Restart the game if the new input is missing. MicndVol handles the virtual playback devices internally.
6. Closing the panel keeps MicndVol running. Exiting or disabling both effects stops the virtual feed. Switch the game to your physical microphone for unprocessed voice.

### Games without a microphone selector

Choose your physical microphone under **Processing** and enable at least one effect. In **Windows Settings → System → Sound → Input**, choose **Microphone (MicndVol)** and restart the game. This affects other apps using the Windows default too. If the game has an input override in Volume Mixer, select MicndVol or Default there.

Audio and Processing share the same physical source. It is remembered across restarts. If disconnected, select another microphone. Switch Windows back to a physical input before exiting MicndVol or disabling both effects.

### Two independent volume controls

**Audio** controls the physical microphone before processing. **Processing → Processed microphone volume** controls the virtual input used by the game. It defaults to **100% with Lock volume enabled**. Lower it if your voice is too loud. The virtual input is hidden from the physical microphone list.

Each lock restores its own Windows volume level. The virtual lock operates while processing is enabled. Both sliders and locks are remembered across restarts. Games and calling apps may apply additional gain internally.

To start at login, copy the installed shortcut to `shell:startup`. Build with `./build.ps1 -Version 1.1.1` in PowerShell using .NET Framework 4.x and an internet connection for the first build. Tested on Windows 11.

[Third-party notices](ThirdPartyNotices.txt) · NAudio · WebRTC APM · SoundFlow · VB-CABLE
