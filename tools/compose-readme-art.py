"""Compose the README store images from the cut-outs baked by tools/BakeReadmeArt.tscn.

    godot --path . res://tools/BakeReadmeArt.tscn -- --out=<cut-out folder>
    python tools/compose-readme-art.py <cut-out folder> docs/images/store

Writes header.png (title and the commander's heavies), commander-buildings.png (HQ, hangar,
workshop) and mercenary-heroes.png (the four heroes) on the HUD's cast-iron and brass colours
(docs/hud-style.md). The title uses Caladea Bold when the system has it. Needs Pillow.
"""

import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

CAST_IRON = (25, 27, 27)
METAL = (41, 43, 41)
WORN_BRASS = (128, 103, 70)
ACCENT_BRASS = (209, 170, 104)
ACTIVE = (230, 188, 112)
SKY_GOLD = (201, 158, 92)

FONTS = ["/usr/share/fonts/truetype/crosextra/Caladea-Bold.ttf", "C:/Windows/Fonts/georgiab.ttf",
         "/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf"]


def font(size):
    for path in FONTS:
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default(size)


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


def header(heavies, out_path):
    width, height = 1280, 420
    base = Image.new("RGB", (width, height), CAST_IRON)
    sky = gradient((width, height), (58, 47, 34), CAST_IRON)
    mask = Image.linear_gradient("L").rotate(90).resize((width, height))  # bright on the right
    base.paste(sky, (0, 0), mask)
    glow(base, (950, 190), (380, 200), SKY_GOLD, 120)
    glow(base, (950, 330), (340, 60), ACTIVE, 40)
    model = fit(heavies, 620, 330)
    ground_shadow(base, (925, 388), model.width * .9)
    base.paste(model, (925 - model.width // 2, 392 - model.height), model)

    embers = random.Random(7)
    draw = ImageDraw.Draw(base)
    for _ in range(70):
        x, y = embers.randrange(width), embers.randrange(height)
        r = embers.choice((1, 1, 1, 2, 2, 3))
        draw.ellipse([x - r, y - r, x + r, y + r], fill=embers.choice((ACTIVE, ACCENT_BRASS, (240, 150, 70))))

    title, size = "BURN QUARTER", font(70)
    spacing = 5
    widths = [draw.textlength(ch, font=size) for ch in title]
    text_width = sum(widths) + spacing * (len(title) - 1)
    left, top = 60, 150
    text = Image.new("L", (width, height), 0)
    text_draw = ImageDraw.Draw(text)
    x = left
    for ch, w in zip(title, widths):
        text_draw.text((x, top), ch, font=size, fill=255)
        x += w + spacing
    shadow = text.filter(ImageFilter.GaussianBlur(6))
    base.paste(Image.new("RGB", base.size, (0, 0, 0)), (6, 8), shadow.point(lambda v: v * .8))
    base.paste(gradient((width, height), (246, 222, 166), (150, 104, 48)).crop((0, 0, width, height)), (0, 0), text)
    line_y = top + 96
    draw.line([left, line_y, left + text_width, line_y], fill=ACCENT_BRASS, width=2)
    draw.ellipse([left + text_width - 5, line_y - 5, left + text_width + 5, line_y + 5], fill=ACTIVE)
    draw.text((left, line_y + 18), "RTS × MOBA  ·  4 vs 4", font=font(24), fill=(214, 209, 196))
    base.save(out_path, optimize=True)


def main():
    source, target = sys.argv[1], sys.argv[2]
    header(cut(os.path.join(source, "heavies.png")), os.path.join(target, "header.png"))
    buildings = {name: cut(os.path.join(source, f"building-{name}.png")) for name in ("hq", "hangar", "workshop")}
    panels([fade_top(buildings["hq"]), buildings["hangar"], fade_top(buildings["workshop"])], (1416, 680),
           os.path.join(target, "commander-buildings.png"), fill=.8, foot=.88)
    panels([cut(os.path.join(source, f"hero-{name}.png")) for name in ("wolf", "golem", "marshal", "hunter")], (1370, 570),
           os.path.join(target, "mercenary-heroes.png"), fill=.84, foot=.93)


if __name__ == "__main__":
    main()
