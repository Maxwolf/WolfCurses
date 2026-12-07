// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.IO;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     Decodes WebP images: lossy (VP8), lossless (VP8L), lossy with an alpha channel, and animation.
    ///     <para>
    ///         A WebP file is a RIFF container around one of two unrelated codecs. The simple form holds a single
    ///         <c>VP8 </c> chunk (a key frame of the VP8 video codec, see <see cref="WebpLossyDecoder" />) or a single
    ///         <c>VP8L</c> chunk (a lossless format of its own, see <see cref="WebpLosslessDecoder" />). The extended
    ///         form opens with a <c>VP8X</c> chunk giving the canvas size and feature flags, and can add an <c>ALPH</c>
    ///         chunk with transparency for a lossy image, metadata chunks this decoder steps over, and animation: an
    ///         <c>ANMF</c> chunk per frame, each holding its own small lossy or lossless image and where it goes.
    ///     </para>
    ///     <para>
    ///         <b>The output is libwebp's, to the bit.</b> Lossless decoding is exact by nature, and so is VP8, but
    ///         turning VP8's YUV into RGB is not specified anywhere, and nor is all of animation compositing. For both,
    ///         this does what libwebp does (its chroma upsampler and colour conversion, and its WebPAnimDecoder's
    ///         blending arithmetic and rules), because libwebp is what browsers show, and because it makes the tests'
    ///         comparison against libwebp an exact one.
    ///     </para>
    ///     <para>
    ///         As with <see cref="GifDecoder" />, <see cref="Decode" /> answers with one still picture, the first frame,
    ///         and <see cref="DecodeFrames(Stream)" /> hands back every frame with its delay. Instances hold no decode
    ///         state and may be shared across threads.
    ///     </para>
    /// </summary>
    /// <seealso cref="BuiltInImageDecoder" />
    public sealed class WebpDecoder : IImageDecoder
    {
        /// <summary>"RIFF", the size, and "WEBP".</summary>
        private const int RiffHeaderBytes = 12;

        /// <summary>A chunk's four-character code and its 32-bit size.</summary>
        private const int ChunkHeaderBytes = 8;

        /// <summary>The VP8X payload: flags, reserved bytes, and the canvas size.</summary>
        private const int ExtendedHeaderBytes = 10;

        /// <summary>An ANMF payload ahead of the frame's own chunks: position, size, duration and flags.</summary>
        private const int FrameHeaderBytes = 16;

        /// <summary>The VP8X flag that says the file is an animation.</summary>
        private const int AnimationFlag = 0x02;

        /// <summary>
        ///     Initializes a new instance of the <see cref="WebpDecoder" /> class.
        /// </summary>
        /// <param name="maxPixels">
        ///     The largest image, in pixels, this decoder will decode. See <see cref="DecoderGuards" /> for why the
        ///     ceiling exists and why it is checked against the header rather than the result.
        /// </param>
        public WebpDecoder(int maxPixels = DecoderGuards.DefaultMaxPixels)
        {
            MaxPixels = DecoderGuards.ValidateMaxPixels(maxPixels, nameof(maxPixels));
        }

        /// <summary>The largest image, in pixels, this decoder will decode.</summary>
        public int MaxPixels { get; }

        /// <inheritdoc />
        public PixelBuffer Decode(Stream source)
        {
            return DecodeBytes(DecoderGuards.ReadAll(source));
        }

        /// <summary>
        ///     Decodes every frame of a WebP, in order, each one composited onto the canvas and carrying the duration
        ///     the file gives it. A still WebP is an animation of one frame, so this never fails for lack of animation.
        ///     <para>
        ///         Frames arrive lazily, one at a time, for the reason given on
        ///         <see cref="GifDecoder.DecodeFrames(Stream)" />: each is the whole canvas, and holding every one at
        ///         once is a choice the caller can make with <c>ToList()</c> rather than one this makes for them. The
        ///         file is still checked up front: data that is not a WebP throws from this call, not from the
        ///         enumeration after it.
        ///     </para>
        /// </summary>
        /// <param name="source">The stream to read the complete file from.</param>
        /// <returns>The frames, in the order they are shown.</returns>
        /// <exception cref="InvalidDataException">The data is not a WebP, or is damaged.</exception>
        public IEnumerable<WebpFrame> DecodeFrames(Stream source)
        {
            return DecodeFramesBytes(DecoderGuards.ReadAll(source));
        }

        /// <summary>
        ///     Counts a WebP's frames from its chunk framing alone, decoding nothing: one for a still image, and one per
        ///     <c>ANMF</c> chunk for an animation. Cheap enough to put in front of a progress bar.
        /// </summary>
        /// <param name="source">The stream to read the complete file from.</param>
        /// <returns>The number of frames the file carries.</returns>
        /// <exception cref="InvalidDataException">The data is not a WebP.</exception>
        public int CountFrames(Stream source)
        {
            return CountFramesBytes(DecoderGuards.ReadAll(source));
        }

        /// <summary>Decodes a WebP already held in memory, answering with its first frame.</summary>
        internal PixelBuffer DecodeBytes(byte[] data)
        {
            foreach (var frame in DecodeFramesBytes(data))
                return frame.Image;

            // Unreachable: a walk that finds no frame throws instead.
            throw new InvalidDataException("WebP carries no image.");
        }

        /// <summary>Decodes every frame of a WebP already held in memory.</summary>
        internal IEnumerable<WebpFrame> DecodeFramesBytes(byte[] data)
        {
            // Eagerly, ahead of the iterator, so bad data is reported by this call.
            var layout = ReadLayout(data);
            return layout.IsAnimation ? AnimationFrames(data, layout) : StillFrame(data, layout);
        }

        /// <summary>Counts the frames of a WebP already held in memory.</summary>
        internal int CountFramesBytes(byte[] data)
        {
            var layout = ReadLayout(data);
            if (!layout.IsAnimation)
                return 1;

            var count = 0;
            for (var at = layout.FirstChunk; at < layout.End;)
            {
                var chunk = ReadChunk(data, at, layout.End);
                if (chunk.Is("ANMF"))
                    count++;
                at = chunk.Next;
            }

            return count;
        }

        /// <summary>True when the data opens with a RIFF header naming WebP.</summary>
        internal static bool HasSignature(byte[] data)
        {
            return data != null && data.Length >= RiffHeaderBytes &&
                   data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
                   data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P';
        }

        /// <summary>
        ///     Validates the RIFF header and the first chunk, which together say what kind of WebP this is and how
        ///     large its canvas is, and checks that size against <see cref="MaxPixels" /> before anything is decoded.
        /// </summary>
        private Layout ReadLayout(byte[] data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (!HasSignature(data))
                throw new InvalidDataException("Data does not begin with a WebP (RIFF/WEBP) signature.");

            // The RIFF size counts everything after its own field. Bytes beyond it are not part of the file and are
            // ignored; a file shorter than it was cut off, and libwebp refuses those, as does this.
            var riffSize = ReadUInt32(data, 4);
            if (riffSize < 4 + ChunkHeaderBytes)
                throw new InvalidDataException($"WebP RIFF size {riffSize} is too small to hold an image.");
            if (ChunkHeaderBytes + riffSize > data.Length)
                throw new InvalidDataException(
                    $"WebP file is {data.Length} bytes but its header says {ChunkHeaderBytes + riffSize}: it was " +
                    "cut off.");

            var end = (int) (ChunkHeaderBytes + riffSize);
            var first = ReadChunk(data, RiffHeaderBytes, end);
            var layout = new Layout {End = end, FirstChunk = RiffHeaderBytes};

            if (first.Is("VP8X"))
            {
                if (first.Size < ExtendedHeaderBytes)
                    throw new InvalidDataException("WebP VP8X chunk is too short.");

                var flags = data[first.Payload];
                layout.IsAnimation = (flags & AnimationFlag) != 0;
                layout.CanvasWidth = ReadUInt24(data, first.Payload + 4) + 1;
                layout.CanvasHeight = ReadUInt24(data, first.Payload + 7) + 1;
                layout.FirstChunk = first.Next;
            }
            else if (first.Is("VP8 "))
            {
                WebpLossyDecoder.ReadHeader(data, first.Payload, first.Size, out var width, out var height);
                layout.CanvasWidth = width;
                layout.CanvasHeight = height;
            }
            else if (first.Is("VP8L"))
            {
                WebpLosslessDecoder.ReadHeader(data, first.Payload, first.Size, out var width, out var height, out _);
                layout.CanvasWidth = width;
                layout.CanvasHeight = height;
            }
            else
            {
                throw new InvalidDataException(
                    $"WebP file opens with a '{first.Name}' chunk rather than VP8, VP8L or VP8X.");
            }

            DecoderGuards.ValidateDimensions("WebP", layout.CanvasWidth, layout.CanvasHeight, MaxPixels);
            return layout;
        }

        /// <summary>The single frame of a still WebP.</summary>
        private IEnumerable<WebpFrame> StillFrame(byte[] data, Layout layout)
        {
            // The extended form may carry other chunks around the image; the first ALPH and the first image chunk
            // are the ones that count, which is how libwebp's demuxer reads a still too.
            var image = FindImage(data, layout.FirstChunk, layout.End, out var alphaChunk);
            if (image == null)
                throw new InvalidDataException("WebP file carries no VP8 or VP8L image chunk.");

            var picture = DecodeImage(data, image.Value, alphaChunk, out _);
            if (picture.Width != layout.CanvasWidth || picture.Height != layout.CanvasHeight)
                throw new InvalidDataException(
                    $"WebP image is {picture.Width}x{picture.Height} on a {layout.CanvasWidth}x" +
                    $"{layout.CanvasHeight} canvas; a still image must fill its canvas exactly.");

            yield return new WebpFrame(picture, TimeSpan.Zero);
        }

        /// <summary>
        ///     Walks an animation's frames, compositing each onto the canvas the way libwebp's WebPAnimDecoder does,
        ///     and yields the canvas after each one.
        ///     <para>
        ///         The rules, all libwebp's: the canvas starts transparent (the ANIM chunk's background colour is a hint
        ///         libwebp and browsers both ignore). A frame is drawn into its rectangle, replacing what was there.
        ///         Then, if the frame asked to be blended, its not-fully-opaque pixels are blended over what the previous
        ///         frame left, using libwebp's integer approximation of non-premultiplied source-over. A frame that
        ///         asked to be disposed takes its rectangle back to transparent once its time is up. And a frame that
        ///         cannot depend on anything before it (libwebp's "key frame") starts from a cleared canvas and is not
        ///         blended at all, which is not merely an optimisation: blending against transparency is not exactly
        ///         the identity in that integer arithmetic, so it decides pixel values.
        ///     </para>
        /// </summary>
        private IEnumerable<WebpFrame> AnimationFrames(byte[] data, Layout layout)
        {
            int canvasWidth = layout.CanvasWidth, canvasHeight = layout.CanvasHeight;
            var canvas = new byte[canvasWidth * canvasHeight * PixelBuffer.BytesPerPixel];
            var disposed = new byte[canvas.Length];
            FrameInfo previous = null;
            var previousWasKey = false;
            var frameNumber = 0;

            for (var at = layout.FirstChunk; at < layout.End;)
            {
                var chunk = ReadChunk(data, at, layout.End);
                at = chunk.Next;
                if (!chunk.Is("ANMF"))
                    continue;

                if (chunk.Size < FrameHeaderBytes)
                    throw new InvalidDataException("WebP ANMF chunk is too short.");

                var p = chunk.Payload;
                var frame = new FrameInfo
                {
                    X = ReadUInt24(data, p) * 2,
                    Y = ReadUInt24(data, p + 3) * 2,
                    Width = ReadUInt24(data, p + 6) + 1,
                    Height = ReadUInt24(data, p + 9) + 1,
                    Duration = ReadUInt24(data, p + 12),
                    NoBlend = (data[p + 15] & 0x02) != 0,
                    DisposeToBackground = (data[p + 15] & 0x01) != 0
                };

                if (frame.X + frame.Width > canvasWidth || frame.Y + frame.Height > canvasHeight)
                    throw new InvalidDataException(
                        $"WebP frame {frameNumber + 1} ({frame.Width}x{frame.Height} at {frame.X},{frame.Y}) " +
                        $"reaches outside the {canvasWidth}x{canvasHeight} canvas.");

                var image = FindImage(data, p + FrameHeaderBytes, chunk.Payload + chunk.Size, out var alphaChunk);
                if (image == null)
                    throw new InvalidDataException($"WebP frame {frameNumber + 1} carries no image.");

                var picture = DecodeImage(data, image.Value, alphaChunk, out var hasAlpha);
                frame.HasAlpha = hasAlpha;
                if (picture.Width != frame.Width || picture.Height != frame.Height)
                    throw new InvalidDataException(
                        $"WebP frame {frameNumber + 1} declares {frame.Width}x{frame.Height} but its image is " +
                        $"{picture.Width}x{picture.Height}.");

                frameNumber++;
                var isKey = IsKeyFrame(frameNumber, frame, previous, previousWasKey, canvasWidth, canvasHeight);
                if (isKey)
                    Array.Clear(canvas, 0, canvas.Length);
                else
                    Buffer.BlockCopy(disposed, 0, canvas, 0, canvas.Length);

                for (var row = 0; row < frame.Height; row++)
                    Buffer.BlockCopy(picture.Data, row * frame.Width * 4, canvas,
                        ((frame.Y + row) * canvasWidth + frame.X) * 4, frame.Width * 4);

                if (!isKey && !frame.NoBlend)
                    BlendFrame(canvas, disposed, canvasWidth, frame, previous);

                // A copy, since the canvas is about to be drawn on again.
                yield return new WebpFrame(new PixelBuffer(canvasWidth, canvasHeight, (byte[]) canvas.Clone()),
                    TimeSpan.FromMilliseconds(frame.Duration));

                Buffer.BlockCopy(canvas, 0, disposed, 0, canvas.Length);
                if (frame.DisposeToBackground)
                    for (var row = 0; row < frame.Height; row++)
                        Array.Clear(disposed, ((frame.Y + row) * canvasWidth + frame.X) * 4, frame.Width * 4);

                previous = frame;
                previousWasKey = isKey;
            }

            if (frameNumber == 0)
                throw new InvalidDataException("WebP is marked as an animation but carries no frames.");
        }

        /// <summary>libwebp's anim_decode.c IsKeyFrame: whether a frame owes nothing to the frames before it.</summary>
        private static bool IsKeyFrame(int frameNumber, FrameInfo frame, FrameInfo previous, bool previousWasKey,
            int canvasWidth, int canvasHeight)
        {
            if (frameNumber == 1)
                return true;
            if ((!frame.HasAlpha || frame.NoBlend) && frame.Width == canvasWidth && frame.Height == canvasHeight)
                return true;

            return previous.DisposeToBackground &&
                   (previous.Width == canvasWidth && previous.Height == canvasHeight || previousWasKey);
        }

        /// <summary>
        ///     Blends the frame just drawn over what the previous frame left. If the previous frame was disposed,
        ///     libwebp blends only the parts of this frame outside the disposed rectangle: inside it there is
        ///     nothing to blend with, and it leaves those pixels exactly as decoded.
        /// </summary>
        private static void BlendFrame(byte[] canvas, byte[] disposed, int canvasWidth, FrameInfo frame,
            FrameInfo previous)
        {
            for (var row = 0; row < frame.Height; row++)
            {
                var y = frame.Y + row;
                var rowAt = y * canvasWidth;
                if (!previous.DisposeToBackground)
                {
                    BlendRun(canvas, disposed, rowAt + frame.X, frame.Width);
                    continue;
                }

                var frameRight = frame.X + frame.Width;
                var previousRight = previous.X + previous.Width;
                if (y < previous.Y || y >= previous.Y + previous.Height || frame.X >= previousRight ||
                    frameRight <= previous.X)
                {
                    BlendRun(canvas, disposed, rowAt + frame.X, frame.Width);
                    continue;
                }

                if (frame.X < previous.X)
                    BlendRun(canvas, disposed, rowAt + frame.X, previous.X - frame.X);
                if (frameRight > previousRight)
                    BlendRun(canvas, disposed, rowAt + previousRight, frameRight - previousRight);
            }
        }

        /// <summary>
        ///     libwebp's BlendPixelNonPremult over a run of pixels: the canvas holds the new frame (source), the
        ///     disposed buffer what lies beneath (destination). Opaque source pixels are left alone.
        /// </summary>
        private static void BlendRun(byte[] canvas, byte[] under, int pixel, int count)
        {
            for (var i = pixel * 4; i < (pixel + count) * 4; i += 4)
            {
                var srcA = canvas[i + 3];
                if (srcA == 255)
                    continue;

                if (srcA == 0)
                {
                    canvas[i] = under[i];
                    canvas[i + 1] = under[i + 1];
                    canvas[i + 2] = under[i + 2];
                    canvas[i + 3] = under[i + 3];
                    continue;
                }

                var dstFactor = (under[i + 3] * (256 - srcA)) >> 8;
                var blendA = srcA + dstFactor;
                var scale = (1u << 24) / (uint) blendA;
                for (var c = 0; c < 3; c++)
                {
                    var unscaled = (uint) (canvas[i + c] * srcA + under[i + c] * dstFactor);
                    canvas[i + c] = (byte) ((unscaled * scale) >> 24);
                }

                canvas[i + 3] = (byte) blendA;
            }
        }

        /// <summary>
        ///     Finds the image chunk among the chunks between <paramref name="from" /> and <paramref name="end" />, and
        ///     the first ALPH chunk ahead of it. Other chunks are skipped.
        /// </summary>
        private static Chunk? FindImage(byte[] data, int from, int end, out Chunk? alpha)
        {
            alpha = null;
            for (var at = from; at < end;)
            {
                var chunk = ReadChunk(data, at, end);
                if (chunk.Is("VP8 ") || chunk.Is("VP8L"))
                    return chunk;
                if (chunk.Is("ALPH") && alpha == null)
                    alpha = chunk;
                at = chunk.Next;
            }

            return null;
        }

        /// <summary>
        ///     Decodes one image chunk, with its alpha chunk if it is lossy and has one. <paramref name="hasAlpha" /> is
        ///     what libwebp's demuxer reports for the frame: the lossless header's alpha hint, or an alpha chunk present.
        /// </summary>
        private PixelBuffer DecodeImage(byte[] data, Chunk image, Chunk? alphaChunk, out bool hasAlpha)
        {
            if (image.Is("VP8L"))
            {
                WebpLosslessDecoder.ReadHeader(data, image.Payload, image.Size, out _, out _, out hasAlpha);
                var argb = WebpLosslessDecoder.Decode(data, image.Payload, image.Size, MaxPixels, out var width,
                    out var height);
                return WebpLosslessDecoder.ToPixelBuffer(argb, width, height);
            }

            hasAlpha = alphaChunk != null;
            byte[] alpha = null;
            if (alphaChunk != null)
            {
                WebpLossyDecoder.ReadHeader(data, image.Payload, image.Size, out var width, out var height);
                DecoderGuards.ValidateDimensions("WebP", width, height, MaxPixels);
                alpha = WebpAlphaDecoder.Decode(data, alphaChunk.Value.Payload, alphaChunk.Value.Size, width, height);
            }

            return WebpLossyDecoder.Decode(data, image.Payload, image.Size, MaxPixels, alpha);
        }

        /// <summary>Reads the chunk header at <paramref name="at" />, refusing one that runs past <paramref name="end" />.</summary>
        private static Chunk ReadChunk(byte[] data, int at, int end)
        {
            if (at + ChunkHeaderBytes > end)
                throw new InvalidDataException("WebP chunk header runs past the end of the file.");

            var size = ReadUInt32(data, at + 4);
            var payload = at + ChunkHeaderBytes;
            if (size > (uint) (end - payload))
                throw new InvalidDataException(
                    $"WebP '{FourCc(data, at)}' chunk declares {size} bytes, more than the file has left.");

            // Chunks are padded to an even length; a missing final pad byte is tolerated.
            var next = payload + (int) size + (int) (size & 1);
            return new Chunk(data, at, (int) size, Math.Min(next, end));
        }

        private static string FourCc(byte[] data, int at)
        {
            return new string(new[] {(char) data[at], (char) data[at + 1], (char) data[at + 2], (char) data[at + 3]});
        }

        private static uint ReadUInt32(byte[] data, int at)
        {
            return (uint) (data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24));
        }

        private static int ReadUInt24(byte[] data, int at)
        {
            return data[at] | (data[at + 1] << 8) | (data[at + 2] << 16);
        }

        /// <summary>What the opening chunks say about the file.</summary>
        private sealed class Layout
        {
            internal int End { get; init; }
            internal int FirstChunk { get; set; }
            internal bool IsAnimation { get; set; }
            internal int CanvasWidth { get; set; }
            internal int CanvasHeight { get; set; }
        }

        /// <summary>One animation frame's placement and flags.</summary>
        private sealed class FrameInfo
        {
            internal int X { get; init; }
            internal int Y { get; init; }
            internal int Width { get; init; }
            internal int Height { get; init; }
            internal int Duration { get; init; }
            internal bool NoBlend { get; init; }
            internal bool DisposeToBackground { get; init; }
            internal bool HasAlpha { get; set; }
        }

        /// <summary>A chunk's location: header, payload, and where the next chunk starts.</summary>
        private readonly struct Chunk
        {
            private readonly byte[] _data;
            private readonly int _at;

            internal Chunk(byte[] data, int at, int size, int next)
            {
                _data = data;
                _at = at;
                Size = size;
                Next = next;
            }

            internal int Payload => _at + ChunkHeaderBytes;
            internal int Size { get; }
            internal int Next { get; }
            internal string Name => FourCc(_data, _at);

            internal bool Is(string fourCc)
            {
                return _data[_at] == fourCc[0] && _data[_at + 1] == fourCc[1] && _data[_at + 2] == fourCc[2] &&
                       _data[_at + 3] == fourCc[3];
            }
        }
    }
}
