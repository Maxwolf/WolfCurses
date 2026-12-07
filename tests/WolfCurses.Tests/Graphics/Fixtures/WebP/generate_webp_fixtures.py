"""
Regenerates the WebP decoder's test fixtures and the libwebp reference answers they are checked against.

    python generate_webp_fixtures.py [--no-ffmpeg] [--goldens]

Needs Pillow, whose WebP support is libwebp itself: Pillow encodes the ordinary fixtures and decodes every reference
answer through libwebp's WebPAnimDecoder, the same compositing a browser-grade player does. ffmpeg on the PATH (with
libwebp and libvpx) adds the cases Pillow cannot reach: libwebp's presets (non-zero loop-filter sharpness) and VP8
keyframes from libvpx, the only encoder of the two that writes several DCT partitions, every sharpness, the simple
filter on request and loop-filter deltas. A libvpx keyframe is a valid lossy WebP once it is wrapped in a RIFF header.

Some containers no encoder will write on request are assembled here chunk by chunk: alpha stored raw or through each of
the three prediction filters, and an animation with hand-placed frames, explicit dispose and blend choices, and a zero
delay. The assembling only has to produce a legal file; what that file means is decided by libwebp when it decodes the
reference, never by this script.

What comes out, beside this script:
  *.webp           the fixtures
  manifest.json    for every fixture, and for the repository's own media/*.webp: its size, its frames' durations (read
                   from the container) and the SHA-256 of the RGBA bytes libwebp decodes each frame to
  golden/*.png     only with --goldens, and not committed: the same RGBA as a PNG for each small still. The tests
                   use one when it is there to say where a mismatch is rather than only that there is one.

The manifest is the oracle and it is exact: lossless, lossy and alpha alike either reproduce libwebp byte for byte or
are wrong. Lossy can be exact because the decoder reproduces libwebp's chroma upsampler and YUV->RGB fixed point.
"""

import hashlib
import json
import os
import random
import shutil
import struct
import subprocess
import sys
import tempfile

import PIL
from PIL import Image, features

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", ".."))
MEDIA = os.path.join(REPO, "media")
GOLDEN = os.path.join(HERE, "golden")
GOLDEN_MAX_PIXELS = 20_000

SIZES = [(1, 1), (15, 17), (33, 65), (100, 75)]


# --- Source pictures ---------------------------------------------------------------------------------------------

def synthetic(width, height, seed, alpha=False):
    """Smooth gradients, hard edges and noise, so every predictor, transform and filter has something to do."""
    rng = random.Random(seed)
    im = Image.new("RGBA", (width, height))
    px = im.load()
    for y in range(height):
        for x in range(width):
            r = (x * 255) // max(1, width - 1)
            g = (y * 255) // max(1, height - 1)
            b = 255 if (x // 8 + y // 8) % 2 else 40
            if (x * 7 + y * 3) % 23 < 4:
                r, g, b = rng.randrange(256), rng.randrange(256), rng.randrange(256)
            a = 255
            if alpha:
                a = (x * 255) // max(1, width - 1) if y % 16 < 12 else (0 if x % 5 else 255)
            px[x, y] = (r, g, b, a)
    return im if alpha else im.convert("RGB")


def palette_image(width, height, colors, seed):
    rng = random.Random(seed)
    table = [(rng.randrange(256), rng.randrange(256), rng.randrange(256)) for _ in range(colors)]
    im = Image.new("RGB", (width, height))
    px = im.load()
    for y in range(height):
        for x in range(width):
            px[x, y] = table[((x // 3) + (y // 2) * 5 + rng.randrange(2)) % colors]
    return im


def media(name, mode, scale=None):
    im = Image.open(os.path.join(MEDIA, name)).convert(mode)
    if scale:
        im = im.resize(scale, Image.LANCZOS)
    return im


def gif_frames(name, scale=None):
    im = Image.open(os.path.join(MEDIA, name))
    frames, durations = [], []
    for i in range(im.n_frames):
        im.seek(i)
        frame = im.convert("RGBA")
        frames.append(frame.resize(scale, Image.LANCZOS) if scale else frame)
        durations.append(im.info.get("duration", 100))
    return frames, durations


# --- RIFF ----------------------------------------------------------------------------------------------------------

def chunk(fourcc, payload):
    return fourcc + struct.pack("<I", len(payload)) + payload + (b"\0" if len(payload) & 1 else b"")


def riff(*chunks):
    body = b"WEBP" + b"".join(chunks)
    return b"RIFF" + struct.pack("<I", len(body)) + body


def chunks_of(data, start=12, end=None):
    end = len(data) if end is None else end
    out = []
    while start + 8 <= end:
        fourcc = data[start:start + 4]
        size = struct.unpack_from("<I", data, start + 4)[0]
        out.append((fourcc, data[start + 8:start + 8 + size]))
        start += 8 + size + (size & 1)
    return out


def le24(value):
    return struct.pack("<I", value)[:3]


def vp8x(width, height, alpha=False, animation=False):
    flags = (0x10 if alpha else 0) | (0x02 if animation else 0)
    return chunk(b"VP8X", bytes([flags, 0, 0, 0]) + le24(width - 1) + le24(height - 1))


def encode(image, **options):
    """A picture as Pillow (libwebp) writes it, returned as bytes."""
    path = os.path.join(WORK, "encode.webp")
    image.save(path, "WEBP", **options)
    with open(path, "rb") as f:
        return f.read()


def image_chunks(data):
    """The ALPH/VP8/VP8L chunks of a still, ready to drop into an ANMF or a hand-built VP8X file."""
    return b"".join(chunk(c, p) for c, p in chunks_of(data) if c in (b"ALPH", b"VP8 ", b"VP8L"))


def durations_of(data):
    frames = [p for c, p in chunks_of(data) if c == b"ANMF"]
    if not frames:
        return [0]
    return [int.from_bytes(p[12:15], "little") for p in frames]


# --- Hand-built alpha ----------------------------------------------------------------------------------------------

def filter_alpha(alpha, width, height, method):
    """The forward of the ALPH prediction filters (WebP container spec): residual = value - predictor, mod 256."""
    if method == 0:
        return bytes(alpha)
    out = bytearray(len(alpha))
    for y in range(height):
        for x in range(width):
            i = y * width + x
            left = alpha[i - 1] if x > 0 else None
            up = alpha[i - width] if y > 0 else None
            if x == 0 and y == 0:
                pred = 0
            elif y == 0:
                pred = left
            elif x == 0:
                pred = up
            elif method == 1:
                pred = left
            elif method == 2:
                pred = up
            else:
                pred = max(0, min(255, left + up - alpha[i - width - 1]))
            out[i] = (alpha[i] - pred) & 0xFF
    return bytes(out)


def alpha_still(image, compression, method, quality=70):
    """A lossy picture whose ALPH chunk is stored raw (compression 0) or as a VP8L green plane (1), through filter
    `method` (0 none, 1 horizontal, 2 vertical, 3 gradient)."""
    width, height = image.size
    vp8 = next(p for c, p in chunks_of(encode(image.convert("RGB"), quality=quality)) if c == b"VP8 ")
    residual = filter_alpha(image.getchannel("A").tobytes(), width, height, method)
    if compression == 0:
        payload = residual
    else:
        plane = Image.merge("RGB", (Image.new("L", (width, height)), Image.frombytes("L", (width, height), residual),
                                    Image.new("L", (width, height))))
        vp8l = next(p for c, p in chunks_of(encode(plane, lossless=True, quality=100, method=6)) if c == b"VP8L")
        payload = vp8l[5:]  # an alpha stream is a VP8L stream without the signature and size header
    header = bytes([compression | (method << 2)])
    return riff(vp8x(width, height, alpha=True), chunk(b"ALPH", header + payload), chunk(b"VP8 ", vp8))


# --- Hand-built animation ------------------------------------------------------------------------------------------

def anmf(x, y, frame_data, size, duration, blend, dispose):
    flags = (0 if blend else 0x02) | (0x01 if dispose else 0)
    header = le24(x // 2) + le24(y // 2) + le24(size[0] - 1) + le24(size[1] - 1) + le24(duration) + bytes([flags])
    return chunk(b"ANMF", header + frame_data)


def handmade_animation():
    """Frames at chosen offsets with every dispose/blend pairing, a zero delay, and a full-canvas dispose that makes
    the next frame a key frame. The ANIM background colour is opaque red, which a player must ignore."""
    width, height = 64, 48
    big = image_chunks(encode(synthetic(64, 48, 1), quality=80))
    small_lossless = image_chunks(encode(synthetic(20, 20, 2, alpha=True), lossless=True))
    small_lossy = image_chunks(encode(synthetic(30, 18, 3, alpha=True), quality=60))
    full_alpha = image_chunks(encode(synthetic(64, 48, 4, alpha=True), lossless=True, exact=True))
    frames = [
        anmf(0, 0, big, (64, 48), 120, blend=False, dispose=False),
        anmf(10, 6, small_lossless, (20, 20), 80, blend=True, dispose=True),
        anmf(30, 28, small_lossy, (30, 18), 40, blend=False, dispose=False),
        anmf(2, 2, small_lossless, (20, 20), 200, blend=True, dispose=True),
        anmf(0, 30, small_lossy, (30, 18), 0, blend=True, dispose=False),
        anmf(0, 0, full_alpha, (64, 48), 60, blend=True, dispose=True),
        anmf(34, 20, small_lossy, (30, 18), 90, blend=True, dispose=False),
        anmf(12, 12, small_lossless, (20, 20), 70, blend=False, dispose=True),
    ]
    anim = chunk(b"ANIM", bytes([0, 0, 255, 255]) + struct.pack("<H", 3))
    return riff(vp8x(width, height, alpha=True, animation=True), anim, *frames)


# --- ffmpeg --------------------------------------------------------------------------------------------------------

def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-v", "error", "-y", *[str(a) for a in args]], check=True)


def libvpx_keyframe(source_png, quantizer, sharpness, slices, profile):
    """One VP8 keyframe from libvpx, wrapped as a lossy WebP."""
    ivf = os.path.join(WORK, "key.ivf")
    ffmpeg("-i", source_png, "-frames:v", "1", "-pix_fmt", "yuv420p", "-c:v", "libvpx", "-b:v", "1M", "-crf", quantizer,
           "-qmin", quantizer, "-qmax", quantizer, "-sharpness", sharpness, "-slices", slices, "-profile:v", profile, "-f", "ivf", ivf)
    with open(ivf, "rb") as f:
        data = f.read()
    at = struct.unpack_from("<H", data, 6)[0]
    size = struct.unpack_from("<I", data, at)[0]
    return riff(chunk(b"VP8 ", data[at + 12:at + 12 + size]))


# --- Main ----------------------------------------------------------------------------------------------------------

WORK = None


def main():
    global WORK
    use_ffmpeg = "--no-ffmpeg" not in sys.argv[1:] and shutil.which("ffmpeg") is not None
    goldens = "--goldens" in sys.argv[1:]

    for name in os.listdir(HERE):
        if name.endswith(".webp"):
            os.remove(os.path.join(HERE, name))
    shutil.rmtree(GOLDEN, ignore_errors=True)
    if goldens:
        os.makedirs(GOLDEN)
    WORK = tempfile.mkdtemp(prefix="webpfix_")
    made = {}  # file name -> description

    def save(name, data, description):
        with open(os.path.join(HERE, name + ".webp"), "wb") as f:
            f.write(data)
        made[name] = description

    def pillow(name, image, description, **options):
        save(name, encode(image, **options), description)

    def pillow_anim(name, frames, durations, description, **options):
        path = os.path.join(HERE, name + ".webp")
        frames[0].save(path, "WEBP", save_all=True, append_images=frames[1:], duration=durations, loop=0, **options)
        made[name] = description

    # Real pictures from media/, scaled down to keep the repository small.
    photo = media("image_001.jpg", "RGB", (320, 247))
    pillow("photo_lossy", photo, "photograph, lossy q80", quality=80)
    pillow("photo_lossy_q5", photo, "photograph, lossy q5 (strong loop filter)", quality=5)
    pillow("photo_lossless", media("image_004.png", "RGB", (256, 192)), "photograph, lossless", lossless=True)
    penguin = media("transparent_test.png", "RGBA", (200, 200))
    pillow("penguin_lossless", penguin, "transparent picture, lossless", lossless=True)
    pillow("penguin_lossy_alpha", penguin, "transparent picture, lossy + lossless alpha", quality=80)
    pillow("penguin_lossy_alpha_q30", penguin, "lossy + quantized alpha (preprocessing flag)", quality=80,
           alpha_quality=30)
    pillow("dvd_lossy_alpha", media("dvd_logo.png", "RGBA", (275, 162)), "logo with alpha, lossy", quality=85)
    pillow("logo_lossless", media("logo.png", "RGBA"), "project logo, lossless", lossless=True)
    pillow("extended_xmp", synthetic(33, 65, 5), "VP8X container carrying an XMP chunk", quality=50,
           xmp=b"<x:xmpmeta xmlns:x='adobe:ns:meta/'/>")

    frames, durations = gif_frames("transparent_anim.gif")
    pillow_anim("anim_transparent_lossy", frames, durations, "transparent animation, lossy", quality=70)
    pillow_anim("anim_transparent_lossless", frames, durations, "transparent animation, lossless", lossless=True)
    pillow_anim("anim_transparent_min", frames, durations, "transparent animation, minimize_size", quality=70,
                minimize_size=True)
    frames, durations = gif_frames("cool.gif", (213, 159))
    pillow_anim("anim_cool_mixed", frames, durations, "18-frame animation, mixed lossy/lossless", allow_mixed=True)
    frames, durations = gif_frames("logo.gif", (434, 164))
    pillow_anim("anim_logo_lossless", frames, durations, "9-frame logo animation, lossless", lossless=True)
    save("anim_handmade", handmade_animation(),
         "hand-placed frames: offsets, dispose none/background, blend/no-blend, 0 ms delay, full-canvas dispose")

    # Synthesized sweep at awkward sizes.
    for w, h in SIZES:
        rgb = synthetic(w, h, w * 1000 + h)
        for q in (0, 50, 100):
            pillow(f"lossy_{w}x{h}_q{q}", rgb, f"lossy {w}x{h} q{q}", quality=q)
        pillow(f"lossless_{w}x{h}", rgb, f"lossless {w}x{h}", lossless=True)
    rgb = synthetic(100, 75, 100 * 1000 + 75)
    for method in (0, 3, 6):
        pillow(f"lossy_100x75_m{method}", rgb, f"lossy, encoder method {method}", quality=75, method=method)

    # Lossless effort: the same (method, quality) pairs cwebp's -z 0..9 presets use, which switch the transforms,
    # the colour cache and the meta prefix codes on and off.
    rgba = synthetic(100, 75, 77, alpha=True)
    for level, (method, quality) in enumerate([(0, 0), (1, 20), (2, 25), (3, 30), (3, 50), (4, 50), (4, 75),
                                               (4, 90), (5, 90), (6, 100)]):
        pillow(f"lossless_rgb_z{level}", rgb, f"lossless, effort {level}", lossless=True, method=method,
               quality=quality)
        pillow(f"lossless_rgba_z{level}", rgba, f"lossless with alpha, effort {level}", lossless=True, method=method,
               quality=quality)
    pillow("lossless_rgba_exact", rgba, "lossless, exact (keeps RGB under transparent pixels)", lossless=True,
           exact=True)
    for w, h in [(33, 65), (100, 75)]:
        for colors in (2, 3, 4, 16, 200):
            pillow(f"lossless_palette{colors}_{w}x{h}", palette_image(w, h, colors, colors * 31 + w),
                   f"lossless, {colors}-colour palette (pixel bundling)", lossless=True, quality=100, method=6)

    # Alpha: every storage method and prediction filter, built by hand, plus what the encoder picks by itself.
    for w, h in [(15, 17), (100, 75)]:
        source = synthetic(w, h, w + h * 13, alpha=True)
        for compression in (0, 1):
            for method, filter_name in enumerate(("none", "horizontal", "vertical", "gradient")):
                save(f"alpha_{w}x{h}_c{compression}_{filter_name}", alpha_still(source, compression, method),
                     f"lossy + {'raw' if compression == 0 else 'lossless'} alpha, {filter_name} filter")
        pillow(f"alpha_{w}x{h}_encoder", source, "lossy + alpha as the encoder chooses", quality=70)

    # ffmpeg: libwebp presets and libvpx keyframes.
    generator = f"Pillow {PIL.__version__} (libwebp {features.version('webp')})"
    if use_ffmpeg:
        version = subprocess.run(["ffmpeg", "-version"], capture_output=True, text=True).stdout.split(" Copyright")[0]
        generator += f"; {version}"
        for w, h in [(33, 65), (100, 75)]:
            png = os.path.join(WORK, f"src_{w}x{h}.png")
            synthetic(w, h, w * 7 + h).save(png)
            for preset in ("picture", "photo", "drawing", "icon", "text"):
                out = os.path.join(HERE, f"preset_{preset}_{w}x{h}.webp")
                ffmpeg("-i", png, "-c:v", "libwebp", "-preset", preset, "-quality", "40", out)
                made[f"preset_{preset}_{w}x{h}"] = f"libwebp preset '{preset}' (loop-filter sharpness and strength)"
            # libvpx forces sharpness to 0 on keyframes, so -sharpness would change nothing here; the presets above
            # are what reach the non-zero sharpness levels.
            save(f"vpx_{w}x{h}_normal", libvpx_keyframe(png, 40, 0, 1, 0),
                 "libvpx keyframe, normal filter, loop-filter deltas")
            for slices in (2, 4, 8):
                save(f"vpx_{w}x{h}_part{slices}", libvpx_keyframe(png, 20, 0, slices, 0),
                     f"libvpx keyframe, {slices} DCT partitions")
            for profile in (1, 2, 3):
                save(f"vpx_{w}x{h}_profile{profile}", libvpx_keyframe(png, 30, 2, 1, profile),
                     f"libvpx keyframe, profile {profile}")
            for quantizer in (0, 4, 63):
                save(f"vpx_{w}x{h}_q{quantizer}", libvpx_keyframe(png, quantizer, 0, 1, 0),
                     f"libvpx keyframe, quantizer {quantizer}")

    # The reference answers, for the fixtures and for the WebP files the demo ships.
    manifest = {"generator": generator, "files": {}}
    entries = [(os.path.join(HERE, n + ".webp"), made[n], n) for n in sorted(made)]
    entries += [(os.path.join(MEDIA, n), "demo media", None) for n in sorted(os.listdir(MEDIA)) if n.endswith(".webp")]
    for path, description, golden_name in entries:
        with open(path, "rb") as f:
            data = f.read()
        im = Image.open(path)
        frames = []
        for i in range(getattr(im, "n_frames", 1)):
            im.seek(i)
            frames.append(im.convert("RGBA").tobytes())
        times = durations_of(data)
        if len(times) != len(frames):
            raise ValueError(f"{path}: {len(frames)} frames decoded, {len(times)} in the container")
        width, height = im.size
        # Named by convention, golden/<fixture>.png, and left out of the manifest so that asking for them does not
        # change a committed file.
        if goldens and golden_name and len(frames) == 1 and width * height <= GOLDEN_MAX_PIXELS:
            Image.frombytes("RGBA", (width, height), frames[0]).save(
                os.path.join(GOLDEN, golden_name + ".png"), optimize=True)
        key = os.path.relpath(path, REPO).replace(os.sep, "/")
        manifest["files"][key] = {
            "description": description,
            "width": width,
            "height": height,
            "frames": [{"sha256": hashlib.sha256(px).hexdigest(), "duration": t} for px, t in zip(frames, times)],
        }

    with open(os.path.join(HERE, "manifest.json"), "w", newline="\n") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")

    shutil.rmtree(WORK, ignore_errors=True)
    print(f"{len(made)} fixtures, {len(manifest['files'])} manifest entries; {generator}")


if __name__ == "__main__":
    main()
