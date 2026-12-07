// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using WolfCurses.Tests.TestDoubles;
using WolfCurses.Window.Menu;
using Xunit;

namespace WolfCurses.Tests.Windows
{
    /// <summary>
    ///     A window asking for a two-column menu with <c>MenuMinColumns</c> (feature request 1). The console size
    ///     comes from the test (<see cref="FeatureHostApp" />), so unlike the older reflow tests these can name the
    ///     exact grid: twenty items in an 80x40 console are two columns of ten, though the console is tall enough
    ///     for one long column.
    /// </summary>
    public class MenuMinColumnsTests
    {
        private static string StripSgr(string text)
        {
            return Regex.Replace(text, @"\x1b\[[0-9;]*m", string.Empty);
        }

        private static (FeatureHostApp App, TwoColumnMenuWindow Window) NewMenu(int width = 80, int height = 40,
            int minColumns = 2)
        {
            var app = new FeatureHostApp(width, height);
            app.WindowManager.Add(typeof(TwoColumnMenuWindow));
            var window = (TwoColumnMenuWindow) app.WindowManager.FocusedWindow;
            window.MinColumns = minColumns;
            return (app, window);
        }

        private static string[] MenuLines(TwoColumnMenuWindow window)
        {
            return StripSgr(window.OnRenderWindow())
                .Split(Environment.NewLine)
                .Where(line => line.Length > 0)
                .ToArray();
        }

        [Fact]
        public void TwentyItemsInAnEightyByFortyConsoleAreTwoColumnsOfTen()
        {
            var (app, window) = NewMenu();

            var lines = MenuLines(window);

            Assert.Equal(10, lines.Length);
            for (var row = 0; row < 10; row++)
            {
                var left = $"{row + 1}. Menu item {row + 1:00}";
                var right = $"{row + 11}. Menu item {row + 11:00}";
                Assert.StartsWith("  " + left, lines[row]);
                Assert.Contains(right, lines[row]);
            }

            // Nothing was cut short: the labels fit, so no ellipsis anywhere.
            Assert.DoesNotContain(lines, line => line.Contains('…'));

            app.Destroy();
        }

        [Fact]
        public void ColumnsSitSideBySideInsteadOfSpreadingAcrossAWideConsole()
        {
            // The longest row is "20. Menu item 20" (16 characters); each cell is that plus the two-column cursor
            // prefix, and the next column starts ColumnGap (2) after it, whatever the console's width.
            var (app, window) = NewMenu(width: 200);

            var first = MenuLines(window)[0];

            Assert.Equal(16 + 2 + 2, first.IndexOf("  11. Menu item 11", StringComparison.Ordinal));

            app.Destroy();
        }

        [Fact]
        public void UpAndDownWalkTheItemsInNumberedOrderAcrossTheColumns()
        {
            var (app, window) = NewMenu();

            // The first Down summons the highlight on item 1; each further Down moves one item on, through the
            // bottom of the first column and into the top of the second.
            for (var presses = 0; presses < 11; presses++)
                app.Press(ConsoleKey.DownArrow);
            app.Submit(string.Empty);

            Assert.Equal(new[] {MenuGridCommandsEnum.Item11}, window.Invoked);

            app.Destroy();
        }

        [Fact]
        public void LeftAndRightCrossBetweenColumnsOnTheSameRowAndTheEdgesAreWalls()
        {
            var (app, window) = NewMenu();

            app.Press(ConsoleKey.DownArrow); // item 1
            app.Press(ConsoleKey.DownArrow); // item 2
            app.Press(ConsoleKey.RightArrow); // item 12, same row
            app.Press(ConsoleKey.RightArrow); // a wall: still 12
            app.Submit(string.Empty);
            Assert.Equal(MenuGridCommandsEnum.Item12, window.Invoked.Last());

            app.Press(ConsoleKey.LeftArrow); // item 2
            app.Press(ConsoleKey.LeftArrow); // a wall: still 2
            app.Submit(string.Empty);
            Assert.Equal(MenuGridCommandsEnum.Item02, window.Invoked.Last());

            app.Destroy();
        }

        [Fact]
        public void TypedNumbersStillChooseTheirItem()
        {
            var (app, window) = NewMenu();

            app.Submit("15");

            Assert.Equal(new[] {MenuGridCommandsEnum.Item15}, window.Invoked);

            app.Destroy();
        }

        [Fact]
        public void AConsoleTooNarrowForTwoReadableColumnsFallsBackToOne()
        {
            var (app, window) = NewMenu(width: 25);

            var lines = MenuLines(window);

            Assert.Equal(20, lines.Length);
            Assert.Equal("  1. Menu item 01", lines[0]);

            // And Left/Right go back to doing nothing, exactly as on any single-column menu.
            app.Press(ConsoleKey.RightArrow);
            Assert.DoesNotContain(MenuLines(window), line => line.Contains("> "));

            app.Destroy();
        }

        [Fact]
        public void TheDefaultOfOneColumnRendersByteForByteAsBefore()
        {
            // The pin: with MenuMinColumns left at 1, a menu that fits renders exactly the single-column text the
            // library always produced, the two-space indent and one item per line.
            var (app, window) = NewMenu(minColumns: 1);

            var expected = new StringBuilder();
            for (var item = 1; item <= 20; item++)
                expected.Append($"  {item}. Menu item {item:00}").Append(Environment.NewLine);

            Assert.Equal(expected.ToString(), window.OnRenderWindow());

            app.Destroy();
        }

        [Fact]
        public void TheRenderMenuHookReplacesTheMenuBody()
        {
            var (app, window) = NewMenu();
            window.MenuOverride = standard => "CUSTOM" + Environment.NewLine + standard;

            var rendered = window.OnRenderWindow();

            Assert.StartsWith("CUSTOM" + Environment.NewLine + "  1. Menu item 01", rendered);

            app.Destroy();
        }

        [Theory]
        [InlineData(20, 35, 80, 2, 2)] // fits in one column by height, two asked for
        [InlineData(20, 35, 25, 2, 1)] // too narrow for two readable columns
        [InlineData(3, 35, 80, 2, 2)] // short menus honour an explicit request
        [InlineData(3, 35, 80, 5, 3)] // but never more columns than items
        [InlineData(5, 35, 80, 4, 3)] // nor a trailing empty column (5 items in rows of 2 fill 3)
        [InlineData(40, 10, 80, 2, 4)] // the height needs more than was asked for, and wins
        [InlineData(20, 35, 80, 1, 1)] // one is the old behaviour
        public void ComputeColumnCountWithAMinimum(int items, int rows, int width, int min, int expected)
        {
            Assert.Equal(expected, MenuLayout.ComputeColumnCount(items, rows, width, min));
        }
    }
}
