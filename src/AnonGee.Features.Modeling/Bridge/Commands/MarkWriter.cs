using AnonGee.Core.Bridge;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Structural;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary>Where a mark goes, for every element the bridge places.</summary>
/// <remarks>
/// <para>Ported from <c>commands/_marks.py</c>. Two parameters, two different jobs, and getting
/// them the wrong way round is what produced <i>Elements have duplicate "Mark" values</i> on
/// the first real run:</para>
/// <para><b>Revit's Mark</b> is expected to be unique per instance. It gets the key
/// (<c>C1-A1-S1</c>, <c>F1-A1</c>), which is unique by construction because position and level
/// are what identify an element.</para>
/// <para><b>The schedule mark</b> is the label a schedule groups by, and it repeats on purpose.
/// It goes to the first parameter that exists of the list INFO names under
/// <c>SCHEDULE_MARK_PARAM</c> (for example <c>S_ScheduleMark, ID, Comments</c>). Which one was
/// used is reported once, because falling back silently would leave a schedule reading
/// <c>S_ScheduleMark</c> empty while the values sat in Comments, where nobody looked.</para>
/// </remarks>
internal sealed class MarkWriter
{
    private readonly IReadOnlyList<string> _names;
    private readonly List<BridgeFinding> _findings;
    private readonly HashSet<string> _reported;

    /// <summary>A writer for one run. <paramref name="reported"/> is the run's once-only set.</summary>
    public MarkWriter(IReadOnlyList<string> names, List<BridgeFinding> findings, HashSet<string> reported)
    {
        _names = names;
        _findings = findings;
        _reported = reported;
    }

    /// <summary>Writes both marks on one element. Requires a transaction.</summary>
    public void Write(Element element, PlacementRow row, string? label = null)
    {
        SetBuiltInMark(element, row.UniqueMark);
        SetScheduleMark(element, row, label);
    }

    private static void SetBuiltInMark(Element element, string mark)
    {
        try
        {
            if (element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) is { IsReadOnly: false } parameter)
            {
                parameter.Set(mark ?? string.Empty);
            }
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Bridge: Mark '{mark}' not written on {element.Id.Value}: {ex.Message}");
        }
    }

    private void SetScheduleMark(Element element, PlacementRow row, string? label)
    {
        // The generated label when there is one, and the sheet's own Mark when there is not:
        // a workbook with no NAMING sheet still schedules.
        label = string.IsNullOrEmpty(label) ? row.Mark : label;
        if (string.IsNullOrEmpty(label))
        {
            return;
        }

        if (_names.Count == 0)
        {
            if (_reported.Add("unset"))
            {
                _findings.Add(BridgeFinding.Of("Info", row.Row,
                    $"the schedule mark ('{label}') was not written: INFO has no {ScheduleLabels.LabelKey} saying which parameter carries it. "
                    + "Revit's own Mark holds the unique key instead, because a repeating Mark is what Revit warns about."));
            }

            return;
        }

        for (var index = 0; index < _names.Count; index++)
        {
            var name = _names[index];
            if (element.LookupParameter(name) is not { IsReadOnly: false } parameter)
            {
                continue;
            }

            try
            {
                if (!parameter.Set(label))
                {
                    continue;
                }
            }
            catch (RevitException ex)
            {
                FileLog.Info($"Bridge: schedule mark not written to '{name}' on {element.Id.Value}: {ex.Message}");
                continue;
            }

            if (index > 0 && _reported.Add("fell-back"))
            {
                _findings.Add(BridgeFinding.Of("Warning", row.Row,
                    $"the schedule mark went into '{name}', not '{_names[0]}' — this element's category has no '{_names[0]}' in this model. "
                    + $"A schedule reading '{_names[0]}' will be empty."));
            }

            return;
        }

        if (_reported.Add("none"))
        {
            _findings.Add(BridgeFinding.Of("Warning", row.Row,
                $"none of {string.Join(", ", _names.Select(n => $"'{n}'"))} exists on this element in this model, so the schedule mark was not written. "
                + "Bind one as an instance text parameter."));
        }
    }
}
