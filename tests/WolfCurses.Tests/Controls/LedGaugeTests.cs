using System;
using WolfCurses.Graphics;
using WolfCurses.Tests.Support;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>The segmented light bar: how many segments a value lights, the peak marker, and per-segment colour.</summary>
    public class LedGaugeTests
    {
        private static LedGauge Plain(int count = 10)
        {
            return new LedGauge {SegmentCount = count, SegmentWidth = 1, SegmentGap = 0, ShowReadout = false};
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(50, 6)]
        [InlineData(100, 12)]
        [InlineData(4.1, 0)]
        [InlineData(4.2, 1)]
        [InlineData(250, 12)]
        [InlineData(double.NaN, 0)]
        public void LitCount_LightsASegmentOnceTheValueReachesHalfItsShare(double value, int expected)
        {
            Assert.Equal(expected, new LedGauge().LitCount(value));
        }

        [Fact]
        public void Render_LightsFromTheLowEnd()
        {
            Assert.Equal("███░░░░░░░", Plain().Render(30));
        }

        [Fact]
        public void Render_PeakKeepsItsSegmentLit()
        {
            Assert.Equal("███░░░░█░░", Plain().Render(30, 80));
            Assert.Equal("███░░░░░░░", Plain().Render(30, double.NaN));
            Assert.Equal("███░░░░░░░", Plain().Render(30, null));
        }

        [Fact]
        public void Render_HorizontalSpacesSegmentsAndAppendsTheReadout()
        {
            var gauge = new LedGauge {SegmentCount = 3, Label = "VU"};

            Assert.Equal("VU ██ ██ ░░  67", gauge.Render(67));
        }

        [Fact]
        public void Render_VerticalLightsFromTheBottom()
        {
            var gauge = Plain(4);
            gauge.Orientation = GaugeOrientationEnum.Vertical;
            gauge.SegmentWidth = 2;

            Assert.Equal(new[] {"░░", "░░", "██", "██"}, GaugeText.Lines(gauge.Render(50)));
        }

        [Fact]
        public void Render_VerticalIsARectangleWithCaptionAndReadout()
        {
            var gauge = new LedGauge {Orientation = GaugeOrientationEnum.Vertical, SegmentCount = 5, Label = "LEFT"};
            var lines = GaugeText.Lines(gauge.Render(40));

            Assert.Equal(7, lines.Length);
            Assert.All(lines, line => Assert.Equal(4, AnsiText.VisibleLength(line)));
        }

        [Fact]
        public void Spread_EachSegmentWearsItsOwnZone()
        {
            var green = new Rgb24(0, 200, 0);
            var red = new Rgb24(200, 0, 0);
            var gauge = Plain();
            gauge.ColorMode = AnsiColorModeEnum.TrueColor;
            gauge.Zones.Add(new GaugeZone(0, 50, green));
            gauge.Zones.Add(new GaugeZone(50, 100, red));

            var low = gauge.Render(40);
            var high = gauge.Render(100);

            Assert.Contains(GaugeText.Open(green), low);
            Assert.DoesNotContain(GaugeText.Open(red), low);
            Assert.Contains(GaugeText.Open(green), high);
            Assert.Contains(GaugeText.Open(red), high);
        }

        [Fact]
        public void Level_LightsTheWholeBarInTheColourOfTheReading()
        {
            var green = new Rgb24(0, 200, 0);
            var red = new Rgb24(200, 0, 0);
            var gauge = Plain();
            gauge.ColorMode = AnsiColorModeEnum.TrueColor;
            gauge.RampMode = ColorRampModeEnum.Level;
            gauge.Zones.Add(new GaugeZone(0, 50, green));
            gauge.Zones.Add(new GaugeZone(50, 100, red));

            var high = gauge.Render(100);

            Assert.DoesNotContain(GaugeText.Open(green), high);
            Assert.Contains(GaugeText.Open(red), high);
        }

        [Fact]
        public void Unstyled_EmitsNoEscapes()
        {
            Assert.DoesNotContain('\x1b', new LedGauge {ColorMode = AnsiColorModeEnum.TrueColor}.Render(50, 90));
        }

        [Fact]
        public void Validation_RefusesImpossibleSegments()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LedGauge {SegmentCount = 0}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LedGauge {SegmentWidth = 0}.Render(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LedGauge {SegmentGap = -1}.Render(1));
        }

        [Fact]
        public void RenderPixels_LitSegmentsShineAndUnlitOnesShowADimLens()
        {
            var gauge = new LedGauge {SegmentCount = 4, ShowReadout = false, IndicatorStyle = new Rgb24(0, 255, 0)};

            var pixels = gauge.RenderPixels(50, 200, 40);
            var lit = pixels.GetPixel(26, 28);
            var unlit = pixels.GetPixel(173, 28);

            Assert.Equal(new Rgba32(0, 255, 0, 255), lit);
            Assert.Equal(255, unlit.A);
            Assert.True(unlit.G < 100 && unlit.G > unlit.R, $"unlit lens was {unlit.R},{unlit.G},{unlit.B}");
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(3, 50)]
        [InlineData(500, 3)]
        public void RenderPixels_TinySizesDoNotThrow(int width, int height)
        {
            foreach (var orientation in new[] {GaugeOrientationEnum.Vertical, GaugeOrientationEnum.Horizontal})
            {
                var pixels = new LedGauge {Orientation = orientation, Label = "VU", FaceColor = new Rgb24(1, 1, 1)}
                    .RenderPixels(50, 70, width, height);
                Assert.Equal(width, pixels.Width);
            }
        }
    }
}
