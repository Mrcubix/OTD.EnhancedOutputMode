using System;
using OTD.EnhancedOutputMode.Lib.Platform.Pointer;
using OTD.EnhancedOutputMode.Pointers.Touch;

namespace OTD.EnhancedOutputMode
{
    public static class SystemInterop
    {
        public static ITouchPointer? TouchPointer => GetTouchPointer();
        
        private static ITouchPointer? GetTouchPointer()
        {
            if (OperatingSystem.IsWindows() && Environment.OSVersion.Version.Build >= 17763)
                return new WindowsTouchPointer(10);
            //else if (OperatingSystem.IsLinux())
            //    return new LinuxTouchPointer(32);
            else
                return null;
        }
    }
}