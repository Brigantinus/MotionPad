using System;
using System.Threading;
using static InputManager.NativeInput;

namespace InputManager
{
    /// <summary>
    /// Sends keyboard input as scan codes, so it also works in DirectX games.
    /// (Ported from the former Visual Basic InputManager library.)
    /// </summary>
    public static class Keyboard
    {
        private struct ScanKey
        {
            public uint ScanCode;
            public bool Extended;
        }

        private static ScanKey GetScanKey(uint vKey)
        {
            var key = (VirtualKeyCode)vKey;
            bool extended =
                key == VirtualKeyCode.VK_RMENU || key == VirtualKeyCode.VK_RCONTROL ||
                key == VirtualKeyCode.VK_LEFT || key == VirtualKeyCode.VK_RIGHT ||
                key == VirtualKeyCode.VK_UP || key == VirtualKeyCode.VK_DOWN ||
                key == VirtualKeyCode.VK_HOME || key == VirtualKeyCode.VK_DELETE ||
                key == VirtualKeyCode.VK_PRIOR || key == VirtualKeyCode.VK_NEXT ||
                key == VirtualKeyCode.VK_END || key == VirtualKeyCode.VK_INSERT ||
                key == VirtualKeyCode.VK_NUMLOCK || key == VirtualKeyCode.VK_SNAPSHOT ||
                key == VirtualKeyCode.VK_DIVIDE;

            return new ScanKey { ScanCode = MapVirtualKey(vKey, MAPVK_VK_TO_VSC), Extended = extended };
        }

        /// <summary>Sends a key down signal.</summary>
        public static void KeyDown(uint kCode) => SendKey(kCode, false);

        /// <summary>Sends a key up signal.</summary>
        public static void KeyUp(uint kCode) => SendKey(kCode, true);

        private static void SendKey(uint kCode, bool up)
        {
            var sKey = GetScanKey(kCode);
            uint flags = KEYEVENTF_SCANCODE;
            if (up) flags |= KEYEVENTF_KEYUP;
            if (sKey.Extended) flags |= KEYEVENTF_EXTENDEDKEY;

            var input = new INPUT { dwType = INPUT_KEYBOARD };
            input.mkhi.ki = new KEYBDINPUT
            {
                wScan = unchecked((short)sKey.ScanCode),
                dwFlags = (int)flags,
                dwExtraInfo = IntPtr.Zero
            };
            Send(input);
        }

        /// <summary>Sends a key press (down, optional delay, up) on a background thread.</summary>
        public static void KeyPress(VirtualKeyCode kCode, int delay = 0) => ShortcutKeys(new[] { kCode }, delay);

        /// <summary>Presses several keys together (all down, optional delay, all up) on a background thread.</summary>
        public static void ShortcutKeys(VirtualKeyCode[] kCodes, int delay = 0)
        {
            new Thread(() =>
            {
                foreach (var k in kCodes) KeyDown((uint)k);
                if (delay > 0) Thread.Sleep(delay);
                foreach (var k in kCodes) KeyUp((uint)k);
            }).Start();
        }
    }
}
