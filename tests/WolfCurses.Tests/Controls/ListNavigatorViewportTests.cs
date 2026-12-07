using System;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     Covers the optional viewport on <see cref="ListNavigator" />: which rows are on screen, how they follow the
    ///     highlight in each <see cref="ScrollModeEnum" />, and the rule the whole feature exists for, that changing
    ///     the number of visible rows never rounds the first row to a page boundary.
    /// </summary>
    public class ListNavigatorViewportTests
    {
        private static ListNavigator Viewport(int count, int rows, ScrollModeEnum mode = ScrollModeEnum.Line)
        {
            return new ListNavigator(count) {VisibleRows = rows, ScrollMode = mode};
        }

        [Fact]
        public void WithoutAViewport_EverythingIsVisibleAndPagingKeysStayUnhandled()
        {
            var navigator = new ListNavigator(50);
            navigator.Select(42);

            Assert.Equal(0, navigator.FirstVisible);
            Assert.Equal(50, navigator.VisibleEnd);
            Assert.Equal(1, navigator.PageCount);
            Assert.Equal(1, navigator.PageNumber);
            Assert.False(navigator.HandleKey(ConsoleKey.PageDown));
            Assert.Equal(42, navigator.Index);
        }

        [Fact]
        public void NegativeVisibleRows_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ListNavigator(5) {VisibleRows = -1});
        }

        [Fact]
        public void LineMode_SteppingPastTheBottom_MovesTheViewByOneRow()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(9);
            Assert.Equal(0, navigator.FirstVisible);

            navigator.HandleKey(ConsoleKey.DownArrow);

            Assert.Equal(10, navigator.Index);
            Assert.Equal(1, navigator.FirstVisible);
            Assert.Equal(11, navigator.VisibleEnd);
        }

        [Fact]
        public void LineMode_SteppingPastTheTop_MovesTheViewByOneRow()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(50);
            var first = navigator.FirstVisible;
            navigator.Select(first);

            navigator.HandleKey(ConsoleKey.UpArrow);

            Assert.Equal(first - 1, navigator.FirstVisible);
            Assert.Equal(first - 1, navigator.Index);
        }

        [Fact]
        public void PageMode_SteppingPastTheBottom_FlipsAWholePageAndLandsOnItsTopRow()
        {
            var navigator = Viewport(100, 10, ScrollModeEnum.Page);
            navigator.Select(9);

            navigator.HandleKey(ConsoleKey.DownArrow);

            Assert.Equal(10, navigator.FirstVisible);
            Assert.Equal(10, navigator.Index);
            Assert.Equal(2, navigator.PageNumber);
        }

        [Fact]
        public void PageMode_SteppingPastTheTop_FlipsBackAndLandsOnTheBottomRow()
        {
            var navigator = Viewport(100, 10, ScrollModeEnum.Page);
            navigator.Select(10);

            navigator.HandleKey(ConsoleKey.UpArrow);

            Assert.Equal(0, navigator.FirstVisible);
            Assert.Equal(9, navigator.Index);
        }

        [Theory]
        [InlineData(ScrollModeEnum.Line)]
        [InlineData(ScrollModeEnum.Page)]
        public void ChangingVisibleRowsWhileScrolling_NeverMovesTheViewBackwards_AndKeepsTheHighlightVisible(
            ScrollModeEnum mode)
        {
            // A header line coming and going takes a row away and gives it back. Pinning pages to multiples of the
            // row count would jump the view back and forth; the viewport must only ever move forward as we go down.
            var navigator = Viewport(1000, 10, mode);
            navigator.Select(0);
            var previousFirst = navigator.FirstVisible;

            for (var step = 0; step < 500; step++)
            {
                navigator.VisibleRows = step % 2 == 0 ? 9 : 10;
                Assert.True(navigator.FirstVisible >= previousFirst, $"view moved back at step {step}");
                Assert.InRange(navigator.Index, navigator.FirstVisible, navigator.VisibleEnd - 1);
                previousFirst = navigator.FirstVisible;

                navigator.HandleKey(ConsoleKey.DownArrow);
                Assert.True(navigator.FirstVisible >= previousFirst, $"view moved back at step {step}");
                Assert.InRange(navigator.Index, navigator.FirstVisible, navigator.VisibleEnd - 1);
                previousFirst = navigator.FirstVisible;
            }
        }

        [Fact]
        public void ChangingVisibleRows_KeepsFirstVisibleWhereItIs_WhenTheHighlightStillFits()
        {
            var navigator = Viewport(1000, 10, ScrollModeEnum.Page);
            navigator.ScrollTo(37);
            navigator.Select(40);

            navigator.VisibleRows = 9;
            Assert.Equal(37, navigator.FirstVisible);

            navigator.VisibleRows = 12;
            Assert.Equal(37, navigator.FirstVisible);
        }

        [Fact]
        public void ShrinkingVisibleRows_UnderTheHighlight_MovesTheViewJustEnough()
        {
            var navigator = Viewport(1000, 10);
            navigator.Select(9); // bottom row of 0..9

            navigator.VisibleRows = 9;

            Assert.Equal(1, navigator.FirstVisible);
            Assert.Equal(9, navigator.Index);
        }

        [Fact]
        public void ResizeToFewerItems_ClampsBothTheHighlightAndTheView()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(95);
            Assert.Equal(86, navigator.FirstVisible); // as little as needed: row 95 on the bottom row

            navigator.Resize(50);

            Assert.Equal(49, navigator.Index);
            Assert.Equal(40, navigator.FirstVisible);
            Assert.Equal(50, navigator.VisibleEnd);
        }

        [Fact]
        public void ResizeToEmpty_ResetsTheView()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(95);

            navigator.Resize(0);

            Assert.False(navigator.HasSelection);
            Assert.Equal(0, navigator.FirstVisible);
            Assert.Equal(0, navigator.VisibleEnd);
        }

        [Fact]
        public void LineMode_GrowingVisibleRowsAtTheEnd_LeavesNoEmptyRows()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(99);
            Assert.Equal(90, navigator.FirstVisible);

            navigator.VisibleRows = 20;

            Assert.Equal(80, navigator.FirstVisible);
            Assert.Equal(100, navigator.VisibleEnd);
        }

        [Fact]
        public void LineMode_PageDown_MovesTheHighlightAndTheViewTogether()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(3);

            Assert.True(navigator.HandleKey(ConsoleKey.PageDown));

            Assert.Equal(13, navigator.Index);
            Assert.Equal(10, navigator.FirstVisible);

            Assert.True(navigator.HandleKey(ConsoleKey.PageUp));

            Assert.Equal(3, navigator.Index);
            Assert.Equal(0, navigator.FirstVisible);
        }

        [Fact]
        public void LineMode_PageDownNearTheEnd_StopsAtTheLastFullScreen()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(85);

            navigator.HandleKey(ConsoleKey.PageDown);
            navigator.HandleKey(ConsoleKey.PageDown);

            Assert.Equal(99, navigator.Index);
            Assert.Equal(90, navigator.FirstVisible);
        }

        [Fact]
        public void AnExplicitPageSize_StillDecidesHowFarPagingKeysJump()
        {
            var navigator = new ListNavigator(100) {VisibleRows = 10, PageSize = 5};
            navigator.Select(0);

            navigator.HandleKey(ConsoleKey.PageDown);

            Assert.Equal(5, navigator.Index);
            Assert.InRange(navigator.Index, navigator.FirstVisible, navigator.VisibleEnd - 1);
        }

        [Fact]
        public void LineMode_HomeAndEnd_ShowTheFirstAndLastFullScreens()
        {
            var navigator = Viewport(25, 10);
            navigator.Select(12);

            navigator.HandleKey(ConsoleKey.End);
            Assert.Equal(24, navigator.Index);
            Assert.Equal(15, navigator.FirstVisible);
            Assert.Equal(3, navigator.PageNumber);

            navigator.HandleKey(ConsoleKey.Home);
            Assert.Equal(0, navigator.Index);
            Assert.Equal(0, navigator.FirstVisible);
            Assert.Equal(1, navigator.PageNumber);
        }

        [Fact]
        public void PageMode_EndShowsTheLastPage_WhichMayBeShort()
        {
            var navigator = Viewport(25, 10, ScrollModeEnum.Page);
            navigator.Select(0);

            navigator.HandleKey(ConsoleKey.End);

            Assert.Equal(20, navigator.FirstVisible);
            Assert.Equal(25, navigator.VisibleEnd);
            Assert.Equal(3, navigator.PageNumber);
            Assert.Equal(3, navigator.PageCount);
        }

        [Fact]
        public void PageMode_WrappingFromTheLastItem_ReturnsToTheFirstPage()
        {
            var navigator = Viewport(25, 10, ScrollModeEnum.Page);
            navigator.Select(24);

            navigator.HandleKey(ConsoleKey.DownArrow);

            Assert.Equal(0, navigator.Index);
            Assert.Equal(0, navigator.FirstVisible);
        }

        [Fact]
        public void LineMode_WrappingFromTheFirstItem_ShowsTheLastFullScreen()
        {
            var navigator = Viewport(25, 10);
            navigator.Select(0);

            navigator.HandleKey(ConsoleKey.UpArrow);

            Assert.Equal(24, navigator.Index);
            Assert.Equal(15, navigator.FirstVisible);
        }

        [Fact]
        public void ScrollTo_PullsTheHighlightOntoTheScreen()
        {
            var navigator = Viewport(100, 10);
            navigator.Select(2);

            navigator.ScrollTo(40);

            Assert.Equal(40, navigator.FirstVisible);
            Assert.Equal(40, navigator.Index);

            navigator.ScrollTo(1000);

            Assert.Equal(90, navigator.FirstVisible);
        }

        [Fact]
        public void ScrollTo_WithoutAViewport_DoesNothing()
        {
            var navigator = new ListNavigator(100);
            navigator.Select(2);

            navigator.ScrollTo(40);

            Assert.Equal(0, navigator.FirstVisible);
            Assert.Equal(2, navigator.Index);
        }

        [Fact]
        public void PageNumber_IsWorkedOutFromTheFirstVisibleRow()
        {
            var navigator = Viewport(4512, 40);

            navigator.ScrollTo(1200);

            Assert.Equal(31, navigator.PageNumber);
            Assert.Equal(113, navigator.PageCount);
            Assert.Equal(1240, navigator.VisibleEnd);
        }

        [Fact]
        public void HoldingDownThroughAThousandRows_InLineMode_MovesTheViewOneRowPerStep()
        {
            var navigator = Viewport(1000, 40);
            navigator.Select(39);

            for (var step = 1; step <= 500; step++)
            {
                navigator.HandleKey(ConsoleKey.DownArrow);
                Assert.Equal(step, navigator.FirstVisible);
            }
        }
    }
}
