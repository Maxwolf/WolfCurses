// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.IO;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     Decodes WebP's lossy bitstream: a single VP8 key frame (RFC 6386), the intra-only subset of a video codec.
    ///     <para>
    ///         The picture is cut into 16x16 macroblocks, each predicted from the reconstructed pixels above and to
    ///         its left (as a whole, or as sixteen 4x4 subblocks with their own directions), and corrected by a
    ///         residual stored as quantised 4x4 DCT coefficients. Every decision along the way is read through a
    ///         boolean arithmetic decoder whose probabilities depend on context: the neighbouring blocks' modes, and
    ///         whether neighbouring blocks had any coefficients. Once the frame is reconstructed the deblocking filter
    ///         smooths the block seams, and the YUV planes are converted to RGBA.
    ///     </para>
    ///     <para>
    ///         Intra prediction reads the reconstruction <b>before</b> deblocking (libwebp keeps the unfiltered top
    ///         row and left column for exactly this), so this decoder reconstructs the whole frame first and filters it
    ///         afterwards, in the same macroblock order, which comes to the same pixels.
    ///     </para>
    ///     <para>
    ///         Where libwebp and the RFC's description could be read differently, this follows libwebp, since libwebp is
    ///         what every browser shows and what the tests compare against.
    ///     </para>
    /// </summary>
    internal sealed class WebpLossyDecoder
    {
        /// <summary>The 3-byte frame tag and the 7-byte key-frame header (start code and dimensions).</summary>
        private const int FrameHeaderBytes = 10;

        private const int SegmentCount = 4;

        /// <summary>Block types, indexing the coefficient probabilities.</summary>
        private const int TypeYAfterY2 = 0;
        private const int TypeY2 = 1;
        private const int TypeChroma = 2;
        private const int TypeYWithDc = 3;

        /// <summary>Coefficients per macroblock: sixteen luma blocks, four of each chroma plane, 16 each.</summary>
        private const int CoefficientsPerMacroblock = 384;

        /// <summary>Stride of the luma work buffer: the left context column, 16 pixels, and 4 above-right.</summary>
        private const int LumaStride = 1 + 16 + 4;

        /// <summary>Stride of a chroma work buffer: the left context column and 8 pixels.</summary>
        private const int ChromaStride = 1 + 8;

        /// <summary>The coefficient band of each position in zigzag order, plus a sentinel for "after the last".</summary>
        private static readonly int[] _bands = {0, 1, 2, 3, 6, 4, 5, 6, 6, 6, 6, 6, 6, 6, 6, 7, 0};

        /// <summary>Zigzag scan order: the raster position of the n-th coefficient read.</summary>
        private static readonly int[] _zigzag = {0, 1, 4, 8, 5, 2, 3, 6, 9, 12, 13, 10, 7, 11, 14, 15};

        /// <summary>Extra-bit probabilities for DCT categories 3 to 6 (RFC 6386 section 13.2).</summary>
        private static readonly byte[][] _categoryProbs =
        {
            new byte[] {173, 148, 140},
            new byte[] {176, 155, 140, 135},
            new byte[] {180, 157, 141, 134, 130},
            new byte[] {254, 254, 243, 230, 196, 177, 153, 140, 133, 130, 129}
        };

        /// <summary>RFC 6386's subblock-mode tree: positive entries index the tree, the rest are negated modes.</summary>
        private static readonly int[] _subblockModeTree =
        {
            -Vp8Prediction.BDc, 2,
            -Vp8Prediction.BTm, 4,
            -Vp8Prediction.BVe, 6,
            8, 12,
            -Vp8Prediction.BHe, 10,
            -Vp8Prediction.BRd, -Vp8Prediction.BVr,
            -Vp8Prediction.BLd, 14,
            -Vp8Prediction.BVl, 16,
            -Vp8Prediction.BHd, -Vp8Prediction.BHu
        };

        private readonly byte[] _data;
        private readonly int _width;
        private readonly int _height;
        private readonly int _mbWidth;
        private readonly int _mbHeight;

        private Vp8BoolDecoder _header;
        private Vp8BoolDecoder[] _partitions;

        // Segmentation, filter and quantiser state from the frame header.
        private bool _useSegment;
        private bool _updateSegmentMap;
        private bool _absoluteDelta = true;
        private readonly int[] _segmentQuantizer = new int[SegmentCount];
        private readonly int[] _segmentFilterStrength = new int[SegmentCount];
        private readonly int[] _segmentProbs = {255, 255, 255};
        private bool _simpleFilter;
        private int _filterLevel;
        private int _sharpness;
        private bool _useLfDelta;
        private readonly int[] _refLfDelta = new int[4];
        private readonly int[] _modeLfDelta = new int[4];
        private int _filterType;
        private readonly int[][] _dequant = new int[SegmentCount][];
        private readonly byte[] _coeffProbs = new byte[Vp8Tables.DefaultCoeffProbs.Length];
        private bool _useSkipProb;
        private int _skipProb;

        // Reconstructed planes, padded to whole macroblocks.
        private readonly byte[] _y;
        private readonly byte[] _u;
        private readonly byte[] _v;
        private readonly int _yStride;
        private readonly int _uvStride;

        // Per-macroblock record kept for the loop filter.
        private readonly byte[] _mbSegment;
        private readonly bool[] _mbIsSubblock;
        private readonly bool[] _mbSkip;
        private readonly bool[] _mbHasCoefficients;

        // Mode and non-zero contexts: one entry per position along the macroblock row above, and one set to the left.
        private readonly byte[] _modesAbove;
        private readonly byte[] _modesLeft = new byte[4];
        private readonly bool[] _nzAboveY;
        private readonly bool[] _nzAboveU;
        private readonly bool[] _nzAboveV;
        private readonly bool[] _nzAboveDc;
        private readonly bool[] _nzLeftY = new bool[4];
        private readonly bool[] _nzLeftU = new bool[2];
        private readonly bool[] _nzLeftV = new bool[2];
        private bool _nzLeftDc;

        private WebpLossyDecoder(byte[] data, int width, int height)
        {
            _data = data;
            _width = width;
            _height = height;
            _mbWidth = (width + 15) >> 4;
            _mbHeight = (height + 15) >> 4;
            _yStride = _mbWidth * 16;
            _uvStride = _mbWidth * 8;
            _y = new byte[_yStride * _mbHeight * 16];
            _u = new byte[_uvStride * _mbHeight * 8];
            _v = new byte[_uvStride * _mbHeight * 8];

            var mbCount = _mbWidth * _mbHeight;
            _mbSegment = new byte[mbCount];
            _mbIsSubblock = new bool[mbCount];
            _mbSkip = new bool[mbCount];
            _mbHasCoefficients = new bool[mbCount];
            _modesAbove = new byte[_mbWidth * 4];
            _nzAboveY = new bool[_mbWidth * 4];
            _nzAboveU = new bool[_mbWidth * 2];
            _nzAboveV = new bool[_mbWidth * 2];
            _nzAboveDc = new bool[_mbWidth];
        }

        /// <summary>
        ///     Reads a VP8 frame header's dimensions, checking what libwebp checks before it will call the data VP8 at
        ///     all: a key frame, a known profile, a frame marked for display, a first partition that fits, the start
        ///     code, and a size that is not zero.
        /// </summary>
        internal static void ReadHeader(byte[] data, int offset, int length, out int width, out int height)
        {
            if (length < FrameHeaderBytes)
                throw new InvalidDataException("WebP lossy chunk is too short to hold a VP8 frame header.");

            var tag = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
            if ((tag & 1) != 0)
                throw new InvalidDataException(
                    "WebP lossy chunk holds a VP8 interframe; a WebP image is always a single key frame.");
            if (((tag >> 1) & 7) > 3)
                throw new InvalidDataException($"WebP lossy chunk uses unknown VP8 profile {(tag >> 1) & 7}.");
            if (((tag >> 4) & 1) == 0)
                throw new InvalidDataException("WebP lossy chunk's frame is marked as not for display.");
            if (tag >> 5 >= length)
                throw new InvalidDataException("WebP lossy chunk's first partition is larger than the chunk.");
            if (data[offset + 3] != 0x9D || data[offset + 4] != 0x01 || data[offset + 5] != 0x2A)
                throw new InvalidDataException("WebP lossy chunk lacks the VP8 key-frame start code.");

            // The top two bits of each are an upscaling hint for a video player; a decoder outputs the coded size.
            width = (data[offset + 6] | (data[offset + 7] << 8)) & 0x3FFF;
            height = (data[offset + 8] | (data[offset + 9] << 8)) & 0x3FFF;
            if (width == 0 || height == 0)
                throw new InvalidDataException($"WebP lossy image declares an empty {width}x{height} size.");
        }

        /// <summary>
        ///     Decodes a VP8 chunk's payload to RGBA. <paramref name="alpha" /> is the alpha plane from an ALPH chunk,
        ///     or null for an opaque picture.
        /// </summary>
        internal static PixelBuffer Decode(byte[] data, int offset, int length, int maxPixels, byte[] alpha)
        {
            ReadHeader(data, offset, length, out var width, out var height);
            DecoderGuards.ValidateDimensions("WebP", width, height, maxPixels);

            var decoder = new WebpLossyDecoder(data, width, height);
            decoder.ParseHeaders(offset, length);
            decoder.DecodeMacroblocks();
            decoder.Filter();

            var rgba = WebpYuvConverter.ToRgba(decoder._y, decoder._yStride, decoder._u, decoder._v,
                decoder._uvStride, width, height, alpha);
            return new PixelBuffer(width, height, rgba);
        }

        /// <summary>Reads the frame header from the first partition and sets up the token partitions after it.</summary>
        private void ParseHeaders(int offset, int length)
        {
            var tag = _data[offset] | (_data[offset + 1] << 8) | (_data[offset + 2] << 16);
            var firstPartitionLength = tag >> 5;
            var firstPartitionStart = offset + FrameHeaderBytes;
            var end = offset + length;
            if (firstPartitionStart + firstPartitionLength > end)
                throw new InvalidDataException("WebP lossy chunk's first partition runs past its end.");

            _header = new Vp8BoolDecoder(_data, firstPartitionStart, firstPartitionLength);
            var br = _header;

            br.ReadFlag(); // colour space: only one is defined
            br.ReadFlag(); // clamping type: the decoder clamps regardless

            // Segmentation: up to four groups of macroblocks with their own quantiser and filter strength.
            _useSegment = br.ReadFlag();
            if (_useSegment)
            {
                _updateSegmentMap = br.ReadFlag();
                if (br.ReadFlag())
                {
                    _absoluteDelta = br.ReadFlag();
                    for (var s = 0; s < SegmentCount; s++)
                        _segmentQuantizer[s] = br.ReadFlag() ? br.ReadSignedLiteral(7) : 0;
                    for (var s = 0; s < SegmentCount; s++)
                        _segmentFilterStrength[s] = br.ReadFlag() ? br.ReadSignedLiteral(6) : 0;
                }

                if (_updateSegmentMap)
                    for (var s = 0; s < _segmentProbs.Length; s++)
                        _segmentProbs[s] = br.ReadFlag() ? br.ReadLiteral(8) : 255;
            }

            if (br.IsPastEnd)
                throw new InvalidDataException("WebP lossy segment header is cut off.");

            _simpleFilter = br.ReadFlag();
            _filterLevel = br.ReadLiteral(6);
            _sharpness = br.ReadLiteral(3);
            _useLfDelta = br.ReadFlag();
            if (_useLfDelta && br.ReadFlag())
            {
                for (var i = 0; i < _refLfDelta.Length; i++)
                    if (br.ReadFlag())
                        _refLfDelta[i] = br.ReadSignedLiteral(6);
                for (var i = 0; i < _modeLfDelta.Length; i++)
                    if (br.ReadFlag())
                        _modeLfDelta[i] = br.ReadSignedLiteral(6);
            }

            // libwebp turns filtering off for the whole frame when the frame-level strength is zero, whatever the
            // segments say, and so does this.
            _filterType = _filterLevel == 0 ? 0 : _simpleFilter ? 1 : 2;
            if (br.IsPastEnd)
                throw new InvalidDataException("WebP lossy filter header is cut off.");

            ParsePartitions(firstPartitionStart + firstPartitionLength, end);
            ParseQuantizers();

            br.ReadFlag(); // "refresh entropy probabilities": meaningless with only one frame

            var defaults = Vp8Tables.DefaultCoeffProbs;
            var updates = Vp8Tables.CoeffUpdateProbs;
            for (var i = 0; i < _coeffProbs.Length; i++)
                _coeffProbs[i] = br.ReadBit(updates[i]) ? (byte) br.ReadLiteral(8) : defaults[i];

            _useSkipProb = br.ReadFlag();
            if (_useSkipProb)
                _skipProb = br.ReadLiteral(8);
        }

        /// <summary>
        ///     The coefficient data is split into 1, 2, 4 or 8 partitions, macroblock rows taking turns, so that a
        ///     decoder could work on several rows at once. All but the last carry a 3-byte size ahead of the data.
        /// </summary>
        private void ParsePartitions(int start, int end)
        {
            var count = 1 << _header.ReadLiteral(2);
            var sizesLength = 3 * (count - 1);
            if (start + sizesLength > end)
                throw new InvalidDataException("WebP lossy partition table runs past the end of the chunk.");

            _partitions = new Vp8BoolDecoder[count];
            var at = start + sizesLength;
            for (var p = 0; p < count - 1; p++)
            {
                var size = _data[start + p * 3] | (_data[start + p * 3 + 1] << 8) | (_data[start + p * 3 + 2] << 16);
                size = Math.Min(size, end - at);
                _partitions[p] = new Vp8BoolDecoder(_data, at, size);
                at += size;
            }

            if (at >= end)
                throw new InvalidDataException("WebP lossy chunk ends before its last coefficient partition.");

            _partitions[count - 1] = new Vp8BoolDecoder(_data, at, end - at);
        }

        /// <summary>
        ///     The base quantiser index, five optional deltas for the different coefficient kinds, and from those a
        ///     dequantisation factor set per segment.
        /// </summary>
        private void ParseQuantizers()
        {
            var br = _header;
            var baseQ = br.ReadLiteral(7);
            var dqY1Dc = br.ReadFlag() ? br.ReadSignedLiteral(4) : 0;
            var dqY2Dc = br.ReadFlag() ? br.ReadSignedLiteral(4) : 0;
            var dqY2Ac = br.ReadFlag() ? br.ReadSignedLiteral(4) : 0;
            var dqUvDc = br.ReadFlag() ? br.ReadSignedLiteral(4) : 0;
            var dqUvAc = br.ReadFlag() ? br.ReadSignedLiteral(4) : 0;

            for (var s = 0; s < SegmentCount; s++)
            {
                int q;
                if (_useSegment)
                {
                    q = _segmentQuantizer[s];
                    if (!_absoluteDelta)
                        q += baseQ;
                }
                else if (s > 0)
                {
                    _dequant[s] = _dequant[0];
                    continue;
                }
                else
                {
                    q = baseQ;
                }

                var dc = Vp8Tables.DcTable;
                var ac = Vp8Tables.AcTable;

                // Layout: Y1 dc, Y1 ac, Y2 dc, Y2 ac, UV dc, UV ac. The Y2 and chroma adjustments are RFC 6386's
                // (section 14.1, and dixie.c); 155/100 is computed as libwebp does, which is exact over the range.
                var y2Ac = (ac[Clamp(q + dqY2Ac, 127)] * 101581) >> 16;
                _dequant[s] = new[]
                {
                    dc[Clamp(q + dqY1Dc, 127)],
                    ac[Clamp(q, 127)],
                    dc[Clamp(q + dqY2Dc, 127)] * 2,
                    y2Ac < 8 ? 8 : y2Ac,
                    dc[Clamp(q + dqUvDc, 117)],
                    ac[Clamp(q + dqUvAc, 127)]
                };
            }
        }

        /// <summary>Reads modes and coefficients for every macroblock and reconstructs each as it goes.</summary>
        private void DecodeMacroblocks()
        {
            var coeffs = new short[CoefficientsPerMacroblock];
            var modes = new byte[_mbWidth * 17]; // per macroblock: the 16x16 mode or 16 subblock modes, then chroma
            var luma = new byte[LumaStride * 17];
            var chromaU = new byte[ChromaStride * 9];
            var chromaV = new byte[ChromaStride * 9];

            for (var mbY = 0; mbY < _mbHeight; mbY++)
            {
                // Each row's modes come out of the first partition, all of them ahead of the row's coefficients.
                Array.Clear(_modesLeft, 0, _modesLeft.Length);
                for (var mbX = 0; mbX < _mbWidth; mbX++)
                    ParseModes(mbX, mbY, modes);
                if (_header.IsPastEnd)
                    throw new InvalidDataException("WebP lossy data ends partway through the macroblock modes.");

                Array.Clear(_nzLeftY, 0, _nzLeftY.Length);
                Array.Clear(_nzLeftU, 0, _nzLeftU.Length);
                Array.Clear(_nzLeftV, 0, _nzLeftV.Length);
                _nzLeftDc = false;

                var tokens = _partitions[mbY & (_partitions.Length - 1)];
                for (var mbX = 0; mbX < _mbWidth; mbX++)
                {
                    var index = mbY * _mbWidth + mbX;
                    ParseResiduals(mbX, index, tokens, coeffs);
                    if (tokens.IsPastEnd)
                        throw new InvalidDataException("WebP lossy data ends partway through the coefficients.");

                    Reconstruct(mbX, mbY, index, modes, coeffs, luma, chromaU, chromaV);
                }
            }
        }

        /// <summary>
        ///     Reads one macroblock's segment, skip flag and prediction modes (keyframe trees and probabilities, RFC
        ///     6386 sections 11 and 19.3). Modes land in <paramref name="modes" />: entry 16 holds chroma's, entry 0 the
        ///     16x16 mode, and for a subblock-predicted macroblock entries 0-15 hold the sixteen subblock modes.
        /// </summary>
        private void ParseModes(int mbX, int mbY, byte[] modes)
        {
            var br = _header;
            var index = mbY * _mbWidth + mbX;
            var at = mbX * 17;

            if (_updateSegmentMap)
                _mbSegment[index] = (byte) (!br.ReadBit(_segmentProbs[0])
                    ? br.ReadBit(_segmentProbs[1]) ? 1 : 0
                    : br.ReadBit(_segmentProbs[2]) ? 3 : 2);
            else
                _mbSegment[index] = 0;

            // "No coefficients at all": read with the modes, acted on with the coefficients.
            _mbSkip[index] = _useSkipProb && br.ReadBit(_skipProb);

            var isSubblock = !br.ReadBit(145);
            _mbIsSubblock[index] = isSubblock;
            if (!isSubblock)
            {
                var mode = br.ReadBit(156)
                    ? br.ReadBit(128) ? Vp8Prediction.TmPred : Vp8Prediction.HPred
                    : br.ReadBit(163) ? Vp8Prediction.VPred : Vp8Prediction.DcPred;
                modes[at] = (byte) mode;

                // Neighbouring subblocks see a 16x16 macroblock as sixteen subblocks of the equivalent mode.
                var implied = mode switch
                {
                    Vp8Prediction.VPred => Vp8Prediction.BVe,
                    Vp8Prediction.HPred => Vp8Prediction.BHe,
                    Vp8Prediction.TmPred => Vp8Prediction.BTm,
                    _ => Vp8Prediction.BDc
                };
                for (var i = 0; i < 4; i++)
                {
                    _modesAbove[mbX * 4 + i] = (byte) implied;
                    _modesLeft[i] = (byte) implied;
                }
            }
            else
            {
                var probs = Vp8Tables.KfBModeProbs;
                for (var y = 0; y < 4; y++)
                {
                    int left = _modesLeft[y];
                    for (var x = 0; x < 4; x++)
                    {
                        var above = _modesAbove[mbX * 4 + x];
                        var contextAt = (above * Vp8Tables.BModeCount + left) * Vp8Tables.BModeProbCount;
                        var node = 0;
                        do
                        {
                            node = _subblockModeTree[node + (br.ReadBit(probs[contextAt + (node >> 1)]) ? 1 : 0)];
                        } while (node > 0);

                        var mode = -node;
                        modes[at + y * 4 + x] = (byte) mode;
                        _modesAbove[mbX * 4 + x] = (byte) mode;
                        left = mode;
                    }

                    _modesLeft[y] = (byte) left;
                }
            }

            modes[at + 16] = (byte) (!br.ReadBit(142) ? Vp8Prediction.DcPred
                : !br.ReadBit(114) ? Vp8Prediction.VPred
                : br.ReadBit(183) ? Vp8Prediction.TmPred
                : Vp8Prediction.HPred);
        }

        /// <summary>
        ///     Reads one macroblock's coefficients into <paramref name="coeffs" />, dequantised, and records whether it
        ///     had any, which the loop filter wants to know.
        /// </summary>
        private void ParseResiduals(int mbX, int index, Vp8BoolDecoder br, short[] coeffs)
        {
            Array.Clear(coeffs, 0, coeffs.Length);
            var isSubblock = _mbIsSubblock[index];
            if (_mbSkip[index])
            {
                for (var i = 0; i < 4; i++)
                {
                    _nzAboveY[mbX * 4 + i] = false;
                    _nzLeftY[i] = false;
                }

                for (var i = 0; i < 2; i++)
                {
                    _nzAboveU[mbX * 2 + i] = _nzAboveV[mbX * 2 + i] = false;
                    _nzLeftU[i] = _nzLeftV[i] = false;
                }

                // A skipped subblock macroblock has no Y2 block, so it leaves the Y2 context as it found it.
                if (!isSubblock)
                    _nzAboveDc[mbX] = _nzLeftDc = false;

                _mbHasCoefficients[index] = false;
                return;
            }

            var dq = _dequant[_mbSegment[index]];
            var anyNonZero = false;
            int first;
            int yType;

            if (!isSubblock)
            {
                // The sixteen luma DC values travel together as one more 4x4 block, Y2, which goes through a
                // Walsh-Hadamard transform into the DC slot of each luma block.
                var dc = new short[16];
                var context = (_nzAboveDc[mbX] ? 1 : 0) + (_nzLeftDc ? 1 : 0);
                var nz = ReadCoefficients(br, TypeY2, context, dq[2], dq[3], 0, dc, 0);
                _nzAboveDc[mbX] = _nzLeftDc = nz > 0;

                if (nz > 1)
                {
                    Vp8Transform.InverseWht(dc, coeffs);
                }
                else
                {
                    var dc0 = (short) ((dc[0] + 3) >> 3);
                    for (var i = 0; i < 256; i += 16)
                        coeffs[i] = dc0;
                }

                first = 1;
                yType = TypeYAfterY2;
            }
            else
            {
                first = 0;
                yType = TypeYWithDc;
            }

            for (var y = 0; y < 4; y++)
            for (var x = 0; x < 4; x++)
            {
                var context = (_nzAboveY[mbX * 4 + x] ? 1 : 0) + (_nzLeftY[y] ? 1 : 0);
                var block = (y * 4 + x) * 16;
                var nz = ReadCoefficients(br, yType, context, dq[0], dq[1], first, coeffs, block);
                var flag = nz > first;
                _nzAboveY[mbX * 4 + x] = flag;
                _nzLeftY[y] = flag;
                anyNonZero |= nz > 1 || coeffs[block] != 0;
            }

            anyNonZero |= ReadChroma(br, mbX, dq, coeffs, 256, _nzAboveU, _nzLeftU);
            anyNonZero |= ReadChroma(br, mbX, dq, coeffs, 320, _nzAboveV, _nzLeftV);

            _mbHasCoefficients[index] = anyNonZero;
        }

        /// <summary>Reads one chroma plane's four blocks; true when any has a coefficient.</summary>
        private bool ReadChroma(Vp8BoolDecoder br, int mbX, int[] dq, short[] coeffs, int start, bool[] above,
            bool[] left)
        {
            var any = false;
            for (var y = 0; y < 2; y++)
            for (var x = 0; x < 2; x++)
            {
                var context = (above[mbX * 2 + x] ? 1 : 0) + (left[y] ? 1 : 0);
                var block = start + (y * 2 + x) * 16;
                var nz = ReadCoefficients(br, TypeChroma, context, dq[4], dq[5], 0, coeffs, block);
                above[mbX * 2 + x] = left[y] = nz > 0;
                any |= nz > 1 || coeffs[block] != 0;
            }

            return any;
        }

        /// <summary>
        ///     Reads one block's tokens (RFC 6386 section 13), writing dequantised coefficients in raster order, and
        ///     returns one past the position of the last token read, which is what the neighbouring blocks' contexts
        ///     are made from. This follows libwebp's GetCoeffs, including that a run of zeros reaching the end of the
        ///     block counts as reaching position 16.
        /// </summary>
        private int ReadCoefficients(Vp8BoolDecoder br, int type, int context, int dcFactor, int acFactor, int n,
            short[] output, int at)
        {
            var probs = _coeffProbs;
            var typeBase = type * Vp8Tables.BandCount;
            var p = ProbsAt(typeBase + _bands[n], context);

            for (; n < 16; n++)
            {
                if (!br.ReadBit(probs[p]))
                    return n; // end of block

                while (!br.ReadBit(probs[p + 1]))
                {
                    p = ProbsAt(typeBase + _bands[++n], 0);
                    if (n == 16)
                        return 16;
                }

                int value;
                int nextContext;
                if (!br.ReadBit(probs[p + 2]))
                {
                    value = 1;
                    nextContext = 1;
                }
                else
                {
                    value = ReadLargeValue(br, probs, p);
                    nextContext = 2;
                }

                var factor = n > 0 ? acFactor : dcFactor;
                output[at + _zigzag[n]] = (short) ((br.ReadBit(128) ? -value : value) * factor);
                p = ProbsAt(typeBase + _bands[n + 1], nextContext);
            }

            return 16;
        }

        /// <summary>The token tree below "larger than one": 2, 3, 4, or one of six ranges with extra bits.</summary>
        private static int ReadLargeValue(Vp8BoolDecoder br, byte[] probs, int p)
        {
            if (!br.ReadBit(probs[p + 3]))
            {
                if (!br.ReadBit(probs[p + 4]))
                    return 2;
                return 3 + (br.ReadBit(probs[p + 5]) ? 1 : 0);
            }

            if (!br.ReadBit(probs[p + 6]))
            {
                if (!br.ReadBit(probs[p + 7]))
                    return 5 + (br.ReadBit(159) ? 1 : 0); // category 1: 5-6

                var v = 7 + 2 * (br.ReadBit(165) ? 1 : 0); // category 2: 7-10
                return v + (br.ReadBit(145) ? 1 : 0);
            }

            var high = br.ReadBit(probs[p + 8]) ? 1 : 0;
            var low = br.ReadBit(probs[p + 9 + high]) ? 1 : 0;
            var category = 2 * high + low; // categories 3-6: 11-18, 19-34, 35-66, 67-2048
            var extra = 0;
            foreach (var probability in _categoryProbs[category])
                extra = extra + extra + (br.ReadBit(probability) ? 1 : 0);
            return extra + 3 + (8 << category);
        }

        /// <summary>Where the 11 probabilities for a band (already offset by type) and context start.</summary>
        private static int ProbsAt(int typeAndBand, int context)
        {
            return (typeAndBand * Vp8Tables.ContextCount + context) * Vp8Tables.TokenProbCount;
        }

        /// <summary>
        ///     Predicts one macroblock and adds its residual, in work buffers laid out with the neighbouring pixels
        ///     around them, then copies the result into the planes.
        /// </summary>
        private void Reconstruct(int mbX, int mbY, int index, byte[] modes, short[] coeffs, byte[] luma,
            byte[] chromaU, byte[] chromaV)
        {
            var at = mbX * 17;

            // Luma context. Above the picture the format substitutes 127, left of it 129; the corner is 127 on the
            // top row and 129 down the left edge otherwise, as libwebp lays it out.
            FillContext(_y, _yStride, mbX, mbY, 16, luma, LumaStride);
            if (mbY > 0)
            {
                // Above-right of the macroblock: the next macroblock's bottom row, or past the right edge, the last
                // pixel above repeated.
                var above = (mbY * 16 - 1) * _yStride + mbX * 16;
                for (var i = 0; i < 4; i++)
                    luma[17 + i] = mbX < _mbWidth - 1 ? _y[above + 16 + i] : _y[above + 15];
            }
            else
            {
                for (var i = 0; i < 4; i++)
                    luma[17 + i] = 127;
            }

            var origin = LumaStride + 1;
            if (_mbIsSubblock[index])
            {
                // Subblocks on the right edge use the macroblock's above-right pixels at every row, since the real
                // ones (in the next macroblock) are not decoded yet.
                for (var row = 4; row <= 12; row += 4)
                for (var i = 0; i < 4; i++)
                    luma[row * LumaStride + 17 + i] = luma[17 + i];

                for (var n = 0; n < 16; n++)
                {
                    var block = origin + (n >> 2) * 4 * LumaStride + (n & 3) * 4;
                    Vp8Prediction.PredictSubblock(modes[at + n], luma, block, LumaStride);
                    Vp8Transform.InverseDctAdd(coeffs, n * 16, luma, block, LumaStride);
                }
            }
            else
            {
                Vp8Prediction.PredictBlock(modes[at], luma, origin, LumaStride, 16, mbY > 0, mbX > 0);
                for (var n = 0; n < 16; n++)
                    Vp8Transform.InverseDctAdd(coeffs, n * 16, luma,
                        origin + (n >> 2) * 4 * LumaStride + (n & 3) * 4, LumaStride);
            }

            for (var row = 0; row < 16; row++)
                Buffer.BlockCopy(luma, origin + row * LumaStride, _y, (mbY * 16 + row) * _yStride + mbX * 16, 16);

            ReconstructChroma(_u, chromaU, mbX, mbY, modes[at + 16], coeffs, 256);
            ReconstructChroma(_v, chromaV, mbX, mbY, modes[at + 16], coeffs, 320);
        }

        private void ReconstructChroma(byte[] plane, byte[] work, int mbX, int mbY, int mode, short[] coeffs,
            int start)
        {
            FillContext(plane, _uvStride, mbX, mbY, 8, work, ChromaStride);
            var origin = ChromaStride + 1;
            Vp8Prediction.PredictBlock(mode, work, origin, ChromaStride, 8, mbY > 0, mbX > 0);
            for (var n = 0; n < 4; n++)
                Vp8Transform.InverseDctAdd(coeffs, start + n * 16, work,
                    origin + (n >> 1) * 4 * ChromaStride + (n & 1) * 4, ChromaStride);

            for (var row = 0; row < 8; row++)
                Buffer.BlockCopy(work, origin + row * ChromaStride, plane, (mbY * 8 + row) * _uvStride + mbX * 8, 8);
        }

        /// <summary>Lays out the row above, the column to the left and the corner around a work buffer.</summary>
        private static void FillContext(byte[] plane, int stride, int mbX, int mbY, int size, byte[] work,
            int workStride)
        {
            var x0 = mbX * size;
            var y0 = mbY * size;

            if (mbY > 0)
            {
                Buffer.BlockCopy(plane, (y0 - 1) * stride + x0, work, 1, size);
                work[0] = mbX > 0 ? plane[(y0 - 1) * stride + x0 - 1] : (byte) 129;
            }
            else
            {
                for (var i = 0; i <= size; i++)
                    work[i] = 127;
            }

            for (var row = 0; row < size; row++)
                work[(row + 1) * workStride] = mbX > 0 ? plane[(y0 + row) * stride + x0 - 1] : (byte) 129;
        }

        /// <summary>
        ///     Runs the loop filter over the whole frame in macroblock order: each macroblock's left edge, its inner
        ///     vertical edges, its top edge, then its inner horizontal edges.
        /// </summary>
        private void Filter()
        {
            if (_filterType == 0)
                return;

            // Per segment and per "is subblock-predicted": limit, interior limit, high-variance threshold.
            var limits = new int[SegmentCount * 2];
            var interiors = new int[SegmentCount * 2];
            var hevs = new int[SegmentCount * 2];
            for (var s = 0; s < SegmentCount; s++)
            {
                var baseLevel = _filterLevel;
                if (_useSegment)
                {
                    baseLevel = _segmentFilterStrength[s];
                    if (!_absoluteDelta)
                        baseLevel += _filterLevel;
                }

                for (var sub = 0; sub <= 1; sub++)
                {
                    var level = baseLevel;
                    if (_useLfDelta)
                    {
                        level += _refLfDelta[0]; // intra frame
                        if (sub == 1)
                            level += _modeLfDelta[0]; // subblock prediction
                    }

                    level = Clamp(level, 63);
                    var slot = s * 2 + sub;
                    if (level == 0)
                        continue; // limit 0: no filtering

                    var interior = level;
                    if (_sharpness > 0)
                    {
                        interior >>= _sharpness > 4 ? 2 : 1;
                        if (interior > 9 - _sharpness)
                            interior = 9 - _sharpness;
                    }

                    if (interior < 1)
                        interior = 1;

                    interiors[slot] = interior;
                    limits[slot] = 2 * level + interior;
                    hevs[slot] = level >= 40 ? 2 : level >= 15 ? 1 : 0;
                }
            }

            for (var mbY = 0; mbY < _mbHeight; mbY++)
            for (var mbX = 0; mbX < _mbWidth; mbX++)
            {
                var index = mbY * _mbWidth + mbX;
                var sub = _mbIsSubblock[index];
                var slot = _mbSegment[index] * 2 + (sub ? 1 : 0);
                var limit = limits[slot];
                if (limit == 0)
                    continue;

                var inner = sub || _mbHasCoefficients[index];
                var y = mbY * 16 * _yStride + mbX * 16;

                if (_filterType == 1)
                {
                    if (mbX > 0)
                        Vp8LoopFilter.SimpleEdge(_y, y, 1, _yStride, 16, limit + 4);
                    if (inner)
                        for (var i = 4; i < 16; i += 4)
                            Vp8LoopFilter.SimpleEdge(_y, y + i, 1, _yStride, 16, limit);
                    if (mbY > 0)
                        Vp8LoopFilter.SimpleEdge(_y, y, _yStride, 1, 16, limit + 4);
                    if (inner)
                        for (var i = 4; i < 16; i += 4)
                            Vp8LoopFilter.SimpleEdge(_y, y + i * _yStride, _yStride, 1, 16, limit);
                    continue;
                }

                var interior = interiors[slot];
                var hev = hevs[slot];
                var uv = mbY * 8 * _uvStride + mbX * 8;

                if (mbX > 0)
                {
                    Vp8LoopFilter.MacroblockEdge(_y, y, 1, _yStride, 16, limit + 4, interior, hev);
                    Vp8LoopFilter.MacroblockEdge(_u, uv, 1, _uvStride, 8, limit + 4, interior, hev);
                    Vp8LoopFilter.MacroblockEdge(_v, uv, 1, _uvStride, 8, limit + 4, interior, hev);
                }

                if (inner)
                {
                    for (var i = 4; i < 16; i += 4)
                        Vp8LoopFilter.SubblockEdge(_y, y + i, 1, _yStride, 16, limit, interior, hev);
                    Vp8LoopFilter.SubblockEdge(_u, uv + 4, 1, _uvStride, 8, limit, interior, hev);
                    Vp8LoopFilter.SubblockEdge(_v, uv + 4, 1, _uvStride, 8, limit, interior, hev);
                }

                if (mbY > 0)
                {
                    Vp8LoopFilter.MacroblockEdge(_y, y, _yStride, 1, 16, limit + 4, interior, hev);
                    Vp8LoopFilter.MacroblockEdge(_u, uv, _uvStride, 1, 8, limit + 4, interior, hev);
                    Vp8LoopFilter.MacroblockEdge(_v, uv, _uvStride, 1, 8, limit + 4, interior, hev);
                }

                if (inner)
                {
                    for (var i = 4; i < 16; i += 4)
                        Vp8LoopFilter.SubblockEdge(_y, y + i * _yStride, _yStride, 1, 16, limit, interior, hev);
                    Vp8LoopFilter.SubblockEdge(_u, uv + 4 * _uvStride, _uvStride, 1, 8, limit, interior, hev);
                    Vp8LoopFilter.SubblockEdge(_v, uv + 4 * _uvStride, _uvStride, 1, 8, limit, interior, hev);
                }
            }
        }

        private static int Clamp(int value, int max)
        {
            return value < 0 ? 0 : value > max ? max : value;
        }
    }
}
