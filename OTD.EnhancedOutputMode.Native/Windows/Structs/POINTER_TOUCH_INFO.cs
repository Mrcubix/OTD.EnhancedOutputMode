using System.Runtime.InteropServices;

namespace OTD.EnhancedOutputMode.Native.Windows.Structs
{
    [StructLayout(LayoutKind.Sequential)]
    public partial struct POINTER_TOUCH_INFO
    {
        public POINTER_INFO pointerInfo;
        public uint touchFlags;
        public uint touchMask;
        public RECT rcContact;
        public RECT rcContactRaw;
        public uint orientation;
        public uint pressure;
    }
}