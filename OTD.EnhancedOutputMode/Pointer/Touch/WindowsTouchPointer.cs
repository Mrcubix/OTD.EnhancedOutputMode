using System;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Tablet.Touch;
using OTD.EnhancedOutputMode.Lib.Platform.Pointer;
using OTD.EnhancedOutputMode.Native.Windows;
using OTD.EnhancedOutputMode.Native.Windows.Structs;
using OTD.EnhancedOutputMode.Native.Windows.Enums;
using OTD.EnhancedOutputMode.Lib.Interface;

namespace OTD.EnhancedOutputMode.Pointers.Touch
{
    public sealed class WindowsTouchPointer : ITouchPointer, IInitialize, IDisposable
    {
        public const string GROUP = "WindowsTouchPointer";

        private readonly uint _count;

        private POINTER_TYPE_INFO[] _pointers = Array.Empty<POINTER_TYPE_INFO>();
        private IntPtr _touchHandle;

        private bool[] _draggingTouches = Array.Empty<bool>();
        private bool _userWarned;
        private bool _lastInjectionResult;
        private bool _dirty;

        public WindowsTouchPointer(uint count)
        {
            _count = count;
            _draggingTouches = new bool[count];
        }

        public void Initialize()
        {
            // Overrides windows settings unless default is used
            _touchHandle = NativeMethods.CreateSyntheticPointerDevice(POINTER_INPUT_TYPE.PT_TOUCH, _count, POINTER_FEEDBACK_MODE.POINTER_FEEDBACK_DEFAULT);

            var err = Marshal.GetLastWin32Error();

            if (err < 0 || _touchHandle == IntPtr.Zero)
                throw new Exception($"Failed to create synthetic pointer device. Error code: {err}");

            _pointers = BuildPointers(_touchHandle, _count);

            // First pointer will always be the primary, also required by M$'s doc
            _pointers[0].SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_PRIMARY);
        }

        public void SetContacts(TouchPoint[] contacts)
        {
            if (_userWarned == false && contacts.Length > _count)
            {
                Log.Write(GROUP, "Attempted to set more contacts than the pointer was initialized with.\n" +
                                $"Any touches past index {_count - 1} will be ignored", LogLevel.Warning);

                _userWarned = true;
            }

            var target = NativeMethods.GetForegroundWindow();

            var maxIndex = Math.Min(contacts.Length, _count);

            for (uint i = 0; i < maxIndex; i++)
            {
                var contact = contacts[i];

                if (contact == null)
                {
                    SetInactive(i);
                    continue;
                }

                var x = (int)contact.Position.X;
                var y = (int)contact.Position.Y;

                // TODO: When touch contact parsing is added to OTD, convert the contact's size to a RECT and pass it to SetActive
                var rect = new RECT(x - 2, y - 2, x + 2, y + 2);

                UpdateContact(i, target, contact.Position, rect);
            }

            _dirty = true;
        }

        /*
            Enter "Hover" / "Hover Update" : POINTER_FLAG_INRANGE | POINTER_FLAG_UPDATE
            Transition "Dragging" : POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_DOWN
            Update "Dragging" : POINTER_FLAG_INRANGE | POINTER_FLAG_INCONTACT | POINTER_FLAG_UPDATE
            Transition "Hover from Dragging" : POINTER_FLAG_INRANGE | POINTER_FLAG_UP
            Leave range : POINTER_FLAG_CANCELED | POINTER_FLAG_UPDATE
        */
        private void UpdateContact(uint index, IntPtr target, POINT point, RECT contactRect)
        {
            var pointer = _pointers[index];
            
            // The location of the pointer in pixel coordinates relative to the upper-left corner of the display.
            pointer.Anonymous.touchInfo.pointerInfo.ptPixelLocation = point;
            pointer.Anonymous.touchInfo.pointerInfo.ptPixelLocationRaw = point;

            // The size of the contact area, in pixels.
            pointer.Anonymous.touchInfo.rcContact = contactRect;
            pointer.Anonymous.touchInfo.rcContactRaw = contactRect;

            // Which window should receive the touch input
            pointer.Anonymous.touchInfo.pointerInfo.hwndTarget = target;

            if (contactRect.IsZero()) 
                HandleHover(ref pointer, index);
            else
                HandleContact(ref pointer, index);

            _pointers[index] = pointer;
        }

        private void HandleHover(ref POINTER_TYPE_INFO pointer, uint index)
        {
            var flags = pointer.Anonymous.touchInfo.pointerInfo.pointerFlags;

            if (flags == POINTER_FLAGS.POINTER_FLAG_UPDATE || flags == POINTER_FLAGS.POINTER_FLAG_NONE) // Out Of Range => Hovering
            {
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE); // ( POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UPDATE )

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UPDATE )
                );
            }
            else if (pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INCONTACT)) // Dragging => Hovering
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_INCONTACT | POINTER_FLAGS.POINTER_FLAG_DOWN | POINTER_FLAGS.POINTER_FLAG_UPDATE);
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UP); // ( POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP )

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP )
                );
            }
            else if (pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_UP)) // Report just after transition Dragging => Hovering
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UP);
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UPDATE); // ( POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UPDATE )

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UPDATE )
                );
            }

            _draggingTouches[index] = false;
        }

        private void HandleContact(ref POINTER_TYPE_INFO pointer, uint index)
        {
            var flags = pointer.Anonymous.touchInfo.pointerInfo.pointerFlags;
            
            if (flags == POINTER_FLAGS.POINTER_FLAG_UPDATE || 
                flags == POINTER_FLAGS.POINTER_FLAG_NONE   || 
                _draggingTouches[index] == false) // Hover or Out Of Range => Dragging
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UPDATE);
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_INCONTACT | POINTER_FLAGS.POINTER_FLAG_DOWN); 

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_INCONTACT | POINTER_FLAGS.POINTER_FLAG_DOWN )
                );
            }
            else if (pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_DOWN)) // Report just after transition Hover or Out Of Range => Dragging
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_DOWN);

                // ( POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_INCONTACT | POINTER_FLAGS.POINTER_FLAG_UPDATE )
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UPDATE);

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_INCONTACT | POINTER_FLAGS.POINTER_FLAG_UPDATE )
                );
            }

            _draggingTouches[index] = true;
        }

        private void SetInactive(uint index)
        {
            var pointer = _pointers[index];

            // Drag => OOR, send one last ( POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP ) event
            if (pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INCONTACT))
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_INCONTACT | POINTER_FLAGS.POINTER_FLAG_UPDATE | POINTER_FLAGS.POINTER_FLAG_DOWN);

                // ( POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP )
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UP); 

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP)
                );
            }
            else if (pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP))
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_INRANGE | POINTER_FLAGS.POINTER_FLAG_UP);
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_CANCELED | POINTER_FLAGS.POINTER_FLAG_UPDATE);

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_CANCELED | POINTER_FLAGS.POINTER_FLAG_UPDATE)
                );
            }
            else
            {
                pointer.UnsetPointerFlag(POINTER_FLAGS.POINTER_FLAG_CANCELED);
                pointer.SetPointerFlag(POINTER_FLAGS.POINTER_FLAG_UPDATE);

                Debug.Assert(
                    pointer.HasFlag(POINTER_FLAGS.POINTER_FLAG_UPDATE)
                );
            }

            _pointers[index] = pointer;

            _draggingTouches[index] = false;
        }

        #region Synchronous Pointer

        public void Reset()
        {
            for (uint i = 0; i < _count; i++)
                SetInactive(i);

            _dirty = true;
        }

        public void Flush()
        {
            if (_dirty)
            {
                _lastInjectionResult = NativeMethods.InjectSyntheticPointerInput(_touchHandle, _pointers, _count);

                if (_lastInjectionResult == false)
                {
                    Log.Write(GROUP, $"Input injection failed. Reason: {Marshal.GetLastWin32Error()}", LogLevel.Error);
                }

                _dirty = false;
            }
        }

        #endregion

        #region Disposal

        public void Dispose()
        {
            NativeMethods.DestroySyntheticPointerDevice(_touchHandle);
        }

        #endregion

        #region Static Methods

        internal static POINTER_TYPE_INFO[] BuildPointers(IntPtr handle, uint count)
        {
            var pointers = new POINTER_TYPE_INFO[count];

            for (uint i = 0; i < count; i++)
            {
                var info = new POINTER_INFO
                {
                    pointerType = POINTER_INPUT_TYPE.PT_TOUCH,
                    frameId = 0,
                    pointerId = i + 1,
                    pointerFlags = POINTER_FLAGS.POINTER_FLAG_NONE,
                    sourceDevice = handle,
                    ptPixelLocation = new POINT(0, 0),
                    ptPixelLocationRaw = new POINT(0, 0),
                    dwTime = 0,
                    historyCount = 0,
                    dwKeyStates = 0,
                    PerformanceCount = 0,
                    ButtonChangeType = POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_NONE
                };

                var pointer = new POINTER_TOUCH_INFO
                {
                    pointerInfo = info,
                    touchFlags = NativeMethods.TOUCH_FLAG_NONE,
                    touchMask = NativeMethods.TOUCH_MASK_CONTACTAREA //NativeMethods.TOUCH_MASK_PRESSURE
                };

                pointers[i] = new POINTER_TYPE_INFO
                {
                    pointerType = POINTER_INPUT_TYPE.PT_TOUCH,
                    Anonymous = new()
                    {
                        touchInfo = pointer
                    }
                };
            }

            return pointers;
        }

        #endregion
    }
}