"""Writes the two Windows .ico files from assets/icons/icon.png (512x512).

Run by hand from anywhere: python tools/app-icons/make_icons.py (needs Pillow).
It is not part of the product build.
"""

import io
import struct
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "assets/icons/icon.png"
TARGETS = [ROOT / "assets/icons/icon.ico", ROOT / "src/NoMercy.Setup/Resources/favicon.ico"]
BITMAP_SIZES = [16, 20, 24, 32, 40, 48, 64]
PNG_SIZE = 256


def resized(source, size):
    return source.resize((size, size), Image.LANCZOS)


def png(image):
    stream = io.BytesIO()
    image.save(stream, "PNG", optimize=True)
    return stream.getvalue()


def bitmap(image):
    """A BITMAPINFOHEADER, BGRA rows bottom up, then an all-zero 1 bit mask."""
    size = image.width
    pixels = image.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    mask = bytes((size + 31) // 32 * 4 * size)
    # The header height counts the pixels and the mask together.
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    return header + pixels + mask


def icon(pictures):
    head = struct.pack("<HHH", 0, 1, len(pictures))
    offset = len(head) + 16 * len(pictures)
    entries = b""
    for size, data in pictures:
        # A width or height byte of 0 means 256.
        entries += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    return head + entries + b"".join(data for _, data in pictures)


def main():
    source = Image.open(SOURCE).convert("RGBA")
    pictures = [(size, bitmap(resized(source, size))) for size in BITMAP_SIZES]
    pictures.append((PNG_SIZE, png(resized(source, PNG_SIZE))))
    data = icon(pictures)
    for target in TARGETS:
        target.write_bytes(data)
        print(f"{target.relative_to(ROOT).as_posix()}: {len(data)} bytes")


if __name__ == "__main__":
    main()
