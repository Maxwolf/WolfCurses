using System;
using System.Linq;
using WolfCurses.Graphics;
using WolfCurses.Tests.Support;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     The round needle gauge, text and pixels. The geometry assertions use a bare 21x11 dial (no ticks, no
    ///     numbers, no readout), where the hub works out to cell column 10, row 6 and the needle's path is easy to
    ///     predict cell by cell.
    /// </summary>
    public class DialGaugeTests
    {
        private static readonly double[] _values =
            {0, 50, 100, -1e9, 1e9, double.NaN, double.PositiveInfinity, double.NegativeInfinity};

        private static DialGauge Bare()
        {
            return new DialGauge
            {
                MajorTicks = 0,
                ShowScale = false,
                ShowReadout = false,
                ColorMode = AnsiColorModeEnum.TrueColor
            };
        }

        [Fact]
        public void Render_IsAlwaysTheRequestedRectangle()
        {
            var gauge = new DialGauge {Label = "km/h", Zones = {new GaugeZone(80, 100, ConsoleColor.Red)}};
            foreach (var value in _values)
            {
                var lines = GaugeText.Lines(gauge.Render(value));
                Assert.Equal(gauge.Rows, lines.Length);
                Assert.All(lines, line => Assert.Equal(gauge.Columns, AnsiText.VisibleLength(line)));
            }
        }

        [Theory]
        [InlineData(9, 5)]
        [InlineData(1, 1)]
        [InlineData(40, 20)]
        public void Render_HoldsItsShapeAtOtherSizes(int columns, int rows)
        {
            var gauge = new DialGauge {Columns = columns, Rows = rows, Label = "RPM", SweepDegrees = 180};
            var lines = GaugeText.Lines(gauge.Render(42));

            Assert.Equal(rows, lines.Length);
            Assert.All(lines, line => Assert.Equal(columns, AnsiText.VisibleLength(line)));
        }

        [Fact]
        public void Render_UnstyledEmitsNoEscapesEvenInTrueColor()
        {
            var gauge = new DialGauge {ColorMode = AnsiColorModeEnum.TrueColor, Label = "x"};

            Assert.DoesNotContain('\x1b', gauge.Render(63));
        }

        [Fact]
        public void Render_ColorModeNoneEmitsNoEscapesHoweverStyled()
        {
            var gauge = new DialGauge
            {
                ColorMode = AnsiColorModeEnum.None,
                IndicatorStyle = ConsoleColor.Red,
                TickStyle = ConsoleColor.White,
                TrackStyle = ConsoleColor.DarkGray,
                ScaleStyle = ConsoleColor.Cyan,
                ReadoutStyle = ConsoleColor.Yellow,
                LabelStyle = ConsoleColor.Gray,
                Ramp = ColorRamp.Traffic,
                Label = "x",
                Zones = {new GaugeZone(80, 100, ConsoleColor.Red)}
            };

            Assert.DoesNotContain('\x1b', gauge.Render(90));
        }

        [Fact]
        public void Render_NeedlePointsStraightUpAtMidScale()
        {
            var middle = GaugeText.PlainLines(Bare().Render(50));
            var bottom = GaugeText.PlainLines(Bare().Render(0));

            Assert.True(GaugeText.HasDots(middle, 10, 3));
            Assert.False(GaugeText.HasDots(bottom, 10, 3));
        }

        [Fact]
        public void Render_NeedleRestsBottomLeftAtMinimumAndBottomRightAtMaximum()
        {
            var minimum = GaugeText.PlainLines(Bare().Render(0));
            var maximum = GaugeText.PlainLines(Bare().Render(100));

            Assert.True(GaugeText.HasDots(minimum, 7, 7));
            Assert.False(GaugeText.HasDots(minimum, 13, 7));
            Assert.True(GaugeText.HasDots(maximum, 13, 7));
            Assert.False(GaugeText.HasDots(maximum, 7, 7));
        }

        [Fact]
        public void Render_OutOfRangePegsTheNeedleButReadsTrue()
        {
            var gauge = Bare();
            gauge.ShowReadout = true;

            var pegged = gauge.Render(150);
            var lines = GaugeText.PlainLines(pegged);

            Assert.True(GaugeText.HasDots(lines, 13, 7));
            Assert.Contains("150", pegged);
        }

        [Fact]
        public void Render_NoReadingParksAtMinimumAndShowsDashes()
        {
            var gauge = Bare();
            gauge.ShowReadout = true;

            var rendered = gauge.Render(double.NaN);

            Assert.True(GaugeText.HasDots(GaugeText.PlainLines(rendered), 7, 7));
            Assert.Contains("--", rendered);
        }

        [Fact]
        public void Render_ReadoutUsesTheValueFormatInvariantly()
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                // A comma-decimal culture built by hand rather than looked up by name ("de-DE"), because looking a
                // culture up needs ICU, and CI also runs in .NET's invariant globalization mode, which has none.
                var commaDecimal = (System.Globalization.CultureInfo) System.Globalization.CultureInfo.InvariantCulture.Clone();
                commaDecimal.NumberFormat.NumberDecimalSeparator = ",";
                commaDecimal.NumberFormat.NumberGroupSeparator = ".";
                System.Globalization.CultureInfo.CurrentCulture = commaDecimal;
                var gauge = new DialGauge {Maximum = 8, ValueFormat = "0.0"};
                Assert.Contains("5.3", gauge.Render(5.25));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previous;
            }
        }

        [Fact]
        public void Render_ScaleNumberUnderTheNeedleIsHiddenWhole()
        {
            var gauge = new DialGauge {MajorTicks = 2, ShowReadout = false, ColorMode = AnsiColorModeEnum.None};

            Assert.Contains("50", gauge.Render(0));
            Assert.DoesNotContain("50", gauge.Render(50));
        }

        [Fact]
        public void Render_NeedleWearsTheIndicatorStyle()
        {
            var gauge = Bare();
            gauge.IndicatorStyle = new Rgb24(1, 2, 3);

            Assert.Contains(GaugeText.Open(new Rgb24(1, 2, 3)), gauge.Render(50));
        }

        [Fact]
        public void Render_NeedleInAZoneTakesTheZoneColor()
        {
            var gauge = Bare();
            gauge.Zones.Add(new GaugeZone(80, 100, new Rgb24(200, 0, 0)));

            var low = gauge.Render(20);
            var high = gauge.Render(95);

            // The zone band itself is drawn either way; what changes is the needle, so count the cells wearing it.
            Assert.True(CountOpens(high, GaugeText.Open(new Rgb24(200, 0, 0))) >
                        CountOpens(low, GaugeText.Open(new Rgb24(200, 0, 0))));
        }

        [Fact]
        public void Render_RampBeatsZones()
        {
            var gauge = Bare();
            gauge.Zones.Add(new GaugeZone(0, 100, new Rgb24(200, 0, 0)));
            gauge.Ramp = ColorRamp.Smooth(new Rgb24(0, 0, 255), new Rgb24(0, 0, 255));

            Assert.Contains(GaugeText.Open(new Rgb24(0, 0, 255)), gauge.Render(50));
        }

        [Fact]
        public void Validation_RefusesAnInvertedScale()
        {
            var gauge = new DialGauge {Minimum = 10, Maximum = 5};

            Assert.Throws<ArgumentOutOfRangeException>(() => gauge.Render(7));
            Assert.Throws<ArgumentOutOfRangeException>(() => gauge.RenderPixels(7, 10, 10));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-10)]
        [InlineData(361)]
        [InlineData(double.NaN)]
        public void Validation_RefusesAnImpossibleSweep(double sweep)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialGauge {SweepDegrees = sweep}.Render(1));
        }

        [Fact]
        public void Validation_RefusesNonFiniteBoundsAndEmptySizes()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialGauge {Minimum = double.NaN}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialGauge {Maximum = double.PositiveInfinity}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialGauge {Columns = 0}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DialGauge().RenderPixels(1, 0, 10));
        }

        [Fact]
        public void Validation_DegenerateScaleRendersAtMinimum()
        {
            var gauge = Bare();
            gauge.Minimum = gauge.Maximum = 5;

            Assert.True(GaugeText.HasDots(GaugeText.PlainLines(gauge.Render(5)), 7, 7));
        }

        [Fact]
        public void RenderPixels_HasTheRequestedSize()
        {
            var pixels = new DialGauge().RenderPixels(30, 123, 77);

            Assert.Equal(123, pixels.Width);
            Assert.Equal(77, pixels.Height);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(2, 3)]
        [InlineData(5, 400)]
        public void RenderPixels_TinySizesDoNotThrow(int width, int height)
        {
            var gauge = new DialGauge {Label = "RPM", FaceColor = new Rgb24(1, 1, 1), BezelColor = new Rgb24(2, 2, 2)};

            var pixels = gauge.RenderPixels(50, width, height);

            Assert.Equal(width, pixels.Width);
        }

        [Fact]
        public void RenderPixels_NeedlePointsStraightUpAtMidScale()
        {
            // A 200 pixel dial with no bezel has its hub at (100, 100) and a radius of 94.
            var gauge = new DialGauge();

            Assert.Equal(new Rgba32(255, 72, 48, 255), gauge.RenderPixels(50, 200, 200).GetPixel(99, 53));
            Assert.Equal(0, gauge.RenderPixels(0, 200, 200).GetPixel(99, 53).A);
        }

        [Fact]
        public void RenderPixels_ZonesArePaintedOnTheScale()
        {
            var gauge = new DialGauge {Zones = {new GaugeZone(80, 100, ConsoleColor.Red)}};

            // 90% of the sweep is 108 degrees clockwise from straight up; 84.75 pixels out sits inside the band.
            Assert.Equal(new Rgba32(255, 0, 0, 255), gauge.RenderPixels(0, 200, 200).GetPixel(180, 126));
        }

        [Fact]
        public void RenderPixels_EdgesAreAntiAliased()
        {
            var pixels = new DialGauge {ShowScale = false, ShowReadout = false}.RenderPixels(37, 160, 160);

            var partial = 0;
            for (var y = 0; y < pixels.Height; y++)
            for (var x = 0; x < pixels.Width; x++)
            {
                var a = pixels.GetPixel(x, y).A;
                if (a > 0 && a < 255)
                    partial++;
            }

            Assert.True(partial > 50, $"only {partial} partially covered pixels");
        }

        [Fact]
        public void RenderPixels_IsDeterministic()
        {
            var gauge = new DialGauge {Label = "km/h", FaceColor = new Rgb24(10, 10, 10), BezelColor = new Rgb24(90, 90, 90)};

            Assert.Equal(gauge.RenderPixels(64.2, 180, 150).Data, gauge.RenderPixels(64.2, 180, 150).Data);
        }

        [Fact]
        public void RenderPixels_NamedColorStylesUseTheirStandardShade()
        {
            var gauge = new DialGauge {IndicatorStyle = ConsoleColor.Blue};

            Assert.Equal(new Rgba32(0, 0, 255, 255), gauge.RenderPixels(50, 200, 200).GetPixel(99, 53));
        }

        [Fact]
        public void RenderImage_ProducesTerminalOutput()
        {
            var image = new DialGauge().RenderImage(40, 60, 60,
                new AnsiImageOptions {MaxColumns = 20, MaxRows = 10, ColorMode = AnsiColorModeEnum.TrueColor},
                new HalfBlockImageRenderer());

            Assert.False(string.IsNullOrEmpty(image));
        }

        private static int CountOpens(string rendered, string open)
        {
            var count = 0;
            for (var i = rendered.IndexOf(open, StringComparison.Ordinal);
                 i >= 0;
                 i = rendered.IndexOf(open, i + open.Length, StringComparison.Ordinal))
                count++;

            return count;
        }
    }
}
