// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     A bar of separate lights: an audio VU meter, a shift-light strip, a signal-strength ladder. A segment lights
    ///     once the value reaches its share of the scale, and an optional peak marker (see <see cref="PeakHold" />)
    ///     keeps the highest recent segment lit after the value has dropped away.
    ///     <para>
    ///         Unlike the other gauges this one defaults <see cref="Gauge.RampMode" /> to
    ///         <see cref="ColorRampModeEnum.Spread" />, because each light has a fixed colour on a real meter: the
    ///         bottom segments are green and the top ones red whatever the reading. With zones or a ramp set that is
    ///         what you get; switch to <see cref="ColorRampModeEnum.Level" /> to light the whole bar in the colour of
    ///         the reading instead.
    ///     </para>
    ///     <para>
    ///         As pixels each lit segment glows, and an unlit one shows as a dim tint of its own colour, the way a dark
    ///         LED still shows its lens.
    ///     </para>
    /// </summary>
    public sealed class LedGauge : Gauge
    {
        /// <summary>Initializes a new instance of the <see cref="LedGauge" /> class.</summary>
        public LedGauge()
        {
            RampMode = ColorRampModeEnum.Spread;
            ShowScale = false;
            MajorTicks = 0;
            MinorTicks = 0;
        }

        /// <summary>How many lights the bar has. At least 1.</summary>
        public int SegmentCount { get; set; } = 12;

        /// <summary>Which way the bar runs.</summary>
        public GaugeOrientationEnum Orientation { get; set; } = GaugeOrientationEnum.Horizontal;

        /// <summary>
        ///     How many character cells one light takes in the text rendering, across the bar's direction of travel
        ///     when vertical and along it when horizontal. At least 1.
        /// </summary>
        public int SegmentWidth { get; set; } = 2;

        /// <summary>Blank cells between neighbouring lights in the horizontal text rendering. Zero or more.</summary>
        public int SegmentGap { get; set; } = 1;

        /// <summary>The glyph for a lit segment in the text rendering.</summary>
        public char LitChar { get; set; } = '█';

        /// <summary>The glyph for an unlit segment in the text rendering.</summary>
        public char UnlitChar { get; set; } = '░';

        /// <inheritdoc />
        public override string Render(double value)
        {
            return Render(value, null);
        }

        /// <summary>Draws the bar as text, with a peak marker.</summary>
        /// <param name="value">The reading, in scale units.</param>
        /// <param name="peak">The recent peak, which keeps its segment lit; null or not a reading draws none.</param>
        /// <returns>The rows of the bar joined with <see cref="Environment.NewLine" />, with no trailing newline.</returns>
        public string Render(double value, double? peak)
        {
            var caption = CaptionCells();
            Validate();

            var count = SegmentCount;
            var hasLabel = caption.Length > 0;
            var fraction = FractionOf(value);
            var lit = LitCount(value);
            var peakIndex = PeakIndex(peak);

            if (Orientation == GaugeOrientationEnum.Horizontal)
            {
                var prefix = hasLabel ? caption.Length + 1 : 0;
                var bar = count * SegmentWidth + (count - 1) * SegmentGap;
                var suffix = ShowReadout ? ReadoutWidth() + 1 : 0;
                var grid = NewGrid(prefix + bar + suffix, 1);

                if (hasLabel)
                    grid.DrawText(0, 0, caption, LabelStyle);

                for (var i = 0; i < count; i++)
                {
                    var on = i < lit || i == peakIndex;
                    var x = prefix + i * (SegmentWidth + SegmentGap);
                    for (var c = 0; c < SegmentWidth; c++)
                        grid.Set(x + c, 0, on ? LitChar : UnlitChar, SegmentStyle(on, value, fraction, i));
                }

                if (ShowReadout)
                {
                    var readout = FitReadout(value, ReadoutWidth());
                    grid.DrawText(grid.Width - readout.Length, 0, readout, ReadoutStyle);
                }

                return TerminalCells.Render(grid);
            }

            var width = Math.Max(SegmentWidth, Math.Max(hasLabel ? caption.Length : 0, ShowReadout ? ReadoutWidth() : 0));
            var top = hasLabel ? 1 : 0;
            var rows = top + count + (ShowReadout ? 1 : 0);
            var column = (width - SegmentWidth) / 2;
            var vertical = NewGrid(width, rows);

            if (hasLabel)
                vertical.DrawText(CenteredStart((width - 1) / 2d, caption.Length, width), 0, caption, LabelStyle);

            for (var i = 0; i < count; i++)
            {
                var on = i < lit || i == peakIndex;
                var y = top + count - 1 - i;
                for (var c = 0; c < SegmentWidth; c++)
                    vertical.Set(column + c, y, on ? LitChar : UnlitChar, SegmentStyle(on, value, fraction, i));
            }

            if (ShowReadout)
            {
                var readout = FitReadout(value, width);
                vertical.DrawText(CenteredStart((width - 1) / 2d, readout.Length, width), rows - 1, readout,
                    ReadoutStyle);
            }

            return TerminalCells.Render(vertical);
        }

        /// <inheritdoc />
        public override PixelBuffer RenderPixels(double value, int width, int height)
        {
            return RenderPixels(value, null, width, height);
        }

        /// <summary>Draws the bar as an anti-aliased picture, with a peak marker.</summary>
        /// <param name="value">The reading, in scale units.</param>
        /// <param name="peak">The recent peak, which keeps its segment lit; null or not a reading draws none.</param>
        /// <param name="width">Picture width in pixels; must be positive.</param>
        /// <param name="height">Picture height in pixels; must be positive.</param>
        /// <returns>A new picture, transparent wherever the bar does not draw.</returns>
        public PixelBuffer RenderPixels(double value, double? peak, int width, int height)
        {
            Validate();
            ValidatePixelSize(width, height);

            var buffer = new PixelBuffer(width, height);
            var frame = new GaugeFrame(Orientation, width, height);
            var vertical = frame.Vertical;
            var along = frame.AlongLength;
            var across = frame.AcrossLength;
            var pad = Math.Max(1d, Math.Min(width, height) * 0.06d);

            if (FaceColor.HasValue)
                GaugeRaster.RoundRect(buffer, 0d, 0d, width, height, Math.Min(width, height) * 0.12d,
                    FaceColor.Value.WithAlpha(255));

            var fontScale = FontScale(across, 40d);
            var glyphHeight = PixelFont.GlyphHeight * fontScale;
            var hasLabel = !string.IsNullOrEmpty(Label);
            var readoutText = ReadoutText(value);
            var readoutHeight = ShowReadout ? Math.Min(across - 2d * pad, vertical ? along * 0.08d : across * 0.7d) : 0d;
            var readoutLength = ShowReadout && readoutHeight >= 3d
                ? vertical ? readoutHeight * 1.4d : PixelFont.MeasureSevenSegment(new string('8', ReadoutWidth()), readoutHeight) + pad
                : 0d;
            var labelLength = hasLabel
                ? vertical ? glyphHeight * 1.8d : PixelFont.Measure(Label, fontScale) + pad
                : 0d;

            var start = pad + (vertical ? readoutLength : labelLength);
            var end = along - pad - (vertical ? labelLength : readoutLength);
            var acrossStart = pad;
            var acrossEnd = across - pad;
            var count = SegmentCount;
            if (end - start < count || acrossEnd - acrossStart < 1d)
                return buffer;

            var pitch = (end - start) / count;
            var gap = Math.Max(1d, pitch * 0.18d);
            var corner = Math.Min(pitch - gap, acrossEnd - acrossStart) * 0.25d;
            var fraction = FractionOf(value);
            var lit = LitCount(value);
            var peakIndex = PeakIndex(peak);
            var dark = new Rgba32(22, 23, 27, 255);

            for (var i = 0; i < count; i++)
            {
                var a0 = start + i * pitch + gap / 2d;
                var a1 = a0 + pitch - gap;
                var on = i < lit || i == peakIndex;
                var color = IndicatorPixelAt(value, fraction, (i + 0.5d) / count);
                if (on)
                {
                    frame.Rect(buffer, a0 - gap * 0.7d, a1 + gap * 0.7d, acrossStart - gap * 0.7d,
                        acrossEnd + gap * 0.7d, corner + gap * 0.7d, GaugeRaster.Fade(color, 0.22d));
                    frame.Rect(buffer, a0, a1, acrossStart, acrossEnd, corner, color);

                    // A pale highlight across the near half reads as a lens catching the light.
                    var middle = (acrossStart + acrossEnd) / 2d;
                    frame.Rect(buffer, a0 + gap * 0.3d, a1 - gap * 0.3d, middle, acrossEnd - gap * 0.3d, corner * 0.6d,
                        GaugeRaster.Fade(GaugeRaster.Mix(color, new Rgba32(255, 255, 255, 255), 0.5d), 0.35d));
                }
                else
                {
                    frame.Rect(buffer, a0, a1, acrossStart, acrossEnd, corner, GaugeRaster.Mix(dark, color, 0.16d));
                }
            }

            if (hasLabel)
            {
                var labelColor = PixelColor(LabelStyle, DefaultLabel);
                if (vertical)
                    PixelFont.DrawCentered(buffer, Label, width / 2d, pad + glyphHeight / 2d, fontScale, labelColor);
                else
                    PixelFont.Draw(buffer, Label, (int) Math.Round(pad), (int) Math.Round(height / 2d - glyphHeight / 2d),
                        fontScale, labelColor);
            }

            if (readoutLength > 0d)
            {
                var readoutColor = PixelColor(ReadoutStyle, DefaultReadout);
                var readoutWidth = PixelFont.MeasureSevenSegment(readoutText, readoutHeight);
                var x = vertical ? width / 2d - readoutWidth / 2d : width - pad - readoutWidth;
                var y = vertical ? height - pad - readoutHeight : height / 2d - readoutHeight / 2d;
                PixelFont.DrawSevenSegment(buffer, readoutText, x, y, readoutHeight, readoutColor,
                    GaugeRaster.Fade(readoutColor, 0.08d));
            }

            return buffer;
        }

        /// <summary>How many segments a value lights: each one lights once the value reaches the middle of its share.</summary>
        internal int LitCount(double value)
        {
            if (!GaugeGeometry.IsReading(value))
                return 0;

            return (int) Math.Round(FractionOf(value) * SegmentCount, MidpointRounding.AwayFromZero);
        }

        /// <summary>The segment a peak keeps lit, or -1 for none.</summary>
        internal int PeakIndex(double? peak)
        {
            if (!peak.HasValue || !GaugeGeometry.IsReading(peak.Value))
                return -1;

            return LitCount(peak.Value) - 1;
        }

        private TextStyle SegmentStyle(bool on, double value, double fraction, int index)
        {
            return on ? IndicatorStyleAt(value, fraction, (index + 0.5d) / SegmentCount) : TrackStyle;
        }

        private void Validate()
        {
            ValidateScale();
            if (SegmentCount < 1)
                throw new ArgumentOutOfRangeException(nameof(SegmentCount), SegmentCount,
                    "An LED bar needs at least one segment.");
            if (SegmentWidth < 1)
                throw new ArgumentOutOfRangeException(nameof(SegmentWidth), SegmentWidth,
                    "LED segment width must be positive.");
            if (SegmentGap < 0)
                throw new ArgumentOutOfRangeException(nameof(SegmentGap), SegmentGap,
                    "LED segment gap must not be negative.");
        }
    }
}
