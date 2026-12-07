// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/31/2015@2:38 PM

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WolfCurses.Core
{
    /// <summary>
    ///     Deals with keep track of input to the simulation via whatever form that may end up taking. The default
    ///     implementation is a text user interface (TUI) which allows for the currently accepted commands to be seen and only
    ///     then accepted.
    ///     <para>
    ///         Console keys are read automatically: on every system tick this drains everything waiting in the
    ///         console's own input buffer and routes it the standard way (<see cref="SendConsoleKey" />) — so a
    ///         console host just pumps <see cref="SimulationApp.OnTick" /> and typing works, with nothing to wire.
    ///         A host that wants to read keys itself — custom keybindings, input from somewhere that is not the
    ///         console — sets <see cref="ReadsConsoleInput" /> to false and feeds the same public methods the
    ///         automatic path uses. Headless is handled without being asked: with input redirected, or no console
    ///         at all, nothing is ever read.
    ///     </para>
    /// </summary>
    public sealed class InputManager : Module.Module
    {
        /// <summary>
        ///     Holds a constant representation of the string telling the user to press enter key to continue so we don't repeat
        ///     ourselves.
        /// </summary>
        // ReSharper disable once InconsistentNaming
        public const string PRESSENTER = "Press ENTER KEY to continue";

        /// <summary>
        ///     Reference to simulation that is controlling the input manager.
        /// </summary>
        private readonly SimulationApp _simUnit;

        /// <summary>
        ///     Holds a series of commands that need to be executed in the order they come out of the collection.
        /// </summary>
        private Queue<string> _commandQueue;

        /// <summary>
        ///     Holds key presses waiting to be handed to the focused window.
        ///     <para>
        ///         Deliberately not the command queue, which drops a command identical to one already waiting — sensible
        ///         for a state-based simulation where asking twice means nothing, and quite wrong here: holding an arrow
        ///         key is a stream of identical presses and every one of them is meant to move something.
        ///     </para>
        ///     <para>
        ///         The whole <see cref="ConsoleKeyInfo" /> is queued, not just the <see cref="ConsoleKey" />, because
        ///         the key alone cannot tell shifted punctuation apart: ',' and '&lt;' are both
        ///         <see cref="ConsoleKey.OemComma" />, and only <see cref="ConsoleKeyInfo.KeyChar" /> (or the shift
        ///         modifier) knows which one was actually pressed.
        ///     </para>
        /// </summary>
        private Queue<ConsoleKeyInfo> _keyQueue;

        /// <summary>
        ///     Holds what the mouse did, waiting to be handed to the focused window. Its own queue for the same
        ///     reason the keys have one: the command queue drops a duplicate, and two clicks on the same cell are
        ///     two shots. That matters more now than it did when a press was the only kind, since a pointer swept
        ///     back and forth across one cell boundary produces the same two events over and over.
        /// </summary>
        private Queue<MouseEvent> _mouseQueue;

        /// <summary>
        ///     Set when reading the console failed despite input not reporting as redirected — an unusual host whose
        ///     console cannot be asked for keys. Remembered so the failure costs one exception ever, not one per tick.
        /// </summary>
        private bool _consoleUnreadable;

        /// <summary>
        ///     Initializes a new instance of the <see cref="InputManager" /> class.
        /// </summary>
        /// <param name="simUnit">Core simulation which is controlling the window manager.</param>
        public InputManager(SimulationApp simUnit)
        {
            _simUnit = simUnit;
            _commandQueue = new Queue<string>();
            _keyQueue = new Queue<ConsoleKeyInfo>();
            _mouseQueue = new Queue<MouseEvent>();
            InputBuffer = string.Empty;
            ReadsConsoleInput = true;
        }

        /// <summary>
        ///     Input buffer that we will use to hold characters until need to send them to simulation.
        /// </summary>
        public string InputBuffer { get; private set; }

        /// <summary>
        ///     True when nothing is waiting to be dispatched — no queued commands, no queued key presses. The signal
        ///     <see cref="SimulationApp.PumpInput" /> settles on. Text sitting un-submitted in
        ///     <see cref="InputBuffer" /> does not count: a half-typed line is not pending work, it is a user (or
        ///     driver) that has not pressed ENTER yet.
        /// </summary>
        public bool IsIdle => (_commandQueue?.Count ?? 0) == 0 && (_keyQueue?.Count ?? 0) == 0 &&
                              (_mouseQueue?.Count ?? 0) == 0;

        /// <summary>
        ///     Whether this manager reads the console's own key buffer on every system tick (the default). Set false
        ///     when the host wants to own key reading — custom keybindings, keys that mean something to the host
        ///     before the simulation sees them, or input arriving from somewhere that is not a console — and feed
        ///     keys in through <see cref="SendConsoleKey" /> (the same routing the automatic path uses) or the
        ///     individual methods it is built from. With input redirected or no console attached the automatic read
        ///     already does nothing, so headless hosts do not need to touch this.
        /// </summary>
        public bool ReadsConsoleInput { get; set; }

        /// <summary>
        ///     Whether pointer movement is reported as well as presses and releases. Off by default.
        ///     <para>
        ///         Motion is a firehose: one event for every cell the pointer crosses, whether or not anything is
        ///         being dragged. Most screens want none of it, and the ones that do want it want it badly, so it is
        ///         asked for rather than assumed. With this off the records are dropped inside the console reader
        ///         and never reach a queue at all, which is why the applications that do not use it pay nothing.
        ///     </para>
        ///     <para>
        ///         Turning it on is what makes a visible pointer, a draggable scrollbar thumb and a swept selection
        ///         possible; none of the three can be built out of presses, however many arrive.
        ///     </para>
        /// </summary>
        public bool ReportsMouseMotion { get; set; }

        /// <summary>
        ///     Where the automatic read gets keys instead of the real console, returning null when none are waiting.
        ///     Test seam: the real path needs a console with keys in it, which a test host has no way to arrange.
        /// </summary>
        internal Func<ConsoleKeyInfo?> ConsoleKeySource { get; set; }

        /// <summary>
        ///     Fired when the simulation is closing and needs to clear out any data structures that it created so the program can
        ///     exit cleanly.
        /// </summary>
        public override void Destroy()
        {
            // Clear the input buffer.
            InputBuffer = string.Empty;

            // Clear the command queue.
            _commandQueue.Clear();
            _commandQueue = null;

            // And any key presses that arrived but were never handed on.
            _keyQueue.Clear();
            _keyQueue = null;

            _mouseQueue.Clear();
            _mouseQueue = null;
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
            // The console is read before anything is dispatched, so a key is acted on — and the frame reflecting it
            // rendered — in the very turn it arrived rather than the next one. System ticks only: simulation ticks
            // are the deterministic kind tests drive directly, and reading a live console from one would make them
            // depend on whatever happened to be typed.
            if (systemTick)
                ReadConsoleKeys();

            // Key presses first, and all of them rather than one a tick: they are moments rather than instructions, so a
            // second one waiting does not replace the first, and anything holding a key down would fall behind forever
            // if only one were spent per tick. Ahead of the early return below on purpose — a tick with no commands in
            // it is still a tick, and was the obvious way to lose every key press in a screen that has no commands.
            //
            // Dequeue BEFORE the null-conditional dispatch: `FocusedWindow?.OnKeyPressed(_keyQueue.Dequeue())` skips
            // evaluating its argument when there is no window at all, which left the queue full and this loop spinning
            // forever. That was unreachable while hosts only sent keys at windows they could see; it became real the
            // moment this class started reading the console itself, because a key can now arrive during the first
            // second of a session — before OnFirstTick has attached any window. A key nobody has focus to hear is
            // dropped, the same reasoning as ClearQueue: it has nothing to say to a window that was not there when it
            // was pressed.
            while (_keyQueue.Count > 0)
            {
                var pressed = _keyQueue.Dequeue();
                _simUnit.WindowManager.FocusedWindow?.OnKeyPressed(pressed);
            }

            // Mouse presses next, and every one of them, for all the same reasons the keys above are handled that
            // way - and one more. This sits AHEAD of the early return below rather than after it because a screen
            // being played with the mouse typically has no menu commands at all while its form is attached, so
            // dispatching behind that return would make the mouse work on menus and nowhere else.
            //
            // Dequeue BEFORE the null-conditional dispatch, or the argument is not evaluated when there is no
            // window, the queue never shrinks, and this loop spins forever. That exact bug shipped for keys.
            while (_mouseQueue.Count > 0)
            {
                var clicked = _mouseQueue.Dequeue();
                _simUnit.WindowManager.FocusedWindow?.OnMouseEvent(clicked);
            }

            // Skip if there are no commands to tick.
            if (_commandQueue.Count <= 0)
                return;

            // Dequeue the next command to send and pass along to currently active game Windows if it exists. The same
            // dequeue-first rule as the keys above — with no window the command is spent, not saved, or one typed
            // before the first window existed would wait around and fire at whatever window appears later.
            var command = _commandQueue.Dequeue();
            _simUnit.WindowManager.FocusedWindow?.SendCommand(command);
        }

        /// <summary>
        ///     Drains every key waiting in the console's own input buffer into the simulation.
        ///     <para>
        ///         WHILE it drains rather than taking one key per tick, and the difference is the entire feel of
        ///         anything being steered. Windows repeats a held key about thirty times a second into the console's
        ///         buffer; taking one per tick means the buffer only empties as fast as the host loop spins, and once
        ///         a turn is slower than a thirtieth of a second the backlog is permanent — release the arrow key and
        ///         the sprite keeps going for as long as it takes to pay off what piled up. Draining means what is
        ///         left is only ever what was actually pressed since the last turn.
        ///     </para>
        /// </summary>
        private void ReadConsoleKeys()
        {
            // The host said it reads keys itself; nothing here may compete with it for them.
            if (!ReadsConsoleInput)
                return;

            // The test seam, when installed, stands in for the console entirely.
            var source = ConsoleKeySource;
            if (source != null)
            {
                for (var fed = source(); fed.HasValue; fed = source())
                    SendConsoleKey(fed.Value);
                return;
            }

            // While a host has asked for the mouse, the platform reader owns the console read completely. It has to:
            // Console.KeyAvailable peeks and then DISCARDS every record that is not a key-down, mouse records
            // included, so a mouse reader cannot run beside it. Null unless AnsiConsole.EnableMouse() succeeded.
            var mouseReader = WindowsConsoleInput.Active;
            if (mouseReader != null)
            {
                mouseReader.Drain(SendConsoleKey, SendMouseEvent, ReportsMouseMotion);
                return;
            }

            // Redirected input has no key buffer to poll — that is not an error, it is a headless host (tests, a
            // pipe, a game engine), where input arrives through the public methods instead.
            if (_consoleUnreadable || Console.IsInputRedirected)
                return;

            try
            {
                while (Console.KeyAvailable)
                    SendConsoleKey(Console.ReadKey(true));
            }
            catch (InvalidOperationException)
            {
                // A console that reports as attached but cannot actually be read. Remember and stop asking — the
                // host still has every public method, so this quietly becomes a feed-it-yourself simulation.
                _consoleUnreadable = true;
            }
        }

        /// <summary>
        ///     Routes one console key the standard way: ENTER submits the input buffer as a command, BACKSPACE removes
        ///     the last buffered character, and every other key both offers its character to the input buffer (which
        ///     takes only printable text) and is reported to the focused window via <see cref="SendKeyPress(ConsoleKeyInfo)" /> — both,
        ///     because they are different paths on purpose: a letter is text for the prompt, an arrow key has no
        ///     character to give and would otherwise vanish, and a form listening for keys wants to hear each of them
        ///     either way.
        ///     <para>
        ///         This is what the automatic console read calls per key, public so a host that reads keys itself
        ///         (<see cref="ReadsConsoleInput" /> set false, or input from somewhere else entirely) gets identical
        ///         behavior by handing them here.
        ///     </para>
        ///     <para>
        ///         Note the ENTER and BACKSPACE cases are consumed <i>here</i>, as buffer control: neither is ever
        ///         reported as a key press, so a <c>case ConsoleKey.Enter:</c> inside an <c>OnKeyPressed</c> override
        ///         is dead code that compiles and silently never runs. ENTER reaches a form as
        ///         <see cref="WolfCurses.Window.Form.IForm.OnInputBufferReturned" /> (via the command queue), and
        ///         BACKSPACE only ever edits the buffer.
        ///     </para>
        /// </summary>
        /// <param name="keyInfo">The key exactly as the console reported it.</param>
        public void SendConsoleKey(ConsoleKeyInfo keyInfo)
        {
            // ENTER and BACKSPACE are buffer control here and reach no key handler at all, which is right for a
            // prompt and leaves a screen editing a document unable to see a backspace. Such a screen says so
            // (IForm.EditsText) and gets them as ordinary key presses instead. Asked of the focused window rather
            // than kept as a mode on this class, so the answer changes with the screen and nothing has to be unset.
            var editingText = keyInfo.Key is ConsoleKey.Enter or ConsoleKey.Backspace &&
                              _simUnit.WindowManager.EditingText;

            if (editingText)
            {
                SendKeyPress(keyInfo);
                return;
            }

            switch (keyInfo.Key)
            {
                case ConsoleKey.Enter:
                    SendInputBufferAsCommand();
                    break;
                case ConsoleKey.Backspace:
                    RemoveLastCharOfInputBuffer();
                    break;
                default:
                    AddCharToInputBuffer(keyInfo.KeyChar);
                    SendKeyPress(keyInfo);
                    break;
            }
        }

        /// <summary>
        ///     Clears the input buffer and submits whatever was in there to the simulation for processing. Implementation is left
        ///     up the game simulation itself entirely.
        /// </summary>
        public void SendInputBufferAsCommand()
        {
            // Destroy the input buffer if we are not accepting commands but return is pressed anyway, so stale
            // typed text never leaks through as a command and only an empty string is passed along.
            if (!_simUnit.WindowManager.AcceptingInput)
                InputBuffer = string.Empty;

            // Trim the result of the input so no extra whitespace at front or end exists.
            var lineBufferTrimmed = InputBuffer.Trim();

            // Send trimmed line buffer to game simulation, if not accepting input we just pass along empty string.
            AddCommandToQueue(lineBufferTrimmed);

            // Always forcefully clear the input buffer after returning it, this makes it ready for more input.
            InputBuffer = string.Empty;
        }

        /// <summary>
        ///     Fired when the simulation receives an individual character from then input system. Depending on what it is we will
        ///     do something, or not!
        /// </summary>
        /// <param name="addedKeyString">String character converted into a string representation of itself.</param>
        private void OnCharacterAddedToInputBuffer(string addedKeyString)
        {
            // Disable passing along input buffer if the simulation is not currently accepting input from the user.
            if (!_simUnit.WindowManager.AcceptingInput)
                return;

            // Add the character to the end of the input buffer.
            InputBuffer += addedKeyString;
        }

        /// <summary>
        ///     Populates an internal input buffer for the simulation that is used to eventually return a possible command string
        ///     to active game Windows.
        /// </summary>
        /// <param name="keyChar">The key Char.</param>
        public void AddCharToInputBuffer(char keyChar)
        {
            // Only printable free-text belongs in the buffer. Enter and Backspace are the caller's responsibility;
            // everything that is not a control code or an invisible formatting mark — letters, digits, spaces, and
            // punctuation alike — is valid input and may enter the buffer.
            if (!IsPrintableInputChar(keyChar))
                return;

            // Convert character to string representation of itself.
            var addedKeyString = char.ToString(keyChar);
            OnCharacterAddedToInputBuffer(addedKeyString);
        }

        /// <summary>
        ///     Appends a string of already-composed text to the input buffer for host applications that need to inject text
        ///     programmatically — pasting, pre-filling a field, or feeding an IME/composed string — without reaching into the
        ///     manager's internals via reflection. Non-printable characters (control codes such as newlines and escapes, and
        ///     zero-width / formatting marks) are stripped, exactly as they are for typed input via
        ///     <see cref="AddCharToInputBuffer" />, so injected text can neither corrupt the single-line prompt nor smuggle
        ///     control characters into a dispatched command. Like typed input, the text is only accepted while the focused
        ///     window/form is currently accepting input; otherwise it is silently dropped.
        /// </summary>
        /// <param name="text">Text to append to the input buffer. A null or empty value is ignored.</param>
        public void AppendToInputBuffer(string text)
        {
            if (string.IsNullOrEmpty(text))
                return;

            // Keep only printable characters so injected/pasted text can never smuggle newlines, escape sequences, or
            // invisible formatting marks into the single-line buffer and, from there, into a dispatched command.
            var printable = new StringBuilder(text.Length);
            foreach (var character in text)
                if (IsPrintableInputChar(character))
                    printable.Append(character);

            if (printable.Length > 0)
                OnCharacterAddedToInputBuffer(printable.ToString());
        }

        /// <summary>
        ///     Determines whether a character is printable free-text that belongs in the input buffer. Rejects control codes
        ///     (Tab, Escape, Delete, and the caller-handled Enter/Backspace) and zero-width / formatting marks (Unicode
        ///     category <see cref="UnicodeCategory.Format" />, e.g. the byte-order mark or a zero-width space) which would
        ///     otherwise sit invisibly in the buffer yet still break exact command matching or corrupt the rendered prompt.
        /// </summary>
        /// <param name="keyChar">Character to test.</param>
        /// <returns>TRUE if the character may be appended to the input buffer.</returns>
        private static bool IsPrintableInputChar(char keyChar)
        {
            return !char.IsControl(keyChar) &&
                   char.GetUnicodeCategory(keyChar) != UnicodeCategory.Format;
        }

        /// <summary>
        ///     Reports a key press to the focused window on the next tick, whatever the key was.
        ///     <para>
        ///         This is how a key that is not text gets heard at all. <see cref="AddCharToInputBuffer" /> takes
        ///         characters, and an arrow key, a function key or Home has none to give it, so the buffer drops them —
        ///         correct for a line being typed and useless for anything being steered. A host that wants both calls
        ///         both: printable keys fill the buffer as they always have <i>and</i> arrive here.
        ///     </para>
        ///     <para>
        ///         Queued rather than delivered at once so it lands inside a tick, like every other input this class
        ///         hands on: a form is free to answer a key by putting a window up, and doing that from the middle of the
        ///         host's read loop would be editing the window stack from outside the simulation's own turn.
        ///     </para>
        ///     <para>
        ///         The whole <see cref="ConsoleKeyInfo" /> travels to the window, so a form that overrides
        ///         <c>OnKeyPressed(ConsoleKeyInfo)</c> can read <see cref="ConsoleKeyInfo.KeyChar" /> and
        ///         <see cref="ConsoleKeyInfo.Modifiers" /> — the only way to tell '&lt;' from ',' when both report
        ///         <see cref="ConsoleKey.OemComma" />.
        ///     </para>
        /// </summary>
        /// <param name="keyInfo">The key press exactly as the host saw it.</param>
        public void SendKeyPress(ConsoleKeyInfo keyInfo)
        {
            _keyQueue.Enqueue(keyInfo);
        }

        /// <summary>
        ///     Reports a bare key press with no character or modifiers attached — the pre-<see cref="ConsoleKeyInfo" />
        ///     surface, kept so hosts and tests that only know the key keep working unchanged. The window receives a
        ///     <see cref="ConsoleKeyInfo" /> whose <see cref="ConsoleKeyInfo.KeyChar" /> is <c>'\0'</c>; a host that has
        ///     the real key info should send that instead, or forms cannot distinguish shifted keys.
        /// </summary>
        /// <param name="key">The key the host saw pressed.</param>
        public void SendKeyPress(ConsoleKey key)
        {
            SendKeyPress(new ConsoleKeyInfo('\0', key, false, false, false));
        }

        /// <summary>
        ///     Reports something the mouse did to the focused window on the next tick: a press, a move, a release or
        ///     a wheel notch, whichever <see cref="MouseEvent.Kind" /> says.
        ///     <para>
        ///         Queued rather than delivered at once, for the same reason <see cref="SendKeyPress(ConsoleKeyInfo)" />
        ///         is: a form is free to answer a click by putting a window up, and doing that from the middle of the
        ///         host's read loop would be editing the window stack from outside the simulation's own turn.
        ///     </para>
        ///     <para>
        ///         Public, so a host reading input itself gets identical behaviour by handing events here. Not gated
        ///         on <c>AcceptingInput</c> - that rule protects the text buffer, and a click is not text.
        ///     </para>
        /// </summary>
        /// <param name="mouse">What the mouse did, and where.</param>
        public void SendMouseEvent(MouseEvent mouse)
        {
            _mouseQueue.Enqueue(mouse);
        }

        /// <summary>
        ///     The name this door had when a press was the only thing it could carry, kept because it is public
        ///     surface a shipped package cannot take back.
        ///     <para>
        ///         <b>It was never restricted to presses</b>, which is exactly why it is worth having the other
        ///         spelling: the console reader hands every kind through this one method, so a caller feeding a move
        ///         or a wheel notch through something called <c>SendMousePress</c> reads as a mistake it is not.
        ///         Prefer <see cref="SendMouseEvent" /> in new code.
        ///     </para>
        /// </summary>
        /// <param name="mouse">What the mouse did, and where.</param>
        public void SendMousePress(MouseEvent mouse)
        {
            SendMouseEvent(mouse);
        }

        /// <summary>
        ///     Removes the last character from input buffer if greater than zero.
        /// </summary>
        public void RemoveLastCharOfInputBuffer()
        {
            if (InputBuffer.Length > 0)
                InputBuffer = InputBuffer.Remove(InputBuffer.Length - 1);
        }

        /// <summary>
        ///     Fired by messaging system or user interface that wants to interact with the simulation by sending string command
        ///     that should be able to be parsed into a valid command that can be run on the current game Windows.
        /// </summary>
        /// <param name="returnedLine">Passed in command from controller, text was trimmed but nothing more.</param>
        private void AddCommandToQueue(string returnedLine)
        {
            // Trim the input.
            var trimmedInput = returnedLine.Trim();

            // Skip if we already entered the same command, simulation is state based... no need for flooding.
            if (_commandQueue.Contains(trimmedInput))
                return;

            // Adds the command to queue to be passed to simulation when input manager is ticked.
            _commandQueue.Enqueue(trimmedInput);
        }

        /// <summary>
        ///     Removes any text data from the input buffer resetting it to an empty string again.
        /// </summary>
        public void ClearBuffer()
        {
            InputBuffer = string.Empty;
        }

        /// <summary>
        ///     Removes any commands and key presses that are waiting to be dispatched so they cannot execute against
        ///     windows created after a session reset.
        /// </summary>
        public void ClearQueue()
        {
            _commandQueue.Clear();

            // Key presses go too, for the same reason: one typed at the old session has nothing to say to the new one.
            _keyQueue.Clear();
            _mouseQueue.Clear();
        }
    }
}