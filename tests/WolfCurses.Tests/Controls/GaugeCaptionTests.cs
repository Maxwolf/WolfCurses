// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using System.Collections.Generic;
using WolfCurses.Graphics;
using WolfCurses.Window.Control;
using Xunit;

namespace WolfCurses.Tests.Controls
{
    /// <summary>
    ///     Captions and formats holding characters that are not one column each: control characters a terminal would
    ///     obey, zero-width marks, and wide characters. Whatever the caption, a gauge is still the rectangle it says it
    ///     is, measured in terminal columns rather than characters.
    /// </summary>
    public class GaugeCaptionTests
    {
        public static IEnumerable<object[]> Captions => new[]
        {
            new object[] {"LINE\nFEED"},
            new object[] {"CR\rTAB\tEND"},
            new object[] {"\u001b[2JESC"},
            new object[] {"温度"},
            new object[] {"燃料ゲージ"},
            new object[] {"🔥HOT"},
            new object[] {"Café"},
            new object[] {"x́‍"},
            new object[] {"bad\ud800half"},
            new object[] {"ＦＵＬＬ"},
            new object[] {"﷐tail"}
        };

        private static IEnumerable<(string Name, Func<string, string> Render)> Gauges()
        {
            yield return ("dial", label => new DialGauge {Label = label}.Render(42));
            yield return ("narrow dial", label => new DialGauge {Label = label, Columns = 9, Rows = 5}.Render(42));
            yield return ("arc", label => new ArcGauge {Label = label}.Render(42));
            yield return ("half arc", label => new ArcGauge {Label = label, SweepDegrees = 180}.Render(42));
            yield return ("linear", label => new LinearGauge {Label = label}.Render(42));
            yield return ("linear across", label => new LinearGauge
            {
                Label = label, Orientation = GaugeOrientationEnum.Horizontal, Length = 12
            }.Render(42));
            yield return ("led", label => new LedGauge {Label = label}.Render(42, 70));
            yield return ("led upright", label => new LedGauge
            {
                Label = label, Orientation = GaugeOrientationEnum.Vertical
            }.Render(42, 70));
        }

        private static int Columns(string line)
        {
            return TerminalCells.ColumnWidth(AnsiText.StripEscapes(line));
        }

        [Theory]
        [MemberData(nameof(Captions))]
        public void EveryGaugeStaysARectangleWhateverItsCaptionHolds(string caption)
        {
            foreach (var (name, render) in Gauges())
            {
                var rendered = render(caption);
                var lines = rendered.Split(Environment.NewLine);

                // Nothing a terminal would act on: no escape, no line break inside a row, no lone surrogate, and
                // no tail marker left behind.
                foreach (var line in lines)
                {
                    Assert.DoesNotContain(line, c => c < ' ' || c == '\u007F');
                    Assert.DoesNotContain(TerminalCells.WideTail, line);
                    for (var i = 0; i < line.Length; i++)
                    {
                        if (char.IsHighSurrogate(line[i]))
                            Assert.True(i + 1 < line.Length && char.IsLowSurrogate(line[++i]), name);
                        else
                            Assert.False(char.IsLowSurrogate(line[i]), name);
                    }
                }

                var width = Columns(lines[0]);
                Assert.All(lines, line => Assert.True(Columns(line) == width,
                    $"{name}: row is {Columns(line)} columns, not {width}:\n{rendered}"));

                // The same number of rows as a caption of plain letters.
                Assert.Equal(render("X").Split(Environment.NewLine).Length, lines.Length);
            }
        }

        [Fact]
        public void TheDialKeepsItsColumnsWithAWideCaption()
        {
            var gauge = new DialGauge {Label = "温度計"};

            var lines = gauge.Render(42).Split(Environment.NewLine);

            Assert.All(lines, line => Assert.Equal(gauge.Columns, Columns(line)));
            Assert.Contains(lines, line => line.Contains("温度計", StringComparison.Ordinal));
        }

        [Fact]
        public void AControlCharacterIsDrawnAsItsPicture()
        {
            var rendered = new LinearGauge {Label = "A\nB", Orientation = GaugeOrientationEnum.Horizontal}.Render(5);

            Assert.Contains("A␊B", rendered, StringComparison.Ordinal);
        }

        [Fact]
        public void ACombiningAccentIsComposedRatherThanCountedAsAColumn()
        {
            var rendered = new LedGauge {Label = "Cafe\u0301"}.Render(50);

            // Composing needs the runtime's Unicode data. Without ICU (.NET's invariant globalization mode, which CI
            // runs as one of its environments) Normalize leaves the text alone and the accent is dropped instead, so
            // "Cafe" is the readable fallback. Either way the mark never takes a column of its own.
            var canCompose = "e\u0301".Normalize(System.Text.NormalizationForm.FormC) == "\u00e9";
            Assert.StartsWith(canCompose ? "Caf\u00e9 " : "Cafe ", rendered, StringComparison.Ordinal);
        }

        [Fact]
        public void AFormatWithLiteralTextIsMadeSafeToo()
        {
            var gauge = new LinearGauge
            {
                Orientation = GaugeOrientationEnum.Horizontal, Length = 20, ValueFormat = "0'\n度'",
                ScaleFormat = "0'\t'"
            };

            var lines = gauge.Render(50).Split(Environment.NewLine);

            Assert.All(lines, line => Assert.Equal(20, Columns(line)));
            Assert.Contains("50␊度", lines[0], StringComparison.Ordinal);
        }

        [Fact]
        public void PlainAsciiCaptionsComeBackUntouched()
        {
            const string caption = "km/h x1000";

            Assert.Same(caption, TerminalCells.From(caption));
        }

        [Fact]
        public void HalfAWideCharacterIsBlankedRatherThanLeftToSkewTheRow()
        {
            // A wide character clipped at the right edge, and another whose second cell was drawn over.
            var grid = new TextGrid(5, 2);
            grid.DrawText(3, 0, TerminalCells.From("温度"));
            grid.DrawText(0, 1, TerminalCells.From("温度"));
            grid.Set(1, 1, '#');

            var lines = TerminalCells.Render(grid).Split(Environment.NewLine);

            Assert.Equal(new[] {"   温", " #度 "}, lines);
            Assert.All(lines, line => Assert.Equal(5, Columns(line)));
        }

        [Theory]
        [InlineData('A', false)]
        [InlineData('█', false)]
        [InlineData('⣿', false)]
        [InlineData('温', true)]
        [InlineData('한', true)]
        [InlineData('Ｆ', true)]
        [InlineData('ｱ', false)]
        public void WidthFollowsTheEastAsianWidthOfTheCharacter(char character, bool wide)
        {
            Assert.Equal(wide, TerminalCells.IsWide(character));
        }
    }
}
