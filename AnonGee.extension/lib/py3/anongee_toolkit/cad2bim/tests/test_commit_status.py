# -*- coding: utf-8 -*-
"""Every builder that commits a transaction group checks that it persisted.

Revit can roll a commit back without raising: error-severity failures at commit
time leave `Transaction.Commit()` returning RolledBack and the group returning
the same from `Assimilate()`. A builder that ignores those two statuses goes on
to report "created: N" for elements that are not in the model, and the JSON
export counts them too.

Every builder in run_builders.py captured both statuses and checked them with
`_persisted` except the footings pass, which threw both away. This pins the
rule for all of them, so the next builder written cannot drift the same way.
Standalone (no Revit): it reads the source with `ast`.
"""

import ast
import os
import unittest

_HERE = os.path.dirname(os.path.abspath(__file__))
_RUN_BUILDERS = os.path.join(os.path.dirname(_HERE), "run_builders.py")


def _functions_that_assimilate():
    """{name: FunctionDef} for every top-level function calling `.Assimilate()`."""
    with open(_RUN_BUILDERS, encoding="utf-8") as handle:
        tree = ast.parse(handle.read())
    found = {}
    for node in tree.body:
        if not isinstance(node, ast.FunctionDef):
            continue
        for inner in ast.walk(node):
            if (isinstance(inner, ast.Call)
                    and isinstance(inner.func, ast.Attribute)
                    and inner.func.attr == "Assimilate"):
                found[node.name] = node
                break
    return found


def _calls(function, name):
    return any(isinstance(n, ast.Call) and isinstance(n.func, ast.Name)
               and n.func.id == name for n in ast.walk(function))


def _status_is_kept(function, method):
    """True if every `<x>.<method>()` call has its result assigned to a name."""
    kept, bare = 0, 0
    for node in ast.walk(function):
        if isinstance(node, ast.Assign) and isinstance(node.value, ast.Call):
            func = node.value.func
            if isinstance(func, ast.Attribute) and func.attr == method:
                kept += 1
        if isinstance(node, ast.Expr) and isinstance(node.value, ast.Call):
            func = node.value.func
            if isinstance(func, ast.Attribute) and func.attr == method:
                bare += 1
    return kept > 0 and bare == 0


class EveryGroupCommitIsChecked(unittest.TestCase):

    def test_there_are_builders_to_check(self):
        # Guards the test itself: if the scan finds nothing, it proves nothing.
        self.assertGreaterEqual(len(_functions_that_assimilate()), 5)

    def test_the_footings_pass_is_among_them(self):
        self.assertIn("_create_footings", _functions_that_assimilate())

    def test_commit_and_assimilate_results_are_kept(self):
        for name, function in sorted(_functions_that_assimilate().items()):
            with self.subTest(builder=name):
                self.assertTrue(_status_is_kept(function, "Commit"),
                                "{0} discards Transaction.Commit()'s status".format(name))
                self.assertTrue(_status_is_kept(function, "Assimilate"),
                                "{0} discards TransactionGroup.Assimilate()'s status".format(name))

    def test_both_statuses_are_checked_with_persisted(self):
        for name, function in sorted(_functions_that_assimilate().items()):
            with self.subTest(builder=name):
                self.assertTrue(_calls(function, "_persisted"),
                                "{0} never checks that its commit persisted".format(name))
                self.assertTrue(_calls(function, "_rollback_alert"),
                                "{0} never tells the user about a rollback".format(name))


if __name__ == "__main__":
    unittest.main()
