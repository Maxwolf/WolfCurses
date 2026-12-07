// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;

namespace WolfCurses.Demo.Screens
{
    /// <summary>
    ///     Gives a gauge needle the weight of a real one: a critically damped spring that chases its target as fast as
    ///     it can without ever overshooting, so a reading that jumps makes the needle swing over smoothly rather than
    ///     teleport.
    ///     <para>
    ///         Lives in the demo rather than the library, like <see cref="BouncingSprite" />: the gauges draw whatever
    ///         value they are handed and remember nothing, and how a needle should move between readings is a decision
    ///         about the instrument being imitated rather than about drawing it.
    ///     </para>
    /// </summary>
    internal sealed class NeedleDamper
    {
        private double _velocity;

        /// <summary>Initializes a new instance of the <see cref="NeedleDamper" /> class.</summary>
        /// <param name="stiffness">How quickly it catches up, in radians per second; higher is snappier.</param>
        /// <param name="initial">Where the needle starts.</param>
        public NeedleDamper(double stiffness, double initial = 0d)
        {
            Stiffness = stiffness;
            Value = initial;
        }

        /// <summary>How quickly it catches up, in radians per second.</summary>
        public double Stiffness { get; }

        /// <summary>Where the needle is now.</summary>
        public double Value { get; private set; }

        /// <summary>Moves the needle toward a target over a step of time and returns where it ended up.</summary>
        /// <param name="target">Where the needle is trying to get to.</param>
        /// <param name="seconds">The length of the step.</param>
        /// <returns>The new position.</returns>
        public double Update(double target, double seconds)
        {
            // The exact solution of a critically damped spring over the step, so a long step (a stalled frame) lands
            // where it should instead of exploding the way a naive Euler step does.
            var offset = Value - target;
            var decay = Math.Exp(-Stiffness * seconds);
            var impulse = (_velocity + Stiffness * offset) * seconds;
            _velocity = (_velocity - Stiffness * impulse) * decay;
            Value = target + (offset + impulse) * decay;
            return Value;
        }
    }
}
