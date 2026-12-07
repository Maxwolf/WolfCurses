using System;
using WolfCurses.Graphics;
using Xunit;

namespace WolfCurses.Tests.Graphics
{
    /// <summary>
    ///     The anti-aliased shape primitives under the pixel gauges: coverage from signed distance, clipping, and the
    ///     symmetry an exact distance function should have.
    /// </summary>
    public class GaugeRasterTests
    {
        private static readonly Rgba32 _white = new(255, 255, 255, 255);

        [Theory]
        [InlineData(-2, 1)]
        [InlineData(-0.5, 1)]
        [InlineData(0, 0.5)]
        [InlineData(0.25, 0.25)]
        [InlineData(0.5, 0)]
        [InlineData(3, 0)]
        public void Coverage_RampsAcrossOnePixelAtTheEdge(double distance, double expected)
        {
            Assert.Equal(expected, GaugeRaster.Coverage(distance), 10);
        }

        [Fact]
        public void Disc_IsSolidInsideSoftAtTheEdgeAndAbsentOutside()
        {
            var buffer = new PixelBuffer(40, 40);

            GaugeRaster.Disc(buffer, 20, 20, 10.3, _white);

            Assert.Equal(_white, buffer.GetPixel(19, 19));
            Assert.Equal(0, buffer.GetPixel(2, 2).A);

            // The pixel centred 10.5 out on the axis lies 0.2 past the edge.
            var edge = buffer.GetPixel(30, 19).A;
            Assert.InRange(edge, 1, 254);
        }

        [Fact]
        public void Disc_IsSymmetricAboutItsCentre()
        {
            var buffer = new PixelBuffer(41, 41);

            GaugeRaster.Disc(buffer, 20.5, 20.5, 13.7, _white);

            for (var y = 0; y < 41; y++)
            for (var x = 0; x < 41; x++)
            {
                Assert.Equal(buffer.GetPixel(x, y).A, buffer.GetPixel(40 - x, y).A);
                Assert.Equal(buffer.GetPixel(x, y).A, buffer.GetPixel(y, x).A);
            }
        }

        [Fact]
        public void Shapes_ClipRatherThanThrow()
        {
            var buffer = new PixelBuffer(10, 10);

            GaugeRaster.Disc(buffer, -50, -50, 60, _white);
            GaugeRaster.Disc(buffer, 1e6, 1e6, 5, _white);
            GaugeRaster.Capsule(buffer, -100, 5, 100, 5, 2, 2, _white);
            GaugeRaster.RoundRect(buffer, -5, -5, 30, 30, 4, _white);
            GaugeRaster.Triangle(buffer, -10, -10, 30, 0, 0, 30, _white);
            GaugeRaster.RingSector(buffer, 5, 5, 3, 40, 0, Math.PI, true, _ => _white);

            Assert.Equal(_white, buffer.GetPixel(5, 5));
        }

        [Fact]
        public void RingSector_CoversOnlyItsSweep()
        {
            var buffer = new PixelBuffer(60, 60);

            // A quarter ring from twelve o'clock to three o'clock.
            GaugeRaster.RingSector(buffer, 30, 30, 15, 25, 0, Math.PI / 2, false, _ => _white);

            Assert.Equal(_white, buffer.GetPixel(43, 15));   // up and to the right
            Assert.Equal(0, buffer.GetPixel(16, 15).A);      // up and to the left
            Assert.Equal(0, buffer.GetPixel(43, 44).A);      // down and to the right
            Assert.Equal(0, buffer.GetPixel(29, 29).A);      // the hole
        }

        [Fact]
        public void RingSector_ColoursByPositionAlongTheSweep()
        {
            var buffer = new PixelBuffer(60, 60);
            var start = new Rgba32(255, 0, 0, 255);
            var end = new Rgba32(0, 0, 255, 255);

            GaugeRaster.RingSector(buffer, 30, 30, 15, 25, -Math.PI / 2, Math.PI, false, t => t < 0.5 ? start : end);

            Assert.Equal(start, buffer.GetPixel(10, 25));
            Assert.Equal(end, buffer.GetPixel(49, 25));
        }

        [Fact]
        public void RingSector_RoundCapsReachPastTheSquareEnd()
        {
            var square = new PixelBuffer(60, 60);
            var round = new PixelBuffer(60, 60);

            GaugeRaster.RingSector(square, 30, 30, 15, 25, 0, Math.PI / 2, false, _ => _white);
            GaugeRaster.RingSector(round, 30, 30, 15, 25, 0, Math.PI / 2, true, _ => _white);

            // Just anticlockwise of twelve o'clock, inside the cap's half-disc.
            Assert.Equal(0, square.GetPixel(27, 9).A);
            Assert.Equal(_white, round.GetPixel(27, 9));
        }

        [Fact]
        public void RingSector_FullTurnIsAClosedRing()
        {
            var buffer = new PixelBuffer(60, 60);

            GaugeRaster.RingSector(buffer, 30, 30, 15, 25, 1.0, GaugeRaster.FullTurn, false, _ => _white);

            for (var i = 0; i < 16; i++)
            {
                var angle = i * GaugeRaster.FullTurn / 16;
                var (dx, dy) = GaugeRaster.Direction(angle);
                Assert.Equal(_white, buffer.GetPixel((int) (30 + dx * 20), (int) (30 + dy * 20)));
            }
        }

        [Fact]
        public void Capsule_IsMirrorSymmetricAboutItsAxis()
        {
            var buffer = new PixelBuffer(40, 21);

            GaugeRaster.Capsule(buffer, 5, 10.5, 35, 10.5, 4, 1, _white);

            for (var y = 0; y < 21; y++)
            for (var x = 0; x < 40; x++)
                Assert.Equal(buffer.GetPixel(x, y).A, buffer.GetPixel(x, 20 - y).A);
        }

        [Fact]
        public void Capsule_TapersFromBaseToTip()
        {
            var buffer = new PixelBuffer(40, 21);

            GaugeRaster.Capsule(buffer, 5, 10.5, 35, 10.5, 5, 1, _white);

            Assert.Equal(_white, buffer.GetPixel(8, 14));
            Assert.Equal(0, buffer.GetPixel(32, 14).A);
        }

        [Fact]
        public void Triangle_IsTheSameWhicheverWayRoundTheCornersAreGiven()
        {
            var clockwise = new PixelBuffer(30, 30);
            var anticlockwise = new PixelBuffer(30, 30);

            GaugeRaster.Triangle(clockwise, 3, 3, 27, 8, 10, 26, _white);
            GaugeRaster.Triangle(anticlockwise, 3, 3, 10, 26, 27, 8, _white);

            Assert.Equal(clockwise.Data, anticlockwise.Data);
            Assert.Equal(_white, clockwise.GetPixel(12, 12));
        }

        [Fact]
        public void Triangle_DegenerateDrawsNothing()
        {
            var buffer = new PixelBuffer(10, 10);

            GaugeRaster.Triangle(buffer, 1, 1, 5, 5, 9, 9, _white);

            Assert.All(buffer.Data, b => Assert.Equal(0, b));
        }

        [Fact]
        public void Mix_And_Fade()
        {
            Assert.Equal(new Rgba32(128, 128, 128, 255),
                GaugeRaster.Mix(new Rgba32(0, 0, 0, 255), new Rgba32(255, 255, 255, 10), 0.5));
            Assert.Equal(new Rgba32(1, 2, 3, 51), GaugeRaster.Fade(new Rgba32(1, 2, 3, 255), 0.2));
        }
    }
}
