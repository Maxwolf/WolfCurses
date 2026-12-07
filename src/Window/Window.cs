// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/31/2015@4:49 AM

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using WolfCurses.Core;
using WolfCurses.Graphics;
using WolfCurses.Utility;
using WolfCurses.Window.Control;
using WolfCurses.Window.Form;
using WolfCurses.Window.Menu;

namespace WolfCurses.Window
{
    /// <summary>
    ///     Facilitates the ability to control the entire simulation with the passes interface reference. Server simulation
    ///     keeps track of all currently loaded game modes and will only tick the top-most one so they can be stacked and clear
    ///     out until there are none.
    /// </summary>
    /// <typeparam name="TCommands">Enumeration of all the available commands this window supports.</typeparam>
    /// <typeparam name="TData">Window data class that will be used for this window.</typeparam>
    public abstract class Window<TCommands, TData> :
        Comparer<IWindow>,
        IComparable<Window<TCommands, TData>>,
        IEquatable<Window<TCommands, TData>>,
        IEqualityComparer<Window<TCommands, TData>>,
        IWindow
        where TCommands : struct, IComparable, IFormattable, IConvertible
        where TData : WindowData, new()
    {
        /// <summary>
        ///     Reference to simulation core which houses the window manager and other core modules.
        /// </summary>
        private readonly SimulationApp _simUnit;

        /// <summary>
        ///     Reference for mappings to go from enumeration value to action.
        /// </summary>
        private Dictionary<TCommands, Action> _menuActions;

        /// <summary>
        ///     Reference to all of the possible commands that this game Windows supports routing back to the game simulation that
        ///     spawned it.
        /// </summary>
        private List<IMenuChoice<TCommands>> _menuCommands;

        /// <summary>
        ///     Holds the footer text that we will place below menu but before input buffer text.
        /// </summary>
        private string _menuFooter;

        /// <summary>
        ///     Holds the prefix text that can go above the menu text if it exists.
        /// </summary>
        private string _menuHeader;

        /// <summary>
        ///     Reference for mappings to go from string data into a valid loaded input enumeration value.
        /// </summary>
        private Dictionary<string, TCommands> _menuMappings;

        /// <summary>
        ///     Holds the text user interface data that we are going to eventually render out to the user.
        /// </summary>
        private readonly StringBuilder _menuPrompt;

        /// <summary>
        ///     The arrow-key highlight over the menu choices. Deliberately hidden until the first arrow key arrives
        ///     (see <see cref="ListNavigator.HasSelection" />), so a window whose user only ever types numbers renders
        ///     byte-for-byte what it rendered before the highlight existed.
        /// </summary>
        private readonly ListNavigator _menuNavigator = new();

        /// <summary>
        ///     The full <see cref="ConsoleKeyInfo" /> of the key press currently being dispatched, set for the duration
        ///     of <see cref="OnKeyPressed(ConsoleKeyInfo)" /> forwarding through <see cref="OnKeyPressed(ConsoleKey)" />.
        ///     The stash exists so the legacy overload can stay the single routing point — every subclass override of it
        ///     keeps firing in exactly the situations it always did — while the form underneath still receives the whole
        ///     key info rather than a reconstruction with the character and modifiers missing.
        /// </summary>
        private ConsoleKeyInfo? _dispatchingKeyInfo;

        /// <summary>
        ///     Initializes a new instance of the <see cref="Window{TCommands,TData}" /> class.
        /// </summary>
        /// <param name="simUnit">Core simulation which is controlling the form factory.</param>
        protected Window(SimulationApp simUnit)
        {
            // Copy over reference for simulation core.
            _simUnit = simUnit;

            // Reference for our text user interface data so we can build it up in pieces.
            _menuPrompt = new StringBuilder();

            // Create the user data object casted to correct type from generics while still adhering to common base class.
            UserData = FactoryExtensions.New<TData>.Instance();

            // Determines if the menu system should show raw input names in the menu rendering or just number selections by enum value.
            ShowCommandNamesInMenu = SimulationApp.SHOW_COMMANDS;

            // Complain the generics implemented is not of an enum type.
            if (!typeof (TCommands).GetTypeInfo().IsEnum)
            {
                throw new InvalidCastException("TCommands must be an enumerated type!");
            }

            // Create empty list of menu choices.
            _menuCommands = new List<IMenuChoice<TCommands>>();

            // Dictionary of mappings for the choices and their associated values and actions.
            _menuMappings = new Dictionary<string, TCommands>();
            _menuActions = new Dictionary<TCommands, Action>();

            // Menu header and footer is empty strings by default.
            _menuHeader = string.Empty;
            _menuFooter = string.Empty;
        }

        /// <summary>
        ///     The running simulation this window belongs to, exposed to subclasses so a window's command handlers can
        ///     reach shared services — the window manager (to push another window, such as a
        ///     <see cref="WolfCurses.Controls.FileDialog" />), the shared randomizer, and so on.
        /// </summary>
        protected SimulationApp SimUnit => _simUnit;

        /// <summary>
        ///     The same simulation, answered through <see cref="IWindow" /> so forms can reach it via their parent
        ///     window (see <see cref="IWindow.SimUnit" /> for why they need to).
        /// </summary>
        SimulationApp IWindow.SimUnit => _simUnit;

        /// <summary>
        ///     Current game Windows state that is being ticked when this Windows is ticked by the underlying simulation.
        /// </summary>
        private IForm Form { get; set; }

        /// <summary>
        ///     Defines the text prefix which will go above the menu, used to show any useful information the game Windows might
        ///     need to at the top of menu selections.
        /// </summary>
        protected virtual string MenuHeader
        {
            get => _menuHeader;
            set => _menuHeader = value;
        }

        /// <summary>
        ///     Similar to the header this will define some text that should go below the menu selection but before the user input
        ///     field.
        /// </summary>
        protected virtual string MenuFooter
        {
            get => _menuFooter;
            set => _menuFooter = value;
        }

        /// <summary>
        ///     Determines if the input names for the particular action should be printed out alongside the number the user can
        ///     press to control that particular enum.
        /// </summary>
        private bool ShowCommandNamesInMenu { get; }

        /// <summary>
        ///     Intended to be overridden in abstract class by generics to provide method to return object that contains all the
        ///     data for parent game Windows.
        /// </summary>
        protected TData UserData { get; }

        /// <summary>
        ///     Determines what is asked at the bottom of a windows menu system. By default this is "What is your choice?" and can
        ///     be changed per window, and by any active forms.
        /// </summary>
        public string PromptText { get; set; } = SceneGraph.PROMPT_TEXT_DEFAULT;

        /// <summary>
        ///     When true, the scene graph echoes the input buffer as asterisks instead of the typed characters (for
        ///     password-style prompts). Off by default; a window such as a masked text-input dialog overrides this.
        /// </summary>
        public virtual bool MaskInput => false;

        /// <summary>
        ///     When true, ENTER and BACKSPACE arrive as key presses rather than being spent on the input buffer.
        ///     <para>
        ///         Answers with whatever the attached form says, because a screen that edits a document is nearly
        ///         always a form on a window rather than a window itself, and asking the form is what lets one
        ///         editor opt in without its menu window changing behaviour for every other screen it hosts. A window
        ///         that edits text with no form attached overrides this directly.
        ///     </para>
        /// </summary>
        public virtual bool EditsText => Form?.EditsText ?? false;

        /// <summary>The compare to.</summary>
        /// <param name="other">The other.</param>
        /// <returns>The <see cref="int" />.</returns>
        public int CompareTo(Window<TCommands, TData> other)
        {
            return Compare(this, other);
        }

        /// <summary>The equals.</summary>
        /// <param name="x">The x.</param>
        /// <param name="y">The y.</param>
        /// <returns>The <see cref="bool" />.</returns>
        public bool Equals(Window<TCommands, TData> x, Window<TCommands, TData> y)
        {
            if (ReferenceEquals(x, y))
                return true;

            if (x == null || y == null)
                return false;

            return x.Equals(y);
        }

        /// <summary>The get hash code.</summary>
        /// <param name="obj">The obj.</param>
        /// <returns>The <see cref="int" />.</returns>
        public int GetHashCode(Window<TCommands, TData> obj)
        {
            if (obj == null)
                throw new ArgumentNullException(nameof(obj));

            return obj.GetHashCode();
        }

        /// <summary>The equals.</summary>
        /// <param name="other">The other.</param>
        /// <returns>The <see cref="bool" />.</returns>
        public bool Equals(Window<TCommands, TData> other)
        {
            // Reference equality check
            if (this == other)
            {
                return true;
            }

            if (other == null)
            {
                return false;
            }

            if (other.GetType() != GetType())
            {
                return false;
            }

            return Equals(Form, other.Form);
        }

        /// <summary>
        ///     Intended to be overridden in abstract class by generics to provide method to return object that contains all the
        ///     data for parent game Windows.
        /// </summary>
        WindowData IWindow.UserData => UserData;

        /// <summary>
        ///     Determines if the game Windows should not be ticked if it is active but instead removed. The Windows when set to
        ///     being
        ///     removed will not actually be removed until the simulation attempts to tick it and realizes that this is set to true
        ///     and then it will be removed.
        /// </summary>
        public bool ShouldRemoveMode { get; private set; }

        /// <summary>
        ///     Sets the flag for this game Windows to be removed the next time it is ticked by the simulation.
        /// </summary>
        public void RemoveWindowNextTick()
        {
            // Forcefully detaches any state that was active before calling Windows removed. Detached BEFORE the
            // form is told, so a teardown that clears the form or removes the window again finds nothing to do
            // rather than coming back round through here.
            ShouldRemoveMode = true;

            var closing = Form;
            Form = null;
            closing?.OnFormClosing();

            // Never leave a masked (password) value sitting in the shared input buffer where a later non-masked
            // window could echo it in cleartext once this window is torn down.
            if (MaskInput)
                _simUnit.InputManager?.ClearBuffer();

            // Allows any data structures that care about themselves to save before the next tick comes.
            OnModeRemoved();
        }

        /// <summary>
        ///     Determines if user input is currently allowed to be typed and filled into the input buffer.
        /// </summary>
        /// <remarks>Default is FALSE. Setting to TRUE allows characters and input buffer to be read when submitted.</remarks>
        public virtual bool AcceptsInput => !ShouldRemoveMode;

        /// <summary>
        ///     Holds the current state which this Windows is in, a Windows will cycle through available states until it is
        ///     finished and
        ///     then detach.
        /// </summary>
        public IForm CurrentForm => Form;

        /// <summary>
        ///     Removes the current state from the active game Windows.
        /// </summary>
        public void ClearForm()
        {
            // Don't do anything if the state is already empty.
            if (Form == null)
                return;

            var closing = DetachForm();

            // A window with a default form goes back to it, which is what "back to the menu" means for a window
            // whose menu is a form. Not while the window is being removed or the whole stack is being torn down:
            // a form attached then would be created only to be dropped, and its OnFormPostCreate would run work
            // for a screen nobody will see.
            var defaultForm = DefaultForm;
            if (defaultForm != null && !ShouldRemoveMode && _simUnit?.WindowManager?.ClosingAllForms != true)
            {
                AttachForm(defaultForm);
                OnFormChanged(closing, Form);
                return;
            }

            OnFormChanged(closing, null);
        }

        /// <summary>
        ///     Detaches the current form and tells it, then fires the legacy <see cref="OnFormChange" />. Detached
        ///     first, then told, so a form that clears itself from its own teardown does not recurse.
        /// </summary>
        /// <returns>The form that was detached.</returns>
        private IForm DetachForm()
        {
            var closing = Form;
            Form = null;
            closing.OnFormClosing();

            OnFormChange();
            return closing;
        }

        /// <summary>
        ///     Creates and attaches a form with nothing attached, then fires the legacy <see cref="OnFormChange" />.
        ///     The half of <see cref="SetForm" /> that <see cref="ClearForm" /> also needs for the default form.
        /// </summary>
        /// <param name="stateType">The form type to create.</param>
        private void AttachForm(Type stateType)
        {
            // States and modes both direct calls to window manager for adding a state.
            Form = _simUnit.WindowManager.CreateStateFromType(this, stateType);

            // Fire method that will allow attaching state to know it is ready for work.
            Form.OnFormPostCreate();

            // Allows underlying parent game Windows to the state understand it changed.
            OnFormChange();
        }

        /// <summary>
        ///     Shows <see cref="DefaultForm" /> if the window has one and nothing else is attached. Called when the
        ///     window is created and on every tick, the second so a subclass whose
        ///     <see cref="OnWindowPostCreate" /> override skips the base call still ends up showing its default.
        /// </summary>
        private void EnsureDefaultForm()
        {
            if (Form != null || ShouldRemoveMode || _simUnit?.WindowManager == null)
                return;

            var defaultForm = DefaultForm;
            if (defaultForm == null)
                return;

            AttachForm(defaultForm);
            OnFormChanged(null, Form);
        }

        /// <summary>
        ///     Fired by simulation when it wants to request latest text user interface data for the game Windows, this is used to
        ///     display to user console specific information about what the simulation wants.
        /// </summary>
        /// <returns>
        ///     The windows text user interface<see cref="string" />.
        /// </returns>
        public string OnRenderWindow()
        {
            // Only add menu choices if there are some to actually add, otherwise just return string buffer now.
            _menuPrompt.Clear();
            if (_menuCommands?.Count > 0 && Form == null)
            {
                // Header text for above menu.
                if (!string.IsNullOrEmpty(MenuHeader))
                    _menuPrompt.Append($"{MenuHeader}{Environment.NewLine}{Environment.NewLine}");

                // Prints out the number and description for every menu choice.
                _menuPrompt.Append(RenderMenu());

                // Footer text for below menu.
                if (!string.IsNullOrEmpty(MenuFooter))
                    _menuPrompt.Append($"{MenuFooter}{Environment.NewLine}");
            }
            else
            {
                // Added any descriptive text about the Windows, like stats, health, weather, location, etc.
                var prependMessage = Form?.OnRenderForm();
                if (!string.IsNullOrEmpty(prependMessage))
                    _menuPrompt.Append($"{prependMessage}{Environment.NewLine}");
            }

            // Returns the string buffer we constructed for this game Windows to the simulation so it can be displayed.
            return _menuPrompt.ToString();
        }

        /// <inheritdoc />
        /// <summary>
        ///     Fired by messaging system or user interface that wants to interact with the simulation by sending string input
        ///     that should be able to be parsed into a valid input that can be run on the current game Windows.
        /// </summary>
        /// <param name="input">Passed in input from controller, text was trimmed but nothing more.</param>
        public virtual void SendCommand(string input)
        {
            // Only process menu items for game Windows when current state is null, or there are no menu choices to select from.
            if (Form == null &&
                _menuCommands?.Count > 0 &&
                !string.IsNullOrEmpty(input) &&
                !string.IsNullOrWhiteSpace(input))
            {
                // Attempt to convert the returned line into generic enum.
                Enum.TryParse(input, out TCommands parsedCommand);
                if (!(Enum.IsDefined(typeof (TCommands), parsedCommand) |
                      parsedCommand.ToString(CultureInfo.InvariantCulture).Contains(",")))
                    return;

                // Skip if the input does not match any known mapping for menu choices.
                if (!_menuMappings.ContainsKey(input))
                    return;

                // Check if the choice exists in the dictionary of choices valid for this river crossing location.
                if (!_menuActions.ContainsKey(_menuMappings[input]))
                    return;

                // Invoke the anonymous delegate method that was created when this form was attached.
                _menuActions[_menuMappings[input]].Invoke();
            }
            else
            {
                if (Form == null)
                {
                    // ENTER with nothing typed used to travel this whole pipeline just to be dropped here. Now it is
                    // the other half of arrow-key navigation: with the menu showing and a highlight summoned, an
                    // empty submit runs the highlighted choice. The choice's own action is invoked directly rather
                    // than round-tripped through the typed-command mappings, which dedupe alias enum values — the
                    // highlight points at a row on screen, so the row is what must run. Typed text always wins over
                    // the highlight, because a non-empty buffer never reaches this branch.
                    if (AcceptsInput && _menuCommands?.Count > 0 && _menuNavigator.HasSelection)
                        _menuCommands[_menuNavigator.Index].Action?.Invoke();
                    return;
                }

                // Skip if current state doesn't want our input.
                if (!Form.AllowInput)
                    return;

                // Pass the input buffer to the current state, if it manages to get this far.
                Form.OnInputBufferReturned(input);
            }
        }

        /// <summary>
        ///     Fired when the host reports a key press and this window is the focused one. A form on top hears the key
        ///     instead — a form is where anything being steered rather than typed at lives — exactly as before. With no
        ///     form and the menu showing, the arrow keys drive the menu highlight: Up and Down walk the items in
        ///     numbered order and wrap round the ends, and Left and Right cross between the columns of a menu
        ///     <see cref="MenuLayout" /> has reflowed (see <see cref="StepMenuColumn" />). Every other key still goes
        ///     nowhere, so a subclass override loses nothing. Unlike the input buffer, none of this is gated on the
        ///     window accepting input: a key press is not text and does not enter the buffer, so the rules protecting
        ///     the buffer have nothing to say about it — a form that wants to be driven by arrow keys while refusing
        ///     typed commands is an ordinary thing to want and this is what allows it.
        ///     <para>
        ///         ENTER and BACKSPACE never arrive here: <see cref="WolfCurses.Core.InputManager.SendConsoleKey" />
        ///         consumes both as buffer control before any key press is reported, so a
        ///         <c>case ConsoleKey.Enter:</c> in an override is dead code that compiles and silently never runs.
        ///         ENTER reaches a form as <see cref="IForm.OnInputBufferReturned" /> instead, and BACKSPACE only
        ///         ever edits the buffer.
        ///     </para>
        /// </summary>
        /// <param name="key">The key that was pressed.</param>
        public virtual void OnKeyPressed(ConsoleKey key)
        {
            if (Form != null)
            {
                // Hand the form the whole key info when one is riding the dispatch (the simulation always sends one);
                // a direct call to this overload has nothing better than a reconstruction with no character attached.
                Form.OnKeyPressed(_dispatchingKeyInfo ?? new ConsoleKeyInfo('\0', key, false, false, false));
                return;
            }

            // The navigator owns one axis and reports the keys it spent; whatever it left is offered to the other.
            if (_menuCommands?.Count > 0 && !_menuNavigator.HandleKey(key))
                StepMenuColumn(key);
        }

        /// <summary>
        ///     Spends Left and Right on crossing between the columns of a reflowed menu.
        ///     <see cref="ListNavigator" /> deliberately owns one axis only and leaves the other to whoever has a use
        ///     for it; a menu <see cref="MenuLayout" /> has reflowed is exactly that use. The highlight keeps the row
        ///     it is on and changes column, landing on the bottom of a column too short to have that row, and the
        ///     outer edges are walls rather than wrapping round (<see cref="MenuLayout.StepColumn" /> holds the rules
        ///     and the reasoning).
        ///     <para>
        ///         <b>A single-column menu is left completely alone</b>, which is the usual case: Left and Right stay
        ///         as inert as any other non-arrow key, so a window whose menu fits its console behaves exactly as it
        ///         did, down to never summoning a highlight nobody asked for.
        ///     </para>
        ///     <para>
        ///         The column count is worked out from the live console rather than remembered from the last render,
        ///         so a window resized between two key presses steps through the grid that is on screen now. Both
        ///         paths reach it through <see cref="MenuColumnCount" />, so what the renderer drew and what an arrow
        ///         key moves through cannot drift apart.
        ///     </para>
        /// </summary>
        /// <param name="key">The key that was pressed; anything but Left or Right is ignored.</param>
        private void StepMenuColumn(ConsoleKey key)
        {
            var delta = key switch
            {
                ConsoleKey.LeftArrow => -1,
                ConsoleKey.RightArrow => 1,
                _ => 0
            };

            if (delta == 0)
                return;

            var columns = MenuColumnCount(ConsoleWidth());
            if (columns <= 1)
                return;

            if (!_menuNavigator.HasSelection)
            {
                // The rule the vertical keys already follow: the first movement key summons the highlight rather than
                // moving one, onto whichever end of the list the key points at.
                _menuNavigator.Select(delta > 0 ? 0 : _menuCommands.Count - 1);
                return;
            }

            _menuNavigator.Select(MenuLayout.StepColumn(_menuNavigator.Index, _menuCommands.Count, columns, delta));
        }

        /// <summary>
        ///     Fired when a mouse button goes down. Hands it to the attached form, and does nothing at all when there
        ///     is not one.
        ///     <para>
        ///         <b>Deliberately asymmetric with <see cref="OnKeyPressed(ConsoleKey)" /></b>, which falls through to
        ///         the menu navigator when no form is attached. A click cannot drive a menu because nothing in this
        ///         library knows where a menu item landed on screen: <see cref="RenderMenuCommands" /> hands off to
        ///         <see cref="Menu.MenuLayout" />, which may reflow the items column-major into a grid it does not
        ///         keep, and <see cref="Core.SceneGraph" /> prepends the spinner, the window label and the
        ///         application's own pre-render text on that same first line. Hit-testing a menu needs a layout model
        ///         the library does not have, and is a larger feature than mouse input itself; until it exists a click
        ///         on a menu is swallowed quietly, exactly as a key that is not an arrow already is.
        ///     </para>
        /// </summary>
        /// <param name="mouse">Where the press landed and which button it was.</param>
        public virtual void OnMousePressed(MouseEvent mouse)
        {
            Form?.OnMousePressed(mouse);
        }

        /// <summary>
        ///     Fired for every mouse event: a press, a release, or a move.
        ///     <para>
        ///         <b>A press still travels the old road.</b> It is handed to
        ///         <see cref="OnMousePressed(MouseEvent)" />, which stays the single routing point for presses, so a
        ///         window that overrides that method keeps firing exactly when it always did and the games that were
        ///         written against it are untouched. Only releases and moves take the new path down to the form,
        ///         where a screen that wants them overrides <see cref="Form.IForm.OnMouseEvent" />.
        ///     </para>
        /// </summary>
        /// <param name="mouse">What happened, and where.</param>
        public virtual void OnMouseEvent(MouseEvent mouse)
        {
            if (mouse.Kind == MouseEventKindEnum.Press)
            {
                OnMousePressed(mouse);
                return;
            }

            Form?.OnMouseEvent(mouse);
        }

        /// <summary>
        ///     Fired when the host reports a key press with the whole <see cref="ConsoleKeyInfo" /> attached — this is
        ///     the overload the simulation dispatches. The base implementation forwards through
        ///     <see cref="OnKeyPressed(ConsoleKey)" />, which stays the single routing point so a subclass override of
        ///     either overload keeps firing exactly when it always did; the full info is stashed for the trip so the
        ///     form underneath still receives the real character and modifiers (the only way to tell '&lt;' from ','
        ///     when both report <see cref="ConsoleKey.OemComma" />). Menu navigation reads only
        ///     <see cref="ConsoleKeyInfo.Key" /> — arrows have no character and want no modifiers.
        ///     <para>
        ///         The same ENTER/BACKSPACE routing note as the other overload applies: neither ever arrives here.
        ///     </para>
        /// </summary>
        /// <param name="keyInfo">The key press exactly as the host saw it.</param>
        public virtual void OnKeyPressed(ConsoleKeyInfo keyInfo)
        {
            // Save-and-restore rather than set-and-clear, so a handler that synchronously provokes another dispatch
            // cannot wipe the info out from under the outer one.
            var previous = _dispatchingKeyInfo;
            _dispatchingKeyInfo = keyInfo;
            try
            {
                OnKeyPressed(keyInfo.Key);
            }
            finally
            {
                _dispatchingKeyInfo = previous;
            }
        }

        /// <summary>
        ///     Called after the Windows has been added to list of modes and made active.
        /// </summary>
        public virtual void OnWindowPostCreate()
        {
            // A window with a default form shows it from the start. Nothing at all happens for one without.
            EnsureDefaultForm();
        }

        /// <summary>
        ///     Called when the Windows manager in simulation makes this Windows the currently active game Windows. Depending on
        ///     order of modes this might not get called until the Windows is actually ticked by the simulation.
        /// </summary>
        public virtual void OnWindowActivate()
        {
            // Activate the current form, if one exists.
            CurrentForm?.OnFormActivate();
        }

        /// <summary>
        ///     Fired when the simulation adds a game Windows that is not this Windows. Used to execute code in other modes that
        ///     are not
        ///     the active Windows anymore one last time.
        /// </summary>
        public virtual void OnWindowAdded()
        {
            // Nothing to see here, move along...
        }

        /// <summary>The compare.</summary>
        /// <param name="x">The x.</param>
        /// <param name="y">The y.</param>
        /// <returns>The <see cref="int" />.</returns>
        public override int Compare(IWindow x, IWindow y)
        {
            if (ReferenceEquals(x, y))
                return 0;

            if (x == null)
                return -1;

            if (y == null)
                return 1;

            var result = string.Compare(x.GetType().Name, y.GetType().Name, StringComparison.Ordinal);
            if (result != 0) return result;

            return CompareForms(x.CurrentForm, y.CurrentForm);
        }

        /// <summary>The compare to.</summary>
        /// <param name="other">The other.</param>
        /// <returns>The <see cref="int" />.</returns>
        public int CompareTo(IWindow other)
        {
            return Compare(this, other);
        }

        /// <summary>Orders forms by type name, treating a missing form as less than any attached form.</summary>
        /// <param name="x">The first form, may be null.</param>
        /// <param name="y">The second form, may be null.</param>
        /// <returns>The <see cref="int" />.</returns>
        private static int CompareForms(IForm x, IForm y)
        {
            if (ReferenceEquals(x, y))
                return 0;

            if (x == null)
                return -1;

            if (y == null)
                return 1;

            return x.CompareTo(y);
        }

        /// <summary>Creates and adds the specified type of state to currently active game Windows.</summary>
        /// <param name="stateType">The state Type.</param>
        /// <remarks>If Windows does not support given state, an argument exception will be thrown!</remarks>
        public void SetForm(Type stateType)
        {
            // Clear the previous state if something happens. Detached directly rather than through ClearForm, so
            // a window with a default form does not briefly put that back in between, and OnFormChanged hears one
            // change (old to new) rather than two. The legacy OnFormChange still fires twice, as it always has.
            var previous = Form != null ? DetachForm() : null;

            AttachForm(stateType);

            OnFormChanged(previous, Form);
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
        public void OnTick(bool systemTick, bool skipDay)
        {
            EnsureDefaultForm();
            Form?.OnTick(systemTick, skipDay);
        }

        /// <summary>
        ///     Allows underlying parent game Windows to the state understand it changed.
        ///     <para>
        ///         Kept for compatibility, and it fires exactly where it always did, which includes a moment that is
        ///         not a real state: <see cref="SetForm" /> detaches the old form first and calls this with no form
        ///         attached, then attaches the new one and calls it again. An override reacting to "no form" sees a
        ///         state that lasts one call. New code should override <see cref="OnFormChanged" />, which fires once
        ///         per real change with both forms in hand.
        ///     </para>
        /// </summary>
        protected virtual void OnFormChange()
        {
            // Nothing to see here, move along...
        }

        /// <summary>
        ///     Fired once for every real change of form, after it has happened: from <see cref="SetForm" /> with
        ///     the form replaced (null if there was none) and the new one, and from <see cref="ClearForm" /> with the
        ///     form cleared and <c>null</c>, or the <see cref="DefaultForm" /> that took its place. Unlike
        ///     <see cref="OnFormChange" /> it never reports the transient empty moment inside <see cref="SetForm" />,
        ///     so an override can safely act on <paramref name="current" /> being null, including calling
        ///     <see cref="SetForm" /> from here.
        ///     <para>
        ///         Not fired when the window is removed (<see cref="RemoveWindowNextTick" />), which drops its form
        ///         without replacing it; <see cref="OnModeRemoved" /> is the hook for that.
        ///     </para>
        /// </summary>
        /// <param name="previous">The form that was attached before, or null.</param>
        /// <param name="current">The form attached now, or null.</param>
        protected virtual void OnFormChanged(IForm previous, IForm current)
        {
            // Nothing to see here, move along...
        }

        /// <summary>
        ///     The form this window shows whenever no other form is attached, or null (the default) for none, in
        ///     which case the window shows its menu as it always has.
        ///     <para>
        ///         This is the supported way to replace the built-in menu with a screen of your own: the default form
        ///         is attached when the window is created, put back after every <see cref="ClearForm" />, and is
        ///         therefore what "back to the menu" means for the window. Opening another form from it with
        ///         <see cref="SetForm" /> closes it (its <see cref="IForm.OnFormClosing" /> runs) like any other
        ///         form, and clearing that one brings a fresh default form back. A window with a default form never
        ///         shows its menu commands, since a form is always attached.
        ///     </para>
        ///     <para>
        ///         Read whenever the window needs it rather than once, so it may change over the window's life; the
        ///         new answer applies the next time no form is attached.
        ///     </para>
        /// </summary>
        protected virtual Type DefaultForm => null;

        /// <summary>
        ///     The fewest columns the menu is laid out in. 1 (the default) keeps the old behaviour: one column, and
        ///     more only once the menu is too tall for the console.
        ///     <para>
        ///         Return 2 (or more) to always lay the menu out in that many columns, column-major, so a long menu
        ///         reads 1 to 10 down the left and 11 to 20 down the right even when the console is tall enough for
        ///         one long column. The console's width still has the last word: on a console too narrow for that many
        ///         readable columns the menu falls back to as many as fit, down to one. Columns are only as wide as
        ///         their longest item needs, so on a wide console they sit side by side rather than spread across it.
        ///     </para>
        ///     <para>
        ///         Typed numbers, Up/Down (which walk the items in numbered order) and Left/Right (which cross between
        ///         columns, with the outer edges as walls) work on the grid on screen, whatever its shape.
        ///     </para>
        /// </summary>
        protected virtual int MenuMinColumns => 1;

        /// <summary>
        ///     Adds a new game Windows menu selection that will be available to send as a input for this specific game
        ///     Windows.
        /// </summary>
        /// <param name="action">Method that will be run when the choice is made.</param>
        /// <param name="command">Associated input that will trigger the respective action in the active game Windows.</param>
        /// <param name="description">Text that will be shown to user so they know what the choice means.</param>
        private void AddCommand(Action action, TCommands command, string description)
        {
            // Check to make sure the menu choice does not already exist in out collection.
            var menuChoice = new MenuChoice<TCommands>(command, action, description);
            if (_menuCommands.Contains(menuChoice))
                return;

            // Adds the input to the list of possible choices.
            _menuCommands.Add(menuChoice);

            // Keep the input mappings current so commands work before the window has ever rendered.
            RefreshCommandMappings();

            // And the highlight's world the same size as the menu, so an arrow key can never select past the end.
            _menuNavigator.Resize(_menuCommands.Count);
        }

        /// <summary>
        ///     Recalculates all of the commands mappings giving them a clear path from a string input
        /// </summary>
        private void RefreshCommandMappings()
        {
            // Clear out any previous mappings.
            _menuMappings.Clear();
            _menuActions.Clear();

            // Loop through every menu input we have.
            foreach (var menuChoice in _menuCommands)
            {
                // Add the input to the mapping dictionary, and the delegate for it's action invoker. TryAdd
                // tolerates alias enum values that share the same underlying number.
                _menuMappings.TryAdd(MenuChoiceKey(menuChoice.Command), menuChoice.Command);

                // Adds the reverse mapping for actual enumeration value input to related action.
                _menuActions.TryAdd(menuChoice.Command, menuChoice.Action);
            }
        }

        /// <summary>
        ///     Builds the menu body: the number and description of every registered menu choice, laid out for the
        ///     console. Called by <see cref="OnRenderWindow" /> while the menu is showing (commands registered and no
        ///     form attached), between <see cref="MenuHeader" /> and <see cref="MenuFooter" />. Each line, the last
        ///     included, ends with a newline.
        ///     <para>
        ///         Override to draw the menu differently while keeping everything else the menu does: typed numbers,
        ///         the arrow-key highlight and ENTER on it. Those work on the menu's own grid (see
        ///         <see cref="MenuMinColumns" />), so an override that moves items somewhere else on screen should
        ///         keep them in the same rows and columns, or the arrow keys will move a highlight the user cannot
        ///         follow. To replace the menu with a screen of your own entirely, use <see cref="DefaultForm" />.
        ///     </para>
        /// </summary>
        /// <returns>The menu text.</returns>
        protected virtual string RenderMenu()
        {
            return RenderMenuCommands();
        }

        /// <summary>
        ///     Composes the number and description for every registered menu choice. A menu that fits the terminal
        ///     is drawn one item per line exactly as it always was: the same two-space indent, or the
        ///     <see cref="ListNavigator" /> cursor once an arrow key has summoned it. A menu too tall for the
        ///     console, or a window asking for columns with <see cref="MenuMinColumns" />, is laid out in columns by
        ///     <see cref="MenuLayout" /> instead, so the input prompt beneath it stays on screen rather than being
        ///     pushed off the bottom and clipped.
        /// </summary>
        /// <returns>The composed menu.</returns>
        private string RenderMenuCommands()
        {
            var rows = new List<string>(_menuCommands.Count);
            for (var choiceIndex = 0; choiceIndex < _menuCommands.Count; choiceIndex++)
            {
                // Name of input and then description of what it does, the input is all we really care about.
                var menuChoice = _menuCommands[choiceIndex];
                var currentChoiceKey = MenuChoiceKey(menuChoice.Command);
                rows.Add(ShowCommandNamesInMenu
                    ? $"{currentChoiceKey}. {menuChoice.Command} - {menuChoice.Description}"
                    : $"{currentChoiceKey}. {menuChoice.Description}");
            }

            var highlightIndex = _menuNavigator.HasSelection ? _menuNavigator.Index : -1;

            var width = ConsoleWidth();
            return MenuLayout.ComposeGrid(rows, highlightIndex, MenuColumnCount(width), width);
        }

        /// <summary>
        ///     How many columns the menu is laid out in on a console <paramref name="width" /> wide. The one place
        ///     the answer is worked out, because the renderer and <see cref="StepMenuColumn" /> both need it and
        ///     must agree: an arrow key stepping through a grid of a different shape from the one on screen would
        ///     move the highlight somewhere the user cannot see it go.
        /// </summary>
        /// <param name="width">The console width, read once by the caller so both uses see the same value.</param>
        /// <returns>The column count, at least one.</returns>
        private int MenuColumnCount(int width)
        {
            return MenuLayout.ComputeColumnCount(_menuCommands.Count, MenuAvailableRows(), width, MenuMinColumns);
        }

        /// <summary>The console width, through the simulation so a test can set it.</summary>
        private int ConsoleWidth()
        {
            return _simUnit?.ConsoleWidth() ?? AnsiConsole.SafeWindowWidth();
        }

        /// <summary>
        ///     How many console rows the menu may fill before <see cref="MenuLayout" /> reflows it into columns: the
        ///     console's height less what the menu does not own. That is the activity spinner above it and the input
        ///     prompt below it, the blank line a header brings, and a little slack for the pre-render text the window
        ///     does not control. Reflow begins only once the list would outgrow what is left, so a menu that fits is
        ///     composed exactly as before.
        ///     <para>
        ///         One method rather than the same expression twice, because <see cref="StepMenuColumn" /> has to
        ///         reach the same answer: an arrow key stepping through a grid of a different shape from the one on
        ///         screen would move the highlight somewhere the user cannot see it go.
        ///     </para>
        /// </summary>
        /// <returns>The rows available to the menu, never fewer than one.</returns>
        private int MenuAvailableRows()
        {
            var reserved = 5 + LineCount(MenuHeader) + LineCount(MenuFooter);
            var height = _simUnit?.ConsoleHeight() ?? AnsiConsole.SafeWindowHeight();
            return Math.Max(1, height - reserved);
        }

        /// <summary>The number of newline-separated lines a header or footer occupies, zero for null or empty.</summary>
        /// <param name="text">The header or footer text.</param>
        /// <returns>The line count.</returns>
        private static int LineCount(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            var lines = 1;
            foreach (var character in text)
                if (character == '\n')
                    lines++;

            return lines;
        }

        /// <summary>
        ///     Formats the underlying numeric value of a command as the string the user must type to select it. The
        ///     "D" enum format cannot overflow and the invariant culture keeps the digits locale-independent.
        /// </summary>
        /// <param name="command">Menu command enumeration value.</param>
        /// <returns>Culture-invariant decimal string for the command.</returns>
        private static string MenuChoiceKey(TCommands command)
        {
            return command.ToString("D", CultureInfo.InvariantCulture);
        }

        /// <summary>
        ///     Adds a new game menu selection with description pulled from attribute on input enumeration. This override is not
        ///     meant for menu selections where you want to manually specify the description of the menu item, this way it will be
        ///     pulled from enum description attribute.
        /// </summary>
        /// <param name="action">Method that will be run when the choice is made.</param>
        /// <param name="command">Associated input that will trigger the respective action in the active game Windows.</param>
        protected void AddCommand(Action action, TCommands command)
        {
            AddCommand(action, command, command.ToDescriptionAttribute());
        }

        /// <summary>
        ///     Forces the menu choices to be cleared out, this is used by modes like the store to refresh the data shown in the
        ///     menu to match purchasing decisions.
        /// </summary>
        protected void ClearCommands()
        {
            // Clears both the commands added by window on create, and the mapping list generated from this class.
            _menuCommands.Clear();
            _menuMappings.Clear();
            _menuActions.Clear();

            // An empty menu has nothing to highlight; rebuilding (the store pattern) starts hidden again, which also
            // means a stale highlight can never point at whatever happens to occupy its old row number.
            _menuNavigator.Resize(0);
        }

        /// <summary>Fired when this game Windows is removed from the list of available and ticked modes in the simulation.</summary>
        protected virtual void OnModeRemoved()
        {
            _menuCommands = null;
            _menuMappings = null;
            _menuActions = null;
        }

        /// <summary>
        ///     The to string.
        /// </summary>
        /// <returns>
        ///     The <see cref="string" />.
        /// </returns>
        public override string ToString()
        {
            return GetType().Name;
        }

        /// <summary>
        ///     The get hash code.
        /// </summary>
        /// <returns>
        ///     The <see cref="int" />.
        /// </returns>
        public override int GetHashCode()
        {
            var hash = 23;
            hash = (hash*31) + GetType().Name.GetHashCode();
            return hash;
        }
    }
}