using System;
using System.Threading;
using static InputManager.NativeInput;

namespace InputManager
{
    /// <summary>
    /// Sends mouse input via SendInput, so it also works in DirectX games.
    /// (Ported from the former Visual Basic InputManager library.)
    /// </summary>
    public static class Mouse
    {
        public enum MouseButtons
        {
            LeftDown = 0x2,
            LeftUp = 0x4,
            RightDown = 0x8,
            RightUp = 0x10,
            MiddleDown = 0x20,
            MiddleUp = 0x40,
            Absolute = 0x8000,
            Wheel = 0x800
        }

        public enum MouseKeys
        {
            Left = -1,
            Right = -2,
            Middle = -3
        }

        public enum ScrollDirection
        {
            Up = 120,
            Down = -120
        }

        /// <summary>True if the primary and secondary mouse buttons are swapped.</summary>
        public static bool IsLeftHanded
        {
            get
            {
                try { return GetSystemMetrics(SM_SWAPBUTTON) == 1; }
                catch { return false; }
            }
        }

        /// <summary>Sends a mouse button signal. To scroll use <see cref="Scroll"/>.</summary>
        public static void SendButton(MouseButtons mButton)
        {
            var input = new INPUT { dwType = INPUT_MOUSE };
            input.mkhi.mi = new MOUSEINPUT { dwFlags = (int)mButton, dwExtraInfo = IntPtr.Zero };
            Send(input);
        }

        /// <summary>Sends a mouse press (down, optional delay, up).</summary>
        public static void PressButton(MouseKeys mKey, int delay = 0)
        {
            ButtonDown(mKey);
            if (delay > 0) Thread.Sleep(delay);
            ButtonUp(mKey);
        }

        public static void ButtonDown(MouseKeys mKey)
        {
            switch (mKey)
            {
                case MouseKeys.Left: SendButton(MouseButtons.LeftDown); break;
                case MouseKeys.Right: SendButton(MouseButtons.RightDown); break;
                case MouseKeys.Middle: SendButton(MouseButtons.MiddleDown); break;
            }
        }

        public static void ButtonUp(MouseKeys mKey)
        {
            switch (mKey)
            {
                case MouseKeys.Left: SendButton(MouseButtons.LeftUp); break;
                case MouseKeys.Right: SendButton(MouseButtons.RightUp); break;
                case MouseKeys.Middle: SendButton(MouseButtons.MiddleUp); break;
            }
        }

        /// <summary>Moves the mouse to a pixel position on the primary screen.</summary>
        public static void Move(int x, int y)
        {
            var bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            // Math.Round matches the Visual Basic Double-to-Integer conversion of the original.
            MoveAbsolute((int)Math.Round(x * (65535.0 / bounds.Width)), (int)Math.Round(y * (65535.0 / bounds.Height)));
        }

        /// <summary>Moves the mouse to a normalized position (0.0 - 1.0) on the primary screen.</summary>
        public static void Move(double x, double y)
        {
            MoveAbsolute((int)Math.Round(x * 65535), (int)Math.Round(y * 65535));
        }

        private static void MoveAbsolute(int dx, int dy)
        {
            var input = new INPUT { dwType = INPUT_MOUSE };
            input.mkhi.mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = (int)(MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_MOVE), dwExtraInfo = IntPtr.Zero };
            Send(input);
        }

        /// <summary>Moves the mouse relative to its current position, in pixels.</summary>
        public static void MoveRelative(int x, int y)
        {
            var input = new INPUT { dwType = INPUT_MOUSE };
            input.mkhi.mi = new MOUSEINPUT { dx = x, dy = y, dwFlags = (int)MOUSEEVENTF_MOVE, dwExtraInfo = IntPtr.Zero };
            Send(input);
        }

        /// <summary>Sends one scroll notch in the given direction.</summary>
        public static void Scroll(ScrollDirection direction)
        {
            var input = new INPUT { dwType = INPUT_MOUSE };
            input.mkhi.mi = new MOUSEINPUT { dwFlags = (int)MouseButtons.Wheel, mouseData = (int)direction, dwExtraInfo = IntPtr.Zero };
            Send(input);
        }
    }
}
