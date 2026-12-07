// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using WolfCurses.Window;
using WolfCurses.Window.Form;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>A second screen of <see cref="DefaultFormWindow" />, closed with a typed B ("back").</summary>
    [ParentWindow(typeof(DefaultFormWindow))]
    public sealed class DetailForm : Form<TestWindowData>
    {
        public const string RENDER_TEXT = "DETAIL FORM";

        public DetailForm(IWindow window) : base(window)
        {
        }

        public int ClosingCount { get; private set; }

        public override string OnRenderForm()
        {
            return RENDER_TEXT;
        }

        public override void OnInputBufferReturned(string input)
        {
            if (input == "B")
                ClearForm();
        }

        public override void OnFormClosing()
        {
            ClosingCount++;
        }
    }
}
