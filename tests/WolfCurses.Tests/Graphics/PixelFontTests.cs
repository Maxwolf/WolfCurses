using System.Linq;
using WolfCurses.Graphics;
using Xunit;

namespace WolfCurses.Tests.Graphics
{
    /// <summary>The 3x5 bitmap font and the seven-segment numerals drawn into gauge faces.</summary>
    public class PixelFontTests
    {
        [Fact]
        public void Supports_DigitsLettersAndTheAdvertisedSymbols()
        {
            foreach (var c in "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ.-/%:+ ")
                Assert.True(PixelFont.Supports(c), $"'{c}' should be supported");
        }

        [Fact]
        public void EverySupportedGlyphButSpaceHasInk()
        {
            foreach (var c in PixelFont.Supported.Where(c => c != ' '))
                Assert.NotEqual(0, PixelFont.Glyph(c));
        }

        [Fact]
        public void EveryGlyphIsDistinct()
        {
            var glyphs = PixelFont.Supported.Select(PixelFont.Glyph).ToList();

            Assert.Equal(glyphs.Count, glyphs.Distinct().Count());
        }

        [Fact]
        public void LowerCaseDrawsAsUpperCase()
        {
            Assert.Equal(PixelFont.Glyph('K'), PixelFont.Glyph('k'));
        }

        [Fact]
        public void UnsupportedCharactersDrawNothing()
        {
            Assert.False(PixelFont.Supports('#'));
            Assert.Equal(0, PixelFont.Glyph('#'));

            var buffer = new PixelBuffer(8, 8);
            PixelFont.Draw(buffer, "#", 0, 0, 1, new Rgba32(255, 255, 255, 255));
            Assert.All(Enumerable.Range(0, 64), i => Assert.Equal(0, buffer.Data[i * 4 + 3]));
        }

        [Fact]
        public void Measure_CountsGlyphsAndSpacingButNoTrailingColumn()
        {
            Assert.Equal(0, PixelFont.Measure("", 3));
            Assert.Equal(3, PixelFont.Measure("A", 1));
            Assert.Equal(14, PixelFont.Measure("AB", 2));
        }

        [Fact]
        public void Draw_PutsTheGlyphBitsWhereTheyBelong()
        {
            var buffer = new PixelBuffer(4, 5);
            var white = new Rgba32(255, 255, 255, 255);

            PixelFont.Draw(buffer, "1", 0, 0, 1, white);

            // ".#." / "##." / ".#." / ".#." / "###"
            Assert.Equal(0, buffer.GetPixel(0, 0).A);
            Assert.Equal(white, buffer.GetPixel(1, 0));
            Assert.Equal(white, buffer.GetPixel(0, 1));
            Assert.Equal(white, buffer.GetPixel(2, 4));
            Assert.Equal(0, buffer.GetPixel(2, 0).A);
        }

        [Fact]
        public void Draw_ScalesEachFontPixelToABlock()
        {
            var buffer = new PixelBuffer(6, 10);
            var white = new Rgba32(255, 255, 255, 255);

            PixelFont.Draw(buffer, "1", 0, 0, 2, white);

            Assert.Equal(white, buffer.GetPixel(2, 0));
            Assert.Equal(white, buffer.GetPixel(3, 1));
            Assert.Equal(0, buffer.GetPixel(1, 1).A);
        }

        [Fact]
        public void Draw_ClipsAtTheEdges()
        {
            var buffer = new PixelBuffer(2, 2);

            PixelFont.Draw(buffer, "88", -3, -3, 3, new Rgba32(255, 0, 0, 255));
        }

        [Theory]
        [InlineData('8', 127)]
        [InlineData('1', 2 | 4)]
        [InlineData('-', 64)]
        [InlineData(' ', 0)]
        [InlineData('x', 0)]
        public void Segments_LightTheConventionalSegments(char c, int expected)
        {
            Assert.Equal(expected, PixelFont.Segments(c));
        }

        [Fact]
        public void SevenSegment_DecimalPointIsNarrow()
        {
            Assert.True(PixelFont.MeasureSevenSegment("8.8", 20) < PixelFont.MeasureSevenSegment("888", 20));
            Assert.Equal(0d, PixelFont.MeasureSevenSegment(null, 20));
        }

        [Fact]
        public void SevenSegment_GhostsTheUnlitSegments()
        {
            var lit = new Rgba32(255, 255, 255, 255);
            var withGhost = new PixelBuffer(30, 40);
            var withoutGhost = new PixelBuffer(30, 40);

            PixelFont.DrawSevenSegment(withGhost, "1", 2, 2, 30, lit, new Rgba32(255, 255, 255, 30));
            PixelFont.DrawSevenSegment(withoutGhost, "1", 2, 2, 30, lit, default);

            Assert.True(Inked(withGhost) > Inked(withoutGhost));
        }

        private static int Inked(PixelBuffer buffer)
        {
            var count = 0;
            for (var i = 3; i < buffer.Data.Length; i += 4)
            {
                if (buffer.Data[i] != 0)
                    count++;
            }

            return count;
        }
    }
}
