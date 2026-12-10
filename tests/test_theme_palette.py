# -*- coding: utf-8 -*-
"""Static checks on the C# theme (src/AnonGee.UI/Themes), Blockwork Soft.

WPF resolves ``StaticResource`` at run time, inside Revit. A key that is
misspelled, missing from one theme variant, or used before the dictionary that
defines it is merged builds fine and then throws ``XamlParseException`` the
first time a window opens. None of that can be seen on the machine that runs
this suite, so it is checked here, from the XAML text:

* the generated palettes are up to date with ``tools/theme/build_palette.py``;
* ``Colors.Light.xaml`` and ``Colors.Dark.xaml`` define exactly the same keys;
* every key a theme dictionary references is defined earlier in merge order
  (StaticResource cannot look forward);
* every key a tool window or C# lookup names exists in the theme or its own file;
* the colour pairs the design relies on meet WCAG 2.1 AA, in both variants;
* the embedded fonts exist, are listed in the project, and carry the family
  names Typography.xaml asks for.

Standard library only. Run with the rest of the suite:
``python -m unittest discover -s tests -t .``
"""
from __future__ import annotations

import glob
import importlib.util
import os
import re
import struct
import unittest
import xml.etree.ElementTree as ET

_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
_SRC = os.path.join(_ROOT, "src")
_THEMES = os.path.join(_SRC, "AnonGee.UI", "Themes")
_X = "{http://schemas.microsoft.com/winfx/2006/xaml}"
_REF = re.compile(r"\{(?:Static|Dynamic)Resource\s+(?:ResourceKey=)?([^}\s,]+)\s*\}")
_CS_LOOKUP = re.compile(r'(?:FindResource|TryFindResource|Brush)\("([A-Za-z.]+)"\)')

#: Merge order of Themes/Theme.xaml. PaletteDictionary loads one Colors.* file.
_MERGE_ORDER = ("Metrics.xaml", "Typography.xaml", "Controls.xaml", "Panels.xaml",
                "Icons.xaml", "Data.xaml", "Frame.xaml")


def _load_builder():
    path = os.path.join(_ROOT, "tools", "theme", "build_palette.py")
    spec = importlib.util.spec_from_file_location("anongee_build_palette", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


BUILD = _load_builder()


def _keys_in_order(path):
    """``x:Key`` values of a XAML file, in document order."""
    return [el.get(_X + "Key") for el in ET.parse(path).getroot().iter() if el.get(_X + "Key")]


def _refs(text):
    return _REF.findall(text)


def _hex_colors(path):
    out = {}
    for el in ET.parse(path).getroot():
        if el.tag.endswith("}Color") and el.get(_X + "Key"):
            out[el.get(_X + "Key")] = (el.text or "").strip()
    return out


def _ttf_names(path):
    """``{nameID: str}`` for Windows-platform records of a TrueType name table."""
    with open(path, "rb") as fh:
        data = fh.read()
    num_tables = struct.unpack(">H", data[4:6])[0]
    for i in range(num_tables):
        tag, _, offset, _ = struct.unpack(">4sIII", data[12 + 16 * i: 28 + 16 * i])
        if tag != b"name":
            continue
        _, count, string_offset = struct.unpack(">HHH", data[offset: offset + 6])
        names = {}
        for j in range(count):
            rec = data[offset + 6 + 12 * j: offset + 18 + 12 * j]
            platform, _, _, name_id, length, str_off = struct.unpack(">HHHHHH", rec)
            if platform == 3:
                start = offset + string_offset + str_off
                names[name_id] = data[start: start + length].decode("utf-16-be")
        return names
    return {}


class GeneratedPaletteTests(unittest.TestCase):

    def test_palettes_are_up_to_date(self):
        for variant in BUILD.VARIANTS:
            with open(BUILD.target(variant), encoding="utf-8") as fh:
                self.assertEqual(fh.read(), BUILD.render(variant),
                                 "Colors.{0}.xaml is stale: run tools/theme/build_palette.py".format(variant))

    def test_light_and_dark_define_the_same_keys(self):
        light = _keys_in_order(BUILD.target("Light"))
        dark = _keys_in_order(BUILD.target("Dark"))
        self.assertEqual(light, dark)
        self.assertEqual(len(light), len(set(light)), "duplicate key in a palette")

    def test_every_semantic_token_has_a_brush(self):
        keys = set(_keys_in_order(BUILD.target("Light")))
        for token in BUILD.TOKENS:
            self.assertIn(BUILD.ag_key(token), keys)
            self.assertIn(BUILD.ag_key(token, "Brush"), keys)

    def test_csharp_version_matches_the_generator(self):
        with open(os.path.join(_THEMES, "AnonGeeTheme.cs"), encoding="utf-8") as fh:
            source = fh.read()
        self.assertIn('TokensVersion = "{0}"'.format(BUILD.TOKENS_VERSION), source)
        self.assertRegex(BUILD.TOKENS_VERSION, r"^\d+\.\d+\.\d+$")


class ResourceResolutionTests(unittest.TestCase):

    @classmethod
    def setUpClass(cls):
        cls.palette = _keys_in_order(BUILD.target("Light"))
        cls.theme_keys = set(cls.palette)
        for name in _MERGE_ORDER:
            cls.theme_keys.update(_keys_in_order(os.path.join(_THEMES, name)))

    def test_theme_xaml_merges_the_expected_dictionaries(self):
        with open(os.path.join(_THEMES, "Theme.xaml"), encoding="utf-8") as fh:
            text = fh.read()
        self.assertIn("<themes:PaletteDictionary/>", text)
        merged = re.findall(r"component/Themes/([A-Za-z.]+\.xaml)", text)
        self.assertEqual(tuple(m for m in merged if m != "Theme.xaml"), _MERGE_ORDER)

    def test_theme_references_resolve_in_merge_order(self):
        """StaticResource may only name a key that is already defined."""
        known = set(self.palette)
        for name in _MERGE_ORDER:
            path = os.path.join(_THEMES, name)
            with open(path, encoding="utf-8") as fh:
                text = fh.read()
            # Walk the file: a key becomes known at the element that defines it.
            for match in re.finditer(r'x:Key="([^"]+)"|' + _REF.pattern, text):
                if match.group(1):
                    known.add(match.group(1))
                    continue
                key = match.group(2)
                if key not in known:
                    self.fail("{0}: '{1}' is used before it is defined".format(name, key))

    def test_palette_brushes_reference_their_own_colours(self):
        for variant in BUILD.VARIANTS:
            path = BUILD.target(variant)
            colours = set(_hex_colors(path))
            with open(path, encoding="utf-8") as fh:
                for key in _refs(fh.read()):
                    self.assertIn(key, colours, "{0}: brush names missing colour {1}".format(variant, key))

    def test_tool_xaml_names_only_existing_keys(self):
        missing = []
        for path in glob.glob(os.path.join(_SRC, "**", "*.xaml"), recursive=True):
            if os.sep + "Themes" + os.sep in path or os.sep + "obj" + os.sep in path:
                continue
            with open(path, encoding="utf-8") as fh:
                text = fh.read()
            local = set(re.findall(r'x:Key="([^"]+)"', text))
            for key in _refs(text):
                if key not in self.theme_keys and key not in local:
                    missing.append("{0}: {1}".format(os.path.relpath(path, _ROOT), key))
        self.assertEqual(missing, [])

    def test_csharp_lookups_name_existing_keys(self):
        missing = []
        for path in glob.glob(os.path.join(_SRC, "**", "*.cs"), recursive=True):
            if os.sep + "obj" + os.sep in path:
                continue
            with open(path, encoding="utf-8") as fh:
                for key in _CS_LOOKUP.findall(fh.read()):
                    if key not in self.theme_keys:
                        missing.append("{0}: {1}".format(os.path.relpath(path, _ROOT), key))
        self.assertEqual(missing, [])


class ContrastTests(unittest.TestCase):
    """WCAG 2.1 AA, computed from the generated XAML for both variants."""

    TEXT = 4.5      # 1.4.3 normal text
    NON_TEXT = 3.0  # 1.4.11 control boundaries and focus indicators

    def _check(self, fg, bg, minimum):
        for variant in BUILD.VARIANTS:
            colours = _hex_colors(BUILD.target(variant))
            a, b = colours[fg][-6:], colours[bg][-6:]
            ratio = BUILD.contrast("#" + a, "#" + b)
            self.assertGreaterEqual(ratio, minimum, "{0}: {1} on {2} is {3:.2f}:1".format(variant, fg, bg, ratio))

    def test_body_text(self):
        for fg in ("AG.Color.Text.Primary", "AG.Color.Text.Secondary"):
            for bg in ("AG.Color.Bg.Canvas", "AG.Color.Bg.Surface", "AG.Color.Bg.Raised",
                       "AG.Color.Bg.Sunken", "AG.Color.Select.Bg", "AG.Color.Row.Hover"):
                self._check(fg, bg, self.TEXT)

    def test_primary_button_label(self):
        for bg in ("AG.Color.Accent.Default", "AG.Color.Accent.Hover", "AG.Color.Accent.Pressed"):
            self._check("AG.Color.Accent.On", bg, self.TEXT)

    def test_title_bar_text(self):
        for fg in ("AG.Color.TitleBar.Text", "AG.Color.TitleBar.Muted"):
            self._check(fg, "AG.Color.TitleBar.Bg", self.TEXT)

    def test_status_text_on_surface_and_badges(self):
        for status in ("Success", "Warning", "Danger", "Info"):
            fg = "AG.Color.Status." + status
            self._check(fg, "AG.Color.Bg.Surface", self.TEXT)
            self._check(fg, fg + ".Subtle", self.TEXT)

    def test_control_boundaries_and_focus(self):
        for fg in ("AG.Color.Line.Strong", "AG.Color.Focus.Ring", "AG.Color.Accent.Default"):
            for bg in ("AG.Color.Bg.Surface", "AG.Color.Bg.Canvas", "AG.Color.Bg.Raised"):
                self._check(fg, bg, self.NON_TEXT)

    def test_focus_is_not_the_error_colour(self):
        for variant in BUILD.VARIANTS:
            colours = _hex_colors(BUILD.target(variant))
            self.assertNotEqual(colours["AG.Color.Focus.Ring"], colours["AG.Color.Status.Danger"])
            self.assertNotEqual(colours["AG.Color.Focus.Ring"], colours["AG.Color.Accent.Default"])


class FontTests(unittest.TestCase):

    def test_fonts_are_embedded_with_the_names_typography_uses(self):
        fonts_dir = os.path.join(_THEMES, "Fonts")
        families = set()
        for path in glob.glob(os.path.join(fonts_dir, "*.ttf")):
            names = _ttf_names(path)
            families.add(names.get(16) or names.get(1))
        with open(os.path.join(_THEMES, "Typography.xaml"), encoding="utf-8") as fh:
            wanted = set(re.findall(r"Themes/Fonts/#([^,<]+)", fh.read()))
        self.assertTrue(wanted)
        self.assertLessEqual({w.strip() for w in wanted}, families)
        self.assertTrue(os.path.isfile(os.path.join(fonts_dir, "OFL.txt")))

    def test_project_embeds_the_fonts_as_wpf_resources(self):
        with open(os.path.join(_SRC, "AnonGee.UI", "AnonGee.UI.csproj"), encoding="utf-8") as fh:
            self.assertIn('<Resource Include="Themes\\Fonts\\*.ttf" />', fh.read())


if __name__ == "__main__":
    unittest.main()
