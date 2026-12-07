// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     Tracks the recent peak of a fluctuating reading the way a VU meter's peak light does: it jumps straight up
    ///     to any new high, holds there for <see cref="HoldTime" />, then falls back at <see cref="FallPerSecond" />
    ///     until it meets the reading again. Feed it every frame and pass <see cref="Value" /> to
    ///     <see cref="LedGauge.Render(double, double?)" /> as the peak.
    ///     <para>
    ///         This is the only stateful piece of the gauge family, and it is separate for that reason: the gauges
    ///         themselves draw whatever they are given and remember nothing, so the same gauge can be rendered for
    ///         any number of readings without one draw leaking into the next.
    ///     </para>
    /// </summary>
    public sealed class PeakHold
    {
        private TimeSpan _held;

        /// <summary>How long a peak stays put before it starts to fall.</summary>
        public TimeSpan HoldTime { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>How fast a peak falls once its hold time is over, in scale units per second.</summary>
        public double FallPerSecond { get; set; } = 50d;

        /// <summary>The current peak, or NaN before the first reading and after <see cref="Reset" />.</summary>
        public double Value { get; private set; } = double.NaN;

        /// <summary>Feeds in a reading and the time since the last one, and returns the updated peak.</summary>
        /// <param name="sample">The reading. A value that is not a reading (NaN or an infinity) only lets time pass.</param>
        /// <param name="elapsed">The time since the previous call; negative counts as zero.</param>
        /// <returns>The peak after this reading.</returns>
        public double Update(double sample, TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
                elapsed = TimeSpan.Zero;

            var reading = !double.IsNaN(sample) && !double.IsInfinity(sample);
            if (reading && (double.IsNaN(Value) || sample >= Value))
            {
                Value = sample;
                _held = TimeSpan.Zero;
                return Value;
            }

            if (double.IsNaN(Value))
                return Value;

            // Only the part of this step that lies beyond the hold time counts toward the fall, so a step that crosses
            // the end of the hold falls by exactly what it should and not by the whole step.
            // Saturating, so a peak held for longer than TimeSpan can count does not overflow; time never runs
            // backwards.
            var before = _held;
            if (elapsed > TimeSpan.Zero)
                _held = elapsed > TimeSpan.MaxValue - _held ? TimeSpan.MaxValue : _held + elapsed;
            var falling = _held - (before > HoldTime ? before : HoldTime);
            if (falling > TimeSpan.Zero)
            {
                // A rate that is not a number does not fall; one that is negative does not rise.
                var rate = double.IsNaN(FallPerSecond) ? 0d : Math.Max(0d, FallPerSecond);
                var fallen = Value - rate * falling.TotalSeconds;
                if (double.IsNaN(fallen) || double.IsNegativeInfinity(fallen))
                    Value = reading ? sample : double.NaN;
                else
                    Value = reading ? Math.Max(sample, fallen) : fallen;
            }

            return Value;
        }

        /// <summary>Forgets the peak.</summary>
        public void Reset()
        {
            Value = double.NaN;
            _held = TimeSpan.Zero;
        }
    }
}
