// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 01/07/2016@7:28 PM

using WolfCurses.Utility;

namespace WolfCurses.Demo
{
    /// <summary>
    ///     Commands that will be loaded into the demo window.
    /// </summary>
    public enum DemoCommandsEnum
    {
        /// <summary>
        ///     Basic
        /// </summary>
        [Description("Prompts with text and no input.")] TextPrompt = 1,

        /// <summary>
        ///     Dialog prompt that asks a YES or NO question, user can enter single letters, spell it out, or even use alternative
        ///     words like NOPE.
        /// </summary>
        [Description("Prompts with yes/no question.")] YesNoPrompt = 2,

        /// <summary>
        ///     Dialog prompt that is not a question but waiting for specific information such as the users name.
        /// </summary>
        [Description("Prompts with custom input required.")] CustomPrompt = 3,

        /// <summary>
        ///     Slideshow that cycles through every image in the media folder using ANSI graphics.
        /// </summary>
        [Description("Slideshow of all media images.")] Slideshow = 4,

        /// <summary>
        ///     Slideshow with the transparent penguin composited on top of each media image.
        /// </summary>
        [Description("Compositing: penguin over the slideshow images.")] CompositeSlideshow = 5,

        /// <summary>
        ///     Opens the file browser to pick an image, then shows it with ANSI graphics.
        /// </summary>
        [Description("Open an image file (file browser).")] OpenImageFile = 6,

        /// <summary>
        ///     Opens the folder browser to pick a folder.
        /// </summary>
        [Description("Pick a folder (folder browser).")] SelectFolder = 7,

        /// <summary>
        ///     Live dashboard of the progress bar and graph controls (progress bar, marquee, sparkline, bar chart, line graph).
        /// </summary>
        [Description("Progress bars & graphs (live dashboard).")] ProgressAndGraphs = 8,

        /// <summary>
        ///     Opens the list picker to choose one option.
        /// </summary>
        [Description("Pick one from a list (SelectList).")] SelectFromList = 9,

        /// <summary>
        ///     Opens the list picker to check several options.
        /// </summary>
        [Description("Pick several from a list (multi-select).")] MultiSelectList = 10,

        /// <summary>
        ///     Opens a yes/no/cancel message box.
        /// </summary>
        [Description("Message box (yes/no/cancel).")] MessageBoxDemo = 11,

        /// <summary>
        ///     Opens a text prompt with a default value and validation.
        /// </summary>
        [Description("Text input (default + validation).")] TextInputDemo = 12,

        /// <summary>
        ///     Opens a masked text prompt for a passphrase.
        /// </summary>
        [Description("Password input (masked).")] PasswordDemo = 13,

        /// <summary>
        ///     A render-method test bench: force any rendering method the library can produce — a terminal's real
        ///     pixels, colored half blocks, or the text-only shaded ASCII — and see it drawn on the same pictures, so
        ///     every rung of the ladder can be compared by eye.
        /// </summary>
        [Description("Force render type (pixels down to ASCII).")] ForceRenderType = 14,

        /// <summary>
        ///     Plays the animated GIF from the media folder on a loop, at the speed the file asks for; F switches to
        ///     the same animation as a WebP.
        /// </summary>
        [Description("Show animated GIF or WebP (plays on loop).")] ShowAnimatedGif = 15,

        /// <summary>
        ///     Bounces the DVD logo around a photograph like the screensaver did: one sprite, moving, not animated.
        /// </summary>
        [Description("Sprite Test (Basic) - DVD logo bounce.")] SpriteTestBasic = 16,

        /// <summary>
        ///     Five animated GIFs at random sizes bouncing through one another, added and removed from the scene on a
        ///     loop: sprite-over-sprite blending, scene editing, scaling, and animation all at once.
        /// </summary>
        [Description("Sprite Test (Advanced) - 5 animated, add/remove.")] SpriteTestAdvanced = 17,

        /// <summary>
        ///     Two penguins and the arrow keys: walk one into the other and the scene reports which sprite was hit.
        /// </summary>
        [Description("Sprite Test (Collision) - arrow keys, two penguins.")] SpriteTestCollision = 18,

        /// <summary>
        ///     Deliberately loads three broken images to show the magenta-and-black error checkerboard and the
        ///     diagnostics that come with it.
        /// </summary>
        [Description("Image error handling (broken files, checkerboard).")] ImageErrorDemo = 19,

        /// <summary>
        ///     Draws every pride flag the library ships a color ramp for, one at a time, out of nothing but a bar
        ///     chart: equal values, no labels, no separator, and a stepped ramp spread across the rows.
        /// </summary>
        [Description("Pride flags (bar chart + color ramps).")] PrideFlags = 20,

        /// <summary>
        ///     Six pull-down menus over a small styled document they actually change, which is the demonstration of
        ///     the control keeping its layout: every press is described by asking the same two hit tests the panel
        ///     was drawn from.
        /// </summary>
        [Description("Menu bar (pull-down menus, F10).")] MenuBarDemo = 21,

        /// <summary>
        ///     A grid of labelled, clickable keys - spans, hover, and a disabled key - showing that the key a click
        ///     lands on cannot be a different key from the one drawn there.
        /// </summary>
        [Description("Keypad (clickable key grid, spans + hover).")] KeypadDemo = 22,

        /// <summary>
        ///     One month at a time with the six-week grid, a told-not-read "today", marked days and a click that can
        ///     only ever land inside the month being looked at.
        /// </summary>
        [Description("Calendar (MonthGrid) - page, mark, click a day.")] CalendarDemo = 23,

        /// <summary>
        ///     A delimited file read through named columns and shown in a table viewport with a scroll bar, where a
        ///     column the file has not got and a row that stops short both answer empty rather than throwing.
        /// </summary>
        [Description("Record table (CSV, named columns, table viewport + scroll bar).")] RecordTable = 24,

        /// <summary>
        ///     The documents stack driven from the keyboard: a caret that remembers the column it started in, tab
        ///     stops that are stops rather than N spaces, and control characters drawn as pictures.
        /// </summary>
        [Description("Text editor (documents: caret, tabs, control pictures).")] TextEditor = 25,

        /// <summary>
        ///     Every mouse event as it arrives - press, move, release and the wheel - with the buttons still held,
        ///     the modifiers, and the window-relative row the library already corrected for.
        /// </summary>
        [Description("Mouse events (live: kinds, wheel, modifiers, drag).")] MouseEvents = 26,

        /// <summary>
        ///     A car's instrument cluster on a looping drive - tachometer, speedometer, boost ring, temperature, fuel
        ///     and shift lights - with TAB stepping between the gauges' text and pixel renderers.
        /// </summary>
        [Description("Gauge cluster (dials, arc, linear, LED; text + pixels).")] GaugeCluster = 27,

        /// <summary>
        ///     Every gauge type in every variation worth seeing, a page per family: dial sweeps and faces, arc colour
        ///     modes, the four straight-gauge shapes, and LED bars as a stereo VU meter and a spectrum analyser.
        /// </summary>
        [Description("Gauge gallery (every gauge style, LEFT/RIGHT to page).")] GaugeGallery = 28,

        /// <summary>
        ///     Closes the console application.
        /// </summary>
        [Description("End")] CloseSimulation = 29
    }
}