// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Globalization;
using System.Text;
using WolfCurses.Documents;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     Turns text a gauge was given into <i>cells</i>: a string in which every character is exactly one terminal
    ///     column, so the layout arithmetic that counts characters (centring a caption, reserving room for a readout,
    ///     checking whether two numbers collide) is counting columns, and the gauge stays a fixed rectangle whatever its
    ///     caption holds.
    ///     <para>
    ///         Three kinds of character break the one-character-one-column assumption, and each is handled here:
    ///     </para>
    ///     <list type="bullet">
    ///         <item>
    ///             A <b>control character</b> is obeyed rather than drawn: a line feed in a caption would start a new
    ///             row part way through one. It becomes its Unicode picture (<c>␊</c>, <c>␉</c>), one for one, which is
    ///             <see cref="ControlPictures" />'s contract.
    ///         </item>
    ///         <item>
    ///             A <b>zero-width</b> character (a combining accent, a joiner, a variation selector) takes a character
    ///             and no column. The text is composed first, so <c>e</c> followed by a combining acute becomes the one
    ///             character <c>é</c>; whatever cannot be composed is dropped. Composing needs the runtime's Unicode
    ///             data, so in .NET's invariant globalization mode (no ICU, common in containers) nothing composes
    ///             and the accent is simply dropped: <c>Cafe</c> rather than <c>Café</c>, still exactly as wide.
    ///         </item>
    ///         <item>
    ///             A <b>wide</b> character (CJK, Hangul, fullwidth forms, most emoji) takes two columns. It is given
    ///             two cells: itself, then <see cref="WideTail" />, which <see cref="Render" /> removes again. An emoji
    ///             outside the Basic Multilingual Plane is already two characters, its surrogate pair, so it needs no
    ///             tail. A character outside that plane that a terminal draws one column wide cannot be given an honest
    ///             cell, so it becomes U+FFFD.
    ///         </item>
    ///     </list>
    ///     <para>
    ///         Which characters are wide follows the East Asian Width property (W and F) the way terminals apply it,
    ///         as a compact table of ranges rather than the full database. Ambiguous-width characters count as narrow,
    ///         as they do everywhere else in this library: the block and braille glyphs the gauges draw with are among
    ///         them.
    ///     </para>
    /// </summary>
    internal static class TerminalCells
    {
        /// <summary>
        ///     The cell after a wide character, removed when the grid is rendered. A Unicode noncharacter, so no text
        ///     anybody passes in can mean it; one that turns up in input is dropped.
        /// </summary>
        internal const char WideTail = '﷐';

        /// <summary>Inclusive code point ranges, sorted, that terminals draw two columns wide.</summary>
        private static readonly int[] _wide =
        {
            0x1100, 0x115F, 0x231A, 0x231B, 0x2329, 0x232A, 0x23E9, 0x23EC, 0x23F0, 0x23F0, 0x23F3, 0x23F3,
            0x25FD, 0x25FE, 0x2614, 0x2615, 0x2648, 0x2653, 0x267F, 0x267F, 0x2693, 0x2693, 0x26A1, 0x26A1,
            0x26AA, 0x26AB, 0x26BD, 0x26BE, 0x26C4, 0x26C5, 0x26CE, 0x26CE, 0x26D4, 0x26D4, 0x26EA, 0x26EA,
            0x26F2, 0x26F3, 0x26F5, 0x26F5, 0x26FA, 0x26FA, 0x26FD, 0x26FD, 0x2705, 0x2705, 0x270A, 0x270B,
            0x2728, 0x2728, 0x274C, 0x274C, 0x274E, 0x274E, 0x2753, 0x2755, 0x2757, 0x2757, 0x2795, 0x2797,
            0x27B0, 0x27B0, 0x27BF, 0x27BF, 0x2B1B, 0x2B1C, 0x2B50, 0x2B50, 0x2B55, 0x2B55, 0x2E80, 0x303E,
            0x3041, 0x33FF, 0x3400, 0x4DBF, 0x4E00, 0x9FFF, 0xA000, 0xA4CF, 0xA960, 0xA97F, 0xAC00, 0xD7A3,
            0xF900, 0xFAFF, 0xFE10, 0xFE19, 0xFE30, 0xFE6F, 0xFF00, 0xFF60, 0xFFE0, 0xFFE6,
            0x16FE0, 0x16FE4, 0x17000, 0x18AFF, 0x1B000, 0x1B2FF, 0x1F004, 0x1F004, 0x1F0CF, 0x1F0CF,
            0x1F18E, 0x1F18E, 0x1F191, 0x1F19A, 0x1F200, 0x1F251, 0x1F300, 0x1F64F, 0x1F680, 0x1F6FF,
            0x1F7E0, 0x1F7EB, 0x1F90C, 0x1F9FF, 0x1FA70, 0x1FAFF, 0x20000, 0x2FFFD, 0x30000, 0x3FFFD
        };

        /// <summary>Whether a terminal draws a code point two columns wide.</summary>
        internal static bool IsWide(int codePoint)
        {
            if (codePoint < 0x1100)
                return false;

            // Binary search over the pairs: find the last range starting at or before the code point.
            int low = 0, high = _wide.Length / 2 - 1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                if (_wide[middle * 2] > codePoint)
                    high = middle - 1;
                else if (_wide[middle * 2 + 1] < codePoint)
                    low = middle + 1;
                else
                    return true;
            }

            return false;
        }

        /// <summary>
        ///     Text as cells, one terminal column per character. Printable ASCII, which is nearly every caption, comes
        ///     back as the same reference.
        /// </summary>
        /// <param name="text">The text as the caller gave it; null reads as empty.</param>
        internal static string From(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var plain = true;
            foreach (var c in text)
            {
                if (c >= ' ' && c < '\u007F')
                    continue;

                plain = false;
                break;
            }

            if (plain)
                return text;

            // Enumerating runes turns a lone surrogate into U+FFFD, which is what lets the text be normalized
            // at all: Normalize refuses a string that is not valid UTF-16.
            var valid = new StringBuilder(text.Length);
            foreach (var rune in text.EnumerateRunes())
                valid.Append(rune.ToString());

            var composed = valid.ToString().Normalize(NormalizationForm.FormC);
            var cells = new StringBuilder(composed.Length + 4);
            foreach (var rune in composed.EnumerateRunes())
            {
                // Every control character is in the Basic Multilingual Plane (C0, DELETE and C1).
                if (Rune.IsControl(rune))
                {
                    cells.Append(ControlPictures.For((char) rune.Value));
                    continue;
                }

                if (rune.Value == WideTail)
                    continue;

                var category = Rune.GetUnicodeCategory(rune);
                if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark
                    or UnicodeCategory.Format)
                    continue;

                var wide = IsWide(rune.Value);
                if (rune.IsBmp)
                {
                    cells.Append((char) rune.Value);
                    if (wide)
                        cells.Append(WideTail);
                }
                else
                {
                    cells.Append(wide ? rune.ToString() : "�");
                }
            }

            return cells.ToString();
        }

        /// <summary>How many terminal columns plain text (no escapes) takes, by the same rules as <see cref="From" />.</summary>
        internal static int ColumnWidth(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            var width = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                var category = Rune.GetUnicodeCategory(rune);
                if (rune.Value == WideTail || category is UnicodeCategory.NonSpacingMark
                        or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)
                    continue;

                width += IsWide(rune.Value) ? 2 : 1;
            }

            return width;
        }

        /// <summary>
        ///     Renders a grid that cells were drawn into. First every wide character that lost half of itself (clipped
        ///     at the edge, or partly drawn over by something later) is blanked, because half a wide character would
        ///     either push the rest of its row a column right or leave the row a column short; then the tails come
        ///     out of the text.
        /// </summary>
        internal static string Render(TextGrid grid)
        {
            Seal(grid);
            var rendered = grid.Render();
            return rendered.IndexOf(WideTail) < 0
                ? rendered
                : rendered.Replace(WideTail.ToString(), string.Empty, StringComparison.Ordinal);
        }

        /// <summary>Blanks every half of a wide character whose other half is not beside it.</summary>
        internal static void Seal(TextGrid grid)
        {
            for (var y = 0; y < grid.Height; y++)
            for (var x = 0; x < grid.Width; x++)
            {
                var glyph = grid.GlyphAt(x, y);
                bool whole;
                if (glyph == WideTail)
                {
                    var before = x > 0 ? grid.GlyphAt(x - 1, y) : ' ';
                    whole = x > 0 && !char.IsSurrogate(before) && IsWide(before);
                }
                else if (char.IsHighSurrogate(glyph))
                {
                    whole = x + 1 < grid.Width && char.IsLowSurrogate(grid.GlyphAt(x + 1, y));
                }
                else if (char.IsLowSurrogate(glyph))
                {
                    whole = x > 0 && char.IsHighSurrogate(grid.GlyphAt(x - 1, y));
                }
                else if (IsWide(glyph))
                {
                    whole = x + 1 < grid.Width && grid.GlyphAt(x + 1, y) == WideTail;
                }
                else
                {
                    continue;
                }

                if (!whole)
                    grid.Set(x, y, grid.Blank);
            }
        }
    }
}
