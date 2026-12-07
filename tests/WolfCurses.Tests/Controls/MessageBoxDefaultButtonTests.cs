// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.Collections.Generic;
using System.Text.RegularExpressions;
using WolfCurses.Controls;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     A message box can open with its highlight on a button other than the first (feature request 3), so a
    ///     destructive question can make a stray ENTER the safe answer.
    /// </summary>
    public class MessageBoxDefaultButtonTests
    {
        private static string Rendered(SimulationApp app)
        {
            return Regex.Replace(app.WindowManager.FocusedWindow.OnRenderWindow(), @"\x1b\[[0-9;]*m", string.Empty);
        }

        [Fact]
        public void AConfirmDefaultingToNoAnswersNoOnABareEnter()
        {
            var app = new FeatureHostApp();
            var yes = 0;
            var no = 0;
            MessageBox.Confirm(app, "Unfollow 200 accounts?", () => yes++, () => no++,
                defaultButton: MessageBoxResultEnum.No);
            app.OnTick(false);

            Assert.Contains("[>No<]", Rendered(app));

            app.Submit(string.Empty);

            Assert.Equal(0, yes);
            Assert.Equal(1, no);

            app.Destroy();
        }

        [Fact]
        public void AConfirmWithNoDefaultStillAnswersYesOnABareEnter()
        {
            var app = new FeatureHostApp();
            var yes = 0;
            MessageBox.Confirm(app, "Continue?", () => yes++);
            app.OnTick(false);

            app.Submit(string.Empty);

            Assert.Equal(1, yes);

            app.Destroy();
        }

        [Fact]
        public void TheGeneralShowTakesADefaultButtonToo()
        {
            var app = new FeatureHostApp();
            var results = new List<MessageBoxResultEnum>();
            MessageBox.Show(app, "Save changes?", MessageBoxButtonsEnum.YesNoCancel, results.Add,
                MessageBoxResultEnum.Cancel);
            app.OnTick(false);

            Assert.Contains("[>Cancel<]", Rendered(app));

            app.Submit(string.Empty);

            Assert.Equal(new[] {MessageBoxResultEnum.Cancel}, results);

            app.Destroy();
        }

        [Fact]
        public void ADefaultTheBoxDoesNotHaveFallsBackToTheFirstButton()
        {
            var app = new FeatureHostApp();
            var results = new List<MessageBoxResultEnum>();
            MessageBox.Show(app, "Done.", MessageBoxButtonsEnum.Ok, results.Add, MessageBoxResultEnum.No);
            app.OnTick(false);

            Assert.Contains("[>OK<]", Rendered(app));

            app.Submit(string.Empty);

            Assert.Equal(new[] {MessageBoxResultEnum.Ok}, results);

            app.Destroy();
        }

        [Fact]
        public void TheDefaultButtonIsStoredOnTheData()
        {
            var data = new MessageBoxData();
            data.Initialize("m", MessageBoxButtonsEnum.YesNo, _ => { }, MessageBoxResultEnum.No);
            Assert.Equal(MessageBoxResultEnum.No, data.DefaultButton);

            var plain = new MessageBoxData();
            plain.Initialize("m", MessageBoxButtonsEnum.YesNo, _ => { });
            Assert.Null(plain.DefaultButton);
        }
    }
}
