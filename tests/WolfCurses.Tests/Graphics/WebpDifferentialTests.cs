// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using WolfCurses.Graphics;
using WolfCurses.Graphics.Decoding;
using WolfCurses.Tests.Support;
using Xunit;

namespace WolfCurses.Tests.Graphics
{
    /// <summary>
    ///     Every WebP fixture, and every WebP the demo ships, decoded and compared with what libwebp itself decodes,
    ///     frame by frame, with no tolerance at all.
    ///     <para>
    ///         StbImageSharp, the oracle the other three decoders are checked against
    ///         (<see cref="DecoderDifferentialTests" />), cannot read WebP, so the oracle here is libwebp, the reference
    ///         implementation and what browsers show. Its answers are recorded once, by
    ///         <c>Fixtures/WebP/generate_webp_fixtures.py</c>, as a SHA-256 of each frame's RGBA in
    ///         <c>manifest.json</c>, so the suite needs neither libwebp nor Python to run.
    ///     </para>
    ///     <para>
    ///         <b>Exact is the only bar worth setting, and it is reachable for lossy too.</b> The VP8 bitstream decodes
    ///         to YUV exactly by specification; the YUV-to-RGB step is libwebp's own choice, and
    ///         <see cref="WebpDecoder" /> reproduces it bit for bit. A tolerance would have been easier to pass and
    ///         would have hidden exactly the off-by-one-in-a-rounding-term bugs a codec is made of. The fixture set is
    ///         built to reach every part of the format; <see cref="TheFixturesStillReachEveryPartOfTheFormat" /> keeps
    ///         a regeneration from quietly losing any of it.
    ///     </para>
    /// </summary>
    public class WebpDifferentialTests
    {
        private static readonly Lazy<JsonDocument> _manifest = new(LoadManifest);

        /// <summary>Every file the manifest has an answer for, as a path from the repository root.</summary>
        public static TheoryData<string> ManifestEntries()
        {
            var data = new TheoryData<string>();
            foreach (var file in _manifest.Value.RootElement.GetProperty("files").EnumerateObject())
                data.Add(file.Name);

            return data;
        }

        [Theory]
        [MemberData(nameof(ManifestEntries))]
        public void EveryFrameIsExactlyWhatLibwebpDecodes(string file)
        {
            var entry = Entry(file);
            var path = Path.Combine(TestImages.RepoRoot, file);
            Assert.SkipUnless(File.Exists(path), $"{file} is not present.");

            var expected = entry.GetProperty("frames").EnumerateArray().ToList();
            var width = entry.GetProperty("width").GetInt32();
            var height = entry.GetProperty("height").GetInt32();

            // Hashed one at a time as they arrive, never collected: the demo's animation is 91 frames of the whole
            // 540x540 canvas, a hundred megabytes held at once for no reason.
            var index = 0;
            using var stream = File.OpenRead(path);
            foreach (var frame in new WebpDecoder().DecodeFrames(stream))
            {
                Assert.True(index < expected.Count, $"{file}: decoded more frames than the {expected.Count} libwebp did.");
                Assert.Equal(width, frame.Image.Width);
                Assert.Equal(height, frame.Image.Height);

                var hash = Convert.ToHexStringLower(SHA256.HashData(frame.Image.Data));
                if (!string.Equals(hash, expected[index].GetProperty("sha256").GetString(), StringComparison.Ordinal))
                    Assert.Fail(DescribeMismatch(file, index, expected.Count, frame.Image));

                Assert.Equal(TimeSpan.FromMilliseconds(expected[index].GetProperty("duration").GetInt32()), frame.Delay);
                index++;
            }

            Assert.Equal(expected.Count, index);
        }

        [Theory]
        [MemberData(nameof(ManifestEntries))]
        public void CountFramesAgreesWithLibwebp(string file)
        {
            var path = Path.Combine(TestImages.RepoRoot, file);
            Assert.SkipUnless(File.Exists(path), $"{file} is not present.");

            using var stream = File.OpenRead(path);

            Assert.Equal(Entry(file).GetProperty("frames").GetArrayLength(), new WebpDecoder().CountFrames(stream));
        }

        [Fact]
        public void TheFixturesStillReachEveryPartOfTheFormat()
        {
            // Each of these is the only fixture, or one of very few, that reaches something: libvpx is the only
            // encoder of the two that writes several DCT partitions, loop-filter deltas and (by profile) the simple
            // filter; libwebp's presets are what reach non-zero sharpness; the alpha files are built by hand because
            // no encoder lets the storage method and the prediction filter both be chosen. The generator skips the
            // ffmpeg-made ones when ffmpeg is missing, so a regeneration on the wrong machine would otherwise shrink
            // the coverage and still pass.
            var required = new List<string>
            {
                "vpx_100x75_part2.webp", "vpx_100x75_part4.webp", "vpx_100x75_part8.webp",
                "vpx_100x75_profile1.webp", "vpx_100x75_normal.webp", "vpx_100x75_q63.webp",
                "preset_photo_100x75.webp", "preset_picture_100x75.webp", "preset_drawing_100x75.webp",
                "penguin_lossy_alpha_q30.webp", "photo_lossy_q5.webp", "anim_handmade.webp", "anim_cool_mixed.webp",
                "lossless_palette2_33x65.webp", "lossless_palette3_33x65.webp", "lossless_palette4_33x65.webp",
                "lossless_palette16_33x65.webp", "lossless_rgba_z0.webp", "lossless_rgba_z9.webp", "extended_xmp.webp",
                "lossy_1x1_q50.webp", "lossless_1x1.webp"
            };
            foreach (var compression in new[] {"c0", "c1"})
            foreach (var filter in new[] {"none", "horizontal", "vertical", "gradient"})
                required.Add($"alpha_100x75_{compression}_{filter}.webp");

            var files = _manifest.Value.RootElement.GetProperty("files");
            foreach (var name in required)
                Assert.True(files.TryGetProperty("tests/WolfCurses.Tests/Graphics/Fixtures/WebP/" + name, out _),
                    $"manifest.json has no entry for {name}; was it regenerated without ffmpeg?");
        }

        /// <summary>
        ///     Says where a frame went wrong when the generator's optional PNG for it is present
        ///     (<c>generate_webp_fixtures.py --goldens</c>), and otherwise how to get one.
        /// </summary>
        private static string DescribeMismatch(string file, int index, int count, PixelBuffer actual)
        {
            var prefix = $"{file}: frame {index + 1} of {count} differs from libwebp's.";
            var goldenPath = Path.Combine(TestImages.WebpFixtureFolder, "golden",
                Path.GetFileNameWithoutExtension(file) + ".png");
            if (count != 1 || !File.Exists(goldenPath))
                return prefix + " Run generate_webp_fixtures.py --goldens to have this say where.";

            using var stream = File.OpenRead(goldenPath);
            var reference = new PngDecoder().Decode(stream);
            var differing = 0;
            var first = -1;
            for (var i = 0; i < actual.Data.Length; i++)
            {
                if (actual.Data[i] == reference.Data[i])
                    continue;

                differing++;
                if (first < 0)
                    first = i;
            }

            var pixel = first / PixelBuffer.BytesPerPixel;
            return $"{prefix} {differing} channel values differ; the first at ({pixel % actual.Width}," +
                   $"{pixel / actual.Width}) channel {first % PixelBuffer.BytesPerPixel}: " +
                   $"{actual.Data[first]} here, {reference.Data[first]} from libwebp.";
        }

        private static JsonElement Entry(string file)
        {
            return _manifest.Value.RootElement.GetProperty("files").GetProperty(file);
        }

        private static JsonDocument LoadManifest()
        {
            // The fixtures are committed beside the tests rather than in media/, so unlike the photographs they are
            // never legitimately absent: a missing manifest is a broken checkout, and failing says so.
            var path = Path.Combine(TestImages.WebpFixtureFolder ?? string.Empty, "manifest.json");
            if (!File.Exists(path))
                throw new FileNotFoundException("The WebP fixture manifest is missing.", path);

            return JsonDocument.Parse(File.ReadAllBytes(path));
        }
    }
}
