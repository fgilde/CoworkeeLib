using Coworkee.Application.Authorization;
using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

internal sealed class PdfPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(PdfPermissions.GroupName, "PDF")
            .Add(PdfPermissions.Templates.Manage, "Manage PDF templates");
}
