using System;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>The VU-style peak tracker: jump up, hold, fall.</summary>
    public class PeakHoldTests
    {
        private static PeakHold Peak()
        {
            return new PeakHold {HoldTime = TimeSpan.FromSeconds(1), FallPerSecond = 10};
        }

        [Fact]
        public void StartsWithNoPeak()
        {
            Assert.True(double.IsNaN(new PeakHold().Value));
        }

        [Fact]
        public void JumpsToANewHighAndHoldsIt()
        {
            var peak = Peak();

            Assert.Equal(5d, peak.Update(5, TimeSpan.Zero));
            Assert.Equal(5d, peak.Update(3, TimeSpan.FromSeconds(0.5)));
            Assert.Equal(5d, peak.Update(3, TimeSpan.FromSeconds(0.5)));
        }

        [Fact]
        public void FallsOnlyByTheTimeBeyondTheHold()
        {
            var peak = Peak();
            peak.Update(5, TimeSpan.Zero);
            peak.Update(0, TimeSpan.FromSeconds(0.8));

            // 0.3 seconds more takes it 0.1 seconds past the hold: one unit down at ten a second.
            Assert.Equal(4d, peak.Update(0, TimeSpan.FromSeconds(0.3)), 9);
            Assert.Equal(2d, peak.Update(0, TimeSpan.FromSeconds(0.2)), 9);
        }

        [Fact]
        public void NeverFallsBelowTheCurrentReading()
        {
            var peak = Peak();
            peak.Update(5, TimeSpan.Zero);

            Assert.Equal(4.5d, peak.Update(4.5, TimeSpan.FromSeconds(10)));
        }

        [Fact]
        public void ANewHighRestartsTheHold()
        {
            var peak = Peak();
            peak.Update(5, TimeSpan.Zero);
            peak.Update(0, TimeSpan.FromSeconds(0.9));
            peak.Update(6, TimeSpan.FromSeconds(0.1));

            Assert.Equal(6d, peak.Update(0, TimeSpan.FromSeconds(0.9)));
        }

        [Fact]
        public void NonReadingsOnlyLetTimePass()
        {
            var peak = Peak();

            Assert.True(double.IsNaN(peak.Update(double.NaN, TimeSpan.FromSeconds(1))));
            peak.Update(5, TimeSpan.Zero);
            Assert.Equal(5d, peak.Update(double.PositiveInfinity, TimeSpan.FromSeconds(0.5)));
            Assert.Equal(4d, peak.Update(double.NaN, TimeSpan.FromSeconds(0.6)), 9);
        }

        [Fact]
        public void ResetForgetsThePeak()
        {
            var peak = Peak();
            peak.Update(5, TimeSpan.Zero);

            peak.Reset();

            Assert.True(double.IsNaN(peak.Value));
            Assert.Equal(1d, peak.Update(1, TimeSpan.Zero));
        }
    }
}
