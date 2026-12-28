namespace DualSenseFlow.Core.Remapping;

public enum StickRemapMode
{
    Off = 0,
    Mouse = 1,
    Wasd = 2,
    Arrows = 3,
    Scroll = 4
}

public sealed class StickRemapConfig
{
    public StickRemapMode Mode { get; set; } = StickRemapMode.Off;
    /// <summary>Cursor or scroll speed multiplier (1.0 .. 10.0, default 5.0).</summary>
    public double Speed { get; set; } = 5.0;
    /// <summary>Radial deadzone (0.0 .. 0.40, default 0.10).</summary>
    public double Deadzone { get; set; } = 0.10;

    public StickRemapConfig Clone() => new()
    {
        Mode = Mode,
        Speed = Speed,
        Deadzone = Deadzone
    };
}

/// <summary>
/// Per-profile button, trigger, turbo, and analog-stick keyboard/mouse remapping configuration.
/// </summary>
public sealed class RemapperProfileConfig
{
    /// <summary>Control ID (e.g. "Cross", "L2", "Touchpad") -> action string (e.g. "Mouse Left", "Ctrl+C", "Alt+Tab").</summary>
    public Dictionary<string, string> Buttons { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Control ID -> true when Turbo rapid-fire is enabled for that button.</summary>
    public Dictionary<string, bool> Turbo { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public StickRemapConfig LeftStick { get; set; } = new();
    public StickRemapConfig RightStick { get; set; } = new();

    public RemapperProfileConfig Clone() => new()
    {
        Buttons = new Dictionary<string, string>(Buttons ?? [], StringComparer.OrdinalIgnoreCase),
        Turbo = new Dictionary<string, bool>(Turbo ?? [], StringComparer.OrdinalIgnoreCase),
        LeftStick = (LeftStick ?? new StickRemapConfig()).Clone(),
        RightStick = (RightStick ?? new StickRemapConfig()).Clone()
    };

    public int MappedCount()
    {
        int count = Buttons?.Values.Count(v => !string.IsNullOrWhiteSpace(v)) ?? 0;
        if (LeftStick?.Mode != StickRemapMode.Off) count++;
        if (RightStick?.Mode != StickRemapMode.Off) count++;
        return count;
    }

    public static RemapperProfileConfig CreateDesktopMousePreset() => new()
    {
        Buttons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [RemapControlIds.Cross] = "Mouse Left",
            [RemapControlIds.Circle] = "Mouse Right",
            [RemapControlIds.Square] = "Mouse Middle",
            [RemapControlIds.Triangle] = "Win",
            [RemapControlIds.L1] = "Mouse Back",
            [RemapControlIds.R1] = "Mouse Forward",
            [RemapControlIds.Options] = "Enter",
            [RemapControlIds.Create] = "Esc",
            [RemapControlIds.DPadUp] = "Up",
            [RemapControlIds.DPadDown] = "Down",
            [RemapControlIds.DPadLeft] = "Left",
            [RemapControlIds.DPadRight] = "Right",
            [RemapControlIds.L2] = "Volume Down",
            [RemapControlIds.R2] = "Volume Up",
            [RemapControlIds.Touchpad] = "Alt+Tab"
        },
        Turbo = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase),
        LeftStick = new StickRemapConfig { Mode = StickRemapMode.Mouse, Speed = 5.0, Deadzone = 0.10 },
        RightStick = new StickRemapConfig { Mode = StickRemapMode.Scroll, Speed = 4.0, Deadzone = 0.15 }
    };
}

/// <summary>
/// Canonical control identifiers shared across DualSense, DualShock 4, Xbox, Switch, and NovaDock profiles.
/// </summary>
public static class RemapControlIds
{
    public const string Cross = "Cross";
    public const string Circle = "Circle";
    public const string Square = "Square";
    public const string Triangle = "Triangle";
    public const string L1 = "L1";
    public const string R1 = "R1";
    public const string L2 = "L2";
    public const string R2 = "R2";
    public const string Create = "Create";
    public const string Options = "Options";
    public const string Ps = "PS";
    public const string DPadUp = "Up";
    public const string DPadDown = "Down";
    public const string DPadLeft = "Left";
    public const string DPadRight = "Right";
    public const string L3 = "L3";
    public const string R3 = "R3";
    public const string Touchpad = "Touchpad";
    public const string Mute = "Mute";
    public const string LeftStick = "LS";
    public const string RightStick = "RS";

    public static IReadOnlyList<string> AllButtonIds { get; } =
    [
        Cross, Circle, Square, Triangle,
        L1, R1, L2, R2,
        Create, Options, Ps,
        DPadUp, DPadDown, DPadLeft, DPadRight,
        L3, R3, Touchpad, Mute
    ];

    public static IReadOnlyList<RemapControlDescriptor> AllDescriptors { get; } =
    [
        new(Cross, "Cross / A", "✕ / A", "Face"),
        new(Circle, "Circle / B", "○ / B", "Face"),
        new(Square, "Square / X", "□ / X", "Face"),
        new(Triangle, "Triangle / Y", "△ / Y", "Face"),
        new(DPadUp, "D-Pad Up", "↑", "D-Pad"),
        new(DPadDown, "D-Pad Down", "↓", "D-Pad"),
        new(DPadLeft, "D-Pad Left", "←", "D-Pad"),
        new(DPadRight, "D-Pad Right", "→", "D-Pad"),
        new(L1, "L1 / LB", "L1", "Shoulders"),
        new(R1, "R1 / RB", "R1", "Shoulders"),
        new(L2, "L2 / LT Trigger", "L2", "Shoulders"),
        new(R2, "R2 / RT Trigger", "R2", "Shoulders"),
        new(LeftStick, "Left Stick (+ L3)", "LS", "Sticks", IsStick: true),
        new(RightStick, "Right Stick (+ R3)", "RS", "Sticks", IsStick: true),
        new(Create, "Create / Back", "Back", "System"),
        new(Options, "Options / Start", "Start", "System"),
        new(Ps, "PS / Home", "Home", "System"),
        new(Touchpad, "Touchpad Click", "Pad", "System"),
        new(Mute, "Mute / Capture", "Misc", "System")
    ];

    /// <summary>
    /// Normalizes NovaDock / Xbox / PlayStation control aliases into canonical DSFlow control IDs.
    /// </summary>
    public static string? NormalizeAlias(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return raw.Trim().ToLowerInvariant() switch
        {
            "a" or "cross" => Cross,
            "b" or "circle" => Circle,
            "x" or "square" => Square,
            "y" or "triangle" => Triangle,
            "lb" or "l1" => L1,
            "rb" or "r1" => R1,
            "lt" or "l2" => L2,
            "rt" or "r2" => R2,
            "back" or "share" or "create" or "select" => Create,
            "start" or "options" or "menu" => Options,
            "home" or "guide" or "ps" => Ps,
            "up" or "dpadup" => DPadUp,
            "down" or "dpaddown" => DPadDown,
            "left" or "dpadleft" => DPadLeft,
            "right" or "dpadright" => DPadRight,
            "l3" or "leftstick" => L3,
            "r3" or "rightstick" => R3,
            "touchpad" or "pad" => Touchpad,
            "misc" or "mute" or "capture" => Mute,
            _ => null
        };
    }
}

public sealed record RemapControlDescriptor(
    string Id,
    string DisplayName,
    string ShortLabel,
    string Category,
    bool IsStick = false);

public enum RemapTokenKind
{
    KeyboardKey = 0,
    MediaKey = 1,
    MouseButton = 2,
    MouseWheel = 3
}

public sealed record RemapTokenInfo(
    string Name,
    RemapTokenKind Kind,
    ushort VirtualKey = 0,
    bool IsExtendedKey = false,
    int WheelDelta = 0,
    bool IsHorizontalWheel = false);

public sealed record RemapActionItem(string Label, string Action);

public sealed record RemapActionGroup(string GroupName, IReadOnlyList<RemapActionItem> Items);

/// <summary>
/// Full action token dictionary, combo parser, and searchable UI catalog ported from NovaDock's winput.
/// </summary>
public static class RemapActionCatalog
{
    private static readonly Dictionary<string, RemapTokenInfo> TokenMap = BuildTokenMap();
    private static readonly string[] ModifierOrder = ["Ctrl", "Alt", "Win", "Shift"];

    public static IReadOnlyList<RemapActionGroup> Groups { get; } = BuildActionGroups();

    public static bool TryGetToken(string? token, out RemapTokenInfo info)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            info = default!;
            return false;
        }
        return TokenMap.TryGetValue(token.Trim(), out info!);
    }

    /// <summary>
    /// Parses an action string such as "Ctrl+Shift+Esc", "Mouse Left", or "Wheel Up"
    /// into validated canonical token names, dropping unknown tokens.
    /// </summary>
    public static List<string> ParseAction(string? action)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(action))
            return result;

        foreach (string part in action.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TokenMap.TryGetValue(part, out var info))
                result.Add(info.Name);
        }

        return result;
    }

    /// <summary>
    /// Normalizes a set of pressed tokens into canonical modifier-first combo order (e.g. "Ctrl+Shift+S").
    /// </summary>
    public static string FormatCombo(IEnumerable<string> tokens)
    {
        var distinct = new List<string>();
        foreach (string t in tokens)
        {
            if (TokenMap.TryGetValue(t, out var info) && !distinct.Contains(info.Name, StringComparer.OrdinalIgnoreCase))
                distinct.Add(info.Name);
        }

        var ordered = new List<string>(distinct.Count);
        foreach (string mod in ModifierOrder)
        {
            if (distinct.RemoveAll(t => string.Equals(t, mod, StringComparison.OrdinalIgnoreCase)) > 0)
                ordered.Add(mod);
        }
        ordered.AddRange(distinct);
        return string.Join("+", ordered);
    }

    public static bool HasWheel(string? action)
    {
        foreach (string tok in ParseAction(action))
        {
            if (TokenMap.TryGetValue(tok, out var info) && info.Kind == RemapTokenKind.MouseWheel)
                return true;
        }
        return false;
    }

    private static Dictionary<string, RemapTokenInfo> BuildTokenMap()
    {
        var map = new Dictionary<string, RemapTokenInfo>(StringComparer.OrdinalIgnoreCase);

        void AddKey(string name, ushort vk, bool ext = false) =>
            map[name] = new RemapTokenInfo(name, RemapTokenKind.KeyboardKey, vk, ext);

        void AddMedia(string name, ushort vk) =>
            map[name] = new RemapTokenInfo(name, RemapTokenKind.MediaKey, vk, IsExtendedKey: true);

        void AddMouse(string name) =>
            map[name] = new RemapTokenInfo(name, RemapTokenKind.MouseButton);

        void AddWheel(string name, int delta, bool horizontal = false) =>
            map[name] = new RemapTokenInfo(name, RemapTokenKind.MouseWheel, WheelDelta: delta, IsHorizontalWheel: horizontal);

        for (char c = 'A'; c <= 'Z'; c++) AddKey(c.ToString(), c);
        for (char d = '0'; d <= '9'; d++) AddKey(d.ToString(), d);
        for (int i = 1; i <= 12; i++) AddKey($"F{i}", (ushort)(0x6F + i));
        for (int i = 0; i <= 9; i++) AddKey($"Num{i}", (ushort)(0x60 + i));

        AddKey("Space", 0x20);
        AddKey("Enter", 0x0D);
        AddKey("Tab", 0x09);
        AddKey("Backspace", 0x08);
        AddKey("Esc", 0x1B);
        AddKey("CapsLock", 0x14);
        AddKey("Shift", 0xA0);
        AddKey("Ctrl", 0xA2);
        AddKey("Alt", 0xA4);
        AddKey("Win", 0x5B, ext: true);

        AddKey("Up", 0x26, ext: true);
        AddKey("Down", 0x28, ext: true);
        AddKey("Left", 0x25, ext: true);
        AddKey("Right", 0x27, ext: true);
        AddKey("Insert", 0x2D, ext: true);
        AddKey("Delete", 0x2E, ext: true);
        AddKey("Home", 0x24, ext: true);
        AddKey("End", 0x23, ext: true);
        AddKey("PageUp", 0x21, ext: true);
        AddKey("PageDown", 0x22, ext: true);
        AddKey("PrintScreen", 0x2C, ext: true);

        AddKey("-", 0xBD);
        AddKey("=", 0xBB);
        AddKey("[", 0xDB);
        AddKey("]", 0xDD);
        AddKey(";", 0xBA);
        AddKey("'", 0xDE);
        AddKey(",", 0xBC);
        AddKey(".", 0xBE);
        AddKey("/", 0xBF);
        AddKey("\\", 0xDC);
        AddKey("`", 0xC0);

        AddMedia("Play/Pause", 0xB3);
        AddMedia("Next Track", 0xB0);
        AddMedia("Prev Track", 0xB1);
        AddMedia("Volume Up", 0xAF);
        AddMedia("Volume Down", 0xAE);
        AddMedia("Mute", 0xAD);

        AddMouse("Mouse Left");
        AddMouse("Mouse Right");
        AddMouse("Mouse Middle");
        AddMouse("Mouse Back");
        AddMouse("Mouse Forward");

        AddWheel("Wheel Up", 1, horizontal: false);
        AddWheel("Wheel Down", -1, horizontal: false);
        AddWheel("Wheel Right", 1, horizontal: true);
        AddWheel("Wheel Left", -1, horizontal: true);

        return map;
    }

    private static IReadOnlyList<RemapActionGroup> BuildActionGroups()
    {
        static RemapActionItem Same(string s) => new(s, s);

        var letters = Enumerable.Range('A', 26).Select(c => Same(((char)c).ToString())).ToList();
        var numAndF = Enumerable.Range('0', 10).Select(c => Same(((char)c).ToString()))
            .Concat(Enumerable.Range(1, 12).Select(i => Same($"F{i}"))).ToList();
        var otherKeys = new[]
            {
                "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
                "CapsLock", "PrintScreen", "-", "=", "[", "]", ";", "'", ",", ".", "/", "\\", "`"
            }
            .Concat(Enumerable.Range(0, 10).Select(i => $"Num{i}"))
            .Select(Same)
            .ToList();

        return
        [
            new("Mouse",
            [
                Same("Mouse Left"), Same("Mouse Right"), Same("Mouse Middle"),
                Same("Mouse Back"), Same("Mouse Forward"),
                Same("Wheel Up"), Same("Wheel Down"), Same("Wheel Left"), Same("Wheel Right")
            ]),
            new("Shortcuts",
            [
                new("Copy", "Ctrl+C"),
                new("Paste", "Ctrl+V"),
                new("Cut", "Ctrl+X"),
                new("Undo", "Ctrl+Z"),
                new("Alt + Tab", "Alt+Tab"),
                new("Close Window", "Alt+F4"),
                new("Show Desktop", "Win+D"),
                new("Snip Screenshot", "Win+Shift+S"),
                new("Task Manager", "Ctrl+Shift+Esc"),
                new("Game Bar", "Win+G"),
                new("Start Menu", "Win"),
                new("Full Screen", "F11")
            ]),
            new("Media",
            [
                Same("Play/Pause"), Same("Next Track"), Same("Prev Track"),
                Same("Volume Up"), Same("Volume Down"), Same("Mute")
            ]),
            new("Common Keys",
            [
                Same("Space"), Same("Enter"), Same("Esc"), Same("Tab"),
                Same("Shift"), Same("Ctrl"), Same("Alt"), Same("Backspace"),
                Same("Up"), Same("Down"), Same("Left"), Same("Right"),
                Same("W"), Same("A"), Same("S"), Same("D"),
                Same("E"), Same("Q"), Same("R"), Same("F"), Same("G"), Same("C"),
                Same("1"), Same("2"), Same("3"), Same("4"), Same("5")
            ]),
            new("Letters", letters),
            new("Numbers & F-Keys", numAndF),
            new("Other Keys", otherKeys)
        ];
    }
}
