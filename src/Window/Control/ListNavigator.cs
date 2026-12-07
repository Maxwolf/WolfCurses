// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 07/17/2026

using System;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     The moving highlight behind every arrow-key-driven list in the library: menus, pickers, the file browser,
    ///     a message box's buttons. Pure state and arithmetic — it holds an index into a list it never sees, moves it
    ///     for navigation keys handed to <see cref="HandleKey" />, and leaves drawing to its owner (usually via
    ///     <see cref="DecorateRow" />). Like the other <see cref="WolfCurses.Window.Control" /> widgets it knows
    ///     nothing about windows, so it is unit-tested directly.
    ///     <para>
    ///         The highlight starts hidden (<see cref="HasSelection" /> false) and appears on the first movement key:
    ///         the next-key selects the first item and the previous-key the last, which is what those keys mean when
    ///         nothing is selected yet. This is also the library's compatibility stance — a menu rendered before
    ///         anyone touches an arrow key is byte-identical to one from before this class existed, so an application
    ///         (and its tests) that never uses arrows never sees a difference. Owners that want the ncurses look of a
    ///         cursor visible from the first frame call <see cref="Select" /> up front, which is what the built-in
    ///         modal controls do.
    ///     </para>
    ///     <para>
    ///         Navigation deliberately owns only one axis (<see cref="Horizontal" /> picks which), so the other axis
    ///         stays free for the owner — <see cref="HandleKey" /> reports which keys it spent, and a vertical list is
    ///         free to spend Left/Right on whatever it likes (a window's reflowed menu crosses between its columns
    ///         with them), while a horizontal button bar leaves Up/Down alone. Home/End always work; PageUp/PageDown
    ///         work when <see cref="PageSize" /> or <see cref="VisibleRows" /> is set
    ///         and clamp rather than wrap, because a page jump that teleports past an end is disorienting where a
    ///         single step wrapping around it is expected.
    ///     </para>
    ///     <para>
    ///         <b>The viewport.</b> An owner that shows only part of a long list sets <see cref="VisibleRows" /> and
    ///         draws <see cref="FirstVisible" /> up to <see cref="VisibleEnd" />; the navigator keeps the highlight
    ///         inside those rows. Before this existed every owner worked out its rows as <c>Index / PageSize</c>,
    ///         which has two faults. Pages were pinned to multiples of the page size, so when the number of rows
    ///         that fit changed (a status line appearing, a resize) every page boundary moved and the user landed on
    ///         different rows. And the view could only move a page at a time, so holding Down through thousands of
    ///         rows replaced the whole table every few rows instead of moving it one. The viewport never rounds
    ///         <see cref="FirstVisible" /> to a multiple of anything, and <see cref="ScrollMode" /> picks between
    ///         scrolling a line at a time and flipping pages. With <see cref="VisibleRows" /> left at zero none of
    ///         this happens and the navigator behaves exactly as it always has.
    ///     </para>
    /// </summary>
    public sealed class ListNavigator
    {
        /// <summary>Inverse video on: how the highlighted row is emphasized when escapes are allowed at all.</summary>
        private const string InverseOn = "\x1b[7m";

        /// <summary>Attribute reset, ending the inverse span at the end of the highlighted row.</summary>
        private const string InverseOff = "\x1b[0m";

        /// <summary>
        ///     Initializes a new instance of the <see cref="ListNavigator" /> class.
        /// </summary>
        /// <param name="count">How many items the list currently holds; grow or shrink later with <see cref="Resize" />.</param>
        /// <param name="horizontal">
        ///     True to navigate with Left/Right (a button bar), false for Up/Down (a vertical list, the default).
        /// </param>
        public ListNavigator(int count = 0, bool horizontal = false)
        {
            if (count < 0)
                throw new ArgumentOutOfRangeException(nameof(count), count, "A list cannot hold a negative number of items.");

            Count = count;
            Horizontal = horizontal;
        }

        /// <summary>How many items the list currently holds.</summary>
        public int Count { get; private set; }

        /// <summary>True when Left/Right move the highlight instead of Up/Down.</summary>
        public bool Horizontal { get; }

        /// <summary>
        ///     Whether a single step past either end comes out the other side (the default) or stops. Page jumps
        ///     always stop at the ends regardless.
        /// </summary>
        public bool Wrap { get; set; } = true;

        /// <summary>
        ///     How far PageUp/PageDown jump. Zero (the default) jumps by <see cref="VisibleRows" />, and leaves those
        ///     keys unhandled when that is zero too, for lists that are not paged. A value set here wins over the
        ///     viewport's size.
        /// </summary>
        public int PageSize { get; set; }

        /// <summary>
        ///     How many rows the owner can show. Zero (the default) means no viewport: <see cref="FirstVisible" />
        ///     stays 0, <see cref="VisibleEnd" /> is <see cref="Count" />, and the navigator behaves exactly as it
        ///     did before viewports existed.
        ///     <para>
        ///         Setting it moves <see cref="FirstVisible" /> only as far as it must: to keep the highlight on
        ///         screen, and in <see cref="ScrollModeEnum.Line" /> mode to leave no empty rows below the last item
        ///         when there are enough items to fill them. It never rounds <see cref="FirstVisible" /> to a multiple
        ///         of anything, so an owner can set this every render from whatever space it has (a header line
        ///         appearing takes a row away) without the rows on screen jumping. That rule is the point of the
        ///         property.
        ///     </para>
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
        public int VisibleRows
        {
            get => _visibleRows;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value), value, "A viewport cannot show a negative number of rows.");

                _visibleRows = value;
                ClampViewport();
            }
        }

        /// <summary>
        ///     Index of the first row on screen. Moves only when it has to, as <see cref="ScrollMode" /> says, and
        ///     is always 0 while <see cref="VisibleRows" /> is 0.
        /// </summary>
        public int FirstVisible { get; private set; }

        /// <summary>
        ///     One past the last row on screen: <c>Math.Min(Count, FirstVisible + VisibleRows)</c>, or
        ///     <see cref="Count" /> when there is no viewport. Draw rows <see cref="FirstVisible" /> up to, not
        ///     including, this.
        /// </summary>
        public int VisibleEnd => _visibleRows > 0 ? Math.Min(Count, FirstVisible + _visibleRows) : Count;

        /// <summary>
        ///     How the viewport follows the highlight when the highlight leaves it: a line at a time (the default)
        ///     or a page at a time. See <see cref="ScrollModeEnum" />.
        /// </summary>
        public ScrollModeEnum ScrollMode { get; set; } = ScrollModeEnum.Line;

        /// <summary>
        ///     How many pages of <see cref="VisibleRows" /> the list makes, for a "page x/y" caption. Never less than
        ///     one, and one when there is no viewport.
        /// </summary>
        public int PageCount => _visibleRows > 0 ? Math.Max(1, (Count + _visibleRows - 1) / _visibleRows) : 1;

        /// <summary>
        ///     The one-based page the viewport is on, worked out from <see cref="FirstVisible" />: which multiple of
        ///     <see cref="VisibleRows" /> the first row has passed, and <see cref="PageCount" /> once the last item is
        ///     on screen, so the caption reads "y/y" at the bottom of a list however it got there. For a plain
        ///     "rows 1,201 to 1,240 of 4,512" caption use <see cref="FirstVisible" />, <see cref="VisibleEnd" /> and
        ///     <see cref="Count" /> directly.
        /// </summary>
        public int PageNumber => _visibleRows <= 0 || VisibleEnd >= Count
            ? PageCount
            : Math.Min(PageCount, FirstVisible / _visibleRows + 1);

        /// <summary>Backing field for <see cref="VisibleRows" />.</summary>
        private int _visibleRows;

        /// <summary>
        ///     True once anything is highlighted. False until the first movement key (or <see cref="Select" />), and
        ///     false again whenever the list becomes empty.
        /// </summary>
        public bool HasSelection { get; private set; }

        /// <summary>The highlighted index. Only meaningful while <see cref="HasSelection" /> is true.</summary>
        public int Index { get; private set; }

        /// <summary>
        ///     Moves the highlight for a navigation key and reports whether the key was one. A false return means the
        ///     key is not this navigator's business — the owner is free to spend it on something else — and an empty
        ///     list handles nothing at all.
        /// </summary>
        /// <param name="key">The key the focused window or form was handed.</param>
        /// <returns>TRUE if the key was a navigation key this navigator consumed.</returns>
        public bool HandleKey(ConsoleKey key)
        {
            if (Count <= 0)
                return false;

            var previousKey = Horizontal ? ConsoleKey.LeftArrow : ConsoleKey.UpArrow;
            var nextKey = Horizontal ? ConsoleKey.RightArrow : ConsoleKey.DownArrow;

            if (key == nextKey)
            {
                // The first movement key is what summons the highlight; "next" from nowhere means the first item.
                if (!HasSelection)
                    Select(0);
                else
                    StepBy(1);
                return true;
            }

            if (key == previousKey)
            {
                if (!HasSelection)
                    Select(Count - 1);
                else
                    StepBy(-1);
                return true;
            }

            switch (key)
            {
                case ConsoleKey.Home:
                    Select(0);
                    return true;
                case ConsoleKey.End:
                    Select(Count - 1);
                    return true;
                case ConsoleKey.PageUp when PageStep > 0:
                    JumpPage(-PageStep);
                    return true;
                case ConsoleKey.PageDown when PageStep > 0:
                    JumpPage(PageStep);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        ///     Scrolls the viewport so the given row is the first on screen, clamped to the list, and pulls the
        ///     highlight onto the nearest visible row if the scroll left it off screen. This is how an owner pages
        ///     with something other than a key (a typed "next page" command, a mouse wheel). Does nothing without a
        ///     viewport.
        /// </summary>
        /// <param name="firstVisible">The row to show first.</param>
        public void ScrollTo(int firstVisible)
        {
            if (_visibleRows <= 0)
                return;

            FirstVisible = Math.Clamp(firstVisible, 0, MaxFirstVisible());
            if (HasSelection)
                Index = Math.Clamp(Index, FirstVisible, Math.Max(FirstVisible, VisibleEnd - 1));
        }

        /// <summary>How far PageUp/PageDown move: <see cref="PageSize" /> when set, otherwise the viewport's size.</summary>
        private int PageStep => PageSize > 0 ? PageSize : _visibleRows;

        /// <summary>
        ///     PageUp/PageDown. The highlight moves by <paramref name="delta" />, clamped to the ends. In
        ///     <see cref="ScrollModeEnum.Line" /> mode the viewport moves by the same amount, so the highlight keeps its
        ///     row on screen and the user sees the next screenful; in <see cref="ScrollModeEnum.Page" /> mode the
        ///     pages flip to follow it, which for a jump of one page is the same thing.
        /// </summary>
        private void JumpPage(int delta)
        {
            Index = Math.Clamp((HasSelection ? Index : 0) + delta, 0, Count - 1);
            HasSelection = true;

            if (_visibleRows > 0 && ScrollMode == ScrollModeEnum.Line)
                FirstVisible = Math.Clamp(FirstVisible + delta, 0, MaxFirstVisible());

            Follow();
        }

        /// <summary>
        ///     The furthest down the viewport may start. A scrolling list stops where the last screenful is full; a
        ///     paged one may start its last page on any row, because a last page is allowed to be short.
        /// </summary>
        private int MaxFirstVisible()
        {
            return ScrollMode == ScrollModeEnum.Page
                ? Math.Max(0, Count - 1)
                : Math.Max(0, Count - _visibleRows);
        }

        /// <summary>
        ///     Brings the viewport to the highlight after the highlight moved: a whole number of pages in
        ///     <see cref="ScrollModeEnum.Page" /> mode (so pages keep starting where the previous one ended), then as
        ///     little as needed in either mode.
        /// </summary>
        private void Follow()
        {
            if (_visibleRows > 0 && HasSelection && ScrollMode == ScrollModeEnum.Page)
            {
                if (Index >= FirstVisible + _visibleRows)
                    FirstVisible += (Index - FirstVisible) / _visibleRows * _visibleRows;
                else if (Index < FirstVisible)
                    FirstVisible = Math.Max(0, FirstVisible - (FirstVisible - Index + _visibleRows - 1) / _visibleRows * _visibleRows);
            }

            ClampViewport();
        }

        /// <summary>
        ///     Moves <see cref="FirstVisible" /> by as little as it takes to sit inside the list and keep the
        ///     highlight on screen. Never rounds it, which is what lets <see cref="VisibleRows" /> change under a
        ///     list without the rows on screen jumping.
        /// </summary>
        private void ClampViewport()
        {
            if (_visibleRows <= 0)
            {
                FirstVisible = 0;
                return;
            }

            FirstVisible = Math.Clamp(FirstVisible, 0, MaxFirstVisible());
            if (!HasSelection)
                return;

            if (Index < FirstVisible)
                FirstVisible = Index;
            else if (Index >= FirstVisible + _visibleRows)
                FirstVisible = Index - _visibleRows + 1;
        }

        /// <summary>
        ///     Highlights the given index, clamped into range. Does nothing on an empty list. This is also how an
        ///     owner shows the cursor from the first frame instead of waiting for an arrow key. With a viewport, the
        ///     view follows the highlight as <see cref="ScrollMode" /> says.
        /// </summary>
        /// <param name="index">The index to highlight; values past either end land on that end.</param>
        public void Select(int index)
        {
            if (Count <= 0)
                return;

            Index = Math.Clamp(index, 0, Count - 1);
            HasSelection = true;
            Follow();
        }

        /// <summary>
        ///     Tells the navigator the list changed size. The highlight survives when it still points at a real item,
        ///     clamps onto the new last item when the list shrank past it, and disappears when the list is empty —
        ///     never left dangling past the end for the owner to index with.
        /// </summary>
        /// <param name="count">The list's new item count.</param>
        public void Resize(int count)
        {
            if (count < 0)
                throw new ArgumentOutOfRangeException(nameof(count), count, "A list cannot hold a negative number of items.");

            Count = count;
            if (count <= 0)
            {
                HasSelection = false;
                Index = 0;
                FirstVisible = 0;
                return;
            }

            if (Index >= count)
                Index = count - 1;

            // A shorter list can leave the viewport past its end or the highlight off screen; bring both back.
            Follow();
        }

        /// <summary>
        ///     Prefixes a rendered row with the highlight cursor — <c>"&gt; "</c> when highlighted, the same two
        ///     columns of space when not, so rows stay aligned — and wraps the highlighted row in inverse video when
        ///     the environment allows escapes at all (<see cref="AnsiConsole.DetectColorMode" /> not
        ///     <see cref="AnsiColorModeEnum.None" />; inverse is an attribute rather than a color, but an environment
        ///     that asked for no color escapes gets no escapes of any kind). The marker is therefore the part of the
        ///     contract that is always present, and what a highlight means on a terminal that cannot emphasize.
        /// </summary>
        /// <param name="row">The row text, without any leading indent for the cursor.</param>
        /// <param name="highlighted">Whether this row is the highlighted one.</param>
        /// <returns>The row with its two-column cursor prefix, emphasized when highlighted.</returns>
        public static string DecorateRow(string row, bool highlighted)
        {
            return highlighted ? Emphasize("> " + row) : "  " + row;
        }

        /// <summary>
        ///     Wraps text in inverse video when the environment allows escapes at all, and returns it untouched when
        ///     it does not (<see cref="AnsiConsole.DetectColorMode" /> of <see cref="AnsiColorModeEnum.None" /> —
        ///     inverse is an attribute rather than a color, but an environment that asked for no color escapes gets
        ///     no escapes of any kind). Shared so every highlight in the library dims through the same gate; owners
        ///     whose shape is not a row — a message box's button bar — call this directly with markers of their own.
        /// </summary>
        /// <param name="text">The text to emphasize.</param>
        /// <returns>The text, emphasized as hard as the environment allows.</returns>
        public static string Emphasize(string text)
        {
            return AnsiConsole.DetectColorMode() == AnsiColorModeEnum.None
                ? text
                : InverseOn + text + InverseOff;
        }

        /// <summary>Takes one step, wrapping or stopping at the ends per <see cref="Wrap" />.</summary>
        private void StepBy(int delta)
        {
            var moved = Index + delta;
            if (Wrap)
                Index = ((moved % Count) + Count) % Count;
            else
                Index = Math.Clamp(moved, 0, Count - 1);

            Follow();
        }
    }
}
