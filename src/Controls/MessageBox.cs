// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 07/11/2026

using System;

namespace WolfCurses.Controls
{
    /// <summary>
    ///     A ready-made modal message box. Use <see cref="Show(SimulationApp,string,Action)" /> to tell the user
    ///     something (an OK dialog), <see cref="Confirm(SimulationApp,string,Action,Action,MessageBoxResultEnum)" /> to ask a yes/no question, or
    ///     <see cref="Show(SimulationApp,string,MessageBoxButtonsEnum,Action{MessageBoxResultEnum})" /> for full control over
    ///     the buttons and result. The dialog pushes itself on top of the current screen and closes itself when the
    ///     user answers.
    /// </summary>
    /// <remarks>
    ///     The message box is a window shipped in the library, so the default
    ///     <see cref="SimulationApp.AllowedWindows" /> discovers it (and its form) automatically; an app that
    ///     overrides <c>AllowedWindows</c> must include <c>typeof(MessageBoxWindow)</c> in its list. From inside a
    ///     window the simulation is available as <c>SimUnit</c>.
    /// </remarks>
    public static class MessageBox
    {
        /// <summary>Shows an OK message; <paramref name="onDismissed" /> (optional) runs when the user presses ENTER.</summary>
        public static void Show(SimulationApp simulation, string message, Action onDismissed = null)
        {
            Show(simulation, message, MessageBoxButtonsEnum.Ok, _ => onDismissed?.Invoke());
        }

        /// <summary>
        ///     Asks a yes/no question; runs <paramref name="onYes" /> or <paramref name="onNo" /> accordingly.
        ///     Kept with no optional parameters so code compiled against it keeps binding; source that passes
        ///     <c>defaultButton</c> reaches the overload below.
        /// </summary>
        public static void Confirm(SimulationApp simulation, string message, Action onYes, Action onNo)
        {
            Confirm(simulation, message, onYes, onNo, MessageBoxResultEnum.Yes);
        }

        /// <summary>
        ///     Asks a yes/no question; runs <paramref name="onYes" /> or <paramref name="onNo" /> accordingly.
        ///     <para>
        ///         <paramref name="defaultButton" /> is the button highlighted when the box opens, which is the one a
        ///         bare ENTER presses. Pass <see cref="MessageBoxResultEnum.No" /> for a destructive question
        ///         ("Delete 200 files?"), so a stray ENTER is the safe answer. Anything that is not a button on this
        ///         box falls back to the first one, Yes.
        ///     </para>
        /// </summary>
        /// <param name="simulation">The running simulation (available as <c>SimUnit</c> inside a window).</param>
        /// <param name="message">The question.</param>
        /// <param name="onYes">Runs when the user answers yes. Required.</param>
        /// <param name="onNo">Runs when the user answers no (including ESC). Optional.</param>
        /// <param name="defaultButton">The button highlighted when the box opens; Yes unless told otherwise.</param>
        public static void Confirm(SimulationApp simulation, string message, Action onYes, Action onNo = null,
            MessageBoxResultEnum defaultButton = MessageBoxResultEnum.Yes)
        {
            if (onYes == null)
                throw new ArgumentNullException(nameof(onYes));

            Show(simulation, message, MessageBoxButtonsEnum.YesNo,
                result =>
                {
                    if (result == MessageBoxResultEnum.Yes)
                        onYes();
                    else
                        onNo?.Invoke();
                },
                defaultButton);
        }

        /// <summary>Shows a message with the given buttons; the callback receives the pressed button.</summary>
        public static void Show(SimulationApp simulation, string message, MessageBoxButtonsEnum buttons,
            Action<MessageBoxResultEnum> onResult)
        {
            Show(simulation, message, buttons, onResult, DefaultFor(buttons));
        }

        /// <summary>
        ///     Shows a message with the given buttons, starting with the highlight on
        ///     <paramref name="defaultButton" />; the callback receives the pressed button.
        ///     <para>
        ///         The highlighted button is the one a bare ENTER presses. A default that is not one of
        ///         <paramref name="buttons" /> (<see cref="MessageBoxResultEnum.No" /> on an OK box, say) falls back
        ///         to the first button, as if none had been given.
        ///     </para>
        ///     <para>
        ///         Like every built-in dialog, a message box asked for while another dialog is showing waits for it:
        ///         it opens by itself once the one before has closed, in the order they were asked for, instead of
        ///         throwing as it used to. Opening the next dialog from a dialog's own callback still happens at once,
        ///         because by then the first one is already closing.
        ///     </para>
        /// </summary>
        /// <param name="simulation">The running simulation (available as <c>SimUnit</c> inside a window).</param>
        /// <param name="message">The message shown in the box.</param>
        /// <param name="buttons">Which buttons are offered.</param>
        /// <param name="onResult">Receives the pressed button. Required.</param>
        /// <param name="defaultButton">The button highlighted when the box opens.</param>
        public static void Show(SimulationApp simulation, string message, MessageBoxButtonsEnum buttons,
            Action<MessageBoxResultEnum> onResult, MessageBoxResultEnum defaultButton)
        {
            if (simulation == null)
                throw new ArgumentNullException(nameof(simulation));
            if (onResult == null)
                throw new ArgumentNullException(nameof(onResult));

            if (!IsAllowed(simulation))
                throw new InvalidOperationException(
                    "To use MessageBox, include typeof(WolfCurses.Controls.MessageBoxWindow) in your " +
                    "SimulationApp.AllowedWindows override.");

            simulation.Dialogs.Open(() => OpenNow(simulation, message, buttons, onResult, defaultButton));
        }

        /// <summary>The second half of Show, run once the dialog queue says the way is clear.</summary>
        private static void OpenNow(SimulationApp simulation, string message, MessageBoxButtonsEnum buttons,
            Action<MessageBoxResultEnum> onResult, MessageBoxResultEnum defaultButton)
        {
            simulation.WindowManager.Add(typeof (MessageBoxWindow));

            // Add re-activates an existing window of this type instead of creating a fresh one. The dialog queue
            // only opens one when no message box is showing, so this is a broken invariant rather than a busy
            // dialog; it still fails loudly instead of silently reconfiguring a window and dropping a callback.
            var focused = simulation.WindowManager.FocusedWindow;
            if (focused is not MessageBoxWindow window || window.ShouldRemoveMode ||
                focused.UserData is not MessageBoxData data || data.Initialized)
                throw new InvalidOperationException(
                    "A message box is already open or closing. Open only one at a time and wait for its callback " +
                    "before opening another.");

            data.Initialize(message, buttons, onResult, defaultButton);
        }

        /// <summary>The first button of a button set, which is the default when none is given.</summary>
        private static MessageBoxResultEnum DefaultFor(MessageBoxButtonsEnum buttons)
        {
            return buttons == MessageBoxButtonsEnum.Ok ? MessageBoxResultEnum.Ok : MessageBoxResultEnum.Yes;
        }

        private static bool IsAllowed(SimulationApp simulation)
        {
            if (simulation.AllowedWindows == null)
                return false;

            foreach (var window in simulation.AllowedWindows)
                if (window == typeof (MessageBoxWindow))
                    return true;

            return false;
        }
    }
}
