#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Draw the add-in installer's wizard images in the Blockwork Soft design system.

Output (committed, so CI needs no Pillow):

    installer/addin/assets/welcome-light.png   left panel, Welcome + Finished pages
    installer/addin/assets/welcome-dark.png
    installer/addin/assets/small-light.png     top-right mark on the inner pages
    installer/addin/assets/small-dark.png
    installer/addin/theme.iss                  colour #defines AnonGeeAddin.iss includes

Colours are read from tools/theme/build_palette.py (the single source for the
WPF theme), fonts are the Space Grotesk files embedded in AnonGee.UI, and the
mark is the brand symbol from UI_Templates. Re-run after any of those change:

    python installer/addin/make_wizard_images.py

Requires Pillow (pip install pillow).
"""

from __future__ import annotations

import importlib.util
import os
import sys


__version__ = "1.1.0"

_HERE = os.path.dirname(os.path.abspath(__file__))
_ROOT = os.path.dirname(os.path.dirname(_HERE))
_FONTS = os.path.join(_ROOT, "src", "AnonGee.UI", "Themes", "Fonts")
_SYMBOL = os.path.join(_ROOT, "UI_Templates", "AnonGee_Brand_Assets_v1.0.1", "02_transparent_png",
                       "symbol", "dark", "anongee-symbol-dark-512.png")
_SYMBOL_LIGHT = os.path.join(_ROOT, "UI_Templates", "AnonGee_Brand_Assets_v1.0.1", "02_transparent_png",
                             "symbol", "light", "anongee-symbol-512.png")
_OUT = os.path.join(_HERE, "assets")

# Inno Setup's image areas in 96-DPI units; drawn at SCALE so they stay sharp at
# the default 120 % wizard size on 200 % displays.
WELCOME_SIZE = (164, 314)
SMALL_SIZE = (58, 58)
SCALE = 2.5

STEPS = (
    ("1", "Choose Revit", "2025, 2026, 2027"),
    ("2", "Install", "Per user, no admin"),
    ("3", "Start Revit", "Open the AnonGee tab"),
)


def _palette():
    """Blockwork Soft tokens {name: (light, dark)} from the theme generator."""
    path = os.path.join(_ROOT, "tools", "theme", "build_palette.py")
    spec = importlib.util.spec_from_file_location("anongee_build_palette", path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    for value in vars(module).values():
        if isinstance(value, dict) and "bg.canvas" in value and "accent.default" in value:
            return value
    raise RuntimeError("no token table found in build_palette.py")


def _rgb(hex_):
    h = hex_.lstrip("#")[-6:]
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def _mix(a, b, t):
    """a over b at opacity t."""
    return tuple(round(x * t + y * (1 - t)) for x, y in zip(a, b))


def _pil():
    """Pillow is only needed to draw; theme_iss() and the tests run without it."""
    from PIL import Image, ImageDraw, ImageFont  # pylint: disable=import-outside-toplevel
    return Image, ImageDraw, ImageFont


def _font(weight, size):
    _, _, ImageFont = _pil()
    return ImageFont.truetype(os.path.join(_FONTS, "SpaceGrotesk-%s.ttf" % weight), round(size * SCALE))


def _box(x0, y0, x1, y1):
    return [round(v * SCALE) for v in (x0, y0, x1, y1)]


def welcome(tokens, dark):
    Image, ImageDraw, _ = _pil()
    pick = (lambda key: _rgb(tokens[key][1 if dark else 0]))
    canvas, surface, line = pick("bg.canvas"), pick("bg.surface"), pick("line.strong")
    text, muted = pick("text.primary"), pick("text.secondary")
    accent, accent_subtle = pick("accent.default"), pick("accent.subtle")
    bar, bar_text, bar_muted = pick("titleBar.bg"), pick("titleBar.text"), pick("titleBar.muted")
    shadow = _mix(line, canvas, 0.45)
    border = round(1.5 * SCALE)

    w, h = WELCOME_SIZE
    image = Image.new("RGB", (round(w * SCALE), round(h * SCALE)), canvas)
    draw = ImageDraw.Draw(image)

    # Title block: the slate title bar of every AnonGee window.
    draw.rectangle(_box(0, 0, w, 96), fill=bar)
    mark = Image.open(_SYMBOL).convert("RGBA")
    size = round(30 * SCALE)
    mark = mark.resize((size, size), Image.LANCZOS)
    image.paste(mark, (round(14 * SCALE), round(14 * SCALE)), mark)
    draw.text((14 * SCALE, 52 * SCALE), "AnonGee", font=_font("Bold", 18), fill=bar_text)
    draw.text((14 * SCALE, 75 * SCALE), "Revit add-in", font=_font("Medium", 9.5), fill=bar_muted)
    draw.rectangle(_box(0, 96, w, 99), fill=accent)

    # Numbered step blocks, as in the tools' step headers. Step 1 is active.
    y = 118
    for index, (number, title, caption) in enumerate(STEPS):
        active = index == 0
        x0, x1, y1 = 12, w - 14, y + 46
        draw.rounded_rectangle(_box(x0 + 3, y + 3, x1 + 3, y1 + 3), radius=round(6 * SCALE), fill=shadow)
        draw.rounded_rectangle(_box(x0, y, x1, y1), radius=round(6 * SCALE),
                               fill=accent_subtle if active else surface,
                               outline=accent if active else line, width=border)
        draw.text(((x0 + 10) * SCALE, (y + 9) * SCALE), number, font=_font("SemiBold", 20),
                  fill=accent if active else text)
        draw.text(((x0 + 32) * SCALE, (y + 9) * SCALE), title, font=_font("SemiBold", 10), fill=text)
        draw.text(((x0 + 32) * SCALE, (y + 25) * SCALE), caption, font=_font("Medium", 8.5), fill=muted)
        y = y1 + 12

    draw.text((14 * SCALE, (h - 22) * SCALE), "BIM tools for Revit", font=_font("Medium", 8.5), fill=muted)
    return image


def small(dark):
    """The brand mark on a transparent background; Inno draws it on the header."""
    Image, _, _ = _pil()
    w, h = SMALL_SIZE
    image = Image.new("RGBA", (round(w * SCALE), round(h * SCALE)), (0, 0, 0, 0))
    mark = Image.open(_SYMBOL if dark else _SYMBOL_LIGHT).convert("RGBA")
    size = round(44 * SCALE)
    mark = mark.resize((size, size), Image.LANCZOS)
    offset = (image.width - size) // 2
    image.paste(mark, (offset, offset), mark)
    return image


def theme_iss(tokens):
    """Inno Setup #defines, so the wizard colours come from the same tokens."""
    lines = ["; Generated by make_wizard_images.py from tools/theme/build_palette.py.",
             "; Do not edit by hand: change the tokens and re-run the script.", ""]
    for define, token in (("ThemeBack", "bg.canvas"), ("ThemeSurface", "bg.surface")):
        light, dark = tokens[token]
        lines.append('#define %sLight "%s"' % (define, light.upper()))
        lines.append('#define %sDark  "%s"' % (define, dark.upper()))
    # Pascal Script TColor is $BBGGRR, for controls coloured from [Code].
    surface_dark = tokens["bg.surface"][1].lstrip("#")[-6:].upper()
    lines.append('#define ThemeSurfaceDarkTColor "$%s%s%s"' % (surface_dark[4:6], surface_dark[2:4], surface_dark[0:2]))
    return "\n".join(lines) + "\n"


def main():
    tokens = _palette()
    os.makedirs(_OUT, exist_ok=True)
    with open(os.path.join(_HERE, "theme.iss"), "w", encoding="utf-8", newline="\r\n") as handle:
        handle.write(theme_iss(tokens))
    for dark, suffix in ((False, "light"), (True, "dark")):
        welcome(tokens, dark).save(os.path.join(_OUT, "welcome-%s.png" % suffix), optimize=True)
        small(dark).save(os.path.join(_OUT, "small-%s.png" % suffix), optimize=True)
    print("wrote", ", ".join(sorted(os.listdir(_OUT))))


if __name__ == "__main__":
    main()
