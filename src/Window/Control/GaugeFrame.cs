// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using WolfCurses.Graphics;

namespace WolfCurses.Window.Control
{
    /// <summary>
    ///     Lets a straight gauge be drawn once, in its own coordinates, and come out either upright or lying down.
    ///     <para>
    ///         <b>Along</b> runs the length of the scale, from the minimum end to the maximum end: bottom to top when
    ///         vertical, left to right when horizontal. <b>Across</b> runs from the caption side of the scale to the
    ///         far side: left to right when vertical, bottom to top when horizontal. A quarter turn maps rectangles to
    ///         rectangles, so every shape a straight gauge uses survives the mapping unchanged.
    ///     </para>
    /// </summary>
    internal readonly struct GaugeFrame
    {
        /// <summary>Initializes a new instance of the <see cref="GaugeFrame" /> struct.</summary>
        /// <param name="orientation">Which way the scale runs.</param>
        /// <param name="width">Picture width in pixels.</param>
        /// <param name="height">Picture height in pixels.</param>
        internal GaugeFrame(GaugeOrientationEnum orientation, int width, int height)
        {
            Vertical = orientation == GaugeOrientationEnum.Vertical;
            Width = width;
            Height = height;
        }

        /// <summary>Whether the scale runs bottom to top.</summary>
        internal bool Vertical { get; }

        /// <summary>Picture width in pixels.</summary>
        internal int Width { get; }

        /// <summary>Picture height in pixels.</summary>
        internal int Height { get; }

        /// <summary>The picture's extent along the scale.</summary>
        internal double AlongLength => Vertical ? Height : Width;

        /// <summary>The picture's extent across the scale.</summary>
        internal double AcrossLength => Vertical ? Width : Height;

        /// <summary>Maps a point in gauge coordinates to picture coordinates.</summary>
        /// <param name="along">Distance along the scale from the minimum end.</param>
        /// <param name="across">Distance across from the caption side.</param>
        /// <returns>The pixel coordinates.</returns>
        internal (double X, double Y) ToPixel(double along, double across)
        {
            return Vertical ? (across, Height - along) : (along, Height - across);
        }

        /// <summary>Draws a rounded rectangle given in gauge coordinates.</summary>
        internal void Rect(PixelBuffer buffer, double along0, double along1, double across0, double across1,
            double cornerRadius, Rgba32 color)
        {
            var (x0, y0) = ToPixel(along0, across0);
            var (x1, y1) = ToPixel(along1, across1);
            var left = x0 < x1 ? x0 : x1;
            var top = y0 < y1 ? y0 : y1;
            GaugeRaster.RoundRect(buffer, left, top, System.Math.Abs(x1 - x0), System.Math.Abs(y1 - y0), cornerRadius,
                color);
        }

        /// <summary>Draws a disc centred on a point given in gauge coordinates.</summary>
        internal void Disc(PixelBuffer buffer, double along, double across, double radius, Rgba32 color)
        {
            var (x, y) = ToPixel(along, across);
            GaugeRaster.Disc(buffer, x, y, radius, color);
        }

        /// <summary>Draws a triangle given in gauge coordinates.</summary>
        internal void Triangle(PixelBuffer buffer, double a0, double c0, double a1, double c1, double a2, double c2,
            Rgba32 color)
        {
            var (x0, y0) = ToPixel(a0, c0);
            var (x1, y1) = ToPixel(a1, c1);
            var (x2, y2) = ToPixel(a2, c2);
            GaugeRaster.Triangle(buffer, x0, y0, x1, y1, x2, y2, color);
        }
    }
}
