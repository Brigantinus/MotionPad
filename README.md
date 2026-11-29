# MotionPad: use your Wiimote as an Xbox controller

Use a Wii Remote (with Nunchuk, MotionPlus or Classic Controller) or a Wii U Pro Controller on
Windows 10/11 as an Xbox controller, keyboard or mouse, including **gyro aiming with the Wii
MotionPlus**: Nunchuk stick = left stick, gyro = right stick (camera).

MotionPad is based on [WiinUPro](https://github.com/KeyPuncher/WiinUPro) by Justin Keys, modernized
for current Windows. All credit for the original program goes to him; see [Credits](#credits-and-license).
It has its own name and settings, and installs next to the original WiinUPro without replacing it.

## What is different from the original WiinUPro

- **MotionPlus support:** Wiimote + MotionPlus (+ Nunchuk) is detected and its gyro drives the
  right stick, with sensitivity, deadzone, invert and recenter settings. The default mapping is
  Nunchuk stick → left stick, gyro → right stick, Home recenters.
- **Reliable setup:** the Wiimote's IR camera is always on, and the Nunchuk can be plugged in or
  unplugged while connected (inputs pause for about a second).
- **ViGEmBus instead of SCP** for Xbox 360 controller emulation; the setup bundles the driver.
- **Windows 11 interface** that follows the Windows light/dark setting and accent color, with
  Controllers, Mapping and Settings pages, one-click connect and a virtual Xbox controller that
  is plugged in automatically.
- **No pop-up windows:** device properties, rumble, sync, calibration and the input assignment
  all open as in-window pages with a Back button; messages are inline notices. (Only the Windows
  file Open/Save dialogs remain.)
- **Smaller scope:** only Wii / Wii U controllers. Switch Pro, Joy-Con, generic joysticks, the
  GameCube adapter and vJoy output were removed.
- **Low-battery warning** on the controller card and as a tray notification, instead of a voice.
- **One app:** WiinUSoft is removed; MotionPad covers everything it did.
- **.NET 10**, a self-contained setup (no separate runtime install), and translations for all
  new screens.

## Features

- Wiimote with Nunchuk, Classic Controller (Pro), Guitar, Taiko Drum and MotionPlus; Wii U Pro
  Controller. (Steam Input covers the removed Switch / Joy-Con / joystick / GameCube support
  better.)
  *Only the Wiimote + MotionPlus + Nunchuk has been tested on hardware. The other controllers are
  supported as inherited from WiinUPro and are untested since the modernization.*
- Up to four virtual Xbox 360 controllers, in any combination with any number of controllers,
  with rumble.
- Keyboard and mouse output, several outputs per input, turbo.
- Shift states (see below), joystick/trigger/IR calibration, saved profiles (`.wup`).
- English, Spanish, French, Polish and German.

## Requirements

- Windows 10 or 11, 64-bit, with Bluetooth.
- The ViGEmBus driver for Xbox controller output (installed by the setup).

## Installing

Run `MotionPad_<version>_setup.exe`. It installs the app and, if needed, starts the ViGEmBus
driver setup, which asks for your consent separately.

> **Smart App Control:** the setup and the app are not code-signed, so Windows 11 with Smart App
> Control turned on may block them (error 4551). Signing needs a certificate trusted by Microsoft.

> **ViGEmBus** is no longer maintained upstream (final release 1.22.0). It still works and is
> what the setup installs.

### Coming from WiinUPro

MotionPad installs next to WiinUPro. On first start it copies your settings and profiles from
`%AppData%\WiinUPro` into `%AppData%\MotionPad` (the original folder is left untouched). Old `.wup`
profiles still load; entries for the removed vJoy output are skipped.

## Getting started

1. Pair the Wiimote with **Pair Wiimote** on the Controllers page (or through Windows' Bluetooth
   settings), then click **Connect**.
2. A virtual Xbox controller is plugged in automatically; the card shows which one the Wiimote
   **plays as** and whether games can see it.
3. Open **Mapping** to change what each button does, tune the gyro, or load and save profiles.
   The classic picture editor (shift states, IR pointer, keyboard keys) is under **Advanced**.

### What are shift states?

Like the Shift key on a keyboard: one button can do different things depending on the active
shift state. There are four: none (default), Red, Blue and Green. A button can switch states
while held, or toggle them like Caps Lock, and states can be cascaded. This is handy for games
with many keyboard controls, or different controls on foot and in a vehicle.

## Building

Requirements: the .NET 10 SDK; for the setup also Inno Setup 6
(`winget install JRSoftware.InnoSetup`).

```
dotnet build MotionPad.sln -c Release
powershell -ExecutionPolicy Bypass -File Installers\build_installer.ps1
```

The second command publishes a self-contained win-x64 build and creates
`Installers\build\MotionPad_<version>_setup.exe`. The version number is set in
`Directory.Build.props`.

To try the UI without a Wiimote, run `MotionPad.exe --dummy-devices` (always on in Debug builds):
it lists a simulated Wii U Pro Controller and a simulated Wiimote, with a simulator window for
pressing buttons and moving sticks. Xbox output and real Bluetooth input are not covered by this.

### Project structure

| Folder | Contents |
|---|---|
| `Nintroller/` | Controller protocol library: report parsing, extensions, calibration, MotionPlus; device connection (`Devices/`: Bluetooth and USB streams, pairing) |
| `MotionPad/` | The app: UI (`Views/`, `Controls/`, `Windows/`), input assignments, output (`Directors/`: Xbox via ViGEm, keyboard, mouse), keyboard/mouse input (`Input/`), translations (`lang.json`) |
| `Installers/` | Inno Setup script, build script, bundled ViGEmBus installer |

### Translations

All UI text is in `MotionPad/lang.json`: one entry per key with the English, Spanish, French,
Polish and German text, in that order. XAML elements get their text via `Uid="<key>"` (and an
optional `<key>_Tip` for the tooltip); code uses `Globalization.Translate("<key>")`.

## Credits and license

- [WiinUPro](https://github.com/KeyPuncher/WiinUPro) and Nintroller by **Justin Keys**,
  released under the Microsoft Public License (MS-PL). MotionPad is distributed under the same
  license; see [LICENSE.txt](LICENSE.txt).
- [ViGEmBus](https://github.com/nefarius/ViGEmBus) and ViGEm.Client by Nefarius Software Solutions.
- Translations of the original program by its contributors.

Wii, Wii U, Nintendo Switch and GameCube are trademarks of Nintendo; Xbox is a trademark of
Microsoft. This project is not affiliated with either.
