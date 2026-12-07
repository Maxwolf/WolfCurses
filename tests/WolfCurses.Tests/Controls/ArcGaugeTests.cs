using System;
using System.Linq;
using WolfCurses.Graphics;
using WolfCurses.Tests.Support;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>The ring meter: its band fills with the value, and its colour follows the ramp mode.</summary>
    public class ArcGaugeTests
    {
        [Fact]
        public void Render_IsAlwaysTheRequestedRectangle()
        {
            var gauge = new ArcGauge {Label = "BOOST"};
            foreach (var value in new[] {0, 33, 100, 1e6, double.NaN})
            {
                var lines = GaugeText.Lines(gauge.Render(value));
                Assert.Equal(gauge.Rows, lines.Length);
                Assert.All(lines, line => Assert.Equal(gauge.Columns, AnsiText.VisibleLength(line)));
            }
        }

        [Fact]
        public void Render_BandGrowsWithTheValue()
        {
            var gauge = new ArcGauge {ShowReadout = false, ShowScale = false};

            var empty = GaugeText.DotCount(gauge.Render(0));
            var half = GaugeText.DotCount(gauge.Render(50));
            var full = GaugeText.DotCount(gauge.Render(100));

            Assert.True(empty < half, $"{empty} !< {half}");
            Assert.True(half < full, $"{half} !< {full}");
        }

        [Fact]
        public void Render_NoReadingDrawsAnEmptyBand()
        {
            var gauge = new ArcGauge {ShowReadout = false, ShowScale = false};

            Assert.Equal(GaugeText.DotCount(gauge.Render(0)), GaugeText.DotCount(gauge.Render(double.NaN)));
        }

        [Fact]
        public void Render_FullRingHasNoEndNumbers()
        {
            var gauge = new ArcGauge {SweepDegrees = 360, ShowReadout = false, Minimum = 7, Maximum = 9};

            var rendered = gauge.Render(8);

            Assert.DoesNotContain("7", rendered);
            Assert.DoesNotContain("9", rendered);
        }

        [Fact]
        public void Render_OpenArcLabelsItsEnds()
        {
            var rendered = new ArcGauge {ShowReadout = false, Minimum = 7, Maximum = 9}.Render(8);

            Assert.Contains("7", rendered);
            Assert.Contains("9", rendered);
        }

        [Fact]
        public void Render_UnstyledEmitsNoEscapes()
        {
            Assert.DoesNotContain('\x1b', new ArcGauge {ColorMode = AnsiColorModeEnum.TrueColor}.Render(50));
        }

        [Fact]
        public void Render_ColorModeNoneEmitsNoEscapesHoweverStyled()
        {
            var gauge = new ArcGauge
            {
                ColorMode = AnsiColorModeEnum.None,
                Ramp = ColorRamp.Rainbow,
                RampMode = ColorRampModeEnum.Spread,
                TrackStyle = ConsoleColor.DarkGray,
                ReadoutStyle = ConsoleColor.White
            };

            Assert.DoesNotContain('\x1b', gauge.Render(80));
        }

        [Fact]
        public void Render_SpreadGradesTheBandAndLevelPaintsItOneColor()
        {
            var ramp = ColorRamp.Smooth(new Rgb24(0, 0, 255), new Rgb24(255, 0, 0));
            var spread = new ArcGauge
            {
                ColorMode = AnsiColorModeEnum.TrueColor, Ramp = ramp, RampMode = ColorRampModeEnum.Spread,
                ShowReadout = false, ShowScale = false
            };
            var level = new ArcGauge
            {
                ColorMode = AnsiColorModeEnum.TrueColor, Ramp = ramp, RampMode = ColorRampModeEnum.Level,
                ShowReadout = false, ShowScale = false
            };

            Assert.True(AnsiRuns.Escapes(spread.Render(100)).Distinct().Count() > 4);
            var levelEscapes = AnsiRuns.Escapes(level.Render(100)).Distinct().ToList();
            Assert.Equal(2, levelEscapes.Count);
            Assert.Contains(GaugeText.Open(new Rgb24(255, 0, 0)), levelEscapes);
            Assert.Contains(TextStyle.ResetSequence, levelEscapes);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1.5)]
        [InlineData(double.NaN)]
        public void Validation_RefusesAnImpossibleThickness(double thickness)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ArcGauge {Thickness = thickness}.Render(1));
        }

        [Fact]
        public void RenderPixels_BandGrowsWithTheValue()
        {
            var indicator = new Rgb24(1, 200, 3);
            var gauge = new ArcGauge {IndicatorStyle = indicator, ShowReadout = false, ShowScale = false};

            var empty = Count(gauge.RenderPixels(0, 160, 160), indicator);
            var half = Count(gauge.RenderPixels(50, 160, 160), indicator);
            var full = Count(gauge.RenderPixels(100, 160, 160), indicator);

            Assert.Equal(0, empty);
            Assert.True(half > 100);
            Assert.True(full > half * 1.5);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(3, 2)]
        [InlineData(300, 4)]
        public void RenderPixels_TinySizesDoNotThrow(int width, int height)
        {
            var pixels = new ArcGauge {Label = "X", FaceColor = new Rgb24(1, 1, 1)}.RenderPixels(50, width, height);

            Assert.Equal(height, pixels.Height);
        }

        [Fact]
        public void RenderPixels_IsDeterministic()
        {
            var gauge = new ArcGauge {Ramp = ColorRamp.Traffic, RampMode = ColorRampModeEnum.Spread, Label = "BOOST"};

            Assert.Equal(gauge.RenderPixels(61, 140, 120).Data, gauge.RenderPixels(61, 140, 120).Data);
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
