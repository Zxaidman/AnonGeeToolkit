using AnonGee.Core.Diagnostics;
using AnonGee.Core.RcAutomation;
using System.IO;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>What to do about identity parameters the project does not have.</summary>
public enum IdentityParameterMode
{
    /// <summary>Fill the parameters that exist; leave the rest (the default, the conservative choice).</summary>
    FillWherePresent,

    /// <summary>Create the missing shared parameters first, then fill.</summary>
    CreateMissingThenFill,

    /// <summary>Write no identity parameters at all.</summary>
    Skip,
}

/// <summary>
/// Writes the project's own identity parameters (ID, ID_LIC, ID_V, ITEM, LEVEL_V, Host
/// Category, Host Mark) onto what the tools build, and, only when asked, creates them.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/element_params.py</c>. Nothing here opens a transaction:
/// <see cref="Ensure"/> and <see cref="Write"/> both need one the caller owns.</para>
/// <para>A shared parameter is a document-level binding, not a value, so "can this be filled
/// in?" is asked of the document before a run (<see cref="BoundNames"/>), not discovered per
/// element. Creating one writes a definition file and changes the project's bindings, which a
/// tool must not do behind the user's back: <see cref="IdentityParameterMode"/> is that choice.</para>
/// </remarks>
public static class IdentityParameters
{
    /// <summary>Parameters written on a footing.</summary>
    public static readonly IReadOnlyList<string> HostParameters =
        [IdentityFields.Id, IdentityFields.IdLic, IdentityFields.IdV, IdentityFields.Item, IdentityFields.LevelV];

    /// <summary>Parameters written on a bar.</summary>
    public static readonly IReadOnlyList<string> RebarParameters =
        [.. HostParameters, IdentityFields.HostCategory, IdentityFields.HostMark];

    /// <summary>Every identity parameter, host ones first.</summary>
    public static readonly IReadOnlyList<string> AllParameters = RebarParameters;

    /// <summary>The categories the parameters are bound to.</summary>
    public static readonly IReadOnlyList<BuiltInCategory> Categories =
        [BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_Rebar];

    /// <summary>The shared parameter group created parameters go into.</summary>
    public const string GroupName = "AnonGee RC Automation";

    /// <summary>The shared parameter file made when Revit has none set.</summary>
    public const string FileName = "AnonGee_Shared_Parameters.txt";

    /// <summary>The labels the window offers, in <see cref="IdentityParameterMode"/> order.</summary>
    public static readonly IReadOnlyList<string> ModeLabels = ["Fill where present", "Create missing, then fill", "Skip"];

    private const string Header =
        "# This is a Revit shared parameter file.\n"
        + "# Do not edit manually.\n"
        + "*META\tVERSION\tMINVERSION\n"
        + "META\t2\t1\n"
        + "*GROUP\tID\tNAME\n"
        + "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\n";

    /// <summary>
    /// Which of <paramref name="names"/> this document can store on all of
    /// <paramref name="categories"/>. A project whose ID reaches only Walls has the parameter
    /// and still cannot put it on a footing, so that counts as missing. Read-only.
    /// </summary>
    public static (IReadOnlyList<string> Present, IReadOnlyList<string> Missing) BoundNames(
        Document document, IReadOnlyList<string>? names = null, IReadOnlyList<BuiltInCategory>? categories = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        names ??= AllParameters;
        var wanted = CategoryIds(document, categories ?? Categories);
        var known = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        var iterator = document.ParameterBindings.ForwardIterator();
        iterator.Reset();
        while (iterator.MoveNext())
        {
            if (iterator.Key is not { } definition)
            {
                continue;
            }

            var reached = new HashSet<long>();
            if (iterator.Current is ElementBinding binding)
            {
                foreach (Category category in binding.Categories)
                {
                    reached.Add(category.Id.Value);
                }
            }

            known[definition.Name] = reached;
        }

        var present = new List<string>();
        var missing = new List<string>();
        foreach (var name in names)
        {
            if (known.TryGetValue(name, out var reached) && (wanted.Count == 0 || wanted.IsSubsetOf(reached)))
            {
                present.Add(name);
            }
            else
            {
                missing.Add(name);
            }
        }

        return (present, missing);
    }

    /// <summary>
    /// Binds <paramref name="names"/> to <paramref name="categories"/> as instance text shared
    /// parameters under Identity Data. Requires a transaction the caller owns. Reuses a
    /// definition of the same name in the file, because a shared parameter is identified by its
    /// GUID and a second one would read the same on screen and be a different parameter.
    /// </summary>
    public static (IReadOnlyList<string> Created, IReadOnlyList<string> Notes) Ensure(
        Document document, IReadOnlyList<string> names, IReadOnlyList<BuiltInCategory>? categories = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(names);
        var created = new List<string>();
        var notes = new List<string>();
        if (names.Count == 0)
        {
            return (created, notes);
        }

        var app = document.Application;
        var (file, fileNote) = SharedParameterFile(app, document);
        if (fileNote.Length > 0)
        {
            notes.Add(fileNote);
        }

        if (file is null)
        {
            notes.Add("no shared parameter file, so nothing could be created");
            return (created, notes);
        }

        DefinitionGroup group;
        try
        {
            group = file.Groups.get_Item(GroupName) ?? file.Groups.Create(GroupName);
        }
        catch (RevitException ex)
        {
            notes.Add($"could not make the parameter group: {ex.Message}");
            return (created, notes);
        }

        var categorySet = new CategorySet();
        foreach (var builtIn in categories ?? Categories)
        {
            if (Category.GetCategory(document, builtIn) is { } category)
            {
                categorySet.Insert(category);
            }
        }

        if (categorySet.IsEmpty)
        {
            notes.Add("none of the categories these parameters need are in this project");
            return (created, notes);
        }

        var binding = new InstanceBinding(categorySet);
        foreach (var name in names)
        {
            Definition definition;
            try
            {
                definition = group.Definitions.get_Item(name)
                    ?? group.Definitions.Create(new ExternalDefinitionCreationOptions(name, SpecTypeId.String.Text));
            }
            catch (RevitException ex)
            {
                notes.Add($"{name}: {ex.Message}");
                continue;
            }

            try
            {
                if (!document.ParameterBindings.Insert(definition, binding, GroupTypeId.IdentityData))
                {
                    document.ParameterBindings.ReInsert(definition, binding, GroupTypeId.IdentityData);
                }

                created.Add(name);
            }
            catch (RevitException ex)
            {
                notes.Add($"{name} could not be bound: {ex.Message}");
            }
        }

        return (created, notes);
    }

    /// <summary>
    /// Sets what the element will take, in name order. Missing or read-only parameters become
    /// notes, never failures: a run that failed four hundred bars over a text field would be
    /// worse than one that says which fields it could not fill. Requires a transaction.
    /// </summary>
    public static (IReadOnlyList<string> Written, IReadOnlyList<string> Notes) Write(Element element, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(values);
        var written = new List<string>();
        var notes = new List<string>();
        foreach (var name in values.Keys.Order(StringComparer.Ordinal))
        {
            var value = values[name];
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var parameter = element.LookupParameter(name);
            if (parameter is null)
            {
                notes.Add($"{name}: this project has no such parameter");
                continue;
            }

            if (parameter.IsReadOnly)
            {
                notes.Add($"{name}: read-only here");
                continue;
            }

            try
            {
                if (parameter.StorageType == StorageType.String ? parameter.Set(value) : parameter.SetValueString(value))
                {
                    written.Add(name);
                }
                else
                {
                    notes.Add($"{name}: Revit did not accept \"{value}\"");
                }
            }
            catch (RevitException ex)
            {
                notes.Add($"{name}: {ex.Message}");
            }
        }

        return (written, notes);
    }

    private static HashSet<long> CategoryIds(Document document, IEnumerable<BuiltInCategory> categories)
    {
        var ids = new HashSet<long>();
        foreach (var builtIn in categories)
        {
            if (Category.GetCategory(document, builtIn) is { } category)
            {
                ids.Add(category.Id.Value);
            }
        }

        return ids;
    }

    /// <summary>
    /// The application's shared parameter file, or one made beside the model (else in TEMP)
    /// with the header already in it, because Revit returns null for a headerless file.
    /// </summary>
    private static (DefinitionFile? File, string Note) SharedParameterFile(Autodesk.Revit.ApplicationServices.Application app, Document document)
    {
        try
        {
            if (app.OpenSharedParameterFile() is { } existing)
            {
                return (existing, string.Empty);
            }
        }
        catch (RevitException ex)
        {
            FileLog.Info($"RC identity: the current shared parameter file did not open: {ex.Message}");
        }

        var path = FilePath(document);
        if (path is null)
        {
            return (null, "there is nowhere to write a shared parameter file");
        }

        if (!File.Exists(path))
        {
            try
            {
                File.WriteAllText(path, Header);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (null, $"could not write {path}: {ex.Message}");
            }
        }

        try
        {
            app.SharedParametersFilename = path;
            return (app.OpenSharedParameterFile(), $"using {path}");
        }
        catch (RevitException ex)
        {
            return (null, $"could not open {path}: {ex.Message}");
        }
    }

    private static string? FilePath(Document document)
    {
        var model = document.PathName;
        if (!string.IsNullOrEmpty(model) && Path.GetDirectoryName(model) is { Length: > 0 } folder && Directory.Exists(folder))
        {
            return Path.Combine(folder, FileName);
        }

        foreach (var variable in new[] { "TEMP", "TMP", "USERPROFILE", "HOME" })
        {
            var candidate = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate))
            {
                return Path.Combine(candidate, FileName);
            }
        }

        return null;
    }
}
