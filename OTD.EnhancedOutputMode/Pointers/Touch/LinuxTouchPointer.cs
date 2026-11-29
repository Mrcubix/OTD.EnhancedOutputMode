using System;
using System.Numerics;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet.Touch;
using OTD.EnhancedOutputMode.Lib.Interface;
using OTD.EnhancedOutputMode.Lib.Platform.Pointer;
using OTD.EnhancedOutputMode.Native.Linux;
using OTD.EnhancedOutputMode.Native.Linux.Evdev;

namespace OTD.EnhancedOutputMode.Pointers.Touch
{
    public unsafe sealed class LinuxTouchPointer : ITouchPointer, IInitialize, IDisposable
    {
        public const string GROUP = "LinuxTouchPointer";

        private readonly EvdevDevice _device;
        private bool[] _lastActiveTouches = Array.Empty<bool>();
        private bool[] _activeTouches = Array.Empty<bool>();
        private uint _currentCount = 0;
        private uint _lastCount = 0;
        private bool _dirty = false;

        private bool _userWarned;
        private bool _isTouchScreen;
        private uint _count;
        
        public Vector2 DeviceDimensions { get; set; }
        public Vector2 Resolutions { get; set; } = Vector2.One;
        public bool IsTouchscreen = false;

        #region Initialization

        public LinuxTouchPointer(uint count, bool isTouchscreen = false)
        {
            _count = count;
            _isTouchScreen = isTouchscreen;

            _lastActiveTouches = new bool[count];
            _activeTouches = new bool[count];

            // if INPUT_PROP_DIRECT is enabled, then it works like a touchscreen
            // Otherwise, it works like a trackpad, both with multi-touch.
            if (isTouchscreen)
            {
                _device = new("Enhanced Output Mode Virtual Touchscreen");
                _device.EnableProperty(InputProperty.INPUT_PROP_DIRECT);
            }
            else
            {
                _device = new("Enhanced Output Mode Virtual Touchpad");
            }

            _device.EnableProperty(InputProperty.INPUT_PROP_POINTER);
            
            _device.EnableType(EventType.EV_ABS);
        }

        private void EnableCustomCodes()
        {
            // multi-touch Slot
            var slot = new input_absinfo
            {
                maximum = 10
            };

            input_absinfo* slotPtr = &slot;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_SLOT, (IntPtr)slotPtr);

            // multi-touch Tracking ID
            var trackingId = new input_absinfo
            {
                maximum = 10,
            };

            input_absinfo* trackingIdPtr = &trackingId;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_TRACKING_ID, (IntPtr)trackingIdPtr);

            // X Multi-touch
            var xAbsMulti = new input_absinfo
            {
                maximum = (int)DeviceDimensions.X,
                resolution = (int)Resolutions.X
            };

            input_absinfo* xMultiPtr = &xAbsMulti;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_POSITION_X, (IntPtr)xMultiPtr);

            // Y Multi-touch
            var yAbsMulti = new input_absinfo
            {
                maximum = (int)DeviceDimensions.Y,
                resolution = (int)Resolutions.Y
            };

            input_absinfo* yMultiPtr = &yAbsMulti;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_POSITION_Y, (IntPtr)yMultiPtr);

            // Major Contact Size
            var major = new input_absinfo
            {
                maximum = 100
            };

            input_absinfo* majorPtr = &major;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_TOUCH_MAJOR, (IntPtr)majorPtr);

            // minor Contact Size
            var minor = new input_absinfo
            {
                maximum = 100
            };

            input_absinfo* minorPtr = &minor;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_TOUCH_MINOR, (IntPtr)minorPtr);

            // minor Contact Size
            var orientation = new input_absinfo
            {
                maximum = 1
            };

            input_absinfo* orientationPtr = &orientation;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_MT_ORIENTATION, (IntPtr)orientationPtr);

            // X Single
            var xAbs = new input_absinfo
            {
                maximum = (int)DeviceDimensions.X,
                resolution = (int)Resolutions.X
            };

            input_absinfo* xPtr = &xAbs;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_X, (IntPtr)xPtr);

            // Y Single
            var yAbs = new input_absinfo
            {
                maximum = (int)DeviceDimensions.Y,
                resolution = (int)Resolutions.Y
            };

            input_absinfo* yPtr = &yAbs;
            _device.EnableCustomCode(EventType.EV_ABS, EventCode.ABS_Y, (IntPtr)yPtr);
        }

        #endregion

        public void Initialize()
        {
            EnableCustomCodes();

            _device.EnableTypeCodes(
                EventType.EV_KEY,
                EventCode.BTN_TOUCH,
                EventCode.BTN_TOOL_FINGER,
                EventCode.BTN_TOOL_DOUBLETAP,
                EventCode.BTN_TOOL_TRIPLETAP,
                EventCode.BTN_TOOL_QUADTAP,
                EventCode.BTN_TOOL_QUINTTAP
            );

            var result = _device.Initialize();
            var deviceType = _isTouchScreen ? "touchscreen" : "touchpad";

            switch (result)
            {
                case ERRNO.NONE:
                    Console.WriteLine($"Evdev: Successfully initialized virtual {deviceType} device. (code {result})");
                    break;
                default:
                    Console.WriteLine($"Evdev: Failed to initialize virtual {deviceType} device. (error code {result})");
                    break;
            }
        }

        public void SetContacts(TouchPoint[] contacts)
        {
            if (_userWarned == false && contacts.Length > _count)
            {
                Log.Write(GROUP, "Attempted to set more contacts than the pointer was initialized with.\n" +
                                $"Any touches past index {_count - 1} will be ignored", LogLevel.Warning);

                _userWarned = true;
            }

            _currentCount = 0;

            for (uint i = 0; i < contacts.Length; i++)
            {
                var contact = contacts[i];

                if (contact == null)
                {
                    SetInactive(i);
                    continue;
                }

                // TODO: When touch contact parsing is added to OTD, convert the contact's size to a RECT and pass it to SetActive
                var rect = new Vector2(100, 100);

                UpdateContact(i, contact.Position, rect);
            }

            if (_currentCount == 1 & contacts[0] != null)
                UpdatePrimary(contacts[0].Position);

            _dirty = true;
        }

        private void UpdateContact(uint index, Vector2 point, Vector2 contactRect)
        {
            var maxAxis = Math.Max(contactRect.X, contactRect.Y);
            var minAxis = Math.Min(contactRect.X, contactRect.Y);
            bool orientation = contactRect.X > contactRect.Y;

            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_SLOT, (int)index);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_TRACKING_ID, (int)index);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_POSITION_X, (int)point.X);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_POSITION_Y, (int)point.Y);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_TOUCH_MAJOR, (int)maxAxis);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_TOUCH_MINOR, (int)minAxis);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_ORIENTATION, orientation ? 1 : 0);

            if (index == 0)
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOUCH, 1);

            _device.Write(EventType.EV_SYN, EventCode.SYN_MT_REPORT, 0);

            _activeTouches[index] = true;
            _currentCount++;
        }

        private void UpdatePrimary(Vector2 point)
        {
            _device.Write(EventType.EV_ABS, EventCode.ABS_X, (int)point.X);
            _device.Write(EventType.EV_ABS, EventCode.ABS_Y, (int)point.Y);
        }

        public void SetInactive(uint index)
        {
            if (_lastActiveTouches[index] == false) return;

            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_SLOT, (int)index);
            _device.Write(EventType.EV_ABS, EventCode.ABS_MT_TRACKING_ID, -1);

            if (_currentCount == 1)
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOUCH, 0);

            _device.Write(EventType.EV_SYN, EventCode.SYN_MT_REPORT, 0);

            _activeTouches[index] = false;
            _currentCount--;
        }

        private void WriteMultitouchEvent()
        {
            if (_currentCount > 0 || _lastCount > 0)
            {
                // We need to write different Event codes & values depending on a specific number of fingers being released of not
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOOL_FINGER, _currentCount == 1 ? 1 : 0);
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOOL_DOUBLETAP, _currentCount == 2 ? 1 : 0);
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOOL_TRIPLETAP, _currentCount == 3 ? 1 : 0);
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOOL_QUADTAP, _currentCount == 4 ? 1 : 0);
                _device.Write(EventType.EV_KEY, EventCode.BTN_TOOL_QUINTTAP, _currentCount == 5 ? 1 : 0);
            }
        }

        #region Synchronous Pointer

        public void Reset()
        {
            for (uint index = 0; index < _count; index++)
                SetInactive(index);

            _dirty = true;
        }

        public void Flush()
        {
            if (_dirty)
            {
                WriteMultitouchEvent();
                
                _device.Sync();

                _lastCount = _currentCount;
                _lastActiveTouches = (bool[])_activeTouches.Clone();
                
                _currentCount = 0;
                Array.Fill(_activeTouches, false);

                _dirty = false;
            }
        }

        #endregion

        #region Disposal

        public void Dispose()
        {
            _device.Dispose();
        }

        #endregion
    }
}