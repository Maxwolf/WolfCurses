// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using WolfCurses.Window;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>Hosts <see cref="AreaFillingForm" />, which it shows from creation.</summary>
    public sealed class FormAreaWindow : Window<TestCommandsEnum, TestWindowData>
    {
        public FormAreaWindow(SimulationApp simUnit) : base(simUnit)
        {
        }

        protected override Type DefaultForm => typeof(AreaFillingForm);
    }
}
