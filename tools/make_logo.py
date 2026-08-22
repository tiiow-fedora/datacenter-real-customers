#!/usr/bin/env python3
"""Build a RealCustomers logo tile.

Produces a 512x512 PNG in the same style as the shipped pack: the brand mark
centred on a white rounded tile, so a logo you add sits next to the others
without looking out of place.

    pip install pillow resvg-py

    # look a brand up on Simple Icons (monochrome, brand colour applied)
    python make_logo.py --icon fastly --out 06_Fastly.png

    # or vectorlogo.zone (full colour)
    python make_logo.py --vlz fastly --out 06_Fastly.png

    # or use your own file
    python make_logo.py --file mylogo.svg --out 06_Fastly.png
    python make_logo.py --file mylogo.png --out 06_Fastly.png

Then point customers.json (or apps.json) at the filename.
"""
import argparse
import io
import json
import os
import re
import sys
import urllib.request

from PIL import Image, ImageDraw

SIZE = 512          # final tile
SUPER = 2048        # render big, downsample for clean edges
RADIUS = 76         # corner radius at SIZE
FIT = 0.66          # fraction of the tile the mark occupies (0.62 for apps)
UA = {"User-Agent": "Mozilla/5.0 (RealCustomers make_logo)"}

SI_INDEX = "https://raw.githubusercontent.com/simple-icons/simple-icons/develop/data/simple-icons.json"


def fetch(url, timeout=30):
    return urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=timeout).read()


def brand_hex(slug):
    """Simple Icons' official brand colour for a slug, or black."""
    cache = os.path.join(os.path.dirname(os.path.abspath(__file__)), ".simple-icons.json")
    try:
        if os.path.exists(cache) and os.path.getsize(cache) > 1000:
            raw = open(cache, "rb").read()
        else:
            raw = fetch(SI_INDEX, timeout=90)
            open(cache, "wb").write(raw)
        for icon in json.loads(raw.decode("utf-8")):
            s = icon.get("slug") or "".join(c for c in icon["title"].lower() if c.isalnum())
            if s == slug:
                return icon["hex"]
    except Exception as exc:
        print(f"  (could not read Simple Icons index, using black: {exc})", file=sys.stderr)
    return "000000"


def luminance(hex_colour):
    h = hex_colour.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) for i in (0, 2, 4))
    return (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255


def normalise_svg(text, hex_colour=None):
    """resvg rejects unit-bearing width/height; also darken white-on-white marks."""
    if hex_colour and luminance(hex_colour) > 0.85:
        text = text.replace(f"#{hex_colour}", "#111111").replace(f"#{hex_colour.lower()}", "#111111")

    match = re.search(r"<svg[^>]*>", text, re.S)
    if match:
        tag = match.group(0)
        viewbox = re.search(r'viewBox\s*=\s*"([^"]+)"', tag)
        if viewbox:
            nums = [float(v) for v in viewbox.group(1).replace(",", " ").split()]
            if len(nums) == 4 and nums[2] > 0 and nums[3] > 0:
                stripped = re.sub(r'\s(width|height)\s*=\s*"[^"]*"', "", tag)
                stripped = stripped[:-1].rstrip() + f' width="{nums[2]}" height="{nums[3]}">'
                text = text[:match.start()] + stripped + text[match.end():]
    return text


def rasterise(data, hex_colour=None):
    """SVG or raster bytes -> RGBA image of just the mark."""
    if b"<svg" in data[:512]:
        import resvg_py
        svg = normalise_svg(data.decode("utf-8", "replace"), hex_colour)
        png = resvg_py.svg_to_bytes(
            svg_string=svg, width=SUPER,
            shape_rendering="geometric_precision",
            text_rendering="geometric_precision")
        return Image.open(io.BytesIO(bytes(png))).convert("RGBA")
    return Image.open(io.BytesIO(data)).convert("RGBA")


def tile(mark, fit=FIT):
    canvas = Image.new("RGBA", (SUPER, SUPER), (0, 0, 0, 0))
    ImageDraw.Draw(canvas).rounded_rectangle(
        [0, 0, SUPER - 1, SUPER - 1],
        radius=RADIUS * SUPER // SIZE, fill=(255, 255, 255, 255))

    box = mark.getbbox()
    if box:
        mark = mark.crop(box)

    target = int(SUPER * fit)
    scale = min(target / mark.width, target / mark.height)
    mark = mark.resize((max(1, int(mark.width * scale)),
                        max(1, int(mark.height * scale))), Image.LANCZOS)
    canvas.alpha_composite(mark, ((SUPER - mark.width) // 2, (SUPER - mark.height) // 2))
    return canvas.resize((SIZE, SIZE), Image.LANCZOS)


def main():
    ap = argparse.ArgumentParser(description="Build a RealCustomers logo tile.")
    src = ap.add_mutually_exclusive_group(required=True)
    src.add_argument("--icon", help="Simple Icons slug, e.g. fastly")
    src.add_argument("--vlz", help="vectorlogo.zone slug, e.g. fastly")
    src.add_argument("--file", help="local .svg / .png / .jpg")
    ap.add_argument("--out", required=True, help="output PNG path")
    ap.add_argument("--fit", type=float, default=FIT,
                    help=f"mark size as a fraction of the tile (default {FIT}; apps use 0.62)")
    ap.add_argument("--color", help="override the brand colour, RRGGBB (Simple Icons only)")
    args = ap.parse_args()

    hex_colour = None
    if args.icon:
        hex_colour = (args.color or brand_hex(args.icon)).lstrip("#")
        try:
            data = fetch(f"https://cdn.simpleicons.org/{args.icon}/{hex_colour}")
        except Exception:
            sys.exit(f"Simple Icons has no '{args.icon}'. Try --vlz or --file.")
        if b"<svg" not in data[:512]:
            sys.exit(f"Simple Icons has no '{args.icon}'. Try --vlz or --file.")
    elif args.vlz:
        try:
            data = fetch(f"https://www.vectorlogo.zone/logos/{args.vlz}/{args.vlz}-icon.svg")
        except Exception:
            sys.exit(f"vectorlogo.zone has no '{args.vlz}'. Try --icon or --file.")
    else:
        if not os.path.exists(args.file):
            sys.exit(f"no such file: {args.file}")
        data = open(args.file, "rb").read()

    img = tile(rasterise(data, hex_colour), args.fit)
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or ".", exist_ok=True)
    img.save(args.out)
    print(f"wrote {args.out}  ({SIZE}x{SIZE})")
    print("Now point customers.json / apps.json at this filename and restart the game.")


if __name__ == "__main__":
    main()
