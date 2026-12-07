// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.IO;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     Decodes the ALPH chunk that gives a lossy WebP its transparency (RFC 9649 section 2.7.1.3). VP8 is a video
    ///     codec and has no alpha of its own, so WebP stores the alpha plane alongside it: raw, or as the green channel
    ///     of a headerless lossless image, and either way optionally run through a simple spatial filter first.
    /// </summary>
    internal static class WebpAlphaDecoder
    {
        private const int FilterNone = 0;
        private const int FilterHorizontal = 1;
        private const int FilterVertical = 2;

        /// <summary>Decodes an ALPH payload into one alpha byte per pixel of a <paramref name="width" />-wide image.</summary>
        internal static byte[] Decode(byte[] data, int offset, int length, int width, int height)
        {
            if (length < 1)
                throw new InvalidDataException("WebP alpha chunk is empty.");

            var header = data[offset];
            var compression = header & 0x03;
            var filter = (header >> 2) & 0x03;
            var preprocessing = (header >> 4) & 0x03;
            if (compression > 1 || preprocessing > 1 || header >> 6 != 0)
                throw new InvalidDataException($"WebP alpha chunk has an invalid header byte 0x{header:X2}.");

            var pixels = width * height;
            byte[] alpha;
            if (compression == 0)
            {
                if (length - 1 < pixels)
                    throw new InvalidDataException("WebP alpha chunk holds fewer values than the image has pixels.");

                alpha = new byte[pixels];
                Array.Copy(data, offset + 1, alpha, 0, pixels);
            }
            else
            {
                alpha = WebpLosslessDecoder.DecodeAlpha(data, offset + 1, length - 1, width, height);
            }

            // The preprocessing field only records that the encoder quantised the levels; it changes nothing here.
            if (filter != FilterNone)
                Unfilter(alpha, width, height, filter);

            return alpha;
        }

        /// <summary>
        ///     Undoes the filter in place. Each value was stored as a difference from a prediction: the pixel to the
        ///     left, the pixel above, or a clamped gradient of the three neighbours. The first row has nothing above it
        ///     and is always predicted from the left, and the first pixel of every later row from the one above.
        /// </summary>
        private static void Unfilter(byte[] alpha, int width, int height, int filter)
        {
            for (var y = 0; y < height; y++)
            {
                var row = y * width;
                if (y == 0 || filter == FilterHorizontal)
                {
                    var previous = y == 0 ? 0 : alpha[row - width];
                    for (var x = 0; x < width; x++)
                    {
                        previous = (byte) (alpha[row + x] + previous);
                        alpha[row + x] = (byte) previous;
                    }

                    continue;
                }

                if (filter == FilterVertical)
                {
                    for (var x = 0; x < width; x++)
                        alpha[row + x] = (byte) (alpha[row + x] + alpha[row - width + x]);
                    continue;
                }

                // Gradient: left + above - above-left, clamped. At the start of the row all three are the pixel above.
                int top = alpha[row - width], topLeft = top, left = top;
                for (var x = 0; x < width; x++)
                {
                    top = alpha[row - width + x];
                    var prediction = left + top - topLeft;
                    prediction = prediction < 0 ? 0 : prediction > 255 ? 255 : prediction;
                    left = (byte) (alpha[row + x] + prediction);
                    topLeft = top;
                    alpha[row + x] = (byte) left;
                }
            }
        }
    }
}
