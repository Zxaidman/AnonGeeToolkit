using System.Reflection;
using System.IO;
using System.Windows.Markup;
using System.Xaml;
using System.Xaml.Schema;
using System.Xml.Linq;

namespace AnonGee.UI.Tests;

/// <summary>
/// Loads a tool's XAML without its code-behind, so a window can be checked without a Revit
/// document or a view model: <c>x:Class</c> and event handlers are removed, local
/// <c>clr-namespace</c> references get their assembly, and the rest goes through WPF's own
/// XAML reader, which resolves styles and resources exactly as the compiled window does.
/// </summary>
internal static class XamlFile
{
    private const string XamlLanguage2006 = "http://schemas.microsoft.com/winfx/2006/xaml";
    private const string ClrPrefix = "clr-namespace:";

    public static object Load(string relativePath)
    {
        var project = RepoFiles.ProjectOf(relativePath);
        PackScheme.EnsureRegistered(); // as every AnonGee window does before it loads
        Assembly.Load(project); // so the schema context can see the project's types
        var document = XDocument.Load(Path.Combine(RepoFiles.Root, relativePath));
        var root = document.Root ?? throw new InvalidOperationException(relativePath + " is empty");

        AddLocalAssembly(root, project);
        root.Attribute(XName.Get("Class", XamlLanguage2006))?.Remove();
        RemoveEventHandlers(root);

        var context = new ParserContext
        {
            // Relative pack URIs in the XAML resolve against the file's own component path.
            BaseUri = PackScheme.Component(project, string.Join('/', relativePath.Split('/').Skip(2))),
        };
        return System.Windows.Markup.XamlReader.Parse(document.ToString(SaveOptions.DisableFormatting), context);
    }

    // xmlns:x="clr-namespace:Ns" means "this assembly" only for compiled XAML.
    private static void AddLocalAssembly(XElement root, string project)
    {
        var rewrites = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in root.DescendantsAndSelf())
        {
            foreach (var attribute in element.Attributes().Where(static a => a.IsNamespaceDeclaration).ToList())
            {
                if (attribute.Value.StartsWith(ClrPrefix, StringComparison.Ordinal)
                    && !attribute.Value.Contains(";assembly=", StringComparison.Ordinal))
                {
                    rewrites[attribute.Value] = attribute.Value + ";assembly=" + project;
                }
            }
        }

        if (rewrites.Count == 0)
        {
            return;
        }

        foreach (var element in root.DescendantsAndSelf().ToList())
        {
            if (rewrites.TryGetValue(element.Name.NamespaceName, out var newNamespace))
            {
                element.Name = XName.Get(element.Name.LocalName, newNamespace);
            }

            foreach (var attribute in element.Attributes().ToList())
            {
                if (attribute.IsNamespaceDeclaration)
                {
                    if (rewrites.TryGetValue(attribute.Value, out var ns))
                    {
                        attribute.Value = ns;
                    }
                }
                else if (rewrites.TryGetValue(attribute.Name.NamespaceName, out var attrNs))
                {
                    attribute.Remove();
                    element.SetAttributeValue(XName.Get(attribute.Name.LocalName, attrNs), attribute.Value);
                }
            }
        }
    }

    // Handlers live in the code-behind, which is not loaded here.
    private static void RemoveEventHandlers(XElement root)
    {
        var schema = System.Windows.Markup.XamlReader.GetWpfSchemaContext();
        foreach (var element in root.DescendantsAndSelf().ToList())
        {
            if (element.Name.LocalName.Contains('.', StringComparison.Ordinal))
            {
                continue; // a property element such as <Grid.RowDefinitions>
            }

            var type = schema.GetXamlType(new XamlTypeName(element.Name.NamespaceName, element.Name.LocalName));
            if (type is null)
            {
                continue;
            }

            foreach (var attribute in element.Attributes().Where(static a => !a.IsNamespaceDeclaration).ToList())
            {
                if (IsEvent(schema, element, type, attribute))
                {
                    attribute.Remove();
                }
            }
        }
    }

    private static bool IsEvent(XamlSchemaContext schema, XElement element, XamlType type, XAttribute attribute)
    {
        var name = attribute.Name.LocalName;
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return attribute.Name.Namespace == XNamespace.None && type.GetMember(name) is { IsEvent: true };
        }

        // Attached event, e.g. Mouse.PreviewMouseDown or local:Behaviour.Changed.
        var ownerNamespace = attribute.Name.Namespace == XNamespace.None
            ? element.GetDefaultNamespace().NamespaceName
            : attribute.Name.NamespaceName;
        var owner = schema.GetXamlType(new XamlTypeName(ownerNamespace, name[..dot]));
        return owner?.GetAttachableMember(name[(dot + 1)..]) is { IsEvent: true };
    }
}
