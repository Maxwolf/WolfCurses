using System;
using System.Linq;
using WolfCurses.Graphics;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     The arithmetic both gauge renderers share. Pinned on its own because a disagreement here would show up as
    ///     a text gauge and a pixel gauge reading different values from the same settings.
    /// </summary>
    public class GaugeGeometryTests
    {
        [Theory]
        [InlineData(50, 0.5)]
        [InlineData(0, 0)]
        [InlineData(100, 1)]
        [InlineData(-10, 0)]
        [InlineData(150, 1)]
        [InlineData(double.NaN, 0)]
        [InlineData(double.PositiveInfinity, 0)]
        [InlineData(double.NegativeInfinity, 0)]
        public void Fraction_ClampsAndParksNonReadingsAtZero(double value, double expected)
        {
            Assert.Equal(expected, GaugeGeometry.Fraction(value, 0, 100), 10);
        }

        [Fact]
        public void Fraction_DegenerateScaleIsZero()
        {
            Assert.Equal(0d, GaugeGeometry.Fraction(5, 5, 5));
        }

        [Fact]
        public void DialAngle_IsSymmetricAboutStraightUp()
        {
            Assert.Equal(-135d * Math.PI / 180d, GaugeGeometry.DialAngle(0, 270), 10);
            Assert.Equal(0d, GaugeGeometry.DialAngle(0.5, 270), 10);
            Assert.Equal(135d * Math.PI / 180d, GaugeGeometry.DialAngle(1, 270), 10);
        }

        [Theory]
        [InlineData(180, 0)]
        [InlineData(90, 0)]
        [InlineData(270, 0.70710678)]
        [InlineData(360, 1)]
        public void DepthBelowCenter_MatchesTheSweep(double sweep, double expected)
        {
            Assert.Equal(expected, GaugeGeometry.DepthBelowCenter(sweep), 6);
        }

        [Fact]
        public void Ticks_MajorsDivideTheScaleAndMinorsSitBetween()
        {
            var ticks = GaugeGeometry.Ticks(0, 100, 5, 4);

            Assert.Equal(26, ticks.Count);
            Assert.Equal(new[] {0d, 20, 40, 60, 80, 100}, ticks.Where(t => t.IsMajor).Select(t => Math.Round(t.Value, 9)));
            Assert.Equal(0d, ticks[0].Fraction);
            Assert.Equal(1d, ticks[^1].Fraction);
            Assert.True(ticks[^1].IsMajor);
        }

        [Fact]
        public void Ticks_NoMajorIntervalsMeansNoTicks()
        {
            Assert.Empty(GaugeGeometry.Ticks(0, 100, 0, 4));
        }

        [Fact]
        public void Ticks_NoMinorsLeavesOnlyMajors()
        {
            var ticks = GaugeGeometry.Ticks(-1, 1, 4, 0);

            Assert.Equal(5, ticks.Count);
            Assert.All(ticks, t => Assert.True(t.IsMajor));
        }

        [Fact]
        public void ZoneAt_LastAddedWinsWhereZonesOverlap()
        {
            var zones = new[]
            {
                new GaugeZone(50, 100, ConsoleColor.Yellow),
                new GaugeZone(90, 100, ConsoleColor.Red)
            };

            Assert.Equal((TextColor) ConsoleColor.Yellow, GaugeGeometry.ZoneAt(zones, 60).Value.Color);
            Assert.Equal((TextColor) ConsoleColor.Red, GaugeGeometry.ZoneAt(zones, 95).Value.Color);
            Assert.Null(GaugeGeometry.ZoneAt(zones, 10));
            Assert.Null(GaugeGeometry.ZoneAt(zones, double.NaN));
        }

        [Fact]
        public void GaugeZone_OrdersItsEnds()
        {
            var zone = new GaugeZone(80, 20, ConsoleColor.Green);

            Assert.Equal(20d, zone.From);
            Assert.Equal(80d, zone.To);
            Assert.True(zone.Contains(20));
            Assert.True(zone.Contains(80));
            Assert.False(zone.Contains(81));
        }
    }
}
