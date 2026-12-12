using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Tests;

// app pages for the assistant's page catalog: found through CoworkeeClientOptions.PageAssemblies

[Route("/catalog/products/{Id:int}")]
[Authorize(Policy = PermissionPolicy.Prefix + "Catalog.Products.View")]
public sealed class ProductTestPage : ComponentBase
{
    [Parameter] public int Id { get; set; }
}

[Route("/secret")]
[Authorize(Policy = PermissionPolicy.Prefix + "Secret.View")]
public sealed class SecretTestPage : ComponentBase;

[Route("/hidden")]
[AssistantPage(Hidden = true)]
public sealed class HiddenTestPage : ComponentBase;

[Route("/open/{Slug?}")]
public sealed class OptionalTestPage : ComponentBase
{
    [Parameter] public string? Slug { get; set; }
}
