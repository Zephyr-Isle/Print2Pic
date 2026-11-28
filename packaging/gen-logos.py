"""Generates the package logo PNGs (solid squares with a simple 'P2P' mark).

Run: python -I packaging/gen-logos.py
Pure standard library output so no external image tools are required.
"""
import struct
import zlib
from pathlib import Path

TEAL = (0x0F, 0x6F, 0xC5)
WHITE = (0xFF, 0xFF, 0xFF)


def png_chunk(tag: bytes, payload: bytes) -> bytes:
    return (
        struct.pack(">I", len(payload))
        + tag
        + payload
        + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)
    )


def write_png(path: Path, size: int, pixel_fn) -> None:
    rows = bytearray()
    for y in range(size):
        rows.append(0)  # filter type: none
        for x in range(size):
            r, g, b, a = pixel_fn(x, y, size)
            rows += bytes((r, g, b, a))
    header = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)  # 8-bit RGBA
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + png_chunk(b"IHDR", header)
        + png_chunk(b"IDAT", zlib.compress(bytes(rows), 9))
        + png_chunk(b"IEND", b"")
    )
    print(f"wrote {path} ({size}x{size})")


def tile(x: int, y: int, size: int):
    # White rounded card with a teal inner square and a white "P" stroke.
    margin = size // 8
    inner = size - 2 * margin
    if not (margin <= x < margin + inner and margin <= y < margin + inner):
        return (*TEAL, 0xFF)  # outer frame
    local_x = x - margin
    local_y = y - margin
    # Draw the letter P as simple strokes scaled to the inner square.
    stroke = max(1, inner // 12)
    stem_x = inner // 4
    stem_top = inner // 5
    stem_bottom = inner - inner // 5
    bowl_right = inner - inner // 4
    bowl_top = inner // 5
    bowl_bottom = inner // 2

    on_stem = stem_x <= local_x < stem_x + stroke and stem_top <= local_y <= stem_bottom
    on_bowl_top = stem_x <= local_x < bowl_right and bowl_top <= local_y < bowl_top + stroke
    on_bowl_bottom = stem_x <= local_x < bowl_right and bowl_bottom - stroke < local_y <= bowl_bottom
    on_bowl_right = bowl_right - stroke <= local_x < bowl_right and bowl_top <= local_y <= bowl_bottom

    if on_stem or on_bowl_top or on_bowl_bottom or on_bowl_right:
        return (*TEAL, 0xFF)
    return (*WHITE, 0xFF)


base = Path(__file__).resolve().parent / "Assets" / "Logo"
write_png(base / "Square44x44Logo.png", 44, tile)
write_png(base / "Square150x150Logo.png", 150, tile)
write_png(base / "StoreLogo.png", 50, tile)
