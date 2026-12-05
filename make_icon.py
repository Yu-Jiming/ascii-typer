from pathlib import Path

from PIL import Image, ImageDraw


def make_icon():
    image = Image.new("RGBA", (256, 256))
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle((8, 8, 248, 248), radius=48, fill="#086660")
    draw.rounded_rectangle((32, 62, 224, 190), radius=19, fill="#F2FAF8")
    for y in (87, 120):
        for x in (52, 85, 118, 151, 184):
            draw.rounded_rectangle((x, y, x + 19, y + 13), radius=4, fill="#126963")
    draw.rounded_rectangle((73, 152, 181, 165), radius=5, fill="#126963")
    image.save(Path(__file__).with_name("typer.ico"), sizes=[(s, s) for s in (16, 24, 32, 48, 64, 256)])


if __name__ == "__main__":
    make_icon()
