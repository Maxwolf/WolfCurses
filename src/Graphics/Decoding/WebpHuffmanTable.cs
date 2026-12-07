// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.IO;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     One canonical prefix code from a WebP lossless stream, laid out as a two-level lookup table so a symbol costs
    ///     one or two array reads rather than a bit-by-bit walk.
    ///     <para>
    ///         The first level is indexed by the next 8 bits of the stream and answers every code that short outright.
    ///         Longer codes (VP8L allows up to 15 bits) share a first-level slot by their low 8 bits, and that slot
    ///         points at a second-level table indexed by the bits after them. Codes are stored bit-reversed because the
    ///         stream is read least significant bit first while a canonical code is defined most significant bit first,
    ///         the same arrangement DEFLATE uses.
    ///     </para>
    ///     <para>
    ///         A code is only accepted when it is complete: its lengths have to fill the code space exactly, as
    ///         libwebp insists. An incomplete code leaves bit patterns that decode to nothing, and an oversubscribed one
    ///         gives two symbols the same pattern, so either can only come from a damaged or hostile file. The one
    ///         exception is a code with a single symbol, which needs no bits at all to say which symbol it is.
    ///     </para>
    /// </summary>
    internal sealed class WebpHuffmanTable
    {
        /// <summary>Bits resolved by the first-level table.</summary>
        private const int RootBits = 8;

        /// <summary>The longest code VP8L permits.</summary>
        internal const int MaxCodeLength = 15;

        /// <summary>
        ///     Each entry packs the symbol (or, for a first-level slot that leads on, the second-level table's start)
        ///     above the number of bits the entry consumes. A first-level entry consuming more than
        ///     <see cref="RootBits" /> is a pointer.
        /// </summary>
        private readonly int[] _entries;

        private WebpHuffmanTable(int[] entries)
        {
            _entries = entries;
        }

        /// <summary>
        ///     Builds the table for the given code lengths, one per symbol, zero meaning the symbol is absent.
        /// </summary>
        /// <param name="lengths">Code length per symbol.</param>
        /// <param name="count">How many entries of <paramref name="lengths" /> are the alphabet.</param>
        internal static WebpHuffmanTable Build(int[] lengths, int count)
        {
            var lengthCounts = new int[MaxCodeLength + 1];
            var used = 0;
            var lastSymbol = 0;
            for (var symbol = 0; symbol < count; symbol++)
            {
                var length = lengths[symbol];
                if (length < 0 || length > MaxCodeLength)
                    throw new InvalidDataException($"WebP prefix code length {length} is outside 0-{MaxCodeLength}.");
                if (length == 0)
                    continue;

                lengthCounts[length]++;
                used++;
                lastSymbol = symbol;
            }

            if (used == 0)
                throw new InvalidDataException("WebP prefix code has no symbols.");

            var entries = new int[1 << RootBits];

            // One symbol: nothing to distinguish it from, so it is read in zero bits whatever length it was given.
            if (used == 1)
            {
                for (var i = 0; i < entries.Length; i++)
                    entries[i] = lastSymbol << 8;
                return new WebpHuffmanTable(entries);
            }

            // Kraft's inequality, held to equality: the code has to fill its code space exactly.
            var space = 0;
            for (var length = 1; length <= MaxCodeLength; length++)
                space += lengthCounts[length] << (MaxCodeLength - length);
            if (space != 1 << MaxCodeLength)
                throw new InvalidDataException(space > 1 << MaxCodeLength
                    ? "WebP prefix code is oversubscribed."
                    : "WebP prefix code is incomplete.");

            // Canonical code assignment: shorter codes first, and within a length, in symbol order.
            var nextCode = new int[MaxCodeLength + 2];
            for (var length = 1; length <= MaxCodeLength; length++)
                nextCode[length + 1] = (nextCode[length] + lengthCounts[length]) << 1;

            var codes = new int[count];
            for (var symbol = 0; symbol < count; symbol++)
                if (lengths[symbol] > 0)
                    codes[symbol] = Reverse(nextCode[lengths[symbol]]++, lengths[symbol]);

            // How deep each first-level slot's second-level table must be: deep enough for its longest code.
            var subBits = new int[1 << RootBits];
            for (var symbol = 0; symbol < count; symbol++)
            {
                var length = lengths[symbol];
                if (length > RootBits)
                {
                    var slot = codes[symbol] & ((1 << RootBits) - 1);
                    if (length - RootBits > subBits[slot])
                        subBits[slot] = length - RootBits;
                }
            }

            var total = 1 << RootBits;
            var subStart = new int[1 << RootBits];
            for (var slot = 0; slot < subStart.Length; slot++)
            {
                if (subBits[slot] == 0)
                    continue;

                subStart[slot] = total;
                total += 1 << subBits[slot];
            }

            if (total != entries.Length)
                System.Array.Resize(ref entries, total);

            for (var slot = 0; slot < subStart.Length; slot++)
                if (subBits[slot] != 0)
                    entries[slot] = (subStart[slot] << 8) | (RootBits + subBits[slot]);

            for (var symbol = 0; symbol < count; symbol++)
            {
                var length = lengths[symbol];
                if (length == 0)
                    continue;

                var code = codes[symbol];
                if (length <= RootBits)
                {
                    // Every slot whose low bits are this code, whatever the bits after it.
                    for (var slot = code; slot < 1 << RootBits; slot += 1 << length)
                        entries[slot] = (symbol << 8) | length;
                }
                else
                {
                    var slot = code & ((1 << RootBits) - 1);
                    var depth = subBits[slot];
                    var start = subStart[slot];
                    var high = code >> RootBits;
                    var codeBits = length - RootBits;
                    for (var index = high; index < 1 << depth; index += 1 << codeBits)
                        entries[start + index] = (symbol << 8) | codeBits;
                }
            }

            return new WebpHuffmanTable(entries);
        }

        /// <summary>Reads one symbol.</summary>
        internal int ReadSymbol(WebpLosslessBitReader reader)
        {
            var bits = reader.PeekBits(MaxCodeLength);
            var entry = _entries[bits & ((1 << RootBits) - 1)];
            var length = entry & 0xFF;
            if (length > RootBits)
            {
                reader.Skip(RootBits);
                var sub = (int) (bits >> RootBits) & ((1 << (length - RootBits)) - 1);
                entry = _entries[(entry >> 8) + sub];
                length = entry & 0xFF;
            }

            reader.Skip(length);
            return entry >> 8;
        }

        /// <summary>Reverses the low <paramref name="length" /> bits of <paramref name="code" />.</summary>
        private static int Reverse(int code, int length)
        {
            var reversed = 0;
            for (var i = 0; i < length; i++)
            {
                reversed = (reversed << 1) | (code & 1);
                code >>= 1;
            }

            return reversed;
        }
    }
}
