// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     A straight instrument: a thermometer, a fuel gauge, an oil pressure strip. The scale runs upright or lying
    ///     down (<see cref="Orientation" />), and the value is shown either as a column filling from the minimum
    ///     (<see cref="LinearGaugeStyleEnum.Column" />, a thermometer with a bulb when drawn as pixels) or as a pointer
    ///     riding the scale (<see cref="LinearGaugeStyleEnum.Pointer" />).
    ///     <para>
    ///         As text the column is drawn in eighth blocks, so it moves in steps of an eighth of a cell rather than a
    ///         whole one, and the empty part of the column is shaded so the tube still reads with no colour. Ticks
    ///         carry the colour of any <see cref="Gauge.Zones" /> they fall in, the way a real gauge prints its red
    ///         band beside the scale.
    ///     </para>
    /// </summary>
    public sealed class LinearGauge : Gauge
    {
        /// <summary>Column glyphs filling from the bottom, one to seven eighths.</summary>
        private const string VerticalEighths = "▁▂▃▄▅▆▇";

        /// <summary>Column glyphs filling from the left, one to seven eighths.</summary>
        private const string HorizontalEighths = "▏▎▍▌▋▊▉";

        private const char FullBlock = '█';

        /// <summary>Initializes a new instance of the <see cref="LinearGauge" /> class.</summary>
        public LinearGauge()
        {
            MajorTicks = 4;
            MinorTicks = 1;
        }

        /// <summary>Which way the scale runs.</summary>
        public GaugeOrientationEnum Orientation { get; set; } = GaugeOrientationEnum.Vertical;

        /// <summary>Whether the value shows as a filling column or a pointer.</summary>
        public LinearGaugeStyleEnum Style { get; set; } = LinearGaugeStyleEnum.Column;

        /// <summary>Length of the scale in the text rendering, in cells (rows when vertical, columns when horizontal). At least 1.</summary>
        public int Length { get; set; } = 10;

        /// <summary>Thickness of the column in the text rendering, in cells. At least 1. A pointer is always one cell.</summary>
        public int BarThickness { get; set; } = 2;

        /// <summary>The glyph for the empty part of a column in the text rendering.</summary>
        public char TrackChar { get; set; } = '░';

        /// <inheritdoc />
        public override string Render(double value)
        {
            ValidateScale();
            if (Length < 1)
                throw new ArgumentOutOfRangeException(nameof(Length), Length, "Gauge length must be positive.");
            if (BarThickness < 1)
                throw new ArgumentOutOfRangeException(nameof(BarThickness), BarThickness,
                    "Gauge bar thickness must be positive.");

            return Orientation == GaugeOrientationEnum.Vertical ? RenderVertical(value) : RenderHorizontal(value);
        }

        /// <inheritdoc />
        public override PixelBuffer RenderPixels(double value, int width, int height)
        {
            ValidateScale();
            ValidatePixelSize(width, height);

            var buffer = new PixelBuffer(width, height);
            var frame = new GaugeFrame(Orientation, width, height);
            var vertical = frame.Vertical;
            var along = frame.AlongLength;
            var across = frame.AcrossLength;
            var pad = Math.Max(1d, Math.Min(width, height) * 0.04d);

            if (FaceColor.HasValue)
                GaugeRaster.RoundRect(buffer, 0d, 0d, width, height, Math.Min(width, height) * 0.08d,
                    FaceColor.Value.WithAlpha(255));

            var fontScale = FontScale(Math.Min(along * 0.5d, across), 60d);
            var glyphHeight = PixelFont.GlyphHeight * fontScale;
            var hasLabel = !string.IsNullOrEmpty(Label);

            // Room along the scale for the caption and readout: vertical puts the caption on top and the readout
            // underneath; horizontal puts the caption at the left end and the readout at the right.
            var readoutHeight = ShowReadout ? Math.Min(across * 0.3d, along * 0.1d) : 0d;
            var readoutText = ReadoutText(value);
            var readoutLength = ShowReadout
                ? vertical ? readoutHeight * 1.4d : PixelFont.MeasureSevenSegment(new string('8', ReadoutWidth()), readoutHeight) + pad
                : 0d;
            var labelLength = hasLabel
                ? vertical ? glyphHeight * 1.8d : PixelFont.Measure(Label, fontScale) + pad
                : 0d;
            var alongStart = pad + (vertical ? readoutLength : labelLength);
            var alongEnd = along - pad - (vertical ? labelLength : readoutLength);

            // Across: scale numbers, then ticks, then the tube.
            var ticks = Ticks();
            var numberLength = 0d;
            if (ShowScale)
            {
                foreach (var tick in ticks)
                {
                    if (tick.IsMajor)
                        numberLength = Math.Max(numberLength,
                            vertical ? PixelFont.Measure(ScaleText(tick.Value), fontScale) : glyphHeight);
                }
            }

            var tube = Math.Clamp(across * 0.18d, 2d, Math.Max(2d, along * 0.08d));
            var bulb = Style == LinearGaugeStyleEnum.Column ? tube * 0.95d : 0d;
            var tickLength = tube * 0.7d;
            var gap = Math.Max(1d, tube * 0.3d);
            var content = numberLength + gap + tickLength + gap + Math.Max(tube, bulb * 2d);
            var acrossStart = Math.Max(pad, (across - content) / 2d);
            var tickEnd = acrossStart + numberLength + gap + tickLength;
            var tubeCenter = tickEnd + gap + Math.Max(tube, bulb * 2d) / 2d;

            // The scale runs from just past the bulb (if any) to the far end.
            var scaleStart = alongStart + bulb * 2d;
            var scaleEnd = alongEnd - tube / 2d;
            if (scaleEnd - scaleStart < 2d)
                return buffer;

            double AlongAt(double fraction)
            {
                return scaleStart + (scaleEnd - scaleStart) * fraction;
            }

            // Zones as a strip between the ticks and the tube.
            foreach (var zone in Zones)
            {
                var from = ZoneFraction(zone.From) ?? 1d;
                var to = ZoneFraction(zone.To) ?? 0d;
                if (to > from)
                    frame.Rect(buffer, AlongAt(from), AlongAt(to), tickEnd + gap * 0.15d, tickEnd + gap * 0.75d, 0d,
                        zone.Color.Rgb.WithAlpha(255));
            }

            var tickColor = PixelColor(TickStyle, DefaultTick);
            var scaleColor = PixelColor(ScaleStyle, DefaultScale);
            foreach (var tick in ticks)
            {
                var at = AlongAt(tick.Fraction);
                var length = tick.IsMajor ? tickLength : tickLength * 0.5d;
                var thickness = tick.IsMajor ? Math.Max(1d, tube * 0.12d) : Math.Max(1d, tube * 0.07d);
                frame.Rect(buffer, at - thickness / 2d, at + thickness / 2d, tickEnd - length, tickEnd, 0d, tickColor);

                if (!ShowScale || !tick.IsMajor)
                    continue;

                var text = ScaleText(tick.Value);
                var numberCenter = acrossStart + numberLength / 2d;
                var (x, y) = frame.ToPixel(at, numberCenter);
                if (vertical)
                {
                    // Right-aligned against the ticks.
                    var right = acrossStart + numberLength;
                    PixelFont.Draw(buffer, text, (int) Math.Round(right - PixelFont.Measure(text, fontScale)),
                        (int) Math.Round(y - glyphHeight / 2d), fontScale, scaleColor);
                }
                else
                {
                    PixelFont.DrawCentered(buffer, text, x, y, fontScale, scaleColor);
                }
            }

            var track = PixelColor(TrackStyle, DefaultTrack);
            var fraction = FractionOf(value);
            if (Style == LinearGaugeStyleEnum.Column)
            {
                // Glass: tube and bulb in the track colour, then the column inside.
                frame.Rect(buffer, scaleStart - bulb, scaleEnd + tube / 2d, tubeCenter - tube / 2d,
                    tubeCenter + tube / 2d, tube / 2d, track);
                frame.Disc(buffer, alongStart + bulb, tubeCenter, bulb, track);

                var inside = tube * 0.55d;
                frame.Disc(buffer, alongStart + bulb, tubeCenter, bulb * 0.72d, IndicatorPixelAt(value, fraction, 0d));
                var top = AlongAt(fraction);
                if (RampMode == ColorRampModeEnum.Spread && (Ramp != null || Zones.Count > 0))
                {
                    // Graded along its length: one slice per pixel, each in the colour of its own position.
                    for (var a = Math.Floor(scaleStart - bulb); a < top; a++)
                    {
                        var sliceEnd = Math.Min(a + 1d, top);
                        var position = Math.Clamp((a - scaleStart) / (scaleEnd - scaleStart), 0d, 1d);
                        frame.Rect(buffer, a, sliceEnd, tubeCenter - inside / 2d, tubeCenter + inside / 2d, 0d,
                            IndicatorPixelAt(value, fraction, position));
                    }
                }
                else
                {
                    frame.Rect(buffer, scaleStart - bulb, top, tubeCenter - inside / 2d, tubeCenter + inside / 2d,
                        0d, IndicatorPixelAt(value, fraction, fraction));
                }
            }
            else
            {
                // A thin rail and a triangular pointer pressing against it from the far side.
                frame.Rect(buffer, scaleStart, scaleEnd, tickEnd + gap - tube * 0.08d, tickEnd + gap + tube * 0.08d,
                    0d, track);
                var at = AlongAt(fraction);
                var tip = tickEnd + gap * 0.6d;
                var back = tip + tube * 1.3d;
                frame.Triangle(buffer, at, tip, at - tube * 0.6d, back, at + tube * 0.6d, back,
                    IndicatorPixelAt(value, fraction, fraction));
            }

            if (hasLabel)
            {
                var labelColor = PixelColor(LabelStyle, DefaultLabel);
                if (vertical)
                {
                    PixelFont.DrawCentered(buffer, Label, width / 2d, pad + glyphHeight / 2d, fontScale, labelColor);
                }
                else
                {
                    var (_, y) = frame.ToPixel(0d, tubeCenter);
                    PixelFont.Draw(buffer, Label, (int) Math.Round(pad), (int) Math.Round(y - glyphHeight / 2d),
                        fontScale, labelColor);
                }
            }

            if (ShowReadout && readoutHeight >= 3d)
            {
                var readoutColor = PixelColor(ReadoutStyle, DefaultReadout);
                var readoutWidth = PixelFont.MeasureSevenSegment(readoutText, readoutHeight);
                double x;
                double y;
                if (vertical)
                {
                    x = width / 2d - readoutWidth / 2d;
                    y = height - pad - readoutHeight;
                }
                else
                {
                    var (_, centerY) = frame.ToPixel(0d, tubeCenter);
                    x = width - pad - readoutWidth;
                    y = centerY - readoutHeight / 2d;
                }

                PixelFont.DrawSevenSegment(buffer, readoutText, x, y, readoutHeight, readoutColor,
                    GaugeRaster.Fade(readoutColor, 0.08d));
            }

            return buffer;
        }

        /// <summary>The upright text rendering: caption, scale with column or pointer, readout.</summary>
        private string RenderVertical(double value)
        {
            var caption = CaptionCells();
            var hasLabel = caption.Length > 0;
            var ticks = MajorPositions(Length, true);

            var gutter = 0;
            if (ShowScale)
            {
                foreach (var pair in ticks)
                    gutter = Math.Max(gutter, ScaleCells(pair.Value.Value).Length);
            }

            // A pointer is one glyph wide whatever the column's thickness would have been.
            var barCells = Style == LinearGaugeStyleEnum.Column ? BarThickness : 1;
            var barStart = gutter + 1;
            var width = Math.Max(barStart + barCells, Math.Max(hasLabel ? caption.Length : 0,
                ShowReadout ? ReadoutWidth() : 0));
            var top = hasLabel ? 1 : 0;
            var rows = top + Length + (ShowReadout ? 1 : 0);
            var grid = NewGrid(width, rows);

            if (hasLabel)
                grid.DrawText(CenteredStart((width - 1) / 2d, caption.Length, width), 0, caption, LabelStyle);

            var fraction = FractionOf(value);
            var eighths = (int) Math.Round(fraction * Length * 8d, MidpointRounding.AwayFromZero);
            var pointerRow = (int) Math.Round((1d - fraction) * (Length - 1), MidpointRounding.AwayFromZero);

            for (var r = 0; r < Length; r++)
            {
                var y = top + r;
                var fromBottom = Length - 1 - r;
                var position = (fromBottom + 0.5d) / Length;
                var rowValue = GaugeGeometry.ValueAt(position, Minimum, Maximum);
                var isTick = ticks.TryGetValue(r, out var tick);

                // Axis: a tick where a major tick lands, a plain rule elsewhere, coloured by any zone it is in.
                var zone = GaugeGeometry.ZoneAt(Zones, isTick ? tick.Value : rowValue);
                var axisStyle = zone.HasValue ? TickStyle.WithForeground(zone.Value.Color) : TickStyle;
                grid.Set(gutter, y, isTick ? '┤' : '│', axisStyle);

                if (isTick && ShowScale)
                {
                    var text = ScaleCells(tick.Value);
                    grid.DrawText(gutter - text.Length, y, text, ScaleStyle);
                }

                if (Style == LinearGaugeStyleEnum.Column)
                {
                    var filled = Math.Clamp(eighths - fromBottom * 8, 0, 8);
                    var glyph = filled == 8 ? FullBlock : filled == 0 ? TrackChar : VerticalEighths[filled - 1];
                    var style = filled == 0 ? TrackStyle : IndicatorStyleAt(value, fraction, position);
                    for (var c = 0; c < BarThickness; c++)
                        grid.Set(barStart + c, y, glyph, style);
                }
                else if (r == pointerRow)
                {
                    grid.Set(barStart, y, '◀', IndicatorStyleAt(value, fraction, fraction));
                }
            }

            if (ShowReadout)
            {
                var readout = FitReadout(value, width);
                grid.DrawText(width - readout.Length, rows - 1, readout, ReadoutStyle);
            }

            return TerminalCells.Render(grid);
        }

        /// <summary>The lying-down text rendering: caption and readout, bar, axis, scale numbers.</summary>
        private string RenderHorizontal(double value)
        {
            var caption = CaptionCells();
            var hasLabel = caption.Length > 0;
            var header = hasLabel || ShowReadout ? 1 : 0;

            // A pointer is one row tall whatever the column's thickness would have been.
            var barRows = Style == LinearGaugeStyleEnum.Column ? BarThickness : 1;
            var rows = header + barRows + 1 + (ShowScale ? 1 : 0);
            var width = Length;
            var grid = NewGrid(width, rows);

            if (ShowReadout)
            {
                var readout = FitReadout(value, width);
                grid.DrawText(width - readout.Length, 0, readout, ReadoutStyle);

                // Judged against the widest the readout gets, so the caption does not blink in and out as the value
                // moves, and against this readout too, so it is never drawn into an unusually long one.
                if (hasLabel && caption.Length + 1 + Math.Max(ReadoutWidth(), readout.Length) <= width)
                    grid.DrawText(0, 0, caption, LabelStyle);
            }
            else if (hasLabel)
            {
                grid.DrawText(0, 0, caption, LabelStyle);
            }

            var fraction = FractionOf(value);
            var eighths = (int) Math.Round(fraction * Length * 8d, MidpointRounding.AwayFromZero);
            var pointerColumn = (int) Math.Round(fraction * (Length - 1), MidpointRounding.AwayFromZero);
            for (var c = 0; c < Length; c++)
            {
                var position = (c + 0.5d) / Length;
                if (Style == LinearGaugeStyleEnum.Column)
                {
                    var filled = Math.Clamp(eighths - c * 8, 0, 8);
                    var glyph = filled == 8 ? FullBlock : filled == 0 ? TrackChar : HorizontalEighths[filled - 1];
                    var style = filled == 0 ? TrackStyle : IndicatorStyleAt(value, fraction, position);
                    for (var r = 0; r < barRows; r++)
                        grid.Set(c, header + r, glyph, style);
                }
                else if (c == pointerColumn)
                {
                    grid.Set(c, header, '▼', IndicatorStyleAt(value, fraction, fraction));
                }
            }

            var ticks = MajorPositions(Length, false);
            var axisRow = header + barRows;
            var lastEnd = -2;
            for (var c = 0; c < Length; c++)
            {
                var isTick = ticks.TryGetValue(c, out var tick);
                var rowValue = GaugeGeometry.ValueAt((c + 0.5d) / Length, Minimum, Maximum);
                var zone = GaugeGeometry.ZoneAt(Zones, isTick ? tick.Value : rowValue);
                var axisStyle = zone.HasValue ? TickStyle.WithForeground(zone.Value.Color) : TickStyle;
                grid.Set(c, axisRow, isTick ? '┬' : '─', axisStyle);

                if (!isTick || !ShowScale)
                    continue;

                var text = ScaleCells(tick.Value);
                var start = CenteredStart(c, text.Length, width);
                if (start <= lastEnd + 1)
                    continue;

                grid.DrawText(start, axisRow + 1, text, ScaleStyle);
                lastEnd = start + text.Length - 1;
            }

            return TerminalCells.Render(grid);
        }

        /// <summary>
        ///     The major ticks keyed by the cell they land on along the scale. Upright, row 0 is the top and holds the
        ///     maximum; lying down, column 0 is the left and holds the minimum. When two majors round to the same cell
        ///     on a short scale the first one keeps it.
        /// </summary>
        /// <param name="length">Cells along the scale.</param>
        /// <param name="topDown">Whether cell 0 is the maximum end (upright) rather than the minimum end.</param>
        private Dictionary<int, GaugeTick> MajorPositions(int length, bool topDown)
        {
            var positions = new Dictionary<int, GaugeTick>();
            foreach (var tick in Ticks())
            {
                if (!tick.IsMajor)
                    continue;

                var along = topDown ? 1d - tick.Fraction : tick.Fraction;
                positions.TryAdd((int) Math.Round(along * (length - 1), MidpointRounding.AwayFromZero), tick);
            }

            return positions;
        }
    }
}
