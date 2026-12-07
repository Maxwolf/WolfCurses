// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/31/2015@2:38 PM

using System;
using System.Text;
using WolfCurses.Graphics;

namespace WolfCurses.Core
{
    /// <summary>
    ///     Provides base functionality for rendering out the simulation state via text user interface (TUI). This class has no
    ///     idea about how other modules work and only serves to query them for string data which will be compiled into a
    ///     console only view of the simulation which is intended to be the lowest level of visualization but theoretically
    ///     anything could be a renderer for the simulation.
    ///     <para>
    ///         Frames also draw themselves: while nothing is subscribed to <see cref="ScreenBufferDirtyEvent" />, each
    ///         changed frame is written to the attached console through a <see cref="ConsolePresenter" /> this class
    ///         creates on first use — so a console host gets flicker-free presentation without writing any presentation
    ///         code at all. Subscribing to the event takes presentation over completely: the built-in presenter stands
    ///         down while any handler is attached, which is also what keeps a host that wired its own presenter (the
    ///         only way, before this existed) behaving exactly as it always did. With no console attached — output
    ///         redirected, or no terminal at all — nothing is written anywhere and the frames simply wait in the event
    ///         for whoever wants them.
    ///     </para>
    /// </summary>
    public class SceneGraph : Module.Module
    {
        /// <summary>
        ///     Fired when the screen back buffer has changed from what is currently being shown, this forces a redraw.
        /// </summary>
        public delegate void ScreenBufferDirty(string tuiContent);

        /// <summary>
        ///     Default string used when game Windows has nothing better to say.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        private const string GAMEMODE_DEFAULT_TUI = "[DEFAULT WINDOW TEXT]";

        /// <summary>
        ///     Default string used when there are no game modes at all.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        private const string GAMEMODE_EMPTY_TUI = "[NO WINDOW ATTACHED]";

        /// <summary>
        ///     Default string that is used in menu generations when the user is given a choice. Can be changed per window or form.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public const string PROMPT_TEXT_DEFAULT = "What is your choice?";

        /// <summary>
        ///     Reference to simulation that is controlling the text user interface and actually filling the screen buffer with
        ///     data.
        /// </summary>
        private readonly SimulationApp _simUnit;

        /// <summary>
        ///     Draws the frames nobody else claimed. Created on the first frame that can actually be drawn — never
        ///     earlier, so a simulation that runs headless (tests, a game engine, output piped to a file) never
        ///     constructs one and never touches the console at all.
        /// </summary>
        private ConsolePresenter _autoPresenter;

        /// <summary>
        ///     The status prefix and pre-render text of the frame being (or last) rendered: everything in front of
        ///     the window's text, which is what <see cref="FormArea" /> needs to count. Null before the first frame.
        /// </summary>
        private string _lastLead;

        /// <summary>
        ///     Initializes a new instance of the <see cref="SceneGraph" /> class.
        /// </summary>
        /// <param name="simUnit">Core simulation which is controlling the window manager.</param>
        public SceneGraph(SimulationApp simUnit)
        {
            _simUnit = simUnit;
            ScreenBuffer = string.Empty;
        }

        /// <summary>
        ///     The frame currently on screen: the exact text last rendered — spinner, window body and prompt included —
        ///     updated the moment it changes (the same moment <see cref="ScreenBufferDirtyEvent" /> fires). Public so a
        ///     host driving the simulation programmatically (a test, a bot, a screenshot tool) can read what is showing
        ///     without subscribing to the event and caching the argument itself. Empty before the first frame and after
        ///     <see cref="Clear" />.
        /// </summary>
        public string ScreenBuffer { get; private set; }

        /// <summary>
        ///     Where auto-presented frames go instead of the console. Test seam: the real path needs an attached
        ///     terminal to be observable, which a test host does not have. Null (always, outside tests) means frames
        ///     go to the built-in <see cref="ConsolePresenter" />.
        /// </summary>
        internal Action<string> AutoPresentSink { get; set; }

        /// <summary>
        ///     The built-in presenter, or null before the first drawable frame. Test seam, so a test can install a
        ///     presenter with a fake clock and output and watch the idle hook reach it.
        /// </summary>
        internal ConsolePresenter AutoPresenter
        {
            get => _autoPresenter;
            set => _autoPresenter = value;
        }

        /// <summary>
        ///     Whether the built-in <see cref="ConsolePresenter" /> draws changed frames to the console. True by
        ///     default — what lets a console host draw itself with no presentation code. Set false to run with a
        ///     console attached but nothing drawn to it: a bot or driver that reads <see cref="ScreenBuffer" /> (or
        ///     handles the event) and shows its own interface, or nothing. The intention-revealing way to get what
        ///     attaching an empty <see cref="ScreenBufferDirtyEvent" /> handler used to accomplish only as a side
        ///     effect. Ignored while a handler is attached, since a subscriber already owns presentation.
        /// </summary>
        public bool AutoPresent { get; set; } = true;

        /// <summary>
        ///     Fired when the simulation is closing and needs to clear out any data structures that it created so the program can
        ///     exit cleanly.
        /// </summary>
        public override void Destroy()
        {
            ScreenBuffer = string.Empty;
            _lastLead = null;
            _autoPresenter = null;
        }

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
        public override void OnTick(bool systemTick, bool skipDay = false)
        {
            // GetModule the current text user interface data from inheriting class. Comparison must be
            // case-sensitive: a screen differing only by letter case still needs a redraw.
            var tuiContent = OnRender();
            if (ScreenBuffer.Equals(tuiContent, StringComparison.Ordinal))
            {
                // An unchanged tick is idle time, which is when the built-in presenter repaints from scratch to heal
                // the screen (see ConsolePresenter.HealAfterIdle); a subscriber owns presentation and its own timing.
                if (ScreenBufferDirtyEvent == null && AutoPresent)
                    _autoPresenter?.OnIdle();
                return;
            }

            // Update the screen buffer with altered data.
            ScreenBuffer = tuiContent;

            // A subscriber owns presentation outright — the frame is handed over and the built-in presenter stays
            // out of it entirely. Checked per frame rather than once, so a host attaching (or detaching) a handler
            // mid-run hands presentation over (or takes it back) on the very next changed frame.
            var subscribers = ScreenBufferDirtyEvent;
            if (subscribers != null)
            {
                subscribers(ScreenBuffer);
                return;
            }

            if (AutoPresent)
                PresentToConsole(ScreenBuffer);
        }

        /// <summary>
        ///     Draws a frame nobody subscribed for. Silently does nothing without a real console to draw on — that is
        ///     not an error, it is a simulation being run headless (tests, a game engine, output piped to a file),
        ///     where the frames stay available in <see cref="ScreenBuffer" /> and the event for whoever wants them.
        /// </summary>
        /// <param name="frame">The complete frame to draw.</param>
        private void PresentToConsole(string frame)
        {
            // The test seam, when installed, stands in for the console entirely.
            var sink = AutoPresentSink;
            if (sink != null)
            {
                sink(frame);
                return;
            }

            if (AnsiConsole.SafeIsOutputRedirected())
                return;

            // First drawable frame: build the presenter that will now serve for the rest of the simulation's life.
            // Its constructor readies the console for ANSI output (VT processing on Windows + UTF-8), so nothing
            // else has to have done that first. If a subscriber later takes over and then detaches again, the
            // presenter's own per-row diff recovers on its next frame — its first draw is always a full redraw.
            _autoPresenter ??= new ConsolePresenter();
            _autoPresenter.Present(frame);
        }

        /// <summary>
        ///     Prints game Windows specific text and options.
        /// </summary>
        /// <returns>
        ///     The text user interface that is the game simulation.<see cref="string" />.
        /// </returns>
        private string OnRender()
        {
            var tui = new StringBuilder();
            tui.Append(StatusPrefix());

            // Allows the implementing simulation to control text before window is rendered out. Kept, with the
            // status in front of it, so a form asking for FormArea during this same render measures this frame.
            var preRender = _simUnit.OnPreRender();
            _lastLead = tui + preRender;
            tui.Append(preRender);

            // Prints game Windows specific text and options. This typically is menus from commands, or states showing some information.
            tui.Append($"{RenderWindow()}{Environment.NewLine}");

            // Determines if the user is allowed to see their input from buffer as they type it, or is it stored until they press enter.
            if (_simUnit.WindowManager.AcceptingInput)
            {
                var focusedWindow = _simUnit.WindowManager.FocusedWindow;

                // Mask the echoed buffer for password-style prompts so typed characters are not shown on screen.
                var inputBuffer = focusedWindow != null && focusedWindow.MaskInput
                    ? new string('*', _simUnit.InputManager.InputBuffer.Length)
                    : _simUnit.InputManager.InputBuffer;

                tui.Append(focusedWindow != null
                    ? $"{focusedWindow.PromptText} {inputBuffer}"
                    : $"{PROMPT_TEXT_DEFAULT} {inputBuffer}");
            }

            // Outputs the result of the string builder to TUI builder above.
            return tui.ToString();
        }

        /// <summary>
        ///     The text in front of <see cref="SimulationApp.OnPreRender" /> on the first line: the spinner and the
        ///     focused window and form names, all of it, just the spinner, or nothing, as
        ///     <see cref="SimulationApp.ShowDebugStatus" /> and <see cref="SimulationApp.KeepTickSpinner" /> say.
        /// </summary>
        private string StatusPrefix()
        {
            if (!_simUnit.ShowDebugStatus)
                return _simUnit.KeepTickSpinner ? $"[ {_simUnit.TickPhase} ] " : string.Empty;

            // Spinning ticker that shows activity, lets us know if application hangs or freezes. Then the active
            // window's name and its current form's name, for debugging purposes.
            var windows = _simUnit.WindowManager;
            return windows.FocusedWindow?.CurrentForm != null
                ? $"[ {_simUnit.TickPhase} ] - Window({windows.Count}): {windows.FocusedWindow}({windows.FocusedWindow.CurrentForm}) - "
                : $"[ {_simUnit.TickPhase} ] - Window({windows.Count}): {windows.FocusedWindow}() - ";
        }

        /// <summary>
        ///     The rows and columns a form can fill on the current frame without anything scrolling or being cut
        ///     off: the console size, less everything the frame puts around the form.
        ///     <para>
        ///         Exactly what it subtracts, from the console height:
        ///         <list type="bullet">
        ///             <item>
        ///                 the rows taken by the status line and <see cref="SimulationApp.OnPreRender" /> text, counted
        ///                 as the line breaks in them. The form's first line continues the last of those lines, so
        ///                 pre-render text that ends with a newline costs its own row and text that does not end with
        ///                 one shares its last row with the form. With <see cref="SimulationApp.ShowDebugStatus" /> off
        ///                 and no pre-render text, nothing;
        ///             </item>
        ///             <item>
        ///                 two rows when the input prompt is showing: the blank row the frame leaves under the form
        ///                 and the prompt line itself. None when the focused screen takes no typed input, since the
        ///                 frame then ends with the form;
        ///             </item>
        ///             <item>
        ///                 the console's bottom row, which the presenter never draws on because writing there makes
        ///                 a terminal scroll.
        ///             </item>
        ///         </list>
        ///         The columns are the full console width, since rows are drawn with line wrap off.
        ///     </para>
        ///     <para>
        ///         Rows counts every line of the form's text: a leading newline (the dialogs start with one) is a
        ///         blank first line, and a trailing newline starts one more. A form returning exactly
        ///         <c>Rows</c> lines joined by newlines fills the screen to the line above the prompt.
        ///     </para>
        ///     <para>
        ///         Read it from <see cref="Window.Form.IForm.OnRenderForm" /> to get the frame being drawn, since the
        ///         pre-render text is taken from that same frame; read anywhere else, it describes the last frame
        ///         drawn. Never less than one row and one column.
        ///     </para>
        /// </summary>
        public (int Rows, int Columns) FormArea
        {
            get
            {
                var height = _simUnit.ConsoleHeight();
                var width = _simUnit.ConsoleWidth();

                var lead = _lastLead ?? StatusPrefix() + _simUnit.OnPreRender();
                var leadRows = 0;
                foreach (var character in lead)
                    if (character == '\n')
                        leadRows++;

                var promptRows = _simUnit.WindowManager?.AcceptingInput == true ? 2 : 0;

                // The visible rows the presenter manages: everything but the bottom row.
                var visible = Math.Max(1, height - 1);
                return (Math.Max(1, visible - leadRows - promptRows), Math.Max(1, width));
            }
        }

        /// <summary>Prints game Windows specific text and options.</summary>
        /// <returns>The current window text to be rendered out.<see cref="string" />.</returns>
        private string RenderWindow()
        {
            var focusedWindow = _simUnit.WindowManager.FocusedWindow;

            // A window flagged for removal is torn down on the next tick (its form and menu are already gone). Its
            // render is empty, so suppress the "[DEFAULT WINDOW TEXT]" placeholder that would otherwise flash for a
            // single frame while it is being closed (e.g. when a dialog dismisses itself).
            if (focusedWindow != null && focusedWindow.ShouldRemoveMode)
                return string.Empty;

            // If TUI for active game Windows is not null or empty then use it.
            var activeWindowText = focusedWindow?.OnRenderWindow();
            if (!string.IsNullOrEmpty(activeWindowText) && !string.IsNullOrWhiteSpace(activeWindowText))
                return activeWindowText;

            // Otherwise, display default message if null for Windows.
            return focusedWindow == null ? GAMEMODE_EMPTY_TUI : GAMEMODE_DEFAULT_TUI;
        }

        /// <summary>
        ///     Fired when the screen back buffer has changed from what is currently being shown, this forces a redraw.
        ///     <para>
        ///         Subscribing takes over presentation: while any handler is attached the built-in console presenter
        ///         stands down and the frames are yours to draw — hand them to your own
        ///         <see cref="ConsolePresenter" />, or call <see cref="AnsiGraphics.StripMarkers" /> before writing
        ///         them any other way. With no subscribers, <see cref="SceneGraph" /> presents each changed frame to
        ///         the attached console itself, so most console hosts never touch this event at all.
        ///     </para>
        /// </summary>
        public event ScreenBufferDirty ScreenBufferDirtyEvent;

        /// <summary>
        ///     Removes any and all data from the text user interface renderer.
        /// </summary>
        public void Clear()
        {
            ScreenBuffer = string.Empty;
            _lastLead = null;
        }
    }
}