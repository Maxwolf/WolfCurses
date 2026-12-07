// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Window.Control
{
    /// <summary>Which way a straight gauge's scale runs.</summary>
    public enum GaugeOrientationEnum
    {
        /// <summary>Upright, minimum at the bottom and maximum at the top, like a thermometer.</summary>
        Vertical = 0,

        /// <summary>Lying down, minimum on the left and maximum on the right, like a fuel gauge strip.</summary>
        Horizontal = 1
    }
}
