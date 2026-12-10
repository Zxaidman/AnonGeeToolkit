using System.Diagnostics.CodeAnalysis;

// The brief puts code several Filters tools share in <Feature>/Shared/, and the namespace follows
// the folder. "Shared" is a Visual Basic keyword; nothing here is consumed from VB.
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Scope = "namespace",
    Target = "~N:AnonGee.Features.Filters.Shared", Justification = "Folder name required by the porting layout; no VB consumers.")]
