// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 07/11/2026

using System;
using WolfCurses.Window;

namespace WolfCurses.Controls
{
    /// <summary>
    ///     Holds the message, button set, and result callback of a <see cref="MessageBox" />. It is the
    ///     <see cref="WindowData" /> of the <see cref="MessageBoxWindow" />.
    /// </summary>
    public sealed class MessageBoxData : WindowData
    {
        /// <summary>The message shown to the user.</summary>
        public string Message { get; private set; }

        /// <summary>Which buttons are offered.</summary>
        public MessageBoxButtonsEnum Buttons { get; private set; }

        /// <summary>Invoked with the pressed button when the user answers.</summary>
        public Action<MessageBoxResultEnum> OnResult { get; private set; }

        /// <summary>True once one of the <c>Initialize</c> overloads has run.</summary>
        public bool Initialized { get; private set; }

        /// <summary>
        ///     The button highlighted when the dialog opens, which a bare ENTER presses. Null means the first button.
        ///     Not checked against <see cref="Buttons" /> here: the form falls back to the first button when it names
        ///     one the dialog does not have.
        /// </summary>
        public MessageBoxResultEnum? DefaultButton { get; private set; }

        /// <summary>Configures the dialog, highlighting the first button.</summary>
        public void Initialize(string message, MessageBoxButtonsEnum buttons, Action<MessageBoxResultEnum> onResult)
        {
            Initialize(message, buttons, onResult, null);
        }

        /// <summary>Configures the dialog, highlighting <paramref name="defaultButton" /> (null: the first button).</summary>
        public void Initialize(string message, MessageBoxButtonsEnum buttons, Action<MessageBoxResultEnum> onResult,
            MessageBoxResultEnum? defaultButton)
        {
            Message = message ?? string.Empty;
            Buttons = buttons;
            OnResult = onResult;
            DefaultButton = defaultButton;
            Initialized = true;
        }
    }
}
