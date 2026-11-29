using System;
using System.Collections.Generic;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace MotionPad
{
    [Flags]
    public enum X360Button : uint
    {
        None = 0,

        Up = 1 << 0,
        Down = 1 << 1,
        Left = 1 << 2,
        Right = 1 << 3,

        Start = 1 << 4,
        Back = 1 << 5,
        LS = 1 << 6,
        RS = 1 << 7,

        LB = 1 << 8,
        RB = 1 << 9,

        Guide = 1 << 10,

        A = 1 << 12,
        B = 1 << 13,
        X = 1 << 14,
        Y = 1 << 15,
    }

    public enum X360Axis
    {
        LT,
        RT,

        LX_Lo,
        LX_Hi,
        LY_Lo,
        LY_Hi,

        RX_Lo,
        RX_Hi,
        RY_Lo,
        RY_Hi,
    }

    /// <summary>
    /// Emulates Xbox 360 controllers via ViGEmBus. Replaces the old SCP-based ScpDirector;
    /// the public surface (Access, XInput_Device, SetButton/SetAxis/Apply/rumble) is kept
    /// the same so call sites didn't need to change beyond the class name.
    /// </summary>
    public class XInputDirector
    {
        public const int MAX_XINPUT_INSTNACES = 4;

        #region Access
        public static XInputDirector Access { get; protected set; }

        static XInputDirector()
        {
            Access = new XInputDirector();
        }
        #endregion

        protected List<XInputBus> _xInstances;
        protected bool[] _deviceStatus;

        private static ViGEmClient _client;
        private static ViGEmClient Client
        {
            get
            {
                if (_client == null)
                {
                    _client = new ViGEmClient();
                }

                return _client;
            }
        }

        public bool Available { get; protected set; }
        public int Instances { get { return _xInstances.Count; } }

        // Left motor is the larger one
        public delegate void RumbleChangeDelegate(byte leftMotor, byte rightMotor);

        public XInputDirector()
        {
            _xInstances = new List<XInputBus>
            {
                new XInputBus((int)XInput_Device.Device_A),
                new XInputBus((int)XInput_Device.Device_B),
                new XInputBus((int)XInput_Device.Device_C),
                new XInputBus((int)XInput_Device.Device_D)
            };
            _deviceStatus = new bool[] { false, false, false, false };

            try
            {
                // Touching Client here forces the ViGEmBus connection attempt up front,
                // so Available reflects whether the driver is actually installed/running.
                var _ = Client;
                Available = true;
            }
            catch
            {
                Available = false;
            }
        }

        public void SetButton(X360Button button, bool pressed)
        {
            SetButton(button, pressed, XInput_Device.Device_A);
        }

        public void SetButton(X360Button button, bool pressed, XInput_Device device)
        {
            _xInstances[(int)device - 1].SetInput(button, pressed);
        }

        public void SetAxis(X360Axis axis, float value)
        {
            SetAxis(axis, value, XInput_Device.Device_A);
        }

        public void SetAxis(X360Axis axis, float value, XInput_Device device)
        {
            _xInstances[(int)device - 1].SetInput(axis, value);
        }

        /// <summary>
        /// Connects up to the given device.
        /// Ex: If C is used then A, B, &amp; C will be connected.
        /// </summary>
        /// <param name="device">The highest device to be connected.</param>
        /// <returns>If all connections are successful.</returns>
        public bool ConnectDevice(XInput_Device device)
        {
            bool result = _deviceStatus[(int)device - 1];

            if (!result)
            {
                result = _xInstances[(int)device - 1].Connect();
            }

            return result;
        }

        /// <summary>
        /// Disconnects down to the given device.
        /// Ex: If A is used then all of the devices will be disconnected.
        /// </summary>
        /// <param name="device">The lowest device to be disconnected.</param>
        /// <returns>If all devices were disconnected</returns>
        public bool DisconnectDevice(XInput_Device device)
        {
            if (_deviceStatus[(int)device - 1])
            {
                return true;
            }
            else
            {
                return _xInstances[(int)device - 1].Disconnect();
            }
        }

        public void DisconnectAll()
        {
            foreach (var instance in _xInstances)
            {
                instance.Disconnect();
            }
        }

        public bool IsConnected(XInput_Device device)
        {
            return _xInstances[(int)device - 1].PluggedIn;
        }

        public void Apply(XInput_Device device)
        {
            _xInstances[(int)device - 1].Update();
        }

        public void ApplyAll()
        {
            foreach (var bus in _xInstances.ToArray())
            {
                if (bus.PluggedIn)
                {
                    bus.Update();
                }
            }
        }

        public void SetModifier(int value)
        {
            XInputBus.Modifier = value;
        }

        public void SubscribeToRumble(XInput_Device device, RumbleChangeDelegate callback)
        {
            _xInstances[(int)device - 1].RumbleEvent += callback;
        }

        public void UnSubscribeToRumble(XInput_Device device, RumbleChangeDelegate callback)
        {
            _xInstances[(int)device - 1].RumbleEvent -= callback;
        }

        public enum XInput_Device : int
        {
            Device_A = 1,
            Device_B = 2,
            Device_C = 3,
            Device_D = 4
        }

        protected class XInputBus
        {
            public static int Modifier;

            public event RumbleChangeDelegate RumbleEvent;

            public int ID
            {
                get { return _id + Modifier; }
                protected set { _id = value; }
            }
            public bool PluggedIn { get; protected set; }

            private int _id;
            private IXbox360Controller _controller;

            private bool _up, _down, _left, _right;
            private bool _a, _b, _x, _y;
            private bool _lb, _rb, _ls, _rs;
            private bool _start, _back, _guide;
            private float _lx, _ly, _rx, _ry, _lt, _rt;

            private float tempLX = -10;
            private float tempLY = -10;
            private float tempRX = -10;
            private float tempRY = -10;

            public XInputBus(int id)
            {
                ID = id;
            }

            public bool Connect()
            {
                if (!PluggedIn)
                {
                    try
                    {
                        _controller = Client.CreateXbox360Controller();
                        _controller.FeedbackReceived += OnFeedbackReceived;
                        _controller.Connect();
                        PluggedIn = true;
                    }
                    catch
                    {
                        _controller = null;
                        PluggedIn = false;
                    }
                }

                return PluggedIn;
            }

            public bool Disconnect()
            {
                if (PluggedIn)
                {
                    try
                    {
                        _controller.FeedbackReceived -= OnFeedbackReceived;
                        _controller.Disconnect();
                    }
                    catch { /* already gone */ }

                    _controller = null;
                    PluggedIn = false;
                    RumbleEvent?.Invoke(0, 0);
                }

                return PluggedIn == false;
            }

            private void OnFeedbackReceived(object sender, Xbox360FeedbackReceivedEventArgs e)
            {
                RumbleEvent?.Invoke(e.LargeMotor, e.SmallMotor);
            }

            public void SetInput(X360Button button, bool state)
            {
                switch (button)
                {
                    case X360Button.Up: _up = state; break;
                    case X360Button.Down: _down = state; break;
                    case X360Button.Left: _left = state; break;
                    case X360Button.Right: _right = state; break;
                    case X360Button.A: _a = state; break;
                    case X360Button.B: _b = state; break;
                    case X360Button.X: _x = state; break;
                    case X360Button.Y: _y = state; break;
                    case X360Button.LB: _lb = state; break;
                    case X360Button.RB: _rb = state; break;
                    case X360Button.LS: _ls = state; break;
                    case X360Button.RS: _rs = state; break;
                    case X360Button.Start: _start = state; break;
                    case X360Button.Back: _back = state; break;
                    case X360Button.Guide: _guide = state; break;
                    default: break;
                }
            }

            public void SetInput(X360Axis axis, float value)
            {
                // Mirrors the original SCP behavior: within one frame, multiple assignments
                // to the same stick direction (e.g. two bindings both pushing LX_Hi) keep the
                // strongest value rather than the last one written.
                switch (axis)
                {
                    case X360Axis.LX_Hi:
                        if (value > tempLX) { tempLX = value; _lx = value; }
                        break;
                    case X360Axis.LX_Lo:
                        if (value > tempLX) { tempLX = value; _lx = -value; }
                        break;

                    case X360Axis.LY_Hi:
                        if (value > tempLY) { tempLY = value; _ly = value; }
                        break;
                    case X360Axis.LY_Lo:
                        if (value > tempLY) { tempLY = value; _ly = -value; }
                        break;

                    case X360Axis.RX_Hi:
                        if (value > tempRX) { tempRX = value; _rx = value; }
                        break;
                    case X360Axis.RX_Lo:
                        if (value > tempRX) { tempRX = value; _rx = -value; }
                        break;

                    case X360Axis.RY_Hi:
                        if (value > tempRY) { tempRY = value; _ry = value; }
                        break;
                    case X360Axis.RY_Lo:
                        if (value > tempRY) { tempRY = value; _ry = -value; }
                        break;

                    case X360Axis.LT:
                        _lt = value;
                        break;
                    case X360Axis.RT:
                        _rt = value;
                        break;

                    default:
                        break;
                }
            }

            public void Update()
            {
                if (_controller == null)
                {
                    return;
                }

                // reset temps for next frame's "strongest value wins" resolution
                tempLX = -10;
                tempLY = -10;
                tempRX = -10;
                tempRY = -10;

                _controller.SetButtonState(Xbox360Button.Up, _up);
                _controller.SetButtonState(Xbox360Button.Down, _down);
                _controller.SetButtonState(Xbox360Button.Left, _left);
                _controller.SetButtonState(Xbox360Button.Right, _right);
                _controller.SetButtonState(Xbox360Button.A, _a);
                _controller.SetButtonState(Xbox360Button.B, _b);
                _controller.SetButtonState(Xbox360Button.X, _x);
                _controller.SetButtonState(Xbox360Button.Y, _y);
                _controller.SetButtonState(Xbox360Button.LeftShoulder, _lb);
                _controller.SetButtonState(Xbox360Button.RightShoulder, _rb);
                _controller.SetButtonState(Xbox360Button.LeftThumb, _ls);
                _controller.SetButtonState(Xbox360Button.RightThumb, _rs);
                _controller.SetButtonState(Xbox360Button.Start, _start);
                _controller.SetButtonState(Xbox360Button.Back, _back);
                _controller.SetButtonState(Xbox360Button.Guide, _guide);

                _controller.SetAxisValue(Xbox360Axis.LeftThumbX, GetRawAxis(_lx));
                _controller.SetAxisValue(Xbox360Axis.LeftThumbY, GetRawAxis(_ly));
                _controller.SetAxisValue(Xbox360Axis.RightThumbX, GetRawAxis(_rx));
                _controller.SetAxisValue(Xbox360Axis.RightThumbY, GetRawAxis(_ry));

                _controller.SetSliderValue(Xbox360Slider.LeftTrigger, GetRawTrigger(_lt));
                _controller.SetSliderValue(Xbox360Slider.RightTrigger, GetRawTrigger(_rt));
            }

            public short GetRawAxis(float axis)
            {
                if (axis > 1.0f)
                {
                    return short.MaxValue;
                }
                if (axis < -1.0f)
                {
                    return (short)-short.MaxValue;
                }

                return (short)(axis * short.MaxValue);
            }

            public byte GetRawTrigger(float trigger)
            {
                if (trigger > 1.0f)
                {
                    return 0xFF;
                }
                if (trigger < 0.0f)
                {
                    return 0;
                }

                return (byte)(trigger * 0xFF);
            }
        }
    }
}
