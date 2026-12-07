// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using System.IO;
using WolfCurses.Controls;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     ESC backs out of every built-in dialog through the callback its existing cancel path fires (feature
    ///     request 2), and does nothing at all once <see cref="SimulationApp.EscapeCancelsDialogs" /> is off.
    /// </summary>
    public class DialogEscapeTests
    {
        private static FeatureHostApp NewApp(bool escapeCancels = true)
        {
            var app = new FeatureHostApp {EscapeCancelsDialogs = escapeCancels};
            return app;
        }

        private static void PressEscape(FeatureHostApp app)
        {
            app.Press(ConsoleKey.Escape, '\u001b');
            app.PumpInput();
        }

        [Fact]
        public void EscapeCancelsATextPromptLikeABlankEnterAndDropsWhatWasTyped()
        {
            var app = NewApp();
            var cancelled = 0;
            string submitted = null;
            TextInputDialog.Prompt(app, "Name?", v => submitted = v, () => cancelled++);
            app.OnTick(false);

            app.InputManager.AppendToInputBuffer("half typed");
            PressEscape(app);

            Assert.Equal(1, cancelled);
            Assert.Null(submitted);
            Assert.Null(app.WindowManager.FocusedWindow);
            Assert.Equal(string.Empty, app.InputManager.InputBuffer);

            app.Destroy();
        }

        [Fact]
        public void EscapeCancelsASingleChoicePickList()
        {
            var app = NewApp();
            var cancelled = 0;
            var chosen = new List<int>();
            SelectList.Choose(app, "Pick", new[] {"a", "b"}, chosen.Add, () => cancelled++);
            app.OnTick(false);

            PressEscape(app);

            Assert.Equal(1, cancelled);
            Assert.Empty(chosen);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void EscapeCancelsAMultiChoicePickListWithoutConfirmingTheCheckedSet()
        {
            var app = NewApp();
            var cancelled = 0;
            IReadOnlyList<int> chosen = null;
            SelectList.ChooseMany(app, "Pick", new[] {"a", "b", "c"}, c => chosen = c, () => cancelled++,
                new[] {0, 2});
            app.OnTick(false);

            PressEscape(app);

            Assert.Equal(1, cancelled);
            Assert.Null(chosen);

            app.Destroy();
        }

        [Theory]
        [InlineData(MessageBoxButtonsEnum.Ok, MessageBoxResultEnum.Ok)]
        [InlineData(MessageBoxButtonsEnum.YesNo, MessageBoxResultEnum.No)]
        [InlineData(MessageBoxButtonsEnum.YesNoCancel, MessageBoxResultEnum.Cancel)]
        public void EscapeGivesAMessageBoxItsNegativeAnswer(MessageBoxButtonsEnum buttons,
            MessageBoxResultEnum expected)
        {
            var app = NewApp();
            var results = new List<MessageBoxResultEnum>();
            MessageBox.Show(app, "Sure?", buttons, results.Add);
            app.OnTick(false);

            PressEscape(app);

            Assert.Equal(new[] {expected}, results);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void EscapeOnAConfirmRunsOnNo()
        {
            var app = NewApp();
            var yes = 0;
            var no = 0;
            MessageBox.Confirm(app, "Delete?", () => yes++, () => no++);
            app.OnTick(false);

            PressEscape(app);

            Assert.Equal(0, yes);
            Assert.Equal(1, no);

            app.Destroy();
        }

        [Fact]
        public void EscapeCancelsAFileDialog()
        {
            var app = NewApp();
            var cancelled = 0;
            string picked = null;
            FileDialog.OpenFile(app, Path.GetTempPath(), null, p => picked = p, () => cancelled++);
            app.OnTick(false);

            PressEscape(app);

            Assert.Equal(1, cancelled);
            Assert.Null(picked);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void WithEscapeTurnedOffEveryDialogIgnoresIt()
        {
            var app = NewApp(escapeCancels: false);
            var calls = 0;

            TextInputDialog.Prompt(app, "Name?", _ => calls++, () => calls++);
            app.OnTick(false);
            PressEscape(app);
            Assert.IsType<TextInputWindow>(app.WindowManager.FocusedWindow);
            app.Submit(string.Empty); // the old way out still works

            SelectList.ChooseMany(app, "Pick", new[] {"a"}, _ => calls++, () => calls++);
            app.PumpInput();
            PressEscape(app);
            Assert.IsType<SelectListWindow>(app.WindowManager.FocusedWindow);
            app.Submit("C");

            MessageBox.Show(app, "Sure?", MessageBoxButtonsEnum.YesNoCancel, _ => calls++);
            app.PumpInput();
            PressEscape(app);
            Assert.IsType<MessageBoxWindow>(app.WindowManager.FocusedWindow);
            app.Submit("C");

            FileDialog.OpenFile(app, Path.GetTempPath(), null, _ => calls++, () => calls++);
            app.PumpInput();
            PressEscape(app);
            Assert.IsType<FileDialogWindow>(app.WindowManager.FocusedWindow);
            app.Submit("C");

            // Exactly the four typed cancels, and nothing from any of the ESC presses.
            Assert.Equal(4, calls);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void PromptsMentionEscapeOnlyWhileItWorks()
        {
            foreach (var escape in new[] {true, false})
            {
                var app = NewApp(escape);
                TextInputDialog.Prompt(app, "Name?", _ => { });
                app.OnTick(false);

                var prompt = app.WindowManager.FocusedWindow.PromptText;
                Assert.Equal(escape ? "Enter value, or blank or ESC to cancel:" : "Enter value, or blank to cancel:",
                    prompt);

                app.Submit(string.Empty);

                SelectList.Choose(app, "Pick", new[] {"a"}, _ => { });
                app.PumpInput();
                Assert.Equal(escape, app.WindowManager.FocusedWindow.PromptText.Contains("ESC"));
                app.Submit("C");

                MessageBox.Confirm(app, "Sure?", () => { });
                app.PumpInput();
                Assert.Equal(escape, app.WindowManager.FocusedWindow.PromptText.Contains("ESC"));

                app.Destroy();
            }
        }
    }
}
