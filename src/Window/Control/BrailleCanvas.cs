// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;
using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     A grid of braille dots, two across and four down per character cell, for drawing curves in text at four
    ///     times the resolution of the cells themselves. The text gauges draw their arcs, ticks and needles here.
    ///     <para>
    ///         <b>A cell has eight dots but only one colour.</b> So every dot is plotted with a priority, and a cell
    ///         wears the style of the highest-priority dot it holds (the later of two equals). That is how a red
    ///         needle crossing a grey track keeps the cell red rather than turning grey wherever the track happens to
    ///         be drawn second.
    ///     </para>
    ///     <para>
    ///         Dot bits follow the Unicode braille block, U+2800 plus: 0x01, 0x02, 0x04 and 0x40 down the left
    ///         column; 0x08, 0x10, 0x20 and 0x80 down the right. Dots are roughly square on a terminal, since a cell is
    ///         about twice as tall as it is wide and holds twice as many dots down as across.
    ///     </para>
    /// </summary>
    internal sealed class BrailleCanvas
    {
        /// <summary>The first character of the braille block, which has no dots raised.</summary>
        internal const char BlankBraille = '⠀';

        private static readonly byte[,] _dotBits =
        {
            // [x, y]: left column then right column, top to bottom.
            {0x01, 0x02, 0x04, 0x40},
            {0x08, 0x10, 0x20, 0x80}
        };

        private readonly byte[] _bits;
        private readonly int[] _priority;
        private readonly TextStyle[] _styles;

        /// <summary>Initializes a new instance of the <see cref="BrailleCanvas" /> class.</summary>
        /// <param name="columns">Cells across; must be positive.</param>
        /// <param name="rows">Cells down; must be positive.</param>
        internal BrailleCanvas(int columns, int rows)
        {
            if (columns <= 0)
                throw new ArgumentOutOfRangeException(nameof(columns), columns, "A canvas needs at least one column.");
            if (rows <= 0)
                throw new ArgumentOutOfRangeException(nameof(rows), rows, "A canvas needs at least one row.");

            Columns = columns;
            Rows = rows;
            _bits = new byte[columns * rows];
            _styles = new TextStyle[columns * rows];
            _priority = new int[columns * rows];
            Array.Fill(_priority, int.MinValue);
        }

        /// <summary>Cells across.</summary>
        internal int Columns { get; }

        /// <summary>Cells down.</summary>
        internal int Rows { get; }

        /// <summary>Dots across: two per cell.</summary>
        internal int DotWidth => Columns * 2;

        /// <summary>Dots down: four per cell.</summary>
        internal int DotHeight => Rows * 4;

        /// <summary>Raises one dot. A dot off the canvas is dropped rather than refused.</summary>
        /// <param name="x">Dot column.</param>
        /// <param name="y">Dot row.</param>
        /// <param name="style">The style the dot asks its cell to wear.</param>
        /// <param name="priority">How strongly it asks; higher wins, and equals go to the later dot.</param>
        internal void Plot(int x, int y, TextStyle style, int priority)
        {
            if ((uint) x >= (uint) DotWidth || (uint) y >= (uint) DotHeight)
                return;

            var cell = y / 4 * Columns + x / 2;
            _bits[cell] |= _dotBits[x % 2, y % 4];
            if (priority < _priority[cell])
                return;

            _priority[cell] = priority;
            _styles[cell] = style;
        }

        /// <summary>Raises the dot nearest a point given in fractional dot coordinates.</summary>
        /// <param name="x">Dot column, fractional.</param>
        /// <param name="y">Dot row, fractional.</param>
        /// <param name="style">The style.</param>
        /// <param name="priority">The priority.</param>
        internal void Plot(double x, double y, TextStyle style, int priority)
        {
            Plot((int) Math.Floor(x + 0.5d), (int) Math.Floor(y + 0.5d), style, priority);
        }

        /// <summary>Draws a straight line of dots, both ends included.</summary>
        /// <param name="x0">Start dot column.</param>
        /// <param name="y0">Start dot row.</param>
        /// <param name="x1">End dot column.</param>
        /// <param name="y1">End dot row.</param>
        /// <param name="style">The style.</param>
        /// <param name="priority">The priority.</param>
        internal void Line(double x0, double y0, double x1, double y1, TextStyle style, int priority)
        {
            var steps = (int) Math.Ceiling(Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)));
            if (steps <= 0)
            {
                Plot(x0, y0, style, priority);
                return;
            }

            // Recomputed from the endpoints at every step rather than accumulated, so the line is the same whichever
            // way round it is drawn.
            for (var i = 0; i <= steps; i++)
            {
                var t = (double) i / steps;
                Plot(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, style, priority);
            }
        }

        /// <summary>
        ///     Draws an arc of dots at a radius around a centre, from one angle clockwise to another. Sampled densely
        ///     enough that neighbouring dots touch, however large the radius.
        /// </summary>
        /// <param name="cx">Centre dot column.</param>
        /// <param name="cy">Centre dot row.</param>
        /// <param name="radius">Radius in dots.</param>
        /// <param name="start">Start angle in radians, clockwise from straight up.</param>
        /// <param name="sweep">Angle covered, clockwise, in radians.</param>
        /// <param name="styleAt">The style at a fraction 0..1 along the arc.</param>
        /// <param name="priority">The priority.</param>
        internal void Arc(double cx, double cy, double radius, double start, double sweep,
            Func<double, TextStyle> styleAt, int priority)
        {
            if (radius <= 0d || sweep <= 0d)
                return;

            var steps = Math.Max(1, (int) Math.Ceiling(sweep * radius * 2d));
            for (var i = 0; i <= steps; i++)
            {
                var t = (double) i / steps;
                var angle = start + sweep * t;
                Plot(cx + radius * Math.Sin(angle), cy - radius * Math.Cos(angle), styleAt(t), priority);
            }
        }

        /// <summary>Whether a dot is raised, for tests.</summary>
        /// <param name="x">Dot column.</param>
        /// <param name="y">Dot row.</param>
        /// <returns>True when raised; false off the canvas.</returns>
        internal bool IsSet(int x, int y)
        {
            if ((uint) x >= (uint) DotWidth || (uint) y >= (uint) DotHeight)
                return false;

            return (_bits[y / 4 * Columns + x / 2] & _dotBits[x % 2, y % 4]) != 0;
        }

        /// <summary>The priority of the highest dot in a cell, or <see cref="int.MinValue" /> when it has none.</summary>
        /// <param name="column">Cell column.</param>
        /// <param name="row">Cell row.</param>
        /// <returns>The priority.</returns>
        internal int PriorityAt(int column, int row)
        {
            if ((uint) column >= (uint) Columns || (uint) row >= (uint) Rows)
                return int.MinValue;

            return _priority[row * Columns + column];
        }

        /// <summary>The braille character a cell draws as, or a plain blank when it has no dots.</summary>
        /// <param name="column">Cell column.</param>
        /// <param name="row">Cell row.</param>
        /// <returns>The character.</returns>
        internal char CharAt(int column, int row)
        {
            var bits = _bits[row * Columns + column];
            return bits == 0 ? ' ' : (char) (BlankBraille + bits);
        }

        /// <summary>
        ///     Copies the canvas into a text grid, cell for cell, skipping cells with no dots so whatever the grid holds
        ///     there survives.
        /// </summary>
        /// <param name="grid">The grid to write into, at least as large as the canvas.</param>
        internal void WriteTo(TextGrid grid)
        {
            for (var row = 0; row < Rows; row++)
            for (var column = 0; column < Columns; column++)
            {
                var cell = row * Columns + column;
                if (_bits[cell] == 0)
                    continue;

                // Always the styled overload, even for an empty style: the plain one keeps whatever style the cell
                // had, so an uncoloured needle laid over a coloured caption would come out in the caption's colour.
                // An empty style does not mark the grid as coloured, so an untouched gauge still emits no escapes.
                grid.Set(column, row, (char) (BlankBraille + _bits[cell]), _styles[cell]);
            }
        }
    }
}
