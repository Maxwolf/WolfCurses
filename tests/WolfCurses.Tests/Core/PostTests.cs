// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WolfCurses.Controls;
using WolfCurses.Tests.TestDoubles;
using Xunit;

namespace WolfCurses.Tests.Core
{
    /// <summary>
    ///     <see cref="SimulationApp.Post" /> hands work from any thread to the tick thread (feature request 5).
    /// </summary>
    public class PostTests
    {
        [Fact]
        public async Task ActionsPostedFromTenThreadsAllRunOnceOnTheTickThreadInPerThreadOrderAsync()
        {
            const int threads = 10;
            const int perThread = 200;
            var app = new FeatureHostApp();
            var ran = new List<(int Thread, int Sequence, int RanOn)>();

            using var start = new ManualResetEventSlim(false);
            var posters = Enumerable.Range(0, threads).Select(t => Task.Run(() =>
            {
                start.Wait();
                for (var s = 0; s < perThread; s++)
                {
                    var sequence = s;
                    app.Post(() => ran.Add((t, sequence, Environment.CurrentManagedThreadId)));
                }
            }, TestContext.Current.CancellationToken)).ToArray();

            start.Set();
            await Task.WhenAll(posters);

            var tickThread = Environment.CurrentManagedThreadId;
            app.OnTick(false);

            Assert.Equal(threads * perThread, ran.Count);
            Assert.All(ran, r => Assert.Equal(tickThread, r.RanOn));
            for (var t = 0; t < threads; t++)
            {
                var sequences = ran.Where(r => r.Thread == t).Select(r => r.Sequence).ToList();
                Assert.Equal(Enumerable.Range(0, perThread), sequences);
            }

            app.Destroy();
        }

        [Fact]
        public void NothingRunsWhileAWindowIsPendingRemoval()
        {
            var app = new FeatureHostApp();
            app.WindowManager.Add(typeof(TestWindow));
            app.WindowManager.FocusedWindow.RemoveWindowNextTick();

            var sawPendingRemoval = false;
            var runs = 0;
            app.Post(() =>
            {
                sawPendingRemoval |= app.WindowManager.HasPendingRemovals;
                runs++;
            });

            // The tick starts with the window still pending removal, so the action waits; the window is torn down
            // at the end of that tick, and the action runs at the start of the next.
            app.OnTick(false);
            Assert.Equal(0, runs);

            app.OnTick(false);
            Assert.Equal(1, runs);
            Assert.False(sawPendingRemoval);

            app.Destroy();
        }

        [Fact]
        public void AnActionThatClosesAWindowHoldsBackTheRestUntilItIsGone()
        {
            var app = new FeatureHostApp();
            app.WindowManager.Add(typeof(TestWindow));
            var second = 0;
            app.Post(() => app.WindowManager.FocusedWindow.RemoveWindowNextTick());
            app.Post(() => second++);

            app.OnTick(false);
            Assert.Equal(0, second);

            app.OnTick(false);
            Assert.Equal(1, second);

            app.Destroy();
        }

        [Fact]
        public void AnExceptionLeavesTheTickAndTheActionsBehindItRunNextTime()
        {
            var app = new FeatureHostApp();
            var after = 0;
            app.Post(() => throw new InvalidOperationException("boom"));
            app.Post(() => after++);

            Assert.Throws<InvalidOperationException>(() => app.OnTick(false));
            Assert.Equal(0, after);

            app.OnTick(false);
            Assert.Equal(1, after);

            app.Destroy();
        }

        [Fact]
        public void AnActionPostedByAnActionRunsOnALaterTick()
        {
            var app = new FeatureHostApp();
            var inner = 0;
            app.Post(() => app.Post(() => inner++));

            app.OnTick(false);
            Assert.Equal(0, inner);

            app.OnTick(false);
            Assert.Equal(1, inner);

            app.Destroy();
        }

        [Fact]
        public async Task ADialogOpenedFromAPostedActionShowsEvenWhileAnotherIsUpAsync()
        {
            var app = new FeatureHostApp();
            MessageBox.Show(app, "Working...", () => { });
            app.PumpInput();

            var done = new ConcurrentQueue<string>();
            await Task.Run(() => app.Post(() => MessageBox.Show(app, "Download finished", () => done.Enqueue("ok"))),
                TestContext.Current.CancellationToken);
            app.PumpInput();

            Assert.Contains("Working...", app.SceneGraph.ScreenBuffer);
            app.Submit(string.Empty);
            Assert.Contains("Download finished", app.SceneGraph.ScreenBuffer);
            app.Submit(string.Empty);
            Assert.Equal(new[] {"ok"}, done);

            app.Destroy();
        }

        [Fact]
        public void PumpInputRunsPostedWork()
        {
            var app = new FeatureHostApp();
            var runs = 0;
            app.Post(() => runs++);

            Assert.True(app.PumpInput());
            Assert.Equal(1, runs);

            app.Destroy();
        }

        [Fact]
        public void ActionsPostedAfterDestroyAreDropped()
        {
            var app = new FeatureHostApp();
            var runs = 0;
            app.Post(() => runs++);
            app.Destroy();

            app.Post(() => runs++);
            app.OnTick(false);

            Assert.Equal(0, runs);
        }

        [Fact]
        public void PostingNullThrows()
        {
            var app = new FeatureHostApp();
            Assert.Throws<ArgumentNullException>(() => app.Post(null));
            app.Destroy();
        }
    }
}
