"""Draws src/icon.ico and pictures/icon.png: a suspect in orange in front of the height lines. Needs Pillow."""

from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent


def draw(size: int) -> Image.Image:
    big = size * 8
    u = big / 32
    image = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    mask = Image.new("L", (big, big), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, big - 1, big - 1), radius=7.5 * u, fill=255)
    scene = Image.new("RGBA", (big, big), "#D5DDE3")
    pen = ImageDraw.Draw(scene)
    for y in (6, 13, 20, 27) if size > 24 else (9, 21):
        pen.rectangle((0, y * u, big, (y + (1.1 if size > 24 else 2)) * u), fill="#9FADB8")
    pen.rounded_rectangle((7 * u, 17.5 * u, 25 * u, 40 * u), radius=6 * u, fill="#FF7A1A")
    pen.rounded_rectangle((9 * u, 4.5 * u, 23 * u, 18.5 * u), radius=4 * u, fill="#1C2127")
    pen.rounded_rectangle((10.6 * u, 6.1 * u, 21.4 * u, 16.9 * u), radius=2.6 * u, fill="#FFFFFF")
    for x in (13.2, 17.2):  # it looks to the side
        pen.ellipse((x * u, 9.2 * u, (x + 2.6) * u, 13 * u), fill="#1C2127")
    image.paste(scene, (0, 0), mask)
    return image.resize((size, size), Image.LANCZOS)


sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [draw(s) for s in sizes]
images[-1].save(ROOT / "src" / "icon.ico", sizes=[(s, s) for s in sizes], append_images=images[:-1])
draw(512).save(ROOT / "pictures" / "icon.png")
