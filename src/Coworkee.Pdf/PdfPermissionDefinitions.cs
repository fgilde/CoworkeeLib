using Coworkee.Application.Authorization;
using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

internal sealed class PdfPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(PdfPermissions.GroupName, "Documents")
            .Add(PdfPermissions.Templates.Manage, "Manage document templates");
}
