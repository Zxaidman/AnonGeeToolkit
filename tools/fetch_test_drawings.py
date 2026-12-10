# -*- coding: utf-8 -*-
"""Restore the DXF test drawings that are kept off the working branches.

The drawings (about 98 MB) live on the ``backup/dxf-fixtures`` branch so that
``main`` and ``dev`` stay small to clone. The cad2bim, cad2bim_audit and CAD QA
unit tests skip the cases that need them, and ``run_regressions.py`` refuses to
run, until they are restored with:

    python tools/fetch_test_drawings.py            # from the repository root

What it does: fetches that one branch and writes each ``*.dxf`` it holds into
your working tree at the same path. It never stages, commits or checks anything
out -- the files are ignored by .gitignore, so ``git status`` stays clean.
Re-running overwrites them with the branch's current copies.

Offline, or shared with the C# port: set ``ANNOGEE_FIXTURES_DIR`` to a checkout
of that branch (or any folder laid out the same way, repository-relative paths)
and the drawings are copied from there instead of fetched:

    git worktree add ../annogee-fixtures backup/dxf-fixtures
    set ANNOGEE_FIXTURES_DIR=..\annogee-fixtures      (PowerShell: $env:ANNOGEE_FIXTURES_DIR=...)
    python tools/fetch_test_drawings.py
"""

import os
import shutil
import subprocess
import sys

BRANCH = "backup/dxf-fixtures"
REMOTE = "origin"


def _git(root, *args, binary=False):
    out = subprocess.run(["git", "-C", root] + list(args),
                         check=True, stdout=subprocess.PIPE)
    return out.stdout if binary else out.stdout.decode("utf-8")


def _copy_from(root, source):
    """Copy every *.dxf under `source` to the same relative path under `root`."""
    written, total = 0, 0
    for folder, _dirs, files in os.walk(source):
        if ".git" in folder.split(os.sep):
            continue
        for name in files:
            if not name.lower().endswith(".dxf"):
                continue
            src = os.path.join(folder, name)
            target = os.path.join(root, os.path.relpath(src, source))
            os.makedirs(os.path.dirname(target), exist_ok=True)
            shutil.copyfile(src, target)
            written += 1
            total += os.path.getsize(src)
    return written, total


def main():
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    source = os.environ.get("ANNOGEE_FIXTURES_DIR")
    if source:
        source = os.path.abspath(source)
        if not os.path.isdir(source):
            print("ANNOGEE_FIXTURES_DIR is not a folder: " + source)
            return 1
        print("Copying drawings from " + source + " ...")
        written, total = _copy_from(root, source)
        print("Restored {0} drawings ({1:.0f} MB).".format(written, total / 1e6))
        return 0 if written else 1
    print("Fetching {0}/{1} ...".format(REMOTE, BRANCH))
    _git(root, "fetch", "--quiet", REMOTE, BRANCH)
    listing = _git(root, "ls-tree", "-r", "-z", "FETCH_HEAD")
    written, total = 0, 0
    for entry in listing.split("\0"):
        if not entry:
            continue
        meta, path = entry.split("\t", 1)
        kind, sha = meta.split()[1:3]
        if kind != "blob" or not path.lower().endswith(".dxf"):
            continue
        target = os.path.join(root, *path.split("/"))
        os.makedirs(os.path.dirname(target), exist_ok=True)
        data = _git(root, "cat-file", "blob", sha, binary=True)
        with open(target, "wb") as handle:
            handle.write(data)
        written += 1
        total += len(data)
    print("Restored {0} drawings ({1:.0f} MB).".format(written, total / 1e6))
    return 0 if written else 1


if __name__ == "__main__":
    sys.exit(main())
