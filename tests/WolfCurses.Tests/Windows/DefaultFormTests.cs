// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Windows
{
    /// <summary>
    ///     The hooks for an application replacing the built-in menu with its own screen (feature request 6):
    ///     <c>DefaultForm</c>, and <c>OnFormChanged</c> firing once per real change.
    /// </summary>
    public class DefaultFormTests
    {
        private static (FeatureHostApp App, DefaultFormWindow Window) NewWindow()
        {
            var app = new FeatureHostApp();
            app.WindowManager.Add(typeof(DefaultFormWindow));
            return (app, (DefaultFormWindow) app.WindowManager.FocusedWindow);
        }

        [Fact]
        public void TheDefaultFormShowsFromTheStart()
        {
            var (app, window) = NewWindow();

            Assert.IsType<HomeForm>(window.CurrentForm);
            app.PumpInput();
            Assert.Contains(HomeForm.RENDER_TEXT, app.SceneGraph.ScreenBuffer);

            var change = Assert.Single(window.Changes);
            Assert.Null(change.Previous);
            Assert.IsType<HomeForm>(change.Current);

            app.Destroy();
        }

        [Fact]
        public void SetFormFromTheDefaultClosesItAndShowsTheNewOneWithOneChange()
        {
            var (app, window) = NewWindow();
            var home = (HomeForm) window.CurrentForm;
            window.Changes.Clear();

            app.Submit("D");

            var detail = Assert.IsType<DetailForm>(window.CurrentForm);
            Assert.Equal(1, home.ClosingCount);
            var change = Assert.Single(window.Changes);
            Assert.Same(home, change.Previous);
            Assert.Same(detail, change.Current);

            app.Destroy();
        }

        [Fact]
        public void ClearFormGoesBackToAFreshDefaultFormWithOneChange()
        {
            var (app, window) = NewWindow();
            app.Submit("D");
            var detail = (DetailForm) window.CurrentForm;
            window.Changes.Clear();

            app.Submit("B");

            Assert.Equal(1, detail.ClosingCount);
            var home = Assert.IsType<HomeForm>(window.CurrentForm);
            var change = Assert.Single(window.Changes);
            Assert.Same(detail, change.Previous);
            Assert.Same(home, change.Current);
            Assert.Contains(HomeForm.RENDER_TEXT, app.SceneGraph.ScreenBuffer);

            app.Destroy();
        }

        [Fact]
        public void ClearFormWithNoDefaultReportsTheFormGoingToNothing()
        {
            var (app, window) = NewWindow();
            var home = window.CurrentForm;
            window.DefaultType = null;
            window.Changes.Clear();

            window.ClearForm();

            Assert.Null(window.CurrentForm);
            var change = Assert.Single(window.Changes);
            Assert.Same(home, change.Previous);
            Assert.Null(change.Current);

            app.Destroy();
        }

        [Fact]
        public void TheLegacyOnFormChangeStillFiresWhereItAlwaysDid()
        {
            // SetForm over an attached form: once for the detach (with no form attached) and once for the attach.
            var (app, window) = NewWindow();
            var before = window.LegacyChangeCount;

            app.Submit("D");

            Assert.Equal(before + 2, window.LegacyChangeCount);

            app.Destroy();
        }

        [Fact]
        public void TearingTheSimulationDownDoesNotPutTheDefaultFormBack()
        {
            var (app, window) = NewWindow();
            var home = (HomeForm) window.CurrentForm;
            window.Changes.Clear();

            app.Destroy();

            Assert.Equal(1, home.ClosingCount);
            Assert.Null(window.CurrentForm);
            Assert.DoesNotContain(window.Changes, c => c.Current != null);
        }

        [Fact]
        public void RemovingTheWindowDoesNotPutTheDefaultFormBack()
        {
            var (app, window) = NewWindow();
            window.Changes.Clear();

            window.RemoveWindowNextTick();
            app.PumpInput();

            Assert.Null(window.CurrentForm);
            Assert.DoesNotContain(window.Changes, c => c.Current != null);
            Assert.Null(app.WindowManager.FocusedWindow);

            app.Destroy();
        }
    }
}
