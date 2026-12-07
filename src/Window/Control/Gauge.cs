// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.Globalization;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     The model every instrument gauge shares: a scale with ticks, coloured zones, an indicator, a digital readout
    ///     and a caption. Each gauge draws that model two ways from the same settings, so the choice between them is a
    ///     choice about the terminal and not about the gauge:
    ///     <list type="bullet">
    ///         <item>
    ///             <see cref="Render" /> returns <b>text</b>: braille dots and block glyphs with per-cell colour, a
    ///             fixed rectangle that works on every terminal and can be laid out beside any other widget.
    ///         </item>
    ///         <item>
    ///             <see cref="RenderPixels" /> returns a <b><see cref="PixelBuffer" /></b>: an anti-aliased
    ///             instrument face to hand to <see cref="AnsiImage" />, which draws it in sixel or kitty where the
    ///             terminal has them and in half blocks where it does not. <see cref="RenderImage" /> does both steps.
    ///         </item>
    ///     </list>
    ///     <para>
    ///         <b>Readings.</b> A value beyond the scale pegs the indicator at that end, as a real needle hits its stop,
    ///         but the readout still prints the true value. A value that is not a reading (NaN or an infinity) parks
    ///         the indicator at the minimum and the readout shows <c>--</c>, the way an instrument with no signal
    ///         looks. A scale whose <see cref="Maximum" /> is below its <see cref="Minimum" />, or whose bounds are not
    ///         finite, is refused when the gauge is drawn.
    ///     </para>
    ///     <para>
    ///         <b>Indicator colour</b> (the needle, fill, pointer or lit segments) is decided in this order: the
    ///         <see cref="Ramp" /> if one is set; otherwise the <see cref="Zones" /> entry the indicator is in;
    ///         otherwise <see cref="IndicatorStyle" />. <see cref="RampMode" /> chooses what "where" means for the first
    ///         two: <see cref="ColorRampModeEnum.Level" /> colours the whole indicator by the value, so a bar turns
    ///         red as a whole when the reading does; <see cref="ColorRampModeEnum.Spread" /> colours each part of the
    ///         indicator by its own position on the scale, which is how a segmented VU meter is green at the bottom
    ///         and red at the top however high it reads.
    ///     </para>
    ///     <para>
    ///         <b>Colour costs nothing until it is asked for.</b> With no style, zone or ramp set, the text output
    ///         contains no escape sequences at all, and <see cref="AnsiColorModeEnum.None" /> guarantees none however
    ///         the styles are set, which is the promise every widget in the library keeps. The pixel renderer always
    ///         needs real colours, so it reads a style's foreground where one is set (a named console colour is drawn
    ///         in its standard shade) and falls back to a built-in instrument palette otherwise: light ticks, a red
    ///         needle, a quiet grey track.
    ///     </para>
    /// </summary>
    public abstract class Gauge
    {
        /// <summary>Default indicator colour for the pixel renderer: an instrument-needle red.</summary>
        internal static Rgb24 DefaultIndicator { get; } = new Rgb24(255, 72, 48);

        /// <summary>Default tick colour for the pixel renderer.</summary>
        internal static Rgb24 DefaultTick { get; } = new Rgb24(232, 234, 240);

        /// <summary>Default track colour for the pixel renderer.</summary>
        internal static Rgb24 DefaultTrack { get; } = new Rgb24(74, 77, 90);

        /// <summary>Default scale-number colour for the pixel renderer.</summary>
        internal static Rgb24 DefaultScale { get; } = new Rgb24(205, 208, 216);

        /// <summary>Default caption colour for the pixel renderer.</summary>
        internal static Rgb24 DefaultLabel { get; } = new Rgb24(150, 156, 172);

        /// <summary>Default readout colour for the pixel renderer.</summary>
        internal static Rgb24 DefaultReadout { get; } = new Rgb24(240, 242, 246);

        /// <summary>What the readout shows when the value is not a reading.</summary>
        internal const string NoReading = "--";

        /// <summary>The low end of the scale.</summary>
        public double Minimum { get; set; }

        /// <summary>The high end of the scale.</summary>
        public double Maximum { get; set; } = 100d;

        /// <summary>
        ///     How many equal intervals the labelled major ticks divide the scale into; five gives six labels on a
        ///     0 to 100 scale (0, 20, 40, 60, 80, 100). Zero draws no ticks.
        /// </summary>
        public int MajorTicks { get; set; } = 5;

        /// <summary>
        ///     How many unlabelled minor ticks sit between each pair of major ticks. A renderer may leave them out when
        ///     the gauge is drawn too small for them to read as separate marks.
        /// </summary>
        public int MinorTicks { get; set; } = 4;

        /// <summary>Numeric format (invariant culture) for the scale numbers.</summary>
        public string ScaleFormat { get; set; } = "0.##";

        /// <summary>Numeric format (invariant culture) for the digital readout.</summary>
        public string ValueFormat { get; set; } = "0";

        /// <summary>
        ///     A caption such as <c>km/h</c> or <c>RPM x1000</c>. Null or empty draws none. Any text is safe: in the
        ///     text rendering a control character is drawn as its Unicode picture rather than obeyed, a wide character
        ///     (CJK, most emoji) takes the two columns a terminal gives it, and combining marks are composed, so the
        ///     gauge stays a fixed rectangle. The same goes for literal text in <see cref="ValueFormat" /> and
        ///     <see cref="ScaleFormat" />. The pixel font draws only the characters it has.
        /// </summary>
        public string Label { get; set; }

        /// <summary>Whether to print numbers against the major ticks.</summary>
        public bool ShowScale { get; set; } = true;

        /// <summary>Whether to show the digital readout of the value.</summary>
        public bool ShowReadout { get; set; } = true;

        /// <summary>
        ///     Coloured stretches of the scale, such as a red line or a green band. A dial or linear gauge paints them
        ///     along its scale; on every gauge an indicator inside one takes its colour unless <see cref="Ramp" /> is
        ///     set. A bound may be infinite, meaning "from here to that end of the scale". When zones overlap, the one
        ///     added last is drawn on top.
        /// </summary>
        public IList<GaugeZone> Zones { get; } = new List<GaugeZone>();

        /// <summary>A colour ramp for the indicator; null leaves the colour to <see cref="Zones" /> and <see cref="IndicatorStyle" />.</summary>
        public ColorRamp Ramp { get; set; }

        /// <summary>What <see cref="Ramp" /> and <see cref="Zones" /> colour the indicator by. See the class remarks.</summary>
        public ColorRampModeEnum RampMode { get; set; } = ColorRampModeEnum.Level;

        /// <summary>Style of the indicator: the needle, the fill, the pointer or the lit segments.</summary>
        public TextStyle IndicatorStyle { get; set; }

        /// <summary>Style of the scale's track: the arc, the empty part of a column, the unlit segments.</summary>
        public TextStyle TrackStyle { get; set; }

        /// <summary>Style of the tick marks.</summary>
        public TextStyle TickStyle { get; set; }

        /// <summary>Style of the numbers printed against the major ticks.</summary>
        public TextStyle ScaleStyle { get; set; }

        /// <summary>Style of the digital readout.</summary>
        public TextStyle ReadoutStyle { get; set; }

        /// <summary>Style of the caption.</summary>
        public TextStyle LabelStyle { get; set; }

        /// <summary>
        ///     Which ANSI colour mode the text renderer emits. <see cref="AnsiColorModeEnum.Auto" /> asks the
        ///     environment; pinning a mode exists for tests and for hosts that already know their terminal.
        ///     <see cref="AnsiColorModeEnum.None" /> guarantees no escape sequences.
        /// </summary>
        public AnsiColorModeEnum ColorMode { get; set; } = AnsiColorModeEnum.Auto;

        /// <summary>
        ///     The instrument's face colour, painted behind everything else by the pixel renderer. Null (the default)
        ///     leaves the face transparent, so the gauge sits on whatever the image is drawn over. The text renderer
        ///     ignores it.
        /// </summary>
        public Rgb24? FaceColor { get; set; }

        /// <summary>Draws the gauge as text.</summary>
        /// <param name="value">The reading, in scale units.</param>
        /// <returns>The rows of the gauge joined with <see cref="Environment.NewLine" />, with no trailing newline.</returns>
        public abstract string Render(double value);

        /// <summary>Draws the gauge as an anti-aliased picture.</summary>
        /// <param name="value">The reading, in scale units.</param>
        /// <param name="width">Picture width in pixels; must be positive.</param>
        /// <param name="height">Picture height in pixels; must be positive.</param>
        /// <returns>A new picture, transparent wherever the gauge does not draw.</returns>
        public abstract PixelBuffer RenderPixels(double value, int width, int height);

        /// <summary>
        ///     Draws the gauge as a picture and renders that for the terminal in one step: sixel or kitty where the
        ///     terminal has them, half blocks otherwise, unless a renderer is named.
        /// </summary>
        /// <param name="value">The reading, in scale units.</param>
        /// <param name="width">Picture width in pixels; must be positive.</param>
        /// <param name="height">Picture height in pixels; must be positive.</param>
        /// <param name="options">How to fit the picture into the terminal; null uses the defaults.</param>
        /// <param name="renderer">The renderer to use; null uses <see cref="ImageRenderers.Default" />.</param>
        /// <returns>The rendered picture.</returns>
        public string RenderImage(double value, int width, int height, AnsiImageOptions options = null,
            IImageRenderer renderer = null)
        {
            var image = AnsiImage.FromPixels(RenderPixels(value, width, height));
            return renderer == null ? image.ToAnsi(options) : image.ToAnsi(options ?? new AnsiImageOptions(), renderer);
        }

        /// <summary>Refuses a scale that cannot be drawn. Called at the top of every render.</summary>
        internal void ValidateScale()
        {
            if (!GaugeGeometry.IsReading(Minimum))
                throw new ArgumentOutOfRangeException(nameof(Minimum), Minimum, "Gauge minimum must be finite.");
            if (!GaugeGeometry.IsReading(Maximum))
                throw new ArgumentOutOfRangeException(nameof(Maximum), Maximum, "Gauge maximum must be finite.");
            if (Maximum < Minimum)
                throw new ArgumentOutOfRangeException(nameof(Maximum), Maximum,
                    "Gauge maximum must not be below its minimum.");
            if (MajorTicks < 0)
                throw new ArgumentOutOfRangeException(nameof(MajorTicks), MajorTicks,
                    "Major tick count must not be negative.");
            if (MinorTicks < 0)
                throw new ArgumentOutOfRangeException(nameof(MinorTicks), MinorTicks,
                    "Minor tick count must not be negative.");
        }

        /// <summary>Refuses a picture size that cannot be drawn.</summary>
        internal static void ValidatePixelSize(int width, int height)
        {
            if (width <= 0)
                throw new ArgumentOutOfRangeException(nameof(width), width, "Gauge picture width must be positive.");
            if (height <= 0)
                throw new ArgumentOutOfRangeException(nameof(height), height, "Gauge picture height must be positive.");
        }

        /// <summary>Where a value sits on this gauge's scale, 0 to 1.</summary>
        internal double FractionOf(double value)
        {
            return GaugeGeometry.Fraction(value, Minimum, Maximum);
        }

        /// <summary>
        ///     Where a zone's bound sits on this gauge's scale, 0 to 1. Unlike <see cref="FractionOf" />, an infinite
        ///     bound is the end of the scale it points at rather than no reading, so a zone of 80 to infinity paints
        ///     from 80 to the top. Null for NaN, which bounds nothing.
        /// </summary>
        internal double? ZoneFraction(double bound)
        {
            if (double.IsNaN(bound))
                return null;
            if (double.IsPositiveInfinity(bound))
                return Maximum > Minimum ? 1d : 0d;
            if (double.IsNegativeInfinity(bound))
                return 0d;

            return FractionOf(bound);
        }

        /// <summary>This gauge's ticks.</summary>
        internal List<GaugeTick> Ticks()
        {
            return GaugeGeometry.Ticks(Minimum, Maximum, MajorTicks, MinorTicks);
        }

        /// <summary>The readout text for a value: the formatted value, or <c>--</c> when it is not a reading.</summary>
        internal string ReadoutText(double value)
        {
            return GaugeGeometry.IsReading(value)
                ? value.ToString(ValueFormat, CultureInfo.InvariantCulture)
                : NoReading;
        }

        /// <summary>
        ///     The widest the readout can be across the scale, so a layout reserving room for it does not move as the
        ///     value changes.
        /// </summary>
        /// <remarks>
        ///     The ends of the scale are not enough on their own: with a format such as <c>0.##</c> the ends of a 0
        ///     to 1.5 scale print as one and three characters while 1.25 prints as four. So each end is also tried
        ///     with every optional decimal place filled.
        /// </remarks>
        internal int ReadoutWidth()
        {
            var widest = NoReading.Length;
            foreach (var end in new[] {Minimum, Maximum})
            {
                widest = Math.Max(widest, ReadoutCells(end).Length);
                var whole = Math.Truncate(end);
                var filled = whole + (end < 0d ? -0.4444444444d : 0.4444444444d);
                widest = Math.Max(widest, ReadoutCells(filled).Length);
            }

            return widest;
        }

        /// <summary>
        ///     The readout for a value in a slot of fixed width: the readout itself when it fits, otherwise a row of
        ///     <c>#</c> the width of the slot. Clipping would be worse than useless here, because a clipped number is
        ///     a different, believable number: 1234567 cut to three columns reads as 123.
        /// </summary>
        /// <param name="value">The reading.</param>
        /// <param name="width">The columns available.</param>
        internal string FitReadout(double value, int width)
        {
            var readout = ReadoutCells(value);
            return readout.Length <= width ? readout : new string('#', Math.Max(0, width));
        }

        /// <summary>The readout as text-mode cells (see <see cref="TerminalCells" />), one per terminal column.</summary>
        internal string ReadoutCells(double value)
        {
            return TerminalCells.From(ReadoutText(value));
        }

        /// <summary>A scale number as text-mode cells, for a format that writes literal text around it.</summary>
        internal string ScaleCells(double value)
        {
            return TerminalCells.From(ScaleText(value));
        }

        /// <summary>
        ///     <see cref="Label" /> as text-mode cells: control characters drawn as their pictures, wide characters
        ///     given two cells, zero-width ones folded in, so a caption can hold anything and the gauge stays the
        ///     rectangle it says it is.
        /// </summary>
        internal string CaptionCells()
        {
            return TerminalCells.From(Label);
        }

        /// <summary>A scale number.</summary>
        internal string ScaleText(double value)
        {
            return value.ToString(ScaleFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>
        ///     The style the indicator wears at one position, following the precedence in the class remarks.
        /// </summary>
        /// <param name="value">The reading.</param>
        /// <param name="valueFraction">Where the reading sits on the scale.</param>
        /// <param name="positionFraction">Where the part of the indicator being drawn sits on the scale.</param>
        internal TextStyle IndicatorStyleAt(double value, double valueFraction, double positionFraction)
        {
            var level = RampMode == ColorRampModeEnum.Level;
            if (Ramp != null)
                return IndicatorStyle.WithForeground(new TextColor(Ramp.Sample(level ? valueFraction : positionFraction)));

            var zoneValue = level ? value : GaugeGeometry.ValueAt(positionFraction, Minimum, Maximum);
            var zone = GaugeGeometry.ZoneAt(Zones, zoneValue);
            return zone.HasValue ? IndicatorStyle.WithForeground(zone.Value.Color) : IndicatorStyle;
        }

        /// <summary>The pixel colour of the indicator at one position.</summary>
        internal Rgba32 IndicatorPixelAt(double value, double valueFraction, double positionFraction)
        {
            return PixelColor(IndicatorStyleAt(value, valueFraction, positionFraction), DefaultIndicator);
        }

        /// <summary>A style's foreground as an opaque pixel colour, or the fallback when it has none.</summary>
        internal static Rgba32 PixelColor(TextStyle style, Rgb24 fallback)
        {
            return (style.Foreground.HasValue ? style.Foreground.Value.Rgb : fallback).WithAlpha(255);
        }

        /// <summary>A text grid for this gauge, carrying its colour mode.</summary>
        internal TextGrid NewGrid(int width, int height)
        {
            return new TextGrid(width, height) {ColorMode = ColorMode};
        }

        /// <summary>The column a string should start at to be centred on a cell column, kept inside the grid.</summary>
        internal static int CenteredStart(double centerColumn, int length, int gridWidth)
        {
            var start = (int) Math.Round(centerColumn - (length - 1) / 2d, MidpointRounding.AwayFromZero);
            return Math.Clamp(start, 0, Math.Max(0, gridWidth - length));
        }

        /// <summary>A font scale suited to a picture dimension, so captions grow with the gauge.</summary>
        internal static int FontScale(double size, double perStep)
        {
            return Math.Max(1, (int) Math.Round(size / perStep, MidpointRounding.AwayFromZero));
        }
    }
}
