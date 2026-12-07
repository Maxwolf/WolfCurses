// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Linq;
using WolfCurses.Graphics;
using WolfCurses.Tests.Support;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     The corners an adversarial review found: readouts wider than their slot, zones with an infinite end, scale
    ///     numbers landing on each other or on the caption, scales with absurd tick counts, and rounding at zero.
    ///     Each test reproduces one finding with the input that exposed it.
    /// </summary>
    public class GaugeEdgeCaseTests
    {
        private static readonly Rgb24 _red = new Rgb24(255, 0, 0);

        [Fact]
        public void ReadoutWidth_AllowsForOptionalDecimalsInsideTheScale()
        {
            // The ends of the scale print as "0" and "1.5", but 1.25 prints as four characters.
            var gauge = new LedGauge
            {
                Orientation = GaugeOrientationEnum.Vertical, Maximum = 1.5, ValueFormat = "0.##", SegmentCount = 3
            };

            Assert.Contains(GaugeText.PlainLines(gauge.Render(1.25)), line => line.Contains("1.25", StringComparison.Ordinal));
        }

        [Fact]
        public void ATooWideReadoutIsMarkedRatherThanClipped()
        {
            // Clipped, 1234567 read as 234567 or 123: a different number, and a believable one.
            var vertical = GaugeText.PlainLines(new LinearGauge().Render(1234567));
            Assert.DoesNotContain(vertical, line => line.Contains("234567", StringComparison.Ordinal));
            Assert.Contains("###", vertical.Last(), StringComparison.Ordinal);

            var led = GaugeText.PlainLines(new LedGauge {Orientation = GaugeOrientationEnum.Vertical}.Render(1234567));
            Assert.DoesNotContain(led, line => line.Contains("123", StringComparison.Ordinal));

            var narrow = GaugeText.PlainLines(new LinearGauge {Orientation = GaugeOrientationEnum.Horizontal, Length = 2}
                .Render(100));
            Assert.Equal("##", narrow[0]);
        }

        [Fact]
        public void AHorizontalLinearCaptionIsNotDrawnIntoALongReadout()
        {
            var gauge = new LinearGauge {Orientation = GaugeOrientationEnum.Horizontal, Length = 10, Label = "FUEL"};

            var header = GaugeText.PlainLines(gauge.Render(1234567))[0];

            Assert.Equal("   1234567", header);
        }

        [Fact]
        public void DialScaleNumbersStayOffAReadoutWiderThanUsual()
        {
            var gauge = new DialGauge {ValueFormat = "0.0"};

            var line = GaugeText.PlainLines(gauge.Render(-123456789.5))
                .Single(l => l.Contains("-123456789.5", StringComparison.Ordinal));
            var after = line.IndexOf("-123456789.5", StringComparison.Ordinal) + "-123456789.5".Length;

            Assert.True(after >= line.Length || !char.IsDigit(line[after]), line);
        }

        [Fact]
        public void AZoneRunningToInfinityPaintsToTheEndOfTheScale()
        {
            static DialGauge Dial(double to) => new() {Zones = {new GaugeZone(80, to, _red)}};
            static LinearGauge Linear(double to) => new() {Zones = {new GaugeZone(80, to, _red)}};

            Assert.Equal(Dial(100).Render(90), Dial(double.PositiveInfinity).Render(90));
            Assert.Equal(Dial(100).RenderPixels(90, 120, 120).Data,
                Dial(double.PositiveInfinity).RenderPixels(90, 120, 120).Data);
            Assert.Equal(Linear(100).RenderPixels(90, 60, 160).Data,
                Linear(double.PositiveInfinity).RenderPixels(90, 60, 160).Data);
        }

        [Fact]
        public void AZoneWithANaNBoundPaintsNothing()
        {
            var plain = new DialGauge();
            var nan = new DialGauge {Zones = {new GaugeZone(double.NaN, 50, _red)}};

            Assert.Equal(plain.RenderPixels(20, 120, 120).Data, nan.RenderPixels(20, 120, 120).Data);
        }

        [Fact]
        public void AFullTurnDialDoesNotPrintBothEndsOfTheScaleOnTopOfEachOther()
        {
            // The ends of a full-turn scale meet at six o'clock. Where both used to be printed over each other, now
            // only the minimum is; so the bottom of the dial must look exactly as if the maximum printed the same
            // text as the minimum. The needle points up, out of the way.
            var numbered = new DialGauge {SweepDegrees = 360, Minimum = 20, Maximum = 180, ShowReadout = false};
            var allTwenty = new DialGauge
            {
                SweepDegrees = 360, Minimum = 20, Maximum = 180, ShowReadout = false, ScaleFormat = "'20'"
            };

            var a = numbered.RenderPixels(100, 240, 240);
            var b = allTwenty.RenderPixels(100, 240, 240);

            for (var y = 175; y < 240; y++)
            for (var x = 0; x < 240; x++)
                Assert.Equal(b.GetPixel(x, y), a.GetPixel(x, y));
        }

        [Fact]
        public void ArcScaleNumbersAreNotWrittenOverTheCaption()
        {
            var longCaption = new ArcGauge {SweepDegrees = 180, Label = "BOOSTLONGER"};
            Assert.Contains(GaugeText.PlainLines(longCaption.Render(60)),
                line => line.Contains("BOOSTLONGER", StringComparison.Ordinal));

            var wideScale = new ArcGauge {SweepDegrees = 180, Label = "BOOST", Maximum = 1000, ScaleFormat = "0.0"};
            Assert.Contains(GaugeText.PlainLines(wideScale.Render(60)),
                line => line.Contains("BOOST", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData(65536, 65535)]
        [InlineData(50000, 50000)]
        [InlineData(10, 100000)]
        [InlineData(20000, 0)]
        public void AnAbsurdTickCountIsCappedNotWrapped(int majors, int minors)
        {
            var ticks = GaugeGeometry.Ticks(0, 100, majors, minors);

            Assert.InRange(ticks.Count, 2, GaugeGeometry.MaxTicks + 1);
            Assert.All(ticks, tick => Assert.InRange(tick.Fraction, 0d, 1d));
            Assert.Equal(0d, ticks[0].Value);
            Assert.Equal(100d, ticks[^1].Value);
        }

        [Fact]
        public void TickValuesAreExactAtTheEndsAndNeverNegativeZero()
        {
            var ticks = GaugeGeometry.Ticks(-0.3, 0.6, 3, 0);

            Assert.Equal(0.6, ticks[^1].Value);
            Assert.Equal("0", new DialGauge().ScaleText(ticks[1].Value));
        }

        [Fact]
        public void AScaleAsWideAsDoubleAllowsStillPlacesValues()
        {
            Assert.Equal(0.5, GaugeGeometry.Fraction(0, -1.7e308, 1.7e308), 9);
            Assert.All(GaugeGeometry.Ticks(-1.7e308, 1.7e308, 4, 0), tick => Assert.True(double.IsFinite(tick.Value)));
        }

        [Fact]
        public void PeakHoldSurvivesAnEnormousStep()
        {
            var peak = new PeakHold();
            peak.Update(50, TimeSpan.Zero);

            peak.Update(10, TimeSpan.MaxValue);
            peak.Update(10, TimeSpan.MaxValue);

            Assert.Equal(10, peak.Value);
        }

        [Fact]
        public void PeakHoldWithANaNFallRateHoldsInsteadOfBecomingNaN()
        {
            var peak = new PeakHold {FallPerSecond = double.NaN, HoldTime = TimeSpan.Zero};
            peak.Update(50, TimeSpan.Zero);

            peak.Update(10, TimeSpan.FromSeconds(1));

            Assert.Equal(50, peak.Value);
        }
    }
}
