// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Core
{
    /// <summary>The debug status line at the top of every frame can be turned off (feature request 7).</summary>
    public class DebugStatusTests
    {
        private static FeatureHostApp NewApp()
        {
            var app = new FeatureHostApp {PreRenderText = "My App Header"};
            app.WindowManager.Add(typeof(TestWindow));
            return app;
        }

        [Fact]
        public void ByDefaultTheFrameStartsWithTheSpinnerAndWindowNames()
        {
            var app = NewApp();
            app.PumpInput();

            Assert.StartsWith("[ ", app.SceneGraph.ScreenBuffer);
            Assert.Contains("] - Window(1): TestWindow() - My App Header", app.SceneGraph.ScreenBuffer);

            app.Destroy();
        }

        [Fact]
        public void WithTheStatusOffTheFrameStartsWithThePreRenderText()
        {
            var app = NewApp();
            app.ShowDebugStatus = false;
            app.PumpInput();

            Assert.StartsWith("My App Header", app.SceneGraph.ScreenBuffer);
            Assert.DoesNotContain("Window(", app.SceneGraph.ScreenBuffer);

            app.Destroy();
        }

        [Fact]
        public void KeepTickSpinnerBringsBackJustTheSpinner()
        {
            var app = NewApp();
            app.ShowDebugStatus = false;
            app.KeepTickSpinner = true;
            app.PumpInput();

            var frame = app.SceneGraph.ScreenBuffer;
            Assert.Matches(@"^\[ . \] My App Header", frame);
            Assert.DoesNotContain("Window(", frame);

            app.Destroy();
        }

        [Fact]
        public void KeepTickSpinnerIsIgnoredWhileTheFullStatusShows()
        {
            var app = NewApp();
            app.KeepTickSpinner = true;
            app.PumpInput();

            Assert.Contains("] - Window(1): TestWindow() - My App Header", app.SceneGraph.ScreenBuffer);

            app.Destroy();
        }
    }
}
