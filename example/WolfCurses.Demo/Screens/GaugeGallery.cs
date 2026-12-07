// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.Text;
using WolfCurses.Graphics;
using WolfCurses.Window.Control;

namespace WolfCurses.Demo.Screens
{
    /// <summary>
    ///     Every gauge the library ships, in every variation worth seeing, one page per family: dials of different
    ///     sweeps and faces, arc meters in each colour mode, all four straight-gauge shapes, and LED bars built into a
    ///     stereo VU meter and a spectrum analyser. Where <see cref="InstrumentCluster" /> shows the gauges doing one
    ///     job well, this is the catalogue: the same handful of types turned into very different instruments by their
    ///     settings alone.
    ///     <para>
    ///         Window-free like <see cref="InstrumentCluster" />, so <see cref="GaugeGalleryDialog" /> is only keys
    ///         and timing. Every value is a pure function of the clock (plus a seeded random for the audio pages), so a
    ///         page always looks alive and two runs look the same.
    ///     </para>
    /// </summary>
    internal sealed class GaugeGallery
    {
        /// <summary>Width of the pixel-mode canvas.</summary>
        public const int CanvasWidth = 960;

        /// <summary>Height of the pixel-mode canvas for the pages that need the full height.</summary>
        public const int CanvasHeight = 400;

        /// <summary>Height of the pixel-mode canvas for the pages that are one row of round gauges.</summary>
        private const int RowHeight = 250;

        /// <summary>How many bands the spectrum analyser has.</summary>
        private const int Bands = 12;

        private static readonly string[] _pageNames =
        {
            "Dials: sweeps, faces and zones",
            "Arcs: spread, level, donut and half-moon",
            "Linear: columns and pointers, upright and lying down",
            "LED: stereo VU with peak hold, spectrum analyser, shift light"
        };

        private static readonly Rgb24 _panel = new Rgb24(9, 10, 13);
        private static readonly Rgb24 _face = new Rgb24(16, 17, 22);
        private static readonly TextStyle _ticks = new Rgb24(190, 194, 204);
        private static readonly TextStyle _scale = new Rgb24(120, 200, 255);
        private static readonly TextStyle _readout = new TextStyle(new TextColor(ConsoleColor.White), null, true);
        private static readonly TextStyle _caption = ConsoleColor.DarkGray;
        private static readonly TextStyle _track = new Rgb24(70, 73, 86);
        private static readonly TextStyle _needle = new Rgb24(255, 72, 48);

        private static readonly Rgb24 _green = new Rgb24(0, 220, 90);
        private static readonly Rgb24 _amber = new Rgb24(255, 190, 0);
        private static readonly Rgb24 _red = new Rgb24(255, 40, 40);

        /// <summary>Calm blue through green and amber to hot red, every stop legible on a dark or light terminal.</summary>
        private static readonly ColorRamp _signal = ColorRamp.Smooth(new Rgb24(0, 179, 255), new Rgb24(0, 208, 122),
            new Rgb24(255, 193, 7), new Rgb24(255, 69, 0));

        private readonly double[] _bandLevels = new double[Bands];
        private readonly PeakHold[] _bandPeaks = new PeakHold[Bands];
        private readonly PeakHold _leftPeak = new() {FallPerSecond = 40};
        private readonly Random _noise = new(1234);
        private readonly PeakHold _rightPeak = new() {FallPerSecond = 40};

        private readonly DialGauge[] _dials;
        private readonly ArcGauge[] _arcs;
        private readonly LinearGauge _thermometer;
        private readonly LinearGauge _pressure;
        private readonly LinearGauge _fuelStrip;
        private readonly LinearGauge _trimStrip;
        private readonly LedGauge _left;
        private readonly LedGauge _right;
        private readonly LedGauge[] _spectrum = new LedGauge[Bands];
        private readonly LedGauge _shiftLight;

        private double _leftLevel;
        private double _rightLevel;
        private double _time;

        /// <summary>Initializes a new instance of the <see cref="GaugeGallery" /> class.</summary>
        /// <param name="consoleWidth">Console width in columns, which the text gauges are sized to.</param>
        public GaugeGallery(int consoleWidth)
        {
            // Four of anything across the console, two columns apart, odd so a dial's hub has a centre column.
            var quarter = Math.Clamp((consoleWidth - 8) / 4, 13, 29);
            if (quarter % 2 == 0)
                quarter--;

            _dials = new[]
            {
                // The classic car dial: 270 degrees, a red line, a bezel.
                Dial(new DialGauge
                {
                    Label = "270 ZONED", Maximum = 8, MajorTicks = 8, MinorTicks = 1, ValueFormat = "0.0",
                    Columns = quarter, Rows = quarter / 2 + 1, BezelColor = new Rgb24(70, 72, 82),
                    Zones = {new GaugeZone(6, 7, _amber), new GaugeZone(7, 8, _red)}
                }),

                // A vintage panel meter: half a turn on a cream face with black print.
                new DialGauge
                {
                    Label = "VOLTS", SweepDegrees = 100, MajorTicks = 5, MinorTicks = 4,
                    Columns = quarter, Rows = quarter / 2 + 1,
                    FaceColor = new Rgb24(232, 226, 204), BezelColor = new Rgb24(60, 48, 36),
                    // Mid greys: dark enough to print on cream, light enough to read as text on a dark terminal.
                    TickStyle = new Rgb24(110, 104, 96), ScaleStyle = new Rgb24(110, 104, 96),
                    LabelStyle = new Rgb24(150, 110, 60), ReadoutStyle = new Rgb24(150, 110, 60),
                    IndicatorStyle = new Rgb24(200, 30, 30),
                    TrackStyle = ConsoleColor.DarkGray,
                    Zones = {new GaugeZone(80, 100, new Rgb24(200, 30, 30))}
                },

                // The needle itself takes its colour from a ramp, warming as it climbs.
                Dial(new DialGauge
                {
                    Label = "RAMPED", SweepDegrees = 240, Maximum = 120, MajorTicks = 4, MinorTicks = 2,
                    Columns = quarter, Rows = quarter / 2 + 1, Ramp = _signal
                }),

                // A full turn, like a boost or vacuum gauge that wraps all the way round.
                Dial(new DialGauge
                {
                    Label = "360", SweepDegrees = 359, Minimum = -1, Maximum = 2, MajorTicks = 6, MinorTicks = 1,
                    ValueFormat = "0.00", Columns = quarter, Rows = quarter / 2 + 1,
                    Zones = {new GaugeZone(-1, 0, new Rgb24(0, 140, 255))}
                })
            };

            _arcs = new[]
            {
                // Spread: the band is a gradient laid along its length.
                Arc(new ArcGauge {Label = "SPREAD", Ramp = _signal, RampMode = ColorRampModeEnum.Spread}, quarter),

                // Level: the whole band changes colour with the reading.
                Arc(new ArcGauge {Label = "LEVEL", Ramp = ColorRamp.Traffic, RampMode = ColorRampModeEnum.Level},
                    quarter),

                // A complete ring with square ends, the fitness-tracker look.
                Arc(new ArcGauge
                {
                    Label = "DONUT", SweepDegrees = 360, Thickness = 0.32, RoundCaps = false,
                    Ramp = ColorRamp.Cool, RampMode = ColorRampModeEnum.Spread
                }, quarter),

                // A half-moon whose colour comes from its zones instead of a ramp.
                Arc(new ArcGauge
                {
                    Label = "ZONES", SweepDegrees = 180, Thickness = 0.28,
                    Zones = {new GaugeZone(0, 60, _green), new GaugeZone(60, 85, _amber), new GaugeZone(85, 100, _red)}
                }, quarter)
            };

            _thermometer = Linear(new LinearGauge
            {
                Label = "TEMP", Minimum = -20, Maximum = 120, MajorTicks = 7, Length = 12,
                Ramp = _signal, RampMode = ColorRampModeEnum.Spread,
                Zones = {new GaugeZone(100, 120, _red)}
            });
            _pressure = Linear(new LinearGauge
            {
                Label = "PSI", Maximum = 80, MajorTicks = 4, Length = 12, Style = LinearGaugeStyleEnum.Pointer,
                Zones = {new GaugeZone(0, 15, _red), new GaugeZone(15, 60, _green), new GaugeZone(60, 80, _amber)}
            });
            _fuelStrip = Linear(new LinearGauge
            {
                Label = "FUEL", Orientation = GaugeOrientationEnum.Horizontal, MajorTicks = 4,
                Length = Math.Clamp(consoleWidth - 30, 24, 48), IndicatorStyle = new Rgb24(120, 220, 120),
                Zones = {new GaugeZone(0, 15, _amber)}
            });
            _trimStrip = Linear(new LinearGauge
            {
                Label = "TRIM", Orientation = GaugeOrientationEnum.Horizontal, Style = LinearGaugeStyleEnum.Pointer,
                Minimum = -10, Maximum = 10, MajorTicks = 4, ValueFormat = "0.0",
                Length = Math.Clamp(consoleWidth - 30, 24, 48)
            });

            _left = Vu("L");
            _right = Vu("R");
            for (var i = 0; i < Bands; i++)
            {
                _bandPeaks[i] = new PeakHold {HoldTime = TimeSpan.FromMilliseconds(500), FallPerSecond = 60};
                _spectrum[i] = new LedGauge
                {
                    Orientation = GaugeOrientationEnum.Vertical, SegmentCount = 10, SegmentWidth = 2,
                    ShowReadout = false, TrackStyle = _track,
                    Zones = {new GaugeZone(0, 60, _green), new GaugeZone(60, 85, _amber), new GaugeZone(85, 100, _red)}
                };
            }

            _shiftLight = new LedGauge
            {
                Label = "SHIFT", Minimum = 3000, Maximum = 7000, SegmentCount = 10, ShowReadout = false,
                RampMode = ColorRampModeEnum.Level, TrackStyle = _track, LabelStyle = _caption,
                Zones = {new GaugeZone(3000, 5400, _green), new GaugeZone(5400, 6300, _amber), new GaugeZone(6300, 7000, _red)}
            };
        }

        /// <summary>How many pages there are.</summary>
        public static int PageCount => _pageNames.Length;

        /// <summary>The title of a page.</summary>
        public static string PageName(int page)
        {
            return _pageNames[page];
        }

        /// <summary>Advances every animated value by a step of time.</summary>
        /// <param name="elapsed">The length of the step.</param>
        public void Step(TimeSpan elapsed)
        {
            var seconds = elapsed.TotalSeconds;
            _time += seconds;

            // Audio: a beat that pumps twice a second, with jitter, a little different in each channel.
            var beat = Math.Pow(Math.Abs(Math.Sin(_time * Math.PI * 2)), 3);
            _leftLevel = Approach(_leftLevel, Math.Clamp(30 + 55 * beat + Jitter(10), 0, 100), seconds);
            _rightLevel = Approach(_rightLevel, Math.Clamp(26 + 58 * beat + Jitter(12), 0, 100), seconds);
            _leftPeak.Update(_leftLevel, elapsed);
            _rightPeak.Update(_rightLevel, elapsed);

            // Spectrum: bass rides the beat, the treble shimmers, the middle wanders.
            for (var i = 0; i < Bands; i++)
            {
                var position = (double) i / (Bands - 1);
                var bass = (1 - position) * 80 * beat;
                var body = 35 + 25 * Math.Sin(_time * (1.3 + i * 0.37) + i);
                var target = Math.Clamp(bass + body * (0.4 + position * 0.6) + Jitter(15), 0, 100);
                _bandLevels[i] = Approach(_bandLevels[i], target, seconds);
                _bandPeaks[i].Update(_bandLevels[i], elapsed);
            }
        }

        /// <summary>A page as text.</summary>
        /// <param name="page">Which page.</param>
        public string DrawText(int page)
        {
            switch (page)
            {
                case 0:
                    return TextColumns.Join(2, _dials[0].Render(Sweep(0, 8, 0.0)), _dials[1].Render(Sweep(0, 100, 1.3)),
                        _dials[2].Render(Sweep(0, 120, 2.1)), _dials[3].Render(Sweep(-1, 2, 0.7)));
                case 1:
                    return TextColumns.Join(2, _arcs[0].Render(Sweep(0, 100, 0.0)), _arcs[1].Render(Sweep(0, 100, 1.1)),
                        _arcs[2].Render(Sweep(0, 100, 2.3)), _arcs[3].Render(Sweep(0, 100, 0.6)));
                case 2:
                {
                    var strips = _fuelStrip.Render(Sweep(0, 100, 0.4)) + Environment.NewLine + Environment.NewLine +
                                 _trimStrip.Render(Sweep(-10, 10, 1.7));
                    return TextColumns.Join(3, _thermometer.Render(Sweep(-20, 120, 0.0)),
                        _pressure.Render(Sweep(0, 80, 2.4)), strips);
                }
                default:
                {
                    var sb = new StringBuilder();
                    sb.AppendLine(_left.Render(_leftLevel, _leftPeak.Value));
                    sb.AppendLine(_right.Render(_rightLevel, _rightPeak.Value));
                    sb.AppendLine();
                    var bars = new string[Bands];
                    for (var i = 0; i < Bands; i++)
                        bars[i] = _spectrum[i].Render(_bandLevels[i], _bandPeaks[i].Value);
                    sb.AppendLine(TextColumns.Join(1, bars));
                    sb.AppendLine();
                    sb.Append(_shiftLight.Render(Sweep(3000, 7000, 0.9)));
                    return sb.ToString();
                }
            }
        }

        /// <summary>A page as one picture.</summary>
        /// <param name="page">Which page.</param>
        public PixelBuffer DrawPixels(int page)
        {
            const int cell = CanvasWidth / 4;
            var canvas = new PixelBuffer(CanvasWidth, page <= 1 ? RowHeight : CanvasHeight);
            canvas.Fill(_panel.WithAlpha(255));

            switch (page)
            {
                case 0:
                    canvas.DrawImage(_dials[0].RenderPixels(Sweep(0, 8, 0.0), cell, cell), 0, 5);
                    canvas.DrawImage(_dials[1].RenderPixels(Sweep(0, 100, 1.3), cell, cell), cell, 5);
                    canvas.DrawImage(_dials[2].RenderPixels(Sweep(0, 120, 2.1), cell, cell), cell * 2, 5);
                    canvas.DrawImage(_dials[3].RenderPixels(Sweep(-1, 2, 0.7), cell, cell), cell * 3, 5);
                    break;
                case 1:
                    canvas.DrawImage(_arcs[0].RenderPixels(Sweep(0, 100, 0.0), cell, cell), 0, 5);
                    canvas.DrawImage(_arcs[1].RenderPixels(Sweep(0, 100, 1.1), cell, cell), cell, 5);
                    canvas.DrawImage(_arcs[2].RenderPixels(Sweep(0, 100, 2.3), cell, cell), cell * 2, 5);
                    canvas.DrawImage(_arcs[3].RenderPixels(Sweep(0, 100, 0.6), cell, cell), cell * 3, 5);
                    break;
                case 2:
                    canvas.DrawImage(_thermometer.RenderPixels(Sweep(-20, 120, 0.0), 170, 390), 10, 5);
                    canvas.DrawImage(_pressure.RenderPixels(Sweep(0, 80, 2.4), 170, 390), 190, 5);
                    canvas.DrawImage(_fuelStrip.RenderPixels(Sweep(0, 100, 0.4), 560, 150), 380, 40);
                    canvas.DrawImage(_trimStrip.RenderPixels(Sweep(-10, 10, 1.7), 560, 150), 380, 220);
                    break;
                default:
                    canvas.DrawImage(_left.RenderPixels(_leftLevel, _leftPeak.Value, 940, 52), 10, 6);
                    canvas.DrawImage(_right.RenderPixels(_rightLevel, _rightPeak.Value, 940, 52), 10, 60);
                    var bandWidth = 760 / Bands;
                    for (var i = 0; i < Bands; i++)
                        canvas.DrawImage(_spectrum[i].RenderPixels(_bandLevels[i], _bandPeaks[i].Value, bandWidth, 220),
                            100 + i * bandWidth, 120);
                    canvas.DrawImage(_shiftLight.RenderPixels(Sweep(3000, 7000, 0.9), 560, 48), 200, 346);
                    break;
            }

            return canvas;
        }

        /// <summary>
        ///     A value that sweeps the whole scale and back on a slow sine, with a phase so neighbours do not move in
        ///     step, and pauses briefly at each end so the pegged and resting looks can be seen.
        /// </summary>
        private double Sweep(double minimum, double maximum, double phase)
        {
            var s = Math.Sin(_time * 0.6 + phase);
            var t = Math.Clamp((s * 1.15 + 1) / 2, 0, 1);
            return minimum + (maximum - minimum) * t;
        }

        private double Jitter(double amount)
        {
            return (_noise.NextDouble() * 2 - 1) * amount;
        }

        /// <summary>A meter's ballistics: fast attack, slower release.</summary>
        private static double Approach(double current, double target, double seconds)
        {
            var rate = target > current ? 30d : 6d;
            return current + (target - current) * Math.Min(1d, seconds * rate);
        }

        private static LedGauge Vu(string channel)
        {
            return new LedGauge
            {
                Label = channel, SegmentCount = 20, SegmentWidth = 1, SegmentGap = 1, ValueFormat = "0",
                TrackStyle = _track, LabelStyle = _caption, ReadoutStyle = _readout, FaceColor = _face,
                Zones = {new GaugeZone(0, 70, _green), new GaugeZone(70, 90, _amber), new GaugeZone(90, 100, _red)}
            };
        }

        private static DialGauge Dial(DialGauge gauge)
        {
            House(gauge);
            if (gauge.IndicatorStyle.IsEmpty)
                gauge.IndicatorStyle = _needle;

            return gauge;
        }

        private static ArcGauge Arc(ArcGauge gauge, int columns)
        {
            gauge.Columns = Math.Min(columns, 21);
            gauge.Rows = gauge.Columns / 2 + 1;
            House(gauge);
            return gauge;
        }

        private static LinearGauge Linear(LinearGauge gauge)
        {
            House(gauge);
            if (gauge.IndicatorStyle.IsEmpty)
                gauge.IndicatorStyle = _needle;

            return gauge;
        }

        /// <summary>The shared look: quiet chrome, bright readout, dark face.</summary>
        private static void House(Gauge gauge)
        {
            gauge.TickStyle = _ticks;
            gauge.ScaleStyle = _scale;
            gauge.ReadoutStyle = _readout;
            gauge.LabelStyle = _caption;
            gauge.TrackStyle = _track;
            gauge.FaceColor = _face;
        }

        /// <summary>All the gauges, for a test that wants to prove every page renders.</summary>
        internal IEnumerable<Gauge> AllGauges()
        {
            foreach (var dial in _dials) yield return dial;
            foreach (var arc in _arcs) yield return arc;
            yield return _thermometer;
            yield return _pressure;
            yield return _fuelStrip;
            yield return _trimStrip;
            yield return _left;
            yield return _right;
            foreach (var band in _spectrum) yield return band;
            yield return _shiftLight;
        }
    }
}
