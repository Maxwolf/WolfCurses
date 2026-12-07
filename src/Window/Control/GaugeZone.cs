// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     A coloured stretch of a gauge's scale: the red line on a tachometer, the green "normal" band on an oil
    ///     pressure gauge, the amber warning sector on a temperature dial. A <see cref="Gauge" /> paints each zone on its
    ///     scale, and an indicator inside a zone takes the zone's colour unless a <see cref="Gauge.Ramp" /> is set.
    ///     <para>
    ///         The ends may be given either way round; <see cref="Contains" /> and the renderers use the lower and
    ///         upper of the two. Zones may overlap, in which case the one added last wins, which is how a narrow red
    ///         line is laid over a wider amber band without having to cut a gap in the amber.
    ///     </para>
    /// </summary>
    public readonly struct GaugeZone : IEquatable<GaugeZone>
    {
        /// <summary>Initializes a new instance of the <see cref="GaugeZone" /> struct.</summary>
        /// <param name="from">One end of the zone, in scale units.</param>
        /// <param name="to">The other end of the zone, in scale units.</param>
        /// <param name="color">The zone's colour.</param>
        public GaugeZone(double from, double to, TextColor color)
        {
            From = Math.Min(from, to);
            To = Math.Max(from, to);
            Color = color;
        }

        /// <summary>The lower end of the zone, in scale units.</summary>
        public double From { get; }

        /// <summary>The upper end of the zone, in scale units.</summary>
        public double To { get; }

        /// <summary>The zone's colour.</summary>
        public TextColor Color { get; }

        /// <summary>Whether a value lies inside the zone, both ends included.</summary>
        /// <param name="value">The value, in scale units.</param>
        /// <returns>True when <paramref name="value" /> is between <see cref="From" /> and <see cref="To" />.</returns>
        public bool Contains(double value)
        {
            return value >= From && value <= To;
        }

        /// <inheritdoc />
        public bool Equals(GaugeZone other)
        {
            return From.Equals(other.From) && To.Equals(other.To) && Color.Equals(other.Color);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is GaugeZone other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(From, To, Color);
        }

        /// <summary>Compares two zones for equality.</summary>
        public static bool operator ==(GaugeZone left, GaugeZone right)
        {
            return left.Equals(right);
        }

        /// <summary>Compares two zones for inequality.</summary>
        public static bool operator !=(GaugeZone left, GaugeZone right)
        {
            return !left.Equals(right);
        }
    }
}
