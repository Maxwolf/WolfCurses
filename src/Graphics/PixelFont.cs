// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;

namespace WolfCurses.Graphics
{
    /// <summary>
    ///     Two tiny ways to put characters into a <see cref="PixelBuffer" />: a 3x5 bitmap font for scale numbers and
    ///     captions, and seven-segment numerals for the big digital readout an instrument cluster has.
    ///     <para>
    ///         <b>Why the library carries a font at all.</b> A pixel gauge is rendered as one picture (a sixel or kitty
    ///         image, or half blocks), and a terminal cannot lay text over a picture cell by cell, so anything written
    ///         on the dial has to be drawn into its pixels. Both faces here are deliberately the ones a real machine
    ///         would use: blocky stencilled numbers on the face and a segmented display in the readout bay.
    ///     </para>
    ///     <para>
    ///         The bitmap font covers digits, the letters A to Z (lower case is drawn as upper case) and
    ///         <c>. - / % : +</c> plus space. Anything else advances like a space and draws nothing, so an unexpected
    ///         character costs a gap rather than an exception in the middle of a frame.
    ///     </para>
    /// </summary>
    internal static class PixelFont
    {
        /// <summary>Width of one glyph in font pixels.</summary>
        internal const int GlyphWidth = 3;

        /// <summary>Height of one glyph in font pixels.</summary>
        internal const int GlyphHeight = 5;

        /// <summary>Horizontal advance per character, in font pixels: the glyph plus one column of spacing.</summary>
        internal const int Advance = GlyphWidth + 1;

        /// <summary>Segment bits for a seven-segment digit, in the conventional a-g order.</summary>
        private const int SegA = 1, SegB = 2, SegC = 4, SegD = 8, SegE = 16, SegF = 32, SegG = 64;

        private static readonly Dictionary<char, ushort> _glyphs = BuildGlyphs();

        /// <summary>Every character the bitmap font draws, for tests and documentation.</summary>
        internal static IReadOnlyCollection<char> Supported => _glyphs.Keys;

        /// <summary>Whether the bitmap font has a glyph for a character (after folding lower case to upper).</summary>
        /// <param name="c">The character.</param>
        /// <returns>True when it draws something or is a space.</returns>
        internal static bool Supports(char c)
        {
            return _glyphs.ContainsKey(char.ToUpperInvariant(c));
        }

        /// <summary>
        ///     The glyph bitmap for a character: fifteen bits, row by row from the top, the high bit of each row being
        ///     its left column. Zero for a space and for anything unsupported.
        /// </summary>
        /// <param name="c">The character.</param>
        /// <returns>The bitmap.</returns>
        internal static ushort Glyph(char c)
        {
            return _glyphs.TryGetValue(char.ToUpperInvariant(c), out var bits) ? bits : (ushort) 0;
        }

        /// <summary>How wide a string draws, in image pixels, with no trailing spacing column.</summary>
        /// <param name="text">The text; null or empty measures zero.</param>
        /// <param name="scale">Image pixels per font pixel; at least 1.</param>
        /// <returns>The width in pixels.</returns>
        internal static int Measure(string text, int scale)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            scale = Math.Max(1, scale);
            return (text.Length * Advance - 1) * scale;
        }

        /// <summary>
        ///     Draws a string with its top-left corner at a pixel, compositing over what is there and clipping at the
        ///     edges.
        /// </summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="text">The text; null or empty draws nothing.</param>
        /// <param name="x">Left edge in pixels.</param>
        /// <param name="y">Top edge in pixels.</param>
        /// <param name="scale">Image pixels per font pixel; at least 1.</param>
        /// <param name="color">The colour.</param>
        internal static void Draw(PixelBuffer buffer, string text, int x, int y, int scale, Rgba32 color)
        {
            if (string.IsNullOrEmpty(text) || color.A == 0)
                return;

            scale = Math.Max(1, scale);
            for (var i = 0; i < text.Length; i++)
            {
                var bits = Glyph(text[i]);
                var left = x + i * Advance * scale;
                for (var row = 0; row < GlyphHeight; row++)
                for (var column = 0; column < GlyphWidth; column++)
                {
                    var bit = 1 << ((GlyphHeight - 1 - row) * GlyphWidth + (GlyphWidth - 1 - column));
                    if ((bits & bit) == 0)
                        continue;

                    for (var sy = 0; sy < scale; sy++)
                    for (var sx = 0; sx < scale; sx++)
                        buffer.DrawPixel(left + column * scale + sx, y + row * scale + sy, color);
                }
            }
        }

        /// <summary>Draws a string centred on a point.</summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="text">The text.</param>
        /// <param name="centerX">Horizontal centre in pixels.</param>
        /// <param name="centerY">Vertical centre in pixels.</param>
        /// <param name="scale">Image pixels per font pixel.</param>
        /// <param name="color">The colour.</param>
        internal static void DrawCentered(PixelBuffer buffer, string text, double centerX, double centerY, int scale,
            Rgba32 color)
        {
            scale = Math.Max(1, scale);
            var width = Measure(text, scale);
            var height = GlyphHeight * scale;
            Draw(buffer, text, (int) Math.Round(centerX - width / 2d, MidpointRounding.AwayFromZero),
                (int) Math.Round(centerY - height / 2d, MidpointRounding.AwayFromZero), scale, color);
        }

        /// <summary>How wide a seven-segment string draws at a given digit height.</summary>
        /// <param name="text">The text; null or empty measures zero.</param>
        /// <param name="height">Digit height in pixels.</param>
        /// <returns>The width in pixels.</returns>
        internal static double MeasureSevenSegment(string text, double height)
        {
            if (string.IsNullOrEmpty(text) || height <= 0d)
                return 0d;

            var width = 0d;
            for (var i = 0; i < text.Length; i++)
            {
                if (i > 0)
                    width += DigitGap(height);

                width += text[i] == '.' ? Thickness(height) : DigitWidth(height);
            }

            return width;
        }

        /// <summary>
        ///     Draws seven-segment numerals with the top-left corner at a point. Digits, <c>-</c>, <c>.</c> and space
        ///     are understood; anything else is drawn as a blank digit. Unlit segments are drawn in
        ///     <paramref name="ghost" />, which a real liquid-crystal display shows as a faint outline of every
        ///     segment; pass a transparent colour to leave them out.
        /// </summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="text">The text.</param>
        /// <param name="x">Left edge in pixels.</param>
        /// <param name="y">Top edge in pixels.</param>
        /// <param name="height">Digit height in pixels.</param>
        /// <param name="lit">The colour of a lit segment.</param>
        /// <param name="ghost">The colour of an unlit segment.</param>
        internal static void DrawSevenSegment(PixelBuffer buffer, string text, double x, double y, double height,
            Rgba32 lit, Rgba32 ghost)
        {
            if (string.IsNullOrEmpty(text) || height <= 0d)
                return;

            var t = Thickness(height);
            var w = DigitWidth(height);
            var left = x;
            for (var i = 0; i < text.Length; i++)
            {
                if (i > 0)
                    left += DigitGap(height);

                var c = text[i];
                if (c == '.')
                {
                    GaugeRaster.RoundRect(buffer, left, y + height - t, t, t, t / 2d, lit);
                    left += t;
                    continue;
                }

                var segments = Segments(c);
                DrawSegment(buffer, left + t * 0.6d, y, w - t * 1.2d, t, segments, SegA, lit, ghost);
                DrawSegment(buffer, left + w - t, y + t * 0.6d, t, height / 2d - t, segments, SegB, lit, ghost);
                DrawSegment(buffer, left + w - t, y + height / 2d + t * 0.4d, t, height / 2d - t, segments, SegC,
                    lit, ghost);
                DrawSegment(buffer, left + t * 0.6d, y + height - t, w - t * 1.2d, t, segments, SegD, lit, ghost);
                DrawSegment(buffer, left, y + height / 2d + t * 0.4d, t, height / 2d - t, segments, SegE, lit, ghost);
                DrawSegment(buffer, left, y + t * 0.6d, t, height / 2d - t, segments, SegF, lit, ghost);
                DrawSegment(buffer, left + t * 0.6d, y + (height - t) / 2d, w - t * 1.2d, t, segments, SegG, lit,
                    ghost);
                left += w;
            }
        }

        /// <summary>Which segments a character lights.</summary>
        /// <param name="c">The character.</param>
        /// <returns>The segment bits; zero for a blank.</returns>
        internal static int Segments(char c)
        {
            switch (c)
            {
                case '0': return SegA | SegB | SegC | SegD | SegE | SegF;
                case '1': return SegB | SegC;
                case '2': return SegA | SegB | SegG | SegE | SegD;
                case '3': return SegA | SegB | SegG | SegC | SegD;
                case '4': return SegF | SegG | SegB | SegC;
                case '5': return SegA | SegF | SegG | SegC | SegD;
                case '6': return SegA | SegF | SegG | SegE | SegD | SegC;
                case '7': return SegA | SegB | SegC;
                case '8': return SegA | SegB | SegC | SegD | SegE | SegF | SegG;
                case '9': return SegA | SegB | SegC | SegD | SegF | SegG;
                case '-': return SegG;
                default: return 0;
            }
        }

        private static void DrawSegment(PixelBuffer buffer, double x, double y, double width, double height,
            int segments, int segment, Rgba32 lit, Rgba32 ghost)
        {
            var color = (segments & segment) != 0 ? lit : ghost;
            GaugeRaster.RoundRect(buffer, x, y, width, height, Math.Min(width, height) / 2d, color);
        }

        private static double Thickness(double height)
        {
            return Math.Max(1d, height * 0.13d);
        }

        private static double DigitWidth(double height)
        {
            return height * 0.55d;
        }

        private static double DigitGap(double height)
        {
            return Math.Max(1d, height * 0.16d);
        }

        /// <summary>Builds the glyph table from readable row patterns, '#' for ink.</summary>
        private static Dictionary<char, ushort> BuildGlyphs()
        {
            var patterns = new Dictionary<char, string>
            {
                [' '] = "... ... ... ... ...",
                ['0'] = "### #.# #.# #.# ###",
                ['1'] = ".#. ##. .#. .#. ###",
                ['2'] = "### ..# ### #.. ###",
                ['3'] = "### ..# .## ..# ###",
                ['4'] = "#.# #.# ### ..# ..#",
                ['5'] = "### #.. ### ..# ###",
                ['6'] = "### #.. ### #.# ###",
                ['7'] = "### ..# ..# .#. .#.",
                ['8'] = "### #.# ### #.# ###",
                ['9'] = "### #.# ### ..# ###",
                ['A'] = ".#. #.# ### #.# #.#",
                ['B'] = "##. #.# ##. #.# ##.",
                ['C'] = ".## #.. #.. #.. .##",
                ['D'] = "##. #.# #.# #.# ##.",
                ['E'] = "### #.. ##. #.. ###",
                ['F'] = "### #.. ##. #.. #..",
                ['G'] = ".## #.. #.# #.# .##",
                ['H'] = "#.# #.# ### #.# #.#",
                ['I'] = "### .#. .#. .#. ###",
                ['J'] = "..# ..# ..# #.# .#.",
                ['K'] = "#.# #.# ##. #.# #.#",
                ['L'] = "#.. #.. #.. #.. ###",
                ['M'] = "#.# ### ### #.# #.#",
                ['N'] = "##. #.# #.# #.# #.#",
                ['O'] = ".#. #.# #.# #.# .#.",
                ['P'] = "##. #.# ##. #.. #..",
                ['Q'] = ".#. #.# #.# ##. .##",
                ['R'] = "##. #.# ##. #.# #.#",
                ['S'] = ".## #.. .#. ..# ##.",
                ['T'] = "### .#. .#. .#. .#.",
                ['U'] = "#.# #.# #.# #.# ###",
                ['V'] = "#.# #.# #.# #.# .#.",
                ['W'] = "#.# #.# ### ### #.#",
                ['X'] = "#.# #.# .#. #.# #.#",
                ['Y'] = "#.# #.# .#. .#. .#.",
                ['Z'] = "### ..# .#. #.. ###",
                ['.'] = "... ... ... ... .#.",
                ['-'] = "... ... ### ... ...",
                ['/'] = "..# ..# .#. #.. #..",
                ['%'] = "#.# ..# .#. #.. #.#",
                [':'] = "... .#. ... .#. ...",
                ['+'] = "... .#. ### .#. ..."
            };

            var glyphs = new Dictionary<char, ushort>(patterns.Count);
            foreach (var pair in patterns)
            {
                var bits = 0;
                foreach (var c in pair.Value)
                {
                    if (c == ' ')
                        continue;

                    bits = (bits << 1) | (c == '#' ? 1 : 0);
                }

                glyphs[pair.Key] = (ushort) bits;
            }

            return glyphs;
        }
    }
}
