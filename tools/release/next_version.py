#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Work out the next release version of the AnonGee add-in from git tags.

Used by ``.github/workflows/release.yml`` when a pull request is merged into
``dev`` or ``main``. Standard library only, so it runs on any CI image.

Rules (semver 2.0.0, tags are ``v<version>``):

* **Bump level** comes from the merged pull request:
  a ``release:major`` / ``release:minor`` / ``release:patch`` label wins;
  otherwise the title's Conventional Commits prefix (``feat`` -> minor,
  ``type!:`` -> major, anything else -> patch).
* **main** produces a stable release. If ``dev`` already has pre-releases for a
  version above the latest stable one (for example ``3.1.0-alpha.4``), main
  promotes that version (``3.1.0``). Otherwise (a hotfix straight into main)
  it bumps the latest stable version by the bump level.
* **dev** produces a pre-release ``<core>-<channel>.<n>``: the core is the
  latest stable version bumped by the level, but never lower than a core dev
  has already pre-released, so pre-releases never go backwards. ``n`` counts
  up per core and channel.
* With no stable tag yet, the first core is ``FIRST_CORE`` (3.0.0, the first
  C# release; the pyRevit extension keeps its own 2.x line).

Every result is checked to be strictly greater than every existing tag, so a
channel switched backwards (beta -> alpha) fails instead of publishing a
version that sorts below an older one.

Command line::

    python tools/release/next_version.py --branch dev --channel alpha \
        --labels '["release:minor"]' --title "feat: add X" [--github-output FILE]

Prints a JSON object; with ``--github-output`` also appends ``key=value``
lines for ``$GITHUB_OUTPUT``.
"""

from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
from dataclasses import dataclass
from functools import total_ordering
from typing import Iterable, List, Optional, Sequence, Tuple

__version__ = "1.0.0"

FIRST_CORE = (3, 0, 0)
BUMP_LEVELS = ("patch", "minor", "major")
CHANNELS = ("alpha", "beta", "rc")
RELEASE_BRANCHES = ("dev", "main")

_SEMVER = re.compile(
    r"^v(?P<major>0|[1-9]\d*)\.(?P<minor>0|[1-9]\d*)\.(?P<patch>0|[1-9]\d*)"
    r"(?:-(?P<pre>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?"
    r"(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$"
)
# "feat: x", "feat(scope): x", "fix!: x", "refactor(ui)!: x"
_CONVENTIONAL = re.compile(r"^(?P<type>[a-zA-Z]+)(?:\([^)]*\))?(?P<bang>!)?:\s")


class ReleaseError(Exception):
    """A version cannot be produced safely; the workflow must stop."""


@total_ordering
@dataclass(frozen=True)
class Version:
    """A parsed semantic version (build metadata is dropped: it never orders)."""

    major: int
    minor: int
    patch: int
    pre: Tuple[str, ...] = ()

    @classmethod
    def parse_tag(cls, tag: str) -> Optional["Version"]:
        """Parse ``v1.2.3[-pre]``; return None for anything that is not a release tag."""
        match = _SEMVER.match(tag.strip())
        if not match:
            return None
        pre = tuple(match.group("pre").split(".")) if match.group("pre") else ()
        return cls(int(match.group("major")), int(match.group("minor")),
                   int(match.group("patch")), pre)

    @property
    def core(self) -> Tuple[int, int, int]:
        return (self.major, self.minor, self.patch)

    @property
    def is_prerelease(self) -> bool:
        return bool(self.pre)

    def __str__(self) -> str:
        text = "%d.%d.%d" % self.core
        return text + ("-" + ".".join(self.pre) if self.pre else "")

    # semver 2.0.0 section 11 precedence
    def _key(self):
        def ident(part: str):
            return (0, int(part), "") if part.isdigit() else (1, 0, part)
        # A release (no pre) sorts above any of its pre-releases.
        pre_key = (1,) if not self.pre else (0, tuple(ident(p) for p in self.pre))
        return (self.core, pre_key)

    def __lt__(self, other: "Version") -> bool:
        return self._key() < other._key()


@dataclass(frozen=True)
class Plan:
    """What the release workflow publishes."""

    version: Version
    bump: str
    branch: str
    previous: Optional[Version] = None  # where the release notes start


    @property
    def tag(self) -> str:
        return "v%s" % self.version

    @property
    def file_version(self) -> str:
        """Windows file/product version: four numbers, no pre-release text."""
        return "%d.%d.%d.0" % self.version.core

    def as_dict(self) -> dict:
        return {
            "version": str(self.version),
            "tag": self.tag,
            "file_version": self.file_version,
            "prerelease": "true" if self.version.is_prerelease else "false",
            "bump": self.bump,
            "branch": self.branch,
            "previous_tag": "v%s" % self.previous if self.previous else "",
        }


def bump_core(core: Tuple[int, int, int], level: str) -> Tuple[int, int, int]:
    major, minor, patch = core
    if level == "major":
        return (major + 1, 0, 0)
    if level == "minor":
        return (major, minor + 1, 0)
    if level == "patch":
        return (major, minor, patch + 1)
    raise ReleaseError("unknown bump level %r" % level)


def resolve_bump(labels: Iterable[str], title: str) -> str:
    """Bump level from PR labels first, then the title's Conventional Commits prefix."""
    found = {label.strip().lower() for label in labels}
    for level in reversed(BUMP_LEVELS):  # highest wins if several are set
        if "release:%s" % level in found:
            return level
    match = _CONVENTIONAL.match(title or "")
    if match:
        if match.group("bang"):
            return "major"
        if match.group("type").lower() == "feat":
            return "minor"
    if "BREAKING CHANGE" in (title or ""):
        return "major"
    return "patch"


def parse_tags(tags: Iterable[str]) -> List[Version]:
    return sorted(v for v in (Version.parse_tag(t) for t in tags) if v is not None)


def plan_release(tags: Sequence[str], branch: str, bump: str, channel: str) -> Plan:
    """Pure function: existing tags + merge target -> the next version."""
    if branch not in RELEASE_BRANCHES:
        raise ReleaseError("releases are cut only for %s, not %r" % (RELEASE_BRANCHES, branch))
    if bump not in BUMP_LEVELS:
        raise ReleaseError("bump must be one of %s, got %r" % (BUMP_LEVELS, bump))
    if channel not in CHANNELS:
        raise ReleaseError("channel must be one of %s, got %r" % (CHANNELS, channel))

    versions = parse_tags(tags)
    stables = [v for v in versions if not v.is_prerelease]
    latest_stable = stables[-1].core if stables else None
    # Cores dev has pre-released that main has not shipped yet.
    pending = sorted({v.core for v in versions
                      if v.is_prerelease and (latest_stable is None or v.core > latest_stable)})

    # FIRST_CORE is also a floor, so stray 2.x tags from the pyRevit line can
    # never pull the C# add-in below 3.0.0.
    bumped = FIRST_CORE if latest_stable is None else max(bump_core(latest_stable, bump), FIRST_CORE)

    if branch == "main":
        core = pending[-1] if pending else bumped
        version = Version(*core)
    else:
        core = max([bumped] + pending)
        same_channel = [int(v.pre[1]) for v in versions
                        if v.core == core and len(v.pre) == 2
                        and v.pre[0] == channel and v.pre[1].isdigit()]
        number = max(same_channel, default=0) + 1
        version = Version(*core, pre=(channel, str(number)))

    if versions and not version > versions[-1]:
        raise ReleaseError(
            "next version %s is not greater than existing tag v%s; "
            "was the pre-release channel moved backwards?" % (version, versions[-1]))
    if str(version) in {str(v) for v in versions}:
        raise ReleaseError("tag v%s already exists" % version)
    # Release notes: a stable release lists everything since the previous
    # stable one; a pre-release lists what changed since the newest tag.
    previous = (stables[-1] if stables else None) if branch == "main" else \
        (versions[-1] if versions else None)
    return Plan(version=version, bump=bump, branch=branch, previous=previous)


def git_tags(repo: str = ".") -> List[str]:
    out = subprocess.run(["git", "-C", repo, "tag", "--list", "v*"],
                         check=True, capture_output=True, text=True).stdout
    return [line for line in out.splitlines() if line.strip()]


def remote_tags(remote: str, repo: str = ".") -> List[str]:
    """Tags on the remote; works from a shallow checkout that fetched no tags."""
    out = subprocess.run(["git", "-C", repo, "ls-remote", "--tags", "--refs", remote, "v*"],
                         check=True, capture_output=True, text=True).stdout
    return [line.split("refs/tags/", 1)[1] for line in out.splitlines() if "refs/tags/" in line]


def _parse_labels(raw: str) -> List[str]:
    """Labels arrive as a JSON array of names (or of label objects) or as a comma list."""
    raw = (raw or "").strip()
    if not raw:
        return []
    if raw.startswith("["):
        items = json.loads(raw)
        return [item["name"] if isinstance(item, dict) else str(item) for item in items]
    return [part for part in raw.split(",") if part.strip()]


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--branch", required=True, choices=RELEASE_BRANCHES)
    parser.add_argument("--channel", default="alpha", choices=CHANNELS,
                        help="pre-release identifier for dev releases (default alpha)")
    parser.add_argument("--labels", default="", help="JSON array or comma list of PR labels")
    parser.add_argument("--title", default="", help="PR title (Conventional Commits prefix)")
    parser.add_argument("--bump", choices=BUMP_LEVELS, help="force a bump level")
    parser.add_argument("--tags", nargs="*", help="use these tags instead of reading git")
    parser.add_argument("--repo", default=".", help="git repository to read tags from")
    parser.add_argument("--remote", help="read tags from this remote (git ls-remote) "
                                         "instead of the local clone")
    parser.add_argument("--github-output", help="append key=value lines to this file")
    parser.add_argument("--version", action="version", version=__version__)
    args = parser.parse_args(argv)

    try:
        bump = args.bump or resolve_bump(_parse_labels(args.labels), args.title)
        if args.tags is not None:
            tags = args.tags
        elif args.remote:
            tags = remote_tags(args.remote, args.repo)
        else:
            tags = git_tags(args.repo)
        plan = plan_release(tags, args.branch, bump, args.channel)
    except (ReleaseError, ValueError, subprocess.CalledProcessError) as error:
        print("next_version: %s" % error, file=sys.stderr)
        return 1

    result = plan.as_dict()
    print(json.dumps(result, indent=2))
    if args.github_output:
        with open(args.github_output, "a", encoding="utf-8") as handle:
            for key, value in result.items():
                handle.write("%s=%s\n" % (key.replace("_", "-"), value))
    return 0


if __name__ == "__main__":
    sys.exit(main())
