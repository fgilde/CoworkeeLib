using Coworkee.Application.Authorization;
using Coworkee.Contracts.Extraction;

namespace Coworkee.Extraction;

internal sealed class ExtractionPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(ExtractionPermissions.GroupName, "Document extraction")
            .Add(ExtractionPermissions.View, "See data extracted from documents")
            .Add(ExtractionPermissions.Run, "Extract data from documents", ExtractionPermissions.View)
            .Add(ExtractionPermissions.Correct, "Correct extracted data", ExtractionPermissions.View);
}
