// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using WolfCurses.Graphics;
using WolfCurses.Window;
using WolfCurses.Window.Control;
using WolfCurses.Window.Form;

namespace WolfCurses.Demo.Screens
{
    /// <summary>
    ///     A car's instrument cluster driven by a looping <see cref="DriveSimulation" />: a shift-light
    ///     <see cref="LedGauge" />, a tachometer and a speedometer (<see cref="DialGauge" />), a boost ring
    ///     (<see cref="ArcGauge" />), and temperature and fuel (<see cref="LinearGauge" />), all held by
    ///     <see cref="InstrumentCluster" />. Every needle is damped so it swings rather than jumps.
    ///     <para>
    ///         TAB steps through the two ways every gauge can draw itself: <b>pixels</b> on whatever renderer the
    ///         terminal answered the start-up probe with (sixel or kitty where available, and where the screen opens),
    ///         pixels forced to <b>half blocks</b>, and <b>text</b> (braille and block glyphs, which works anywhere).
    ///         The gauge objects are the same in all three, which is the point: one model, two renderers.
    ///     </para>
    /// </summary>
    [ParentWindow(typeof (DemoWindow))]
    public sealed class GaugeClusterDialog : Form<DemoWindowInfo>
    {
        /// <summary>The view index that draws braille text; the last of the three TAB steps through.</summary>
        private const int TextView = 2;

        /// <summary>How long a frame lasts. Thirty a second, like the sprite demos.</summary>
        private static readonly TimeSpan _frameLength = TimeSpan.FromMilliseconds(33);

        private static readonly TextStyle _headingStyle = new TextStyle(new TextColor(ConsoleColor.DarkCyan), null, true);

        private readonly FrameCounter _counter = new();
        private readonly IntervalTimer _frame = new(_frameLength);

        private InstrumentCluster _cluster;
        private string _current = string.Empty;
        private AnsiImageOptions _options;
        /// <summary>
        ///     The view being drawn: 0 is pixels on the renderer the terminal answered the start-up probe with,
        ///     1 is pixels forced to half blocks, and <see cref="TextView" /> is braille text. Starts on 0, so the
        ///     gauges open in whatever the terminal draws images with, as every other picture in the demo does.
        /// </summary>
        private int _view;

        /// <summary>Initializes a new instance of the <see cref="GaugeClusterDialog" /> class.</summary>
        /// <param name="window">The parent window.</param>
        // ReSharper disable once UnusedMember.Global
        public GaugeClusterDialog(IWindow window) : base(window)
        {
        }

        /// <summary>What the current view draws with.</summary>
        private string ViewName
        {
            get
            {
                switch (_view)
                {
                    case 0:
                        return "pixels: " + ImageRenderers.Default.Name;
                    case 1:
                        return "pixels: " + DemoImages.AnimationRenderer.Name;
                    default:
                        return "text";
                }
            }
        }

        /// <inheritdoc />
        public override void OnFormPostCreate()
        {
            base.OnFormPostCreate();

            _cluster = new InstrumentCluster(AnsiConsole.SafeWindowWidth(), AnsiConsole.SafeWindowHeight());
            _options = DemoImages.FitOptions();
            ParentWindow.PromptText = "TAB: pixels / half blocks / text, ENTER or ESC to return";
            Draw();
            RestartOnActivate(_frame);
        }

        /// <inheritdoc />
        public override void OnKeyPressed(ConsoleKey key)
        {
            base.OnKeyPressed(key);

            if (key != ConsoleKey.Tab)
                return;

            // TAB rather than a letter, because a letter is text and would land in the input buffer as well.
            _view = (_view + 1) % 3;
            _counter.Restart();
            Draw();
        }

        /// <inheritdoc />
        public override void OnTick(bool systemTick, bool skipDay)
        {
            base.OnTick(systemTick, skipDay);

            // On the system tick, gated to thirty a second: the simulation tick is once a second, far too slow for a
            // needle to look like it is moving.
            if (_cluster == null || !_frame.TryConsume())
                return;

            _cluster.Step(_frameLength);
            Draw();
        }

        /// <inheritdoc />
        public override string OnRenderForm()
        {
            if (_cluster == null)
                return string.Empty;

            var drive = _cluster.Drive;
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine(_headingStyle.Apply("Gauge cluster (live)"));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Gear {0} | throttle {1,3}% | {2} | {3}",
                drive.Gear, (int) Math.Round(drive.Throttle * 100d), ViewName, _counter.Describe()));
            sb.AppendLine();
            sb.Append(_current);
            return sb.ToString();
        }

        /// <inheritdoc />
        public override void OnInputBufferReturned(string input)
        {
            ClearForm();
        }

        /// <summary>
        ///     Draws the current frame in the current view and records what it cost. Done on the tick rather than in
        ///     <see cref="OnRenderForm" />, which runs on every one of the many fast system ticks.
        /// </summary>
        private void Draw()
        {
            var started = Stopwatch.GetTimestamp();
            if (_view == TextView)
            {
                _current = _cluster.DrawText();
            }
            else
            {
                var renderer = _view == 0 ? ImageRenderers.Default : DemoImages.AnimationRenderer;
                _current = AnsiImage.FromPixels(_cluster.DrawPixels()).ToAnsi(_options, renderer);
            }

            _counter.Record(Stopwatch.GetElapsedTime(started));
        }
    }
}
