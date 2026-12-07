// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     VP8's in-loop deblocking filter (RFC 6386 section 15), which softens the seams a block transform leaves at
    ///     block edges. Lossy WebP inherits it from the video format, where it was "in-loop" because later frames
    ///     predicted from the filtered result; a WebP has one frame, so here it is simply the last step before colour
    ///     conversion, and an exact one: a filter decision made differently from libwebp changes pixels.
    ///     <para>
    ///         There are two filters. The simple one touches only luma, and at most one pixel either side of an edge. The
    ///         normal one filters chroma as well, reaches up to three pixels either side of a macroblock edge, and
    ///         backs off to the gentler two-pixel form wherever the edge has high variance, which is where a real edge
    ///         in the picture rather than a coding artefact most likely is.
    ///     </para>
    ///     <para>
    ///         Every method filters across the edge that runs through <c>buffer[at]</c>: with <c>step</c> 1 it is a
    ///         vertical edge between <c>at - 1</c> and <c>at</c>, with <c>step</c> the stride a horizontal one between
    ///         the row above and <c>at</c>'s row. <c>along</c> is how far to move to the next position on the edge.
    ///     </para>
    /// </summary>
    internal static class Vp8LoopFilter
    {
        /// <summary>The simple filter along <paramref name="count" /> positions of one edge.</summary>
        internal static void SimpleEdge(byte[] buffer, int at, int step, int along, int count, int threshold)
        {
            var limit = 2 * threshold + 1;
            for (var i = 0; i < count; i++, at += along)
                if (NeedsFilter(buffer, at, step, limit))
                    FilterCommon(buffer, at, step);
        }

        /// <summary>The normal filter on a macroblock edge: up to three pixels either side change.</summary>
        internal static void MacroblockEdge(byte[] buffer, int at, int step, int along, int count, int threshold,
            int interior, int hevThreshold)
        {
            var limit = 2 * threshold + 1;
            for (var i = 0; i < count; i++, at += along)
            {
                if (!NeedsFilterNormal(buffer, at, step, limit, interior))
                    continue;

                if (HighEdgeVariance(buffer, at, step, hevThreshold))
                    FilterCommon(buffer, at, step);
                else
                    FilterMacroblock(buffer, at, step);
            }
        }

        /// <summary>The normal filter on an edge inside a macroblock: up to two pixels either side change.</summary>
        internal static void SubblockEdge(byte[] buffer, int at, int step, int along, int count, int threshold,
            int interior, int hevThreshold)
        {
            var limit = 2 * threshold + 1;
            for (var i = 0; i < count; i++, at += along)
            {
                if (!NeedsFilterNormal(buffer, at, step, limit, interior))
                    continue;

                if (HighEdgeVariance(buffer, at, step, hevThreshold))
                    FilterCommon(buffer, at, step);
                else
                    FilterSubblock(buffer, at, step);
            }
        }

        /// <summary>Whether the step across the edge is small enough to be an artefact rather than a real edge.</summary>
        private static bool NeedsFilter(byte[] b, int at, int step, int limit)
        {
            int p1 = b[at - 2 * step], p0 = b[at - step], q0 = b[at], q1 = b[at + step];
            return 4 * Abs(p0 - q0) + Abs(p1 - q1) <= limit;
        }

        /// <summary>The normal filter's test: the edge test, and every step on either side under the interior limit.</summary>
        private static bool NeedsFilterNormal(byte[] b, int at, int step, int limit, int interior)
        {
            int p3 = b[at - 4 * step], p2 = b[at - 3 * step], p1 = b[at - 2 * step], p0 = b[at - step];
            int q0 = b[at], q1 = b[at + step], q2 = b[at + 2 * step], q3 = b[at + 3 * step];
            if (4 * Abs(p0 - q0) + Abs(p1 - q1) > limit)
                return false;

            return Abs(p3 - p2) <= interior && Abs(p2 - p1) <= interior && Abs(p1 - p0) <= interior &&
                   Abs(q3 - q2) <= interior && Abs(q2 - q1) <= interior && Abs(q1 - q0) <= interior;
        }

        private static bool HighEdgeVariance(byte[] b, int at, int step, int threshold)
        {
            int p1 = b[at - 2 * step], p0 = b[at - step], q0 = b[at], q1 = b[at + step];
            return Abs(p1 - p0) > threshold || Abs(q1 - q0) > threshold;
        }

        /// <summary>
        ///     The adjustment the simple filter and the high-variance case of the normal one share: the two pixels
        ///     nearest the edge move toward each other, by an amount that also weighs the pixels one further out.
        /// </summary>
        private static void FilterCommon(byte[] b, int at, int step)
        {
            int p1 = b[at - 2 * step], p0 = b[at - step], q0 = b[at], q1 = b[at + step];
            var a = 3 * (q0 - p0) + ClampSigned(p1 - q1);
            var a1 = ClampSigned16((a + 4) >> 3);
            var a2 = ClampSigned16((a + 3) >> 3);
            b[at - step] = Clip(p0 + a2);
            b[at] = Clip(q0 - a1);
        }

        /// <summary>Inside a macroblock, low variance: the inner two pixels each side move.</summary>
        private static void FilterSubblock(byte[] b, int at, int step)
        {
            int p1 = b[at - 2 * step], p0 = b[at - step], q0 = b[at], q1 = b[at + step];
            var a = 3 * (q0 - p0);
            var a1 = ClampSigned16((a + 4) >> 3);
            var a2 = ClampSigned16((a + 3) >> 3);
            var a3 = (a1 + 1) >> 1;
            b[at - 2 * step] = Clip(p1 + a3);
            b[at - step] = Clip(p0 + a2);
            b[at] = Clip(q0 - a1);
            b[at + step] = Clip(q1 - a3);
        }

        /// <summary>On a macroblock edge, low variance: three pixels each side move, by 27, 18 and 9 parts in 128.</summary>
        private static void FilterMacroblock(byte[] b, int at, int step)
        {
            int p2 = b[at - 3 * step], p1 = b[at - 2 * step], p0 = b[at - step];
            int q0 = b[at], q1 = b[at + step], q2 = b[at + 2 * step];
            var a = ClampSigned(3 * (q0 - p0) + ClampSigned(p1 - q1));
            var a1 = (27 * a + 63) >> 7;
            var a2 = (18 * a + 63) >> 7;
            var a3 = (9 * a + 63) >> 7;
            b[at - 3 * step] = Clip(p2 + a3);
            b[at - 2 * step] = Clip(p1 + a2);
            b[at - step] = Clip(p0 + a1);
            b[at] = Clip(q0 - a1);
            b[at + step] = Clip(q1 - a2);
            b[at + 2 * step] = Clip(q2 - a3);
        }

        private static int Abs(int value)
        {
            return value < 0 ? -value : value;
        }

        /// <summary>Clamps to a signed byte, -128 to 127.</summary>
        private static int ClampSigned(int value)
        {
            return value < -128 ? -128 : value > 127 ? 127 : value;
        }

        /// <summary>Clamps to -16 to 15, the range libwebp's filter adjustment table covers.</summary>
        private static int ClampSigned16(int value)
        {
            return value < -16 ? -16 : value > 15 ? 15 : value;
        }

        private static byte Clip(int value)
        {
            return (byte) (value < 0 ? 0 : value > 255 ? 255 : value);
        }
    }
}
