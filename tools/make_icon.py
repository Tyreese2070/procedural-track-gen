"""Draws game/icon.png: a small circuit. Needs numpy. python tools/make_icon.py"""
import struct
import zlib
import numpy as np

SIZE, FINE = 256, 4
n = SIZE * FINE
y, x = np.mgrid[0:n, 0:n] / n * 2 - 1
t = np.linspace(0, 2 * np.pi, 400)
r = 0.52 + 0.13 * np.cos(2 * t + 0.6) + 0.09 * np.cos(3 * t)
cx, cy = r * np.cos(t) * 1.12, r * np.sin(t)
away = np.full((n, n), 9.0)
for a, b in zip(cx, cy):
    away = np.minimum(away, np.hypot(x - a, y - b))
corner = np.maximum(np.abs(x), np.abs(y)) - 0.62
inside = np.hypot(np.maximum(np.abs(x) - 0.62, 0), np.maximum(np.abs(y) - 0.62, 0)) < 0.34
image = np.zeros((n, n, 4))
image[inside] = (0.09, 0.12, 0.17, 1)
image[inside & (away < 0.125)] = (0.95, 0.96, 0.97, 1)
image[inside & (away < 0.095)] = (0.90, 0.24, 0.10, 1)
image[..., :3] *= image[..., 3:]
image = image.reshape(SIZE, FINE, SIZE, FINE, 4).mean((1, 3))
image[..., :3] /= np.maximum(image[..., 3:], 1e-6)
rows = b"".join(b"\0" + row.tobytes() for row in (image * 255 + 0.5).astype(np.uint8))


def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))


with open("game/icon.png", "wb") as f:
    f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))
