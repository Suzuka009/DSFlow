using System.Runtime.InteropServices;
using DualSenseFlow.Core.Remapping;

namespace DualSenseFlow.Services;

/// <summary>
/// Native Win32 SendInput P/Invoke wrapper for low-latency Windows mouse cursor movement,
/// mouse buttons (Left/Right/Middle/Back/Forward), vertical/horizontal scrolling, and
/// DirectInput-compatible scan-code keyboard/combo/media key injection.
/// </summary>
public static class NativeInputInjector
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;

    private const uint KeyEventfExtendedKey = 0x0001;
    private const uint KeyEventfKeyUp = 0x0002;
    private const uint KeyEventfScanCode = 0x0008;

    private const uint MouseEventfMove = 0x0001;
    private const uint MouseEventfLeftDown = 0x0002;
    private const uint MouseEventfLeftUp = 0x0004;
    private const uint MouseEventfRightDown = 0x0008;
    private const uint MouseEventfRightUp = 0x0010;
    private const uint MouseEventfMiddleDown = 0x0020;
    private const uint MouseEventfMiddleUp = 0x0040;
    private const uint MouseEventfXDown = 0x0080;
    private const uint MouseEventfXUp = 0x0100;
    private const uint MouseEventfWheel = 0x0800;
    private const uint MouseEventfHWheel = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeybdInput Keyboard;
        [FieldOffset(0)] public HardwareInput Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput
    {
        public uint Msg;
        public ushort ParamL;
        public ushort ParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

    public static void MoveMouseRelative(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return;

        SendMouse(dx, dy, 0, MouseEventfMove);
    }

    public static void LeftDown() => SendMouse(0, 0, 0, MouseEventfLeftDown);
    public static void LeftUp() => SendMouse(0, 0, 0, MouseEventfLeftUp);
    public static void RightDown() => SendMouse(0, 0, 0, MouseEventfRightDown);
    public static void RightUp() => SendMouse(0, 0, 0, MouseEventfRightUp);

    public static void LeftClick()
    {
        var inputs = new Input[2];
        inputs[0] = CreateMouseInput(0, 0, 0, MouseEventfLeftDown);
        inputs[1] = CreateMouseInput(0, 0, 0, MouseEventfLeftUp);
        SendInput(2, inputs, Marshal.SizeOf<Input>());
    }

    public static void RightClick()
    {
        var inputs = new Input[2];
        inputs[0] = CreateMouseInput(0, 0, 0, MouseEventfRightDown);
        inputs[1] = CreateMouseInput(0, 0, 0, MouseEventfRightUp);
        SendInput(2, inputs, Marshal.SizeOf<Input>());
    }

    public static void ScrollVertical(int delta)
    {
        if (delta == 0)
            return;
        SendMouse(0, 0, unchecked((uint)delta), MouseEventfWheel);
    }

    public static void ScrollHorizontal(int delta)
    {
        if (delta == 0)
            return;
        SendMouse(0, 0, unchecked((uint)delta), MouseEventfHWheel);
    }

    public static void ScrollWheelNotches(int notches, bool horizontal = false)
    {
        if (notches == 0)
            return;

        int delta = notches * 120;
        if (horizontal)
            ScrollHorizontal(delta);
        else
            ScrollVertical(delta);
    }

    /// <summary>
    /// Presses every token in a remapped action string (e.g. "Ctrl+Shift+Esc", "Mouse Back", "Wheel Up").
    /// </summary>
    public static void PressAction(string action)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var tokens = RemapActionCatalog.ParseAction(action);
        if (tokens.Count == 0)
            return;

        var inputs = new List<Input>(tokens.Count);
        foreach (string tok in tokens)
        {
            if (TryBuildTokenInput(tok, isKeyUp: false, out var inp))
                inputs.Add(inp);
        }

        if (inputs.Count > 0)
        {
            var arr = inputs.ToArray();
            SendInput((uint)arr.Length, arr, Marshal.SizeOf<Input>());
        }

        foreach (string tok in tokens)
        {
            if (RemapActionCatalog.TryGetToken(tok, out var info) && info.Kind == RemapTokenKind.MouseWheel)
            {
                ScrollWheelNotches(info.WheelDelta, info.IsHorizontalWheel);
            }
        }
    }

    /// <summary>
    /// Releases every non-wheel token in a remapped action string in reverse order (keys before modifiers).
    /// </summary>
    public static void ReleaseAction(string action)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var tokens = RemapActionCatalog.ParseAction(action);
        if (tokens.Count == 0)
            return;

        var inputs = new List<Input>(tokens.Count);
        for (int i = tokens.Count - 1; i >= 0; i--)
        {
            if (TryBuildTokenInput(tokens[i], isKeyUp: true, out var inp))
                inputs.Add(inp);
        }

        if (inputs.Count > 0)
        {
            var arr = inputs.ToArray();
            SendInput((uint)arr.Length, arr, Marshal.SizeOf<Input>());
        }
    }

    /// <summary>
    /// Presses or releases a single key token (used by stick-to-WASD / Arrow keys).
    /// </summary>
    public static void SetKeyState(string keyName, bool isDown)
    {
        if (!OperatingSystem.IsWindows())
            return;

        if (TryBuildTokenInput(keyName, isKeyUp: !isDown, out var inp))
        {
            var arr = new[] { inp };
            SendInput(1, arr, Marshal.SizeOf<Input>());
        }
    }

    private static bool TryBuildTokenInput(string token, bool isKeyUp, out Input input)
    {
        input = default;
        if (!RemapActionCatalog.TryGetToken(token, out var info))
            return false;

        switch (info.Kind)
        {
            case RemapTokenKind.KeyboardKey:
            {
                // Hardware scan codes work in DirectInput games that ignore synthetic virtual keys
                ushort scan = (ushort)MapVirtualKeyW(info.VirtualKey, 0);
                uint flags = KeyEventfScanCode
                    | (info.IsExtendedKey ? KeyEventfExtendedKey : 0u)
                    | (isKeyUp ? KeyEventfKeyUp : 0u);
                input = CreateKeyboardInput(vk: 0, scan: scan, flags: flags);
                return true;
            }

            case RemapTokenKind.MediaKey:
            {
                // Media keys must be dispatched as virtual keys (no scan code)
                uint flags = KeyEventfExtendedKey | (isKeyUp ? KeyEventfKeyUp : 0u);
                input = CreateKeyboardInput(vk: info.VirtualKey, scan: 0, flags: flags);
                return true;
            }

            case RemapTokenKind.MouseButton:
            {
                var (downFlag, upFlag, xBtn) = info.Name switch
                {
                    "Mouse Left" => (MouseEventfLeftDown, MouseEventfLeftUp, 0u),
                    "Mouse Right" => (MouseEventfRightDown, MouseEventfRightUp, 0u),
                    "Mouse Middle" => (MouseEventfMiddleDown, MouseEventfMiddleUp, 0u),
                    "Mouse Back" => (MouseEventfXDown, MouseEventfXUp, 1u),
                    "Mouse Forward" => (MouseEventfXDown, MouseEventfXUp, 2u),
                    _ => (0u, 0u, 0u)
                };
                if (downFlag == 0) return false;
                input = CreateMouseInput(0, 0, xBtn, isKeyUp ? upFlag : downFlag);
                return true;
            }

            default:
                return false;
        }
    }

    private static void SendMouse(int dx, int dy, uint mouseData, uint flags)
    {
        var inputs = new[] { CreateMouseInput(dx, dy, mouseData, flags) };
        SendInput(1, inputs, Marshal.SizeOf<Input>());
    }

    private static Input CreateMouseInput(int dx, int dy, uint mouseData, uint flags) => new()
    {
        Type = InputMouse,
        Data = new InputUnion
        {
            Mouse = new MouseInput
            {
                Dx = dx,
                Dy = dy,
                MouseData = mouseData,
                Flags = flags,
                Time = 0,
                ExtraInfo = 0
            }
        }
    };

    private static Input CreateKeyboardInput(ushort vk, ushort scan, uint flags) => new()
    {
        Type = InputKeyboard,
        Data = new InputUnion
        {
            Keyboard = new KeybdInput
            {
                Vk = vk,
                Scan = scan,
                Flags = flags,
                Time = 0,
                ExtraInfo = 0
            }
        }
    };
}
