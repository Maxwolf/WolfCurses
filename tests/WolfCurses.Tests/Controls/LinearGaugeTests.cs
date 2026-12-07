using System;
using System.Linq;
using WolfCurses.Graphics;
using WolfCurses.Tests.Support;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>The straight gauge: eighth-block columns, pointers, scales and zones, upright and lying down.</summary>
    public class LinearGaugeTests
    {
        [Theory]
        [InlineData(0, '░')]
        [InlineData(1, '▁')]
        [InlineData(3, '▃')]
        [InlineData(7, '▇')]
        [InlineData(8, '█')]
        public void Vertical_ColumnMovesInEighths(double value, char expected)
        {
            var gauge = new LinearGauge
            {
                Length = 1, Maximum = 8, BarThickness = 1, MajorTicks = 1, ShowScale = false, ShowReadout = false
            };

            Assert.Equal("┤" + expected, gauge.Render(value));
        }

        [Fact]
        public void Horizontal_ColumnMovesInEighths()
        {
            var gauge = new LinearGauge
            {
                Orientation = GaugeOrientationEnum.Horizontal, Length = 8, Maximum = 64, ShowScale = false,
                ShowReadout = false
            };

            var lines = GaugeText.Lines(gauge.Render(21));

            Assert.Equal("██▋░░░░░", lines[0]);
            Assert.Equal("██▋░░░░░", lines[1]);
        }

        [Fact]
        public void Vertical_IsARectangleWithCaptionAndReadout()
        {
            var gauge = new LinearGauge {Label = "TEMP", Length = 6, Minimum = 40, Maximum = 130};
            foreach (var value in new[] {40, 85.5, 130, -1000, double.NaN})
            {
                var lines = GaugeText.Lines(gauge.Render(value));
                Assert.Equal(1 + 6 + 1, lines.Length);
                Assert.Single(lines.Select(AnsiText.VisibleLength).Distinct());
            }
        }

        [Fact]
        public void Vertical_ScaleNumbersSitAgainstTheirTicks()
        {
            var lines = GaugeText.Lines(new LinearGauge {Length = 5, MajorTicks = 4, ShowReadout = false}.Render(0));

            Assert.Equal("100┤", lines[0].Substring(0, 4));
            Assert.Equal(" 50┤", lines[2].Substring(0, 4));
            Assert.Equal("  0┤", lines[4].Substring(0, 4));
        }

        [Fact]
        public void Horizontal_IsARectangle()
        {
            var gauge = new LinearGauge {Orientation = GaugeOrientationEnum.Horizontal, Label = "FUEL", Length = 20};
            foreach (var value in new[] {0, 37.5, 100, double.PositiveInfinity})
            {
                var lines = GaugeText.Lines(gauge.Render(value));
                Assert.Equal(1 + 2 + 1 + 1, lines.Length);
                Assert.All(lines, line => Assert.Equal(20, AnsiText.VisibleLength(line)));
            }
        }

        [Fact]
        public void Horizontal_ScaleNumbersAreCentredUnderTheirTicks()
        {
            var lines = GaugeText.Lines(new LinearGauge
            {
                Orientation = GaugeOrientationEnum.Horizontal, Length = 21, MajorTicks = 2, ShowReadout = false
            }.Render(0));

            Assert.Equal("┬─────────┬─────────┬", lines[2]);
            Assert.Equal("0         50      100", lines[3]);
        }

        [Fact]
        public void Pointer_MarksTheValueInOneCell()
        {
            var horizontal = new LinearGauge
            {
                Orientation = GaugeOrientationEnum.Horizontal, Style = LinearGaugeStyleEnum.Pointer, Length = 11,
                ShowScale = false, ShowReadout = false
            };
            var vertical = new LinearGauge
            {
                Style = LinearGaugeStyleEnum.Pointer, Length = 11, ShowScale = false, ShowReadout = false
            };

            Assert.Equal(5, GaugeText.Lines(horizontal.Render(50))[0].IndexOf('▼'));
            Assert.Equal(1, GaugeText.Lines(vertical.Render(50))[5].IndexOf('◀'));
            Assert.Equal(1, GaugeText.Lines(vertical.Render(100))[0].IndexOf('◀'));
        }

        [Fact]
        public void Zones_ColourTheTicksTheyCover()
        {
            var gauge = new LinearGauge
            {
                ColorMode = AnsiColorModeEnum.TrueColor,
                Zones = {new GaugeZone(80, 100, new Rgb24(200, 0, 0))}
            };

            Assert.Contains(GaugeText.Open(new Rgb24(200, 0, 0)), gauge.Render(10));
        }

        [Fact]
        public void Spread_GradesTheColumnAlongItsLength()
        {
            var gauge = new LinearGauge
            {
                ColorMode = AnsiColorModeEnum.TrueColor,
                Ramp = ColorRamp.Smooth(new Rgb24(0, 0, 255), new Rgb24(255, 0, 0)),
                RampMode = ColorRampModeEnum.Spread,
                Length = 6,
                ShowScale = false,
                ShowReadout = false
            };

            Assert.True(AnsiRuns.Escapes(gauge.Render(100)).Distinct().Count() >= 6);
        }

        [Fact]
        public void Unstyled_EmitsNoEscapes()
        {
            var gauge = new LinearGauge {ColorMode = AnsiColorModeEnum.TrueColor, Label = "TEMP"};

            Assert.DoesNotContain('\x1b', gauge.Render(50));
            gauge.Orientation = GaugeOrientationEnum.Horizontal;
            Assert.DoesNotContain('\x1b', gauge.Render(50));
        }

        [Fact]
        public void Validation_RefusesEmptySizes()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LinearGauge {Length = 0}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LinearGauge {BarThickness = 0}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LinearGauge {Maximum = -1}.Render(1));
        }

        [Theory]
        [InlineData(GaugeOrientationEnum.Vertical, LinearGaugeStyleEnum.Column)]
        [InlineData(GaugeOrientationEnum.Vertical, LinearGaugeStyleEnum.Pointer)]
        [InlineData(GaugeOrientationEnum.Horizontal, LinearGaugeStyleEnum.Column)]
        [InlineData(GaugeOrientationEnum.Horizontal, LinearGaugeStyleEnum.Pointer)]
        public void RenderPixels_IndicatorGrowsOrMovesWithTheValue(GaugeOrientationEnum orientation,
            LinearGaugeStyleEnum style)
        {
            var indicator = new Rgb24(1, 200, 3);
            var gauge = new LinearGauge
            {
                Orientation = orientation, Style = style, IndicatorStyle = indicator, Label = "OIL",
                Zones = {new GaugeZone(90, 100, ConsoleColor.Red)}
            };
            var (width, height) = orientation == GaugeOrientationEnum.Vertical ? (80, 240) : (240, 80);

            var low = gauge.RenderPixels(10, width, height);
            var high = gauge.RenderPixels(85, width, height);

            Assert.True(Count(low, indicator) > 0);
            if (style == LinearGaugeStyleEnum.Column)
                Assert.True(Count(high, indicator) > Count(low, indicator));
            else
                Assert.NotEqual(low.Data, high.Data);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(4, 300)]
        [InlineData(300, 4)]
        public void RenderPixels_TinySizesDoNotThrow(int width, int height)
        {
            foreach (var orientation in new[] {GaugeOrientationEnum.Vertical, GaugeOrientationEnum.Horizontal})
            {
                var pixels = new LinearGauge {Orientation = orientation, Label = "T", FaceColor = new Rgb24(1, 1, 1)}
                    .RenderPixels(50, width, height);
                Assert.Equal(width, pixels.Width);
            }
        }

        private static int Count(PixelBuffer pixels, Rgb24 color)
        {
            var count = 0;
            for (var y = 0; y < pixels.Height; y++)
            for (var x = 0; x < pixels.Width; x++)
            {
                var p = pixels.GetPixel(x, y);
                if (p.A == 255 && p.R == color.R && p.G == color.G && p.B == color.B)
                    count++;
            }

            return count;
        }
    }
}
