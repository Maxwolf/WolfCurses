// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     The arithmetic every gauge shares, kept in one place so the text and pixel renderers of the same gauge can
    ///     never disagree about where a value or a tick belongs.
    /// </summary>
    internal static class GaugeGeometry
    {
        /// <summary>The most intervals a scale is divided into, minor ticks included.</summary>
        internal const int MaxTicks = 10000;

        /// <summary>Whether a value is a reading at all, as opposed to NaN or an infinity.</summary>
        /// <param name="value">The value.</param>
        /// <returns>True when finite.</returns>
        internal static bool IsReading(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>
        ///     Where a value sits on the scale: 0 at the minimum, 1 at the maximum, clamped into that window so an
        ///     out-of-range reading pegs the indicator at an end the way a real needle hits its stop. A value that is
        ///     not a reading parks at 0, and so does every value on a degenerate scale whose ends coincide.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="minimum">The low end of the scale.</param>
        /// <param name="maximum">The high end of the scale.</param>
        /// <returns>The fraction, 0 to 1.</returns>
        internal static double Fraction(double value, double minimum, double maximum)
        {
            if (!IsReading(value))
                return 0d;

            var range = maximum - minimum;
            if (!(range > 0d))
                return 0d;

            // A scale spanning most of double's range has a width that overflows; halving everything keeps it finite.
            if (double.IsInfinity(range))
                return Math.Clamp((value / 2d - minimum / 2d) / (maximum / 2d - minimum / 2d), 0d, 1d);

            return Math.Clamp((value - minimum) / range, 0d, 1d);
        }

        /// <summary>The scale value at a fraction of the way along it.</summary>
        /// <param name="fraction">0 at the minimum, 1 at the maximum.</param>
        /// <param name="minimum">The low end of the scale.</param>
        /// <param name="maximum">The high end of the scale.</param>
        /// <returns>The value.</returns>
        internal static double ValueAt(double fraction, double minimum, double maximum)
        {
            // Exact at both ends, and blended rather than offset so a range as wide as double allows does not
            // overflow on the way.
            if (fraction <= 0d)
                return minimum;
            if (fraction >= 1d)
                return maximum;

            var value = minimum * (1d - fraction) + maximum * fraction;

            // A value that should be zero comes out as a rounding error either side of it, which a format prints as
            // "-0". Anything that close to zero, relative to the scale, is zero.
            var scale = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
            return Math.Abs(value) <= scale * 1e-12 ? 0d : value;
        }

        /// <summary>
        ///     The angle a fraction of the scale points at on a dial whose sweep is centred on straight up and runs
        ///     clockwise: radians, measured clockwise from twelve o'clock.
        /// </summary>
        /// <param name="fraction">0 at the minimum, 1 at the maximum.</param>
        /// <param name="sweepDegrees">The dial's total sweep in degrees.</param>
        /// <returns>The angle in radians.</returns>
        internal static double DialAngle(double fraction, double sweepDegrees)
        {
            var sweep = sweepDegrees * Math.PI / 180d;
            return -sweep / 2d + fraction * sweep;
        }

        /// <summary>
        ///     How far below the centre a dial's sweep reaches, as a fraction of its radius: zero for any sweep that
        ///     stays in the upper half, rising to one for a full turn. Used to size a dial so its arc fits the space.
        /// </summary>
        /// <param name="sweepDegrees">The dial's total sweep in degrees.</param>
        /// <returns>The depth below centre, 0 to 1.</returns>
        internal static double DepthBelowCenter(double sweepDegrees)
        {
            var half = sweepDegrees * Math.PI / 360d;
            return Math.Max(0d, -Math.Cos(half));
        }

        /// <summary>
        ///     Every tick on a scale, low to high: <paramref name="majorIntervals" /> + 1 major ticks dividing the scale
        ///     into equal intervals, and <paramref name="minorPerMajor" /> minor ticks spaced evenly inside each
        ///     interval. No major intervals means no ticks at all.
        /// </summary>
        /// <param name="minimum">The low end of the scale.</param>
        /// <param name="maximum">The high end of the scale.</param>
        /// <param name="majorIntervals">How many equal intervals the major ticks divide the scale into.</param>
        /// <param name="minorPerMajor">How many minor ticks sit between each pair of major ticks.</param>
        /// <returns>The ticks.</returns>
        internal static List<GaugeTick> Ticks(double minimum, double maximum, int majorIntervals, int minorPerMajor)
        {
            var ticks = new List<GaugeTick>();
            if (majorIntervals <= 0)
                return ticks;

            // More ticks than this cannot be told apart at any size a terminal draws, so past it the minor ticks go,
            // and then the majors are capped. Counted in long so a large product cannot wrap to a small one.
            var minor = Math.Max(0, minorPerMajor);
            var majors = majorIntervals;
            if ((long) majors * (minor + 1L) > MaxTicks)
                minor = 0;
            majors = Math.Min(majors, MaxTicks);

            var steps = majors * (minor + 1);
            for (var i = 0; i <= steps; i++)
            {
                var fraction = (double) i / steps;
                ticks.Add(new GaugeTick(fraction, ValueAt(fraction, minimum, maximum), i % (minor + 1) == 0));
            }

            return ticks;
        }

        /// <summary>
        ///     The last zone in the list that contains a value, which is the one drawn on top. Null when no zone does,
        ///     or when the value is not a reading.
        /// </summary>
        /// <param name="zones">The zones, in the order they were added.</param>
        /// <param name="value">The value.</param>
        /// <returns>The containing zone, or null.</returns>
        internal static GaugeZone? ZoneAt(IList<GaugeZone> zones, double value)
        {
            if (zones == null || !IsReading(value))
                return null;

            for (var i = zones.Count - 1; i >= 0; i--)
            {
                if (zones[i].Contains(value))
                    return zones[i];
            }

            return null;
        }
    }
}
