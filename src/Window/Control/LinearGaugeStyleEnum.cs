// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Window.Control
{
    /// <summary>How a <see cref="LinearGauge" /> shows its value.</summary>
    public enum LinearGaugeStyleEnum
    {
        /// <summary>A column that fills from the minimum up to the value, like the mercury in a thermometer.</summary>
        Column = 0,

        /// <summary>A single pointer that rides the scale and marks the value, like the needle of a fuel gauge.</summary>
        Pointer = 1
    }
}
