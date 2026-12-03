using System.Runtime.InteropServices;

namespace OTD.EnhancedOutputMode.Native.Windows.Structs
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;

        public RECT(int left, int top, int right, int bottom)
        {
            this.left = left;
            this.top = top;
            this.right = right;
            this.bottom = bottom;
        }

        public bool IsZero() => left == 0 && top == 0 && right == 0 && bottom == 0;
    }
}