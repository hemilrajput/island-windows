"""Draws Island's icon and the pictures in its setup. Needs Python with Pillow: python assets/icon.py

An island is a dark pill on the screen's edge, and also land in the sea. The icon shows both: the pill, one light on
it, and its reflection in the water at dusk.
"""
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = Path(__file__).parent
SKY = [(0.0, (88, 80, 236)), (0.36, (176, 92, 232)), (0.56, (255, 142, 118))]
SEA = [(0.56, (46, 96, 214)), (1.0, (12, 34, 92))]
PILL, LIGHT = (11, 12, 18), (112, 226, 255)


def blend(stops, at):
    for (a, low), (b, high) in zip(stops, stops[1:]):
        if at <= b:
            part = max(0, (at - a) / (b - a))
            return tuple(round(x + (y - x) * part) for x, y in zip(low, high))
    return stops[-1][1]


def dusk(width, height, line=0.56):
    column = Image.new("RGB", (1, height))
    for y in range(height):
        at = (y + 0.5) / height
        at = at * 0.56 / line if at < line else 0.56 + (at - line) * 0.44 / (1 - line)
        column.putpixel((0, y), blend(SKY if at < 0.56 else SEA, at))
    return column.resize((width, height))


def glow(size, box, colour, blur):
    layer = Image.new("RGBA", size, colour + (0,))
    ImageDraw.Draw(layer).ellipse(box, fill=colour + (255,))
    return layer.filter(ImageFilter.GaussianBlur(blur))


def island(picture, centre, line, unit, small=False):
    """The pill stands on the water line. Its width is 0.62 units."""
    draw = ImageDraw.Draw(picture, "RGBA")  # An RGB picture, so see-through colours mix with what is below.
    width, height = (0.72, 0.30) if small else (0.64, 0.235)
    left, right = centre - width / 2 * unit, centre + width / 2 * unit
    top, bottom = line - height * 0.72 * unit, line + height * 0.28 * unit
    draw.rounded_rectangle((left, top, right, bottom), (bottom - top) / 2, fill=PILL + (255,))
    ring = (bottom - top) * (0.24 if small else 0.2)
    x, y = right - (bottom - top) / 2, (top + bottom) / 2
    if not small:
        light = glow(picture.size, (x - ring, y - ring, x + ring, y + ring), LIGHT, ring * 0.9)
        picture.paste(light, (0, 0), light)
        bar, step = ring * 0.36, ring * 0.98
        for i, tall in enumerate((0.55, 1.15, 0.8)):
            at = left + (bottom - top) * 0.46 + i * step
            draw.rounded_rectangle((at - bar, y - ring * tall, at + bar, y + ring * tall), bar, fill=(255, 255, 255, 235))
    draw.ellipse((x - ring, y - ring, x + ring, y + ring), fill=LIGHT + (255,))
    lines = [(0.46, 0.16, 0.05, 190)] if small else [(0.44, 0.125, 0.03, 205), (0.28, 0.195, 0.026, 140), (0.13, 0.26, 0.022, 85)]
    for wide, down, thick, strength in lines:
        y = bottom + down * unit * (0.75 if small else 0.72)
        draw.rounded_rectangle((centre - wide / 2 * unit, y - thick / 2 * unit, centre + wide / 2 * unit, y + thick / 2 * unit),
                               thick / 2 * unit, fill=(255, 206, 186, strength))


def icon(size):
    full = max(8 * size, 1024) // size * size
    small = size <= 24
    edge = 0 if small else round(full * 0.035)
    inner = full - 2 * edge
    picture = dusk(inner, inner)
    if not small:
        # The sun just went down behind the island.
        sun = inner * 0.2
        light = glow((inner, inner), (inner / 2 - sun, inner * 0.56 - sun, inner / 2 + sun, inner * 0.56 + sun), (255, 214, 150), inner * 0.07)
        sky = Image.new("L", (inner, inner), 0)
        ImageDraw.Draw(sky).rectangle((0, 0, inner, inner * 0.56), fill=230)
        light.putalpha(ImageChops.multiply(light.getchannel("A"), sky))
        picture.paste(light, (0, 0), light)
    island(picture, inner / 2, inner * 0.56, inner, small)
    shape = Image.new("L", (inner, inner), 0)
    ImageDraw.Draw(shape).rounded_rectangle((0, 0, inner - 1, inner - 1), inner * 0.235, fill=255)
    result = Image.new("RGBA", (full, full), (0, 0, 0, 0))
    result.paste(picture, (edge, edge), shape)
    return result.resize((size, size), Image.Resampling.LANCZOS)


def side(width, height):
    """The tall picture on the setup's last page."""
    big = 4
    w, h = width * big, height * big
    picture = dusk(w, h, 0.6)
    island(picture, w / 2, h * 0.6, w * 0.92)
    return picture.resize((width, height), Image.Resampling.LANCZOS)


if __name__ == "__main__":
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    pictures = {s: icon(s) for s in sizes}
    pictures[256].save(HERE / "island.ico", sizes=[(s, s) for s in sizes], append_images=[pictures[s] for s in sizes[:-1]])
    pictures[256].save(HERE / "island.png", optimize=True)
    side(328, 628).save(HERE / "setup.png", optimize=True)
