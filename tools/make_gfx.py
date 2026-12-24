"""Draw the PNGs used by the kOS mission setup window (Script/falcon/gfx). Needs Pillow.

usage: python make_gfx.py <out dir>
"""
import os, sys
from PIL import Image, ImageDraw

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
SS = 4  # supersampling for smooth edges


def save(img, name, size=None):
    if size:
        img = img.resize(size, Image.LANCZOS)
    img.save(os.path.join(OUT, name + ".png"))


def rounded(w, h, r, fill, outline=None, width=1):
    img = Image.new("RGBA", (w * SS, h * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, w * SS - 1, h * SS - 1], r * SS, fill=fill, outline=outline, width=width * SS)
    return img, (w, h)


# 9-slice panels (kOS stretches the middle; border = 10 px)
for name, fill, outline in [
    ("panel", (12, 16, 22, 215), (255, 255, 255, 40)),        # window background
    ("section", (255, 255, 255, 14), None),                   # section card
    ("field", (0, 0, 0, 150), (255, 255, 255, 60)),           # text field
    ("field_focus", (0, 0, 0, 170), (90, 190, 255, 200)),
    ("button", (255, 255, 255, 22), (255, 255, 255, 90)),
    ("button_hover", (255, 255, 255, 45), (255, 255, 255, 160)),
    ("button_active", (90, 190, 255, 90), (90, 190, 255, 230)),
    ("go", (30, 120, 70, 200), (120, 255, 170, 200)),         # LAUNCH button
    ("go_hover", (40, 150, 90, 230), (150, 255, 190, 255)),
    ("menu", (18, 22, 30, 240), (255, 255, 255, 60)),         # popup list
    ("menu_item_hover", (90, 190, 255, 70), None),
]:
    img, size = rounded(32, 32, 6, fill, outline)
    save(img, name, size)

save(Image.new("RGBA", (4, 4), (0, 0, 0, 0)), "clear")

# Toggle (checkbox) off / on
for name, on in [("toggle_off", False), ("toggle_on", True)]:
    img = Image.new("RGBA", (20 * SS, 20 * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([SS, SS, 19 * SS, 19 * SS], 4 * SS, fill=(0, 0, 0, 150), outline=(255, 255, 255, 150), width=SS * 2)
    if on:
        d.rounded_rectangle([5 * SS, 5 * SS, 15 * SS, 15 * SS], 2 * SS, fill=(90, 190, 255, 255))
    save(img, name, (20, 20))

print("wrote", len(os.listdir(OUT)), "images to", OUT)
