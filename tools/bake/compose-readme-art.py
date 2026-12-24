"""Compose the README building image from the cut-outs baked by tools/bake/BakeReadmeArt.tscn.

    godot --path . res://tools/bake/BakeReadmeArt.tscn -- --out=<cut-out folder>
    python tools/bake/compose-readme-art.py <cut-out folder> docs/images/store

Writes commander-buildings.png (HQ, hangar, workshop) on the HUD's cast-iron and brass colours
(docs/hud-style.md). Needs Pillow.
"""

import os
import sys

from PIL import Image, ImageDraw, ImageFilter

CAST_IRON = (25, 27, 27)
METAL = (41, 43, 41)
WORN_BRASS = (128, 103, 70)
SKY_GOLD = (201, 158, 92)


def cut(path):
    image = Image.open(path).convert("RGBA")
    return image.crop(image.getchannel("A").getbbox())


def fade_top(image, share=.18):
    """Smoke can rise past the baked frame; fade it out instead of a hard edge."""
    alpha = image.getchannel("A")
    rows = int(image.height * share)
    ramp = Image.linear_gradient("L").resize((image.width, rows))
    top = Image.composite(alpha.crop((0, 0, image.width, rows)), Image.new("L", (image.width, rows), 0), ramp)
    alpha.paste(top, (0, 0))
    image.putalpha(alpha)
    return image


def fit(image, width, height):
    scale = min(width / image.width, height / image.height)
    return image.resize((round(image.width * scale), round(image.height * scale)), Image.Resampling.LANCZOS)


def gradient(size, top, bottom):
    strip = Image.new("RGB", (1, size[1]))
    for y in range(size[1]):
        t = y / max(1, size[1] - 1)
        strip.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    return strip.resize(size)


def glow(base, centre, radius, colour, strength):
    layer = Image.new("L", base.size, 0)
    ImageDraw.Draw(layer).ellipse([centre[0] - radius[0], centre[1] - radius[1], centre[0] + radius[0], centre[1] + radius[1]],
                                  fill=strength)
    layer = layer.filter(ImageFilter.GaussianBlur(min(radius) * .55))
    base.paste(Image.new("RGB", base.size, colour), (0, 0), layer)


def ground_shadow(base, centre, width):
    layer = Image.new("L", base.size, 0)
    ImageDraw.Draw(layer).ellipse([centre[0] - width / 2, centre[1] - width * .09, centre[0] + width / 2, centre[1] + width * .09],
                                  fill=120)
    base.paste(Image.new("RGB", base.size, (8, 8, 8)), (0, 0), layer.filter(ImageFilter.GaussianBlur(width * .05)))


def panels(cutouts, size, out_path, fill=.86, foot=.9):
    width, height = size
    gap = 8
    panel = (width - gap * (len(cutouts) - 1)) // len(cutouts)
    sheet = Image.new("RGB", size, CAST_IRON)
    for i, image in enumerate(cutouts):
        x0 = i * (panel + gap)
        back = gradient((panel, height), (92, 78, 56), METAL)
        glow(back, (panel // 2, int(height * .38)), (panel * .55, height * .4), SKY_GOLD, 70)
        model = fit(image, panel * fill, height * fill)
        bottom = int(height * foot)
        ground_shadow(back, (panel // 2, bottom - 6), model.width * .8)
        back.paste(model, ((panel - model.width) // 2, bottom - model.height), model)
        ImageDraw.Draw(back).rectangle([0, 0, panel - 1, height - 1], outline=WORN_BRASS, width=2)
        sheet.paste(back, (x0, 0))
    sheet.save(out_path, optimize=True)


def main():
    source, target = sys.argv[1], sys.argv[2]
    buildings = {name: cut(os.path.join(source, f"building-{name}.png")) for name in ("hq", "hangar", "workshop")}
    panels([fade_top(buildings["hq"]), fade_top(buildings["hangar"]), fade_top(buildings["workshop"])], (1416, 680),
           os.path.join(target, "commander-buildings.png"), fill=.8, foot=.88)


if __name__ == "__main__":
    main()
