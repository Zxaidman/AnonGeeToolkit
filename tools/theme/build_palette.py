# -*- coding: utf-8 -*-
"""Generate the AnonGee WPF colour palettes from one token table.

The design system is **Plain** (tokens 2.0.0): flat, one weight of border, one
font, one size of control, in the spirit of Revit's own dialogs. Every colour in the C#
add-in comes from :data:`TOKENS` below. This script writes two dictionaries
with exactly the same keys, one per theme variant:

    src/AnonGee.UI/Themes/Colors.Light.xaml
    src/AnonGee.UI/Themes/Colors.Dark.xaml

``Themes/ThemePart.cs`` (Part="Palette") merges one of them at start-up, so a key that
exists in one file and not the other would break only one theme. Generating
both from one table makes that impossible, and ``tests/test_theme_palette.py``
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
from typing import Callable, Dict, List, Tuple, Union

TOKENS_VERSION = "2.0.0"
SYSTEM_NAME = "Plain"

_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
THEMES_DIR = os.path.join(_ROOT, "src", "AnonGee.UI", "Themes")
VARIANTS = ("Light", "Dark")

# ─────────────────────────────────────────────────────────────────────────────
# 1. Semantic tokens: (light, dark). Names map to XAML keys as
#    bg.surface -> AG.Color.Bg.Surface.
#
#    Light is neutral white and grey. Dark is Revit's blue-grey (approved by
#    Akshad 2026-12-10). Colour has three jobs only:
#      accent  red, the ONE main action of a window (ButtonPrimary)
#      select  blue, what is selected or checked (rows, tabs, check boxes, chips)
#      focus   blue, keyboard focus; never the same as the error red
# ─────────────────────────────────────────────────────────────────────────────
TOKENS: Dict[str, Tuple[str, str]] = {
    "bg.canvas":      ("#F3F3F3", "#323A46"),
    "bg.surface":     ("#FFFFFF", "#3B4453"),
    "bg.raised":      ("#F7F7F7", "#424B5A"),
    "bg.sunken":      ("#F0F0F0", "#363E4B"),
    "line.default":   ("#DCDCDC", "#4F596B"),
    "line.strong":    ("#878787", "#949FB1"),
    "text.primary":   ("#1F1F1F", "#F1F3F6"),
    "text.secondary": ("#5C5C5C", "#C5CCD6"),
    "text.disabled":  ("#A3A3A3", "#828B9B"),
    "accent.default": ("#C8372D", "#F27A70"),
    "accent.hover":   ("#AE2F26", "#F58E85"),
    "accent.pressed": ("#93271F", "#EE6D62"),
    "accent.on":      ("#FFFFFF", "#1E232B"),
    "accent.subtle":  ("#FBEAE8", "#55414A"),
    "select.bg":      ("#E5EFFA", "#44536B"),
    "select.mark":    ("#1A66C2", "#8DB3F7"),
    "focus.ring":     ("#2F6FDE", "#9DBEF8"),
    "status.success": ("#1E7A3C", "#8CE8B4"),
    "status.warning": ("#8A5A00", "#F6D28A"),
    "status.danger":  ("#B3261E", "#FFC2BC"),
    "status.info":    ("#1A66C2", "#B7CEF8"),
    "brand.red":      ("#E02020", "#E02020"),
    "brand.charcoal": ("#141414", "#141414"),
    "brand.silver":   ("#C0C8D8", "#C0C8D8"),
    # The title bar is the window's own surface: no coloured band.
    "titleBar.bg":    ("#FFFFFF", "#3B4453"),
    "titleBar.text":  ("#1F1F1F", "#F1F3F6"),
    "titleBar.muted": ("#5C5C5C", "#C5CCD6"),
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


def alpha(a: str, t: float) -> str:
    """``#AARRGGBB`` with opacity ``t`` (WPF colour syntax)."""
    return "#{:02X}{}".format(int(round(t * 255)), a.lstrip("#")[-6:])


def luminance(hex_: str) -> float:
    def lin(c: int) -> float:
        s = c / 255.0
        return s / 12.92 if s <= 0.03928 else ((s + 0.055) / 1.055) ** 2.4
    r, g, b = _rgb(hex_)
    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)


def contrast(a: str, b: str) -> float:
    la, lb = sorted((luminance(a), luminance(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)


# A palette value is a token name, a literal hex, or a function of the variant's
# token values. Literal hexes are the same in both themes.
Value = Union[str, Callable[[Dict[str, str]], str]]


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
    "status.danger.hover":          lambda t: mix(t["status.danger"], t["bg.surface"], 0.10),
}

# ─────────────────────────────────────────────────────────────────────────────
# 3. Legacy keys. Tool XAML written for the pyRevit theme still names these
#    (BrushPureWhite, BrushCharcoalBlack, ...). They keep their names (renaming
#    would be a major change for every tool) and now carry the colour of their
#    ROLE, so "PureWhite" is the surface colour, dark in the dark theme.
# ─────────────────────────────────────────────────────────────────────────────
LEGACY_COLORS: List[Tuple[str, Value]] = [
    ("ColorVividRed",        "accent.default"),
    ("ColorCharcoalBlack",   "text.primary"),
    ("ColorSilverSteel",     "brand.silver"),
    ("ColorPureWhite",       "bg.surface"),
    ("ColorOffWhite",        "bg.raised"),
    ("ColorMidGrey",         "text.secondary"),
    ("ColorLightBorder",     "line.default"),
    ("ColorSuccessGreen",    "status.success"),
    ("ColorCautionAmber",    "status.warning"),
    ("ColorErrorRed",        "status.danger"),
    ("ColorInfoBlue",        "status.info"),
    ("ColorVividRedHover",   "accent.hover"),
    ("ColorVividRedPressed", "accent.pressed"),
    ("ColorErrorRedHover",   "status.danger.hover"),
    ("ColorVividRed10",      "accent.subtle"),
    ("ColorOffWhiteHover",   "bg.sunken"),
    # Dockable-pane palette. It matches REVIT's grey, not ours, so it is the
    # same in both themes (see the comment in the generated file).
    ("ColorDarkCanvas",          "#383838"),
    ("ColorDarkSurface",         "#434347"),
    ("ColorDarkSurfaceHover",    "#4E4E55"),
    ("ColorDarkSurfacePressed",  "#5A5A63"),
    ("ColorDarkBorder",          "#4A4A4E"),
    ("ColorDarkBorderStrong",    "#9EA1AB"),
    ("ColorDarkTextPrimary",     "#F2F3F5"),
    ("ColorDarkTextMuted",       "#B4BBC8"),
    ("ColorDarkDisabled",        "#8A8D96"),
    ("ColorVividRedOnDark",      "#FF5F4C"),
    ("ColorSuccessGreenOnDark",  "#4ADE80"),
    ("ColorCautionAmberOnDark",  "#FBBF24"),
    ("ColorErrorRedOnDark",      "#FF9A93"),
    ("ColorInfoBlueOnDark",      "#8FC1FF"),
]

LEGACY_BRUSHES: List[Tuple[str, Value]] = [
    # Brand / role
    ("BrushVividRed",          "accent.default"),
    ("BrushCharcoalBlack",     "text.primary"),
    ("BrushSilverSteel",       "brand.silver"),
    ("BrushPureWhite",         "bg.surface"),
    ("BrushOffWhite",          "bg.raised"),
    ("BrushMidGrey",           "text.secondary"),
    ("BrushLightBorder",       "line.default"),
    ("BrushSuccessGreen",      "status.success"),
    ("BrushCautionAmber",      "status.warning"),
    ("BrushErrorRed",          "status.danger"),
    ("BrushInfoBlue",          "status.info"),
    # Hover / pressed
    ("BrushVividRedHover",     "accent.hover"),
    ("BrushVividRedPressed",   "accent.pressed"),
    ("BrushErrorRedHover",     "status.danger.hover"),
    ("BrushSecondaryHover",    "bg.sunken"),
    ("BrushGhostHover",        "bg.sunken"),
    # Disabled
    ("BrushDisabledBackground", "bg.sunken"),
    ("BrushDisabledForeground", "text.disabled"),
    # Buttons: only the primary action is filled. Secondary and neutral are the
    # same plain outline; danger is outlined red.
    ("BrushPrimaryForeground",   "accent.on"),
    ("BrushSecondaryBackground", "bg.surface"),
    ("BrushSecondaryBorder",     "line.strong"),
    ("BrushSecondaryForeground", "text.primary"),
    ("BrushNeutralBackground",   "bg.surface"),
    ("BrushNeutralForeground",   "text.primary"),
    ("BrushNeutralBorder",       "line.strong"),
    ("BrushDangerForeground",    "status.danger"),
    ("BrushGhostForeground",     "text.secondary"),
    # Inputs: one outer border; focus is blue so it never reads as an error.
    ("BrushInputBackground",   "bg.surface"),
    ("BrushInputBorder",       "line.strong"),
    ("BrushInputFocusBorder",  "focus.ring"),
    ("BrushInputErrorBorder",  "status.danger"),
    # Badges
    ("BrushSuccessBadgeBackground", "status.success.subtle"),
    ("BrushSuccessBadgeText",       "status.success"),
    ("BrushWarningBadgeBackground", "status.warning.subtle"),
    ("BrushWarningBadgeText",       "status.warning"),
    ("BrushErrorBadgeBackground",   "status.danger.subtle"),
    ("BrushErrorBadgeText",         "status.danger"),
    ("BrushInfoBadgeBackground",    "status.info.subtle"),
    ("BrushInfoBadgeText",          "status.info"),
    ("BrushBetaBadgeBackground",    "bg.sunken"),
    ("BrushBetaBadgeText",          "text.primary"),
    ("BrushActiveBadgeBackground",  "accent.default"),
    ("BrushActiveBadgeText",        "accent.on"),
    # Tables
    ("BrushTableHeaderBackground",  "bg.sunken"),
    ("BrushTableHeaderText",        "text.primary"),
    ("BrushTableRowHover",          "row.hover"),
    ("BrushTableRowSelected",       "select.bg"),
    ("BrushTableRowSelectedBorder", "select.mark"),
    # Dockable pane
    ("BrushDarkCanvas",          "ColorDarkCanvas"),
    ("BrushDarkSurface",         "ColorDarkSurface"),
    ("BrushDarkSurfaceHover",    "ColorDarkSurfaceHover"),
    ("BrushDarkSurfacePressed",  "ColorDarkSurfacePressed"),
    ("BrushDarkBorder",          "ColorDarkBorder"),
    ("BrushDarkBorderStrong",    "ColorDarkBorderStrong"),
    ("BrushDarkTextPrimary",     "ColorDarkTextPrimary"),
    ("BrushDarkTextSecondary",   "brand.silver"),
    ("BrushDarkTextMuted",       "ColorDarkTextMuted"),
    ("BrushDarkDisabled",        "ColorDarkDisabled"),
    ("BrushVividRedOnDark",      "ColorVividRedOnDark"),
    ("BrushSuccessGreenOnDark",  "ColorSuccessGreenOnDark"),
    ("BrushCautionAmberOnDark",  "ColorCautionAmberOnDark"),
    ("BrushErrorRedOnDark",      "ColorErrorRedOnDark"),
    ("BrushInfoBlueOnDark",      "ColorInfoBlueOnDark"),
]


def ag_key(token: str, kind: str = "Color") -> str:
    """``bg.surface`` -> ``AG.Color.Bg.Surface``."""
    return "AG.{}.{}".format(kind, ".".join(p[:1].upper() + p[1:] for p in token.split(".")))


def resolve(variant: str) -> Dict[str, str]:
    """Every token (semantic + derived) as hex for one variant."""
    i = VARIANTS.index(variant)
    t = {k: v[i] for k, v in TOKENS.items()}
    for k, f in DERIVED.items():
        t[k] = f(t) if callable(f) else f
    return t


def _legacy_value(v: Value, t: Dict[str, str], legacy: Dict[str, str]) -> str:
    if callable(v):
        return v(t)
    if v in t:
        return t[v]
    if v in legacy:
        return legacy[v]
    if v.startswith("#"):
        return v
    raise KeyError("unknown palette value: " + v)


def palette(variant: str) -> Dict[str, Dict[str, str]]:
    """``{"colors": {key: hex}, "brushes": {key: color-key}}`` for one variant."""
    t = resolve(variant)
    colors: Dict[str, str] = {}
    for tok in list(TOKENS) + list(DERIVED):
        colors[ag_key(tok)] = t[tok]
    for key, v in LEGACY_COLORS:
        colors[key] = _legacy_value(v, t, colors)
    brushes: Dict[str, str] = {}
    for tok in list(TOKENS) + list(DERIVED):
        brushes[ag_key(tok, "Brush")] = ag_key(tok)
    for key, v in LEGACY_BRUSHES:
        if isinstance(v, str) and v in colors:      # a legacy Color key
            brushes[key] = v
        elif isinstance(v, str) and v in t:         # a token
            brushes[key] = ag_key(v)
        else:
            raise KeyError("brush {} must name a token or a Color key".format(key))
    return {"colors": colors, "brushes": brushes}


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
    w('  hold the same keys; Themes/ThemePart.cs (Part="Palette") merges one of them.')
    w('')
    w('  AG.Color.* / AG.Brush.*  semantic tokens. Use these in new theme XAML.')
    w('  Color* / Brush*          legacy names kept for tool XAML written against the')
    w('                           pyRevit theme. Each now carries the colour of its')
    w('                           role: BrushPureWhite is the surface, BrushCharcoalBlack')
    w('                           is primary text, so both follow the theme variant.')
    w('  *OnDark                  dockable-pane palette matched to REVIT\'s own grey,')
    w('                           identical in both variants on purpose.')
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
