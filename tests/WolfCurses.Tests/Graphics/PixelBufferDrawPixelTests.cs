using WolfCurses.Graphics;
using Xunit;

namespace WolfCurses.Tests.Graphics
{
    /// <summary>
    ///     <see cref="PixelBuffer.DrawPixel" />: the compositing, clipping single pixel the anti-aliased gauge
    ///     rasterizer is built on.
    /// </summary>
    public class PixelBufferDrawPixelTests
    {
        private static readonly Rgba32 _background = new(20, 40, 60, 255);

        [Fact]
        public void Composites_ExactlyAsDrawImageDoes()
        {
            var translucent = new Rgba32(255, 128, 0, 100);
            var viaPixel = new PixelBuffer(1, 1);
            viaPixel.Fill(_background);
            var viaImage = new PixelBuffer(1, 1);
            viaImage.Fill(_background);
            var stamp = new PixelBuffer(1, 1);
            stamp.Fill(translucent);

            viaPixel.DrawPixel(0, 0, translucent);
            viaImage.DrawImage(stamp, 0, 0);

            Assert.Equal(viaImage.GetPixel(0, 0), viaPixel.GetPixel(0, 0));
            Assert.NotEqual(translucent, viaPixel.GetPixel(0, 0));
        }

        [Fact]
        public void Opaque_Replaces()
        {
            var buffer = new PixelBuffer(2, 2);
            buffer.Fill(_background);

            buffer.DrawPixel(1, 1, new Rgba32(1, 2, 3, 255));

            Assert.Equal(new Rgba32(1, 2, 3, 255), buffer.GetPixel(1, 1));
            Assert.Equal(_background, buffer.GetPixel(0, 0));
        }

        [Fact]
        public void Transparent_ChangesNothing()
        {
            var buffer = new PixelBuffer(1, 1);
            buffer.Fill(_background);

            buffer.DrawPixel(0, 0, new Rgba32(255, 255, 255, 0));

            Assert.Equal(_background, buffer.GetPixel(0, 0));
        }

        [Theory]
        [InlineData(-1, 0)]
        [InlineData(0, -1)]
        [InlineData(3, 0)]
        [InlineData(0, 3)]
        [InlineData(int.MinValue, int.MaxValue)]
        public void OffTheImage_IsClippedNotThrown(int x, int y)
        {
            var buffer = new PixelBuffer(3, 3);

            buffer.DrawPixel(x, y, new Rgba32(255, 0, 0, 255));

            Assert.All(buffer.Data, b => Assert.Equal(0, b));
        }
    }
}
