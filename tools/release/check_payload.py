#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Check the staged add-in payload before the installer is compiled.

The release workflow downloads one build per Revit year into
``<payload>/R<year>/`` (the ``deploy/`` folder AnonGee.App stages). This makes
sure each one is something Revit can load and that we are allowed to ship:

* ``AnonGee.addin`` exists, is valid XML and its ``<Assembly>`` file exists;
* no Autodesk Revit API assembly is in the payload (compile-time only);
* every third-party DLL is listed in the installer's THIRD_PARTY_NOTICES.txt.

Usage::

    python tools/release/check_payload.py installer/addin/payload \
        --years 2025 2026 2027 --notices installer/addin/THIRD_PARTY_NOTICES.txt
"""

from __future__ import annotations

import argparse
import os
import sys
import xml.etree.ElementTree as ET
from typing import List, Sequence

__version__ = "1.0.0"

OWN_PREFIX = "AnonGee."
FORBIDDEN = ("RevitAPI.dll", "RevitAPIUI.dll", "AdWindows.dll", "UIFramework.dll")


def check_year(year_dir: str, notices_text: str) -> List[str]:
    """Return the problems found in one ``R<year>`` folder (empty list = fine)."""
    problems: List[str] = []
    manifest = os.path.join(year_dir, "AnonGee.addin")
    if not os.path.isfile(manifest):
        return ["%s: AnonGee.addin is missing" % year_dir]

    try:
        root = ET.parse(manifest).getroot()
    except ET.ParseError as error:
        return ["%s: AnonGee.addin is not valid XML (%s)" % (year_dir, error)]
    assemblies = [node.text or "" for node in root.iter("Assembly")]
    if not assemblies:
        problems.append("%s: AnonGee.addin has no <Assembly>" % year_dir)
    for assembly in assemblies:
        relative = assembly.strip().replace("\\", os.sep)
        if not os.path.isfile(os.path.join(year_dir, relative)):
            problems.append("%s: manifest points at missing %s" % (year_dir, assembly))

    for folder, _dirs, files in os.walk(year_dir):
        for name in files:
            if not name.lower().endswith(".dll"):
                continue
            if name in FORBIDDEN:
                problems.append("%s: %s must not be redistributed" % (folder, name))
            elif not name.startswith(OWN_PREFIX) and name not in notices_text:
                problems.append("%s: %s is not listed in THIRD_PARTY_NOTICES.txt" % (folder, name))
    return problems


def main(argv: Sequence[str] = None) -> int:
    parser = argparse.ArgumentParser(description="Check the staged add-in payload.")
    parser.add_argument("payload", help="folder holding R<year>/ subfolders")
    parser.add_argument("--years", nargs="+", required=True)
    parser.add_argument("--notices", required=True)
    parser.add_argument("--version", action="version", version=__version__)
    args = parser.parse_args(argv)

    with open(args.notices, encoding="utf-8") as handle:
        notices_text = handle.read()

    problems: List[str] = []
    for year in args.years:
        problems.extend(check_year(os.path.join(args.payload, "R%s" % year), notices_text))

    for problem in problems:
        print("::error::%s" % problem)
    if not problems:
        print("payload OK for Revit %s" % ", ".join(args.years))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
