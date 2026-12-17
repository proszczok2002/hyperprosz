# hyperprosz

[Polski](README.md)

A portable Windows app for the HyperX Cloud III S Wireless headset and HyperX QuadCast 2 microphone. It provides Polish and English interfaces, a dark theme based on XMLator, and NVDA announcements.

[Download hyperprosz.exe](https://github.com/proszczok2002/hyperprosz/releases/latest/download/hyperprosz.exe) · [Releases, changes and SHA-256 checksums](https://github.com/proszczok2002/hyperprosz/releases)

## Getting started

1. Save `hyperprosz.exe` in a writable folder. The standalone package is for 64-bit Windows on x64 processors.
2. Connect the Cloud III S Wireless USB receiver and select 2.4 GHz mode on the headset. Connect the QuadCast 2 through USB.
3. Open the EXE. The first run creates `config.ini` next to it. Move the two files together to carry your settings.
4. **F5** refreshes devices. Use the arrow keys on the tab list or **Ctrl+Tab** to switch tabs. **Tab** and **Shift+Tab** move among controls, **F6** focuses the status message, and **F7** recalls the last device change. **F1** opens keyboard help.

## Devices

**Apply device settings as you change them** is above the tabs and is on by default. It covers the headset, microphone and equalizer. Press **Enter** or leave a numeric field to confirm a typed value. Clear the checkbox to use **Apply** in each group. Turning it back on applies subsequent changes. The mode is stored in `config.ini`.

**Headset** shows the connection, battery and charge status. It controls hardware microphone mute, sidetone, voice prompts or tones, and automatic power-off. The Windows section controls playback volume and mute along with microphone level and mute.

**Equalizer** has ten bands from 32 Hz to 16 kHz, three presets, loading and saving JSON profiles, and a flat reset profile. In live mode, changing a band or loading a profile sends the entire profile shown in the editor.

**QuadCast 2** shows its polar pattern and hardware mute state. Select cardioid, omnidirectional, stereo or bidirectional and control hardware mute, Windows input level and separate Windows mute. [Device support and sources](BADANIE.en.md)

## Settings and NVDA

Open **Settings…**. Use **Save** to confirm changes in this dialog. The **General** tab lets you choose Polish, English or the Windows display language, a dark, light or system theme, and startup. The dark theme is the default. The selected language is also used for text sent to NVDA.

Press **Alt+V** and choose **Announcement settings…** to reach the Cloud III S and QuadCast 2 tabs. Each of the 16 types of announcements has its own checkbox. Every headset announcement is off by default in new settings. The app reads any existing selections from the INI. Microphone levels and mute states have their own options. Short announcements give the state, for example “Microphone muted on the device.” The full tray readout groups states by device. Press Space to toggle, **Save** to apply, or **Escape** to cancel. The **NVDA** menu also has a speech test.

On creation, the INI imports older choices from `%LOCALAPPDATA%\hyperprosz\komunikaty.json` if the file exists. Headset announcements use the new defaults.

## Microphone settings

**Microphone settings** contains polar pattern, hardware mute and lighting. **Microphone sound settings** holds the Windows input level and mute, monitoring and the device's **Microphone high-pass filter**. **Headset equalizer** adjusts the Cloud III S bands.

**Turn off QuadCast 2 lighting** keeps the LEDs off while hyperprosz runs, including in the notification area. The microphone resumes its own lighting when you clear the option or exit the app. **Enable monitoring through the default Windows output** plays the microphone through the current default device. Monitoring runs for the session and has its own level, initially 25 percent. Use headphones to prevent speaker feedback.

## Notification area and Windows startup

**Alt+F4** hides the window to the notification area and keeps device monitoring active. One copy of hyperprosz runs per Windows session. Running the EXE again points you to the existing tray icon. **Start with Windows** starts the app in the notification area with the main window hidden. The icon has a stable name with the version. When the icon receives keyboard focus, NVDA briefly announces the headset connection, battery level and QuadCast 2 polar pattern.

Press **Windows+B**, navigate with the arrow keys, and use **Shift+F10** or the context menu key on the hyperprosz icon. Open the hidden-icons list if needed. Enter on the icon opens the main window. Choose **Read device and NVDA status** in the menu to hear the current state. The menu also provides settings, update checking and full exit.

In **Settings… → General**, select the shortcuts you want to use. Each turns on separately and is off by default. Saved shortcuts work from the notification area and in other apps.

- **Ctrl+Shift+F8** immediately cycles the QuadCast 2 polar pattern through cardioid, omnidirectional, stereo and bidirectional. NVDA announces the pattern confirmed over USB.
- **Ctrl+Shift+F10** toggles QuadCast 2 hardware mute over USB. Announcements for the touch mute control have a separate option.
- **Ctrl+Shift+F11** shows and hides the window. JAWS uses this combination to read the notification area, so you can assign a different one.

Each checkbox has a **Change…** button. Use **Tab** to move between modifiers and the key list, **Space** to select a modifier, and the arrow keys to select a key. **Restore default combination** resets the keys for the selected action. After pressing **OK**, choose **Save** in Settings. If Windows reports a combination is already in use, hyperprosz identifies the affected shortcut.

Tabs follow device availability and return in the original order when devices reconnect. App settings, refresh and status remain available when no supported device is detected.

## Updates

**Settings… → General → Updates** contains **Check for updates automatically** and **Background check interval**. The default is **5 min**, and checks continue in the notification area. Existing daily, weekly and 30-day preferences are converted to minutes. **Check for updates now** is also available from Help and the tray menu.

When GitHub has a suitable newer release, the app shows the version, release notes in the selected language, and **Yes** and **No** buttons. At Windows startup, the update offer is shown while the main window stays hidden. Choose **Yes** to start a download with progress and a cancel button. Declining the offer silences automatic offers for that version through the rest of the session. Use a manual check to show the offer again.

The updater checks the file size, SHA-256, product name and version. It preserves `config.ini` during replacement and restarts in the notification area. **What's changed** opens with focus on the read-only release notes. **Copy to clipboard** copies all the notes. **Open hyperprosz** shows the main window. **Close** or **Esc** leaves the app in the notification area. If the new EXE fails to start, the previous file is restored. Updates apply to the hyperprosz app.

**Support and contact…** is next to Settings. It opens a dialog with buttons for PayPal, Revolut, GitHub and the author's website.

## Source and build

Find the application code in [src](src) and tests in [tests](tests). With the .NET 10 SDK installed on Windows x64, run:

```powershell
.\build.ps1 -Publish
```

The EXE, SHA-256 and licenses are in `dist`. Run `.\build.ps1` for a build and tests without devices, including accessibility structure checks. `-Hardware` adds device reads, `-VerifyNvda` checks a running NVDA, and `-Publish -VerifyUpdate` tests an update in an isolated folder. The write tests restore the measured settings.

The application bundles Prism 0.18.4 and distributes its MPL 2.0 license and its dependencies' notices. [Prism 0.18.4 source](https://github.com/ethindp/prism/tree/v0.18.4) · [Bundled library licenses](vendor/prism/LICENCJE.txt)
