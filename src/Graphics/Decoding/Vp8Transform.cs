// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     VP8's two inverse transforms (RFC 6386 section 14): the 4x4 DCT approximation every block's residual goes
    ///     through, and the Walsh-Hadamard transform that carries the sixteen DC values of a 16x16-predicted macroblock.
    ///     <para>
    ///         Unlike JPEG's, VP8's inverse DCT is exactly specified, in integers, so every conforming decoder produces
    ///         the same pixels from the same file. That is what lets the lossy WebP decoder here be checked against
    ///         libwebp for an exact match rather than within a rounding tolerance.
    ///     </para>
    /// </summary>
    internal static class Vp8Transform
    {
        /// <summary>cos(pi/8) * sqrt(2) - 1, in 16.16 fixed point.</summary>
        private const int CosPi8Sqrt2Minus1 = 20091;

        /// <summary>sin(pi/8) * sqrt(2), in 16.16 fixed point.</summary>
        private const int SinPi8Sqrt2 = 35468;

        /// <summary>
        ///     Inverse-transforms the 16 coefficients at <paramref name="coeffs" />[<paramref name="from" />] and adds
        ///     the result to the 4x4 pixels at <paramref name="dst" />[<paramref name="at" />], clamping each to a byte.
        /// </summary>
        internal static void InverseDctAdd(short[] coeffs, int from, byte[] dst, int at, int stride)
        {
            var any = false;
            for (var i = 0; i < 16; i++)
                if (coeffs[from + i] != 0)
                {
                    any = true;
                    break;
                }

            if (!any)
                return;

            Span<int> temp = stackalloc int[16];

            // Columns first, written transposed so the second pass reads rows.
            for (var i = 0; i < 4; i++)
            {
                int in0 = coeffs[from + i], in4 = coeffs[from + 4 + i];
                int in8 = coeffs[from + 8 + i], in12 = coeffs[from + 12 + i];
                var a = in0 + in8;
                var b = in0 - in8;
                var c = MulSin(in4) - MulCos(in12);
                var d = MulCos(in4) + MulSin(in12);
                temp[i * 4] = a + d;
                temp[i * 4 + 1] = b + c;
                temp[i * 4 + 2] = b - c;
                temp[i * 4 + 3] = a - d;
            }

            for (var i = 0; i < 4; i++)
            {
                var dc = temp[i] + 4;
                var a = dc + temp[8 + i];
                var b = dc - temp[8 + i];
                var c = MulSin(temp[4 + i]) - MulCos(temp[12 + i]);
                var d = MulCos(temp[4 + i]) + MulSin(temp[12 + i]);
                var row = at + i * stride;
                dst[row] = Clip(dst[row] + ((a + d) >> 3));
                dst[row + 1] = Clip(dst[row + 1] + ((b + c) >> 3));
                dst[row + 2] = Clip(dst[row + 2] + ((b - c) >> 3));
                dst[row + 3] = Clip(dst[row + 3] + ((a - d) >> 3));
            }
        }

        /// <summary>
        ///     Inverse Walsh-Hadamard transform of a macroblock's 16 second-order coefficients, writing each result into
        ///     the DC position of the corresponding luma block (every 16th entry of <paramref name="output" />).
        /// </summary>
        internal static void InverseWht(short[] input, short[] output)
        {
            Span<int> temp = stackalloc int[16];
            for (var i = 0; i < 4; i++)
            {
                var a0 = input[i] + input[12 + i];
                var a1 = input[4 + i] + input[8 + i];
                var a2 = input[4 + i] - input[8 + i];
                var a3 = input[i] - input[12 + i];
                temp[i] = a0 + a1;
                temp[8 + i] = a0 - a1;
                temp[4 + i] = a3 + a2;
                temp[12 + i] = a3 - a2;
            }

            for (var i = 0; i < 4; i++)
            {
                var dc = temp[i * 4] + 3;
                var a0 = dc + temp[i * 4 + 3];
                var a1 = temp[i * 4 + 1] + temp[i * 4 + 2];
                var a2 = temp[i * 4 + 1] - temp[i * 4 + 2];
                var a3 = dc - temp[i * 4 + 3];
                var block = i * 64;
                output[block] = (short) ((a0 + a1) >> 3);
                output[block + 16] = (short) ((a3 + a2) >> 3);
                output[block + 32] = (short) ((a0 - a1) >> 3);
                output[block + 48] = (short) ((a3 - a2) >> 3);
            }
        }

        private static int MulCos(int value)
        {
            return ((value * CosPi8Sqrt2Minus1) >> 16) + value;
        }

        private static int MulSin(int value)
        {
            return (value * SinPi8Sqrt2) >> 16;
        }

        private static byte Clip(int value)
        {
            return (byte) (value < 0 ? 0 : value > 255 ? 255 : value);
        }
    }
}
