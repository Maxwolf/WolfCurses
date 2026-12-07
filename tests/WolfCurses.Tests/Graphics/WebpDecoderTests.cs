// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.IO;
using System.Linq;
using System.Text;
using WolfCurses.Graphics;
using WolfCurses.Graphics.Decoding;
using WolfCurses.Tests.Support;
using Xunit;

namespace WolfCurses.Tests.Graphics
{
    /// <summary>
    ///     What <see cref="WebpDecoder" /> promises apart from getting the pixels right (which is
    ///     <see cref="WebpDifferentialTests" />): when it refuses, that it refuses with an
    ///     <see cref="InvalidDataException" /> that says why, that it refuses before allocating anything on the strength
    ///     of a size it was told, and that it refuses from the call rather than from somewhere inside the enumeration.
    /// </summary>
    public class WebpDecoderTests
    {
        [Fact]
        public void NotAWebp_IsRefusedByTheCallRatherThanTheEnumeration()
        {
            // The same split GifDecoder makes, and for the same reason: a caller who checks the file in a using block
            // and walks the frames later must hear about a wrong file while the file is still the subject.
            Assert.SkipUnless(TestImages.Logo is { } logo && File.Exists(logo), "media/logo.png is not present.");
            var png = File.ReadAllBytes(TestImages.Logo);

            Assert.Throws<InvalidDataException>(() => new WebpDecoder().DecodeFrames(new MemoryStream(png)));
        }

        [Fact]
        public void CutOff_IsRefusedAndSaysSo()
        {
            // A WebP states its own length, so unlike a GIF a short one is known to be short before anything is
            // decoded, and libwebp refuses it rather than showing part of it. So does this.
            var data = File.ReadAllBytes(TestImages.WebpFixture("photo_lossy.webp"));
            var cut = data.Take(data.Length / 2).ToArray();

            var thrown = Assert.Throws<InvalidDataException>(() => new WebpDecoder().Decode(new MemoryStream(cut)));

            Assert.Contains("cut off", thrown.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void AFirstChunkThatIsNoImage_IsNamed()
        {
            var data = Riff(Chunk("XYZW", new byte[4]));

            var thrown = Assert.Throws<InvalidDataException>(() => new WebpDecoder().Decode(new MemoryStream(data)));

            Assert.Contains("XYZW", thrown.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void AnExtendedCanvasBeyondTheCeiling_IsRefusedFromTheHeaderAlone()
        {
            // The VP8X chunk declares the canvas and nothing follows it. The refusal has to come from the size,
            // because there is nothing else here to fail on: proof the check runs before any decoding.
            var vp8x = new byte[10];
            WriteUInt24(vp8x, 4, 20000 - 1);
            WriteUInt24(vp8x, 7, 20000 - 1);
            var data = Riff(Chunk("VP8X", vp8x));

            var thrown = Assert.Throws<InvalidDataException>(() => new WebpDecoder().Decode(new MemoryStream(data)));

            Assert.Contains("20000x20000", thrown.Message, StringComparison.Ordinal);
            Assert.Contains("limit", thrown.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void ALossyHeaderBeyondTheCeiling_IsRefusedFromTheHeaderAlone()
        {
            // A VP8 key-frame header (tag, start code, 14-bit sizes) declaring 16383x16383 and nothing else.
            var vp8 = new byte[12];
            var tag = (1 << 4) | (1 << 5); // key frame, shown, first partition of one byte
            vp8[0] = (byte) tag;
            vp8[1] = (byte) (tag >> 8);
            vp8[3] = 0x9D;
            vp8[4] = 0x01;
            vp8[5] = 0x2A;
            vp8[6] = 0xFF;
            vp8[7] = 0x3F;
            vp8[8] = 0xFF;
            vp8[9] = 0x3F;
            var data = Riff(Chunk("VP8 ", vp8));

            var thrown = Assert.Throws<InvalidDataException>(() => new WebpDecoder().Decode(new MemoryStream(data)));

            Assert.Contains("16383x16383", thrown.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void ALosslessHeaderBeyondTheCeiling_IsRefusedFromTheHeaderAlone()
        {
            // The VP8L signature, then 14 bits each of width-1 and height-1, all ones: 16384x16384.
            var vp8l = new byte[] {0x2F, 0xFF, 0xFF, 0xFF, 0x0F, 0};
            var data = Riff(Chunk("VP8L", vp8l));

            var thrown = Assert.Throws<InvalidDataException>(() => new WebpDecoder().Decode(new MemoryStream(data)));

            Assert.Contains("16384x16384", thrown.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void TheCeilingIsTheOneTheDecoderWasGiven()
        {
            // 200x200 is 40,000 pixels: refused under a ceiling of 1000, decoded under the default.
            using var stream = File.OpenRead(TestImages.WebpFixture("penguin_lossless.webp"));

            Assert.Throws<InvalidDataException>(() => new WebpDecoder(1000).Decode(stream));
            stream.Position = 0;
            Assert.Equal(200, new WebpDecoder().Decode(stream).Width);
        }

        [Fact]
        public void ACeilingOfNothing_IsRefused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WebpDecoder(0));
        }

        [Theory]
        [InlineData("photo_lossy.webp")]
        [InlineData("vpx_100x75_part4.webp")]
        [InlineData("lossless_rgba_z9.webp")]
        [InlineData("lossless_palette4_33x65.webp")]
        [InlineData("alpha_100x75_c1_gradient.webp")]
        [InlineData("anim_handmade.webp")]
        public void DamagedData_FailsOnlyAsInvalidData(string fixture)
        {
            // FileDialog ships in this package, so a decoder here can be pointed at anything on the machine. Whatever
            // it is handed, the one way it may fail is InvalidDataException: an IndexOutOfRangeException would mean a
            // read the format checks missed. Bits flipped, bytes replaced, 32-bit fields overwritten with 0 and with
            // all ones, and the file cut short with its RIFF size adjusted so the walk goes all the way to the cut.
            // Seeded, so a failure reproduces. (Run once at 4,000 a file with no escapes before this was written.)
            var original = File.ReadAllBytes(TestImages.WebpFixture(fixture));
            var random = new Random(fixture.Length * 7919 + original.Length);

            for (var round = 0; round < 150; round++)
            {
                var data = (byte[]) original.Clone();
                switch (round % 4)
                {
                    case 0:
                        for (var flips = random.Next(1, 9); flips > 0; flips--)
                            data[random.Next(12, data.Length)] ^= (byte) (1 << random.Next(8));
                        break;
                    case 1:
                        data[random.Next(12, data.Length)] = (byte) random.Next(256);
                        break;
                    case 2:
                        var value = random.Next(2) == 0 ? 0u : uint.MaxValue;
                        BitConverter.GetBytes(value).CopyTo(data, random.Next(12, data.Length - 4));
                        break;
                    default:
                        Array.Resize(ref data, random.Next(13, data.Length));
                        BitConverter.GetBytes(data.Length - 8).CopyTo(data, 4);
                        break;
                }

                try
                {
                    var decoder = new WebpDecoder(4_000_000);
                    foreach (var frame in decoder.DecodeFrames(new MemoryStream(data)))
                        Assert.NotNull(frame.Image);
                    decoder.CountFrames(new MemoryStream(data));
                }
                catch (InvalidDataException)
                {
                    // The one acceptable way to fail.
                }
            }
        }

        [Fact]
        public void HasSignature_WantsRiffAndWebpBoth()
        {
            Assert.True(WebpDecoder.HasSignature(Encoding.ASCII.GetBytes("RIFF\0\0\0\0WEBP")));
            Assert.False(WebpDecoder.HasSignature(Encoding.ASCII.GetBytes("RIFF\0\0\0\0WAVE")));
            Assert.False(WebpDecoder.HasSignature(Encoding.ASCII.GetBytes("RIFF\0\0\0\0WEB")));
            Assert.False(WebpDecoder.HasSignature(null));
        }

        private static byte[] Chunk(string fourCc, byte[] payload)
        {
            var chunk = new byte[8 + payload.Length + (payload.Length & 1)];
            Encoding.ASCII.GetBytes(fourCc).CopyTo(chunk, 0);
            BitConverter.GetBytes(payload.Length).CopyTo(chunk, 4);
            payload.CopyTo(chunk, 8);
            return chunk;
        }

        private static byte[] Riff(params byte[][] chunks)
        {
            var body = Encoding.ASCII.GetBytes("WEBP").Concat(chunks.SelectMany(c => c)).ToArray();
            return Encoding.ASCII.GetBytes("RIFF").Concat(BitConverter.GetBytes(body.Length)).Concat(body).ToArray();
        }

        private static void WriteUInt24(byte[] data, int at, int value)
        {
            data[at] = (byte) value;
            data[at + 1] = (byte) (value >> 8);
            data[at + 2] = (byte) (value >> 16);
        }
    }
}
