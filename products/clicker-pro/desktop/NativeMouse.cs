using System.Runtime.InteropServices;

namespace PlugDistrict.ClickerPro;

internal static class NativeMouse
{
    private const uint InputMouse = 0;
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public nuint dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    public static void Click(bool right)
    {
        uint down = right ? RightDown : LeftDown;
        uint up = right ? RightUp : LeftUp;
        var inputs = new[]
        {
            new INPUT { type = InputMouse, data = new InputUnion { mouse = new MOUSEINPUT { dwFlags = down } } },
            new INPUT { type = InputMouse, data = new InputUnion { mouse = new MOUSEINPUT { dwFlags = up } } }
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
}
