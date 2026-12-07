// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Text;
using WolfCurses.Graphics;
using WolfCurses.Window.Control;

namespace WolfCurses.Demo.Screens
{
    /// <summary>
    ///     The instruments of the gauge cluster demo and the car they read: a looping <see cref="DriveSimulation" />,
    ///     a damped needle per instrument, and the gauges themselves. Kept apart from <see cref="GaugeClusterDialog" />
    ///     so the form is only about keys, timing and the frame, and so the cluster can be drawn without a window.
    /// </summary>
    internal sealed class InstrumentCluster
    {
        /// <summary>Width of the pixel-mode dashboard canvas. About the aspect of a typical console window.</summary>
        public const int CanvasWidth = 960;

        /// <summary>Height of the pixel-mode dashboard canvas.</summary>
        public const int CanvasHeight = 400;

        private static readonly Rgb24 _face = new Rgb24(16, 17, 22);
        private static readonly Rgb24 _panel = new Rgb24(9, 10, 13);
        private static readonly TextStyle _needle = new Rgb24(255, 72, 48);
        private static readonly TextStyle _ticks = new Rgb24(190, 194, 204);
        private static readonly TextStyle _scale = new Rgb24(120, 200, 255);
        private static readonly TextStyle _readout = new TextStyle(new TextColor(ConsoleColor.White), null, true);
        private static readonly TextStyle _caption = ConsoleColor.DarkGray;
        private static readonly TextStyle _track = ConsoleColor.DarkGray;

        private readonly NeedleDamper _boostNeedle = new(8d);
        private readonly NeedleDamper _coolantNeedle = new(3d, 45d);
        private readonly NeedleDamper _fuelNeedle = new(2d, 82d);
        private readonly PeakHold _peak = new() {HoldTime = TimeSpan.FromMilliseconds(700), FallPerSecond = 4000d};
        private readonly NeedleDamper _rpmNeedle = new(14d, 850d);
        private readonly NeedleDamper _speedNeedle = new(10d);

        private readonly ArcGauge _boost;
        private readonly LinearGauge _fuel;
        private readonly LedGauge _shift;
        private readonly DialGauge _speedometer;
        private readonly DialGauge _tachometer;
        private readonly LinearGauge _temperature;

        /// <summary>Initializes a new instance of the <see cref="InstrumentCluster" /> class.</summary>
        /// <param name="consoleWidth">Console width in columns, which the text gauges are sized to.</param>
        /// <param name="consoleHeight">Console height in rows.</param>
        public InstrumentCluster(int consoleWidth, int consoleHeight)
        {
            // Text sizing: two dials share what the boost ring and the two straight gauges leave over. Dials are
            // kept odd-width so the hub lands in a centre column, and roughly half as tall as they are wide because a
            // character cell is about twice as tall as it is wide.
            var dialColumns = Math.Clamp((consoleWidth - 44) / 2, 15, 31) | 1;
            var dialRows = Math.Clamp(dialColumns / 2 + 1, 7, Math.Max(7, consoleHeight - 12));

            _tachometer = new DialGauge
            {
                Maximum = 8,
                MajorTicks = 8,
                MinorTicks = 1,
                ValueFormat = "0.0",
                Label = "RPM x1000",
                Columns = dialColumns,
                Rows = dialRows
            };
            _tachometer.Zones.Add(new GaugeZone(6.5, 8, new Rgb24(255, 40, 40)));
            Style(_tachometer);
            _tachometer.BezelColor = new Rgb24(70, 72, 82);

            _speedometer = new DialGauge
            {
                Maximum = 240,
                MajorTicks = 6,
                MinorTicks = 3,
                Label = "km/h",
                Columns = dialColumns,
                Rows = dialRows
            };
            Style(_speedometer);
            _speedometer.BezelColor = new Rgb24(70, 72, 82);

            _boost = new ArcGauge
            {
                Maximum = 1.5,
                MajorTicks = 3,
                ValueFormat = "0.00",
                Label = "BOOST",
                Columns = 15,
                Rows = 8,
                RampMode = ColorRampModeEnum.Spread,
                Ramp = ColorRamp.Smooth(new Rgb24(0, 179, 255), new Rgb24(0, 208, 122), new Rgb24(255, 193, 7),
                    new Rgb24(255, 69, 0))
            };
            Style(_boost);

            _temperature = new LinearGauge
            {
                Minimum = 40,
                Maximum = 130,
                MajorTicks = 3,
                Label = "TEMP",
                Length = Math.Max(3, dialRows - 2),
                IndicatorStyle = new Rgb24(0, 179, 255)
            };
            _temperature.Zones.Add(new GaugeZone(110, 130, new Rgb24(255, 40, 40)));
            Style(_temperature);

            _fuel = new LinearGauge
            {
                MajorTicks = 2,
                Label = "FUEL",
                Length = Math.Max(3, dialRows - 2),
                IndicatorStyle = new Rgb24(120, 220, 120)
            };
            _fuel.Zones.Add(new GaugeZone(0, 15, new Rgb24(255, 176, 0)));
            Style(_fuel);

            _shift = new LedGauge
            {
                Minimum = 3000,
                Maximum = 7000,
                SegmentCount = 15,
                Label = "SHIFT",
                ShowReadout = false,
                TrackStyle = _track,
                LabelStyle = _caption,
                FaceColor = _face
            };
            _shift.Zones.Add(new GaugeZone(3000, 5400, new Rgb24(0, 220, 90)));
            _shift.Zones.Add(new GaugeZone(5400, 6300, new Rgb24(255, 190, 0)));
            _shift.Zones.Add(new GaugeZone(6300, 7000, new Rgb24(255, 40, 40)));
        }

        /// <summary>The car being driven.</summary>
        public DriveSimulation Drive { get; } = new();

        /// <summary>Advances the car and every needle by a step of time.</summary>
        /// <param name="elapsed">The length of the step.</param>
        public void Step(TimeSpan elapsed)
        {
            var seconds = elapsed.TotalSeconds;
            Drive.Step(seconds);
            _rpmNeedle.Update(Drive.Rpm, seconds);
            _speedNeedle.Update(Drive.Speed, seconds);
            _boostNeedle.Update(Drive.Boost, seconds);
            _coolantNeedle.Update(Drive.Coolant, seconds);
            _fuelNeedle.Update(Drive.Fuel, seconds);
            _peak.Update(_rpmNeedle.Value, elapsed);
        }

        /// <summary>The cluster as text: the shift lights above, the instruments side by side below.</summary>
        public string DrawText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(_shift.Render(_rpmNeedle.Value, _peak.Value));
            sb.AppendLine();
            sb.Append(TextColumns.Join(2,
                _tachometer.Render(_rpmNeedle.Value / 1000d),
                _speedometer.Render(_speedNeedle.Value),
                _boost.Render(_boostNeedle.Value),
                _temperature.Render(_coolantNeedle.Value),
                _fuel.Render(_fuelNeedle.Value)));
            return sb.ToString();
        }

        /// <summary>
        ///     The cluster as one picture: shift lights across the top, the two big dials, and a column on the right
        ///     holding the boost ring over the temperature and fuel gauges. One picture rather than six, because a
        ///     sixel terminal pays per image far more than per pixel.
        /// </summary>
        public PixelBuffer DrawPixels()
        {
            var canvas = new PixelBuffer(CanvasWidth, CanvasHeight);
            canvas.Fill(_panel.WithAlpha(255));

            canvas.DrawImage(_shift.RenderPixels(_rpmNeedle.Value, _peak.Value, 520, 46), 220, 4);
            canvas.DrawImage(_tachometer.RenderPixels(_rpmNeedle.Value / 1000d, 340, 340), 0, 56);
            canvas.DrawImage(_speedometer.RenderPixels(_speedNeedle.Value, 340, 340), 320, 56);
            canvas.DrawImage(_boost.RenderPixels(_boostNeedle.Value, 290, 180), 665, 56);
            canvas.DrawImage(_temperature.RenderPixels(_coolantNeedle.Value, 140, 160), 670, 238);
            canvas.DrawImage(_fuel.RenderPixels(_fuelNeedle.Value, 140, 160), 815, 238);
            return canvas;
        }

        /// <summary>The house style shared by every instrument in the cluster.</summary>
        private static void Style(Gauge gauge)
        {
            if (gauge.IndicatorStyle.IsEmpty)
                gauge.IndicatorStyle = _needle;

            gauge.TickStyle = _ticks;
            gauge.ScaleStyle = _scale;
            gauge.ReadoutStyle = _readout;
            gauge.LabelStyle = _caption;
            gauge.TrackStyle = _track;
            gauge.FaceColor = _face;
        }
    }
}
