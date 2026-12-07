// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;

namespace WolfCurses.Demo.Screens
{
    /// <summary>
    ///     A toy car on a looping drive so the gauge cluster has something believable to show: it pulls away hard
    ///     through the gears (the tachometer saws up to the red line and drops at every shift), cruises, brakes, and
    ///     sets off again. The coolant warms up from cold, the fuel drains with the throttle, and the turbo builds boost
    ///     with a little lag.
    ///     <para>
    ///         Nothing here is physics anyone should trust. It is tuned to look right on the instruments, which is the
    ///         only job it has.
    ///     </para>
    /// </summary>
    internal sealed class DriveSimulation
    {
        /// <summary>How long one loop of the drive lasts, in seconds.</summary>
        private const double CycleSeconds = 34d;

        /// <summary>Engine speed at idle.</summary>
        private const double IdleRpm = 850d;

        /// <summary>Where the gearbox changes up.</summary>
        private const double ShiftUpRpm = 6600d;

        /// <summary>Where the gearbox changes down.</summary>
        private const double ShiftDownRpm = 1900d;

        /// <summary>How long the throttle is cut while a gear change happens, in seconds.</summary>
        private const double ShiftPause = 0.3d;

        /// <summary>Overall reduction per gear (gearbox times final drive), first to sixth.</summary>
        private static readonly double[] _ratios = {14.0d, 8.6d, 5.9d, 4.5d, 3.6d, 2.95d};

        private double _shiftTimer;
        private double _time;

        /// <summary>Road speed in km/h.</summary>
        public double Speed { get; private set; }

        /// <summary>Engine speed in revolutions per minute.</summary>
        public double Rpm { get; private set; } = IdleRpm;

        /// <summary>The gear engaged, 1 to 6.</summary>
        public int Gear { get; private set; } = 1;

        /// <summary>Throttle opening, 0 to 1.</summary>
        public double Throttle { get; private set; }

        /// <summary>Turbo boost in bar.</summary>
        public double Boost { get; private set; }

        /// <summary>Coolant temperature in degrees Celsius.</summary>
        public double Coolant { get; private set; } = 45d;

        /// <summary>Fuel remaining, as a percentage of the tank.</summary>
        public double Fuel { get; private set; } = 82d;

        /// <summary>Advances the drive by a step of time.</summary>
        /// <param name="seconds">The length of the step.</param>
        public void Step(double seconds)
        {
            _time += seconds;
            var phase = _time % CycleSeconds;

            // The driver: flat out, then a cruise, then the brakes, then a gentler pull away.
            double wanted;
            var braking = false;
            if (phase < 14d)
                wanted = 1d;
            else if (phase < 21d)
                wanted = 0.32d;
            else if (phase < 27d)
            {
                wanted = 0d;
                braking = true;
            }
            else
                wanted = 0.65d;

            if (_shiftTimer > 0d)
            {
                _shiftTimer -= seconds;
                wanted = 0d;
            }

            Throttle += Math.Clamp(wanted - Throttle, -seconds * 4d, seconds * 4d);

            // Longitudinal motion in metres per second.
            var velocity = Speed / 3.6d;
            var ratio = _ratios[Gear - 1];
            var drive = Throttle * 0.62d * ratio;
            var drag = 0.00042d * velocity * velocity + 0.12d;
            var brake = braking ? 7.5d : 0d;
            velocity = Math.Max(0d, velocity + (drive - drag - brake) * seconds);
            Speed = velocity * 3.6d;

            // Engine speed follows the wheels through the gearbox, never dropping below idle.
            var wheelRpm = velocity / 2.0d * 60d;
            var target = Math.Max(IdleRpm + Throttle * 600d, wheelRpm * ratio);
            Rpm += (target - Rpm) * Math.Min(1d, seconds * 12d);

            if (Rpm > ShiftUpRpm && Gear < _ratios.Length)
            {
                Gear++;
                _shiftTimer = ShiftPause;
            }
            else if (Rpm < ShiftDownRpm && Gear > 1 && Throttle < 0.5d)
            {
                Gear--;
            }

            var boostTarget = Throttle * Math.Clamp((Rpm - 1500d) / 3500d, 0d, 1d) * 1.35d;
            Boost += (boostTarget - Boost) * Math.Min(1d, seconds * 3d);

            var coolantTarget = 88d + Throttle * 10d;
            Coolant += (coolantTarget - Coolant) * Math.Min(1d, seconds * 0.06d);

            Fuel -= seconds * (0.04d + Throttle * 0.4d);
            if (Fuel < 4d)
                Fuel = 100d;
        }
    }
}
