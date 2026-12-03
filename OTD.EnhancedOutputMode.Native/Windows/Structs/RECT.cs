using System.Runtime.InteropServices;

namespace OTD.EnhancedOutputMode.Native.Windows.Structs
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT(int left, int top, int right, int bottom)
    {
        public int left = left;
        public int top = top;
        public int right = right;
        public int bottom = bottom;

        public bool IsZero() => left == 0 && top == 0 && right == 0 && bottom == 0;
    }
}