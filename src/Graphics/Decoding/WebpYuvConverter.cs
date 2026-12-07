// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     Turns a lossy WebP's decoded planes (full-resolution luma, quarter-resolution chroma) into RGBA, the way
    ///     libwebp does it.
    ///     <para>
    ///         <b>This is the one part of lossy decoding that no specification fixes.</b> VP8 defines its output as
    ///         YUV 4:2:0 planes and stops; how chroma is brought back up to full resolution and how YUV becomes RGB are
    ///         the decoder's choice. Every browser, though, shows a WebP the way libwebp decodes it, so this reproduces
    ///         libwebp's defaults exactly: its "fancy" upsampler, which interpolates each missing chroma sample from the
    ///         four nearest with weights 9, 3, 3 and 1 (rather than repeating each sample four times), and its 14-bit
    ///         fixed-point BT.601 conversion. Matching to the bit is what lets the tests demand an exact match with
    ///         libwebp on lossy files, rather than a tolerance that a subtle mistake could hide inside.
    ///     </para>
    /// </summary>
    internal static class WebpYuvConverter
    {
        /// <summary>The fixed-point precision libwebp converts YUV to RGB with.</summary>
        private const int Fraction = 6;

        /// <summary>
        ///     Converts the planes to RGBA. <paramref name="alpha" /> is the picture's alpha plane, one byte per pixel,
        ///     or null for an opaque picture.
        /// </summary>
        internal static byte[] ToRgba(byte[] yPlane, int yStride, byte[] uPlane, byte[] vPlane, int uvStride,
            int width, int height, byte[] alpha)
        {
            var rgba = new byte[width * height * PixelBuffer.BytesPerPixel];
            var lastChromaRow = (height - 1) >> 1;

            for (var row = 0; row < height; row++)
            {
                // Each luma row sits nearest one chroma row and next nearest the one above or below it, which is
                // where the 3:1 vertical weighting comes from. At the top and bottom of the picture there is no
                // further row, and the nearest one stands in for it.
                var near = row >> 1;
                var far = (row & 1) == 1 ? near + 1 : near - 1;
                if (far < 0)
                    far = 0;
                if (far > lastChromaRow)
                    far = lastChromaRow;

                UpsampleRow(yPlane, row * yStride, uPlane, vPlane, near * uvStride, far * uvStride, width, rgba,
                    row * width * PixelBuffer.BytesPerPixel);
            }

            for (int i = 0, o = 3; i < width * height; i++, o += PixelBuffer.BytesPerPixel)
                rgba[o] = alpha == null ? (byte) 255 : alpha[i];

            return rgba;
        }

        /// <summary>
        ///     One output row. Pixels 2k-1 and 2k fall between chroma columns k-1 and k; the first pixel, and the last
        ///     when the width is even, sit at the picture's edge with only one chroma column beside them.
        /// </summary>
        private static void UpsampleRow(byte[] yPlane, int yAt, byte[] uPlane, byte[] vPlane, int nearAt, int farAt,
            int width, byte[] rgba, int outAt)
        {
            var nearLeftU = (int) uPlane[nearAt];
            var nearLeftV = (int) vPlane[nearAt];
            var farLeftU = (int) uPlane[farAt];
            var farLeftV = (int) vPlane[farAt];

            Write(rgba, outAt, yPlane[yAt], Edge(nearLeftU, farLeftU), Edge(nearLeftV, farLeftV));

            var pairs = (width - 1) >> 1;
            for (var k = 1; k <= pairs; k++)
            {
                int nearRightU = uPlane[nearAt + k], nearRightV = vPlane[nearAt + k];
                int farRightU = uPlane[farAt + k], farRightV = vPlane[farAt + k];

                // libwebp's two "diagonals": each blends all four samples, leaning toward one diagonal pair.
                var sumU = nearLeftU + nearRightU + farLeftU + farRightU + 8;
                var sumV = nearLeftV + nearRightV + farLeftV + farRightV + 8;
                var leftDiagU = (sumU + 2 * (nearRightU + farLeftU)) >> 3;
                var leftDiagV = (sumV + 2 * (nearRightV + farLeftV)) >> 3;
                var rightDiagU = (sumU + 2 * (nearLeftU + farRightU)) >> 3;
                var rightDiagV = (sumV + 2 * (nearLeftV + farRightV)) >> 3;

                var x = 2 * k - 1;
                Write(rgba, outAt + x * 4, yPlane[yAt + x], (leftDiagU + nearLeftU) >> 1,
                    (leftDiagV + nearLeftV) >> 1);
                Write(rgba, outAt + (x + 1) * 4, yPlane[yAt + x + 1], (rightDiagU + nearRightU) >> 1,
                    (rightDiagV + nearRightV) >> 1);

                nearLeftU = nearRightU;
                nearLeftV = nearRightV;
                farLeftU = farRightU;
                farLeftV = farRightV;
            }

            if ((width & 1) == 0)
                Write(rgba, outAt + (width - 1) * 4, yPlane[yAt + width - 1], Edge(nearLeftU, farLeftU),
                    Edge(nearLeftV, farLeftV));
        }

        /// <summary>A sample with only one chroma column beside it: three parts nearest row, one part the other.</summary>
        private static int Edge(int near, int far)
        {
            return (3 * near + far + 2) >> 2;
        }

        /// <summary>libwebp's VP8YUVToR/G/B: BT.601 studio swing, in 14-bit fixed point.</summary>
        private static void Write(byte[] rgba, int at, int y, int u, int v)
        {
            var luma = MulHigh(y, 19077);
            rgba[at] = Clip(luma + MulHigh(v, 26149) - 14234);
            rgba[at + 1] = Clip(luma - MulHigh(u, 6419) - MulHigh(v, 13320) + 8708);
            rgba[at + 2] = Clip(luma + MulHigh(u, 33050) - 17685);
        }

        private static int MulHigh(int value, int coefficient)
        {
            return (value * coefficient) >> 8;
        }

        /// <summary>Drops the fixed-point fraction and clamps to a byte.</summary>
        private static byte Clip(int value)
        {
            if ((value & ~((256 << Fraction) - 1)) == 0)
                return (byte) (value >> Fraction);
            return value < 0 ? (byte) 0 : (byte) 255;
        }
    }
}
