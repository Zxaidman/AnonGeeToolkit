# -*- coding: utf-8 -*-
"""
AnonGee Toolkit
~~~~~~~~~~~~~~~
The shared CPython3 library behind the AnonGee pyRevit extension.

This package re-exports nothing. Import from the subpackage that owns a name::

    from anongee_toolkit.revit.transactions import RevitTransaction
    from anongee_toolkit.ui.xaml import load_xaml
    from anongee_toolkit import cad2bim

Keeping this file empty means importing one subpackage (cad2bim, say) does not
also load WPF, the Revit API and every dialog in the toolkit. Up to 1.0.0 this
file imported revit, ui, io and operations eagerly; 2.0.0 removed that, along
with the unused ``io`` (Excel COM writer) and ``operations`` (an older copy of
``lib/anongee_bulktools``) subpackages.

Package layout::

    anongee_toolkit/
    ├── revit/          Revit API helpers (transactions, parameters, units, ...)
    ├── ui/             WPF dialogs, XAML loading, native message boxes
    ├── utils/          General-purpose utilities (COM arrays, TSV, numerics)
    ├── structural/     Structural element creation (rebars, framing, ...)
    ├── commands/       Bridge commands that build model elements
    ├── bridge/         Excel bridge job handling
    ├── rc_automation/  RC Automation engine
    ├── cad2bim/        CAD-to-BIM conversion
    ├── cad2bim_audit/  Post-run reconciliation of a cad2bim job
    └── cad_qa/         Pre-flight check of a DXF before conversion
"""

__version__ = "2.0.0"
__author__ = "AnonGee"
