// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     A round instrument with a needle: a speedometer, a tachometer, a boiler pressure dial. The scale sweeps
    ///     clockwise around a hub, symmetric about straight up, with major and minor ticks, coloured
    ///     <see cref="Gauge.Zones" /> such as a red line, numbers against the major ticks, and a digital readout and
    ///     caption under the hub.
    ///     <para>
    ///         As text it is drawn in braille dots, four times the resolution of the character grid, so the arc is a
    ///         curve and the needle is a line at any angle. The numbers sit inside the arc, and a number the needle is
    ///         crossing is hidden while it does, the way a real needle covers it. Hiding the whole number rather than
    ///         the cells the needle touches is deliberate: a needle through the 1 of 120 would otherwise leave a
    ///         confident, wrong 20. The readout and caption are never hidden. As pixels it is a proper dial face: a bezel and face if asked for, zone
    ///         bands, two weights of tick, stencilled numbers, a tapered needle with a drop shadow and a hub cap, and
    ///         a seven-segment readout.
    ///     </para>
    /// </summary>
    /// <example>
    ///     <code>
    ///     var tach = new DialGauge { Maximum = 8, Label = "RPM x1000", ValueFormat = "0.0" };
    ///     tach.Zones.Add(new GaugeZone(6.5, 8, ConsoleColor.Red));
    ///     string text = tach.Render(rpm / 1000d);                 // braille, any terminal
    ///     string image = tach.RenderImage(rpm / 1000d, 240, 240); // anti-aliased, sixel/kitty/half blocks
    ///     </code>
    /// </example>
    public sealed class DialGauge : Gauge
    {
        private const int TrackPriority = 1;
        private const int ZonePriority = 2;
        private const int MinorPriority = 3;
        private const int MajorPriority = 4;
        private const int NeedlePriority = 6;

        /// <summary>How far the scale sweeps, in degrees: more than 0 and at most 360. 270 is the classic car dial.</summary>
        public double SweepDegrees { get; set; } = 270d;

        /// <summary>Width of the text rendering, in character cells. At least 1.</summary>
        public int Columns { get; set; } = 21;

        /// <summary>Height of the text rendering, in character cells. At least 1.</summary>
        public int Rows { get; set; } = 11;

        /// <summary>
        ///     A rim drawn around the face by the pixel renderer, which shrinks the dial slightly to make room for it.
        ///     Null (the default) draws none. The text renderer ignores it.
        /// </summary>
        public Rgb24? BezelColor { get; set; }

        /// <inheritdoc />
        public override string Render(double value)
        {
            var caption = CaptionCells();
            Validate();
            if (Columns < 1)
                throw new ArgumentOutOfRangeException(nameof(Columns), Columns, "Dial width must be positive.");
            if (Rows < 1)
                throw new ArgumentOutOfRangeException(nameof(Rows), Rows, "Dial height must be positive.");

            var canvas = new BrailleCanvas(Columns, Rows);
            var hasLabel = caption.Length > 0;
            var textRows = (ShowReadout ? 1 : 0) + (hasLabel ? 1 : 0);

            // Size the dial to the dot grid. The arc reaches the top at the full radius and dips below the hub by
            // DepthBelowCenter of it; the readout and caption need some rows under the hub too, and whichever of the
            // two is deeper decides how much of the height the radius may have.
            var width = canvas.DotWidth;
            var height = canvas.DotHeight;
            var depth = GaugeGeometry.DepthBelowCenter(SweepDegrees);
            var reserve = textRows > 0 ? (textRows + 1) * 4 + 2 : 2;
            var radiusForHeight = (height - 1) / (1d + depth);
            if (radiusForHeight * depth < reserve)
                radiusForHeight = height - 1 - reserve;

            var radius = Math.Max(1d, Math.Min((width - 1) / 2d, radiusForHeight));
            var below = Math.Max(radius * depth, reserve);
            var cx = (width - 1) / 2d;
            var cy = Math.Max(0d, (height - 1 - (radius + below)) / 2d) + radius;

            var start = GaugeGeometry.DialAngle(0d, SweepDegrees);
            var sweep = SweepDegrees * Math.PI / 180d;
            var majorLength = Math.Max(2d, radius * 0.2d);
            var minorLength = Math.Max(1d, radius * 0.1d);

            // Track, then zones over it, then ticks over both.
            canvas.Arc(cx, cy, radius, start, sweep, _ => TrackStyle, TrackPriority);
            foreach (var zone in Zones)
            {
                var from = ZoneFraction(zone.From) ?? 1d;
                var to = ZoneFraction(zone.To) ?? 0d;
                if (!(to > from))
                    continue;

                TextStyle zoneStyle = zone.Color;
                var zoneStart = GaugeGeometry.DialAngle(from, SweepDegrees);
                var zoneSweep = (to - from) * sweep;
                canvas.Arc(cx, cy, radius, zoneStart, zoneSweep, _ => zoneStyle, ZonePriority);
                canvas.Arc(cx, cy, radius - 1d, zoneStart, zoneSweep, _ => zoneStyle, ZonePriority);
            }

            var ticks = Ticks();
            foreach (var tick in ticks)
            {
                if (!tick.IsMajor && radius < 10d)
                    continue;

                var angle = GaugeGeometry.DialAngle(tick.Fraction, SweepDegrees);
                var length = tick.IsMajor ? majorLength : minorLength;
                var (dx, dy) = GaugeRaster.Direction(angle);
                canvas.Line(cx + dx * radius, cy + dy * radius, cx + dx * (radius - length),
                    cy + dy * (radius - length), TickStyle, tick.IsMajor ? MajorPriority : MinorPriority);
            }

            // The needle: from the hub to just inside the major ticks, plus a 2x2 hub.
            var fraction = FractionOf(value);
            var needleStyle = IndicatorStyleAt(value, fraction, fraction);
            var needleAngle = GaugeGeometry.DialAngle(fraction, SweepDegrees);
            var (nx, ny) = GaugeRaster.Direction(needleAngle);
            var tip = Math.Max(1d, radius - majorLength * 0.5d);
            canvas.Line(cx, cy, cx + nx * tip, cy + ny * tip, needleStyle, NeedlePriority);
            canvas.Plot(cx - 0.5d, cy - 0.5d, needleStyle, NeedlePriority);
            canvas.Plot(cx + 0.5d, cy - 0.5d, needleStyle, NeedlePriority);
            canvas.Plot(cx - 0.5d, cy + 0.5d, needleStyle, NeedlePriority);
            canvas.Plot(cx + 0.5d, cy + 0.5d, needleStyle, NeedlePriority);

            var grid = NewGrid(Columns, Rows);
            canvas.WriteTo(grid);

            // Text: readout and caption under the hub, then scale numbers wherever they fit without colliding and
            // the needle is not crossing them.
            var occupied = new bool[Rows, Columns];
            var hubRow = (int) Math.Floor(cy + 0.5d) / 4;
            var hubColumn = (int) Math.Floor(cx + 0.5d) / 2;
            Occupy(occupied, hubRow, hubColumn, 1);

            var textRow = Math.Min(Rows - textRows, hubRow + (below >= 12d ? 2 : 1));
            textRow = Math.Max(Math.Min(hubRow + 1, Rows - 1), textRow);
            if (ShowReadout)
            {
                var readout = FitReadout(value, Columns);
                var readoutStart = CenteredStart(cx / 2d, readout.Length, Columns);
                grid.DrawText(readoutStart, textRow, readout, ReadoutStyle);

                // Reserve the usual width so the scale numbers do not come and go as the value changes, and widen it
                // to whatever this readout actually covers so none is drawn on top of a long one.
                var reserved = ReadoutWidth();
                var reservedStart = CenteredStart(cx / 2d, reserved, Columns);
                var left = Math.Min(reservedStart, readoutStart);
                var right = Math.Max(reservedStart + reserved, readoutStart + readout.Length);
                Occupy(occupied, textRow, left, right - left);
                textRow++;
            }

            if (hasLabel && textRow < Rows)
            {
                var labelStart = CenteredStart(cx / 2d, caption.Length, Columns);
                grid.DrawText(labelStart, textRow, caption, LabelStyle);
                Occupy(occupied, textRow, labelStart, caption.Length);
            }

            var labelRadius = radius - majorLength - 2.5d;
            if (ShowScale && labelRadius >= 3d)
            {
                foreach (var tick in ticks)
                {
                    if (!tick.IsMajor)
                        continue;

                    var text = ScaleCells(tick.Value);
                    var (dx, dy) = GaugeRaster.Direction(GaugeGeometry.DialAngle(tick.Fraction, SweepDegrees));
                    var x = cx + dx * labelRadius;
                    var y = cy + dy * labelRadius;
                    var row = (int) Math.Floor(y + 0.5d) / 4;
                    var labelStart = (int) Math.Round(x / 2d - (text.Length - 1) / 2d, MidpointRounding.AwayFromZero);
                    if (row < 0 || row >= Rows || labelStart < 0 || labelStart + text.Length > Columns)
                        continue;

                    // One clear cell either side as well, so two numbers never run together into one.
                    if (IsOccupied(occupied, row, labelStart - 1, text.Length + 2) ||
                        UnderNeedle(canvas, row, labelStart, text.Length))
                        continue;

                    grid.DrawText(labelStart, row, text, ScaleStyle);
                    Occupy(occupied, row, labelStart, text.Length);
                }
            }

            return TerminalCells.Render(grid);
        }

        /// <inheritdoc />
        public override PixelBuffer RenderPixels(double value, int width, int height)
        {
            Validate();
            ValidatePixelSize(width, height);

            var buffer = new PixelBuffer(width, height);
            var pad = Math.Max(1d, Math.Min(width, height) * 0.03d);
            var fullFace = SweepDegrees >= 250d;
            var depth = GaugeGeometry.DepthBelowCenter(SweepDegrees);

            // A dial that does not go most of the way round has no room under the hub inside its own arc, so it
            // gets a bay below the hub for the readout instead.
            var bottom = fullFace ? 1d : Math.Max(depth, 0.42d);
            var radius = Math.Min((width - 2d * pad) / 2d, (height - 2d * pad) / (1d + bottom));
            if (BezelColor.HasValue)
                radius /= 1.07d;

            if (radius < 2d)
                return buffer;

            var cx = width / 2d;
            var cy = (height - radius * (1d + bottom)) / 2d + radius;
            var sweep = SweepDegrees * Math.PI / 180d;
            var start = GaugeGeometry.DialAngle(0d, SweepDegrees);

            if (BezelColor.HasValue)
                DrawFace(buffer, cx, cy, radius * 1.06d, fullFace, start, sweep, BezelColor.Value.WithAlpha(255));

            if (FaceColor.HasValue)
            {
                DrawFace(buffer, cx, cy, radius, fullFace, start, sweep, FaceColor.Value.WithAlpha(255));

                // A soft darkening toward the rim gives the face some depth.
                if (fullFace)
                    GaugeRaster.RingSector(buffer, cx, cy, radius * 0.86d, radius, 0d, GaugeRaster.FullTurn, false,
                        _ => new Rgba32(0, 0, 0, 40));
            }

            var outer = radius * 0.93d;
            var majorLength = radius * 0.13d;
            var minorLength = radius * 0.06d;

            // Zones as bands inside the tick ring.
            foreach (var zone in Zones)
            {
                var from = ZoneFraction(zone.From) ?? 1d;
                var to = ZoneFraction(zone.To) ?? 0d;
                if (!(to > from))
                    continue;

                var color = zone.Color.Rgb.WithAlpha(255);
                GaugeRaster.RingSector(buffer, cx, cy, outer - radius * 0.07d, outer,
                    GaugeGeometry.DialAngle(from, SweepDegrees), (to - from) * sweep, false, _ => color);
            }

            var track = PixelColor(TrackStyle, DefaultTrack);
            GaugeRaster.RingSector(buffer, cx, cy, outer - Math.Max(1d, radius * 0.015d), outer, start, sweep, false,
                _ => track);

            var tickColor = PixelColor(TickStyle, DefaultTick);
            var ticks = Ticks();
            foreach (var tick in ticks)
            {
                var (dx, dy) = GaugeRaster.Direction(GaugeGeometry.DialAngle(tick.Fraction, SweepDegrees));
                var length = tick.IsMajor ? majorLength : minorLength;
                var thickness = tick.IsMajor ? Math.Max(0.6d, radius * 0.016d) : Math.Max(0.45d, radius * 0.008d);
                GaugeRaster.Capsule(buffer, cx + dx * outer, cy + dy * outer, cx + dx * (outer - length),
                    cy + dy * (outer - length), thickness, thickness, tickColor);
            }

            var fontScale = FontScale(radius, 55d);
            if (ShowScale && radius >= 18d)
            {
                var scaleColor = PixelColor(ScaleStyle, DefaultScale);
                var textRadius = outer - majorLength - PixelFont.GlyphHeight * fontScale * 0.9d - radius * 0.04d;
                var glyphHeight = PixelFont.GlyphHeight * fontScale;

                // Low to high, and a number that would land on one already drawn is left out. On a full turn the
                // two ends of the scale meet at the same spot, and the minimum is the one kept.
                var drawn = new List<(double Left, double Top, double Right, double Bottom)>();
                foreach (var tick in ticks)
                {
                    if (!tick.IsMajor)
                        continue;

                    var text = ScaleText(tick.Value);
                    var (dx, dy) = GaugeRaster.Direction(GaugeGeometry.DialAngle(tick.Fraction, SweepDegrees));
                    var x = cx + dx * textRadius;
                    var y = cy + dy * textRadius;
                    var halfWidth = PixelFont.Measure(text, fontScale) / 2d + fontScale;
                    var box = (x - halfWidth, y - glyphHeight / 2d - fontScale, x + halfWidth,
                        y + glyphHeight / 2d + fontScale);
                    if (drawn.Exists(other => box.Item1 < other.Right && other.Left < box.Item3 &&
                                              box.Item2 < other.Bottom && other.Top < box.Item4))
                        continue;

                    drawn.Add(box);
                    PixelFont.DrawCentered(buffer, text, x, y, fontScale, scaleColor);
                }
            }

            if (!string.IsNullOrEmpty(Label) && radius >= 12d)
                PixelFont.DrawCentered(buffer, Label, cx, cy - radius * 0.36d, fontScale,
                    PixelColor(LabelStyle, DefaultLabel));

            if (ShowReadout)
            {
                var readout = ReadoutText(value);
                var digitHeight = radius * (fullFace ? 0.2d : 0.15d);
                var readoutColor = PixelColor(ReadoutStyle, DefaultReadout);
                var readoutWidth = PixelFont.MeasureSevenSegment(readout, digitHeight);
                PixelFont.DrawSevenSegment(buffer, readout, cx - readoutWidth / 2d,
                    cy + radius * (fullFace ? 0.36d : 0.14d), digitHeight, readoutColor,
                    GaugeRaster.Fade(readoutColor, 0.08d));
            }

            // Needle last: shadow, needle, hub.
            var fraction = FractionOf(value);
            var needle = IndicatorPixelAt(value, fraction, fraction);
            var (nx, ny) = GaugeRaster.Direction(GaugeGeometry.DialAngle(fraction, SweepDegrees));
            var tip = outer - radius * 0.03d;
            var tail = radius * 0.14d;
            var baseRadius = Math.Max(0.8d, radius * 0.035d);
            var tipRadius = Math.Max(0.5d, radius * 0.008d);
            var shadowX = radius * 0.02d;
            var shadowY = radius * 0.03d;
            GaugeRaster.Capsule(buffer, cx - nx * tail + shadowX, cy - ny * tail + shadowY, cx + nx * tip + shadowX,
                cy + ny * tip + shadowY, baseRadius, tipRadius, new Rgba32(0, 0, 0, 90));
            GaugeRaster.Capsule(buffer, cx - nx * tail, cy - ny * tail, cx + nx * tip, cy + ny * tip, baseRadius,
                tipRadius, needle);
            GaugeRaster.Disc(buffer, cx, cy, radius * 0.075d, new Rgba32(44, 46, 54, 255));
            GaugeRaster.Disc(buffer, cx, cy, radius * 0.04d, needle);
            GaugeRaster.Disc(buffer, cx - radius * 0.015d, cy - radius * 0.015d, radius * 0.015d,
                new Rgba32(255, 255, 255, 90));

            return buffer;
        }

        /// <summary>Checks the dial's own settings on top of the shared scale.</summary>
        private void Validate()
        {
            ValidateScale();
            if (!(SweepDegrees > 0d && SweepDegrees <= 360d))
                throw new ArgumentOutOfRangeException(nameof(SweepDegrees), SweepDegrees,
                    "Dial sweep must be more than 0 and at most 360 degrees.");
        }

        /// <summary>
        ///     Paints the face's outline shape: a full disc for a dial that goes most of the way round, otherwise a pie
        ///     slice a little wider than the sweep with a round bay under the hub for the readout.
        /// </summary>
        private static void DrawFace(PixelBuffer buffer, double cx, double cy, double radius, bool fullFace,
            double start, double sweep, Rgba32 color)
        {
            if (fullFace)
            {
                GaugeRaster.Disc(buffer, cx, cy, radius, color);
                return;
            }

            var margin = 8d * Math.PI / 180d;
            GaugeRaster.RingSector(buffer, cx, cy, 0d, radius, start - margin, sweep + 2d * margin, false,
                _ => color);
            GaugeRaster.Disc(buffer, cx, cy, radius * 0.42d, color);
        }

        private static void Occupy(bool[,] occupied, int row, int start, int length)
        {
            for (var column = Math.Max(0, start); column < Math.Min(occupied.GetLength(1), start + length); column++)
            {
                if (row >= 0 && row < occupied.GetLength(0))
                    occupied[row, column] = true;
            }
        }

        private static bool UnderNeedle(BrailleCanvas canvas, int row, int start, int length)
        {
            for (var column = start; column < start + length; column++)
            {
                if (canvas.PriorityAt(column, row) >= NeedlePriority)
                    return true;
            }

            return false;
        }

        private static bool IsOccupied(bool[,] occupied, int row, int start, int length)
        {
            for (var column = Math.Max(0, start); column < Math.Min(occupied.GetLength(1), start + length); column++)
            {
                if (occupied[row, column])
                    return true;
            }

            return false;
        }
    }
}
