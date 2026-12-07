// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;

namespace WolfCurses.Graphics
{
    /// <summary>
    ///     Anti-aliased shape drawing over a <see cref="PixelBuffer" />, built for instrument faces: ring sectors, tapered
    ///     needles, discs, rounded rectangles and triangles.
    ///     <para>
    ///         <b>Every shape is a signed distance.</b> Each one walks only its own clipped bounding box, measures how far
    ///         the centre of each pixel lies from the shape's edge (negative inside), and turns that into coverage with
    ///         <c>clamp(0.5 - distance, 0, 1)</c>. Coverage scales the colour's alpha and the pixel is composited through
    ///         <see cref="PixelBuffer.DrawPixel" />, so an edge pixel half inside a shape blends half of it. That single
    ///         rule is what makes a needle at an awkward angle read as a smooth line rather than a staircase, and it is
    ///         why none of the primitives here needs a supersampling pass.
    ///     </para>
    ///     <para>
    ///         <b>Angles are radians measured clockwise from straight up</b>, the way a dial is read: zero points at
    ///         twelve o'clock, a quarter turn at three. Screen rows grow downward, so the direction for angle
    ///         <c>a</c> is <c>(sin a, -cos a)</c>.
    ///     </para>
    ///     <para>
    ///         Internal on purpose. These primitives are shaped by what the gauges need and not by what a general canvas
    ///         would promise, and <see cref="PixelBuffer" /> already documents a deliberate, minimal drawing surface.
    ///     </para>
    /// </summary>
    internal static class GaugeRaster
    {
        /// <summary>A full turn, in radians.</summary>
        internal const double FullTurn = Math.PI * 2d;

        /// <summary>
        ///     Draws a filled disc with a soft edge.
        /// </summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="cx">Centre column, in pixels (a pixel's centre is at +0.5).</param>
        /// <param name="cy">Centre row, in pixels.</param>
        /// <param name="radius">Radius in pixels; zero or less draws nothing.</param>
        /// <param name="color">The colour.</param>
        internal static void Disc(PixelBuffer buffer, double cx, double cy, double radius, Rgba32 color)
        {
            if (radius <= 0d || color.A == 0)
                return;

            ForEachPixel(buffer, cx - radius, cy - radius, cx + radius, cy + radius, (px, py) =>
            {
                var dx = px - cx;
                var dy = py - cy;
                return Math.Sqrt(dx * dx + dy * dy) - radius;
            }, color);
        }

        /// <summary>
        ///     Draws a band between two radii over part of a turn, optionally with rounded ends, colouring it by how far
        ///     along the sweep each pixel lies.
        /// </summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="cx">Centre column.</param>
        /// <param name="cy">Centre row.</param>
        /// <param name="inner">Inner radius; zero gives a pie slice.</param>
        /// <param name="outer">Outer radius; must exceed <paramref name="inner" /> for anything to draw.</param>
        /// <param name="start">Start angle, clockwise from straight up.</param>
        /// <param name="sweep">How far the band runs clockwise; a full turn or more draws a complete ring.</param>
        /// <param name="roundCaps">Whether the two ends are semicircles rather than square cuts.</param>
        /// <param name="colorAt">
        ///     The colour at a fraction 0..1 along the sweep. Called once per covered pixel, so it should be cheap; pass
        ///     a constant when the band is one colour.
        /// </param>
        internal static void RingSector(PixelBuffer buffer, double cx, double cy, double inner, double outer,
            double start, double sweep, bool roundCaps, Func<double, Rgba32> colorAt)
        {
            if (outer <= inner || sweep <= 0d || colorAt == null)
                return;

            var full = sweep >= FullTurn;
            var mid = (inner + outer) / 2d;
            var half = (outer - inner) / 2d;
            var end = start + sweep;

            // The end-cap centres, used both for round caps and for the square-cut distance outside the sweep.
            var startX = cx + mid * Math.Sin(start);
            var startY = cy - mid * Math.Cos(start);
            var endX = cx + mid * Math.Sin(end);
            var endY = cy - mid * Math.Cos(end);

            var reach = outer + 1d;
            var left = Math.Max(0, (int) Math.Floor(cx - reach));
            var top = Math.Max(0, (int) Math.Floor(cy - reach));
            var right = Math.Min(buffer.Width - 1, (int) Math.Ceiling(cx + reach));
            var bottom = Math.Min(buffer.Height - 1, (int) Math.Ceiling(cy + reach));

            for (var y = top; y <= bottom; y++)
            {
                var py = y + 0.5d;
                for (var x = left; x <= right; x++)
                {
                    var px = x + 0.5d;
                    var dx = px - cx;
                    var dy = py - cy;
                    var radius = Math.Sqrt(dx * dx + dy * dy);
                    var radial = Math.Abs(radius - mid) - half;

                    // Quick reject on the radial distance alone: nothing more than a pixel outside the band can be
                    // covered, whatever the angle says. That holds for round caps too, since every point of a cap is
                    // within half the band's width of the middle radius.
                    if (radial > 1d)
                        continue;

                    double distance;
                    double along;
                    if (full)
                    {
                        distance = radial;
                        along = Wrap(Math.Atan2(dx, -dy) - start) / FullTurn;
                    }
                    else
                    {
                        var offset = Wrap(Math.Atan2(dx, -dy) - start);
                        if (offset <= sweep)
                        {
                            along = offset / sweep;

                            // Inside the angular span. Square ends still have to soften across the cut, so the arc
                            // distance to the nearer end bounds the coverage there; round ends need nothing more.
                            if (roundCaps)
                            {
                                distance = radial;
                            }
                            else
                            {
                                var toEnd = Math.Min(offset, sweep - offset) * radius;
                                distance = Math.Max(radial, -toEnd);
                            }
                        }
                        else
                        {
                            // Outside the span: measure to whichever end is nearer.
                            var beforeStart = FullTurn - offset;
                            var afterEnd = offset - sweep;
                            var nearStart = beforeStart < afterEnd;
                            along = nearStart ? 0d : 1d;

                            var capX = nearStart ? startX : endX;
                            var capY = nearStart ? startY : endY;
                            if (roundCaps)
                            {
                                var ex = px - capX;
                                var ey = py - capY;
                                distance = Math.Sqrt(ex * ex + ey * ey) - half;
                            }
                            else
                            {
                                // Distance to the square end, which is a segment across the band along the end ray.
                                var angle = nearStart ? start : end;
                                distance = DistanceToSegment(px, py,
                                    cx + inner * Math.Sin(angle), cy - inner * Math.Cos(angle),
                                    cx + outer * Math.Sin(angle), cy - outer * Math.Cos(angle));
                            }
                        }
                    }

                    var coverage = Coverage(distance);
                    if (coverage <= 0d)
                        continue;

                    Plot(buffer, x, y, colorAt(along), coverage);
                }
            }
        }

        /// <summary>
        ///     Draws a line segment whose thickness tapers from one end to the other, with rounded ends: a needle.
        /// </summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="x0">Start column.</param>
        /// <param name="y0">Start row.</param>
        /// <param name="x1">End column.</param>
        /// <param name="y1">End row.</param>
        /// <param name="radius0">Half the thickness at the start.</param>
        /// <param name="radius1">Half the thickness at the end.</param>
        /// <param name="color">The colour.</param>
        internal static void Capsule(PixelBuffer buffer, double x0, double y0, double x1, double y1, double radius0,
            double radius1, Rgba32 color)
        {
            if (color.A == 0 || (radius0 <= 0d && radius1 <= 0d))
                return;

            var bx = x1 - x0;
            var by = y1 - y0;
            var lengthSquared = bx * bx + by * by;
            var reach = Math.Max(radius0, radius1);

            ForEachPixel(buffer, Math.Min(x0, x1) - reach, Math.Min(y0, y1) - reach, Math.Max(x0, x1) + reach,
                Math.Max(y0, y1) + reach, (px, py) =>
                {
                    var ax = px - x0;
                    var ay = py - y0;
                    var h = lengthSquared > 0d ? Math.Clamp((ax * bx + ay * by) / lengthSquared, 0d, 1d) : 0d;
                    var ex = ax - bx * h;
                    var ey = ay - by * h;
                    return Math.Sqrt(ex * ex + ey * ey) - (radius0 + (radius1 - radius0) * h);
                }, color);
        }

        /// <summary>
        ///     Draws a filled rectangle with rounded corners.
        /// </summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="x">Left edge.</param>
        /// <param name="y">Top edge.</param>
        /// <param name="width">Width; zero or less draws nothing.</param>
        /// <param name="height">Height; zero or less draws nothing.</param>
        /// <param name="cornerRadius">Corner radius, clamped to half the shorter side.</param>
        /// <param name="color">The colour.</param>
        internal static void RoundRect(PixelBuffer buffer, double x, double y, double width, double height,
            double cornerRadius, Rgba32 color)
        {
            if (width <= 0d || height <= 0d || color.A == 0)
                return;

            var halfW = width / 2d;
            var halfH = height / 2d;
            var radius = Math.Clamp(cornerRadius, 0d, Math.Min(halfW, halfH));
            var cx = x + halfW;
            var cy = y + halfH;

            ForEachPixel(buffer, x, y, x + width, y + height, (px, py) =>
            {
                var qx = Math.Abs(px - cx) - (halfW - radius);
                var qy = Math.Abs(py - cy) - (halfH - radius);
                var ox = Math.Max(qx, 0d);
                var oy = Math.Max(qy, 0d);
                return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0d) - radius;
            }, color);
        }

        /// <summary>Draws a filled triangle.</summary>
        /// <param name="buffer">The image to draw into.</param>
        /// <param name="ax">First corner column.</param>
        /// <param name="ay">First corner row.</param>
        /// <param name="bx">Second corner column.</param>
        /// <param name="by">Second corner row.</param>
        /// <param name="cx">Third corner column.</param>
        /// <param name="cy">Third corner row.</param>
        /// <param name="color">The colour.</param>
        internal static void Triangle(PixelBuffer buffer, double ax, double ay, double bx, double by, double cx,
            double cy, Rgba32 color)
        {
            if (color.A == 0)
                return;

            // Orientation of the corners, so "inside" means the same thing whichever way round they were given.
            var winding = Math.Sign((bx - ax) * (cy - ay) - (by - ay) * (cx - ax));
            if (winding == 0)
                return;

            ForEachPixel(buffer, Math.Min(ax, Math.Min(bx, cx)), Math.Min(ay, Math.Min(by, cy)),
                Math.Max(ax, Math.Max(bx, cx)), Math.Max(ay, Math.Max(by, cy)), (px, py) =>
                {
                    var edge = Math.Min(DistanceToSegment(px, py, ax, ay, bx, by),
                        Math.Min(DistanceToSegment(px, py, bx, by, cx, cy), DistanceToSegment(px, py, cx, cy, ax, ay)));

                    var inside = Side(px, py, ax, ay, bx, by) * winding >= 0d &&
                                 Side(px, py, bx, by, cx, cy) * winding >= 0d &&
                                 Side(px, py, cx, cy, ax, ay) * winding >= 0d;
                    return inside ? -edge : edge;
                }, color);
        }

        /// <summary>Turns a signed distance (negative inside) into pixel coverage.</summary>
        /// <param name="distance">How far the pixel centre lies outside the shape's edge.</param>
        /// <returns>Coverage from 0 (untouched) to 1 (fully inside).</returns>
        internal static double Coverage(double distance)
        {
            return Math.Clamp(0.5d - distance, 0d, 1d);
        }

        /// <summary>The direction an angle points in, as a unit step in screen coordinates.</summary>
        /// <param name="angle">Clockwise from straight up, in radians.</param>
        /// <returns>The horizontal and vertical components.</returns>
        internal static (double X, double Y) Direction(double angle)
        {
            return (Math.Sin(angle), -Math.Cos(angle));
        }

        /// <summary>Scales a colour's alpha by a factor, for translucent variants such as glows and shadows.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="factor">0 to 1.</param>
        /// <returns>The same colour, more transparent.</returns>
        internal static Rgba32 Fade(Rgba32 color, double factor)
        {
            return new Rgba32(color.R, color.G, color.B,
                (byte) Math.Round(color.A * Math.Clamp(factor, 0d, 1d), MidpointRounding.AwayFromZero));
        }

        /// <summary>Mixes two colours, 0 giving the first and 1 the second. Alpha is taken from the first.</summary>
        /// <param name="from">The colour at 0.</param>
        /// <param name="to">The colour at 1.</param>
        /// <param name="t">How far between them.</param>
        /// <returns>The mixed colour.</returns>
        internal static Rgba32 Mix(Rgba32 from, Rgba32 to, double t)
        {
            t = Math.Clamp(t, 0d, 1d);
            return new Rgba32(Lerp(from.R, to.R, t), Lerp(from.G, to.G, t), Lerp(from.B, to.B, t), from.A);
        }

        /// <summary>
        ///     Walks the clipped bounding box of a shape, asking the distance function about each pixel centre and
        ///     compositing the colour at the coverage it implies. Expanded by a pixel on every side so the soft edge
        ///     just outside a shape's nominal extent is not cut off.
        /// </summary>
        private static void ForEachPixel(PixelBuffer buffer, double minX, double minY, double maxX, double maxY,
            Func<double, double, double> distance, Rgba32 color)
        {
            var left = Math.Max(0, (int) Math.Floor(minX - 1d));
            var top = Math.Max(0, (int) Math.Floor(minY - 1d));
            var right = Math.Min(buffer.Width - 1, (int) Math.Ceiling(maxX + 1d));
            var bottom = Math.Min(buffer.Height - 1, (int) Math.Ceiling(maxY + 1d));

            for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                var coverage = Coverage(distance(x + 0.5d, y + 0.5d));
                if (coverage > 0d)
                    Plot(buffer, x, y, color, coverage);
            }
        }

        /// <summary>Composites one pixel at a fraction of the colour's own alpha.</summary>
        private static void Plot(PixelBuffer buffer, int x, int y, Rgba32 color, double coverage)
        {
            var alpha = (byte) Math.Round(color.A * coverage, MidpointRounding.AwayFromZero);
            if (alpha == 0)
                return;

            buffer.DrawPixel(x, y, new Rgba32(color.R, color.G, color.B, alpha));
        }

        /// <summary>Euclidean distance from a point to a line segment.</summary>
        private static double DistanceToSegment(double px, double py, double ax, double ay, double bx, double by)
        {
            var abx = bx - ax;
            var aby = by - ay;
            var apx = px - ax;
            var apy = py - ay;
            var lengthSquared = abx * abx + aby * aby;
            var h = lengthSquared > 0d ? Math.Clamp((apx * abx + apy * aby) / lengthSquared, 0d, 1d) : 0d;
            var ex = apx - abx * h;
            var ey = apy - aby * h;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        /// <summary>Which side of the directed line a-b a point lies on (the sign of the cross product).</summary>
        private static double Side(double px, double py, double ax, double ay, double bx, double by)
        {
            return (bx - ax) * (py - ay) - (by - ay) * (px - ax);
        }

        /// <summary>Wraps an angle into 0 (inclusive) to a full turn (exclusive).</summary>
        private static double Wrap(double angle)
        {
            angle %= FullTurn;
            return angle < 0d ? angle + FullTurn : angle;
        }

        /// <summary>Linear interpolation between two channel values, rounded to a byte.</summary>
        private static byte Lerp(byte a, byte b, double t)
        {
            return (byte) Math.Round(a + (b - a) * t, MidpointRounding.AwayFromZero);
        }
    }
}
