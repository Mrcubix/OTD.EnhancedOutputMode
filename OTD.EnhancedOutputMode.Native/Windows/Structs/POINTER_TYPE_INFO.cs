using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using OTD.EnhancedOutputMode.Native.Windows.Enums;

namespace OTD.EnhancedOutputMode.Native.Windows.Structs
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINTER_TYPE_INFO
    {
        public POINTER_INPUT_TYPE pointerType;
        public AnonymousUnion Anonymous;

        [UnscopedRef]
        public ref POINTER_INFO PointerInfo => ref Anonymous.pointerInfo;

        [UnscopedRef]
        public ref POINTER_TOUCH_INFO TouchInfo => ref Anonymous.touchInfo;

        [UnscopedRef]
        public ref POINTER_PEN_INFO PenInfo => ref Anonymous.penInfo;

        [StructLayout(LayoutKind.Explicit)]
        public struct AnonymousUnion
        {
            [FieldOffset(0)]
            public POINTER_INFO pointerInfo;

            [FieldOffset(0)]
            public POINTER_TOUCH_INFO touchInfo;

            [FieldOffset(0)]
            public POINTER_PEN_INFO penInfo;
        }

        public void SetPointerFlag(POINTER_FLAGS flags)
        {
            Anonymous.touchInfo.pointerInfo.pointerFlags |= flags;
        }

        public void UnsetPointerFlag(POINTER_FLAGS flags)
        {
            Anonymous.touchInfo.pointerInfo.pointerFlags &= ~flags;
        }

        public bool HasFlag(POINTER_FLAGS flags)
        {
            return Anonymous.penInfo.pointerInfo.pointerFlags.HasFlag(flags) ||
                   Anonymous.touchInfo.pointerInfo.pointerFlags.HasFlag(flags);
        }
    }
}