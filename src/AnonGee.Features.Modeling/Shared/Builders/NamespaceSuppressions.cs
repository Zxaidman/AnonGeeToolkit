using System.Diagnostics.CodeAnalysis;

// "Shared" is a Visual Basic keyword, so CA1716 objects to it as a namespace segment. The
// folder layout (<Feature>/Shared/ for code several tools use) is the repository convention,
// and no consumer of this add-in is written in Visual Basic.
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Repository folder convention: <Feature>/Shared/.", Scope = "namespace", Target = "~N:AnonGee.Features.Modeling.Shared.Builders")]
