#!/usr/bin/env python3
"""Generate Revit ribbon icons (16 px and 32 px) from the 96 px brand masters.

Masters live in assets/brand/icons/<ToolKey>/icon.png, with an optional
icon.dark.png for Revit's dark theme. Each feature project embeds the generated
files under Resources/Icons/<ToolKey>/:

    icon-16.png  icon-32.png  [icon.dark-16.png  icon.dark-32.png]

Usage (from the repo root):

    python tools/icons/make_ribbon_icons.py src/AnonGee.Features.Essentials \\
        ToggleRevitLinks BulkDelete BulkRename ...

A tool key also matches its children: "BulkDelete" includes "BulkDelete.LineStyles".
Requires Pillow (pip install pillow). Re-run after changing a master; commit the output.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

from PIL import Image

REPO = Path(__file__).resolve().parents[2]
MASTERS = REPO / "assets" / "brand" / "icons"
SIZES = (16, 32)
VARIANTS = ("icon", "icon.dark")


def wanted(key: str, requested: list[str]) -> bool:
    return any(key == r or key.startswith(r + ".") for r in requested)


def render(master: Path, size: int, out: Path) -> None:
    with Image.open(master) as img:
        img = img.convert("RGBA")
        # LANCZOS keeps thin strokes legible at 16 px; 96 dpi metadata makes Revit
        # draw the file at its pixel size instead of rescaling it.
        img.resize((size, size), Image.Resampling.LANCZOS).save(out, dpi=(96, 96), optimize=True)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("project", type=Path, help="feature project folder, e.g. src/AnonGee.Features.Essentials")
    parser.add_argument("tools", nargs="+", help="tool keys to generate (prefix match)")
    args = parser.parse_args()

    dest_root = (REPO / args.project / "Resources" / "Icons").resolve()
    count = 0
    for folder in sorted(p for p in MASTERS.iterdir() if p.is_dir() and wanted(p.name, args.tools)):
        out_dir = dest_root / folder.name
        out_dir.mkdir(parents=True, exist_ok=True)
        for variant in VARIANTS:
            master = folder / f"{variant}.png"
            if not master.exists():
                continue
            for size in SIZES:
                render(master, size, out_dir / f"{variant}-{size}.png")
                count += 1
    if count == 0:
        print("No masters matched; check the tool keys.", file=sys.stderr)
        return 1
    print(f"Wrote {count} icons under {dest_root.relative_to(REPO)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
