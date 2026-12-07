// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using WolfCurses.Window;
using WolfCurses.Window.Form;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>The default form of <see cref="DefaultFormWindow" />; counts its own closing.</summary>
    [ParentWindow(typeof(DefaultFormWindow))]
    public sealed class HomeForm : Form<TestWindowData>
    {
        public const string RENDER_TEXT = "HOME FORM";

        public HomeForm(IWindow window) : base(window)
        {
        }

        public int ClosingCount { get; private set; }

        public override string OnRenderForm()
        {
            return RENDER_TEXT;
        }

        public override void OnInputBufferReturned(string input)
        {
            if (input == "D")
                SetForm(typeof(DetailForm));
        }

        public override void OnFormClosing()
        {
            ClosingCount++;
        }
    }
}
