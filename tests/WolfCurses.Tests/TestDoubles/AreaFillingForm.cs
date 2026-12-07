// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.Globalization;
using System.Text;
using WolfCurses.Window;
using WolfCurses.Window.Form;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>
    ///     Renders exactly as many lines as <see cref="Core.SceneGraph.FormArea" /> says it has room for, numbered
    ///     L1, L2 and so on, so a test can see whether the last one made it on screen. Whether the input prompt shows
    ///     is the form's to say (<see cref="InputFillsBuffer" />), which is how a test turns the prompt line off.
    /// </summary>
    [ParentWindow(typeof(FormAreaWindow))]
    public sealed class AreaFillingForm : Form<TestWindowData>
    {
        public AreaFillingForm(IWindow window) : base(window)
        {
        }

        /// <summary>False hides the prompt line under the form.</summary>
        public bool ShowsPrompt { get; set; } = true;

        /// <summary>The area the form was given on its last render.</summary>
        public (int Rows, int Columns) LastArea { get; private set; }

        public override bool InputFillsBuffer => ShowsPrompt && base.InputFillsBuffer;

        public override string OnRenderForm()
        {
            LastArea = SimUnit.SceneGraph.FormArea;

            var text = new StringBuilder();
            for (var line = 1; line <= LastArea.Rows; line++)
            {
                if (line > 1)
                    text.Append('\n');
                text.Append('L').Append(line.ToString(CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        public override void OnInputBufferReturned(string input)
        {
        }
    }
}
