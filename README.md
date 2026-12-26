# DSFlow

*Formerly DualSenseFlow* — a lightweight, native Windows desktop application for Sony PlayStation 5 **DualSense** (`0x054C:0x0CE6`) and **DualSense Edge** (`0x054C:0x0DF2`) controllers built with **C# (.NET 8)**, **WPF**, and **WPF-UI**.

> **Download Latest Release**: [DSFlow.exe (v1.2.0, Windows x64 Standalone)](https://github.com/Suzuka009/DSFlow/releases/latest/download/DSFlow.exe)

## What's New in v1.2.0

- **Rebranded to DSFlow**: Standalone single-file executable (`DSFlow.exe`), refreshed title bar, System Tray, and About copy.
- **Seamless AppData & Startup Migration**: Stores all settings and profiles strictly in `%LocalAppData%\DSFlow` (auto-migrating existing `%LocalAppData%\DualSenseFlow` data on first run) and replaces any legacy `DualSenseFlow` Windows Startup registry entry with `DSFlow`.
- **Eye-Comfort Themes & Subtle Accents**: Instant, restart-free dynamic theme switching in **Settings & Tray → Appearance & Themes** across 4 curated palettes (**Stealth OLED** default, **Obsidian Slate**, **Brushed Graphite**, and **Porcelain Light**) plus 4 refined accents (**Monochrome Silver** default, **Ice Blue**, **Muted Emerald**, and **Warm Amber**).
- **Minimalist Monochrome App Icon**: Metallic monochrome DualSense squircle icon embedded across `.exe`, window chrome, taskbar, and System Tray.
- **Emulation (ViGEm) Card Selection**: Dynamic card highlighting across `Off`, `Xbox 360`, and `DualShock 4` modes.

## Core Features

- **Full USB & Bluetooth HID Support (`HidSharp`)**:
  - Direct USB (`0x02`) and Bluetooth (`0x31`, 78-byte report with rolling 4-bit sequence counter, `0x10` tag, and IEEE 802.3 CRC-32 seeded with `0xA2`) communication.
  - Automatic Feature Report `0x05` handshake to activate Bluetooth Enhanced 78-byte reports and load factory IMU calibration.
  - Seamless background auto-detection, hotplug, disconnect recovery, and reconnect.
- **Continuous RGB Lightbar Cycling (Default Active Mode)**:
  - Launches directly into a silky-smooth 0°–360° HSV-to-RGB color wheel on boot (including `--minimized` tray startup) and on every controller connect/reconnect.
  - Live controls for **Cycle Speed**, **Brightness**, **Saturation**, **Static Color Picker**, **Breathing**, and **Battery-Level Indicator**.
  - Throttled background `PeriodicTimer` (~30 Hz USB / ~18 Hz Bluetooth) with **flag-isolated state caching** so periodic LED packets never reset or glitch active Adaptive Triggers or rumble.
- **Player & Mic Mute LEDs**: 5 white player indicator LEDs (Off, P1–P4, All, or individual 5-LED bitmask toggles + brightness + instant mode) and Mute button amber LED (Off, Solid, Pulsing).
- **Independent Adaptive Triggers (L2 & R2)**: Off, Rigid/Feedback, Progressive Slope, Sectional/Weapon (GameCube snap), Bow snap-back, Automatic Gun/Vibration, Dual-Amplitude Machine, Galloping, plus 12 one-click presets.
- **Haptics & Rumble**: Live Left/Right motor test sliders, pulse test, master intensity scaling, improved rumble support, and game rumble passthrough from ViGEm.
- **Touchpad as Mouse & 6-Axis Gyroscope**: Cursor movement, tap/click, two-finger right-click, right-side click, two-finger scroll, live IMU telemetry, zero-bias calibration, and Gyro-to-Mouse / Gyro-to-Right-Stick aiming (Always On / Hold L2 / Hold L1 / Touchpad).
- **Virtual Controller Emulation (`Nefarius.ViGEm.Client`)**: Emulate **Xbox 360** or **DualShock 4** over USB & Bluetooth with automatic ViGEmBus driver detection and install link.
- **Strict Zero-Sidecar Single Executable**: Publishes as a single standalone `DSFlow.exe` with zero loose DLLs or PDBs, storing all runtime settings and JSON profiles strictly in `%LocalAppData%\DSFlow` (never writing files next to the `.exe`).
- **Windows Startup & System Tray Integration**:
  - `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` toggle (`DSFlow`) with `--minimized`.
  - Zero-flash silent startup into the Windows System Tray (no window instantiated until opened).
  - Dark-themed Tray context menu: Battery %, Pause/Resume RGB Cycling, Quick Switch Profile, Quick LED Presets, Open Dashboard, and clean Exit.

## Build & Test

```powershell
# Build entire solution
dotnet build DualSenseFlow.sln -c Release

# Run xUnit test suite
dotnet test DualSenseFlow.sln -c Release
```

## Publish Standalone `.exe`

```powershell
# Self-contained single-file Windows .exe (no .NET runtime required)
dotnet publish src\DualSenseFlow\DualSenseFlow.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist

# Or using helper script (outputs to .\dist\DSFlow.exe)
.\publish.ps1

# Smaller framework-dependent single-file .exe (~7.6 MB, requires .NET 8 Desktop Runtime)
.\publish.ps1 -FrameworkDependent
```

### Silent Tray Launch Flag
```powershell
.\dist\DSFlow.exe --minimized
```

## Virtual Controller Prerequisite (Optional)
To use **Xbox 360** or **DualShock 4** virtual controller emulation, install the [ViGEmBus Driver](https://github.com/nefarius/ViGEmBus/releases). DSFlow automatically detects ViGEmBus and operates all native features (RGB, Triggers, Touchpad, Gyro, Diagnostics) without it.

## Contributors / Credits

- **[@Suzuka009](https://github.com/Suzuka009)** — Creator
- **Antigravity / Gemini** — AI Co-Developer
