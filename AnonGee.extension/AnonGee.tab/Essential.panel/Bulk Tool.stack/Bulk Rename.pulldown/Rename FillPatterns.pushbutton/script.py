#! python3
# -*- coding: utf-8 -*-
"""Bulk Rename: FillPatterns. The tool itself lives in lib/anongee_bulktools."""

import os
import sys

TARGET = "fillpattern"


def _bootstrap_lib_path():
    """Put <extension>/lib on sys.path; pyRevit usually has, this makes it sure."""
    lib = os.path.normpath(os.path.join(
        os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "..", "..", "lib"))
    if os.path.isdir(lib) and lib not in sys.path:
        sys.path.insert(0, lib)


_bootstrap_lib_path()

from anongee_bulktools import bulk_rename  # noqa: E402

bulk_rename.main(TARGET, __revit__, os.path.dirname(os.path.abspath(__file__)))
