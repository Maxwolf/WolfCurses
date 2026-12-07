// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolfCurses.Graphics;
using WolfCurses.Graphics.Decoding;
using WolfCurses.Tests.Support;
using Xunit;

namespace WolfCurses.Tests.Graphics
{
    /// <summary>
    ///     The animation rules, one at a time, on a file built to exercise them.
    ///     <para>
    ///         <see cref="WebpDifferentialTests" /> already holds every frame of this file to libwebp's to the byte, so
    ///         nothing here can catch a bug that one would miss. What these add is a failure that names the rule: a hash
    ///         mismatch says frame 3 is wrong, and these say it is wrong because the disposed rectangle came back red.
    ///         Each expectation was read off libwebp's own decode of the file before it was written down here.
    ///     </para>
    ///     <para>
    ///         <c>anim_handmade.webp</c> is assembled chunk by chunk by the fixture generator, because no encoder lets
    ///         offsets, dispose and blend be chosen per frame. On a 64x48 canvas:
    ///         <list type="number">
    ///             <item>64x48 opaque lossy at (0,0), 120ms, no blend, kept.</item>
    ///             <item>20x20 lossless with alpha at (10,6), 80ms, blended, disposed.</item>
    ///             <item>30x18 lossy with alpha at (30,28), 40ms, no blend, kept.</item>
    ///             <item>20x20 lossless with alpha at (2,2), 200ms, blended, disposed.</item>
    ///             <item>30x18 lossy with alpha at (0,30), 0ms, blended, kept.</item>
    ///             <item>64x48 lossless with alpha at (0,0), 60ms, blended, disposed.</item>
    ///             <item>30x18 lossy with alpha at (34,20), 90ms, blended, kept.</item>
    ///             <item>20x20 lossless with alpha at (12,12), 70ms, no blend, disposed.</item>
    ///         </list>
    ///         Its ANIM chunk declares an opaque red background, which players ignore.
    ///     </para>
    /// </summary>
    public class WebpAnimationTests
    {
        private static readonly Lazy<List<WebpFrame>> _frames = new(() =>
        {
            using var stream = File.OpenRead(TestImages.WebpFixture("anim_handmade.webp"));
            return new WebpDecoder().DecodeFrames(stream).ToList();
        });

        private static List<WebpFrame> Frames => _frames.Value;

        [Fact]
        public void FrameDelays_AreTheMillisecondsTheFileGives()
        {
            var delays = Frames.Select(frame => (int) frame.Delay.TotalMilliseconds).ToArray();

            Assert.Equal(new[] {120, 80, 40, 200, 0, 60, 90, 70}, delays);
        }

        [Fact]
        public void ZeroDelay_IsPassedOnUntouched()
        {
            // Flooring a near-zero delay is a playback decision (browsers make it, and so does the demo); a decoder
            // that made it would hide what the file says from the one caller who might want to know.
            Assert.Equal(TimeSpan.Zero, Frames[4].Delay);
        }

        [Fact]
        public void EveryFrameIsTheWholeCanvas()
        {
            Assert.All(Frames, frame =>
            {
                Assert.Equal(64, frame.Image.Width);
                Assert.Equal(48, frame.Image.Height);
            });
        }

        [Fact]
        public void AKeptFrame_StaysUnderTheFramesAfterIt()
        {
            // (50,2) is inside frame 1 and outside frames 2 and 3, so what frame 1 put there is still showing.
            var first = Pixel(0, 50, 2);

            Assert.Equal(255, first.A);
            Assert.Equal(first, Pixel(1, 50, 2));
            Assert.Equal(first, Pixel(2, 50, 2));
        }

        [Fact]
        public void DisposeToBackground_ClearsTheRectangleToTransparentAndIgnoresTheBackgroundColour()
        {
            // (15,10) is inside frame 2, which is disposed, and outside frame 3, so frame 3 shows it cleared. Cleared
            // means nothing at all: the ANIM chunk's opaque red is a hint that libwebp and every browser ignore.
            Assert.Equal(255, Pixel(1, 15, 10).A);

            Assert.Equal(new Rgba32(0, 0, 0, 0), Pixel(2, 15, 10));
        }

        [Fact]
        public void NoBlend_ReplacesWhatIsUnderneathEvenWithATransparentPixel()
        {
            // Frame 3 is not blended, and its top-left pixel is fully transparent. Underneath is frame 1's opaque
            // picture, and no-blend means the transparent pixel wins, colour and all, rather than letting it show.
            Assert.Equal(255, Pixel(1, 30, 28).A);

            var replaced = Pixel(2, 30, 28);
            Assert.Equal(0, replaced.A);
            Assert.NotEqual(Pixel(1, 30, 28), replaced);
        }

        [Fact]
        public void Blend_ComposesATranslucentPixelOverWhatIsUnderneath()
        {
            // Frame 5's pixel at (15,30) has alpha 131 in the frame's own picture, laid over frame 1's opaque one.
            // Blended, the result is opaque again and is neither the picture underneath nor the frame's own colour.
            var under = Pixel(3, 15, 30);
            var blended = Pixel(4, 15, 30);

            Assert.Equal(255, under.A);
            Assert.Equal(255, blended.A);
            Assert.NotEqual(under, blended);
        }

        [Fact]
        public void AFrameAfterAWholeCanvasDispose_StartsFromNothing()
        {
            // Frame 6 covers the canvas and is disposed, so frame 7 owes nothing to anything before it: libwebp
            // treats it as a key frame and starts from a cleared canvas. Everything outside its own rectangle,
            // (34,20) to (63,37), must be transparent, though frames 1 to 6 painted all of it.
            var frame = Frames[6].Image;
            for (var y = 0; y < 48; y++)
            for (var x = 0; x < 64; x++)
            {
                if (x >= 34 && y >= 20 && y < 38)
                    continue;

                Assert.True(frame.GetPixel(x, y).A == 0, $"({x},{y}) is not transparent in frame 7");
            }
        }

        [Fact]
        public void TheFramesAreIndependentCopies()
        {
            // Each frame is handed over and the walk goes on drawing; a frame that shared the canvas would change
            // under the caller's feet as the later ones were drawn.
            var first = Frames[0].Image;

            Assert.Equal(255, first.GetPixel(15, 10).A);
            Assert.NotSame(first.Data, Frames[1].Image.Data);
        }

        [Fact]
        public void Decode_IsTheFirstFrame()
        {
            using var stream = File.OpenRead(TestImages.WebpFixture("anim_handmade.webp"));

            var still = new WebpDecoder().Decode(stream);

            Assert.Equal(Frames[0].Image.Data, still.Data);
        }

        [Fact]
        public void CountFrames_ReadsTheFramingWithoutDecodingAnything()
        {
            // Every frame's image data wrecked, the framing left alone: decoding now fails, and counting does not,
            // which is the proof it never looked inside a frame. That is what makes it cheap enough to put in front
            // of a progress bar.
            var data = File.ReadAllBytes(TestImages.WebpFixture("anim_handmade.webp"));
            foreach (var (payload, size) in Chunks(data, "ANMF"))
                for (var i = payload + 16 + 8; i < payload + size; i++)
                    data[i] = 0xFF;

            var decoder = new WebpDecoder();

            Assert.Equal(8, decoder.CountFrames(new MemoryStream(data)));
            Assert.Throws<InvalidDataException>(() => decoder.DecodeFrames(new MemoryStream(data)).ToList());
        }

        [Fact]
        public void AFrameReachingOutsideTheCanvas_IsRefusedAndSaysWhere()
        {
            // The first ANMF's x offset (stored halved) moved to 10, so the 64-wide frame starts at 20 on a 64-wide
            // canvas. Drawing it would write past the end of each canvas row.
            var data = File.ReadAllBytes(TestImages.WebpFixture("anim_handmade.webp"));
            var (payload, _) = Chunks(data, "ANMF").First();
            data[payload] = 10;

            var thrown = Assert.Throws<InvalidDataException>(
                () => new WebpDecoder().DecodeFrames(new MemoryStream(data)).ToList());

            Assert.Contains("outside", thrown.Message, StringComparison.Ordinal);
            Assert.Contains("64x48", thrown.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void AStill_IsAnAnimationOfOneFrameWithNoDelay()
        {
            using var stream = File.OpenRead(TestImages.WebpFixture("photo_lossy.webp"));
            var decoder = new WebpDecoder();

            var frames = decoder.DecodeFrames(stream).ToList();
            stream.Position = 0;

            Assert.Single(frames);
            Assert.Equal(TimeSpan.Zero, frames[0].Delay);
            Assert.Equal(1, decoder.CountFrames(stream));
        }

        private static Rgba32 Pixel(int frame, int x, int y)
        {
            return Frames[frame].Image.GetPixel(x, y);
        }

        /// <summary>Each top-level chunk with the given name, as its payload offset and size.</summary>
        private static IEnumerable<(int Payload, int Size)> Chunks(byte[] data, string name)
        {
            for (var at = 12; at + 8 <= data.Length;)
            {
                var size = BitConverter.ToInt32(data, at + 4);
                if (data[at] == name[0] && data[at + 1] == name[1] && data[at + 2] == name[2] && data[at + 3] == name[3])
                    yield return (at + 8, size);

                at += 8 + size + (size & 1);
            }
        }
    }
}
