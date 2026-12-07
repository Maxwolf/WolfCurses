// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using WolfCurses.Utility;

namespace WolfCurses.Tests.TestDoubles
{
    /// <summary>
    ///     Twenty menu commands with readable labels, for <see cref="TwoColumnMenuWindow" />: enough to fill two
    ///     columns of ten, with every label the same width so truncation would show at once.
    /// </summary>
    public enum MenuGridCommandsEnum
    {
        [Description("Menu item 01")] Item01 = 1,
        [Description("Menu item 02")] Item02 = 2,
        [Description("Menu item 03")] Item03 = 3,
        [Description("Menu item 04")] Item04 = 4,
        [Description("Menu item 05")] Item05 = 5,
        [Description("Menu item 06")] Item06 = 6,
        [Description("Menu item 07")] Item07 = 7,
        [Description("Menu item 08")] Item08 = 8,
        [Description("Menu item 09")] Item09 = 9,
        [Description("Menu item 10")] Item10 = 10,
        [Description("Menu item 11")] Item11 = 11,
        [Description("Menu item 12")] Item12 = 12,
        [Description("Menu item 13")] Item13 = 13,
        [Description("Menu item 14")] Item14 = 14,
        [Description("Menu item 15")] Item15 = 15,
        [Description("Menu item 16")] Item16 = 16,
        [Description("Menu item 17")] Item17 = 17,
        [Description("Menu item 18")] Item18 = 18,
        [Description("Menu item 19")] Item19 = 19,
        [Description("Menu item 20")] Item20 = 20
    }
}
