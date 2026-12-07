using System;
using WolfCurses.Controls;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     Drives the <see cref="MessageBox" /> through the real tick/input pipeline: OK dismissal, yes/no answers,
    ///     the yes/no/cancel result, ignoring invalid answers, and the open guards.
    /// </summary>
    public class MessageBoxTests
    {
        private static void Send(SimulationApp app, string command)
        {
            foreach (var c in command)
                app.InputManager.AddCharToInputBuffer(c);
            app.InputManager.SendInputBufferAsCommand();
            app.OnTick(false);
        }

        [Fact]
        public void Show_Ok_DismissesOnEnter()
        {
            var app = new ControlsHostApp();
            var dismissed = false;

            MessageBox.Show(app, "Hello.", () => dismissed = true);
            app.OnTick(false);

            Send(app, string.Empty); // ENTER with no text

            Assert.True(dismissed);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void Confirm_Yes_RunsYesCallback()
        {
            var app = new ControlsHostApp();
            var answer = string.Empty;

            MessageBox.Confirm(app, "OK?", () => answer = "yes", () => answer = "no");
            app.OnTick(false);

            Send(app, "Y");

            Assert.Equal("yes", answer);

            app.Destroy();
        }

        [Fact]
        public void Confirm_No_RunsNoCallback()
        {
            var app = new ControlsHostApp();
            var answer = string.Empty;

            MessageBox.Confirm(app, "OK?", () => answer = "yes", () => answer = "no");
            app.OnTick(false);

            Send(app, "no");

            Assert.Equal("no", answer);

            app.Destroy();
        }

        [Fact]
        public void Confirm_InvalidAnswer_IsIgnoredUntilValid()
        {
            var app = new ControlsHostApp();
            var answered = false;

            MessageBox.Confirm(app, "OK?", () => answered = true, () => answered = true);
            app.OnTick(false);

            Send(app, "maybe"); // not yes/no -> ignored, dialog stays open
            Assert.False(answered);
            Assert.NotNull(app.WindowManager.FocusedWindow);

            Send(app, "Y");
            Assert.True(answered);

            app.Destroy();
        }

        [Fact]
        public void Show_YesNoCancel_ReturnsCancel()
        {
            var app = new ControlsHostApp();
            var result = MessageBoxResultEnum.Yes;

            MessageBox.Show(app, "Proceed?", MessageBoxButtonsEnum.YesNoCancel, r => result = r);
            app.OnTick(false);

            Send(app, "C");

            Assert.Equal(MessageBoxResultEnum.Cancel, result);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void Show_WindowNotAllowed_ThrowsHelpfully()
        {
            var app = new TestSimulationApp();
            var ex = Assert.Throws<InvalidOperationException>(() =>
                MessageBox.Show(app, "Hi", () => { }));
            Assert.Contains("AllowedWindows", ex.Message);
            app.Destroy();
        }

        [Fact]
        public void Show_WhenAlreadyOpen_WaitsForTheFirstInsteadOfThrowing()
        {
            // This used to throw. It now queues: the first dialog is untouched (answering it still runs the first
            // callback) and the second opens by itself once the first has gone.
            var app = new ControlsHostApp();
            var first = false;
            var second = false;
            MessageBox.Show(app, "First?", () => first = true);
            app.OnTick(false);

            MessageBox.Show(app, "Second?", () => second = true);
            app.OnTick(false);
            Assert.Contains("First?", app.SceneGraph.ScreenBuffer);
            Assert.DoesNotContain("Second?", app.SceneGraph.ScreenBuffer);

            Send(app, string.Empty);
            Assert.True(first);
            Assert.False(second);

            app.PumpInput();
            Assert.Contains("Second?", app.SceneGraph.ScreenBuffer);

            Send(app, string.Empty);
            Assert.True(second);

            app.Destroy();
        }

        [Fact]
        public void Show_WhenTheOldDialogIsSpent_OpensAFreshOneInstead()
        {
            var app = new ControlsHostApp();
            MessageBox.Show(app, "Hi", () => { });
            app.OnTick(false);

            var spent = app.WindowManager.FocusedWindow;
            spent.RemoveWindowNextTick();

            // This used to throw, and the change is deliberate. The guard existed because opening a dialog while
            // one was mid-close did not work: WindowManager re-activated the spent window, so the new caller was
            // handed the old caller's state and then lost the window to the removal the old one had already asked
            // for. Throwing was better than failing silently, but it also ruled out opening a dialog from inside
            // another one's callback, which is the one place these controls document as the right place to do it,
            // and a callback always runs with its own window mid-close.
            //
            // A spent window is now replaced rather than re-activated, so what comes back is a genuinely new
            // window with the new caller's configuration. The guard that matters is untouched: opening a second
            // dialog while the first is really open still throws.
            MessageBox.Show(app, "Second", () => { });

            Assert.NotSame(spent, app.WindowManager.FocusedWindow);
            Assert.False(app.WindowManager.FocusedWindow.ShouldRemoveMode);

            app.Destroy();
        }
    }
}
