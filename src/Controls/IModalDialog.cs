// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

namespace WolfCurses.Controls
{
    /// <summary>
    ///     Marks the windows of the built-in dialogs (<see cref="MessageBoxWindow" />, <see cref="SelectListWindow" />,
    ///     <see cref="TextInputWindow" /> and <see cref="FileDialogWindow" />), so the dialog queue can tell "a dialog
    ///     is showing" apart from "the application's own screen is showing" without a list of types to keep in step.
    ///     Internal because the queue only orders the dialogs this library opens; an application's own windows are
    ///     pushed however it likes.
    /// </summary>
    internal interface IModalDialog
    {
    }
}
