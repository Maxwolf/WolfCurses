// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Diagnostics;
using System.Text;
using WolfCurses.Graphics;
using WolfCurses.Window;
using WolfCurses.Window.Form;

namespace WolfCurses.Demo.Screens
{
    /// <summary>
    ///     The catalogue of gauges, a page per family (see <see cref="GaugeGallery" />). LEFT and RIGHT turn the page,
    ///     TAB steps through text, pixels on the probed renderer, and pixels in half blocks, the same three views as
    ///     <see cref="GaugeClusterDialog" />.
    /// </summary>
    [ParentWindow(typeof (DemoWindow))]
    public sealed class GaugeGalleryDialog : Form<DemoWindowInfo>
    {
        /// <summary>How long a frame lasts.</summary>
        private static readonly TimeSpan _frameLength = TimeSpan.FromMilliseconds(33);

        private static readonly TextStyle _headingStyle = new TextStyle(new TextColor(ConsoleColor.DarkCyan), null, true);
        private static readonly TextStyle _dimStyle = ConsoleColor.DarkGray;

        private readonly FrameCounter _counter = new();
        private readonly IntervalTimer _frame = new(_frameLength);

        private string _current = string.Empty;
        private GaugeGallery _gallery;
        private AnsiImageOptions _options;
        private int _page;
        private int _view;

        /// <summary>Initializes a new instance of the <see cref="GaugeGalleryDialog" /> class.</summary>
        /// <param name="window">The parent window.</param>
        // ReSharper disable once UnusedMember.Global
        public GaugeGalleryDialog(IWindow window) : base(window)
        {
        }

        private string ViewName
        {
            get
            {
                switch (_view)
                {
                    case 1:
                        return "pixels: " + ImageRenderers.Default.Name;
                    case 2:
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

            _gallery = new GaugeGallery(AnsiConsole.SafeWindowWidth());
            _options = DemoImages.FitOptions();
            ParentWindow.PromptText = "LEFT/RIGHT: page, TAB: text / pixels / half blocks, ENTER or ESC to return";
            Draw();
            RestartOnActivate(_frame);
        }

        /// <inheritdoc />
        public override void OnKeyPressed(ConsoleKey key)
        {
            base.OnKeyPressed(key);

            switch (key)
            {
                case ConsoleKey.LeftArrow:
                    _page = (_page + GaugeGallery.PageCount - 1) % GaugeGallery.PageCount;
                    break;
                case ConsoleKey.RightArrow:
                    _page = (_page + 1) % GaugeGallery.PageCount;
                    break;
                case ConsoleKey.Tab:
                    _view = (_view + 1) % 3;
                    break;
                default:
                    return;
            }

            _counter.Restart();
            Draw();
        }

        /// <inheritdoc />
        public override void OnTick(bool systemTick, bool skipDay)
        {
            base.OnTick(systemTick, skipDay);

            if (_gallery == null || !_frame.TryConsume())
                return;

            _gallery.Step(_frameLength);
            Draw();
        }

        /// <inheritdoc />
        public override string OnRenderForm()
        {
            if (_gallery == null)
                return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine(_headingStyle.Apply(
                $"Gauge gallery {_page + 1}/{GaugeGallery.PageCount}: {GaugeGallery.PageName(_page)}"));
            sb.AppendLine(_dimStyle.Apply($"{ViewName} | {_counter.Describe()}"));
            sb.AppendLine();
            sb.Append(_current);
            return sb.ToString();
        }

        /// <inheritdoc />
        public override void OnInputBufferReturned(string input)
        {
            ClearForm();
        }

        /// <summary>Draws the current page in the current view, on the tick rather than in the render.</summary>
        private void Draw()
        {
            var started = Stopwatch.GetTimestamp();
            if (_view == 0)
            {
                _current = _gallery.DrawText(_page);
            }
            else
            {
                var renderer = _view == 1 ? ImageRenderers.Default : DemoImages.AnimationRenderer;
                _current = AnsiImage.FromPixels(_gallery.DrawPixels(_page)).ToAnsi(_options, renderer);
            }

            _counter.Record(Stopwatch.GetElapsedTime(started));
        }
    }
}
