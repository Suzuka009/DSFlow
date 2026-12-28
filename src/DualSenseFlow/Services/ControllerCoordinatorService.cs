using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.MultiPlayer;

namespace DualSenseFlow.Services;

/// <summary>
/// Central application orchestrator tying together multi-controller HID discovery,
/// Player 1..4 connection-order slot assignment, automatic Emulation target switching,
/// RGB cycling, Adaptive Triggers, ViGEm 4-player virtual emulation, Touchpad/Gyro injection,
/// Switch SPI Flash colors, On-Demand Packs, Smart Driver Manager, and Fullscreen Overlay alerts.
/// </summary>
public sealed class ControllerCoordinatorService : IDisposable
{
    private readonly object _rumbleLock = new();
    private bool _manualRumbleActive;
    private byte _manualLeft;
    private byte _manualRight;
    private bool _lowBatteryNotified;
    private bool _criticalBatteryNotified;
    private bool _fullBatteryNotified;
    private int _lastBatteryPercent = -1;
    private BatteryChargingState _lastChargingState = BatteryChargingState.Unknown;
    private int _dualSenseAssignedSlot;
    private string _dualSenseDevicePath = string.Empty;
    private int _selectedPlayerSlot = 1;
    private bool _disposed;

    public DualSenseHidService HidService { get; }
    public RgbAnimationService RgbAnimation { get; }
    public ViGEmService ViGEm { get; }
    public TouchpadGyroService TouchpadGyro { get; }
    public ProfileStorageService ProfileStorage { get; }
    public StartupRegistryService StartupRegistry { get; }
    public PlayerSlotManager SlotManager { get; }
    public SwitchSpiColorService SwitchSpi { get; }
    public MultiControllerScannerService MultiScanner { get; }
    public ControllerPackService PackService { get; }
    public DriverManagerService DriverManager { get; }
    public BatteryOverlayService OverlayService { get; }
    public RemapperService Remapper { get; }

    public ControllerProfile ActiveProfile => ProfileStorage.ActiveProfile;
    public AppSettings Settings => ProfileStorage.Settings;
    public int SelectedPlayerSlot => _selectedPlayerSlot;

    public event Action<ControllerConnectionInfo>? ConnectionStateChanged;
    public event Action<int, BatteryChargingState>? BatteryUpdated;
    public event Action<int>? LowBatteryAlertTriggered;
    public event Action? FullBatteryAlertTriggered;
    public event Action<ControllerProfile>? ActiveProfileApplied;
    public event Action<bool, bool>? RemappingStateChanged;

    public ControllerCoordinatorService(
        DualSenseHidService hidService,
        RgbAnimationService rgbAnimation,
        ViGEmService viGEm,
        TouchpadGyroService touchpadGyro,
        ProfileStorageService profileStorage,
        StartupRegistryService startupRegistry,
        PlayerSlotManager? slotManager = null,
        SwitchSpiColorService? switchSpi = null,
        MultiControllerScannerService? multiScanner = null,
        ControllerPackService? packService = null,
        DriverManagerService? driverManager = null,
        BatteryOverlayService? overlayService = null,
        RemapperService? remapper = null)
    {
        HidService = hidService;
        RgbAnimation = rgbAnimation;
        ViGEm = viGEm;
        TouchpadGyro = touchpadGyro;
        ProfileStorage = profileStorage;
        StartupRegistry = startupRegistry;
        SlotManager = slotManager ?? new PlayerSlotManager();
        SwitchSpi = switchSpi ?? new SwitchSpiColorService(profileStorage.StorageDirectory);
        MultiScanner = multiScanner ?? new MultiControllerScannerService(
            SlotManager,
            SwitchSpi,
            hasActiveVirtualXbox: () => ViGEm.HasAnyActiveVirtualXbox());
        PackService = packService ?? new ControllerPackService();
        DriverManager = driverManager ?? new DriverManagerService(viGEm);
        OverlayService = overlayService ?? new BatteryOverlayService();
        Remapper = remapper ?? new RemapperService();

        HidService.ConnectionChanged += OnHidConnectionChanged;
        HidService.InputReceived += OnHidInputReceived;
        ViGEm.SlotGameRumbleReceived += OnViGEmGameRumbleReceived;
        MultiScanner.SecondaryControllerConnected += OnSecondaryControllerConnected;
        MultiScanner.SecondaryControllerDisconnected += OnSecondaryControllerDisconnected;
        MultiScanner.SecondaryInputReceived += OnSecondaryInputReceived;
    }

    public void Start()
    {
        StartupRegistry.MigrateLegacyEntryIfNeeded();
        Settings.StartWithWindows = StartupRegistry.IsStartWithWindowsEnabled();
        SlotManager.AutoCombineJoyConPair = Settings.AutoCombineJoyConPair;

        // Prime RGB engine with active profile (defaults to Continuous Rainbow Cycle!)
        RgbAnimation.ApplySettings(ActiveProfile.Lighting, forceImmediate: false);

        // Zero ghost virtual controllers on boot when nothing is connected
        ViGEm.DisconnectAllVirtualControllers();

        // Start background RGB timer & HID auto-detection immediately (works even when --minimized)
        RgbAnimation.Start();
        HidService.Start();
        MultiScanner.Start();
    }

    public void SelectPlayerSlot(int slotNumber)
    {
        if (slotNumber is >= 1 and <= PlayerSlotManager.MaxSlots)
        {
            _selectedPlayerSlot = slotNumber;
        }
    }

    public PlayerSlotState? GetActiveDisplaySlot()
    {
        var chosen = SlotManager.GetSlot(_selectedPlayerSlot);
        if (chosen is not null && chosen.IsConnected)
            return chosen;

        var primary = SlotManager.GetPrimaryConnectedSlot();
        if (primary is not null)
        {
            _selectedPlayerSlot = primary.SlotNumber;
            return primary;
        }

        return chosen;
    }

    private void OnHidConnectionChanged(ControllerConnectionInfo info)
    {
        if (info.IsConnected)
        {
            _lowBatteryNotified = false;
            _criticalBatteryNotified = false;
            _fullBatteryNotified = false;
            _lastBatteryPercent = -1;
            _lastChargingState = BatteryChargingState.Unknown;
            TouchpadGyro.Reset();

            var hwType = ControllerCatalog.IdentifyHardware(DualSenseConstants.VendorId, info.ProductId);
            if (hwType == ControllerHardwareType.None)
                hwType = ControllerHardwareType.DualSense;

            var slot = SlotManager.RegisterConnection(
                deviceId: info.DevicePath,
                hardwareType: hwType,
                vendorId: DualSenseConstants.VendorId,
                productId: info.ProductId,
                connectionType: info.ConnectionType,
                customName: info.ControllerName,
                macAddress: info.MacAddress,
                defaultProfileId: ActiveProfile.Id);

            int slotNum = slot?.SlotNumber ?? 1;
            _dualSenseAssignedSlot = slotNum;
            _dualSenseDevicePath = info.DevicePath;
            _selectedPlayerSlot = slotNum;

            // Auto-sync hardware Player LED to assigned Player 1..4 slot!
            ActiveProfile.Lighting.PlayerLedPreset = PlayerSlotManager.GetPlayerLedPresetForSlot(slotNum);

            if (Settings.AutoApplyProfileOnConnect)
            {
                ApplyActiveProfileToHardware();
            }
            else
            {
                RgbAnimation.ApplySettings(ActiveProfile.Lighting, forceImmediate: true);
            }

            // Auto Emulation Target: auto-detect hardware target on connect unless manual override
            EmulationTargetMode target = Settings.AutoSelectEmulationTarget
                ? (slot?.EmulationTarget ?? ControllerCatalog.GetDefaultEmulationTarget(hwType))
                : ActiveProfile.EmulationTarget;

            SlotManager.SetSlotEmulationTarget(slotNum, target, isManualOverride: false);

            ViGEm.SetSlotPhysicalConnected(slotNum, true);
            ViGEm.SetSlotEmulationTarget(slotNum, target);
            SlotManager.UpdateSlotTelemetry(slotNum, _lastBatteryPercent < 0 ? 100 : _lastBatteryPercent, _lastChargingState, ViGEm.GetSlotActiveWireMode(slotNum));
        }
        else
        {
            TouchpadGyro.Reset();
            Remapper.Reset();
            string pathToRemove = !string.IsNullOrEmpty(info.DevicePath) ? info.DevicePath : _dualSenseDevicePath;
            int removedSlot = !string.IsNullOrEmpty(pathToRemove)
                ? SlotManager.UnregisterConnection(pathToRemove)
                : 0;
            int targetSlot = removedSlot > 0 ? removedSlot : Math.Max(1, _dualSenseAssignedSlot);
            _dualSenseAssignedSlot = 0;
            _dualSenseDevicePath = string.Empty;

            // Auto-set Emulation Target to Off on disconnect so ZERO ghost virtual controllers remain
            ViGEm.SetSlotPhysicalConnected(targetSlot, false);
            EnforceZeroPhysicalDeviceGuard();
        }

        ConnectionStateChanged?.Invoke(info);
    }

    private void OnSecondaryControllerConnected(PlayerSlotState slot)
    {
        ViGEm.SetSlotPhysicalConnected(slot.SlotNumber, true);
        ViGEm.SetSlotEmulationTarget(slot.SlotNumber, slot.EmulationTarget);
        SlotManager.UpdateSlotTelemetry(slot.SlotNumber, slot.BatteryPercent > 0 ? slot.BatteryPercent : 100, slot.ChargingState, ViGEm.GetSlotActiveWireMode(slot.SlotNumber));

        if (!HidService.IsConnected)
        {
            _selectedPlayerSlot = slot.SlotNumber;
        }

        ConnectionStateChanged?.Invoke(HidService.ConnectionInfo);
    }

    private void OnSecondaryControllerDisconnected(int slotNumber)
    {
        Remapper.ReleaseAll();
        var remaining = SlotManager.GetSlot(slotNumber);
        if (remaining is not null && remaining.IsConnected)
        {
            // One half of a Combined Joy-Con Pair disconnected — keep remaining Joy-Con half active
            ViGEm.SetSlotPhysicalConnected(slotNumber, true);
            ViGEm.SetSlotEmulationTarget(slotNumber, remaining.EmulationTarget);
            SlotManager.UpdateSlotTelemetry(slotNumber, remaining.BatteryPercent, remaining.ChargingState, ViGEm.GetSlotActiveWireMode(slotNumber));
        }
        else
        {
            ViGEm.SetSlotPhysicalConnected(slotNumber, false);
            EnforceZeroPhysicalDeviceGuard();
        }
        ConnectionStateChanged?.Invoke(HidService.ConnectionInfo);
    }

    private void OnSecondaryInputReceived(int slotNumber, DualSenseInputState input)
    {
        if (slotNumber is < 1 or > PlayerSlotManager.MaxSlots)
            return;

        if (slotNumber == _selectedPlayerSlot || (!HidService.IsConnected && SlotManager.ConnectedCount <= 1))
        {
            bool comboToggled = Remapper.ProcessFrame(in input, ActiveProfile.Remapper, Settings);
            if (comboToggled)
            {
                SetRemappingEnabled(!Settings.RemappingEnabled, fromHardwareCombo: true, persist: true);
            }
        }

        if (ViGEm.IsSlotVirtualConnected(slotNumber))
        {
            ViGEm.SubmitInput(
                input,
                ActiveProfile.Sticks,
                gyroRightStickX: 0,
                gyroRightStickY: 0,
                suppressTouchpadButton: false,
                slotNumber: slotNumber);
        }
    }

    private void EnforceZeroPhysicalDeviceGuard()
    {
        if (SlotManager.ConnectedCount == 0)
        {
            ViGEm.DisconnectAllVirtualControllers();
        }
    }

    public bool ReorderPlayerSlots(int fromSlot, int toSlot)
    {
        if (!SlotManager.ReorderSlots(fromSlot, toSlot))
            return false;

        if (_selectedPlayerSlot == fromSlot)
            _selectedPlayerSlot = toSlot;
        else if (_selectedPlayerSlot == toSlot)
            _selectedPlayerSlot = fromSlot;

        SyncAllSlotsHardwareAndViGEm();
        ConnectionStateChanged?.Invoke(HidService.ConnectionInfo);
        return true;
    }

    public bool SplitJoyConPair(int slotNumber)
    {
        if (!SlotManager.SplitJoyConPair(slotNumber))
            return false;

        Settings.AutoCombineJoyConPair = false;
        ProfileStorage.SaveSettings();
        SyncAllSlotsHardwareAndViGEm();
        ConnectionStateChanged?.Invoke(HidService.ConnectionInfo);
        return true;
    }

    public bool CombineJoyConPair()
    {
        if (!SlotManager.CombineJoyConPair())
            return false;

        Settings.AutoCombineJoyConPair = true;
        ProfileStorage.SaveSettings();
        SyncAllSlotsHardwareAndViGEm();
        ConnectionStateChanged?.Invoke(HidService.ConnectionInfo);
        return true;
    }

    public void DisconnectAllVirtualControllers()
    {
        ViGEm.DisconnectAllVirtualControllers();
        foreach (var slot in SlotManager.GetAllSlotsSnapshot())
        {
            if (slot.IsConnected)
            {
                SlotManager.SetSlotEmulationTarget(slot.SlotNumber, EmulationTargetMode.Off, isManualOverride: true);
                SlotManager.UpdateSlotTelemetry(slot.SlotNumber, slot.BatteryPercent, slot.ChargingState, VirtualControllerMode.Off);
            }
        }
    }

    private void SyncAllSlotsHardwareAndViGEm()
    {
        var all = SlotManager.GetAllSlotsSnapshot();
        _dualSenseAssignedSlot = 0;

        foreach (var slot in all)
        {
            if (slot.IsConnected)
            {
                if (!string.IsNullOrEmpty(_dualSenseDevicePath) &&
                    string.Equals(slot.DeviceId, _dualSenseDevicePath, StringComparison.OrdinalIgnoreCase))
                {
                    _dualSenseAssignedSlot = slot.SlotNumber;
                    ActiveProfile.Lighting.PlayerLedPreset = PlayerSlotManager.GetPlayerLedPresetForSlot(slot.SlotNumber);
                    ApplyLightingChanges(persist: false);
                }

                ViGEm.SetSlotPhysicalConnected(slot.SlotNumber, true);
                ViGEm.SetSlotEmulationTarget(slot.SlotNumber, slot.EmulationTarget);
                SlotManager.UpdateSlotTelemetry(slot.SlotNumber, slot.BatteryPercent, slot.ChargingState, ViGEm.GetSlotActiveWireMode(slot.SlotNumber));
            }
            else
            {
                ViGEm.SetSlotPhysicalConnected(slot.SlotNumber, false);
            }
        }

        MultiScanner.RefreshAllSwitchPlayerLeds();
        EnforceZeroPhysicalDeviceGuard();
    }

    private void OnHidInputReceived(DualSenseInputState input)
    {
        var profile = ActiveProfile;
        int slotNum = _dualSenseAssignedSlot > 0 ? _dualSenseAssignedSlot : 1;

        if (!string.IsNullOrEmpty(_dualSenseDevicePath))
        {
            SlotManager.UpdateDeviceInput(_dualSenseDevicePath, input, HidService.PacketsReceived, HidService.PollingRateHz);
        }

        // 1. Touchpad Mouse + Gyro Aiming (zero-compromise input latency)
        var (gyroStickX, gyroStickY) = TouchpadGyro.ProcessFrame(input, profile.Touchpad, profile.Gyro);

        // 1b. Keyboard / Mouse / Combo / Turbo / Stick Remapper (NovaDock engine)
        if (slotNum == _selectedPlayerSlot || SlotManager.ConnectedCount <= 1)
        {
            bool comboToggled = Remapper.ProcessFrame(in input, profile.Remapper, Settings);
            if (comboToggled)
            {
                SetRemappingEnabled(!Settings.RemappingEnabled, fromHardwareCombo: true, persist: true);
            }
        }

        // 2. Virtual Controller Emulation for this player's independent slot
        if (ViGEm.IsSlotVirtualConnected(slotNum))
        {
            ViGEm.SubmitInput(
                input,
                profile.Sticks,
                gyroStickX,
                gyroStickY,
                suppressTouchpadButton: profile.Touchpad.EnableTouchpadMouse,
                slotNumber: slotNum);
        }

        // 3. Battery monitoring, Dynamic Tray Icon, and Fullscreen Overlay Toasts
        if (input.IsFullReport &&
            (input.BatteryPercent != _lastBatteryPercent || input.ChargingState != _lastChargingState))
        {
            _lastBatteryPercent = input.BatteryPercent;
            _lastChargingState = input.ChargingState;

            SlotManager.UpdateSlotTelemetry(slotNum, input.BatteryPercent, input.ChargingState, ViGEm.GetSlotActiveWireMode(slotNum));
            RgbAnimation.UpdateBatteryInfo(input.BatteryPercent, input.ChargingState);
            BatteryUpdated?.Invoke(input.BatteryPercent, input.ChargingState);

            string controllerLabel = HidService.ConnectionInfo.ControllerName;

            if (input.ChargingState == BatteryChargingState.Discharging)
            {
                _fullBatteryNotified = false;

                if (Settings.EnableLowBatteryNotifications && input.BatteryPercent > 0)
                {
                    if (!_criticalBatteryNotified && input.BatteryPercent <= Settings.CriticalBatteryThresholdPercent)
                    {
                        _criticalBatteryNotified = true;
                        _lowBatteryNotified = true;
                        LowBatteryAlertTriggered?.Invoke(input.BatteryPercent);
                        OverlayService.ShowOverlayToast(
                            $"{controllerLabel} — Critical Battery ({input.BatteryPercent}%)",
                            "Connect USB-C immediately to avoid disconnect.",
                            input.BatteryPercent,
                            Settings,
                            isWarning: true);
                    }
                    else if (!_lowBatteryNotified && input.BatteryPercent <= Settings.LowBatteryThresholdPercent)
                    {
                        _lowBatteryNotified = true;
                        LowBatteryAlertTriggered?.Invoke(input.BatteryPercent);
                        OverlayService.ShowOverlayToast(
                            $"{controllerLabel} — Low Battery ({input.BatteryPercent}%)",
                            "Plug in via USB-C to recharge your controller.",
                            input.BatteryPercent,
                            Settings,
                            isWarning: true);
                    }
                }
            }
            else if (input.ChargingState == BatteryChargingState.Full ||
                     (input.ChargingState == BatteryChargingState.Charging && input.BatteryPercent >= 100))
            {
                _lowBatteryNotified = false;
                _criticalBatteryNotified = false;

                if (Settings.NotifyOnFullCharge && !_fullBatteryNotified)
                {
                    _fullBatteryNotified = true;
                    FullBatteryAlertTriggered?.Invoke();
                    OverlayService.ShowOverlayToast(
                        $"{controllerLabel} — Fully Charged (100%)",
                        "Battery is at 100%. Ready for wireless play.",
                        100,
                        Settings,
                        isWarning: false);
                }
            }
            else if (input.ChargingState == BatteryChargingState.Charging ||
                     input.BatteryPercent > Settings.LowBatteryThresholdPercent + 5)
            {
                _lowBatteryNotified = false;
                _criticalBatteryNotified = false;
            }
        }
    }

    private void OnViGEmGameRumbleReceived(int slotNumber, byte largeMotor, byte smallMotor)
    {
        // Only the virtual pad in the DualSense's own player slot may drive its motors
        if (slotNumber != (_dualSenseAssignedSlot > 0 ? _dualSenseAssignedSlot : 1))
            return;

        var haptics = ActiveProfile.Haptics;
        if (!haptics.ForwardEmulatedRumble)
            return;

        lock (_rumbleLock)
        {
            if (_manualRumbleActive)
                return;
        }

        double scale = Math.Clamp(haptics.MasterIntensityPercent / 100.0, 0.0, 1.0);
        byte left = (byte)Math.Clamp((int)Math.Round(largeMotor * scale), 0, 255);
        byte right = (byte)Math.Clamp((int)Math.Round(smallMotor * scale), 0, 255);

        HidService.SetRumble(left, right, haptics.UseImprovedRumble);
    }

    public void SwitchProfile(string profileId)
    {
        if (!ProfileStorage.SetActiveProfile(profileId))
            return;

        Remapper.ReleaseAll();
        ApplyActiveProfileToHardware();
        int slotNum = GetActiveDisplaySlot()?.SlotNumber ?? 1;
        if (SlotManager.ConnectedCount > 0)
        {
            SetEmulationTarget(ActiveProfile.EmulationTarget, slotNum, persist: false);
        }
        ActiveProfileApplied?.Invoke(ActiveProfile);
    }

    public bool SetRemappingEnabled(bool enabled, bool fromHardwareCombo = false, bool persist = true)
    {
        Settings.RemappingEnabled = enabled;
        Remapper.ReleaseAll();

        if (persist)
            ProfileStorage.SaveSettings();

        if (fromHardwareCombo && Settings.EnableFullscreenOverlayToast)
        {
            var slot = GetActiveDisplaySlot();
            int pct = slot?.IsConnected == true ? Math.Max(1, slot.BatteryPercent) : 100;
            OverlayService.ShowOverlayToast(
                enabled ? $"Remapping ON — {ActiveProfile.Name}" : "Remapping OFF",
                enabled
                    ? "Active via PS/Home + Create/Back combo. Press again to disable."
                    : "Controller restored to normal input via PS/Home + Create/Back.",
                pct,
                Settings,
                isWarning: false);
        }

        RemappingStateChanged?.Invoke(enabled, fromHardwareCombo);
        return enabled;
    }

    public void ApplyActiveProfileToHardware()
    {
        var profile = ActiveProfile;
        RgbAnimation.ApplySettings(profile.Lighting, forceImmediate: false);
        var initialColor = RgbAnimation.ComputeImmediateColor();

        if (HidService.IsConnected)
        {
            HidService.ApplyProfileHardwareState(profile, initialColor);
        }
    }

    public void ApplyLightingChanges(bool persist = true)
    {
        var lighting = ActiveProfile.Lighting;
        RgbAnimation.ApplySettings(lighting, forceImmediate: true);

        if (HidService.IsConnected)
        {
            HidService.SetPlayerLeds(
                lighting.ResolvePlayerLedMask(),
                lighting.PlayerLedBrightness,
                lighting.PlayerLedsInstant);
            HidService.SetMuteLed(lighting.MuteLedMode);
        }

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyQuickLedPreset(LedMode mode, RgbColor? staticColor = null)
    {
        var lighting = ActiveProfile.Lighting;
        lighting.Mode = mode;
        if (staticColor.HasValue)
        {
            lighting.StaticRed = staticColor.Value.R;
            lighting.StaticGreen = staticColor.Value.G;
            lighting.StaticBlue = staticColor.Value.B;
        }
        if (mode is LedMode.RainbowCycle or LedMode.Breathing)
        {
            RgbAnimation.IsPaused = false;
        }

        ApplyLightingChanges(persist: true);
        ActiveProfileApplied?.Invoke(ActiveProfile);
    }

    public bool ToggleRgbPause() => RgbAnimation.TogglePause();

    public void ApplyLeftTrigger(bool persist = true)
    {
        if (HidService.IsConnected)
            HidService.SetLeftTrigger(ActiveProfile.LeftTrigger);

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyRightTrigger(bool persist = true)
    {
        if (HidService.IsConnected)
            HidService.SetRightTrigger(ActiveProfile.RightTrigger);

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyBothTriggers(bool persist = true)
    {
        if (HidService.IsConnected)
            HidService.SetTriggers(ActiveProfile.LeftTrigger, ActiveProfile.RightTrigger);

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyHapticsSettings(bool persist = true)
    {
        var h = ActiveProfile.Haptics;
        if (HidService.IsConnected)
        {
            HidService.SetAttenuation(h.RumbleAttenuation, h.TriggerAttenuation);
        }

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void SetManualTestRumble(byte leftHeavy, byte rightLight)
    {
        lock (_rumbleLock)
        {
            _manualLeft = leftHeavy;
            _manualRight = rightLight;
            _manualRumbleActive = leftHeavy > 0 || rightLight > 0;
        }

        var h = ActiveProfile.Haptics;
        double scale = Math.Clamp(h.MasterIntensityPercent / 100.0, 0.0, 1.0);
        byte scaledL = (byte)Math.Clamp((int)Math.Round(leftHeavy * scale), 0, 255);
        byte scaledR = (byte)Math.Clamp((int)Math.Round(rightLight * scale), 0, 255);
        HidService.SetRumble(scaledL, scaledR, h.UseImprovedRumble, force: true);
    }

    public void StopManualTestRumble()
    {
        lock (_rumbleLock)
        {
            _manualRumbleActive = false;
            _manualLeft = 0;
            _manualRight = 0;
        }
        HidService.SetRumble(0, 0, ActiveProfile.Haptics.UseImprovedRumble, force: true);
    }

    public void SetEmulationMode(VirtualControllerMode mode, bool persist = true) =>
        SetEmulationTarget(ControllerCatalog.FromLegacyViGEmMode(mode), _selectedPlayerSlot, persist);

    public void SetEmulationTarget(EmulationTargetMode target, int slotNumber = 1, bool persist = true)
    {
        var slot = SlotManager.GetSlot(slotNumber);
        if (slot is null || !slot.IsConnected)
        {
            // Keep Off when no physical controller is connected in this slot (zero ghost virtual pads)
            ViGEm.SetSlotEmulationTarget(Math.Clamp(slotNumber, 1, PlayerSlotManager.MaxSlots), EmulationTargetMode.Off);
            return;
        }

        SlotManager.SetSlotEmulationTarget(slotNumber, target, isManualOverride: true);
        ViGEm.SetSlotEmulationTarget(slotNumber, target);
        SlotManager.UpdateSlotTelemetry(slotNumber, slot.BatteryPercent, slot.ChargingState, ViGEm.GetSlotActiveWireMode(slotNumber));

        if (slotNumber == _selectedPlayerSlot || slotNumber == _dualSenseAssignedSlot)
        {
            ActiveProfile.EmulationTarget = target;
            ActiveProfile.EmulationMode = ControllerCatalog.ToUnderlyingViGEmMode(target);
            if (persist)
                ProfileStorage.SaveProfile(ActiveProfile);
        }
    }

    public (bool Success, string Message) ApplySwitchColorsForSlot(int slotNumber, SwitchControllerColors colors)
    {
        var slot = SlotManager.GetSlot(slotNumber);
        if (slot is null || !slot.IsConnected || !slot.Capabilities.HasSwitchSpiColors)
            return (false, "Connect a Nintendo Switch Joy-Con or Pro Controller first.");

        var (ok, msg) = SwitchSpi.ApplyColorsToSpiFlash(slot.DeviceId, colors);
        if (ok)
        {
            SlotManager.UpdateSwitchColors(slotNumber, colors);
        }
        return (ok, msg);
    }

    public (bool Success, SwitchControllerColors Colors, string Message) ResetSwitchColorsForSlot(int slotNumber)
    {
        var slot = SlotManager.GetSlot(slotNumber);
        if (slot is null || !slot.IsConnected || !slot.Capabilities.HasSwitchSpiColors)
            return (false, SwitchControllerColors.DefaultProController, "Connect a Nintendo Switch Joy-Con or Pro Controller first.");

        var (ok, restored, msg) = SwitchSpi.ResetToFactoryColors(slot.DeviceId, slot.HardwareType);
        SlotManager.UpdateSwitchColors(slotNumber, restored);
        return (ok, restored, msg);
    }

    public void PreviewOverlayToast()
    {
        var slot = GetActiveDisplaySlot();
        string name = slot?.IsConnected == true ? slot.ControllerName : "PS5 DualSense";
        int pct = slot?.IsConnected == true ? Math.Max(1, slot.BatteryPercent) : 20;
        OverlayService.ShowOverlayToast(
            $"{name} — Battery Preview ({pct}%)",
            "Fullscreen click-through overlay • Zero focus stealing.",
            pct,
            Settings,
            isWarning: pct <= Settings.LowBatteryThresholdPercent);
    }

    public void SaveActiveProfile() => ProfileStorage.SaveProfile(ActiveProfile);

    public void ShutdownCleanly()
    {
        MultiScanner.Dispose();
        Remapper.Reset();
        TouchpadGyro.Reset();
        OverlayService.Dispose();
        RgbAnimation.Dispose();
        if (Settings.ResetControllerOnExit && HidService.IsConnected)
        {
            HidService.ResetControllerCleanly();
        }
        ViGEm.Dispose();
        HidService.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        HidService.ConnectionChanged -= OnHidConnectionChanged;
        HidService.InputReceived -= OnHidInputReceived;
        ViGEm.SlotGameRumbleReceived -= OnViGEmGameRumbleReceived;
        MultiScanner.SecondaryControllerConnected -= OnSecondaryControllerConnected;
        MultiScanner.SecondaryControllerDisconnected -= OnSecondaryControllerDisconnected;
        MultiScanner.SecondaryInputReceived -= OnSecondaryInputReceived;
        ShutdownCleanly();
    }
}
