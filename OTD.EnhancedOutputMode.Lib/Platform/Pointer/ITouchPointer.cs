using OpenTabletDriver.Plugin.Platform.Pointer;
using OpenTabletDriver.Plugin.Tablet.Touch;

namespace OTD.EnhancedOutputMode.Lib.Platform.Pointer
{
    public interface ITouchPointer : ISynchronousPointer
    {
        void SetContacts(TouchPoint[] contacts);
    }
}