using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.MultiPlayer;

public sealed class PlayerSlotState
{
    public int SlotNumber { get; set; } // 1..4
    public string DeviceId { get; set; } = string.Empty;
    public string SecondaryDeviceId { get; set; } = string.Empty; // Right Joy-Con when combined
    public ControllerHardwareType HardwareType { get; set; } = ControllerHardwareType.None;
    public ControllerFamily Family => ControllerCatalog.GetFamily(HardwareType);
    public string ControllerName { get; set; } = "No Controller";
    public ConnectionType ConnectionType { get; set; } = ConnectionType.Disconnected;
    public int VendorId { get; set; }
    public int ProductId { get; set; }
    public string MacAddress { get; set; } = string.Empty;
    public int BatteryPercent { get; set; }
    public BatteryChargingState ChargingState { get; set; } = BatteryChargingState.Unknown;
    public string ProfileId { get; set; } = "default-rainbow";
    public EmulationTargetMode EmulationTarget { get; set; } = EmulationTargetMode.Off;
    public bool HasManualEmulationOverride { get; set; }
    public VirtualControllerMode ActiveVirtualTarget { get; set; } = VirtualControllerMode.Off;
    public SwitchControllerColors? SwitchColors { get; set; }
    public DualSenseInputState LatestInput { get; set; } = DualSenseInputState.Neutral;
    public DualSenseInputState LeftHalfInput { get; set; } = DualSenseInputState.Neutral;
    public DualSenseInputState RightHalfInput { get; set; } = DualSenseInputState.Neutral;
    public long PacketsReceived { get; set; }
    public double PollingRateHz { get; set; }

    public ControllerCapabilities Capabilities => ControllerCatalog.ForHardware(HardwareType);
    public bool IsConnected => HardwareType != ControllerHardwareType.None && !string.IsNullOrEmpty(DeviceId);
    public bool IsCombinedJoyConPair =>
        HardwareType == ControllerHardwareType.SwitchJoyConDual &&
        !string.IsNullOrEmpty(DeviceId) &&
        !string.IsNullOrEmpty(SecondaryDeviceId);
}

/// <summary>
/// Manages up to 4 connected controllers with strict connection-order Player 1..4 slot assignment,
/// automatic Joy-Con (L + R) pairing into a single Combined Joy-Con Pair slot (with manual split/combine),
/// drag-and-drop slot reordering, per-player live input telemetry, and zero-ghost disconnect cleanup.
/// </summary>
public sealed class PlayerSlotManager
{
    public const int MaxSlots = 4;

    private readonly object _lock = new();
    private readonly PlayerSlotState[] _slots;

    public bool AutoCombineJoyConPair { get; set; } = true;

    public PlayerSlotManager()
    {
        _slots = new PlayerSlotState[MaxSlots];
        for (int i = 0; i < MaxSlots; i++)
        {
            _slots[i] = new PlayerSlotState { SlotNumber = i + 1 };
        }
    }

    public PlayerSlotState? RegisterConnection(
        string deviceId,
        ControllerHardwareType hardwareType,
        int vendorId,
        int productId,
        ConnectionType connectionType,
        string? customName = null,
        string? macAddress = null,
        string? defaultProfileId = null)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || hardwareType == ControllerHardwareType.None)
            return null;

        lock (_lock)
        {
            // Already assigned (primary or combined secondary)? Update metadata in place.
            var existing = FindSlotByDeviceIdLocked(deviceId);
            if (existing is not null)
            {
                if (!existing.IsCombinedJoyConPair)
                {
                    existing.HardwareType = hardwareType;
                    existing.VendorId = vendorId;
                    existing.ProductId = productId;
                    existing.ConnectionType = connectionType;
                    existing.ControllerName = string.IsNullOrWhiteSpace(customName)
                        ? ControllerCatalog.GetDisplayName(hardwareType)
                        : customName;
                }
                if (!string.IsNullOrWhiteSpace(macAddress))
                    existing.MacAddress = macAddress;
                return existing;
            }

            // Auto-Combine Joy-Con (L + R) into a single Combined Joy-Con Pair slot!
            if (AutoCombineJoyConPair &&
                hardwareType is ControllerHardwareType.SwitchJoyConLeft or ControllerHardwareType.SwitchJoyConRight)
            {
                var partnerType = hardwareType == ControllerHardwareType.SwitchJoyConLeft
                    ? ControllerHardwareType.SwitchJoyConRight
                    : ControllerHardwareType.SwitchJoyConLeft;

                var partnerSlot = _slots.FirstOrDefault(s =>
                    s.IsConnected && s.HardwareType == partnerType && string.IsNullOrEmpty(s.SecondaryDeviceId));

                if (partnerSlot is not null)
                {
                    // Ensure Left is always DeviceId and Right is always SecondaryDeviceId for clean merging
                    string leftId = hardwareType == ControllerHardwareType.SwitchJoyConLeft ? deviceId : partnerSlot.DeviceId;
                    string rightId = hardwareType == ControllerHardwareType.SwitchJoyConRight ? deviceId : partnerSlot.DeviceId;
                    string leftColor = hardwareType == ControllerHardwareType.SwitchJoyConLeft
                        ? SwitchControllerColors.DefaultJoyConLeft.BodyHex
                        : (partnerSlot.SwitchColors?.BodyHex ?? SwitchControllerColors.DefaultJoyConLeft.BodyHex);
                    string rightColor = hardwareType == ControllerHardwareType.SwitchJoyConRight
                        ? SwitchControllerColors.DefaultJoyConRight.BodyHex
                        : (partnerSlot.SwitchColors?.BodyHex ?? SwitchControllerColors.DefaultJoyConRight.BodyHex);

                    partnerSlot.DeviceId = leftId;
                    partnerSlot.SecondaryDeviceId = rightId;
                    partnerSlot.HardwareType = ControllerHardwareType.SwitchJoyConDual;
                    partnerSlot.ControllerName = "Combined Joy-Con Pair";
                    partnerSlot.EmulationTarget = EmulationTargetMode.SwitchJoyConDual;
                    partnerSlot.HasManualEmulationOverride = false;
                    partnerSlot.SwitchColors = new SwitchControllerColors(leftColor, "#1E1E22", leftColor, rightColor);
                    return partnerSlot;
                }
            }

            // Assign lowest free slot (strictly Player 1 -> Player 2 -> Player 3 -> Player 4)
            var freeSlot = _slots.FirstOrDefault(s => !s.IsConnected);
            if (freeSlot is null)
                return null;

            freeSlot.DeviceId = deviceId;
            freeSlot.SecondaryDeviceId = string.Empty;
            freeSlot.HardwareType = hardwareType;
            freeSlot.VendorId = vendorId;
            freeSlot.ProductId = productId;
            freeSlot.ConnectionType = connectionType;
            freeSlot.ControllerName = string.IsNullOrWhiteSpace(customName)
                ? ControllerCatalog.GetDisplayName(hardwareType)
                : customName;
            freeSlot.MacAddress = macAddress ?? string.Empty;
            freeSlot.ProfileId = string.IsNullOrWhiteSpace(defaultProfileId) ? "default-rainbow" : defaultProfileId;
            freeSlot.HasManualEmulationOverride = false;
            freeSlot.EmulationTarget = ControllerCatalog.GetDefaultEmulationTarget(hardwareType);
            freeSlot.ActiveVirtualTarget = VirtualControllerMode.Off;
            freeSlot.LatestInput = DualSenseInputState.Neutral;
            freeSlot.LeftHalfInput = DualSenseInputState.Neutral;
            freeSlot.RightHalfInput = DualSenseInputState.Neutral;
            freeSlot.PacketsReceived = 0;
            freeSlot.PollingRateHz = 0;
            freeSlot.SwitchColors = ControllerCatalog.ForHardware(hardwareType).HasSwitchSpiColors
                ? SwitchControllerColors.DefaultFor(hardwareType)
                : null;

            return freeSlot;
        }
    }

    /// <summary>
    /// Unregisters a disconnected controller. If one half of a Combined Joy-Con Pair disconnects,
    /// cleanly degrades that slot back to the remaining single Joy-Con instead of dropping both.
    /// When the slot becomes empty, resets EmulationTarget strictly to Off.
    /// </summary>
    public int UnregisterConnection(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return 0;

        lock (_lock)
        {
            var slot = FindSlotByDeviceIdLocked(deviceId);
            if (slot is null)
                return 0;

            int slotNum = slot.SlotNumber;

            if (slot.IsCombinedJoyConPair)
            {
                bool leftDisconnected = string.Equals(slot.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase);
                if (leftDisconnected)
                {
                    slot.DeviceId = slot.SecondaryDeviceId;
                    slot.SecondaryDeviceId = string.Empty;
                    slot.HardwareType = ControllerHardwareType.SwitchJoyConRight;
                    slot.ProductId = 0x2007;
                    slot.ControllerName = ControllerCatalog.GetDisplayName(ControllerHardwareType.SwitchJoyConRight);
                    slot.EmulationTarget = EmulationTargetMode.SwitchJoyConRight;
                    slot.LeftHalfInput = DualSenseInputState.Neutral;
                    slot.LatestInput = slot.RightHalfInput;
                    if (slot.SwitchColors is not null)
                        slot.SwitchColors = slot.SwitchColors with { BodyHex = slot.SwitchColors.RightGripHex };
                }
                else
                {
                    slot.SecondaryDeviceId = string.Empty;
                    slot.HardwareType = ControllerHardwareType.SwitchJoyConLeft;
                    slot.ProductId = 0x2006;
                    slot.ControllerName = ControllerCatalog.GetDisplayName(ControllerHardwareType.SwitchJoyConLeft);
                    slot.EmulationTarget = EmulationTargetMode.SwitchJoyConLeft;
                    slot.RightHalfInput = DualSenseInputState.Neutral;
                    slot.LatestInput = slot.LeftHalfInput;
                    if (slot.SwitchColors is not null)
                        slot.SwitchColors = slot.SwitchColors with { BodyHex = slot.SwitchColors.LeftGripHex };
                }
                return slotNum;
            }

            ResetSlotLocked(slot);
            return slotNum;
        }
    }

    /// <summary>
    /// Splits a Combined Joy-Con Pair into two independent Player slots (Left + Right).
    /// </summary>
    public bool SplitJoyConPair(int combinedSlotNumber)
    {
        lock (_lock)
        {
            var combined = GetSlotLocked(combinedSlotNumber);
            if (combined is null || !combined.IsCombinedJoyConPair)
                return false;

            var freeSlot = _slots.FirstOrDefault(s => !s.IsConnected);
            if (freeSlot is null)
                return false;

            AutoCombineJoyConPair = false;

            string rightId = combined.SecondaryDeviceId;
            string leftColor = combined.SwitchColors?.LeftGripHex ?? SwitchControllerColors.DefaultJoyConLeft.BodyHex;
            string rightColor = combined.SwitchColors?.RightGripHex ?? SwitchControllerColors.DefaultJoyConRight.BodyHex;
            string btnColor = combined.SwitchColors?.ButtonsHex ?? "#1E1E22";

            // Original slot stays Left Joy-Con
            combined.SecondaryDeviceId = string.Empty;
            combined.HardwareType = ControllerHardwareType.SwitchJoyConLeft;
            combined.ProductId = 0x2006;
            combined.ControllerName = ControllerCatalog.GetDisplayName(ControllerHardwareType.SwitchJoyConLeft);
            combined.EmulationTarget = EmulationTargetMode.SwitchJoyConLeft;
            combined.SwitchColors = new SwitchControllerColors(leftColor, btnColor, leftColor, leftColor);
            combined.LatestInput = combined.LeftHalfInput;

            // Free slot becomes Right Joy-Con
            freeSlot.DeviceId = rightId;
            freeSlot.SecondaryDeviceId = string.Empty;
            freeSlot.HardwareType = ControllerHardwareType.SwitchJoyConRight;
            freeSlot.VendorId = ControllerCatalog.NintendoVendorId;
            freeSlot.ProductId = 0x2007;
            freeSlot.ConnectionType = combined.ConnectionType;
            freeSlot.ControllerName = ControllerCatalog.GetDisplayName(ControllerHardwareType.SwitchJoyConRight);
            freeSlot.ProfileId = combined.ProfileId;
            freeSlot.EmulationTarget = EmulationTargetMode.SwitchJoyConRight;
            freeSlot.SwitchColors = new SwitchControllerColors(rightColor, btnColor, rightColor, rightColor);
            freeSlot.LatestInput = combined.RightHalfInput;
            freeSlot.RightHalfInput = combined.RightHalfInput;
            return true;
        }
    }

    /// <summary>
    /// Combines separate connected Left &amp; Right Joy-Cons into one Combined Joy-Con Pair slot.
    /// </summary>
    public bool CombineJoyConPair()
    {
        lock (_lock)
        {
            AutoCombineJoyConPair = true;
            var leftSlot = _slots.FirstOrDefault(s => s.IsConnected && s.HardwareType == ControllerHardwareType.SwitchJoyConLeft);
            var rightSlot = _slots.FirstOrDefault(s => s.IsConnected && s.HardwareType == ControllerHardwareType.SwitchJoyConRight);
            if (leftSlot is null || rightSlot is null)
                return false;

            // Keep whichever slot has the lower Player number (e.g. P1)
            var target = leftSlot.SlotNumber < rightSlot.SlotNumber ? leftSlot : rightSlot;
            var cleared = ReferenceEquals(target, leftSlot) ? rightSlot : leftSlot;

            string leftId = leftSlot.DeviceId;
            string rightId = rightSlot.DeviceId;
            string leftColor = leftSlot.SwitchColors?.BodyHex ?? SwitchControllerColors.DefaultJoyConLeft.BodyHex;
            string rightColor = rightSlot.SwitchColors?.BodyHex ?? SwitchControllerColors.DefaultJoyConRight.BodyHex;
            string btnColor = leftSlot.SwitchColors?.ButtonsHex ?? "#1E1E22";

            target.DeviceId = leftId;
            target.SecondaryDeviceId = rightId;
            target.HardwareType = ControllerHardwareType.SwitchJoyConDual;
            target.ControllerName = "Combined Joy-Con Pair";
            target.EmulationTarget = EmulationTargetMode.SwitchJoyConDual;
            target.SwitchColors = new SwitchControllerColors(leftColor, btnColor, leftColor, rightColor);
            target.LeftHalfInput = leftSlot.LatestInput;
            target.RightHalfInput = rightSlot.LatestInput;
            target.LatestInput = UniversalHidInputParser.MergeJoyConPair(target.LeftHalfInput, target.RightHalfInput);

            ResetSlotLocked(cleared);
            return true;
        }
    }

    public bool HasSeparableJoyConPair()
    {
        lock (_lock)
        {
            return _slots.Any(s => s.IsCombinedJoyConPair);
        }
    }

    public bool HasCombinableJoyCons()
    {
        lock (_lock)
        {
            return _slots.Any(s => s.IsConnected && s.HardwareType == ControllerHardwareType.SwitchJoyConLeft) &&
                   _slots.Any(s => s.IsConnected && s.HardwareType == ControllerHardwareType.SwitchJoyConRight);
        }
    }

    /// <summary>
    /// Swaps/reorders two Player slots (1..4) via Drag &amp; Drop while preserving their slot numbers 1..4.
    /// </summary>
    public bool ReorderSlots(int fromSlotNumber, int toSlotNumber)
    {
        if (fromSlotNumber is < 1 or > MaxSlots || toSlotNumber is < 1 or > MaxSlots || fromSlotNumber == toSlotNumber)
            return false;

        lock (_lock)
        {
            int fromIdx = fromSlotNumber - 1;
            int toIdx = toSlotNumber - 1;

            (_slots[fromIdx], _slots[toIdx]) = (_slots[toIdx], _slots[fromIdx]);
            _slots[fromIdx].SlotNumber = fromSlotNumber;
            _slots[toIdx].SlotNumber = toSlotNumber;
            return true;
        }
    }

    public int FindSlotNumberByDeviceId(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return 0;
        lock (_lock)
        {
            return FindSlotByDeviceIdLocked(deviceId)?.SlotNumber ?? 0;
        }
    }

    public void UpdateDeviceInput(string deviceId, in DualSenseInputState input, long packetsReceived, double pollingRateHz)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;
        lock (_lock)
        {
            var slot = FindSlotByDeviceIdLocked(deviceId);
            if (slot is null || !slot.IsConnected) return;

            if (slot.IsCombinedJoyConPair)
            {
                if (string.Equals(slot.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
                    slot.LeftHalfInput = input;
                else
                    slot.RightHalfInput = input;

                slot.LatestInput = UniversalHidInputParser.MergeJoyConPair(slot.LeftHalfInput, slot.RightHalfInput);
            }
            else
            {
                slot.LatestInput = input;
            }

            if (input.IsFullReport)
            {
                slot.BatteryPercent = input.BatteryPercent;
                slot.ChargingState = input.ChargingState;
            }
            slot.PacketsReceived = packetsReceived;
            slot.PollingRateHz = pollingRateHz;
        }
    }

    public bool SetSlotEmulationTarget(int slotNumber, EmulationTargetMode target, bool isManualOverride = true)
    {
        lock (_lock)
        {
            var slot = GetSlotLocked(slotNumber);
            if (slot is null)
                return false;

            if (!slot.IsConnected)
            {
                slot.EmulationTarget = EmulationTargetMode.Off;
                slot.HasManualEmulationOverride = false;
                return false;
            }

            slot.EmulationTarget = target;
            slot.HasManualEmulationOverride = isManualOverride;
            return true;
        }
    }

    public bool SetSlotProfile(int slotNumber, string profileId)
    {
        lock (_lock)
        {
            var slot = GetSlotLocked(slotNumber);
            if (slot is null || string.IsNullOrWhiteSpace(profileId))
                return false;
            slot.ProfileId = profileId;
            return true;
        }
    }

    public void UpdateSlotTelemetry(int slotNumber, int batteryPercent, BatteryChargingState charging, VirtualControllerMode activeVirtual)
    {
        lock (_lock)
        {
            var slot = GetSlotLocked(slotNumber);
            if (slot is null || !slot.IsConnected)
                return;
            slot.BatteryPercent = Math.Clamp(batteryPercent, 0, 100);
            slot.ChargingState = charging;
            slot.ActiveVirtualTarget = activeVirtual;
        }
    }

    public void UpdateSwitchColors(int slotNumber, SwitchControllerColors colors)
    {
        lock (_lock)
        {
            var slot = GetSlotLocked(slotNumber);
            if (slot is null || !slot.IsConnected)
                return;
            slot.SwitchColors = colors;
        }
    }

    public void UpdateSwitchHalfColor(string deviceId, SwitchControllerColors colors)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;
        lock (_lock)
        {
            var slot = FindSlotByDeviceIdLocked(deviceId);
            if (slot is null || !slot.IsConnected) return;

            if (slot.IsCombinedJoyConPair)
            {
                var cur = slot.SwitchColors ?? SwitchControllerColors.DefaultJoyConDual;
                bool isLeft = string.Equals(slot.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase);
                slot.SwitchColors = isLeft
                    ? cur with { BodyHex = colors.BodyHex, LeftGripHex = colors.BodyHex, ButtonsHex = colors.ButtonsHex }
                    : cur with { RightGripHex = colors.BodyHex };
            }
            else
            {
                slot.SwitchColors = colors;
            }
        }
    }

    public PlayerSlotState? GetSlot(int slotNumber)
    {
        lock (_lock)
        {
            return GetSlotLocked(slotNumber);
        }
    }

    public PlayerSlotState? GetPrimaryConnectedSlot()
    {
        lock (_lock)
        {
            return _slots.FirstOrDefault(s => s.IsConnected);
        }
    }

    public int ConnectedCount
    {
        get
        {
            lock (_lock)
            {
                return _slots.Count(s => s.IsConnected);
            }
        }
    }

    public IReadOnlyList<PlayerSlotState> GetAllSlotsSnapshot()
    {
        lock (_lock)
        {
            return _slots.Select(s => new PlayerSlotState
            {
                SlotNumber = s.SlotNumber,
                DeviceId = s.DeviceId,
                SecondaryDeviceId = s.SecondaryDeviceId,
                HardwareType = s.HardwareType,
                ControllerName = s.ControllerName,
                ConnectionType = s.ConnectionType,
                VendorId = s.VendorId,
                ProductId = s.ProductId,
                MacAddress = s.MacAddress,
                BatteryPercent = s.BatteryPercent,
                ChargingState = s.ChargingState,
                ProfileId = s.ProfileId,
                EmulationTarget = s.IsConnected ? s.EmulationTarget : EmulationTargetMode.Off,
                HasManualEmulationOverride = s.HasManualEmulationOverride,
                ActiveVirtualTarget = s.IsConnected ? s.ActiveVirtualTarget : VirtualControllerMode.Off,
                SwitchColors = s.SwitchColors,
                LatestInput = s.IsConnected ? s.LatestInput : DualSenseInputState.Neutral,
                PacketsReceived = s.IsConnected ? s.PacketsReceived : 0,
                PollingRateHz = s.IsConnected ? s.PollingRateHz : 0
            }).ToList();
        }
    }

    public static PlayerLedPreset GetPlayerLedPresetForSlot(int slotNumber) => slotNumber switch
    {
        1 => PlayerLedPreset.Player1,
        2 => PlayerLedPreset.Player2,
        3 => PlayerLedPreset.Player3,
        4 => PlayerLedPreset.Player4,
        _ => PlayerLedPreset.Off
    };

    public static byte GetSwitchPlayerLedBitmask(int slotNumber) => slotNumber switch
    {
        1 => 0x01,
        2 => 0x03,
        3 => 0x07,
        4 => 0x0F,
        _ => 0x00
    };

    private PlayerSlotState? FindSlotByDeviceIdLocked(string deviceId) =>
        _slots.FirstOrDefault(s =>
            s.IsConnected &&
            (string.Equals(s.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(s.SecondaryDeviceId, deviceId, StringComparison.OrdinalIgnoreCase)));

    private PlayerSlotState? GetSlotLocked(int slotNumber) =>
        slotNumber is >= 1 and <= MaxSlots ? _slots[slotNumber - 1] : null;

    private static void ResetSlotLocked(PlayerSlotState slot)
    {
        slot.DeviceId = string.Empty;
        slot.SecondaryDeviceId = string.Empty;
        slot.HardwareType = ControllerHardwareType.None;
        slot.ControllerName = "No Controller";
        slot.ConnectionType = ConnectionType.Disconnected;
        slot.VendorId = 0;
        slot.ProductId = 0;
        slot.MacAddress = string.Empty;
        slot.BatteryPercent = 0;
        slot.ChargingState = BatteryChargingState.Unknown;
        slot.EmulationTarget = EmulationTargetMode.Off;
        slot.HasManualEmulationOverride = false;
        slot.ActiveVirtualTarget = VirtualControllerMode.Off;
        slot.SwitchColors = null;
        slot.LatestInput = DualSenseInputState.Neutral;
        slot.LeftHalfInput = DualSenseInputState.Neutral;
        slot.RightHalfInput = DualSenseInputState.Neutral;
        slot.PacketsReceived = 0;
        slot.PollingRateHz = 0;
    }
}
