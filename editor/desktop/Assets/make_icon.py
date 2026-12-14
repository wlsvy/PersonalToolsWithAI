"""Draws editor/desktop/Assets/icon.png: a calligraphic capital E on a rounded orange tile (editor E10).

Same build as the Desk D icon (rss/docs/requirements.ai.md D16): analytic shapes, 6x6 supersampled
coverage, stdlib only. Run: python3 -I editor/desktop/Assets/make_icon.py
"""
import math
import os
import struct
import zlib

SIZE, MARGIN, RADIUS = 256, 8, 0.22
SS = 6  # supersamples per axis
TILE = (0xF2, 0xA2, 0x5C)    # soft orange
LETTER = (0x2B, 0x21, 0x1C)  # warm near-black, as in the Desk icon


def in_tile(x, y):
    lo, hi = MARGIN, SIZE - MARGIN
    r = (hi - lo) * RADIUS
    cx = min(max(x, lo + r), hi - r)
    cy = min(max(y, lo + r), hi - r)
    return lo <= x <= hi and lo <= y <= hi and (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def spine(x, y):
    """Broad-nib downstroke: thick in the middle, tapering to both ends, leaning slightly right."""
    top, bottom = 62, 198
    if not top <= y <= bottom:
        return False
    t = (y - top) / (bottom - top)  # 0 top .. 1 bottom
    center = 100 - 8 * t + 4 * math.sin(t * math.pi)
    half = 7 + 13 * math.sin(t * math.pi) ** 0.5
    return abs(x - center) <= half


def arm(x, y, x0, x1, y0, rise, thin, thick):
    """Hairline stroke from the spine to the right, swelling toward its end and curving up by `rise`."""
    if not x0 <= x <= x1:
        return False
    u = (x - x0) / (x1 - x0)
    yc = y0 - rise * u * u
    half = thin + (thick - thin) * u ** 2.2
    return abs(y - yc) <= half


def drop(x, y, cx, cy, r, tail_dx, tail_dy):
    """Teardrop: a disc plus a cone toward (cx + tail_dx, cy + tail_dy)."""
    if (x - cx) ** 2 + (y - cy) ** 2 <= r * r:
        return True
    lx, ly = tail_dx, tail_dy
    length = math.hypot(lx, ly)
    px, py = x - cx, y - cy
    along = (px * lx + py * ly) / length
    if not 0 <= along <= length:
        return False
    across = abs(px * ly - py * lx) / length
    return across <= r * (1 - along / length)


def in_letter(x, y):
    return (
        spine(x, y)
        or arm(x, y, 94, 172, 70, 9, 4.0, 10.0) or drop(x, y, 174, 61, 9, -26, 8)      # top arm, longest
        or arm(x, y, 94, 148, 130, 3, 3.4, 7.5) or drop(x, y, 149, 127, 7, -18, 3)     # middle arm, shortest
        or arm(x, y, 86, 176, 191, 13, 4.2, 10.5) or drop(x, y, 178, 178, 9.5, -24, 12)  # bottom arm, flicks up
        or drop(x, y, 88, 66, 10, 22, -4)                                                 # entry serif
    )


def pixel(px, py):
    tile = letter = 0
    for sy in range(SS):
        for sx in range(SS):
            x, y = px + (sx + 0.5) / SS, py + (sy + 0.5) / SS
            if in_tile(x, y):
                tile += 1
                if in_letter(x, y):
                    letter += 1
    n = SS * SS
    if tile == 0:
        return (0, 0, 0, 0)
    a = tile / n
    k = letter / tile
    rgb = [round(TILE[i] * (1 - k) + LETTER[i] * k) for i in range(3)]
    return (*rgb, round(a * 255))


def write_png(path, rows):
    raw = b"".join(b"\x00" + bytes(c for p in row for c in p) for row in rows)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0)))
        f.write(chunk(b"IDAT", zlib.compress(raw, 9)))
        f.write(chunk(b"IEND", b""))


if __name__ == "__main__":
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "icon.png")
    write_png(out, [[pixel(x, y) for x in range(SIZE)] for y in range(SIZE)])
    print(out)
