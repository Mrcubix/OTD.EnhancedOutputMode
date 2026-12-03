using System;
using OTD.EnhancedOutputMode.Lib.Platform.Pointer;
using OTD.EnhancedOutputMode.Pointers.Touch;

#nullable enable

namespace OTD.EnhancedOutputMode
{
    public static class SystemInterop
    {
        public static ITouchPointer? TouchscreenPointer => GetTouchscreenPointer();

        public static ITouchPointer? TouchpadPointer => GetTouchpadPointer();
        
        private static ITouchPointer? GetTouchscreenPointer()
        {
            if (OperatingSystem.IsWindows() && Environment.OSVersion.Version.Build >= 17763)
                return new WindowsTouchPointer(10);
            else if (OperatingSystem.IsLinux())
                return new LinuxTouchPointer(16, true);
            else
                return null;
        }

        private static ITouchPointer? GetTouchpadPointer()
        {
            //if (OperatingSystem.IsWindows() && Environment.OSVersion.Version.Build >= 17763)
                //return new WindowsTouchPointer(10);
            if (OperatingSystem.IsLinux())
                return new LinuxTouchPointer(16);
            else
                return null;
        }
    }
}