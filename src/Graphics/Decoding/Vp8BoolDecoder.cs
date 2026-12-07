// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     VP8's boolean entropy decoder (RFC 6386 section 7): every syntax element of a lossy WebP, from the header's
    ///     flags to each DCT coefficient, is a sequence of yes/no decisions read through this, each with its own
    ///     probability of being a zero.
    ///     <para>
    ///         This is the RFC's formulation: a 16-bit window on the data, a range kept between 128 and 255, and one byte
    ///         pulled in after every eight normalising shifts. Past the end of the data it reads zero bytes. Whether it
    ///         has gone past the end is tracked the way libwebp tracks it, in shifts rather than bytes, so this decoder
    ///         gives up on a truncated partition at the same point libwebp does.
    ///     </para>
    /// </summary>
    internal sealed class Vp8BoolDecoder
    {
        private readonly byte[] _data;
        private readonly int _end;
        private readonly long _shiftLimit;
        private int _position;
        private uint _value;
        private uint _range;
        private int _bitCount;
        private long _shifts;

        /// <summary>Starts decoding the <paramref name="length" /> bytes at <paramref name="offset" />.</summary>
        internal Vp8BoolDecoder(byte[] data, int offset, int length)
        {
            _data = data;
            _position = offset;
            _end = offset + length;
            _shiftLimit = 8L * length - 8;
            _value = ((uint) NextByte() << 8) | NextByte();
            _range = 255;
        }

        /// <summary>
        ///     True once a read has needed bits beyond the end of the data. The reads themselves carry on, on zeros, so
        ///     the caller checks this at the points libwebp does and fails there.
        /// </summary>
        internal bool IsPastEnd { get; private set; }

        /// <summary>Reads one decision that is a zero with probability <paramref name="probability" />/256.</summary>
        internal bool ReadBit(int probability)
        {
            if (_shifts > _shiftLimit)
                IsPastEnd = true;

            var split = 1 + (((_range - 1) * (uint) probability) >> 8);
            var bigSplit = split << 8;
            bool bit;
            if (_value >= bigSplit)
            {
                bit = true;
                _range -= split;
                _value -= bigSplit;
            }
            else
            {
                bit = false;
                _range = split;
            }

            while (_range < 128)
            {
                _value <<= 1;
                _range <<= 1;
                _shifts++;
                if (++_bitCount == 8)
                {
                    _bitCount = 0;
                    _value |= NextByte();
                }
            }

            return bit;
        }

        /// <summary>Reads an unsigned number of <paramref name="bits" /> bits, most significant first, each even odds.</summary>
        internal int ReadLiteral(int bits)
        {
            var value = 0;
            while (bits-- > 0)
                value |= (ReadBit(128) ? 1 : 0) << bits;
            return value;
        }

        /// <summary>Reads a magnitude of <paramref name="bits" /> bits followed by a sign bit.</summary>
        internal int ReadSignedLiteral(int bits)
        {
            var value = ReadLiteral(bits);
            return ReadBit(128) ? -value : value;
        }

        /// <summary>Reads a flag, even odds.</summary>
        internal bool ReadFlag()
        {
            return ReadBit(128);
        }

        private byte NextByte()
        {
            return _position < _end ? _data[_position++] : (byte) 0;
        }
    }
}
