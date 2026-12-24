#!/usr/bin/env python3
"""Draw icon.png (256x256) for Thunderstore: a truck + retry arrow.

Pure PIL shapes, no game assets. Drawn at 4x and downscaled for smooth edges.
"""
from PIL import Image, ImageDraw
import math

S = 4  # supersample factor
W = 256 * S
img = Image.new("RGB", (W, W), (13, 17, 26))  # dark navy
d = ImageDraw.Draw(img)

def p(x, y):
    return (x * S, y * S)

# subtle backdrop circle
d.ellipse([p(18, 18), p(238, 238)], fill=(22, 30, 46))

# retry arrow: thick arc around the truck, orange, with arrowhead
cx, cy, r = 128, 122, 96
box = [p(cx - r, cy - r), p(cx + r, cy + r)]
d.arc(box, start=140, end=430, fill=(255, 145, 0), width=17 * S)
# arrowhead at the end of the arc (angle 430 == 70 deg, pointing tangentially)
ang = math.radians(70)
tip = (cx + (r + 16) * math.cos(ang), cy + (r + 16) * math.sin(ang))
base_c = (cx + r * math.cos(ang), cy + r * math.sin(ang))
perp = ang + math.pi / 2
b1 = (base_c[0] + 20 * math.cos(perp), base_c[1] + 20 * math.sin(perp))
b2 = (base_c[0] - 20 * math.cos(perp), base_c[1] - 20 * math.sin(perp))
# shift base back along tangent so the head sits on the arc end
back = (math.sin(ang) * 14, -math.cos(ang) * 14)
b1 = (b1[0] + back[0], b1[1] + back[1])
b2 = (b2[0] + back[0], b2[1] + back[1])
d.polygon([p(*tip), p(*b1), p(*b2)], fill=(255, 145, 0))

# truck body (cargo box + cab), acid green like a REPO truck silhouette
green = (150, 220, 60)
dark = (13, 17, 26)
# cargo box
d.rounded_rectangle([p(48, 92), p(150, 166)], radius=8 * S, fill=green)
# cab
d.polygon([p(150, 166), p(150, 112), p(178, 112), p(202, 140), p(202, 166)],
          fill=green)
# window
d.polygon([p(158, 120), p(174, 120), p(192, 140), p(158, 140)], fill=dark)
# cargo door lines
d.line([p(66, 104), p(66, 154)], fill=dark, width=5 * S)
d.line([p(132, 104), p(132, 154)], fill=dark, width=5 * S)
# chassis
d.rectangle([p(44, 164), p(206, 174)], fill=dark)
# wheels
for wx in (78, 172):
    d.ellipse([p(wx - 19, 156), p(wx + 19, 194)], fill=dark)
    d.ellipse([p(wx - 8, 167), p(wx + 8, 183)], fill=(230, 235, 240))

img = img.resize((256, 256), Image.LANCZOS)
img.save("icon.png")
print("icon.png", img.size)
