// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/07/2026

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     How a <see cref="ListNavigator" /> viewport follows the highlight when the highlight walks off the rows on
    ///     screen.
    /// </summary>
    public enum ScrollModeEnum
    {
        /// <summary>
        ///     Move by as little as needed: one row per step past an edge. The usual scrolling list, and the smooth
        ///     one, because holding a key moves the table a row at a time instead of replacing it.
        /// </summary>
        Line = 0,

        /// <summary>
        ///     Flip a page: stepping off the bottom puts the highlight on the top row of the next page, stepping off
        ///     the top puts it on the bottom row of the previous one. Pages start where the previous page ended, not
        ///     at multiples of <see cref="ListNavigator.VisibleRows" />, so a change in the row count never moves
        ///     the rows already on screen. The last page may be partly empty, which is what makes it a page.
        /// </summary>
        Page = 1
    }
}
