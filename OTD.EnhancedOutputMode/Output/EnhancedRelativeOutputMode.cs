using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.DependencyInjection;
using OpenTabletDriver.Plugin.Output;
using OpenTabletDriver.Plugin.Platform.Pointer;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Touch;
using OpenTabletDriver.Plugin.Timing;
using OTD.EnhancedOutputMode.Lib.Interface;
using OTD.EnhancedOutputMode.Lib.Tools;
using OTD.EnhancedOutputMode.Lib.Tablet;
using OTD.EnhancedOutputMode.Lib.Platform.Pointer;
using OTD.EnhancedOutputMode.Pointers.Touch;

namespace OTD.EnhancedOutputMode.Output
{
    [PluginName("Enhanced Relative Mode")]
    public class EnhancedRelativeOutputMode : RelativeOutputMode
    {
        private readonly TouchConvertedReport _touchConvertedReport;
        private readonly ITabletReport _convertedReport;
        private readonly HPETDeltaStopwatch _penStopwatch = new(true);
        private DigitizerSpecifications _touchDigitizer = new();
        private bool _skipReport = false;
        private uint _maxPressure = 1024;
        private int _lastTouchID = -1;
        private Vector2? _lastTransformedTouchPos;
        private Vector2 _lastPos;

        private bool _initialized = false;
        private bool _isDisposed;

#pragma warning disable CS8618
        public EnhancedRelativeOutputMode()
        {
            _touchConvertedReport = new TouchConvertedReport();
            _convertedReport = _touchConvertedReport;
        }
#pragma warning restore CS8618

        [Resolved]
        public override IRelativePointer Pointer { set; get; }

        public ITouchPointer? TouchPointer { set; get; } = SystemInterop.TouchpadPointer ?? null;
        public Matrix3x2 TouchTransformationMatrix { get; protected set; }

        public IList<IAuxFilter> AuxFilters { get; set; } = Array.Empty<IAuxFilter>();
        public TouchSettings TouchSettings { get; set; }

        public override TabletReference Tablet
        {
            get => base.Tablet;
            set
            {
                _maxPressure = Tablet?.Properties.Specifications.Pen?.MaxPressure ?? 1024;
                base.Tablet = value;
            }
        }

        #region Initialization

        public void Initialize()
        {
            if (Elements == null || Tablet == null)
                return;

            TouchSettings = Elements.OfType<TouchSettings>().FirstOrDefault() ?? TouchSettings.Default;

            InitializeTouch(Tablet);

            // Gather custom filters
            // TODO: someone replace this system with the IPositionedPipelineElement bullshit somehow
            AuxFilters = Elements.OfType<IAuxFilter>().ToList();

            // Initialize filters that require initialization
            foreach (var filter in Elements.OfType<IInitialize>())
                filter.Initialize();

            if (TouchSettings.EnableNativeTouch)
            {
                if (TouchPointer is LinuxTouchPointer linuxTouchPointer)
                {
                    linuxTouchPointer.DeviceDimensions = new(_touchDigitizer.MaxX, _touchDigitizer.MaxY);
                    linuxTouchPointer.Resolutions = new(_touchDigitizer.MaxX / _touchDigitizer.Width, _touchDigitizer.MaxY / _touchDigitizer.Height);
                }

                if (TouchPointer is IInitialize needInit)
                    needInit.Initialize();
                
                TouchTransformationMatrix = CreateTouchTransformMatrix();
            }
            else
            {
                TouchTransformationMatrix = TransformationMatrix;

                if (TouchSettings.MatchPenSensibilityInRelativeMode)
                    UpdateTouchTransformMatrix();
            }

            _maxPressure = TouchSettings.DisablePressureEmulation ? 0 : Tablet.Properties.Specifications.Pen?.MaxPressure ?? 1024;

            _initialized = true;
        }

        private void InitializeTouch(TabletReference tabletReference)
        {
            var digitizer = tabletReference.Properties.Specifications.Digitizer;
            var touch = tabletReference.Properties.Specifications.Touch;

            Vector2 maxes;

            // TODO, currently, TouchSettings isn't getting its values set early enough, we might want to load them from elsewhere
            if (touch != null)
                maxes = new Vector2(touch.MaxX, touch.MaxY);
            else if (TouchSettings.Maxes != Vector2.Zero)
                maxes = TouchSettings.Maxes;
            else
                maxes = new Vector2(4095, 4095);

            // Set touch digitizer specifications
            _touchDigitizer = new DigitizerSpecifications
            {
                Width = digitizer.Width,
                Height = digitizer.Height,
                MaxX = (int)maxes.X,
                MaxY = (int)maxes.Y,
            };

            _maxPressure = TouchSettings.DisablePressureEmulation ? 0 : _maxPressure;
        }

        protected virtual Matrix3x2 CreateTouchTransformMatrix()
        {
            var res = Matrix3x2.CreateTranslation(
                -_touchDigitizer.MaxX, -_touchDigitizer.MaxY);

            res *= Matrix3x2.CreateRotation(
                (float)(-Rotation * System.Math.PI / 180));

            return res;
        }

        private void UpdateTouchTransformMatrix()
        {
            // Pen & Touch digitizer suffer from a difference in resolution, 
            // resulting in different speeds for the same sensitivity.
            var XMultiplier = Tablet.Properties.Specifications.Digitizer.MaxX / TouchSettings.MaxX;
            var YMultiplier = Tablet.Properties.Specifications.Digitizer.MaxY / TouchSettings.MaxY;

            // This should achieve about the same speed as the pen
            TouchTransformationMatrix = TransformationMatrix * Matrix3x2.CreateScale(XMultiplier, YMultiplier);
        }

        #endregion

        #region Report Handling

        public override void Consume(IDeviceReport report)
        {
            if(!_initialized)
                Initialize();

            if (report is ITouchReport touchReport)
                report = Transform(touchReport);

            base.Consume(report);
        }

        public override void Read(IDeviceReport deviceReport)
        {
            if (deviceReport is ITouchReport touchReport)
            {
                if (TouchSettings == null || !TouchSettings.IsTouchToggled) return;

                // Check if the pen was in range recently and skip report if it was
                if (TouchSettings.DisableWhenPenInRange && _penStopwatch.Elapsed < TouchSettings.PenResetTimeSpan)
                    return;

                // Skip the rest of the handling if we send touch events to the OS.
                // Disabling this option falls back to objectively terrible single touch handling.
                if (TouchSettings.EnableNativeTouch)
                {
                    base.Read(deviceReport);
                    return;
                }

                _touchConvertedReport.HandleReport(touchReport, _lastPos, _maxPressure);

                // Cancel pressure on first report to avoid sudden panning
                if (TouchSettings.DisablePressureEmulation == false && _lastTouchID == -1 && _touchConvertedReport.CurrentFirstTouchID != -1)
                    _convertedReport.Pressure = 0;

                if (_lastTouchID != _touchConvertedReport.CurrentFirstTouchID)
                {
                    if (_touchConvertedReport.CurrentFirstTouchID == -1)
                        base.Read(_convertedReport);
                    else // The touch point that was moving the cursor changed, skip this report as it would cause a large delta
                    {
                        _lastPos = _convertedReport.Position;
                        _skipReport = true;
                    }
                }

                _lastTouchID = _touchConvertedReport.CurrentFirstTouchID;

                // Skip the report if the pressure is 0 or if the touch point changed
                if (_touchConvertedReport.InRange && _skipReport == false)
                {
                    _lastPos = _convertedReport.Position;
                    base.Read(_convertedReport); // We send another report instead of overwriting the touch report since plugins might rely on it
                }
                else if (_skipReport)
                {
                    _lastTransformedTouchPos = null;
                    _skipReport = false;
                }
            }
            else if (deviceReport is IAbsolutePositionReport) // Restart the pen stopwatch when a pen report is received
                if (TouchSettings.DisableWhenPenInRange)
                    _penStopwatch.Restart();

            base.Read(deviceReport);
        }

        protected override IAbsolutePositionReport Transform(IAbsolutePositionReport report)
        {
            if (report is not TouchConvertedReport)
                return base.Transform(report);

            var pos = Vector2.Transform(report.Position, TouchTransformationMatrix);
            var delta = pos - _lastTransformedTouchPos;
            _lastTransformedTouchPos = pos;

            report.Position = delta.GetValueOrDefault();

            return report;
        }

        protected virtual ITouchReport Transform(ITouchReport report)
        {
            for (uint index = 0; index < report.Touches.Length; index++)
            {
                var point = report.Touches[index];

                if (point == null)
                    continue;

                var pos = Vector2.Transform(point.Position, this.TouchTransformationMatrix);

                report.Touches[index] = new TouchPoint
                {
                    TouchID = point.TouchID,
                    Position = pos
                };
            }

            return report;
        }

        protected override void OnOutput(IDeviceReport report)
        {
            if (report is IAuxReport auxReport)
            {
                foreach (var auxFilter in AuxFilters)
                    auxReport = auxFilter.AuxFilter(auxReport);
            }
            if (TouchSettings.EnableNativeTouch && TouchPointer != null && report is ITouchReport touchReport)
                TouchPointer.SetContacts(touchReport.Touches);
            if (TouchPointer is ITouchPointer touchPointer)
            {
                if (report is OutOfRangeReport)
                    touchPointer.Reset();
                touchPointer.Flush();
            }

            base.OnOutput(report);
        }

        #endregion

        #region Disposal

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (_isDisposed) return;

            if (disposing)
                if (TouchSettings.EnableNativeTouch && TouchPointer is IDisposable disposable)
                    disposable.Dispose();
                
            _isDisposed = true;
        }

        #endregion
    }
}