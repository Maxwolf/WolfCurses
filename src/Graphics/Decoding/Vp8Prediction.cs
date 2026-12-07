// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     VP8's intra predictors (RFC 6386 section 12): the guesses a key frame's blocks are coded as corrections to.
    ///     Each one fills a block from the pixels just above it and just to its left, which have already been
    ///     reconstructed.
    ///     <para>
    ///         Every method writes the block whose top-left pixel is <c>buffer[at]</c> in a buffer of the given
    ///         <c>stride</c>, and reads its neighbours at the addresses around it: the row above at <c>at - stride</c>,
    ///         the column to the left at <c>at - 1</c>. The caller lays that context out first, including the made-up
    ///         values the format substitutes at the picture's edges, so the predictors themselves have no edge cases.
    ///         The exception is DC prediction for 16x16 and chroma blocks, whose missing-edge variants average only the
    ///         edges that exist.
    ///     </para>
    /// </summary>
    internal static class Vp8Prediction
    {
        // The ten 4x4 modes, in RFC 6386's enumeration order.
        internal const int BDc = 0;
        internal const int BTm = 1;
        internal const int BVe = 2;
        internal const int BHe = 3;
        internal const int BLd = 4;
        internal const int BRd = 5;
        internal const int BVr = 6;
        internal const int BVl = 7;
        internal const int BHd = 8;
        internal const int BHu = 9;

        // The four whole-block modes for 16x16 luma and 8x8 chroma.
        internal const int DcPred = 0;
        internal const int VPred = 1;
        internal const int HPred = 2;
        internal const int TmPred = 3;

        /// <summary>Predicts a 16x16 luma or 8x8 chroma block with one of the four whole-block modes.</summary>
        internal static void PredictBlock(int mode, byte[] buffer, int at, int stride, int size, bool hasTop,
            bool hasLeft)
        {
            switch (mode)
            {
                case VPred:
                    for (var y = 0; y < size; y++)
                    for (var x = 0; x < size; x++)
                        buffer[at + y * stride + x] = buffer[at - stride + x];
                    break;

                case HPred:
                    for (var y = 0; y < size; y++)
                    for (var x = 0; x < size; x++)
                        buffer[at + y * stride + x] = buffer[at + y * stride - 1];
                    break;

                case TmPred:
                    TrueMotion(buffer, at, stride, size);
                    break;

                default:
                {
                    // DC averages whichever edges exist; with neither, it is mid-grey.
                    var shift = size == 16 ? 4 : 3;
                    int dc;
                    if (hasTop && hasLeft)
                    {
                        var sum = 0;
                        for (var i = 0; i < size; i++)
                            sum += buffer[at - stride + i] + buffer[at + i * stride - 1];
                        dc = (sum + size) >> (shift + 1);
                    }
                    else if (hasTop)
                    {
                        var sum = 0;
                        for (var i = 0; i < size; i++)
                            sum += buffer[at - stride + i];
                        dc = (sum + (size >> 1)) >> shift;
                    }
                    else if (hasLeft)
                    {
                        var sum = 0;
                        for (var i = 0; i < size; i++)
                            sum += buffer[at + i * stride - 1];
                        dc = (sum + (size >> 1)) >> shift;
                    }
                    else
                    {
                        dc = 0x80;
                    }

                    for (var y = 0; y < size; y++)
                    for (var x = 0; x < size; x++)
                        buffer[at + y * stride + x] = (byte) dc;
                    break;
                }
            }
        }

        /// <summary>Predicts a 4x4 luma subblock.</summary>
        internal static void PredictSubblock(int mode, byte[] b, int at, int stride)
        {
            var top = at - stride;
            switch (mode)
            {
                case BDc:
                {
                    var dc = 4;
                    for (var i = 0; i < 4; i++)
                        dc += b[top + i] + b[at + i * stride - 1];
                    Fill(b, at, stride, (byte) (dc >> 3));
                    return;
                }

                case BTm:
                    TrueMotion(b, at, stride, 4);
                    return;

                case BVe:
                {
                    // Unlike its 16x16 namesake, this smooths the row above (including the corners) before copying it.
                    for (var x = 0; x < 4; x++)
                    {
                        var value = Avg3(b[top + x - 1], b[top + x], b[top + x + 1]);
                        for (var y = 0; y < 4; y++)
                            b[at + y * stride + x] = value;
                    }

                    return;
                }

                case BHe:
                {
                    int a = b[top - 1], l0 = b[at - 1], l1 = b[at + stride - 1];
                    int l2 = b[at + 2 * stride - 1], l3 = b[at + 3 * stride - 1];
                    FillRow(b, at, Avg3(a, l0, l1));
                    FillRow(b, at + stride, Avg3(l0, l1, l2));
                    FillRow(b, at + 2 * stride, Avg3(l1, l2, l3));
                    FillRow(b, at + 3 * stride, Avg3(l2, l3, l3));
                    return;
                }
            }

            // The six diagonal modes, written as in RFC 6386 with A-H the row above (E-H being above-right), I-L the
            // column to the left, and X the corner.
            int ta = b[top], tb = b[top + 1], tc = b[top + 2], td = b[top + 3];
            int te = b[top + 4], tf = b[top + 5], tg = b[top + 6], th = b[top + 7];
            int li = b[at - 1], lj = b[at + stride - 1], lk = b[at + 2 * stride - 1], ll = b[at + 3 * stride - 1];
            int tx = b[top - 1];

            switch (mode)
            {
                case BLd:
                    Set(b, at, stride, 0, 0, Avg3(ta, tb, tc));
                    Set(b, at, stride, 1, 0, 0, 1, Avg3(tb, tc, td));
                    Set(b, at, stride, 2, 0, 1, 1, 0, 2, Avg3(tc, td, te));
                    Set(b, at, stride, 3, 0, 2, 1, 1, 2, 0, 3, Avg3(td, te, tf));
                    Set(b, at, stride, 3, 1, 2, 2, 1, 3, Avg3(te, tf, tg));
                    Set(b, at, stride, 3, 2, 2, 3, Avg3(tf, tg, th));
                    Set(b, at, stride, 3, 3, Avg3(tg, th, th));
                    return;

                case BRd:
                    Set(b, at, stride, 0, 3, Avg3(lj, lk, ll));
                    Set(b, at, stride, 1, 3, 0, 2, Avg3(li, lj, lk));
                    Set(b, at, stride, 2, 3, 1, 2, 0, 1, Avg3(tx, li, lj));
                    Set(b, at, stride, 3, 3, 2, 2, 1, 1, 0, 0, Avg3(ta, tx, li));
                    Set(b, at, stride, 3, 2, 2, 1, 1, 0, Avg3(tb, ta, tx));
                    Set(b, at, stride, 3, 1, 2, 0, Avg3(tc, tb, ta));
                    Set(b, at, stride, 3, 0, Avg3(td, tc, tb));
                    return;

                case BVr:
                    Set(b, at, stride, 0, 0, 1, 2, Avg2(tx, ta));
                    Set(b, at, stride, 1, 0, 2, 2, Avg2(ta, tb));
                    Set(b, at, stride, 2, 0, 3, 2, Avg2(tb, tc));
                    Set(b, at, stride, 3, 0, Avg2(tc, td));
                    Set(b, at, stride, 0, 3, Avg3(lk, lj, li));
                    Set(b, at, stride, 0, 2, Avg3(lj, li, tx));
                    Set(b, at, stride, 0, 1, 1, 3, Avg3(li, tx, ta));
                    Set(b, at, stride, 1, 1, 2, 3, Avg3(tx, ta, tb));
                    Set(b, at, stride, 2, 1, 3, 3, Avg3(ta, tb, tc));
                    Set(b, at, stride, 3, 1, Avg3(tb, tc, td));
                    return;

                case BVl:
                    Set(b, at, stride, 0, 0, Avg2(ta, tb));
                    Set(b, at, stride, 1, 0, 0, 2, Avg2(tb, tc));
                    Set(b, at, stride, 2, 0, 1, 2, Avg2(tc, td));
                    Set(b, at, stride, 3, 0, 2, 2, Avg2(td, te));
                    Set(b, at, stride, 0, 1, Avg3(ta, tb, tc));
                    Set(b, at, stride, 1, 1, 0, 3, Avg3(tb, tc, td));
                    Set(b, at, stride, 2, 1, 1, 3, Avg3(tc, td, te));
                    Set(b, at, stride, 3, 1, 2, 3, Avg3(td, te, tf));
                    Set(b, at, stride, 3, 2, Avg3(te, tf, tg));
                    Set(b, at, stride, 3, 3, Avg3(tf, tg, th));
                    return;

                case BHd:
                    Set(b, at, stride, 0, 0, 2, 1, Avg2(li, tx));
                    Set(b, at, stride, 0, 1, 2, 2, Avg2(lj, li));
                    Set(b, at, stride, 0, 2, 2, 3, Avg2(lk, lj));
                    Set(b, at, stride, 0, 3, Avg2(ll, lk));
                    Set(b, at, stride, 3, 0, Avg3(ta, tb, tc));
                    Set(b, at, stride, 2, 0, Avg3(tx, ta, tb));
                    Set(b, at, stride, 1, 0, 3, 1, Avg3(li, tx, ta));
                    Set(b, at, stride, 1, 1, 3, 2, Avg3(lj, li, tx));
                    Set(b, at, stride, 1, 2, 3, 3, Avg3(lk, lj, li));
                    Set(b, at, stride, 1, 3, Avg3(ll, lk, lj));
                    return;

                default: // BHu
                    Set(b, at, stride, 0, 0, Avg2(li, lj));
                    Set(b, at, stride, 2, 0, 0, 1, Avg2(lj, lk));
                    Set(b, at, stride, 2, 1, 0, 2, Avg2(lk, ll));
                    Set(b, at, stride, 1, 0, Avg3(li, lj, lk));
                    Set(b, at, stride, 3, 0, 1, 1, Avg3(lj, lk, ll));
                    Set(b, at, stride, 3, 1, 1, 2, Avg3(lk, ll, ll));
                    Set(b, at, stride, 3, 2, 2, 2, 0, 3, 1, 3, (byte) ll);
                    Set(b, at, stride, 2, 3, 3, 3, (byte) ll);
                    return;
            }
        }

        /// <summary>
        ///     "TrueMotion": each pixel is its column's top neighbour plus its row's left neighbour minus the corner,
        ///     clamped, which carries a gradient across the block.
        /// </summary>
        private static void TrueMotion(byte[] buffer, int at, int stride, int size)
        {
            var corner = buffer[at - stride - 1];
            for (var y = 0; y < size; y++)
            {
                var left = buffer[at + y * stride - 1] - corner;
                for (var x = 0; x < size; x++)
                    buffer[at + y * stride + x] = Clip(buffer[at - stride + x] + left);
            }
        }

        private static byte Avg3(int a, int b, int c)
        {
            return (byte) ((a + 2 * b + c + 2) >> 2);
        }

        private static byte Avg2(int a, int b)
        {
            return (byte) ((a + b + 1) >> 1);
        }

        private static byte Clip(int value)
        {
            return (byte) (value < 0 ? 0 : value > 255 ? 255 : value);
        }

        private static void Fill(byte[] b, int at, int stride, byte value)
        {
            for (var y = 0; y < 4; y++)
                FillRow(b, at + y * stride, value);
        }

        private static void FillRow(byte[] b, int at, byte value)
        {
            b[at] = value;
            b[at + 1] = value;
            b[at + 2] = value;
            b[at + 3] = value;
        }

        /// <summary>Writes one value at each of the (x, y) pairs given, inside the subblock at <paramref name="at" />.</summary>
        private static void Set(byte[] b, int at, int stride, int x0, int y0, byte value)
        {
            b[at + y0 * stride + x0] = value;
        }

        private static void Set(byte[] b, int at, int stride, int x0, int y0, int x1, int y1, byte value)
        {
            b[at + y0 * stride + x0] = value;
            b[at + y1 * stride + x1] = value;
        }

        private static void Set(byte[] b, int at, int stride, int x0, int y0, int x1, int y1, int x2, int y2,
            byte value)
        {
            b[at + y0 * stride + x0] = value;
            b[at + y1 * stride + x1] = value;
            b[at + y2 * stride + x2] = value;
        }

        private static void Set(byte[] b, int at, int stride, int x0, int y0, int x1, int y1, int x2, int y2, int x3,
            int y3, byte value)
        {
            b[at + y0 * stride + x0] = value;
            b[at + y1 * stride + x1] = value;
            b[at + y2 * stride + x2] = value;
            b[at + y3 * stride + x3] = value;
        }
    }
}
