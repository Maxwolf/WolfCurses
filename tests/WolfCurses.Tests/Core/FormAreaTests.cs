// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.Globalization;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Core
{
    /// <summary>
    ///     <see cref="WolfCurses.Core.SceneGraph.FormArea" /> tells a form how much room it has (feature request 8).
    ///     The check is the one that matters on screen: a form rendering exactly <c>FormArea.Rows</c> lines puts its
    ///     last line on the last row the presenter draws, and the prompt (when there is one) right under it, with
    ///     nothing pushed off the bottom.
    /// </summary>
    public class FormAreaTests
    {
        [Theory]
        [InlineData(80, 24, true, "", true)]
        [InlineData(80, 24, false, "", true)]
        [InlineData(80, 24, true, "", false)]
        [InlineData(80, 24, false, "", false)]
        [InlineData(120, 40, true, "Header\n", true)]
        [InlineData(120, 40, false, "Header\n\nSub header\n", true)]
        [InlineData(40, 10, true, "Header\n", false)]
        [InlineData(40, 10, false, "No newline", true)]
        [InlineData(200, 60, true, "A\r\nB\r\n", false)]
        public void AFormRenderingFormAreaRowsFillsTheScreenExactly(int width, int height, bool status,
            string preRender, bool prompt)
        {
            var app = new FeatureHostApp(width, height) {ShowDebugStatus = status, PreRenderText = preRender};
            app.WindowManager.Add(typeof(FormAreaWindow));
            var form = (AreaFillingForm) app.WindowManager.FocusedWindow.CurrentForm;
            form.ShowsPrompt = prompt;
            app.PumpInput();

            var visibleRows = height - 1;
            var rows = WolfCurses.ConsolePresenter.SplitLines(app.SceneGraph.ScreenBuffer, visibleRows);
            var last = "L" + form.LastArea.Rows.ToString(CultureInfo.InvariantCulture);

            Assert.Equal(width, form.LastArea.Columns);
            if (prompt)
            {
                // Form, the blank row under it, then the prompt on the last row drawn.
                Assert.EndsWith(last, rows[visibleRows - 3]);
                Assert.Equal(string.Empty, rows[visibleRows - 2]);
                Assert.StartsWith(app.WindowManager.FocusedWindow.PromptText, rows[visibleRows - 1]);
            }
            else
            {
                Assert.EndsWith(last, rows[visibleRows - 1]);
            }

            app.Destroy();
        }

        [Fact]
        public void TheAreaIsNeverSmallerThanOneByOne()
        {
            var app = new FeatureHostApp(1, 1);
            app.WindowManager.Add(typeof(FormAreaWindow));
            app.PumpInput();

            Assert.Equal((1, 1), app.SceneGraph.FormArea);

            app.Destroy();
        }
    }
}
