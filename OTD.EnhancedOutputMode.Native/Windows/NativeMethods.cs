using System.Runtime.InteropServices;
using OTD.EnhancedOutputMode.Native.Windows.Enums;
using OTD.EnhancedOutputMode.Native.Windows.Structs;

namespace OTD.EnhancedOutputMode.Native.Windows
{
    using HANDLE = IntPtr;
    using HWND = IntPtr;
    using DWORD = UInt32;

    public static class NativeMethods
    {
        public const uint TOUCH_FLAG_NONE = 0U;

        public const uint TOUCH_MASK_NONE = 0U;

        public const uint TOUCH_MASK_CONTACTAREA = 1U;

        public const uint TOUCH_MASK_ORIENTATION = 2U;

        public const uint TOUCH_MASK_PRESSURE = 4U;

        [DllImport("user32.dll", SetLastError = true, CallingConvention = CallingConvention.StdCall)]
        public static extern HANDLE CreateSyntheticPointerDevice(POINTER_INPUT_TYPE pointerType, ulong maxCount, POINTER_FEEDBACK_MODE mode);

        [DllImport("USER32.dll", SetLastError = true, CallingConvention = CallingConvention.StdCall)]
        public static extern void DestroySyntheticPointerDevice(HANDLE device);

        [DllImport("user32.dll", SetLastError = true, CallingConvention = CallingConvention.StdCall)]
        public static extern HWND GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true, CallingConvention = CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool InjectSyntheticPointerInput(HANDLE device, [In, MarshalAs(UnmanagedType.LPArray)] POINTER_TYPE_INFO[] pointerInfo, uint count);
    }
}
