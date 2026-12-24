# -*- coding: utf-8 -*-
"""Generate the AnonGee WPF colour palettes from one token table.

One design for every control, with the soft greys, light borders and filled buttons of
the cad2bim dialog. Every colour in the C# add-in comes from :data:`TOKENS` below. This
script writes two dictionaries with
exactly the same keys, one per theme variant:

    src/AnonGee.UI/Themes/Colors.Light.xaml
    src/AnonGee.UI/Themes/Colors.Dark.xaml

``Themes/ThemePart.cs`` (Part="Palette") shows one of them and swaps it when the
user changes the theme, so a key that exists in only one file would break the other
theme. Generating both from one table makes that impossible, and ``tests/test_theme_palette.py``
fails if the XAML on disk is out of date with this file.

Usage::

    python tools/theme/build_palette.py          # rewrite both files
    python tools/theme/build_palette.py --check  # exit 1 if they are stale

Versioning (semver, the TOKENS_VERSION below):
    major  a key is renamed or removed (tool XAML may break)
    minor  a key is added
    patch  a value changes

Standard library only, Python 3.8+.
"""
from __future__ import annotations

import argparse
import os
import sys
from typing import Callable, Dict, List, Tuple

TOKENS_VERSION = "3.2.0"
SYSTEM_NAME = "AnonGee"

_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
THEMES_DIR = os.path.join(_ROOT, "src", "AnonGee.UI", "Themes")
VARIANTS = ("Light", "Dark")

# ─────────────────────────────────────────────────────────────────────────────
# 1. Semantic tokens: (light, dark). Names map to XAML keys as
#    bg.surface -> AG.Brush.Bg.Surface.
#
#    Light takes its greys from the cad2bim dialog. Dark is Revit's blue-grey (approved
#    by Akshad 2026-12-10). Colour has three jobs only:
#      accent  red, the ONE main action of a window (ButtonPrimary)
#      select  blue, what is selected or checked (rows, tabs, check boxes, chips)
#      focus   blue, keyboard focus; never the same as the error red
#    Depth comes from two flat layers, not from boxes in boxes: the window body is the grey
#    canvas and everything the user works in (cards, lists, tables, inputs) is surface.
#    The title bar is the charcoal of the cad2bim rail.
#    Lines come in three weights: default (cards, tables, dividers), input (text and
#    combo boxes) and strong (check boxes and radio buttons, which are only an outline).
# ─────────────────────────────────────────────────────────────────────────────
TOKENS: Dict[str, Tuple[str, str]] = {
    "bar.bg":          ("#1F2329", "#222832"),   # title bar, the cad2bim rail
    "bar.hover":       ("#3A404A", "#3A4352"),   # a window button under the pointer
    "bar.text":        ("#FFFFFF", "#F1F3F6"),
    "bar.secondary":   ("#B8BFCA", "#B4BCC9"),
    "bg.canvas":       ("#F1F2F5", "#2E3541"),   # window body
    "bg.surface":      ("#FFFFFF", "#3B4453"),   # cards, lists, tables, inputs, footer
    "bg.head":         ("#E7EAF0", "#434F62"),   # header band of a card or a table
    "bg.raised":       ("#F9F9FB", "#424B5A"),   # tooltips, read-only inputs
    "bg.sunken":       ("#E9EBF0", "#343C49"),   # code, disabled inputs, tags
    "control.bg":      ("#E1E4EB", "#505B6F"),   # buttons at rest
    "control.hover":   ("#D5D9E2", "#5B677D"),
    "control.pressed": ("#C7CCD8", "#606C83"),
    "line.default":    ("#CBD0DA", "#5E6A80"),
    "line.input":      ("#B4BAC7", "#77839A"),
    "line.strong":     ("#858B98", "#949FB1"),
    "text.primary":    ("#1A1C20", "#F1F3F6"),
    "text.secondary":  ("#5C6371", "#B8C1CE"),
    "text.disabled":   ("#A0A6B2", "#828B9B"),
    "accent.default":  ("#D92020", "#D93636"),
    "accent.hover":    ("#C41A1A", "#CC2C2C"),
    "accent.pressed":  ("#A81515", "#B92424"),
    "accent.on":       ("#FFFFFF", "#FFFFFF"),
    "select.bg":       ("#E6EEFD", "#3B4C72"),
    "select.mark":     ("#2563EB", "#8DB3F7"),
    "select.on":       ("#FFFFFF", "#1E232B"),   # the tick on select.mark
    "chip.on":         ("#D5E3FD", "#48649C"),   # the chosen chip, a step's number
    "chip.text":       ("#1B4CC4", "#F1F5FE"),
    "focus.ring":      ("#2563EB", "#9DBEF8"),
    "status.success":  ("#13783A", "#8CE8B4"),
    "status.warning":  ("#8F4A0A", "#F6D28A"),
    "status.danger":   ("#B91C1C", "#FFC2BC"),
    "status.info":     ("#1D55C9", "#B7CEF8"),
}


# ─────────────────────────────────────────────────────────────────────────────
# Colour helpers
# ─────────────────────────────────────────────────────────────────────────────
def _rgb(hex_: str) -> Tuple[int, int, int]:
    h = hex_.lstrip("#")[-6:]
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


def _hex(rgb: Tuple[float, float, float]) -> str:
    return "#" + "".join("{:02X}".format(max(0, min(255, int(round(c))))) for c in rgb)


def mix(a: str, b: str, t: float) -> str:
    """``t`` of colour ``a`` over ``1 - t`` of colour ``b`` (like CSS color-mix)."""
    ra, rb = _rgb(a), _rgb(b)
    return _hex(tuple(ra[i] * t + rb[i] * (1 - t) for i in range(3)))


def luminance(hex_: str) -> float:
    def lin(c: int) -> float:
        s = c / 255.0
        return s / 12.92 if s <= 0.03928 else ((s + 0.055) / 1.055) ** 2.4
    r, g, b = _rgb(hex_)
    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)


def contrast(a: str, b: str) -> float:
    la, lb = sorted((luminance(a), luminance(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)


# A derived value is a function of the variant's token values.
Value = Callable[[Dict[str, str]], str]


def _subtle(status: str) -> Callable[[Dict[str, str]], str]:
    """Badge background: the status colour at 12% (light) / 14% (dark) on surface."""
    def f(t: Dict[str, str]) -> str:
        share = 0.12 if luminance(t["bg.surface"]) > 0.5 else 0.14
        return mix(t[status], t["bg.surface"], share)
    return f


# ─────────────────────────────────────────────────────────────────────────────
# 2. Extra AG.* tokens derived from the semantic ones.
# ─────────────────────────────────────────────────────────────────────────────
DERIVED: Dict[str, Value] = {
    "row.hover":             lambda t: mix(t["select.bg"], t["bg.surface"], 0.5),
    "status.success.subtle": _subtle("status.success"),
    "status.warning.subtle": _subtle("status.warning"),
    "status.danger.subtle":  _subtle("status.danger"),
    "status.info.subtle":    _subtle("status.info"),
    "status.danger.hover":   lambda t: mix(t["status.danger"], t["bg.surface"], 0.18),   # Danger button
    "status.danger.pressed": lambda t: mix(t["status.danger"], t["bg.surface"], 0.24),
}


def ag_key(token: str, kind: str = "Color") -> str:
    """``bg.surface`` -> ``AG.Color.Bg.Surface``."""
    return "AG.{}.{}".format(kind, ".".join(p[:1].upper() + p[1:] for p in token.split(".")))


def resolve(variant: str) -> Dict[str, str]:
    """Every token (semantic + derived) as hex for one variant."""
    i = VARIANTS.index(variant)
    t = {k: v[i] for k, v in TOKENS.items()}
    for k, f in DERIVED.items():
        t[k] = f(t)
    return t


def palette(variant: str) -> Dict[str, Dict[str, str]]:
    """``{"colors": {key: hex}, "brushes": {key: color-key}}`` for one variant."""
    values = resolve(variant)
    return {"colors": {ag_key(k): v for k, v in values.items()},
            "brushes": {ag_key(k, "Brush"): ag_key(k) for k in values}}


def _argb(hex_: str) -> str:
    h = hex_.lstrip("#").upper()
    return "#" + (h if len(h) == 8 else "FF" + h)


def render(variant: str) -> str:
    p = palette(variant)
    out: List[str] = []
    w = out.append
    w('<!--')
    w('  AnonGee design system: {} {} palette, tokens {}.'.format(SYSTEM_NAME, variant.upper(), TOKENS_VERSION))
    w('')
    w('  GENERATED by tools/theme/build_palette.py. Do not edit by hand: change the')
    w('  token table there and run it. Colors.Light.xaml and Colors.Dark.xaml always')
    w('  hold the same keys; Themes/ThemePart.cs (Part="Palette") shows one of them.')
    w('')
    w('  Use the brushes with DynamicResource, never StaticResource: that is what lets')
    w('  open windows change between light and dark.')
    w('-->')
    w('<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"')
    w('                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">')
    w('')
    w('    <!-- Colors -->')
    width = max(len(k) for k in p["colors"]) + 2
    for k, v in p["colors"].items():
        w('    <Color x:Key="{}">{}</Color>'.format(k, _argb(v)))
    w('')
    w('    <!-- Brushes. Frozen by the XAML loader, so they are safe across threads. -->')
    for k, ck in p["brushes"].items():
        pad = " " * max(1, width - len(k))
        w('    <SolidColorBrush x:Key="{}"{}Color="{{StaticResource {}}}"/>'.format(k, pad, ck))
    w('')
    w('</ResourceDictionary>')
    return "\n".join(out) + "\n"


def target(variant: str) -> str:
    return os.path.join(THEMES_DIR, "Colors.{}.xaml".format(variant))


def main(argv: List[str]) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--check", action="store_true", help="exit 1 if the XAML on disk is stale")
    args = ap.parse_args(argv)
    stale = []
    for v in VARIANTS:
        text = render(v)
        path = target(v)
        current = open(path, encoding="utf-8").read() if os.path.exists(path) else None
        if current == text:
            continue
        if args.check:
            stale.append(os.path.relpath(path, _ROOT))
        else:
            with open(path, "w", encoding="utf-8", newline="\n") as fh:
                fh.write(text)
            print("wrote", os.path.relpath(path, _ROOT))
    if stale:
        print("stale (run tools/theme/build_palette.py):", ", ".join(stale))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
