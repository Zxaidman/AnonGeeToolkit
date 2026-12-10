# -*- coding: utf-8 -*-
"""Tests for tools/release/next_version.py, the release workflow's version rules.

Run with the other root tests:  python -m unittest discover -s tests -t .
"""

import importlib.util
import io
import json
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout, redirect_stderr

_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
_SCRIPT = os.path.join(_ROOT, "tools", "release", "next_version.py")

_spec = importlib.util.spec_from_file_location("anongee_next_version", _SCRIPT)
nv = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = nv  # dataclasses look the module up by name
_spec.loader.exec_module(nv)


def plan(tags, branch, bump="patch", channel="alpha"):
    return nv.plan_release(tags, branch, bump, channel)


class VersionOrderingTests(unittest.TestCase):
    def test_semver_precedence(self):
        ordered = ["v1.0.0-alpha", "v1.0.0-alpha.1", "v1.0.0-alpha.beta", "v1.0.0-beta",
                   "v1.0.0-beta.2", "v1.0.0-beta.11", "v1.0.0-rc.1", "v1.0.0"]
        parsed = [nv.Version.parse_tag(t) for t in ordered]
        self.assertEqual(parsed, sorted(parsed))

    def test_non_release_tags_are_ignored(self):
        self.assertIsNone(nv.Version.parse_tag("latest"))
        self.assertIsNone(nv.Version.parse_tag("3.0.0"))      # no v prefix
        self.assertIsNone(nv.Version.parse_tag("v3.0"))
        self.assertIsNone(nv.Version.parse_tag("v03.0.0"))    # leading zero
        self.assertEqual(str(nv.Version.parse_tag("v3.0.0+build.5")), "3.0.0")


class BumpResolutionTests(unittest.TestCase):
    def test_label_wins_over_title(self):
        self.assertEqual(nv.resolve_bump(["release:minor"], "fix: x"), "minor")

    def test_highest_label_wins(self):
        self.assertEqual(nv.resolve_bump(["release:patch", "release:major"], ""), "major")

    def test_conventional_title(self):
        self.assertEqual(nv.resolve_bump([], "feat(ui): new theme"), "minor")
        self.assertEqual(nv.resolve_bump([], "fix!: drop Revit 2024"), "major")
        self.assertEqual(nv.resolve_bump([], "refactor(core)!: rename"), "major")
        self.assertEqual(nv.resolve_bump([], "fix: crash"), "patch")
        self.assertEqual(nv.resolve_bump([], "Port the rebar tools"), "patch")

    def test_labels_argument_formats(self):
        self.assertEqual(nv._parse_labels('["a", "release:minor"]'), ["a", "release:minor"])
        self.assertEqual(nv._parse_labels('[{"name": "release:major"}]'), ["release:major"])
        self.assertEqual(nv._parse_labels("a,b"), ["a", "b"])
        self.assertEqual(nv._parse_labels(""), [])


class DevReleaseTests(unittest.TestCase):
    def test_first_ever_release_is_3_0_0_prerelease(self):
        self.assertEqual(plan([], "dev").tag, "v3.0.0-alpha.1")

    def test_prerelease_counter_increments(self):
        tags = ["v3.0.0-alpha.1", "v3.0.0-alpha.2"]
        self.assertEqual(plan(tags, "dev", "minor").tag, "v3.0.0-alpha.3")

    def test_counter_is_numeric_not_lexical(self):
        tags = ["v3.0.0-alpha.%d" % n for n in range(1, 11)]
        self.assertEqual(plan(tags, "dev").tag, "v3.0.0-alpha.11")

    def test_after_stable_dev_bumps(self):
        tags = ["v3.0.0-alpha.4", "v3.0.0"]
        self.assertEqual(plan(tags, "dev", "patch").tag, "v3.0.1-alpha.1")
        self.assertEqual(plan(tags, "dev", "minor").tag, "v3.1.0-alpha.1")
        self.assertEqual(plan(tags, "dev", "major").tag, "v4.0.0-alpha.1")

    def test_prerelease_never_goes_backwards(self):
        # A minor PR opened 3.1.0; a later patch PR must stay on 3.1.0.
        tags = ["v3.0.0", "v3.1.0-alpha.1"]
        self.assertEqual(plan(tags, "dev", "patch").tag, "v3.1.0-alpha.2")

    def test_larger_bump_moves_the_core_up(self):
        tags = ["v3.0.0", "v3.0.1-alpha.3"]
        self.assertEqual(plan(tags, "dev", "minor").tag, "v3.1.0-alpha.1")

    def test_channel_moves_forward(self):
        tags = ["v3.0.0-alpha.7"]
        self.assertEqual(plan(tags, "dev", channel="beta").tag, "v3.0.0-beta.1")

    def test_channel_moving_backwards_fails(self):
        with self.assertRaises(nv.ReleaseError):
            plan(["v3.0.0-beta.2"], "dev", channel="alpha")

    def test_pyrevit_2x_tags_do_not_pull_below_3_0_0(self):
        self.assertEqual(plan(["v2.0.0", "v2.0.1"], "dev").tag, "v3.0.0-alpha.1")

    def test_file_version_has_four_numbers(self):
        result = plan([], "dev")
        self.assertEqual(result.file_version, "3.0.0.0")
        self.assertEqual(result.as_dict()["prerelease"], "true")


class MainReleaseTests(unittest.TestCase):
    def test_first_stable(self):
        self.assertEqual(plan([], "main").tag, "v3.0.0")

    def test_promotes_pending_prerelease(self):
        tags = ["v3.0.0", "v3.1.0-alpha.1", "v3.1.0-beta.2"]
        result = plan(tags, "main", "patch")
        self.assertEqual(result.tag, "v3.1.0")
        self.assertEqual(result.as_dict()["prerelease"], "false")

    def test_hotfix_without_pending_prerelease(self):
        self.assertEqual(plan(["v3.1.0"], "main", "patch").tag, "v3.1.1")

    def test_old_prereleases_below_stable_are_not_pending(self):
        tags = ["v3.0.0-alpha.9", "v3.0.0"]
        self.assertEqual(plan(tags, "main", "patch").tag, "v3.0.1")


class ReleaseNotesStartTests(unittest.TestCase):
    def test_main_notes_start_at_previous_stable(self):
        tags = ["v3.0.0", "v3.1.0-alpha.1", "v3.1.0-alpha.2"]
        self.assertEqual(plan(tags, "main").as_dict()["previous_tag"], "v3.0.0")

    def test_dev_notes_start_at_newest_tag(self):
        tags = ["v3.0.0", "v3.1.0-alpha.1"]
        self.assertEqual(plan(tags, "dev").as_dict()["previous_tag"], "v3.1.0-alpha.1")

    def test_first_release_has_no_start(self):
        self.assertEqual(plan([], "main").as_dict()["previous_tag"], "")


class GuardTests(unittest.TestCase):
    def test_rejects_other_branches(self):
        with self.assertRaises(nv.ReleaseError):
            plan([], "feature/x")

    def test_rejects_unknown_channel(self):
        with self.assertRaises(nv.ReleaseError):
            plan([], "dev", channel="nightly")


class CommandLineTests(unittest.TestCase):
    def test_writes_github_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            out_file = os.path.join(tmp, "out")
            stdout = io.StringIO()
            with redirect_stdout(stdout):
                code = nv.main(["--branch", "dev", "--tags", "v3.0.0-alpha.1",
                                "--title", "feat: x", "--github-output", out_file])
            self.assertEqual(code, 0)
            self.assertEqual(json.loads(stdout.getvalue())["tag"], "v3.0.0-alpha.2")
            with open(out_file, encoding="utf-8") as handle:
                lines = dict(line.strip().split("=", 1) for line in handle)
            self.assertEqual(lines["version"], "3.0.0-alpha.2")
            self.assertEqual(lines["file-version"], "3.0.0.0")
            self.assertEqual(lines["prerelease"], "true")

    def test_error_exit_code(self):
        with redirect_stdout(io.StringIO()), redirect_stderr(io.StringIO()):
            code = nv.main(["--branch", "dev", "--channel", "alpha", "--tags", "v3.0.0-rc.1"])
        self.assertEqual(code, 1)


if __name__ == "__main__":
    unittest.main()
