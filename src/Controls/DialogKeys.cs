// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Controls
{
    /// <summary>
    ///     The ESC rule the built-in dialogs share, in one place so the four of them cannot drift apart on whether ESC
    ///     is live or on how they advertise it.
    /// </summary>
    internal static class DialogKeys
    {
        /// <summary>
        ///     What a prompt line appends to say ESC backs out. Appended to the existing wording rather than woven
        ///     into it, so with ESC turned off a prompt reads byte-for-byte as it did before ESC did anything.
        /// </summary>
        internal const string EscapeSuffix = " (or ESC)";

        /// <summary>
        ///     Whether ESC should back out of a dialog in this simulation: on unless the application turned it off.
        ///     A form with no simulation to ask (constructed outside one, as some tests do) takes the default.
        /// </summary>
        /// <param name="simulation">The simulation the dialog is open in, or null.</param>
        /// <returns>TRUE when ESC cancels.</returns>
        internal static bool EscapeCancels(SimulationApp simulation)
        {
            return simulation?.EscapeCancelsDialogs ?? true;
        }
    }
}
