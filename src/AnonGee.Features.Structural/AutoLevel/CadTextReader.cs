using System.Globalization;
using System.IO;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Levels;
using AnonGee.Core.Text;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>Text read out of a drawing file.</summary>
/// <param name="Entries">Every text, with its drawing position.</param>
/// <param name="Layers">Every layer that carried text, sorted.</param>
/// <param name="Note">"42 text entities on 3 layer(s)", or why reading stopped early.</param>
public sealed record CadTextResult(IReadOnlyList<TextEntry> Entries, IReadOnlyList<string> Layers, string Note);

/// <summary>Reads TEXT / MTEXT / ATTRIB out of a DXF or DWG on disk.</summary>
public interface ICadTextReader
{
    /// <summary>
    /// Reads every text entity in the drawing's model space.
    /// </summary>
    /// <param name="path">A .dxf or .dwg file.</param>
    /// <param name="layers">Only these layers (case-insensitive); empty reads all.</param>
    /// <exception cref="System.InvalidOperationException">The file is missing, not a drawing, or unreadable; the message says which.</exception>
    CadTextResult Read(string path, IReadOnlyCollection<string> layers);
}

/// <summary><see cref="ICadTextReader"/> with ACadSharp (MIT).</summary>
/// <remarks>
/// Ported from AutoLevel's <c>dxf_text.py</c>. Revit does not expose the text inside a CAD link
/// (the geometry of an <c>ImportInstance</c> is curves), so the tool reads the file itself.
/// Coordinates are the drawing's own units, which is all the position cross-check needs: it
/// solves for the scale itself. ACadSharp also reads DWG, which the ezdxf version could not.
/// </remarks>
public sealed class AcadTextReader : ICadTextReader
{
    /// <summary>Stops here and says so; narrow it down with a layer filter.</summary>
    public const int Limit = 20000;

    /// <inheritdoc />
    public CadTextResult Read(string path, IReadOnlyCollection<string> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new InvalidOperationException($"File not found: {(string.IsNullOrWhiteSpace(path) ? "(none)" : path)}");
        }

        var extension = Path.GetExtension(path).ToUpperInvariant();
        if (extension is not (".DXF" or ".DWG"))
        {
            throw new InvalidOperationException("Only DXF and DWG drawings can be read. Scan the model's own text instead.");
        }

        var source = extension == ".DWG" ? "DWG" : "DXF";
        CadDocument document;
        try
        {
            document = extension == ".DWG" ? DwgReader.Read(path, OnNotification) : DxfReader.Read(path, OnNotification);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ACadSharp throws its own and BCL exception types for a damaged or unsupported file;
            // every one of them means the same thing to the user.
            FileLog.Error($"Auto Level: could not read {path}", ex);
            throw new InvalidOperationException($"Couldn't read the {source}: {ex.Message}", ex);
        }

        var wanted = new HashSet<string>(layers.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()), StringComparer.OrdinalIgnoreCase);
        var collector = new Collector(wanted);
        foreach (var entity in document.ModelSpace.Entities)
        {
            if (collector.Full)
            {
                break;
            }

            switch (entity)
            {
                case Insert insert:
                    foreach (var attribute in insert.Attributes)
                    {
                        collector.Take(attribute, $"{source} block attribute");
                    }

                    foreach (var nested in Explode(insert))
                    {
                        if (nested is MText || (nested is TextEntity and not AttributeBase))
                        {
                            collector.Take(nested, $"{source} block");
                        }
                    }

                    break;
                case MText:
                case TextEntity:
                    // TEXT, MTEXT and ATTDEF (a block definition's prompt text drawn in model space).
                    collector.Take(entity, source);
                    break;
            }
        }

        var note = collector.Full
            ? string.Create(CultureInfo.InvariantCulture, $"stopped at {Limit} texts — narrow it down with a layer filter")
            : string.Create(CultureInfo.InvariantCulture, $"{collector.Entries.Count} text entit{(collector.Entries.Count == 1 ? "y" : "ies")} on {Plural.Of(collector.Layers.Count, "layer")}");
        return new CadTextResult(collector.Entries, [.. collector.Layers.Keys.Order(StringComparer.OrdinalIgnoreCase)], note);
    }

    /// <summary>The block's text, transformed into model space; nothing when the block cannot be exploded.</summary>
    private static List<Entity> Explode(Insert insert)
    {
        try
        {
            return insert.Explode().ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // One odd block must not lose the rest of the drawing.
            FileLog.Info($"Auto Level: skipped block {insert.Block?.Name}: {ex.Message}");
            return [];
        }
    }

    private static void OnNotification(object sender, NotificationEventArgs e)
    {
        if (e.NotificationType == NotificationType.Error)
        {
            FileLog.Info($"Auto Level drawing reader: {e.Message}");
        }
    }

    /// <summary>Accumulates entries, counts layers, honours the filter and the limit.</summary>
    private sealed class Collector(HashSet<string> wanted)
    {
        public List<TextEntry> Entries { get; } = [];

        public Dictionary<string, int> Layers { get; } = new(StringComparer.Ordinal);

        public bool Full => Entries.Count >= Limit;

        public void Take(Entity entity, string source)
        {
            if (Full)
            {
                return;
            }

            var (text, x, y) = entity switch
            {
                MText m => (m.Value, m.InsertPoint.X, m.InsertPoint.Y),
                TextEntity t => (t.Value, t.InsertPoint.X, t.InsertPoint.Y),
                _ => (string.Empty, 0.0, 0.0),
            };
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var layer = entity.Layer?.Name ?? string.Empty;
            Layers[layer] = Layers.GetValueOrDefault(layer) + 1;
            if (wanted.Count > 0 && !wanted.Contains(layer.Trim()))
            {
                return;
            }

            Entries.Add(new TextEntry(text, source, x, y));
        }
    }
}
