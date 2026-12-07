// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Window.Control
{
    /// <summary>One mark on a gauge's scale, as worked out once by <see cref="GaugeGeometry" /> for every renderer.</summary>
    internal readonly struct GaugeTick
    {
        /// <summary>Initializes a new instance of the <see cref="GaugeTick" /> struct.</summary>
        /// <param name="fraction">Where along the scale it sits, 0 at the minimum and 1 at the maximum.</param>
        /// <param name="value">The scale value it marks.</param>
        /// <param name="isMajor">Whether it is a labelled major tick rather than a minor one.</param>
        public GaugeTick(double fraction, double value, bool isMajor)
        {
            Fraction = fraction;
            Value = value;
            IsMajor = isMajor;
        }

        /// <summary>Where along the scale it sits, 0 at the minimum and 1 at the maximum.</summary>
        public double Fraction { get; }

        /// <summary>The scale value it marks.</summary>
        public double Value { get; }

        /// <summary>Whether it is a labelled major tick rather than a minor one.</summary>
        public bool IsMajor { get; }
    }
}
