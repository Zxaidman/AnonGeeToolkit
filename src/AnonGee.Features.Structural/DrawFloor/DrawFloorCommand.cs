using System.Diagnostics;
using System.Globalization;
using System.Windows.Input;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Features.Structural.Slabs;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Lists;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural.DrawFloor;

/// <summary>
/// Click inside a region closed by structural framing and columns in a plan view; a structural
/// floor or foundation slab is created with its boundary on the inner faces of those elements.
/// </summary>
/// <remarks>
/// <para>Ported from <c>StrucBIM.stack/DrawFloor.pushbutton</c> (Hatch Slab 1.4.1).</para>
/// <para>
/// Workflow: pick a kind and a type, click regions, Esc, pick another type, click more. Esc at
/// the type dialog (so Esc twice) or Finish closes the tool. The geometry scan happens once and
/// is shared by every round and, while the model does not change, by later runs. Shift-click
/// the button or choose "Rescan geometry" to read the model again.
/// </para>
/// <para>
/// A one-shot command, not a window: the work is picking in the view, and each slab is its own
/// transaction ("AnonGee · Draw Floor") so Ctrl+Z removes the last one.
/// </para>
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class DrawFloorCommand : AnonGeeCommand
{
    /// <summary>Ribbon key and icon folder.</summary>
    public const string ToolKey = "DrawFloor";

    private const string Title = "Draw Floor";
    private const string Rescan = "Rescan geometry";
    private const string Finish = "Finish";

    /// <summary>A pick cancelled this soon after the prompt opened is the key that closed the previous dialog, not the user.</summary>
    private static readonly TimeSpan SpuriousCancel = TimeSpan.FromMilliseconds(250);

    private static readonly string[] Choices = [SlabKind.Floor.DisplayName(), SlabKind.Foundation.DisplayName(), Rescan, Finish];

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var services = ServiceHost.Provider;
        var dialogs = services.GetRequiredService<IDialogService>();
        var scanner = services.GetRequiredService<RegionScanner>();

        var uiDocument = app.ActiveUIDocument ?? throw new InvalidOperationException("Open a model first.");
        var document = uiDocument.Document;
        if (document.ActiveView is not ViewPlan view)
        {
            dialogs.Alert(Title, "Run this from a plan view (floor plan or structural plan).", MessageKind.Warning);
            return Result.Cancelled;
        }

        if (view.GenLevel is not { } level)
        {
            dialogs.Alert(Title, "This plan view has no associated level.", MessageKind.Warning);
            return Result.Cancelled;
        }

        var session = new Session(uiDocument, view, level, dialogs);
        try
        {
            var force = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (!session.Scan(scanner, force))
            {
                return Result.Cancelled;
            }

            EnsureSketchPlane(view, level.Elevation);
            while (true)
            {
                var choice = dialogs.Choose(Title, session.Prompt(), Choices);
                if (choice < 0 || Choices[choice] == Finish)
                {
                    break;
                }

                if (Choices[choice] == Rescan)
                {
                    if (!session.Scan(scanner, force: true))
                    {
                        break;
                    }

                    continue;
                }

                var kind = choice == 0 ? SlabKind.Floor : SlabKind.Foundation;
                var type = PickType(document, kind, dialogs);
                if (type is null)
                {
                    break;
                }

                session.DrawRound(type, kind);
            }
        }
        catch (OperationCanceledException)
        {
            // Cancel in the scan's progress window: nothing was created.
            return Result.Cancelled;
        }

        session.ShowReport();
        return Result.Succeeded;
    }

    private static FloorType? PickType(Document document, SlabKind kind, IDialogService dialogs)
    {
        var types = SlabCategories.TypesOf(document, kind);
        if (types.Count == 0)
        {
            dialogs.Alert(Title, $"No {kind.DisplayName().ToLowerInvariant()} types found in this project.", MessageKind.Warning);
            return null;
        }

        var rows = types
            .Select(t => new SelectableItem<long>(t.Id.Value, SlabCategories.TypeName(t), t.Id.Value.ToString(CultureInfo.InvariantCulture)))
            .ToList();
        var picked = dialogs.Pick(new PickListRequest<long>(Title, $"Pick a {kind.DisplayName().ToLowerInvariant()} type", rows, "Use this type", AllowMultiple: false));
        return picked is { Count: > 0 } ? document.GetElement(new ElementId(picked[0])) as FloorType : null;
    }

    /// <summary>Picking a point needs a work plane on the view; plan views made by some templates have none.</summary>
    private static void EnsureSketchPlane(View view, double elevation)
    {
        if (view.SketchPlane is not null)
        {
            return;
        }

        var document = view.Document;
        document.Change($"AnonGee · {Title} (work plane)", () =>
        {
            view.SketchPlane = SketchPlane.Create(document, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(0, 0, elevation)));
        });
    }

    /// <summary>One run of the tool: the scan, the rounds, and what they produced.</summary>
    private sealed class Session(UIDocument uiDocument, ViewPlan view, Level level, IDialogService dialogs)
    {
        private readonly RunReport _report = new(Title);
        private readonly DrawFloorDiagnostics _diagnostics = new();
        private RegionScan? _scan;
        private bool _reused;
        private int _created;
        private int _rounds;

        /// <summary>Scans (or reuses the scan); false when there is nothing to draw in.</summary>
        public bool Scan(RegionScanner scanner, bool force)
        {
            try
            {
                _scan = scanner.Scan(view, force, out _reused);
                return true;
            }
            catch (RegionScanException ex)
            {
                dialogs.Alert(Title, ex.Message, MessageKind.Warning);
                return false;
            }
        }

        /// <summary>The type dialog's message, saying whether the scan was reused.</summary>
        public string Prompt()
        {
            var scan = _scan!;
            var state = _reused
                ? string.Create(CultureInfo.InvariantCulture, $"Reusing the scan from {(DateTime.Now - scan.ScannedAt).TotalSeconds:0} s ago ({scan.Map.Faces.Count} regions). Choose {Rescan} if the beams or columns moved.")
                : string.Create(CultureInfo.InvariantCulture, $"{scan.Map.Faces.Count} regions found in {scan.Elements} beams and columns.");
            var done = _created > 0 ? string.Create(CultureInfo.InvariantCulture, $"\n{Plural.Of(_created, "slab")} created so far.") : string.Empty;
            return $"What should be created? Esc or {Finish} closes the tool.\n\n{state}{done}";
        }

        /// <summary>One drawing round with a single type. Esc ends the round.</summary>
        public void DrawRound(FloorType type, SlabKind kind)
        {
            _rounds++;
            var scan = _scan!;
            var document = uiDocument.Document;
            var shortCurve = document.Application.ShortCurveTolerance;
            var typeName = SlabCategories.TypeName(type);
            var made = 0;
            var retried = false;
            _report.Detail($"Round {_rounds}: {typeName} ({kind.DisplayName()})");

            while (true)
            {
                XYZ pick;
                var started = Stopwatch.StartNew();
                try
                {
                    pick = uiDocument.Selection.PickPoint(ObjectSnapTypes.None, $"Click inside a region ({kind.DisplayName()}) - Esc to change type");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    // The Esc or click that closed the type dialog can reach the first pick and
                    // cancel it at once; retry that one time instead of ending the round.
                    if (started.Elapsed < SpuriousCancel && !retried)
                    {
                        retried = true;
                        continue;
                    }

                    break;
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
                {
                    FileLog.Error($"{Title}: PickPoint failed", ex);
                    _report.Failure($"Picking stopped: {ex.Message}");
                    break;
                }

                retried = false;
                var at = string.Create(CultureInfo.InvariantCulture, $"({pick.X:0.00}, {pick.Y:0.00})");
                var hit = scan.Map.Find(pick.X, pick.Y);
                if (hit is null)
                {
                    var gap = scan.Map.Index.NearestFaceDistance(pick.X, pick.Y) ?? -1;
                    Fail(scan, pick, string.Create(CultureInfo.InvariantCulture, $"No region at {at}; the nearest region centre is {gap:0.00} ft away."), "no region found at click", null);
                    continue;
                }

                var loop = RegionLoopBuilder.Build(scan.Map.Boundary(hit), level.Elevation, shortCurve);
                if (loop is null)
                {
                    Fail(scan, pick, $"Could not build a valid boundary at {at}.", "loop build failed", hit.Cycle);
                    continue;
                }

                try
                {
                    document.Change($"AnonGee · {Title}", () =>
                    {
                        SlabFactory.Create(document, [loop.Loop], type.Id, level.Id, structural: true, slopeArrow: null, slope: 0, out _);
                    });
                    made++;
                    var m2 = Length.FeetToMetres(Length.FeetToMetres(hit.Area));
                    _report.Detail(string.Create(CultureInfo.InvariantCulture,
                        $"  Created {typeName}: {m2:0.00} m² ({hit.Area:0.00} sq ft), {loop.CurveCount} curves ({loop.ArcCount} arcs)"));
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
                {
                    FileLog.Error($"{Title}: Floor.Create failed at {at}", ex);
                    Fail(scan, pick, $"Create failed at {at}: {ex.Message}", $"Floor.Create failed: {ex.Message}", hit.Cycle);
                }
                finally
                {
                    loop.Loop.Dispose();
                }
            }

            _created += made;
            _report.Detail($"  {Plural.Of(made, "slab")} this round.");
        }

        /// <summary>Shows what the run did. Nothing is shown when the user closed the tool without drawing.</summary>
        public void ShowReport()
        {
            if (_rounds == 0 && _report.Failures.Count == 0)
            {
                return;
            }

            _report.Headline = $"{Plural.Of(_created, "slab")} across {Plural.Of(_rounds, "round")}.";
            _report.Outcome = _created == 0
                ? (_report.Failures.Count > 0 ? RunOutcome.Failed : RunOutcome.NothingToDo)
                : _report.Outcome;
            _scan?.Describe(_report);
            if (_diagnostics.Files.Count > 0)
            {
                _report.Detail($"{_diagnostics.Files.Count} diagnostic JSON file(s) in {DrawFloorDiagnostics.Folder}");
            }

            dialogs.ShowReport(_report);
        }

        private void Fail(RegionScan scan, XYZ pick, string message, string note, IReadOnlyList<int>? chosen)
        {
            _report.Failure(message);
            _diagnostics.Write(view, scan, pick.X, pick.Y, note, chosen);
        }
    }
}
