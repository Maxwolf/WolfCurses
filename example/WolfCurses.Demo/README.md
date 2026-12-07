# WolfCurses.Demo

A guided walk through the parts of [WolfCurses](../../README.md) a program is built out of: menus, forms and dialogs, a custom module, the whole graphics stack, the progress and graph widgets, and colour.

The editor-shaped half of the library is here too - the menu bar, the keypad, the calendar grid, the table viewport and its scroll bar, the document types - each on a screen of its own. The office suite next door shows the same controls doing a job.

```cmd
dotnet run --project example/WolfCurses.Demo
```

This is an interactive terminal UI, so run it from a real terminal window rather than by double-clicking, and give the window some room. It cannot be smoke-run with output redirected.

**ESC backs out of any demo** to the main menu.

## On startup

The WolfCurses wordmark in ASCII art, with a rainbow sliding through it. There is no image file behind it: each cell takes a sample from `ColorRamp.Rainbow` where the position depends on column, row and elapsed time, so a gradient that slides is just arithmetic. Nothing was added to the library for it.

![The WolfCurses wordmark in ASCII art with a rainbow gradient running through the letters](../../docs/demo-splash.png)

It is also the smallest demonstration of how colour degrades. The styles are left on `Auto`, so `NO_COLOR` or the **Force render type** screen reach it, and at no colour the escapes vanish and the output is byte-identical to the plain art.

## Images

| Menu item | What it shows |
| --- | --- |
| **Slideshow** | The `media/` photographs, one per tick |
| **Compositing** | A transparent penguin alpha-composited over those same photographs |
| **Open an image file** | The file browser, then the picture, or why this console cannot carry one |
| **Show animated GIF or WebP** | An animated GIF playing on loop, with a scrub bar; SPACE pauses, LEFT/RIGHT step a frame, F switches to the same animation as WebP |
| **Image error handling** | Broken paths and truncated files becoming the magenta-and-black checkerboard |
| **Force render type** | Overrides the whole graphics stack, then snaps back to the menu |

![A transparent penguin alpha-composited over one of the sample pictures, both drawn in the terminal](../../docs/demo-compositing.png)

![An animated GIF playing on loop, with a progress bar filling while frames are pre-rendered](../../docs/demo-animated-gif.gif)

**Show animated GIF or WebP** is the test rig for animated decoding. The library's own decoder walks all 91 frames, a `ProgressBar` fills while they are pre-rendered, and then playback is an array lookup at 0.00 ms/frame. The pre-render is spread across the tick loop a slice at a time rather than blocking, which is why the bar moves at all.

It is also the only place you can watch a `PlaybackClock` and a `Timeline` without ffmpeg installed. Playback is a *position* rather than a pace, so a host that falls behind skips frames instead of slowing the animation down, and the 2.7-second loop takes 2.7 seconds anywhere. SPACE pauses, LEFT and RIGHT step a frame at a time and hold there, HOME rewinds, F plays the same 91 frames from `media/animated.webp` through the WebP decoder instead. Stepping is what a rig for a file whose 83 of 91 frames are stored as a moved rectangle is actually for.

**Force render type** is worth finding. It offers kitty, sixel, half blocks at true colour, 256 colours or grayscale, colourless ASCII, and *Auto* to hand it back to the startup probe. The choice is global, so whichever demo you open next is drawn that way. The colour modes reach further than the pictures do: widgets and styled prose resolve through the same setting, so forcing grayscale greys the graphs and the pride flags too. Forcing a protocol your terminal does not speak is instructive rather than harmful, since you get exactly the screenful of escape-sequence garbage that automatic detection exists to avoid.

## Sprites

![The DVD logo bouncing over a photograph, with a live fps readout](../../docs/demo-sprite-basic.gif)

**Sprite Test (Basic)** is the DVD screensaver bounce over a photograph, with a live fps and ms/frame readout.

![Five animated GIF sprites at random sizes flying over a photograph, blending and bouncing](../../docs/demo-sprite-advanced.gif)

**Sprite Test (Advanced)** tests four things at once: sprite-over-sprite alpha blending, live scene mutation, random scaling, and animation. Five animated GIFs spawn at random sizes and bounce, one is removed every two seconds, the scene empties completely, then it refills with new ones. Animation needs nothing from the library, since `Sprite.Image` is settable and each sprite runs its own clock.

**Sprite Test (Collision)** lets you walk one penguin into another with the arrow keys, or pick either one up and drag it with the mouse. It is the worked example for the trap in collision detection: touching stays true for hundreds of frames, so you act on the *transition*, not the state. It also shows modal pause for free, since the message box takes focus and only the focused window ticks. The drag is the demo's worked example of mouse motion and release: a press takes hold, moves carrying the button move it, and a release puts it down. Dragging needs half blocks, since a sixel or kitty picture has no measurable rectangle to hit-test, and the status line says which you have got.

All three read fps and ms/frame, which measure different things on purpose. ms/frame is what the work costs, and it moves when you change the canvas size. fps is how often it happened, gated by the frame budget and the host loop.

**TAB flips the renderer live** in every moving demo, and the same switch bills two completely different ways. In a sprite test it changes the cost of every future frame. In the animated GIF it has to re-decode and re-render all 91 frames before anything moves again.

## Widgets and colour

![A progress bar, marquee, sparkline, bar chart and scrolling line graph animating together](../../docs/demo-progress-graphs.gif)

**Progress bars & graphs** animates `ProgressBar`, `MarqueeBar`, `Sparkline`, `BarChart` and `LineGraph` together off the simulation tick. Every one of them is just a string returned from the form's render.

**Gauge cluster** is a car's dashboard on a looping drive: shift lights, a tachometer that saws up to the red line at every gear change, a speedometer, a boost ring, and temperature and fuel gauges, every needle damped so it swings rather than jumps. It opens drawn with whatever the terminal draws pictures with (sixel or kitty where it has them, half blocks otherwise), and TAB steps through the two ways each gauge can draw itself (that anti-aliased picture, the same picture in half blocks, then braille text). The gauge objects are the same in all three.

**Gauge gallery** is the catalogue to the cluster's showpiece: every gauge type in the variations that make it a different instrument, a page per family, LEFT and RIGHT to turn the page and TAB for the same three views, opening on the same one.

- **Dials:** a 270 degree car dial with amber and red zones and a bezel, a vintage cream-faced panel meter on a 100 degree sweep, a 240 degree dial whose needle warms through a ramp as it climbs, and a full-turn gauge that runs negative.
- **Arcs:** a ring graded along its length (`Spread`), one that changes colour as a whole with the reading (`Level`), a square-ended donut, and a half-moon coloured by its zones.
- **Linear:** an upright thermometer column, an upright pointer gauge with low, normal and high bands, and a horizontal fuel strip and trim pointer.
- **LED:** a stereo VU meter with `PeakHold` peak lamps, a twelve-band spectrum analyser built from vertical `LedGauge`s, and a shift light.

Nothing on these pages is a special case: each instrument is one of the four gauge classes with different settings.

**Pride flags** is the proof that widget colour is general rather than a special case. LEFT and RIGHT walk seventeen flags, and each one is an ordinary `BarChart` with empty labels, no separator, values hidden and all values equal, which leaves nothing on a row but a full-width bar. Give it the flag's stepped ramp in `Spread` mode and you have stripes. Nothing flag-specific was added to the library.

![The six-stripe rainbow flag drawn as a bar chart inside a titled box, with its provenance printed underneath](../../docs/demo-pride-flags.png)

## Controls

### Menu bar

![A pull-down menu open over a small styled document, with shortcuts down the right of the panel and the access letters underlined in the bar](../../docs/demo-menu-bar.png)

Six pull-down menus over a document they change. F10 opens it; ALT plus an underlined letter often does not, which is why F10 is the one that is always advertised.

### Keypad

![A grid of labelled keys, two of them spanning two columns and greyed out, and one lit under the pointer](../../docs/demo-keypad.png)

A stamp pad of clickable keys: spans, hover, keys that go dead, and the wheel to resize them. The key a press lands on cannot be a different key from the one drawn there, because one piece of arithmetic does both.

### Calendar

![One month as a six-week grid with the weekends marked, today boxed, and a readout of the cursor and what the grid was asked](../../docs/demo-calendar.png)

Arrows and PGUP/PGDN move, a click picks a day. Six week rows always, so the grid never changes height as you page.

### Record table

![A table of ships in a scrolling viewport with a scroll bar beside it, the selected row highlighted, and that row's fields laid out as a card underneath](../../docs/demo-record-table.png)

A CSV read through named columns into a table viewport, a scroll bar and a record card. One row in the file deliberately stops short, and asking it for a field it never reached answers empty rather than throwing.

### Text editor

![A document with a caret, a table lined up on tab stops, and a form feed drawn as a visible glyph, with the caret position and word count below](../../docs/demo-text-editor.png)

The document types: caret, tab stops, control characters drawn as pictures, find. **The only screen that sets `IForm.EditsText`**, which is what lets ENTER and BACKSPACE reach a form at all. ENTER splits a line here, so ESC is the way out.

### Mouse events

![A live log of mouse events: a wheel notch, a release and two moves carrying the button, each with its kind, cell, modifiers and wheel travel](../../docs/demo-mouse-events.png)

Press, move, release and wheel as they arrive, with the buttons held and the modifiers.

## Dialogs and prompts

The rest of the menu covers the interaction pieces: a text prompt, a yes/no question, a custom input prompt, single and multi-select pickers, a message box, a validated text input, a masked password field, and the file and folder browsers.

![A single-choice list inside a titled box, with the arrow-key highlight on the third entry](../../docs/demo-select-list.png)

![A multiple-choice list of pizza toppings with two ticked and the arrow-key highlight on a third](../../docs/demo-multi-select.png)

![A yes/no/cancel message box with the buttons drawn in a row and the first one highlighted](../../docs/demo-message-box.png)

![A text input prompt showing its default value, ready to be accepted with ENTER or typed over](../../docs/demo-text-input.png)

![The file browser listing the images folder, with the arrow-key highlight on the first entry and the letter commands underneath](../../docs/demo-file-dialog.png)

## Notes

The project copies the repository's shared `media/` images next to the executable into an `images/` folder. The glob is per extension, so a new image format needs a line in the csproj or the demos will never see it.

`media/` is a fixture drawer rather than a gallery. The slideshows show only the numbered photographs, and every other demo names the one file it wants, so dropping a new asset in does not add it to the slideshows. That is deliberate: the GIFs would show up as motionless first frames.

`Graphics/StbImageDecoder.cs` is a complete worked example of the thirty-line adapter the `IImageDecoder` seam takes, but it is **not installed**. `Program.Main` has the one line that would install it, commented out, so this app runs on the library's built-in decoders and proves they handle real photographs.
