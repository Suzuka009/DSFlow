using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.MultiPlayer;

public sealed class PlayerSlotState
{
    public int SlotNumber { get; init; } // 1..4
    public string DeviceId { get; set; } = string.Empty;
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
    public ControllerCapabilities Capabilities => ControllerCatalog.ForHardware(HardwareType);
    public bool IsConnected => HardwareType != ControllerHardwareType.None && !string.IsNullOrEmpty(DeviceId);
}

/// <summary>
/// Manages up to 4 connected controllers with strict connection-order Player 1..4 slot assignment
/// regardless of controller brand, automatic emulation target selection on connect/disconnect,
/// and independent per-player profiles and virtual controller targets.
/// </summary>
public sealed class PlayerSlotManager
{
    public const int MaxSlots = 4;

    private readonly object _lock = new();
    private readonly PlayerSlotState[] _slots;

    public PlayerSlotManager()
    {
        _slots = new PlayerSlotState[MaxSlots];
        for (int i = 0; i < MaxSlots; i++)
        {
            _slots[i] = new PlayerSlotState { SlotNumber = i + 1 };
        }
    }

    /// <summary>
    /// Connects a controller and assigns the lowest available Player 1..4 slot in strict connection order.
    /// Automatically selects the appropriate EmulationTarget for the hardware type.
    /// </summary>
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
            // Already assigned? Update metadata in place while keeping its connection-order slot.
            var existing = _slots.FirstOrDefault(s =>
                s.IsConnected && string.Equals(s.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.HardwareType = hardwareType;
                existing.VendorId = vendorId;
                existing.ProductId = productId;
                existing.ConnectionType = connectionType;
                existing.ControllerName = string.IsNullOrWhiteSpace(customName)
                    ? ControllerCatalog.GetDisplayName(hardwareType)
                    : customName;
                if (!string.IsNullOrWhiteSpace(macAddress))
                    existing.MacAddress = macAddress;
                return existing;
            }

            // Assign lowest free slot (strictly Player 1 -> Player 2 -> Player 3 -> Player 4)
            var freeSlot = _slots.FirstOrDefault(s => !s.IsConnected);
            if (freeSlot is null)
                return null;

            freeSlot.DeviceId = deviceId;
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
            freeSlot.SwitchColors = ControllerCatalog.ForHardware(hardwareType).HasSwitchSpiColors
                ? SwitchControllerColors.DefaultFor(hardwareType)
                : null;

            return freeSlot;
        }
    }

    /// <summary>
    /// Removes a disconnected controller and automatically resets its emulation target to Off
    /// so no ghost virtual controller remains attached in Windows.
    /// </summary>
    public int UnregisterConnection(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return 0;

        lock (_lock)
        {
            var slot = _slots.FirstOrDefault(s =>
                s.IsConnected && string.Equals(s.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (slot is null)
                return 0;

            int removedSlot = slot.SlotNumber;
            ResetSlotLocked(slot);
            return removedSlot;
        }
    }

    public bool SetSlotEmulationTarget(int slotNumber, EmulationTargetMode target, bool isManualOverride = true)
    {
        lock (_lock)
        {
            var slot = GetSlotLocked(slotNumber);
            if (slot is null)
                return false;

            // If no controller is connected in this slot, keep target strictly Off (no ghost virtual controller)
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
                SwitchColors = s.SwitchColors
            }).ToList();
        }
    }

    /// <summary>
    /// Resolves the hardware Player LED preset for a DualSense controller based on its assigned slot (1..4).
    /// </summary>
    public static PlayerLedPreset GetPlayerLedPresetForSlot(int slotNumber) => slotNumber switch
    {
        1 => PlayerLedPreset.Player1,
        2 => PlayerLedPreset.Player2,
        3 => PlayerLedPreset.Player3,
        4 => PlayerLedPreset.Player4,
        _ => PlayerLedPreset.Off
    };

    /// <summary>
    /// Resolves the 4-bit Nintendo Switch Joy-Con / Pro Controller player LED bitmask for slot 1..4.
    /// </summary>
    public static byte GetSwitchPlayerLedBitmask(int slotNumber) => slotNumber switch
    {
        1 => 0x01,
        2 => 0x03,
        3 => 0x07,
        4 => 0x0F,
        _ => 0x00
    };

    private PlayerSlotState? GetSlotLocked(int slotNumber) =>
        slotNumber is >= 1 and <= MaxSlots ? _slots[slotNumber - 1] : null;

    private static void ResetSlotLocked(PlayerSlotState slot)
    {
        slot.DeviceId = string.Empty;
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
    }
}
