# Cloud III S Wireless and QuadCast 2

[Polski](BADANIE.md)

## Headset

The tested 2.4 GHz receiver was `03F0:06BE`, USB revision `4124`. It uses HID `01C0:0001` with 64-byte reports. hyperprosz accepts receivers `06BE` and `02CC`. The hardware tests used `06BE`. NGENUITY 2.1.2 provided the comparison. [NGENUITY compatibility](https://hyperx.com/pages/ngenuity/text-link) · [Cloud III S protocol](https://github.com/Tomlacko/cloud3s-web-control/blob/main/docs/PROTOCOL.md) · [Receiver 02CC observations](https://github.com/Sapd/HeadsetControl/issues/486)

| Function | Support in hyperprosz 1.02 |
| --- | --- |
| Battery, charging and link | Read from the physical receiver through HID. |
| Microphone mute, sidetone, voice or tones | Read and written through HID with readback. The tested headset rejected enabling sidetone while hardware mute was on, and the app reports the readback and points to the hardware mute control. |
| Automatic power-off | HID supports 10, 20 or 30 minutes and Never. Earlier NGENUITY releases encoded Never differently. |
| Playback volume, microphone level and Windows mute | Windows Core Audio. Hardware mute is checked before unmuting the headset input in Windows. |
| Equalizer and profiles | Ten hardware bands and JSON profiles. HID provides writes for the bands. Tests cover reports, limits and profile files. |
| DTS Headphone:X | Windows handles spatial audio. The app opens Windows Sound Settings. The public format selection API is scoped to the format's owner. |
| Microphone effects and firmware | Use the vendor's tools for effects and firmware. |
| Pairing, Bluetooth and the 3-in-1 receiver | The app uses the dedicated USB receiver. |

[HyperX headset features](https://hyperx.com/products/hyperx-cloud-iii-s-wireless-gaming-headset) · [Voice and tone prompts](https://supportcenter.hyperx.com/articles/cloud-iii-s-wireless/cloud-iii-s-wireless-voice-tone-notifications/6913ff46ec8794484d33d769) · [Windows spatial audio](https://learn.microsoft.com/en-us/uwp/api/windows.media.audio.spatialaudiodeviceconfiguration.setdefaultspatialaudioformatasync)

## Microphone

The tested QuadCast 2 was `03F0:07B4` with a separate `03F0:09AF` controller. The QuadCast 2 S has its own hardware profile. HID collection `FFC0:0001` on `07B4` handles 64-byte `77` reports for readback and writes. The separate `FF90:FF00` collection on `09AF` rejected read attempts.

| Function | Support |
| --- | --- |
| Gain and Windows mute | The Windows input level matched the hardware gain during the observed change from 85 to 83. Windows and HID level reports are combined into one announcement. |
| Hardware mute | HID read, write and event tracking. The touch button changes the same state. |
| Polar patterns | Opens and sets all four patterns. The tested QuadCast 2 confirmed all four. |
| Lighting | HID feature reports on the 65-byte `FF90:FF00` collection of `03F0:09AF`. The physical controller accepted the off frames during a short test. Frames must be repeated while the app runs. The LED protocol provides no brightness readback. |
| High-pass filter | Reports `77 87` and `77 07` on `07B4`. The physical test confirmed the changed value and restored the original one. |
| Monitoring | Shared-mode WASAPI routes QuadCast 2 samples to the default Windows output. This unit rejected the `77 8A` monitor-mix query from the QuadCast 2 S command set. |
| Multiband equalizer and reverb | No hardware support was confirmed in the manual or available command maps for this model. |

[QuadCast 2 lighting protocol](https://github.com/ShayanGsh/castlight#how-it-works) · [OpenHyperX command IDs](https://github.com/chase-irql/OpenHyperX/blob/main/src/OpenHyperX.Devices.QuadCast/QuadCastCommandIds.cs) · [WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi)

[HyperX QuadCast 2](https://hyperx.com/products/hyperx-quadcast-2-usb-microphone) · [Linux HID mute event](https://kernel.googlesource.com/pub/scm/linux/kernel/git/torvalds/linux/+/refs/heads/master/drivers/hid/hid-hyperx.c) · [OpenRGB hardware identifiers](https://gitlab.com/CalcProgrammer1/OpenRGB/-/issues/5149) · [OpenHyperX command map](https://github.com/chase-irql/OpenHyperX/blob/0ff65425bbe18218fe6024ad048dea4a96d83bc9/quadcast/hyperx_quadcast.md)

## Announcements and Windows integration

HID reports and Core Audio notifications continue while the main window is hidden. Prism sends the enabled headset and QuadCast 2 events to NVDA. After a level change, the app waits 320 ms for the final value. Mute and polar pattern announcements are immediate. [Prism](https://github.com/ethindp/prism) · [Core Audio volume notifications](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudioendpointvolumecallback)

The application uses the native Windows accessibility implementation for tabs. Header names and selection are available through MSAA. This bypasses repeated focus events from the WinForms tab list provider. [WinForms issue](https://github.com/dotnet/winforms/issues/13004#issuecomment-2681524769)

The program uses the XMLator palette and Windows Forms color modes on Windows 11. The per-user `Run` entry invokes the EXE with `--startup`. The tray icon is registered with `Shell_NotifyIcon`. [WinForms color modes](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.application.setcolormode?view=windowsdesktop-10.0) · [Run keys](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys) · [Notification area messages](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shell_notifyicona)
