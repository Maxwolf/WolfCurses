// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Controls;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>
    ///     A headless simulation for the feature-request tests: it allows every built-in dialog plus the menu,
    ///     default-form and form-area windows, never reads the real console or draws to it, and takes its console
    ///     size and pre-render text from the test.
    /// </summary>
    public sealed class FeatureHostApp : SimulationApp
    {
        public FeatureHostApp(int width = 80, int height = 40)
        {
            InputManager.ReadsConsoleInput = false;
            SceneGraph.AutoPresent = false;
            Width = width;
            Height = height;
            ConsoleSizeSource = () => (Width, Height);
        }

        /// <summary>The console width layout sees.</summary>
        public int Width { get; set; }

        /// <summary>The console height layout sees.</summary>
        public int Height { get; set; }

        /// <summary>What <see cref="OnPreRender" /> returns.</summary>
        public string PreRenderText { get; set; } = string.Empty;

        public override IEnumerable<Type> AllowedWindows => new[]
        {
            typeof(MessageBoxWindow), typeof(SelectListWindow), typeof(TextInputWindow), typeof(FileDialogWindow),
            typeof(TwoColumnMenuWindow), typeof(DefaultFormWindow), typeof(FormAreaWindow), typeof(TestWindow)
        };

        protected override void OnFirstTick()
        {
        }

        protected override void OnPreDestroy()
        {
        }

        public override string OnPreRender()
        {
            return PreRenderText;
        }

        /// <summary>Feeds one key through the standard routing and ticks once.</summary>
        public void Press(ConsoleKey key, char keyChar = '\0')
        {
            InputManager.SendConsoleKey(new ConsoleKeyInfo(keyChar, key, false, false, false));
            OnTick(false);
        }

        /// <summary>Types text, presses ENTER, and ticks until it has settled on screen.</summary>
        public void Submit(string text)
        {
            foreach (var c in text)
                InputManager.SendConsoleKey(new ConsoleKeyInfo(c, ConsoleKey.NoName, false, false, false));
            InputManager.SendConsoleKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
            PumpInput();
        }
    }
}
