using System;
using WolfCurses.Graphics;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>The braille dot grid under the text gauges: its bit layout and its one-colour-per-cell rule.</summary>
    public class BrailleCanvasTests
    {
        [Theory]
        [InlineData(0, 0, '⠁')]
        [InlineData(0, 1, '⠂')]
        [InlineData(0, 2, '⠄')]
        [InlineData(1, 0, '⠈')]
        [InlineData(1, 1, '⠐')]
        [InlineData(1, 2, '⠠')]
        [InlineData(0, 3, '⡀')]
        [InlineData(1, 3, '⢀')]
        public void Plot_RaisesTheUnicodeDotForThatPosition(int x, int y, char expected)
        {
            var canvas = new BrailleCanvas(1, 1);

            canvas.Plot(x, y, TextStyle.None, 0);

            Assert.Equal(expected, canvas.CharAt(0, 0));
            Assert.True(canvas.IsSet(x, y));
        }

        [Fact]
        public void Plot_AllEightDotsFillTheCell()
        {
            var canvas = new BrailleCanvas(1, 1);
            for (var x = 0; x < 2; x++)
            for (var y = 0; y < 4; y++)
                canvas.Plot(x, y, TextStyle.None, 0);

            Assert.Equal('⣿', canvas.CharAt(0, 0));
        }

        [Fact]
        public void Plot_OffTheCanvasIsDropped()
        {
            var canvas = new BrailleCanvas(2, 2);

            canvas.Plot(-1, 0, TextStyle.None, 0);
            canvas.Plot(4, 0, TextStyle.None, 0);
            canvas.Plot(0, 8, TextStyle.None, 0);

            Assert.Equal(' ', canvas.CharAt(0, 0));
            Assert.False(canvas.IsSet(-1, 0));
        }

        [Fact]
        public void Plot_HighestPriorityStyleWinsTheCell()
        {
            var canvas = new BrailleCanvas(1, 1);

            canvas.Plot(0, 0, ConsoleColor.Gray, 1);
            canvas.Plot(1, 0, ConsoleColor.Red, 5);
            canvas.Plot(0, 1, ConsoleColor.Blue, 1);

            var grid = new TextGrid(1, 1);
            canvas.WriteTo(grid);
            Assert.Equal((TextStyle) ConsoleColor.Red, grid.StyleAt(0, 0));
            Assert.Equal(5, canvas.PriorityAt(0, 0));
        }

        [Fact]
        public void Plot_EqualPriorityGoesToTheLaterDot()
        {
            var canvas = new BrailleCanvas(1, 1);

            canvas.Plot(0, 0, ConsoleColor.Gray, 2);
            canvas.Plot(1, 0, ConsoleColor.Red, 2);

            var grid = new TextGrid(1, 1);
            canvas.WriteTo(grid);
            Assert.Equal((TextStyle) ConsoleColor.Red, grid.StyleAt(0, 0));
        }

        [Fact]
        public void WriteTo_LeavesCellsWithoutDotsAlone()
        {
            var canvas = new BrailleCanvas(2, 1);
            canvas.Plot(0, 0, TextStyle.None, 0);

            var grid = new TextGrid(2, 1);
            grid.Fill('x');
            canvas.WriteTo(grid);

            Assert.Equal('⠁', grid.GlyphAt(0, 0));
            Assert.Equal('x', grid.GlyphAt(1, 0));
        }

        [Fact]
        public void WriteTo_ReplacesTheCellStyleEvenWithAnEmptyOne()
        {
            var canvas = new BrailleCanvas(1, 1);
            canvas.Plot(0, 0, TextStyle.None, 0);

            var grid = new TextGrid(1, 1);
            grid.Set(0, 0, 'x', ConsoleColor.Red);
            canvas.WriteTo(grid);

            Assert.Equal(TextStyle.None, grid.StyleAt(0, 0));
        }

        [Fact]
        public void Line_IsTheSameWhicheverWayRoundItIsDrawn()
        {
            var forward = new BrailleCanvas(6, 3);
            var backward = new BrailleCanvas(6, 3);

            forward.Line(1, 2, 10, 9, TextStyle.None, 0);
            backward.Line(10, 9, 1, 2, TextStyle.None, 0);

            for (var x = 0; x < forward.DotWidth; x++)
            for (var y = 0; y < forward.DotHeight; y++)
                Assert.Equal(forward.IsSet(x, y), backward.IsSet(x, y));
        }
    }
}
