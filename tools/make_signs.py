"""Draws game/Assets/signs/signs.png: eight adverts for made-up brands, then the braking boards.

Run from the repository root: python tools/make_signs.py
Rows 0 to 7 are 1024 x 160 pixels each. Below them are three boards of 340 x 372 pixels: 150, 100 and 50.
"""
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import Polygon, Rectangle

WIDE, HIGH, ROW = 1024, 1652, 160
ADVERTS = [
    ("VANTIS", "#10204a", "#ffffff", "#ff5a1f"),
    ("HALVORN TYRES", "#f2c200", "#151515", "#151515"),
    ("Quillon", "#f4f4f2", "#b3121d", "#b3121d"),
    ("ZEPHRA FUELS", "#0b6b3a", "#ffffff", "#ffe04a"),
    ("tarnwick", "#121212", "#ffffff", "#36b6e8"),
    ("OSTRELLE", "#7a1029", "#f7e9d0", "#f7e9d0"),
    ("LUMEVO", "#0d7fc4", "#ffffff", "#ffffff"),
    ("KESTREL TOOLS", "#e8500f", "#ffffff", "#1b1b1b"),
]

figure = plt.figure(figsize=(WIDE / 100, HIGH / 100), dpi=100)
axes = figure.add_axes([0, 0, 1, 1])
axes.set_xlim(0, WIDE)
axes.set_ylim(HIGH, 0)
axes.axis("off")
for i, (name, back, front, accent) in enumerate(ADVERTS):
    top = i * ROW
    axes.add_patch(Rectangle((0, top), WIDE, ROW, color=back, lw=0))
    for x in (28, 78):
        axes.add_patch(Polygon([(x + 40, top + 28), (x + 76, top + 28), (x + 36, top + 132), (x, top + 132)], color=accent, lw=0))
    axes.text(585, top + ROW / 2 + 4, name, color=front, fontsize=66 if len(name) < 10 else 57, ha="center", va="center",
              fontfamily=["Arial", "DejaVu Sans"], fontweight="black", fontstyle="italic" if i % 2 == 0 else "normal")
for i, number in enumerate(("150", "100", "50")):
    x, top = i * 341, 8 * ROW
    axes.add_patch(Rectangle((x, top), 340, 372, color="#f3f3f0", lw=0))
    axes.text(x + 170, top + 130, number, color="#101010", fontsize=112, ha="center", va="center",
              fontfamily=["Arial", "DejaVu Sans"], fontweight="black")
    for k in range(3 - i):
        axes.add_patch(Polygon([(x + 30, top + 330 - k * 42), (x + 310, top + 290 - k * 42), (x + 310, top + 264 - k * 42),
                                (x + 30, top + 304 - k * 42)], color="#c4141c", lw=0))
figure.savefig("game/Assets/signs/signs.png", dpi=100)
