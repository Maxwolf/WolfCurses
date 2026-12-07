// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Window;
using WolfCurses.Window.Form;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>
    ///     A window whose menu is replaced by <see cref="HomeForm" /> through <see cref="Window{TCommands,TData}.DefaultForm" />.
    ///     Records every <c>OnFormChanged</c> and every legacy <c>OnFormChange</c>, so tests can pin that the new
    ///     hook fires once per real change while the old one keeps firing where it always did.
    /// </summary>
    public class DefaultFormWindow : Window<TestCommandsEnum, TestWindowData>
    {
        public DefaultFormWindow(SimulationApp simUnit) : base(simUnit)
        {
        }

        /// <summary>Each <c>OnFormChanged</c> call, as (previous, current).</summary>
        public List<(IForm Previous, IForm Current)> Changes { get; } = new();

        /// <summary>How many times the legacy <c>OnFormChange</c> fired.</summary>
        public int LegacyChangeCount { get; private set; }

        /// <summary>What <see cref="DefaultForm" /> answers; <see cref="HomeForm" /> unless a test clears it.</summary>
        public Type DefaultType { get; set; } = typeof(HomeForm);

        protected override Type DefaultForm => DefaultType;

        protected override void OnFormChanged(IForm previous, IForm current)
        {
            Changes.Add((previous, current));
        }

        protected override void OnFormChange()
        {
            LegacyChangeCount++;
        }
    }
}
