using System;
using System.Runtime.InteropServices;

namespace InputManager
{
    /// <summary>
    /// SendInput declarations shared by <see cref="Keyboard"/> and <see cref="Mouse"/>.
    /// (Ported from the former Visual Basic InputManager library.)
    /// </summary>
    internal static class NativeInput
    {
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint SendInput(uint cInputs, ref INPUT pInputs, int cbSize);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        internal static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        internal static extern int GetSystemMetrics(int smIndex);

        internal const int INPUT_MOUSE = 0;
        internal const int INPUT_KEYBOARD = 1;

        internal const uint KEYEVENTF_EXTENDEDKEY = 0x1;
        internal const uint KEYEVENTF_KEYUP = 0x2;
        internal const uint KEYEVENTF_SCANCODE = 0x8;

        internal const uint MOUSEEVENTF_MOVE = 0x1;
        internal const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

        internal const uint MAPVK_VK_TO_VSC = 0x0;
        internal const int SM_SWAPBUTTON = 23;

        [StructLayout(LayoutKind.Sequential)]
        internal struct INPUT
        {
            public int dwType;
            public MOUSEKEYBDHARDWAREINPUT mkhi;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct MOUSEKEYBDHARDWAREINPUT
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KEYBDINPUT
        {
            public short wVk;
            public short wScan;
            public int dwFlags;
            public int time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct HARDWAREINPUT
        {
            public int uMsg;
            public short wParamL;
            public short wParamH;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public int mouseData;
            public int dwFlags;
            public int time;
            public IntPtr dwExtraInfo;
        }

        internal static void Send(INPUT input)
        {
            SendInput(1, ref input, Marshal.SizeOf<INPUT>());
        }
    }
}
