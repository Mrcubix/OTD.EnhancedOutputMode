using System.Numerics;
using System.Runtime.InteropServices;

namespace OTD.EnhancedOutputMode.Native.Windows.Structs
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;

        public POINT(int x, int y)
        {
            X = x;
            Y = y;
        }

        public static implicit operator POINT(Vector2 vector) => new((int)vector.X, (int)vector.Y);
    }
}