# media

Shared pictures for the demo app, the README and the image tests. The demo copies everything here next to its executable, into an `images/` folder; the slideshows take the files named `image_*`, and every other demo asks for one file by name.

## WebP samples

Three files show the built-in WebP decoder at work. Two are from Google's [WebP gallery](https://developers.google.com/speed/webp/gallery2), which marks both "This file is in the public domain". They are credited anyway, because where a picture came from is worth being able to look up. The third is made here from a file already in this folder.

| File | What it is | Provenance |
|---|---|---|
| `image_005.webp` | "Yellow Rose", lossless WebP, 400x301 | By Jon Sullivan, public domain. Downloaded unchanged from `https://www.gstatic.com/webp/gallery3/1_webp_ll.webp`. |
| `image_006.webp` | "baby tux for my user page", lossy WebP with alpha, 386x395 | By Fizyplankton, public domain. Downloaded unchanged from `https://www.gstatic.com/webp/gallery3/2_webp_a.webp`. |
| `animated.webp` | All 91 frames of `animated.gif`, re-encoded as an animated lossy WebP at the same 30 ms a frame | Made from `animated.gif` with Pillow 11.3 (libwebp 1.5): `quality=80, method=6, minimize_size=True`. The animation demo's F key switches between the two. |

The same gallery offers other samples that are deliberately not here. Two photographs on the [first gallery page](https://developers.google.com/speed/webp/gallery1) are "reproduced with permission of the author", which grants nothing to anyone else. A third is CC BY-SA 3.0, which would bring its own terms into an MIT repository. The animated sample has no stated source or licence.
