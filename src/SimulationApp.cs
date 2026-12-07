// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/31/2015@4:49 AM

using System;
using System.Collections.Generic;
using System.Reflection;
using WolfCurses.Core;
using WolfCurses.Graphics;
using WolfCurses.Utility;
using WolfCurses.Window;
using WolfCurses.Window.Control;

namespace WolfCurses
{
    /// <summary>
    ///     Base simulation application class object. This class should not be declared directly but inherited by actual
    ///     instance of game controller.
    /// </summary>
    public abstract class SimulationApp : ITick
    {
        /// <summary>
        ///     Determines if the dynamic menu system should show the command names or only numbers. If false then only numbers
        ///     will be shown.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public const bool SHOW_COMMANDS = false;

        /// <summary>
        ///     Constant for the amount of time difference that should occur from last tick and current tick in milliseconds before
        ///     the simulation logic will be ticked.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        private const double TICK_INTERVAL = 1000.0d;

        /// <summary>
        ///     Time and date of latest system tick, used to measure total elapsed time and tick simulation after each second.
        /// </summary>
        private DateTime _currentTickTime;

        /// <summary>
        ///     Last known time the simulation was ticked with logic and all sub-systems. This is not the same as a system tick
        ///     which can happen hundreds of thousands of times a second or just a few, we only measure the difference in time on
        ///     them.
        /// </summary>
        private DateTime _lastTickTime;

        /// <summary>
        ///     Spinning character pixel.
        /// </summary>
        private SpinningPixel _spinningPixel;

        /// <summary>
        ///     Cached result of the default window discovery scan, filled the first time <see cref="AllowedWindows" />
        ///     is read (during base construction, by the window factory) so later reads — the built-in controls
        ///     re-check the list on every Show — do not repeat the reflection walk. Null forever when the app
        ///     overrides <see cref="AllowedWindows" />.
        /// </summary>
        private IReadOnlyCollection<Type> _discoveredWindows;

        /// <summary>
        ///     True only while <see cref="OnFirstTick" /> is executing. Used to detect a <see cref="Restart" /> call
        ///     that originates from inside the first-tick handler (a common and idiomatic pattern) so the tick counter
        ///     reset can be suppressed; otherwise the "first tick" condition would keep re-triggering and
        ///     <see cref="OnFirstTick" /> would recurse on every subsequent tick forever.
        /// </summary>
        private bool _firstTickInProgress;

        /// <summary>
        ///     Work handed to the tick thread by <see cref="Post" />, oldest first. Locked on itself, because filling it
        ///     from other threads is the entire point of it.
        /// </summary>
        private readonly Queue<Action> _posted = new();

        /// <summary>
        ///     Built-in dialogs asked for while another was showing, waiting their turn (see
        ///     <see cref="DialogQueue" /> for the rules). Tick thread only, like every dialog call.
        /// </summary>
        private readonly DialogQueue _dialogQueue;

        /// <summary>
        ///     Initializes a new instance of the <see cref="T:TrailGame.SimulationApp" /> class, seeding the shared
        ///     <see cref="Randomizer" /> from the wall clock.
        /// </summary>
        protected SimulationApp() : this(null)
        {
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="T:TrailGame.SimulationApp" /> class with an explicit random
        ///     seed so a consuming simulation can be made fully reproducible: constructing two apps with the same seed
        ///     yields identical <see cref="Randomizer" /> sequences.
        /// </summary>
        /// <param name="randomSeed">
        ///     Seed handed to the shared <see cref="Randomizer" />, or null to seed from the wall clock as usual.
        /// </param>
        protected SimulationApp(int? randomSeed)
        {
            // Ask the terminal, once per process, which graphics protocol it can draw with, and route every image
            // through the best answer — so pictures come out as real pixels on a capable terminal and as character
            // cells anywhere else, with the host doing nothing. It has to happen before the host's key-reading loop
            // starts (the terminal answers on standard input), and constructing the simulation is the one moment
            // guaranteed to be before it. A host that already assigned ImageRenderers.Default keeps its choice;
            // this only fills in the default nobody made.
            ImageRenderers.AutoDetect();

            // We are not closing...
            IsClosing = false;

            // Date and time the simulation was started, which we use as benchmark for all future time passed.
            _lastTickTime = DateTime.UtcNow;
            _currentTickTime = DateTime.UtcNow;

            // Visual tick representations for other sub-systems.
            TotalSecondsTicked = 0;

            // Setup spinning pixel to show game is not thread locked.
            _spinningPixel = new SpinningPixel();
            TickPhase = _spinningPixel.Step();

            // Create modules needed for managing simulation. A caller-supplied seed makes the RNG reproducible.
            Random = randomSeed.HasValue ? new Randomizer(randomSeed.Value) : new Randomizer();
            WindowManager = new WindowManager(this);
            SceneGraph = new SceneGraph(this);

            // Input manager needs event hook for knowing when buffer is sent.
            InputManager = new InputManager(this);

            _dialogQueue = new DialogQueue(this);
        }

        /// <summary>
        ///     Whether ESC backs out of the built-in dialogs (<see cref="Controls.MessageBox" />,
        ///     <see cref="Controls.SelectList" />, <see cref="Controls.TextInputDialog" /> and
        ///     <see cref="Controls.FileDialog" />). True by default, because ESC is what everyone presses to get out of
        ///     a dialog and a dialog that ignores it feels broken.
        ///     <para>
        ///         ESC takes each dialog's existing way out and fires the same callback that way fires: a text prompt
        ///         and a pick list cancel (exactly a blank ENTER and a typed <c>C</c>), a file dialog cancels, and a
        ///         message box gives its "negative" answer: <c>No</c> on a yes/no box, <c>Cancel</c> on a
        ///         yes/no/cancel box, and <c>Ok</c> (plain dismissal) on an OK box.
        ///     </para>
        ///     <para>
        ///         Set it false when the application has its own use for ESC while a dialog is up; the dialogs then
        ///         ignore the key, as they always did before this existed.
        ///     </para>
        /// </summary>
        public bool EscapeCancelsDialogs { get; set; } = true;

        /// <summary>
        ///     Whether each frame starts with the debug status: the activity spinner and the focused window and form
        ///     names, as in <c>[ | ] - Window(1): MainWindow(MainMenuForm) - </c>. True by default, so existing
        ///     applications render exactly as before.
        ///     <para>
        ///         Handy while developing and noise in a finished program, where it also shares the first line with
        ///         <see cref="OnPreRender" />'s text. Set false and the frame starts with <see cref="OnPreRender" />
        ///         instead. <see cref="KeepTickSpinner" /> brings back just the spinner.
        ///     </para>
        /// </summary>
        public bool ShowDebugStatus { get; set; } = true;

        /// <summary>
        ///     With <see cref="ShowDebugStatus" /> off, keeps the activity spinner (<c>[ | ] </c>) at the start of
        ///     each frame while still dropping the window and form names. False by default. The spinner is the one
        ///     part of the status that means something to a user: it is how a frame that is not changing says
        ///     "still running" rather than "frozen". Ignored while <see cref="ShowDebugStatus" /> is on, since the
        ///     full status already includes the spinner.
        /// </summary>
        public bool KeepTickSpinner { get; set; }

        /// <summary>
        ///     Where the window and scene graph read the console size instead of the real console. Test seam, set
        ///     per simulation rather than globally so tests running in parallel cannot see each other's sizes. Null
        ///     (always, outside tests) means <see cref="AnsiConsole.SafeWindowWidth()" /> and
        ///     <see cref="AnsiConsole.SafeWindowHeight()" />.
        /// </summary>
        internal Func<(int Width, int Height)> ConsoleSizeSource { get; set; }

        /// <summary>The console width layout should use: the test seam when installed, otherwise the real console.</summary>
        /// <returns>Columns, at least one.</returns>
        internal int ConsoleWidth()
        {
            var source = ConsoleSizeSource;
            return source != null ? Math.Max(1, source().Width) : AnsiConsole.SafeWindowWidth();
        }

        /// <summary>The console height layout should use: the test seam when installed, otherwise the real console.</summary>
        /// <returns>Rows, at least one.</returns>
        internal int ConsoleHeight()
        {
            var source = ConsoleSizeSource;
            return source != null ? Math.Max(1, source().Height) : AnsiConsole.SafeWindowHeight();
        }

        /// <summary>The built-in dialogs waiting to open, for the controls' Show methods.</summary>
        internal DialogQueue Dialogs => _dialogQueue;

        /// <summary>
        ///     Runs <paramref name="action" /> on the tick thread at the next safe moment. Safe to call from any
        ///     thread; this is the supported way for background work (a network call, a file read) to get back to
        ///     the user interface, which, like the rest of the simulation, is only ever touched from the thread
        ///     calling <see cref="OnTick" />.
        ///     <para>
        ///         Posted actions run at the start of a tick, before input is dispatched and the frame is rendered,
        ///         in the order they were posted (so one thread's posts run in the order that thread made them).
        ///         Draining pauses while the focused window is pending removal, so an action never finds a window
        ///         half closed; it resumes the tick after the window is gone. An action that posts another gets it run
        ///         on a later tick rather than in the same pass, so a self-reposting action cannot stall a tick.
        ///     </para>
        ///     <para>
        ///         Opening a built-in dialog from a posted action just works: a dialog asked for while another is
        ///         showing waits its turn (see <see cref="Controls.MessageBox" />). An exception thrown by an action is
        ///         not caught here; it leaves <see cref="OnTick" /> like any other exception from tick code, and the
        ///         actions behind it stay queued for the next tick. Actions posted after <see cref="Destroy" /> are
        ///         dropped, as are any still waiting when it runs.
        ///     </para>
        /// </summary>
        /// <param name="action">The work to run on the tick thread.</param>
        public void Post(Action action)
        {
            if (action == null)
                throw new ArgumentNullException(nameof(action));

            lock (_posted)
            {
                if (IsClosing)
                    return;

                _posted.Enqueue(action);
            }
        }

        /// <summary>
        ///     Runs the actions that were waiting when the tick began, stopping early if one of them leaves the
        ///     focused window pending removal (or destroys the simulation). The snapshot count is what keeps an
        ///     action that posts another from running forever inside one tick.
        /// </summary>
        private void RunPostedActions()
        {
            int waiting;
            lock (_posted)
                waiting = _posted.Count;

            for (var i = 0; i < waiting; i++)
            {
                if (IsClosing || WindowManager?.HasPendingRemovals == true)
                    return;

                Action next;
                lock (_posted)
                {
                    if (_posted.Count == 0)
                        return;
                    next = _posted.Dequeue();
                }

                next();
            }
        }

        /// <summary>Whether <see cref="Post" /> has work waiting.</summary>
        private bool HasPostedActions
        {
            get
            {
                lock (_posted)
                    return _posted.Count > 0;
            }
        }

        /// <summary>
        ///     Determines if the simulation is currently closing down.
        /// </summary>
        public bool IsClosing { get; private set; }

        /// <summary>
        ///     Shows the current status of the simulation visually as a spinning glyph, the purpose of which is to show that there
        ///     is no hang in the simulation or logic controllers and everything is moving along and waiting for input or
        ///     displaying something to user.
        /// </summary>
        internal string TickPhase { get; private set; }

        /// <summary>
        ///     Total number of ticks that have gone by from measuring system ticks, this means this measures the total number of
        ///     seconds that have gone by using the pulses and time dilation without the use of dirty times that spawn more
        ///     threads.
        /// </summary>
        private ulong TotalSecondsTicked { get; set; }

        /// <summary>
        ///     Used for rolling the virtual dice in the simulation to determine the outcome of various events.
        /// </summary>
        public Randomizer Random { get; private set; }

        /// <summary>
        ///     Keeps track of the currently attached game Windows, which one is active, and getting text user interface data.
        /// </summary>
        public WindowManager WindowManager { get; private set; }

        /// <summary>
        ///     Handles input from the users keyboard, holds an input buffer and will push it to the simulation when return key is
        ///     pressed.
        /// </summary>
        public InputManager InputManager { get; private set; }

        /// <summary>
        ///     Shows the current state of the simulation as text only interface (TUI). Uses default constants if the attached
        ///     Windows
        ///     or state does not override this functionality and it is ticked.
        /// </summary>
        public SceneGraph SceneGraph { get; private set; }

        /// <summary>
        ///     Determines what windows the simulation will be capable of using and creating using the window managers
        ///     factory. By default this is discovered automatically, the same way <c>[ParentWindow]</c> forms are:
        ///     every concrete, non-generic <see cref="IWindow" /> implementation with a public single-parameter
        ///     (<see cref="SimulationApp" />) constructor found in <see cref="DiscoveryAssemblies" /> — which always
        ///     includes the WolfCurses library itself, so the built-in controls (file dialog, message box, select
        ///     list, text input) are available with no opt-in. Override to curate the list explicitly; an override
        ///     fully replaces discovery, which is the way to exclude a window a scanned assembly ships. Read while
        ///     the base constructor builds the window manager, so an override must return data that does not depend
        ///     on subclass fields initialized later.
        /// </summary>
        public virtual IEnumerable<Type> AllowedWindows =>
            _discoveredWindows ??= WindowDiscovery.DiscoverWindows(DiscoveryAssemblyResolver.Resolve(this));

        /// <summary>
        ///     Extra assemblies to scan for <c>[ParentWindow]</c> forms beyond the SimulationApp subclass's own assembly
        ///     and the process entry assembly. Override this to contribute forms that live in plugin or module
        ///     assemblies. Like <see cref="AllowedWindows" />, it is read while the base constructor builds the window
        ///     manager, so an override must return data that does not depend on subclass fields initialized later.
        /// </summary>
        public virtual IEnumerable<Assembly> AdditionalFormAssemblies => Array.Empty<Assembly>();

        /// <summary>
        ///     The deduped, null-free assembly set form discovery scanned: the WolfCurses library, this app's concrete
        ///     subclass assembly, the process entry assembly, and <see cref="AdditionalFormAssemblies" />. Published so
        ///     an application running attribute discovery of its own — a plugin registry, an event catalog — can walk
        ///     the same set with <c>AttributeExtensions.GetTypesWith</c> instead of reaching for
        ///     <c>Assembly.GetEntryAssembly()</c> and faking the entry assembly by reflection when hosted (a test
        ///     runner, an embedding). Empty after <see cref="Destroy" />.
        /// </summary>
        public IReadOnlyCollection<Assembly> DiscoveryAssemblies =>
            WindowManager?.FormDiscoveryAssemblies ?? Array.Empty<Assembly>();

        /// <summary>
        ///     Called when the simulation is ticked by underlying operating system, game engine, or potato. Each of these system
        ///     ticks is called at unpredictable rates, however if not a system tick that means the simulation has processed enough
        ///     of them to fire off event for fixed interval that is set in the core simulation by constant in milliseconds.
        /// </summary>
        /// <remarks>Default is one second or 1000ms.</remarks>
        /// <param name="systemTick">
        ///     TRUE if ticked unpredictably by underlying operating system, game engine, or potato. FALSE if
        ///     pulsed by game simulation at fixed interval.
        /// </param>
        /// <param name="skipDay">
        ///     Determines if the simulation has force ticked without advancing time or down the trail. Used by
        ///     special events that want to simulate passage of time without actually any actual time moving by.
        /// </param>
        public virtual void OnTick(bool systemTick, bool skipDay = false)
        {
            // No ticks allowed if simulation is shutting down.
            if (IsClosing)
                return;

            // Work handed over from other threads, then any dialog that was waiting for the screen to clear. Both
            // ahead of input and rendering, so what they change is acted on and drawn in this same tick.
            RunPostedActions();
            if (IsClosing)
                return;
            _dialogQueue.OpenNextIfClear();

            // Sends commands if queue has any.
            InputManager?.OnTick(systemTick, skipDay);

            // Back buffer for only sending text when changed.
            SceneGraph?.OnTick(systemTick, skipDay);

            // Changes game Windows and state when needed.
            WindowManager?.OnTick(systemTick, skipDay);

            // Rolls virtual dice.
            Random?.OnTick(systemTick, skipDay);

            // A module tick handler may have destroyed the simulation; stop before advancing time or counters.
            if (IsClosing)
                return;

            // System tick is from execution platform, otherwise they are linear simulation ticks.
            if (systemTick)
            {
                _currentTickTime = DateTime.UtcNow;
                var elapsedTicks = _currentTickTime.Ticks - _lastTickTime.Ticks;
                var elapsedSpan = new TimeSpan(elapsedTicks);

                // Check if more than an entire second has gone by.
                if (!(elapsedSpan.TotalMilliseconds > TICK_INTERVAL))
                    return;

                // Advance the accumulator by exactly one interval so the leftover fraction counts toward the next
                // simulation tick; snap to now only when the host stalled more than a full interval behind.
                _lastTickTime = _lastTickTime.AddMilliseconds(TICK_INTERVAL);
                if ((_currentTickTime - _lastTickTime).TotalMilliseconds > TICK_INTERVAL)
                    _lastTickTime = _currentTickTime;

                // Recursive call on ourselves to process non-system ticks.
                OnTick(false, skipDay);
            }
            else
            {
                // Increase the total seconds ticked.
                TotalSecondsTicked++;

                // Fire event for first tick when it occurs, and only then. The in-progress flag lets a Restart
                // triggered from inside OnFirstTick know not to reset the tick counter (which would otherwise make
                // this same "== 1" branch fire again on the very next tick, recursing forever).
                if (TotalSecondsTicked == 1)
                {
                    _firstTickInProgress = true;
                    try
                    {
                        OnFirstTick();
                    }
                    finally
                    {
                        _firstTickInProgress = false;
                    }
                }

                // Visual representation of ticking for debugging purposes. OnFirstTick may have destroyed the
                // simulation, taking the spinning pixel with it.
                TickPhase = _spinningPixel?.Step() ?? string.Empty;
            }
        }

        /// <summary>
        ///     Ticks the simulation until the input it was given has fully landed on screen, bounded. This is the
        ///     deterministic "press the key, then look" helper for hosts that drive the simulation programmatically —
        ///     tests, bots, screenshot tools — and it exists because one tick is not always enough: modules tick in
        ///     input → scene → window order, so a command that swaps or closes a window is dispatched on one tick, the
        ///     window stack settles at that tick's end, and only the <em>next</em> tick renders the settled state.
        ///     Callers were left writing two blind ticks and hoping; this loops instead until nothing is pending —
        ///     input queues drained, no window awaiting removal — and then ticks once more so the settled state is
        ///     what <see cref="Core.SceneGraph.ScreenBuffer" /> holds. Settling is judged on state, never on frame
        ///     equality, because the spinner changes the frame every tick.
        /// </summary>
        /// <param name="maxTicks">
        ///     Upper bound on simulation ticks, so input that keeps generating input (a command whose handler enqueues
        ///     more) cannot loop forever. The default comfortably covers any single command's dispatch-settle-render.
        /// </param>
        /// <returns>
        ///     TRUE when everything settled and the settled state has been rendered; FALSE when the bound was hit (or
        ///     the simulation closed) first.
        /// </returns>
        public bool PumpInput(int maxTicks = 8)
        {
            if (maxTicks < 1)
                throw new ArgumentOutOfRangeException(nameof(maxTicks), maxTicks,
                    "Pumping input requires at least one tick.");

            for (var i = 0; i < maxTicks; i++)
            {
                // Judged before the tick: when nothing was pending going in, this tick's render shows the settled
                // state and the pump is done. When something was pending, this tick works it off and the next pass
                // re-judges.
                // Posted work and a dialog able to open count as pending too; a dialog waiting behind one that is
                // still showing does not, since only the user answering can move it.
                var settled = (InputManager?.IsIdle ?? true) && WindowManager?.HasPendingRemovals != true &&
                              !HasPostedActions && !_dialogQueue.CanOpenNext;

                OnTick(false);

                if (IsClosing)
                    return false;
                if (settled)
                    return true;
            }

            return false;
        }

        /// <summary>
        ///     Fired when the ticker receives the first system tick event.
        /// </summary>
        protected abstract void OnFirstTick();

        /// <summary>
        ///     Fired when the simulation is closing and needs to clear out any data structures that it created so the program can
        ///     exit cleanly.
        /// </summary>
        public void Destroy()
        {
            // A second destroy on an already-destroyed simulation must not re-fire teardown hooks.
            if (IsClosing)
                return;

            // Set flag that we are closing now so we can ignore ticks during shutdown. Under the post lock, so a
            // Post racing this either lands before the queue is emptied below or sees the flag and drops itself.
            lock (_posted)
            {
                IsClosing = true;
                _posted.Clear();
            }

            _dialogQueue.Clear();

            // Allows game simulation above us to cleanup any data structures it cares about.
            OnPreDestroy();

            // Give every module the chance to run its own teardown before the references are dropped.
            InputManager?.Destroy();
            SceneGraph?.Destroy();
            WindowManager?.Destroy();
            Random?.Destroy();

            // Remove simulation presentation variables.
            _lastTickTime = DateTime.MinValue;
            _currentTickTime = DateTime.MinValue;
            TotalSecondsTicked = 0;
            _spinningPixel = null;
            TickPhase = string.Empty;

            // Remove simulation core modules.
            Random = null;
            WindowManager = null;
            SceneGraph = null;
            InputManager = null;
        }

        /// <summary>
        ///     Creates and or clears data sets required for game simulation and attaches the travel menu and the main menu to make
        ///     the program completely restarted as if fresh.
        /// </summary>
        public virtual void Restart()
        {
            // A destroyed simulation has no modules left to restart.
            if (IsClosing || WindowManager == null)
                throw new InvalidOperationException(
                    "Cannot restart a simulation that has been destroyed; create a new instance instead.");

            // Reset tick measurements so the restarted session fires OnFirstTick again just like a fresh one — but
            // only when this Restart is a genuinely new session. A Restart invoked from within OnFirstTick (the
            // idiomatic "OnFirstTick attaches the initial window by calling Restart" pattern the demo app uses)
            // is part of the current first tick, so resetting the counter there would re-satisfy the "== 1"
            // condition on the next tick and re-enter OnFirstTick every tick, endlessly wiping windows and forms.
            _lastTickTime = DateTime.UtcNow;
            _currentTickTime = _lastTickTime;
            if (!_firstTickInProgress)
                TotalSecondsTicked = 0;

            // Resets the window manager and clears out all windows and forms from previous session. Dialogs still
            // waiting to open belong to that session too, so they go with it. Posted actions are kept: they are the
            // application's own work coming back from other threads, not screens of the old session.
            _dialogQueue.Clear();
            WindowManager.Clear();

            // Clears the input buffer and any queued commands left over from last play session.
            InputManager.ClearBuffer();
            InputManager.ClearQueue();

            // Removes any text from the interface from previous session.
            SceneGraph.Clear();
        }

        /// <summary>
        ///     Called when simulation is about to destroy itself, but right before it actually does it.
        /// </summary>
        protected abstract void OnPreDestroy();

        /// <summary>
        ///     Called by the text user interface scene graph renderer before it asks the active window to render itself out for
        ///     display.
        /// </summary>
        public abstract string OnPreRender();
    }
}