// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System;

namespace WolfCurses.Graphics.Decoding
{
    /// <summary>
    ///     One frame of an animated WebP: the whole canvas as it stands at that moment, and how long it stands there.
    ///     <para>
    ///         Like <see cref="GifFrame" />, <see cref="Image" /> is the entire canvas, already composited, <b>not</b> the
    ///         rectangle the file stored for this frame. A WebP animation stores each frame as a rectangle somewhere on
    ///         the canvas, to be blended over or to replace what is there, with the previous frame's rectangle possibly
    ///         cleared first, so the stored rectangles on their own are not pictures anyone would want to show.
    ///     </para>
    /// </summary>
    /// <seealso cref="WebpDecoder.DecodeFrames(System.IO.Stream)" />
    public sealed class WebpFrame
    {
        /// <summary>Initializes a new instance of the <see cref="WebpFrame" /> class.</summary>
        /// <param name="image">The composited canvas for this frame.</param>
        /// <param name="delay">How long this frame is shown before the next one replaces it.</param>
        public WebpFrame(PixelBuffer image, TimeSpan delay)
        {
            Image = image ?? throw new ArgumentNullException(nameof(image));
            Delay = delay;
        }

        /// <summary>The whole canvas as it appears while this frame is showing.</summary>
        public PixelBuffer Image { get; }

        /// <summary>
        ///     How long this frame is shown before the next replaces it, exactly as the file states it, in milliseconds.
        ///     Reported rather than corrected, for the same reason as <see cref="GifFrame.Delay" />: a frame stating 0 is
        ///     a display decision for the player, not the decoder. A still image is one frame with a delay of zero.
        /// </summary>
        public TimeSpan Delay { get; }
    }
}
