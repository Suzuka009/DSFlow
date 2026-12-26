using System.Runtime.InteropServices;

namespace DualSenseFlow.Services;

/// <summary>
/// Native Win32 SendInput P/Invoke wrapper for low-latency Windows mouse cursor movement,
/// left/right clicks, and vertical/horizontal scrolling from the DualSense touchpad & gyroscope.
/// </summary>
public static class NativeInputInjector
{
    private const uint InputMouse = 0;

    private const uint MouseEventfMove = 0x0001;
    private const uint MouseEventfLeftDown = 0x0002;
    private const uint MouseEventfLeftUp = 0x0004;
    private const uint MouseEventfRightDown = 0x0008;
    private const uint MouseEventfRightUp = 0x0010;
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
}
