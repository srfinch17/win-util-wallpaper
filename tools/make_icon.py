"""Draws the app icon (a landscape and a portrait monitor) and saves icon.ico. Needs Pillow."""
import sys
from PIL import Image, ImageDraw

S = 256
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)


def monitor(box, fill):
    x0, y0, x1, y1 = box
    d.rounded_rectangle(box, radius=14, fill=(32, 36, 44, 255))
    d.rounded_rectangle((x0 + 12, y0 + 12, x1 - 12, y1 - 12), radius=6, fill=fill)


monitor((8, 60, 160, 168), (64, 156, 255, 255))     # landscape, blue
d.rectangle((70, 168, 98, 190), fill=(32, 36, 44, 255))
d.rounded_rectangle((44, 188, 124, 202), radius=6, fill=(32, 36, 44, 255))
monitor((158, 28, 248, 202), (255, 170, 60, 255))   # portrait, orange

out = sys.argv[1] if len(sys.argv) > 1 else "icon.ico"
img.save(out, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (48, 48), (64, 64), (256, 256)])
print("wrote", out)
