// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.IO;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     Decodes WebP's lossless bitstream, VP8L (RFC 9649 section 3), into ARGB pixels.
    ///     <para>
    ///         VP8L has nothing to do with VP8 beyond the name. It is closer to PNG reinvented with hindsight: an image is
    ///         run through up to four reversible transforms (spatial prediction, a colour decorrelation, subtracting
    ///         green from red and blue, and palette indexing), and what is left is coded with LZ77 back-references,
    ///         a small cache of recently seen colours, and prefix codes that may change from one tile of the image to
    ///         the next. Decoding is the same steps backwards: read the transforms, decode the residual pixels, then undo
    ///         the transforms last-read first.
    ///     </para>
    ///     <para>
    ///         The same machinery decodes three kinds of image, and the only difference between them is which parts of
    ///         the header they may use. The main image may have transforms and per-tile codes; the small images those
    ///         features need for their own data (a predictor mode per tile, a palette, a code index per tile) may not.
    ///         And a WebP's lossy alpha channel can be a headerless VP8L image whose green channel is the alpha.
    ///     </para>
    ///     <para>
    ///         Pixels are held as 32-bit ARGB, alpha in the top byte, because that is the layout the format's own
    ///         arithmetic is defined on: every transform and predictor works on four 8-bit channels packed this way.
    ///     </para>
    /// </summary>
    internal sealed class WebpLosslessDecoder
    {
        /// <summary>The byte every VP8L stream opens with.</summary>
        internal const byte Signature = 0x2F;

        /// <summary>The signature byte and the 32 bits of width, height, alpha hint and version after it.</summary>
        internal const int HeaderBytes = 5;

        private const int PredictorTransform = 0;
        private const int CrossColorTransform = 1;
        private const int SubtractGreenTransform = 2;
        private const int ColorIndexingTransform = 3;

        /// <summary>Literal values of the green, red, blue and alpha alphabets.</summary>
        private const int LiteralCount = 256;

        /// <summary>LZ77 length prefix symbols that follow the 256 green literals.</summary>
        private const int LengthPrefixCount = 24;

        /// <summary>LZ77 distance prefix symbols.</summary>
        private const int DistancePrefixCount = 40;

        /// <summary>Distance codes at or below this are short 2D offsets from <see cref="_distanceMap" />.</summary>
        private const int DistanceMapSize = 120;

        /// <summary>The largest colour cache VP8L permits, 2^11 entries.</summary>
        private const int MaxColorCacheBits = 11;

        /// <summary>Multiplier of the colour cache's hash (RFC 9649 section 3.6.3).</summary>
        private const uint ColorCacheMultiplier = 0x1E35A7BD;

        /// <summary>The order the code-length code's lengths are stored in: most likely to be used first.</summary>
        private static readonly int[] _codeLengthOrder =
            {17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15};

        /// <summary>
        ///     The 120 short distance codes as (dx, dy): the nearby pixels a back-reference most often points at, in the
        ///     order of how often. A code maps to dy rows up and dx columns left, so (0, 1) is the pixel directly above
        ///     and (-1, 1) the one above and to the right.
        /// </summary>
        private static readonly int[] _distanceMap =
        {
            0, 1, 1, 0, 1, 1, -1, 1, 0, 2, 2, 0, 1, 2, -1, 2,
            2, 1, -2, 1, 2, 2, -2, 2, 0, 3, 3, 0, 1, 3, -1, 3,
            3, 1, -3, 1, 2, 3, -2, 3, 3, 2, -3, 2, 0, 4, 4, 0,
            1, 4, -1, 4, 4, 1, -4, 1, 3, 3, -3, 3, 2, 4, -2, 4,
            4, 2, -4, 2, 0, 5, 3, 4, -3, 4, 4, 3, -4, 3, 5, 0,
            1, 5, -1, 5, 5, 1, -5, 1, 2, 5, -2, 5, 5, 2, -5, 2,
            4, 4, -4, 4, 3, 5, -3, 5, 5, 3, -5, 3, 0, 6, 6, 0,
            1, 6, -1, 6, 6, 1, -6, 1, 2, 6, -2, 6, 6, 2, -6, 2,
            4, 5, -4, 5, 5, 4, -5, 4, 3, 6, -3, 6, 6, 3, -6, 3,
            0, 7, 7, 0, 1, 7, -1, 7, 5, 5, -5, 5, 7, 1, -7, 1,
            4, 6, -4, 6, 6, 4, -6, 4, 2, 7, -2, 7, 7, 2, -7, 2,
            3, 7, -3, 7, 7, 3, -7, 3, 5, 6, -5, 6, 6, 5, -6, 5,
            8, 0, 4, 7, -4, 7, 7, 4, -7, 4, 8, 1, 8, 2, 6, 6,
            -6, 6, 8, 3, 5, 7, -5, 7, 7, 5, -7, 5, 8, 4, 6, 7,
            -6, 7, 7, 6, -7, 6, 8, 5, 7, 7, -7, 7, 8, 6, 8, 7
        };

        private readonly WebpLosslessBitReader _reader;

        private WebpLosslessDecoder(byte[] data, int offset, int length)
        {
            _reader = new WebpLosslessBitReader(data, offset, length);
        }

        /// <summary>
        ///     Reads a VP8L header without decoding anything: the image size, and whether the encoder said it used
        ///     alpha. That hint does not change how the pixels decode (they carry their alpha either way), but an
        ///     animation's compositing rules depend on it, the same as they do on a lossy frame having an alpha chunk.
        /// </summary>
        internal static void ReadHeader(byte[] data, int offset, int length, out int width, out int height,
            out bool hasAlpha)
        {
            if (length < HeaderBytes || data[offset] != Signature)
                throw new InvalidDataException("WebP lossless chunk does not begin with the VP8L signature.");

            var reader = new WebpLosslessBitReader(data, offset + 1, HeaderBytes - 1);
            width = (int) reader.ReadBits(14) + 1;
            height = (int) reader.ReadBits(14) + 1;
            hasAlpha = reader.ReadBits(1) == 1;
            var version = reader.ReadBits(3);
            if (version != 0)
                throw new InvalidDataException($"WebP lossless version {version} is not one this decoder knows.");
        }

        /// <summary>Decodes a complete VP8L chunk payload into ARGB pixels.</summary>
        internal static uint[] Decode(byte[] data, int offset, int length, int maxPixels, out int width,
            out int height)
        {
            ReadHeader(data, offset, length, out width, out height, out _);
            DecoderGuards.ValidateDimensions("WebP", width, height, maxPixels);

            var decoder = new WebpLosslessDecoder(data, offset + HeaderBytes, length - HeaderBytes);
            return decoder.DecodeImageStream(width, height, true);
        }

        /// <summary>
        ///     Decodes the headerless VP8L image a compressed alpha chunk carries, whose size is the picture's, and
        ///     returns its green channel, which is where the alpha values were put.
        /// </summary>
        internal static byte[] DecodeAlpha(byte[] data, int offset, int length, int width, int height)
        {
            var decoder = new WebpLosslessDecoder(data, offset, length);
            var argb = decoder.DecodeImageStream(width, height, true);

            var alpha = new byte[argb.Length];
            for (var i = 0; i < argb.Length; i++)
                alpha[i] = (byte) (argb[i] >> 8);
            return alpha;
        }

        /// <summary>Converts ARGB pixels into a <see cref="PixelBuffer" />'s RGBA bytes.</summary>
        internal static PixelBuffer ToPixelBuffer(uint[] argb, int width, int height)
        {
            var bytes = new byte[argb.Length * PixelBuffer.BytesPerPixel];
            for (int i = 0, o = 0; i < argb.Length; i++, o += PixelBuffer.BytesPerPixel)
            {
                var pixel = argb[i];
                bytes[o] = (byte) (pixel >> 16);
                bytes[o + 1] = (byte) (pixel >> 8);
                bytes[o + 2] = (byte) pixel;
                bytes[o + 3] = (byte) (pixel >> 24);
            }

            return new PixelBuffer(width, height, bytes);
        }

        /// <summary>
        ///     Decodes one image of the stream. <paramref name="isMainImage" /> is the main picture (or an alpha plane),
        ///     which alone may carry transforms and per-tile prefix codes; the images those features store their own
        ///     data in are decoded with it false.
        /// </summary>
        private uint[] DecodeImageStream(int width, int height, bool isMainImage)
        {
            var transforms = new List<Transform>();
            var codedWidth = width;

            if (isMainImage)
            {
                var seen = 0;
                while (_reader.ReadBits(1) == 1)
                {
                    var type = (int) _reader.ReadBits(2);
                    if ((seen & (1 << type)) != 0)
                        throw new InvalidDataException($"WebP lossless stream applies transform {type} twice.");

                    seen |= 1 << type;
                    transforms.Add(ReadTransform(type, ref codedWidth, height));
                }
            }

            var cacheBits = 0;
            if (_reader.ReadBits(1) == 1)
            {
                cacheBits = (int) _reader.ReadBits(4);
                if (cacheBits < 1 || cacheBits > MaxColorCacheBits)
                    throw new InvalidDataException($"WebP lossless colour cache of {cacheBits} bits is out of range.");
            }

            // Per-tile prefix codes: an image with a code-group index per tile, kept in the red and green channels.
            int[] groupImage = null;
            var groupBits = 0;
            var groupCount = 1;
            if (isMainImage && _reader.ReadBits(1) == 1)
            {
                groupBits = (int) _reader.ReadBits(3) + 2;
                var tiles = DecodeImageStream(SubSampleSize(codedWidth, groupBits), SubSampleSize(height, groupBits),
                    false);

                groupImage = new int[tiles.Length];
                for (var i = 0; i < tiles.Length; i++)
                {
                    groupImage[i] = (int) (tiles[i] >> 8) & 0xFFFF;
                    groupCount = Math.Max(groupCount, groupImage[i] + 1);
                }
            }

            var groups = ReadCodeGroups(groupCount, cacheBits, groupImage);
            var pixels = DecodePixels(codedWidth, height, groups, groupImage, groupBits, cacheBits);

            for (var i = transforms.Count - 1; i >= 0; i--)
                pixels = transforms[i].Inverse(pixels, height);

            return pixels;
        }

        /// <summary>Reads one transform's parameters, narrowing the coded width when it is palette packing.</summary>
        private Transform ReadTransform(int type, ref int codedWidth, int height)
        {
            var transform = new Transform {Type = type, Width = codedWidth};
            switch (type)
            {
                case PredictorTransform:
                case CrossColorTransform:
                    transform.Bits = (int) _reader.ReadBits(3) + 2;
                    transform.Data = DecodeImageStream(SubSampleSize(codedWidth, transform.Bits),
                        SubSampleSize(height, transform.Bits), false);
                    break;

                case ColorIndexingTransform:
                {
                    var colors = (int) _reader.ReadBits(8) + 1;
                    transform.Bits = colors > 16 ? 0 : colors > 4 ? 1 : colors > 2 ? 2 : 3;
                    var stored = DecodeImageStream(colors, 1, false);

                    // The palette is delta-coded, each channel of each entry relative to the entry before it, and
                    // padded with transparent black to every index the packing can express, which is what an index
                    // beyond the palette decodes to.
                    var palette = new uint[1 << (8 >> transform.Bits)];
                    palette[0] = stored[0];
                    for (var i = 1; i < colors; i++)
                        palette[i] = AddPixels(stored[i], palette[i - 1]);

                    transform.Data = palette;
                    codedWidth = SubSampleSize(codedWidth, transform.Bits);
                    break;
                }
            }

            return transform;
        }

        /// <summary>
        ///     Reads every group of five prefix codes. Groups the tile index never names are read and checked all the
        ///     same, since their bits sit in the stream between groups that are used, but are not kept.
        /// </summary>
        private WebpHuffmanTable[][] ReadCodeGroups(int groupCount, int cacheBits, int[] groupImage)
        {
            var used = new bool[groupCount];
            if (groupImage == null)
                used[0] = true;
            else
                foreach (var index in groupImage)
                    used[index] = true;

            var greenSize = LiteralCount + LengthPrefixCount + (cacheBits > 0 ? 1 << cacheBits : 0);
            var lengths = new int[Math.Max(greenSize, LiteralCount)];
            var groups = new WebpHuffmanTable[groupCount][];
            for (var g = 0; g < groupCount; g++)
            {
                var group = new[]
                {
                    ReadCode(greenSize, lengths),
                    ReadCode(LiteralCount, lengths),
                    ReadCode(LiteralCount, lengths),
                    ReadCode(LiteralCount, lengths),
                    ReadCode(DistancePrefixCount, lengths)
                };

                if (used[g])
                    groups[g] = group;
            }

            return groups;
        }

        /// <summary>Reads one prefix code over an alphabet of <paramref name="alphabetSize" /> symbols.</summary>
        private WebpHuffmanTable ReadCode(int alphabetSize, int[] lengths)
        {
            Array.Clear(lengths, 0, lengths.Length);

            if (_reader.ReadBits(1) == 1)
            {
                // A "simple" code: one or two symbols, each given a length of one. The first is stored in one bit or
                // eight; a symbol past the end of a small alphabet (the distance alphabet has 40) is dropped, which is
                // what libwebp does with it.
                var symbolCount = (int) _reader.ReadBits(1) + 1;
                var firstIsEightBits = _reader.ReadBits(1) == 1;
                lengths[_reader.ReadBits(firstIsEightBits ? 8 : 1)] = 1;
                if (symbolCount == 2)
                    lengths[_reader.ReadBits(8)] = 1;

                return WebpHuffmanTable.Build(lengths, alphabetSize);
            }

            // A "normal" code: its lengths are themselves prefix coded, by a code of 19 symbols whose own lengths
            // come first, three bits each, in an order chosen so that unused trailing ones can be left out.
            var codeLengthLengths = new int[_codeLengthOrder.Length];
            var stored = (int) _reader.ReadBits(4) + 4;
            for (var i = 0; i < stored; i++)
                codeLengthLengths[_codeLengthOrder[i]] = (int) _reader.ReadBits(3);

            var lengthCode = WebpHuffmanTable.Build(codeLengthLengths, codeLengthLengths.Length);

            // An optional cap on how many length tokens are read (counting repeat tokens as one each, as libwebp
            // does); every symbol past the last one read has length zero.
            var maxTokens = alphabetSize;
            if (_reader.ReadBits(1) == 1)
            {
                var tokenBits = 2 + 2 * (int) _reader.ReadBits(3);
                maxTokens = 2 + (int) _reader.ReadBits(tokenBits);
                if (maxTokens > alphabetSize)
                    throw new InvalidDataException(
                        $"WebP prefix code reads {maxTokens} lengths for an alphabet of {alphabetSize}.");
            }

            var previous = 8;
            var symbol = 0;
            while (symbol < alphabetSize && maxTokens-- > 0)
            {
                var token = lengthCode.ReadSymbol(_reader);
                if (token < 16)
                {
                    lengths[symbol++] = token;
                    if (token != 0)
                        previous = token;
                    continue;
                }

                // 16 repeats the last non-zero length 3-6 times; 17 and 18 write runs of zeros, 3-10 and 11-138.
                var repeat = token switch
                {
                    16 => 3 + (int) _reader.ReadBits(2),
                    17 => 3 + (int) _reader.ReadBits(3),
                    _ => 11 + (int) _reader.ReadBits(7)
                };
                if (symbol + repeat > alphabetSize)
                    throw new InvalidDataException("WebP prefix code lengths run past the end of the alphabet.");

                var value = token == 16 ? previous : 0;
                while (repeat-- > 0)
                    lengths[symbol++] = value;
            }

            return WebpHuffmanTable.Build(lengths, alphabetSize);
        }

        /// <summary>
        ///     Decodes the entropy-coded pixels: literals, LZ77 back-references, and colour cache hits, with the prefix
        ///     codes chosen per tile when the image has a tile index.
        /// </summary>
        private uint[] DecodePixels(int width, int height, WebpHuffmanTable[][] groups, int[] groupImage,
            int groupBits, int cacheBits)
        {
            var total = width * height;
            var pixels = new uint[total];
            var cache = cacheBits > 0 ? new uint[1 << cacheBits] : null;
            var cacheShift = 32 - cacheBits;
            var groupsWide = groupImage == null ? 0 : SubSampleSize(width, groupBits);
            var tileMask = groupImage == null ? -1 : (1 << groupBits) - 1;

            var position = 0;
            var x = 0;
            var y = 0;
            var group = groups[0];

            while (position < total)
            {
                if ((x & tileMask) == 0 && groupImage != null)
                    group = groups[groupImage[(y >> groupBits) * groupsWide + (x >> groupBits)]];

                var code = group[0].ReadSymbol(_reader);
                if (code < LiteralCount)
                {
                    var red = (uint) group[1].ReadSymbol(_reader);
                    var blue = (uint) group[2].ReadSymbol(_reader);
                    var alpha = (uint) group[3].ReadSymbol(_reader);
                    var pixel = (alpha << 24) | (red << 16) | ((uint) code << 8) | blue;
                    pixels[position++] = pixel;
                    if (cache != null)
                        cache[(ColorCacheMultiplier * pixel) >> cacheShift] = pixel;
                    if (++x == width)
                    {
                        x = 0;
                        y++;
                    }

                    continue;
                }

                if (code < LiteralCount + LengthPrefixCount)
                {
                    var length = PrefixValue(code - LiteralCount);
                    var distance = PlaneDistance(PrefixValue(group[4].ReadSymbol(_reader)), width);
                    if (distance > position || length > total - position)
                        throw new InvalidDataException("WebP lossless back-reference reaches outside the image.");

                    for (var i = 0; i < length; i++, position++)
                    {
                        var pixel = pixels[position - distance];
                        pixels[position] = pixel;
                        if (cache != null)
                            cache[(ColorCacheMultiplier * pixel) >> cacheShift] = pixel;
                    }

                    x += length;
                    while (x >= width)
                    {
                        x -= width;
                        y++;
                    }

                    // A copy can end partway through a tile, in which case the next pixel's tile was not looked up
                    // by the check at the top of the loop.
                    if ((x & tileMask) != 0 && groupImage != null && position < total)
                        group = groups[groupImage[(y >> groupBits) * groupsWide + (x >> groupBits)]];
                    continue;
                }

                var key = code - LiteralCount - LengthPrefixCount;
                if (cache == null || key >= cache.Length)
                    throw new InvalidDataException($"WebP lossless symbol {code} is outside the alphabet.");

                pixels[position++] = cache[key];
                if (++x == width)
                {
                    x = 0;
                    y++;
                }
            }

            return pixels;
        }

        /// <summary>
        ///     Turns a length or distance prefix symbol into its value: symbols 0-3 stand for 1-4 outright, and every
        ///     later pair of symbols covers a range twice as wide, with the offset inside it in extra bits.
        /// </summary>
        private int PrefixValue(int symbol)
        {
            if (symbol < 4)
                return symbol + 1;

            var extraBits = (symbol - 2) >> 1;
            var offset = (2 + (symbol & 1)) << extraBits;
            return offset + (int) _reader.ReadBits(extraBits) + 1;
        }

        /// <summary>
        ///     Maps a distance code to a distance in pixels. The first 120 codes are short 2D offsets that mean the same
        ///     neighbours at any image width; codes after that are plain linear distances, shifted down by 120.
        /// </summary>
        private static int PlaneDistance(int code, int width)
        {
            if (code > DistanceMapSize)
                return code - DistanceMapSize;

            var dx = _distanceMap[(code - 1) * 2];
            var dy = _distanceMap[(code - 1) * 2 + 1];
            var distance = dy * width + dx;
            return distance >= 1 ? distance : 1;
        }

        /// <summary>The size of a dimension once divided into tiles of 2^bits, rounding up.</summary>
        private static int SubSampleSize(int size, int bits)
        {
            return (size + (1 << bits) - 1) >> bits;
        }

        /// <summary>Adds two ARGB pixels channel by channel, each wrapping at 256.</summary>
        private static uint AddPixels(uint a, uint b)
        {
            var alphaGreen = (a & 0xFF00FF00u) + (b & 0xFF00FF00u);
            var redBlue = (a & 0x00FF00FFu) + (b & 0x00FF00FFu);
            return (alphaGreen & 0xFF00FF00u) | (redBlue & 0x00FF00FFu);
        }

        /// <summary>One transform as read from the stream, and how to undo it.</summary>
        private sealed class Transform
        {
            /// <summary>Which of the four transforms this is.</summary>
            internal int Type { get; init; }

            /// <summary>The image width this transform's inverse produces.</summary>
            internal int Width { get; init; }

            /// <summary>Tile size (predictor and colour transforms) or packing (palette), as a power of two.</summary>
            internal int Bits { get; set; }

            /// <summary>Per-tile modes or multipliers, or the palette.</summary>
            internal uint[] Data { get; set; }

            /// <summary>Undoes the transform.</summary>
            internal uint[] Inverse(uint[] pixels, int height)
            {
                switch (Type)
                {
                    case PredictorTransform:
                        InversePredictor(pixels, height);
                        return pixels;
                    case CrossColorTransform:
                        InverseCrossColor(pixels, height);
                        return pixels;
                    case SubtractGreenTransform:
                        for (var i = 0; i < pixels.Length; i++)
                        {
                            var green = (pixels[i] >> 8) & 0xFF;
                            pixels[i] = AddPixels(pixels[i], (green << 16) | green);
                        }

                        return pixels;
                    default:
                        return InverseColorIndexing(pixels, height);
                }
            }

            /// <summary>
            ///     Adds back what each pixel was predicted to be. In place, in raster order, because a pixel's predictor
            ///     only ever looks at neighbours already restored: left, above, above-left and above-right.
            /// </summary>
            private void InversePredictor(uint[] pixels, int height)
            {
                var width = Width;
                var tilesWide = SubSampleSize(width, Bits);

                // The first row has no row above it: the very first pixel is predicted as opaque black and every
                // other one from its left neighbour, whatever mode the tile asks for.
                pixels[0] = AddPixels(pixels[0], 0xFF000000u);
                for (var x = 1; x < width; x++)
                    pixels[x] = AddPixels(pixels[x], pixels[x - 1]);

                for (var y = 1; y < height; y++)
                {
                    var row = y * width;
                    var tileRow = (y >> Bits) * tilesWide;

                    // And the first column has no left neighbour, so it is predicted from above.
                    pixels[row] = AddPixels(pixels[row], pixels[row - width]);

                    for (var x = 1; x < width; x++)
                    {
                        var mode = (int) (Data[tileRow + (x >> Bits)] >> 8) & 0x0F;
                        var position = row + x;

                        // Above-right of the last column is the first pixel of the current row, which is simply
                        // what the next address along happens to hold.
                        pixels[position] = AddPixels(pixels[position], Predict(mode, pixels[position - 1],
                            pixels[position - width], pixels[position - width - 1], pixels[position - width + 1]));
                    }
                }
            }

            /// <summary>The 14 predictors of RFC 9649 section 4.1. Modes 14 and 15 are unused and predict black.</summary>
            private static uint Predict(int mode, uint left, uint top, uint topLeft, uint topRight)
            {
                switch (mode)
                {
                    case 1: return left;
                    case 2: return top;
                    case 3: return topRight;
                    case 4: return topLeft;
                    case 5: return Average2(Average2(left, topRight), top);
                    case 6: return Average2(left, topLeft);
                    case 7: return Average2(left, top);
                    case 8: return Average2(topLeft, top);
                    case 9: return Average2(top, topRight);
                    case 10: return Average2(Average2(left, topLeft), Average2(top, topRight));
                    case 11: return Select(left, top, topLeft);
                    case 12: return ClampAddSubtractFull(left, top, topLeft);
                    case 13: return ClampAddSubtractHalf(Average2(left, top), topLeft);
                    default: return 0xFF000000u;
                }
            }

            /// <summary>Channel-wise floor of the mean of two pixels.</summary>
            private static uint Average2(uint a, uint b)
            {
                return (((a ^ b) & 0xFEFEFEFEu) >> 1) + (a & b);
            }

            /// <summary>
            ///     Picks whichever of left and top is closer, by Manhattan distance over the four channels, to the
            ///     gradient estimate left + top - topLeft.
            /// </summary>
            private static uint Select(uint left, uint top, uint topLeft)
            {
                var towardLeft = 0;
                var towardTop = 0;
                for (var shift = 0; shift < 32; shift += 8)
                {
                    var l = (int) (left >> shift) & 0xFF;
                    var t = (int) (top >> shift) & 0xFF;
                    var tl = (int) (topLeft >> shift) & 0xFF;

                    // |estimate - left| is |top - topLeft|, and |estimate - top| is |left - topLeft|.
                    towardLeft += Math.Abs(t - tl);
                    towardTop += Math.Abs(l - tl);
                }

                return towardLeft < towardTop ? left : top;
            }

            private static uint ClampAddSubtractFull(uint a, uint b, uint c)
            {
                uint result = 0;
                for (var shift = 0; shift < 32; shift += 8)
                {
                    var value = (int) ((a >> shift) & 0xFF) + (int) ((b >> shift) & 0xFF) - (int) ((c >> shift) & 0xFF);
                    result |= (uint) Clamp(value) << shift;
                }

                return result;
            }

            private static uint ClampAddSubtractHalf(uint a, uint b)
            {
                uint result = 0;
                for (var shift = 0; shift < 32; shift += 8)
                {
                    var ac = (int) ((a >> shift) & 0xFF);
                    var bc = (int) ((b >> shift) & 0xFF);

                    // C's division, truncating toward zero, which is what the format is defined with.
                    result |= (uint) Clamp(ac + (ac - bc) / 2) << shift;
                }

                return result;
            }

            private static int Clamp(int value)
            {
                return value < 0 ? 0 : value > 255 ? 255 : value;
            }

            /// <summary>
            ///     Undoes the colour decorrelation: red gets back a multiple of green, and blue a multiple of green and
            ///     of the restored red, each multiplier per tile and each product a signed 3.5 fixed-point number.
            /// </summary>
            private void InverseCrossColor(uint[] pixels, int height)
            {
                var width = Width;
                var tilesWide = SubSampleSize(width, Bits);
                for (var y = 0; y < height; y++)
                {
                    var tileRow = (y >> Bits) * tilesWide;
                    for (var x = 0; x < width; x++)
                    {
                        var element = Data[tileRow + (x >> Bits)];
                        var greenToRed = (sbyte) element;
                        var greenToBlue = (sbyte) (element >> 8);
                        var redToBlue = (sbyte) (element >> 16);

                        var position = y * width + x;
                        var pixel = pixels[position];
                        var green = (sbyte) (pixel >> 8);
                        var red = (int) (pixel >> 16) & 0xFF;
                        var blue = (int) pixel & 0xFF;

                        red = (red + ((greenToRed * green) >> 5)) & 0xFF;
                        blue = (blue + ((greenToBlue * green) >> 5)) & 0xFF;
                        blue = (blue + ((redToBlue * (sbyte) red) >> 5)) & 0xFF;

                        pixels[position] = (pixel & 0xFF00FF00u) | ((uint) red << 16) | (uint) blue;
                    }
                }
            }

            /// <summary>
            ///     Replaces palette indices with colours, unpacking first when several indices share a pixel: with 16
            ///     colours or fewer, 2, 4 or 8 indices are packed into one pixel's green channel, lowest bits first.
            /// </summary>
            private uint[] InverseColorIndexing(uint[] pixels, int height)
            {
                var width = Width;
                var palette = Data;
                if (Bits == 0)
                {
                    for (var i = 0; i < pixels.Length; i++)
                        pixels[i] = palette[(pixels[i] >> 8) & 0xFF];
                    return pixels;
                }

                var packedWidth = SubSampleSize(width, Bits);
                var bitsPerIndex = 8 >> Bits;
                var indexMask = (1u << bitsPerIndex) - 1;
                var perPixelMask = (1 << Bits) - 1;
                var output = new uint[width * height];

                for (var y = 0; y < height; y++)
                {
                    uint packed = 0;
                    for (var x = 0; x < width; x++)
                    {
                        if ((x & perPixelMask) == 0)
                            packed = (pixels[y * packedWidth + (x >> Bits)] >> 8) & 0xFF;

                        output[y * width + x] = palette[packed & indexMask];
                        packed >>= bitsPerIndex;
                    }
                }

                return output;
            }
        }
    }
}
