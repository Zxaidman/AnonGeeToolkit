using System.Diagnostics.CodeAnalysis;

// "Shared" is a Visual Basic keyword; the repository's folder convention is <Feature>/Shared/
// and the add-in has no VB consumers.
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Scope = "namespace", Target = "~N:AnonGee.Features.Bulk.Shared", Justification = "Folder convention; no VB consumers.")]
