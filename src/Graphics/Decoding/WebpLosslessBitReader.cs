// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.IO;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     Reads WebP lossless (VP8L) data a few bits at a time, least significant bit first, the way DEFLATE does and
    ///     the way the format was designed to be read.
    ///     <para>
    ///         Holds up to 64 bits in a window and refills a byte at a time. Past the end of the data it reads zeros so
    ///         that peeking ahead for a prefix code never needs a special case near the end of a stream; consuming any
    ///         of those zeros is what fails, because a stream that needs bits it does not have was truncated.
    ///     </para>
    /// </summary>
    internal sealed class WebpLosslessBitReader
    {
        private readonly byte[] _data;
        private readonly int _end;
        private int _position;
        private ulong _window;
        private int _windowBits;

        /// <summary>Starts reading at <paramref name="offset" />, stopping after <paramref name="length" /> bytes.</summary>
        internal WebpLosslessBitReader(byte[] data, int offset, int length)
        {
            _data = data;
            _position = offset;
            _end = offset + length;
        }

        /// <summary>Reads <paramref name="count" /> bits (at most 32) as an unsigned number, first bit lowest.</summary>
        internal uint ReadBits(int count)
        {
            var value = PeekBits(count);
            Skip(count);
            return value;
        }

        /// <summary>
        ///     Returns the next <paramref name="count" /> bits (at most 32) without consuming them, padded with zeros
        ///     where the data has run out.
        /// </summary>
        internal uint PeekBits(int count)
        {
            if (_windowBits < count)
                Fill();

            return (uint) (_window & ((1UL << count) - 1));
        }

        /// <summary>Consumes <paramref name="count" /> bits that <see cref="PeekBits" /> already showed.</summary>
        internal void Skip(int count)
        {
            if (count > _windowBits)
            {
                Fill();
                if (count > _windowBits)
                    throw new InvalidDataException("WebP lossless data ends before the image does.");
            }

            _window >>= count;
            _windowBits -= count;
        }

        /// <summary>Tops the window up with whole bytes while there is room for one and data to take it from.</summary>
        private void Fill()
        {
            while (_windowBits <= 56 && _position < _end)
            {
                _window |= (ulong) _data[_position++] << _windowBits;
                _windowBits += 8;
            }
        }
    }
}
