"""Draw the Jaguar skin: decal textures for Tundra Exploration's booster parts and the mission flag.

usage: python make_skins.py <output folder, e.g. GameData/FalconTools> [logo.png]

Everything is drawn here with a system font, nothing is taken from Tundra's textures. With a logo (dark on a transparent
background) it goes on the top of the tanks, the interstage and the flag; without one the names stand alone. The parts show the
decals through their own soot shader, so Toggle Soot darkens them together with the paint. make_falcon_crafts.py puts the
texture paths into the crafts. DDS files are stored upside down, as KSP expects them, with all their mipmaps.
"""
import io, os, struct, sys
from PIL import Image, ImageDraw, ImageFont

PAINT = (26, 26, 28)
FONT = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", "bahnschrift.ttf")

def font(size):
    f = ImageFont.truetype(FONT, size)
    f.set_variation_by_axes([700, 100])  # bold, normal width
    return f

LOGO = None

def canvas(w, h): return Image.new("RGBA", (w, h), PAINT + (0,))

def paste_logo(img, box):
    """Logo as large as fits into box (x0, y0, x1, y1), centred."""
    logo = LOGO.getchannel("A")
    k = min((box[2] - box[0]) / logo.width, (box[3] - box[1]) / logo.height)
    logo = logo.resize((round(logo.width * k), round(logo.height * k)), Image.LANCZOS)
    at = (round((box[0] + box[2] - logo.width) / 2), round((box[1] + box[3] - logo.height) / 2))
    img.paste(Image.new("RGBA", logo.size, PAINT + (255,)), at, logo)

def text(img, x, y, s, size, spacing=0):
    """Text centred on x, y."""
    f, d = font(size), ImageDraw.Draw(img)
    wide = sum(d.textlength(c, f) for c in s) + spacing * (len(s) - 1)
    x -= wide / 2
    for c in s:
        d.text((x, y), c, PAINT + (255,), f, "lm")
        x += d.textlength(c, f) + spacing

def vertical(name):
    """One letter below the other. The tank shows this texture 4.35 m wide and 6.52 m high."""
    img = canvas(684, 1024)
    step = 1000 / len(name)
    for i, c in enumerate(name): text(img, 342, 12 + step * (i + .5), c, 190)
    return img.resize((512, 1024), Image.LANCZOS)

def emblem(wide, high, *name):
    """Logo with the name below it, for a decal spot of wide x high metres. The rocket is 2.5 m thick: keep the name short."""
    img = canvas(round(512 * wide / high / 4) * 4, 512)
    mid, size = img.width // 2, 76 if LOGO else 100
    if LOGO: paste_logo(img, (0, 14, img.width, 498 - 82 * len(name)))
    low = 462 if LOGO else 256 + 52 * (len(name) - 1)
    for i, line in enumerate(name): text(img, mid, low - (size + 2) * (len(name) - 1 - i), line, size, 4)
    return img.resize((1024, 512), Image.LANCZOS)

def flag():
    img = canvas(1024, 640)
    if LOGO: paste_logo(img, (0, 20, 1024, 620))
    else: text(img, 512, 320, "JAGUAR", 230, 8)
    return img

def save_dds(img, path):
    """DXT5 with mipmaps."""
    img, levels = img.transpose(Image.FLIP_TOP_BOTTOM), []
    w, h = img.size
    while True:
        # DXT works on blocks of 4 x 4 pixels: pad the smallest levels
        level = Image.new("RGBA", (max(4, w), max(4, h)), PAINT + (0,))
        level.paste(img.resize((w, h), Image.LANCZOS) if (w, h) != img.size else img, (0, 0))
        out = io.BytesIO(); level.save(out, "DDS", pixel_format="DXT5")
        levels.append(out.getvalue()[128:])
        if w == h == 1: break
        w, h = max(1, w // 2), max(1, h // 2)
    head = struct.pack("<4s7I44x", b"DDS ", 124, 0xA1007, img.height, img.width, len(levels[0]), 0, len(levels))
    head += struct.pack("<2I4s5I", 32, 4, b"DXT5", 0, 0, 0, 0, 0) + struct.pack("<5I", 0x401008, 0, 0, 0, 0)
    assert len(head) == 128
    open(path, "wb").write(head + b"".join(levels))

if __name__ == "__main__":
    out = sys.argv[1]
    if len(sys.argv) > 2: LOGO = Image.open(sys.argv[2]).convert("RGBA")
    for d in ("Skins", "Flags"): os.makedirs(os.path.join(out, d), exist_ok=True)
    for name, img in (("Jaguar_Vertical", vertical("JAGUAR")), ("Jaguar_9", emblem(8.2, 3.57, "JAGUAR 9")),
                      ("Jaguar_Heavy", emblem(7.22, 2.75, "JAGUAR", "HEAVY")), ("Emblem", emblem(4.35, 2.11))):
        save_dds(img, os.path.join(out, "Skins", name + ".dds"))
    flag().save(os.path.join(out, "Flags", "Jaguar.png"), optimize=True)
    print("skins written to", os.path.normpath(out))
