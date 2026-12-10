# -*- coding: utf-8 -*-
"""Tests for tools/release/check_payload.py, the installer payload gate.

Run with the other root tests:  python -m unittest discover -s tests -t .
"""

import importlib.util
import io
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout

_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
_SCRIPT = os.path.join(_ROOT, "tools", "release", "check_payload.py")
_NOTICES = os.path.join(_ROOT, "installer", "addin", "THIRD_PARTY_NOTICES.txt")
_MANIFEST = os.path.join(_ROOT, "src", "AnonGee.App", "AnonGee.addin")

_spec = importlib.util.spec_from_file_location("anongee_check_payload", _SCRIPT)
cp = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = cp
_spec.loader.exec_module(cp)


def _touch(path, text=""):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as handle:
        handle.write(text)


class CheckPayloadTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.year = os.path.join(self._tmp.name, "R2026")
        with open(_MANIFEST, encoding="utf-8") as handle:
            _touch(os.path.join(self.year, "AnonGee.addin"), handle.read())
        _touch(os.path.join(self.year, "AnonGee", "AnonGee.App.dll"))
        _touch(os.path.join(self.year, "AnonGee", "ClosedXML.dll"))
        with open(_NOTICES, encoding="utf-8") as handle:
            self.notices = handle.read()

    def tearDown(self):
        self._tmp.cleanup()

    def test_valid_payload_passes(self):
        self.assertEqual(cp.check_year(self.year, self.notices), [])

    def test_missing_manifest(self):
        os.remove(os.path.join(self.year, "AnonGee.addin"))
        self.assertIn("AnonGee.addin is missing", cp.check_year(self.year, self.notices)[0])

    def test_manifest_points_at_missing_assembly(self):
        os.remove(os.path.join(self.year, "AnonGee", "AnonGee.App.dll"))
        self.assertTrue(any("missing" in p for p in cp.check_year(self.year, self.notices)))

    def test_unlisted_third_party_dll_fails(self):
        _touch(os.path.join(self.year, "AnonGee", "Newtonsoft.Json.dll"))
        problems = cp.check_year(self.year, self.notices)
        self.assertTrue(any("Newtonsoft.Json.dll is not listed" in p for p in problems))

    def test_revit_api_must_not_ship(self):
        _touch(os.path.join(self.year, "AnonGee", "RevitAPI.dll"))
        problems = cp.check_year(self.year, self.notices)
        self.assertTrue(any("must not be redistributed" in p for p in problems))

    def test_command_line_exit_codes(self):
        with redirect_stdout(io.StringIO()):
            ok = cp.main([self._tmp.name, "--years", "2026", "--notices", _NOTICES])
            missing = cp.main([self._tmp.name, "--years", "2027", "--notices", _NOTICES])
        self.assertEqual((ok, missing), (0, 1))


if __name__ == "__main__":
    unittest.main()
