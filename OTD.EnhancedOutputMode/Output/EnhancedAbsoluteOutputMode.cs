using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenTabletDriver.Desktop.Interop;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.Output;
using OpenTabletDriver.Plugin.Platform.Pointer;
using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Touch;
using OpenTabletDriver.Plugin.Timing;
using OTD.EnhancedOutputMode.Lib.Interface;
using OTD.EnhancedOutputMode.Lib.Tools;
using OTD.EnhancedOutputMode.Lib.Tablet;
using OTD.EnhancedOutputMode.Pointers.Touch;
using OTD.EnhancedOutputMode.Lib.Platform.Pointer;

namespace OTD.EnhancedOutputMode.Output
{
    [PluginName("Enhanced Absolute Mode")]
    public class EnhancedAbsoluteOutputMode : AbsoluteOutputMode, IPointerOutputMode<IAbsolutePointer>, IDisposable
    {
        private readonly TouchConvertedReport _touchConvertedReport = new TouchConvertedReport();
        private ITabletReport _convertedReport;
        private HPETDeltaStopwatch _penStopwatch = new(true);
        private IList<IFilter> filters, preFilters, postFilters;
        private int _lastTouchID = -1;

        private uint _maxPressure = 1024;
        private Vector2 _lastPos;
        private Vector2 min, max;

        private bool _initialized = false;
        private bool _isDisposed;

        public ITouchPointer TouchPointer { set; get; } = SystemInterop.TouchscreenPointer ?? null;
        public Matrix3x2 TouchTransformationMatrix { get; private set; }

        public override IAbsolutePointer Pointer => OpenTabletDriver.Desktop.Interop.SystemInterop.AbsolutePointer;

        public IList<IGateFilter> GateFilters { get; private set; } = Array.Empty<IGateFilter>();
        public IList<IAuxFilter> AuxFilters { get; private set; } = Array.Empty<IAuxFilter>();
        public TouchSettings TouchSettings { get; private set; }

        #region Initialization

        private void Initialize()
        {
            if (Filters == null) return;

            this.filters = Filters ?? Array.Empty<IFilter>();
            TouchSettings = TouchSettings.Instance ?? TouchSettings.Default;

            // Gather custom filters
            GateFilters = Filters.OfType<IGateFilter>().ToList();
            AuxFilters = Filters.OfType<IAuxFilter>().ToList();

            // Initialize filters that require initialization
            foreach (var filter in Filters.OfType<IInitialize>())
                filter.Initialize();

            var virtualScreen = OpenTabletDriver.Desktop.Interop.SystemInterop.VirtualScreen;

            if (TouchPointer is LinuxTouchPointer linuxTouchPointer)
                linuxTouchPointer.DeviceDimensions = new(virtualScreen.Width, virtualScreen.Height);

            if (TouchSettings.EnableNativeTouch && TouchPointer is IInitialize needInit)
                needInit.Initialize();

            // Set pre and post filters
            if (Info.Driver.InterpolatorActive)
                this.preFilters = Filters.Where(t => t.FilterStage == FilterStage.PreTranspose).ToList();
            else
                this.preFilters = Filters.Where(t => t.FilterStage == FilterStage.PreTranspose || t.FilterStage == FilterStage.PreInterpolate).ToList();

            this.postFilters = filters.Where(t => t.FilterStage == FilterStage.PostTranspose).ToList();

            UpdateTouchTransformMatrix();

            _convertedReport = _touchConvertedReport;
            _maxPressure = Tablet?.Digitizer?.MaxPressure ?? 1024;

            // we don't want to initialize again
            _initialized = true;
        }

        #endregion

        #region Matrix Calculation

        protected void UpdateTouchTransformMatrix()
        {
            if (Input != null && Output != null && Tablet?.Digitizer != null && TouchSettings != null)
                this.TouchTransformationMatrix = CalculateTouchTransformation(Input, Output, Tablet.Digitizer, TouchSettings);

            var halfDisplayWidth = Output?.Width / 2 ?? 0;
            var halfDisplayHeight = Output?.Height / 2 ?? 0;

            var minX = Output?.Position.X - halfDisplayWidth ?? 0;
            var maxX = Output?.Position.X + Output?.Width - halfDisplayWidth ?? 0;
            var minY = Output?.Position.Y - halfDisplayHeight ?? 0;
            var maxY = Output?.Position.Y + Output?.Height - halfDisplayHeight ?? 0;

            this.min = new Vector2(minX, minY);
            this.max = new Vector2(maxX, maxY);
        }

        protected static Matrix3x2 CalculateTouchTransformation(Area input, Area output, DigitizerIdentifier tablet, TouchSettings settings)
        {
            // Convert raw tablet data to millimeters
            var res = Matrix3x2.CreateScale(
                tablet.Width / settings.MaxX,
                tablet.Height / settings.MaxY);

            // Translate to the center of input area
            res *= Matrix3x2.CreateTranslation(
                -input.Position.X, -input.Position.Y);

            // Apply rotation
            res *= Matrix3x2.CreateRotation(
                (float)(-input.Rotation * Math.PI / 180));

            // Scale millimeters to pixels
            res *= Matrix3x2.CreateScale(
                output.Width / input.Width, output.Height / input.Height);

            // Translate output to virtual screen coordinates
            res *= Matrix3x2.CreateTranslation(
                output.Position.X, output.Position.Y);

            return res;
        }

        #endregion

        #region Report Handling

        public override void Read(IDeviceReport report)
        {
            if (_initialized == false && Filters != null)
                Initialize();

            if (report is ITouchReport touchReport)
            {
                // Skip the rest of the handling if we send touch events to the OS.
                // Disabling this option falls back to objectively terrible single touch handling.
                if (TouchSettings.EnableNativeTouch)
                {
                    touchReport = Transform(touchReport);
                    TouchPointer?.SetContacts(touchReport.Touches);

                    if (TouchPointer is ITouchPointer touchPointer)
                    {
                        if (Tablet.Digitizer.ActiveReportID.IsInRange(touchReport.Raw[0]))
                            touchPointer.Reset();
                        touchPointer.Flush();
                    }
                }
                else if (HandleTouch(report, touchReport) == false)
                    return;
            }
            else if (report is ITabletReport tabletReport)
            {
                if (Tablet.Digitizer.ActiveReportID.IsInRange(tabletReport.ReportID) && ShouldReport(report, ref tabletReport))
                {
                    if (Pointer is IVirtualTablet pressureHandler)
                        pressureHandler.SetPressure((float)tabletReport.Pressure / (float)Tablet.Digitizer.MaxPressure);

                    _lastPos = tabletReport.Position;

                    if (Transpose(tabletReport) is Vector2 pos)
                    {
                        Pointer.SetPosition(pos);
                    }
                }
            }
            else if (report is IAuxReport auxReport)
            {
                foreach (var auxFilter in AuxFilters)
                    auxReport = auxFilter.AuxFilter(auxReport);
            }
        }

        protected virtual bool HandleTouch(IDeviceReport report, ITouchReport touchReport)
        {
            if (TouchSettings == null || !TouchSettings.IsTouchToggled) return false;

            // Check if the pen was in range recently and skip report if it was
            if (TouchSettings.DisableWhenPenInRange)
                if (_penStopwatch.Elapsed < TouchSettings.PenResetTimeSpan)
                    return false;

            _touchConvertedReport.HandleReport(touchReport, _lastPos, _maxPressure);

            if (ShouldReport(report, ref _convertedReport))
            {
                if (_convertedReport.ReportID == 0)
                    return false;

                _lastPos = _convertedReport.Position;

                // Cancel pressure on first report to avoid sudden panning
                if (TouchSettings.DisablePressureEmulation == false && _lastTouchID == -1 && TouchConvertedReport.CurrentFirstTouchID != -1)
                    _touchConvertedReport.Pressure = 0;

                if (Pointer is IVirtualTablet pressureHandler && TouchSettings.DisablePressureEmulation == false)
                    pressureHandler.SetPressure((float)_convertedReport.Pressure / (float)Tablet.Digitizer.MaxPressure);

                if (TransposeConvertedTouch(_convertedReport) is Vector2 pos)
                    Pointer.SetPosition(pos);
            }

            _lastTouchID = TouchConvertedReport.CurrentFirstTouchID;

            return true;
        }

        protected bool ShouldReport(IDeviceReport report, ref ITabletReport tabletreport)
        {
            foreach (var gateFilter in this.GateFilters)
                if (!gateFilter.Pass(report, ref tabletreport))
                    return false;

            return true;
        }

        #endregion

        #region Transformation

        public Vector2? TransposeConvertedTouch(ITabletReport report)
        {
            var pos = new Vector2(report.Position.X, report.Position.Y);

            // Pre Filter
            foreach (IFilter filter in this.preFilters ??= Array.Empty<IFilter>())
                pos = filter.Filter(pos);

            // Apply transformation
            pos = Vector2.Transform(pos, this.TouchTransformationMatrix);

            // Clipping to display bounds
            var clippedPoint = Vector2.Clamp(pos, this.min, this.max);
            if (AreaLimiting && clippedPoint != pos)
                return null;

            if (AreaClipping)
                pos = clippedPoint;

            // Post Filter
            foreach (IFilter filter in this.postFilters ??= Array.Empty<IFilter>())
                pos = filter.Filter(pos);

            return pos;
        }

        protected virtual ITouchReport Transform(ITouchReport report)
        {
            for (uint index = 0; index < report.Touches.Length; index++)
            {
                var point = report.Touches[index];

                if (point == null)
                    continue;

                var pos = Vector2.Transform(point.Position, this.TouchTransformationMatrix);

                // Clipping to display bounds
                var clippedPoint = Vector2.Clamp(pos, this.min, this.max);
                if (AreaLimiting && clippedPoint != pos)
                {
                    report.Touches[index] = null;
                    continue;
                }

                if (AreaClipping)
                    pos = clippedPoint;

                report.Touches[index] = new TouchPoint
                {
                    TouchID = point.TouchID,
                    Position = pos
                };
            }

            return report;
        }

        #endregion

        #region Disposal

        public void Dispose()
        {
            if (_isDisposed) return;

            if (TouchSettings.EnableNativeTouch && TouchPointer is IDisposable disposable)
                disposable.Dispose();

            _isDisposed = true;
        }

        #endregion
    }
}