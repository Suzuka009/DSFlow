# DSFlow

*Formerly DualSenseFlow* — a lightweight, native Windows desktop application for Sony PlayStation 5 **DualSense** (`0x054C:0x0CE6`) and **DualSense Edge** (`0x054C:0x0DF2`) controllers built with **C# (.NET 8)**, **WPF**, and **WPF-UI**.

> **Download Latest Release**: [DSFlow.exe (v1.5.0, Windows x64 Standalone)](https://github.com/Suzuka009/DSFlow/releases/latest/download/DSFlow.exe)

## What's New in v1.5.0

- **Full Native Controller-to-Keyboard/Mouse Remapper Studio (NovaDock Integration)**:
  - Map any button or analog trigger (`Cross/A`, `Circle/B`, `Square/X`, `Triangle/Y`, `L1/R1`, `L2/R2`, `D-Pad`, `Create/Back`, `Options/Start`, `PS/Home`, `L3/R3`, `Touchpad`, `Mute/Misc`) to **DirectInput scan-code keyboard keys**, **multi-key combos** (`Ctrl+C`, `Alt+Tab`, `Win+Shift+S`, `Ctrl+Shift+Esc`, etc.), **mouse buttons** (`Left`, `Right`, `Middle`, `Back`, `Forward`), **scroll wheel** (hold-to-repeat), or **media keys** (`Play/Pause`, `Volume Up/Down`, `Mute`, `Next/Prev Track`).
  - **Per-Button Turbo (Rapid Fire)** with configurable speed (`2–30 presses/sec`) and adjustable **Trigger Press Point** (`10%–95%`).
  - **Sticks → Mouse / WASD / Arrow Keys / Scroll**: Independent Left and Right Stick modes with speed and deadzone sliders and smooth sub-pixel accumulation.
  - **Interactive Key/Combo/Mouse Recorder & Searchable Action Library**: Live-lit button grid, one-click key/combo/mouse capture modal, categorized searchable action library, and one-click **Desktop Mouse Preset**.
  - **Hardware Toggle & Tray Sync**: Press **`PS/Home + Create/Back`** from anywhere to toggle Remapping ON/OFF (with release-latch protection and fullscreen overlay/tray notification), plus a quick **Remapping** checkable toggle in the System Tray menu.
- **Profile Backup Export & Import (DSFlow + NovaDock)**:
  - Export all DSFlow profiles and settings to JSON and import either DSFlow backups or existing **NovaDock** (`novadock-profiles.json` / `config.json`) backups directly from **Settings → Backup & Data**.

## What's New in v1.4.4

- **Fixed HidHide, BthPS3 & ViGEmBus Driver Downloads & Silent Install**:
  - Corrected the broken HidHide (`v1.5.230.0`) and BthPS3 (`setup-v3.2.1`) GitHub Release download URLs, added dynamic latest-release asset resolution with catalog fallback, switched to verified silent installer flags (`/exenoui /qn /norestart` for HidHide, `/qn /norestart` for ViGEmBus & BthPS3), validated PE/MSI signatures, handled UAC cancellation and reboot-required exit code (`3010`), surfaced clear status/error messages in the Drivers list, and added a **Releases** manual-download fallback button.
- **Original PS5 DualSense Studio Art in the Live Visualizer**:
  - Embedded clean, de-fringed transparent studio artwork of the original two-tone Sony PlayStation 5 DualSense controller in the Dashboard visualizer with pixel-calibrated live overlays: glowing angled RGB lightbar slits along both sides of the touchpad, 5 white Player LEDs, trapezoid multi-touch tracking dots, live analog stick deadzone/travel indicators, L2/R2 trigger meters, and pressed button glows across all themes.

## What's New in v1.4.3

- **Standard Windows Minimize to Taskbar**: Clicking **Minimize (`−`)** (or `Win + Down` / taskbar click) now strictly minimizes `DSFlow` to the taskbar so it restores in one click; only **Close (`×`)** unloads the WPF `--ui` process to the System Tray (0 MB UI RAM).
- **Native `WindowChrome` Drag-to-Restore & Aero Snap**: Replaced manual `DragMove()` title bar handlers with native WPF `WindowChrome` (`CaptionHeight="40"`, `ResizeBorderThickness="6"`, `GlassFrameThickness="0"`), enabling smooth drag-down-to-restore from maximized, native title-bar double-click, Windows 11 Aero Snap, taskbar-safe maximization, and per-DPI maximized margin compensation.

## What's New in v1.4.2

- **Stability, Concurrency & Safe Self-Updating**: Fixed HID lock-ordering hazard, isolated slow network IPC checks so the UI never freezes, cached driver registry probes, added atomic settings/profile JSON writes, and upgraded the PowerShell self-updater to rollback-safe swaps with bracket-safe paths.
- **Emulation, Rumble, Touchpad & Switch SPI Hardening**: Prevented unnecessary ViGEm pad reconnects, scoped rumble strictly to the DualSense's player slot, stopped test rumble if the UI exits mid-test, released held touchpad clicks on disconnect/exit, hardened Switch SPI factory color backup/restore, and fixed multi-controller System Tray battery display.
- **UI/UX Polish**: Added `Choose…` placeholder and `OverridesDefaultStyle` on custom ComboBoxes, replaced the system ListBox highlight in Profiles with a crisp accent ring, fixed ToggleSwitch text spacing, and added screen-reader sidebar navigation support.

## What's New in v1.4.1

- **Critical ViGEm & Virtual Device Stability Fix**:
  - Strict multi-layer Windows PnP + HID virtual device exclusion (`cfgmgr32.dll` parent tree inspection + path/manufacturer/product checks) prevents ViGEm virtual DS4/Xbox pads from ever echoing back as physical controllers.
  - Added 350ms `WM_DEVICECHANGE` debounce, per-device disconnect circuit breaker, zero-physical-device guard (auto-disconnects ViGEm when 0 physical controllers are attached), single-instance `Global\DSFlow_Daemon_Mutex`, and guaranteed `ProcessExit` / `UnhandledException` cleanup.
- **Live Controller Visualizer & Strict Per-Player Telemetry**:
  - Real-time input readers for **PlayStation** (DualSense / Edge / DS4), **Xbox** (XInput), and **Nintendo Switch** (Pro & Joy-Con L/R/Combined Pair + 6-axis IMU).
  - Strict active-player telemetry binding across Dashboard, Stick Drift Tester, and Sidebar with instant state reset on player switch and hardware-adaptive labels.
  - Accurate idle-only **Stick Drift Detection**: distinguishes **`Healthy`**, **`Active / Moving`**, and resting **`Stick Drift Detected`** with zero false warnings during normal stick movement or 360° Circularity Tests.
- **Auto-Combined Joy-Con (L + R) Pair & Drag-and-Drop Multi-Player Slots**:
  - Automatically combines Left + Right Joy-Cons into a single unified dual-stick **Player 1** with manual **Split / Combine** toggle, interactive Drag & Drop `P1–P4` slot reordering with dashed accent drop indicator, clean emulation dropdown labels, and per-row one-click **Install Driver / Install Pack** actions.
- **UI/UX Overhaul & Centralized `%AppData%\DSFlow\` Storage**:
  - Categorized **Settings & Tray** sidebar with instant search, full **Custom Accent Color** swatch studio (`+` Color Picker, Eyedropper, drag-and-drop reorder, Reset), Proposal 02 Crisp White dropdown chevrons, Modern Crisp White Glowing Pill Sliders (protected via `Themes/ControlOverrides.xaml`), and centralized `%AppData%\DSFlow\` storage for Packs & Driver installers.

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
