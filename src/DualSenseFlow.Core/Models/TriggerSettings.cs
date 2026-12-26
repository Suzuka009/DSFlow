namespace DualSenseFlow.Core.Models;

/// <summary>
/// Supported Adaptive Trigger effect modes for DualSense L2 / R2 triggers.
/// </summary>
public enum AdaptiveTriggerMode
{
    Off = 0,
    Rigid = 1,          // Continuous Feedback resistance (0x21)
    Slope = 2,          // Progressive linear Slope Feedback (0x21 multi-zone)
    Sectional = 3,      // Weapon / GameCube snap-through (0x25)
    Bow = 4,            // Tension with snap-back force (0x22)
    AutomaticGun = 5,   // Continuous vibration above start zone (0x26)
    Machine = 6,        // Dual-amplitude oscillating vibration (0x27)
    Galloping = 7       // Rhythmic two-foot oscillation (0x23)
}

/// <summary>
/// Configuration parameters for a single DualSense Adaptive Trigger (L2 or R2).
/// </summary>
public sealed class TriggerConfig
{
    public AdaptiveTriggerMode Mode { get; set; } = AdaptiveTriggerMode.Off;

    /// <summary>Start zone (0..9; Weapon requires 2..7, Machine requires 1..8).</summary>
    public int StartPosition { get; set; } = 2;

    /// <summary>End zone (1..9; must be greater than StartPosition).</summary>
    public int EndPosition { get; set; } = 6;

    /// <summary>Primary resistance or amplitude strength (1..8).</summary>
    public int Strength { get; set; } = 6;

    /// <summary>Secondary strength (End strength for Slope, Snap Force for Bow, Strength B for Machine: 1..8).</summary>
    public int SecondaryStrength { get; set; } = 5;

    /// <summary>Oscillation frequency in Hz (1..60 for Vibration/Machine/Galloping).</summary>
    public int Frequency { get; set; } = 20;

    /// <summary>Oscillation period in tenths of a second for Machine mode (0..20).</summary>
    public int Period { get; set; } = 2;

    /// <summary>First foot ratio (0..6) for Galloping mode.</summary>
    public int FirstFoot { get; set; } = 2;

    /// <summary>Second foot ratio (1..7) for Galloping mode.</summary>
    public int SecondFoot { get; set; } = 5;

    public TriggerConfig Clone() => new()
    {
        Mode = Mode,
        StartPosition = StartPosition,
        EndPosition = EndPosition,
        Strength = Strength,
        SecondaryStrength = SecondaryStrength,
        Frequency = Frequency,
        Period = Period,
        FirstFoot = FirstFoot,
        SecondFoot = SecondFoot
    };
}

public sealed record TriggerPreset(
    string Name,
    string Description,
    TriggerConfig Config);

public static class TriggerPresets
{
    public static IReadOnlyList<TriggerPreset> All { get; } =
    [
        new("Normal (Off)", "No mechanical resistance — smooth native travel.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Off }),

        new("GameCube Snap", "Classic tactile click near full press with crisp break.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Sectional, StartPosition = 5, EndPosition = 7, Strength = 7 }),

        new("Hair Trigger Stop", "Early crisp actuation wall for competitive shooters.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Sectional, StartPosition = 2, EndPosition = 3, Strength = 5 }),

        new("Semi-Auto Pistol", "Medium trigger wall with crisp break and release.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Sectional, StartPosition = 2, EndPosition = 5, Strength = 6 }),

        new("Heavy Shotgun", "Stiff resistance wall requiring firm pull to fire.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Sectional, StartPosition = 3, EndPosition = 6, Strength = 8 }),

        new("Assault Rifle (Auto)", "Rapid 22 Hz kickback vibration past trigger pull.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.AutomaticGun, StartPosition = 2, Strength = 6, Frequency = 22 }),

        new("SMG Rapid Fire", "High-cadence 38 Hz light trigger buzz.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.AutomaticGun, StartPosition = 1, Strength = 4, Frequency = 38 }),

        new("Compound Bow", "Rising draw resistance with tactile snap-back tension.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Bow, StartPosition = 2, EndPosition = 7, Strength = 7, SecondaryStrength = 6 }),

        new("Racing Brake Pedal", "Progressive linear resistance increasing toward lockup.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Slope, StartPosition = 1, EndPosition = 9, Strength = 2, SecondaryStrength = 8 }),

        new("Heavy Rigid Pull", "Firm continuous resistance across the entire pull.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Rigid, StartPosition = 0, Strength = 7 }),

        new("Dual-Stage Machine Gun", "Alternating amplitude mechanical recoil pulse.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Machine, StartPosition = 2, EndPosition = 9, Strength = 7, SecondaryStrength = 3, Frequency = 18, Period = 2 }),

        new("Engine Rumble (Gallop)", "Low-frequency rhythmic tactile engine pulse.",
            new TriggerConfig { Mode = AdaptiveTriggerMode.Galloping, StartPosition = 1, EndPosition = 8, FirstFoot = 2, SecondFoot = 5, Frequency = 6 })
    ];
}
