using System;
using System.Linq;
using WolfCurses.Graphics;

namespace WolfCurses.Tests.Support
{
    /// <summary>Small readers for the text the gauges render, shared by the gauge test classes.</summary>
    internal static class GaugeText
    {
        /// <summary>The rendered rows.</summary>
        public static string[] Lines(string rendered)
        {
            return rendered.Split(Environment.NewLine);
        }

        /// <summary>The rendered rows with every escape sequence removed.</summary>
        public static string[] PlainLines(string rendered)
        {
            return Lines(AnsiText.StripEscapes(rendered));
        }

        /// <summary>How many braille dots are raised in the whole rendering.</summary>
        public static int DotCount(string rendered)
        {
            return AnsiText.StripEscapes(rendered)
                .Where(c => c >= '⠁' && c <= '⣿')
                .Sum(c => System.Numerics.BitOperations.PopCount((uint) (c - '⠀')));
        }

        /// <summary>Whether a cell holds at least one raised braille dot.</summary>
        public static bool HasDots(string[] plainLines, int column, int row)
        {
            var c = plainLines[row][column];
            return c >= '⠁' && c <= '⣿';
        }

        /// <summary>The escape sequence a foreground colour opens with in true colour.</summary>
        public static string Open(Rgb24 color)
        {
            return new TextStyle(new TextColor(color)).OpenSequence(AnsiColorModeEnum.TrueColor);
        }
    }
}
