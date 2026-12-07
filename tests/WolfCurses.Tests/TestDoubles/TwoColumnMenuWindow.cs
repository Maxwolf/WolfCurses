// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Window;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>
    ///     A window with the twenty <see cref="MenuGridCommandsEnum" /> commands whose minimum column count a test
    ///     sets, so one type covers both the opted-in two-column menu and the default single column it must not
    ///     disturb. Invoked commands are recorded in order.
    /// </summary>
    public class TwoColumnMenuWindow : Window<MenuGridCommandsEnum, TestWindowData>
    {
        public TwoColumnMenuWindow(SimulationApp simUnit) : base(simUnit)
        {
            foreach (MenuGridCommandsEnum command in Enum.GetValues(typeof(MenuGridCommandsEnum)))
            {
                var captured = command;
                AddCommand(() => Invoked.Add(captured), command);
            }
        }

        /// <summary>The commands run so far, in order.</summary>
        public List<MenuGridCommandsEnum> Invoked { get; } = new();

        /// <summary>What <see cref="MenuMinColumns" /> answers; 2 unless a test says otherwise.</summary>
        public int MinColumns { get; set; } = 2;

        /// <summary>When set, replaces the menu body, to show the <see cref="RenderMenu" /> hook is used.</summary>
        public Func<string, string> MenuOverride { get; set; }

        protected override int MenuMinColumns => MinColumns;

        protected override string RenderMenu()
        {
            var standard = base.RenderMenu();
            return MenuOverride != null ? MenuOverride(standard) : standard;
        }
    }
}
