using System.Diagnostics.CodeAnalysis;

// Code shared by several rebar tools lives in Shared/, as in every feature project; the name only
// clashes with a Visual Basic keyword, and nothing consumes this assembly from Visual Basic.
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Scope = "namespace", Target = "~N:AnonGee.Features.Rebar.Shared", Justification = "Folder convention; no VB consumers.")]
