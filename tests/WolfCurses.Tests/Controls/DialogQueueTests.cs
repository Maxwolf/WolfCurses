// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.Collections.Generic;
using WolfCurses.Controls;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     A dialog asked for while another is open or closing waits its turn instead of throwing (feature request
    ///     4): it opens by itself, in the order asked for, once the one before is gone, and the earlier dialog's
    ///     callback always fires first.
    /// </summary>
    public class DialogQueueTests
    {
        /// <summary>Which dialog is on screen, read off its message.</summary>
        private static bool Showing(SimulationApp app, string text)
        {
            return app.SceneGraph.ScreenBuffer.Contains(text);
        }

        [Fact]
        public void ThreeMessageBoxesOpenedBackToBackAppearInOrder()
        {
            var app = new FeatureHostApp();
            var answered = new List<string>();
            MessageBox.Show(app, "Box one", () => answered.Add("one"));
            MessageBox.Show(app, "Box two", () => answered.Add("two"));
            MessageBox.Show(app, "Box three", () => answered.Add("three"));
            app.PumpInput();

            Assert.True(Showing(app, "Box one"));
            app.Submit(string.Empty);
            Assert.True(Showing(app, "Box two"));
            app.Submit(string.Empty);
            Assert.True(Showing(app, "Box three"));
            app.Submit(string.Empty);

            Assert.Equal(new[] {"one", "two", "three"}, answered);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }

        [Fact]
        public void DialogsOfDifferentKindsAskedForBackToBackAlsoAppearInOrder()
        {
            var app = new FeatureHostApp();
            var answered = new List<string>();
            MessageBox.Show(app, "First a message", () => answered.Add("message"));
            TextInputDialog.Prompt(app, "Then a prompt", v => answered.Add("prompt:" + v));
            SelectList.Choose(app, "Then a list", new[] {"x", "y"}, i => answered.Add("list:" + i));
            app.PumpInput();

            Assert.True(Showing(app, "First a message"));
            app.Submit(string.Empty);
            Assert.True(Showing(app, "Then a prompt"));
            app.Submit("hello");
            Assert.True(Showing(app, "Then a list"));
            app.Submit("2");

            Assert.Equal(new[] {"message", "prompt:hello", "list:1"}, answered);

            app.Destroy();
        }

        [Fact]
        public void AMessageBoxShownFromAnotherOnesDismissalOpensAfterItWithNoException()
        {
            var app = new FeatureHostApp();
            var order = new List<string>();
            MessageBox.Confirm(app, "Unfollow?", () =>
            {
                order.Add("confirmed");
                MessageBox.Show(app, "Done!", () => order.Add("done"));
            });
            app.PumpInput();

            app.Submit(string.Empty);
            Assert.True(Showing(app, "Done!"));
            app.Submit(string.Empty);

            Assert.Equal(new[] {"confirmed", "done"}, order);

            app.Destroy();
        }

        [Fact]
        public void AnEarlierDialogsCallbackFiresBeforeTheNextDialogOpens()
        {
            var app = new FeatureHostApp();
            var waitingDuringFirstCallback = -1;
            MessageBox.Show(app, "First", () => waitingDuringFirstCallback = app.Dialogs.Count);
            MessageBox.Show(app, "Second", () => { });
            app.PumpInput();

            app.Submit(string.Empty);

            // When the first callback ran, the second was still waiting; it opened after.
            Assert.Equal(1, waitingDuringFirstCallback);
            Assert.True(Showing(app, "Second"));

            app.Destroy();
        }

        [Fact]
        public void AWaitingDialogDoesNotStallPumpInput()
        {
            // The queue waits on an answer only the user can give, so it must not count as unsettled input.
            var app = new FeatureHostApp();
            MessageBox.Show(app, "One", () => { });
            MessageBox.Show(app, "Two", () => { });

            Assert.True(app.PumpInput());
            Assert.Equal(1, app.Dialogs.Count);

            app.Destroy();
        }

        [Fact]
        public void RestartForgetsDialogsStillWaiting()
        {
            var app = new FeatureHostApp();
            var second = 0;
            MessageBox.Show(app, "One", () => { });
            MessageBox.Show(app, "Two", () => second++);
            app.PumpInput();

            app.Restart();
            app.PumpInput();

            Assert.Equal(0, app.Dialogs.Count);
            Assert.Null(app.WindowManager.FocusedWindow);
            Assert.Equal(0, second);

            app.Destroy();
        }
    }
}
