// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;

namespace WolfCurses.Core
{
    /// <summary>
    ///     Puts the built-in dialogs on screen one at a time, in the order they were asked for.
    ///     <para>
    ///         Windows are single-instance per type, so a second message box cannot be shown beside the first, and
    ///         the dialogs used to throw when asked to try. That turned "show a confirm, then show Done!" and "the
    ///         download finished, tell the user" into code that had to know whether some other dialog happened to be
    ///         up, and retry later if so. Now the request waits here instead.
    ///     </para>
    ///     <para>
    ///         The rules. A dialog asked for while no dialog is showing and nothing is already waiting opens at
    ///         once, exactly as before. Otherwise it joins the back of the queue, which includes a dialog of a
    ///         different kind: one that used to open on top of the dialog showing now waits for it, so dialogs
    ///         asked for back-to-back appear in the order they were asked for. At the start of each tick, once no
    ///         dialog is showing and no window is pending removal, the oldest waiting dialog opens; only one, since
    ///         it is then the dialog showing. A dialog that is closing does not count as showing, which is what lets a
    ///         dialog's own callback (by then its window is already on the way out) open the next one straight away,
    ///         as it always could. It also means an earlier dialog's callback always fires before a later dialog
    ///         opens.
    ///     </para>
    /// </summary>
    internal sealed class DialogQueue
    {
        /// <summary>The simulation whose window stack decides when the way is clear.</summary>
        private readonly SimulationApp _simUnit;

        /// <summary>The opens waiting their turn, oldest first. Each is the deferred second half of a Show call.</summary>
        private readonly Queue<Action> _waiting = new();

        /// <summary>Initializes a new instance of the <see cref="DialogQueue" /> class.</summary>
        /// <param name="simUnit">The simulation the dialogs open in.</param>
        public DialogQueue(SimulationApp simUnit)
        {
            _simUnit = simUnit;
        }

        /// <summary>How many dialogs are waiting to open.</summary>
        public int Count => _waiting.Count;

        /// <summary>
        ///     Whether the oldest waiting dialog would open on the next tick: something is waiting, no dialog is
        ///     showing and no window is mid-removal. False while the queue only waits on a dialog the user has not
        ///     answered yet, which is what keeps <see cref="SimulationApp.PumpInput" /> from spinning on it.
        /// </summary>
        public bool CanOpenNext => _waiting.Count > 0 && IsClear();

        /// <summary>
        ///     Opens a dialog now if the way is clear, or queues the open for later. Argument checks belong in the
        ///     caller, before this, so a bad call still throws at the line that made it rather than a tick later.
        /// </summary>
        /// <param name="open">Pushes the dialog's window and configures it.</param>
        public void Open(Action open)
        {
            // Deliberately not IsClear(): a window pending removal is exactly the state a dialog's own callback runs
            // in, and opening from there has always worked at once. Holding it a tick would flash the screen
            // underneath, and reactivate it, between one dialog and the next.
            var windows = _simUnit.WindowManager;
            if (_waiting.Count == 0 && windows != null && !windows.IsModalDialogShowing)
            {
                open();
                return;
            }

            _waiting.Enqueue(open);
        }

        /// <summary>Opens the oldest waiting dialog if the way is clear. Called once at the start of every tick.</summary>
        public void OpenNextIfClear()
        {
            if (CanOpenNext)
                _waiting.Dequeue()();
        }

        /// <summary>Forgets every waiting dialog, for a restart or teardown that takes their screens away.</summary>
        public void Clear()
        {
            _waiting.Clear();
        }

        /// <summary>No built-in dialog is showing and the window stack is not about to change shape.</summary>
        private bool IsClear()
        {
            var windows = _simUnit.WindowManager;
            return windows != null && !windows.HasPendingRemovals && !windows.IsModalDialogShowing;
        }
    }
}
