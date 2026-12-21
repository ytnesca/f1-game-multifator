"""Rebuild the nine supplier masks from art_manifest.json with Pillow and Barlow."""
import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[3]
FACE = ROOT / "src/F1Sim.GodotClient/ui/themes/Barlow-BlackItalic.ttf"
SIZE = 512
SCALE = 4


def render(name, color):
    # Project a supersampled typographic strip onto the tire's upper and lower arcs.
    radius = SIZE * SCALE // 2
    font = ImageFont.truetype(str(FACE), 82 * SCALE)
    x0, y0, x1, y1 = font.getbbox(name)
    tracking = 10 * SCALE
    strip = Image.new("L", (x1 - x0 + tracking * (len(name) - 1), y1 - y0))
    draw = ImageDraw.Draw(strip)
    x = -x0
    for letter in name:
        draw.text((x, -y0), letter, font=font, fill=255)
        x += font.getlength(letter) + tracking
    half_angle = min(1.12, 0.31 + 0.075 * len(name))
    mask = Image.new("L", (radius * 2, radius * 2))
    src = strip.load()
    dst = mask.load()
    for y in range(radius):
        dy = radius - y - 0.5
        for x in range(radius * 2):
            dx = x + 0.5 - radius
            v = (0.876 - math.hypot(dx, dy) / radius) / 0.154
            if 0 <= v < 1:
                u = 0.5 + 0.5 * math.atan2(dx, dy) / half_angle
                if 0 <= u < 1:
                    value = src[int(u * strip.width), int(v * strip.height)]
                    dst[x, y] = dst[2 * radius - x - 1, 2 * radius - y - 1] = value
    image = Image.new("RGBA", (SIZE, SIZE), color)
    image.putalpha(mask.resize(image.size, Image.Resampling.LANCZOS))
    return image


if __name__ == "__main__":
    manifest = json.loads((ROOT / "schemas/art_manifest.json").read_text(encoding="utf-8"))
    for brand in manifest["tire_sidewall_brand_catalog"]["brands"]:
        decal = render(brand["display_name"].upper(), brand["sidewall_lettering_hex"])
        decal.save(ROOT / brand["texture_decal_path"], optimize=True)
