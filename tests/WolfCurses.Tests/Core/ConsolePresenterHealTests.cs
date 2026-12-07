using System;
using System.IO;
using System.Threading;
using WolfCurses.Graphics;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Core
{
    /// <summary>
    ///     Pins when <see cref="ConsolePresenter" /> repaints the whole screen to heal it. It used to do that every 10th
    ///     changed frame, which put the repaint exactly where it hurt: in the middle of a held key scrolling a long
    ///     list, resending any picture on screen. Now it waits for the screen to go idle, with a time limit for a
    ///     screen that never does.
    ///     <para>
    ///         A full repaint is recognised by its erase-below (<c>ESC[J</c>), which only a full redraw emits. The
    ///         console size comes from the test host (a fallback size when there is none), and every frame here is
    ///         a few short rows, so the tests hold whatever that size is.
    ///     </para>
    /// </summary>
    public class ConsolePresenterHealTests
    {
        private const char Esc = (char) 27;

        private static readonly string _eraseBelow = Esc + "[J";

        /// <summary>Stands in for a real sixel payload: an escape sequence of zero visible width.</summary>
        private const string FakePayload = "P0;1;0q#0;2;100;0;0#0~\\";

        /// <summary>One frame of a 16 ms tick, roughly what a busy console loop manages.</summary>
        private static readonly TimeSpan _tick = TimeSpan.FromMilliseconds(16);

        private sealed class Harness
        {
            public readonly StringWriter Output = new();
            public TimeSpan Now = TimeSpan.FromSeconds(100);
            public readonly ConsolePresenter Presenter;

            public Harness()
            {
                Presenter = new ConsolePresenter(useAnsi: true) {Output = Output};
                Presenter.Clock = () => Now;
            }

            public string Take()
            {
                var written = Output.ToString();
                Output.GetStringBuilder().Clear();
                return written;
            }
        }

        private static string Frame(int i)
        {
            return "header that never changes\nrow " + i;
        }

        private static int Count(string haystack, string needle)
        {
            var count = 0;
            for (var at = haystack.IndexOf(needle, StringComparison.Ordinal); at >= 0;
                 at = haystack.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
                count++;
            return count;
        }

        [Fact]
        public void FiftyChangedFramesBackToBack_CauseNoFullRedraw()
        {
            var h = new Harness();
            h.Presenter.Present(Frame(0));
            Assert.Contains(_eraseBelow, h.Take(), StringComparison.Ordinal); // the first frame is always full

            for (var i = 1; i <= 50; i++)
            {
                h.Now += _tick;
                h.Presenter.Present(Frame(i));
            }

            var written = h.Take();
            Assert.DoesNotContain(_eraseBelow, written, StringComparison.Ordinal);

            // The unchanged header row was never repainted: only row 2 was ever addressed.
            Assert.DoesNotContain(Esc + "[1;1H", written, StringComparison.Ordinal);
            Assert.Equal(50, Count(written, Esc + "[2;1Hrow "));
        }

        [Fact]
        public void AboutASecondOfIdleTicksAfterTheBurst_CausesExactlyOneFullRedraw()
        {
            var h = new Harness();
            h.Presenter.Present(Frame(0));
            for (var i = 1; i <= 50; i++)
            {
                h.Now += _tick;
                h.Presenter.Present(Frame(i));
            }

            h.Take();

            // 1.6 seconds of ticks that changed nothing, then plenty more.
            for (var i = 0; i < 300; i++)
            {
                h.Now += _tick;
                h.Presenter.OnIdle();
            }

            var written = h.Take();
            Assert.Equal(1, Count(written, _eraseBelow));

            // The repaint is of the last frame, every row of it.
            Assert.Contains(Esc + "[1;1Hheader that never changes", written, StringComparison.Ordinal);
            Assert.Contains(Esc + "[2;1Hrow 50", written, StringComparison.Ordinal);
        }

        [Fact]
        public void IdleShorterThanHealAfterIdle_DoesNotRepaint()
        {
            var h = new Harness();
            h.Presenter.Present(Frame(0));
            h.Now += _tick;
            h.Presenter.Present(Frame(1));
            h.Take();

            h.Now += TimeSpan.FromMilliseconds(900);
            h.Presenter.OnIdle();

            Assert.Equal(string.Empty, h.Take());
        }

        [Fact]
        public void PresentingAnUnchangedFrame_CountsAsIdle()
        {
            // A host that presents every tick instead of calling OnIdle gets the same heal.
            var h = new Harness();
            h.Presenter.Present(Frame(0));
            h.Now += _tick;
            h.Presenter.Present(Frame(1));
            h.Take();

            for (var i = 0; i < 200; i++)
            {
                h.Now += _tick;
                h.Presenter.Present(Frame(1));
            }

            Assert.Equal(1, Count(h.Take(), _eraseBelow));
        }

        [Fact]
        public void NoDiffSinceTheLastFullRedraw_MeansNoIdleRepaint()
        {
            // The first frame was drawn from scratch and nothing has been diffed onto it, so it is known good.
            var h = new Harness();
            h.Presenter.Present(Frame(0));
            h.Take();

            h.Now += TimeSpan.FromSeconds(10);
            h.Presenter.OnIdle();

            Assert.Equal(string.Empty, h.Take());
        }

        [Fact]
        public void AScreenThatNeverGoesIdle_IsRepaintedOncePerHealAtMostEvery()
        {
            var h = new Harness();
            h.Presenter.Present(Frame(0));
            h.Take();

            // Twelve seconds of a frame on every tick: heals at about 5 s and 10 s.
            var frames = (int) (TimeSpan.FromSeconds(12) / _tick);
            for (var i = 1; i <= frames; i++)
            {
                h.Now += _tick;
                h.Presenter.Present(Frame(i));
            }

            Assert.Equal(2, Count(h.Take(), _eraseBelow));
        }

        [Fact]
        public void BothHealsSwitchedOff_NeverRepaint()
        {
            var h = new Harness();
            h.Presenter.HealAfterIdle = TimeSpan.Zero;
            h.Presenter.HealAtMostEvery = Timeout.InfiniteTimeSpan;
            h.Presenter.Present(Frame(0));
            h.Take();

            for (var i = 1; i <= 1000; i++)
            {
                h.Now += _tick;
                h.Presenter.Present(Frame(i));
            }

            for (var i = 0; i < 200; i++)
            {
                h.Now += _tick;
                h.Presenter.OnIdle();
            }

            Assert.DoesNotContain(_eraseBelow, h.Take(), StringComparison.Ordinal);
        }

        [Fact]
        public void AnUnchangedPicture_IsNotSentAgainWhileOtherRowsScroll()
        {
            var h = new Harness();
            var payloadRow = AnsiGraphics.RowPlaceholder + FakePayload;
            string PictureFrame(int i) => payloadRow + "\n" + AnsiGraphics.RowPlaceholder + "\nlist row " + i;

            h.Presenter.Present(PictureFrame(0));
            Assert.Contains(FakePayload, h.Take(), StringComparison.Ordinal);

            for (var i = 1; i <= 50; i++)
            {
                h.Now += _tick;
                h.Presenter.Present(PictureFrame(i));
            }

            var written = h.Take();
            Assert.DoesNotContain(FakePayload, written, StringComparison.Ordinal);
            Assert.Contains("list row 50", written, StringComparison.Ordinal);
        }

        [Fact]
        public void SceneGraph_TellsItsPresenterAboutUnchangedTicks()
        {
            var app = new TestSimulationApp();
            var h = new Harness();

            // Changed frames go to the sink (the test host has no console); the presenter only hears about idle.
            app.SceneGraph.AutoPresentSink = _ => { };
            app.SceneGraph.AutoPresenter = h.Presenter;
            h.Presenter.Present(Frame(0));
            h.Now += _tick;
            h.Presenter.Present(Frame(1));
            h.Take();

            app.SceneGraph.OnTick(false); // a new frame: not idle
            h.Now += TimeSpan.FromSeconds(2);
            app.SceneGraph.OnTick(false); // unchanged: idle, and the heal is due

            Assert.Equal(1, Count(h.Take(), _eraseBelow));
        }

        [Fact]
        public void SceneGraph_WithASubscriber_LeavesTheIdleHealToTheHost()
        {
            var app = new TestSimulationApp();
            var h = new Harness();
            app.SceneGraph.ScreenBufferDirtyEvent += _ => { };
            app.SceneGraph.AutoPresenter = h.Presenter;
            h.Presenter.Present(Frame(0));
            h.Now += _tick;
            h.Presenter.Present(Frame(1));
            h.Take();

            app.SceneGraph.OnTick(false);
            h.Now += TimeSpan.FromSeconds(2);
            app.SceneGraph.OnTick(false);

            Assert.Equal(string.Empty, h.Take());
        }
    }
}
