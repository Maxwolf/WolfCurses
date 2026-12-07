// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     A modern ring meter with no needle: a thick band that fills clockwise around a hole holding the digital
    ///     readout, the way an electric car shows its charge or a fitness tracker its progress. Set
    ///     <see cref="SweepDegrees" /> to 360 for a complete donut.
    ///     <para>
    ///         With <see cref="Gauge.RampMode" /> at <see cref="ColorRampModeEnum.Spread" /> and a
    ///         <see cref="Gauge.Ramp" /> set, the band is a gradient that runs along it as it fills; at
    ///         <see cref="ColorRampModeEnum.Level" /> the whole band changes colour with the reading. As text the band
    ///         is braille dots and the unfilled part shows only as a thin outer line, so the reading is legible with
    ///         no colour at all.
    ///     </para>
    /// </summary>
    public sealed class ArcGauge : Gauge
    {
        private const int TrackPriority = 1;
        private const int FillPriority = 3;

        /// <summary>Initializes a new instance of the <see cref="ArcGauge" /> class.</summary>
        public ArcGauge()
        {
            MinorTicks = 0;
        }

        /// <summary>How far the band sweeps, in degrees: more than 0 and at most 360.</summary>
        public double SweepDegrees { get; set; } = 270d;

        /// <summary>The band's thickness as a fraction of the gauge's radius, more than 0 and at most 1.</summary>
        public double Thickness { get; set; } = 0.2d;

        /// <summary>Whether the band's ends are rounded rather than cut square. Pixel rendering only.</summary>
        public bool RoundCaps { get; set; } = true;

        /// <summary>Width of the text rendering, in character cells. At least 1.</summary>
        public int Columns { get; set; } = 15;

        /// <summary>Height of the text rendering, in character cells. At least 1.</summary>
        public int Rows { get; set; } = 8;

        /// <inheritdoc />
        public override string Render(double value)
        {
            var caption = CaptionCells();
            Validate();
            if (Columns < 1)
                throw new ArgumentOutOfRangeException(nameof(Columns), Columns, "Arc width must be positive.");
            if (Rows < 1)
                throw new ArgumentOutOfRangeException(nameof(Rows), Rows, "Arc height must be positive.");

            var canvas = new BrailleCanvas(Columns, Rows);
            var width = canvas.DotWidth;
            var height = canvas.DotHeight;
            var depth = GaugeGeometry.DepthBelowCenter(SweepDegrees);
            var closed = SweepDegrees >= 360d;

            // An open arc wants a row under each end for its min and max numbers.
            var reserve = ShowScale && !closed ? 4d : 0d;
            var radius = Math.Max(1d, Math.Min((width - 1) / 2d, (height - 1 - reserve) / (1d + depth)));
            var cx = (width - 1) / 2d;
            var cy = Math.Max(0d, (height - 1 - reserve - radius * (1d + depth)) / 2d) + radius;
            var band = Math.Max(1d, Math.Round(radius * Thickness, MidpointRounding.AwayFromZero));
            var start = GaugeGeometry.DialAngle(0d, SweepDegrees);
            var sweep = SweepDegrees * Math.PI / 180d;

            canvas.Arc(cx, cy, radius, start, sweep, _ => TrackStyle, TrackPriority);

            var fraction = FractionOf(value);
            if (GaugeGeometry.IsReading(value) && fraction > 0d)
            {
                var filled = sweep * fraction;
                for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var dx = x - cx;
                    var dy = y - cy;
                    var distance = Math.Sqrt(dx * dx + dy * dy);
                    if (distance < radius - band || distance > radius + 0.5d)
                        continue;

                    var offset = Math.Atan2(dx, -dy) - start;
                    offset %= GaugeRaster.FullTurn;
                    if (offset < 0d)
                        offset += GaugeRaster.FullTurn;
                    if (offset > filled)
                        continue;

                    canvas.Plot(x, y, IndicatorStyleAt(value, fraction, offset / sweep), FillPriority);
                }
            }

            var grid = NewGrid(Columns, Rows);
            canvas.WriteTo(grid);

            var hubRow = Math.Clamp((int) Math.Floor(cy + 0.5d) / 4, 0, Rows - 1);
            var row = hubRow;

            // What the readout and caption cover, so a scale number at the ends of a shallow arc, which lands on
            // the same rows, is left out rather than written over them.
            var taken = new List<(int Row, int Start, int End)>();
            if (ShowReadout)
            {
                var readout = FitReadout(value, Columns);
                var readoutStart = CenteredStart(cx / 2d, readout.Length, Columns);
                grid.DrawText(readoutStart, row, readout, ReadoutStyle);
                var reserved = ReadoutWidth();
                var reservedStart = CenteredStart(cx / 2d, reserved, Columns);
                taken.Add((row, Math.Min(readoutStart, reservedStart),
                    Math.Max(readoutStart + readout.Length, reservedStart + reserved)));
                row++;
            }

            if (caption.Length > 0 && row < Rows)
            {
                var labelStart = CenteredStart(cx / 2d, caption.Length, Columns);
                grid.DrawText(labelStart, row, caption, LabelStyle);
                taken.Add((row, labelStart, labelStart + caption.Length));
            }

            bool Free(int textRow, int start, int length)
            {
                // One clear column either side, so a number never runs straight on into a word.
                return !taken.Exists(t => t.Row == textRow && start <= t.End && t.Start <= start + length);
            }

            if (ShowScale && !closed)
            {
                var minimum = ScaleCells(Minimum);
                var maximum = ScaleCells(Maximum);
                var (sx, sy) = GaugeRaster.Direction(start);
                var (ex, ey) = GaugeRaster.Direction(start + sweep);
                var startRow = (int) Math.Floor(cy + sy * radius + 0.5d) / 4 + 1;
                var endRow = (int) Math.Floor(cy + ey * radius + 0.5d) / 4 + 1;
                var minimumStart = CenteredStart((cx + sx * radius) / 2d, minimum.Length, Columns);
                var maximumStart = CenteredStart((cx + ex * radius) / 2d, maximum.Length, Columns);

                // Only when the two numbers would not run into each other, which on a narrow open arc they can.
                if (startRow != endRow || minimumStart + minimum.Length < maximumStart)
                {
                    if (startRow < Rows && Free(startRow, minimumStart, minimum.Length))
                        grid.DrawText(minimumStart, startRow, minimum, ScaleStyle);
                    if (endRow < Rows && Free(endRow, maximumStart, maximum.Length))
                        grid.DrawText(maximumStart, endRow, maximum, ScaleStyle);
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
            var pad = Math.Max(1d, Math.Min(width, height) * 0.04d);
            var depth = GaugeGeometry.DepthBelowCenter(SweepDegrees);
            var closed = SweepDegrees >= 360d;
            var scaleRoom = ShowScale && !closed ? Math.Min(width, height) * 0.1d : 0d;
            var available = Math.Min((width - 2d * pad) / 2d, (height - 2d * pad - scaleRoom) / (1d + depth));
            if (available < 2d)
                return buffer;

            var outer = available * 0.92d;
            var band = Math.Max(1d, outer * Thickness);
            var inner = Math.Max(0d, outer - band);
            var cx = width / 2d;
            var cy = (height - scaleRoom - available * (1d + depth)) / 2d + available;
            var start = GaugeGeometry.DialAngle(0d, SweepDegrees);
            var sweep = SweepDegrees * Math.PI / 180d;

            if (FaceColor.HasValue)
            {
                // A ring that goes most of the way round sits on a round face. A shorter one would leave a disc
                // hanging below its ends and off the bottom of the picture, so it sits on a rounded panel cut to
                // the space it actually uses, scale numbers included.
                var face = FaceColor.Value.WithAlpha(255);
                if (SweepDegrees >= 250d)
                {
                    GaugeRaster.Disc(buffer, cx, cy, available, face);
                }
                else
                {
                    // The caption sits below the hub, which on a shallow arc is below the ring's own ends.
                    var bottom = cy + available * depth + scaleRoom + pad * 0.5d;
                    if (!string.IsNullOrEmpty(Label) && inner >= 10d)
                        bottom = Math.Max(bottom,
                            cy + inner * 0.5d + PixelFont.GlyphHeight * FontScale(available, 45d) + pad * 0.5d);

                    bottom = Math.Min(bottom, height);
                    GaugeRaster.RoundRect(buffer, cx - available, cy - available, available * 2d,
                        bottom - (cy - available), available * 0.2d, face);
                }
            }

            var track = PixelColor(TrackStyle, DefaultTrack);
            GaugeRaster.RingSector(buffer, cx, cy, inner, outer, start, sweep, RoundCaps, _ => track);

            // Major ticks as small dots just outside the band.
            var tickColor = PixelColor(TickStyle, DefaultTick);
            foreach (var tick in Ticks())
            {
                if (!tick.IsMajor)
                    continue;

                var (dx, dy) = GaugeRaster.Direction(GaugeGeometry.DialAngle(tick.Fraction, SweepDegrees));
                var at = outer + (available - outer) * 0.55d;
                GaugeRaster.Disc(buffer, cx + dx * at, cy + dy * at, Math.Max(0.6d, available * 0.018d), tickColor);
            }

            var fraction = FractionOf(value);
            if (GaugeGeometry.IsReading(value) && fraction > 0d)
            {
                // A soft glow first, then the band itself.
                GaugeRaster.RingSector(buffer, cx, cy, Math.Max(0d, inner - band * 0.3d), outer + band * 0.3d, start,
                    sweep * fraction, RoundCaps,
                    t => GaugeRaster.Fade(IndicatorPixelAt(value, fraction, t * fraction), 0.16d));
                GaugeRaster.RingSector(buffer, cx, cy, inner, outer, start, sweep * fraction, RoundCaps,
                    t => IndicatorPixelAt(value, fraction, t * fraction));
            }

            var fontScale = FontScale(available, 45d);
            if (ShowReadout)
            {
                var readout = ReadoutText(value);
                // Measured at a large height and scaled, because stroke and gap widths have a one-pixel floor that
                // makes a measurement at a tiny height several times too wide. Then one correction for what is left
                // of that floor at the height chosen.
                var digitHeight = inner * 0.5d;
                var budget = inner * 1.5d;
                var unitWidth = PixelFont.MeasureSevenSegment(readout, 100d) / 100d;
                if (unitWidth > 0d)
                    digitHeight = Math.Min(digitHeight, budget / unitWidth);
                var measured = PixelFont.MeasureSevenSegment(readout, digitHeight);
                if (measured > budget)
                    digitHeight *= budget / measured;

                var readoutColor = PixelColor(ReadoutStyle, DefaultReadout);
                PixelFont.DrawSevenSegment(buffer, readout,
                    cx - PixelFont.MeasureSevenSegment(readout, digitHeight) / 2d, cy - digitHeight * 0.65d,
                    digitHeight, readoutColor, GaugeRaster.Fade(readoutColor, 0.08d));
            }

            if (!string.IsNullOrEmpty(Label) && inner >= 10d)
                PixelFont.DrawCentered(buffer, Label, cx, cy + inner * 0.5d, fontScale,
                    PixelColor(LabelStyle, DefaultLabel));

            if (ShowScale && !closed && available >= 14d)
            {
                var scaleColor = PixelColor(ScaleStyle, DefaultScale);
                var below = band * 0.6d + PixelFont.GlyphHeight * fontScale;
                var (sx, sy) = GaugeRaster.Direction(start);
                var (ex, ey) = GaugeRaster.Direction(start + sweep);
                var middle = (inner + outer) / 2d;
                PixelFont.DrawCentered(buffer, ScaleText(Minimum), cx + sx * middle, cy + sy * middle + below,
                    fontScale, scaleColor);
                PixelFont.DrawCentered(buffer, ScaleText(Maximum), cx + ex * middle, cy + ey * middle + below,
                    fontScale, scaleColor);
            }

            return buffer;
        }

        /// <summary>Checks the arc's own settings on top of the shared scale.</summary>
        private void Validate()
        {
            ValidateScale();
            if (!(SweepDegrees > 0d && SweepDegrees <= 360d))
                throw new ArgumentOutOfRangeException(nameof(SweepDegrees), SweepDegrees,
                    "Arc sweep must be more than 0 and at most 360 degrees.");
            if (!(Thickness > 0d && Thickness <= 1d))
                throw new ArgumentOutOfRangeException(nameof(Thickness), Thickness,
                    "Arc thickness must be more than 0 and at most 1.");
        }
    }
}
