using System.Reflection;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.ApiKeys;
using Coworkee.Identity.Domain;
using Coworkee.OData;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Coworkee.Identity.Tests;

public sealed class PublishableKeyEndpointsTests
{
    private sealed record AppRequest;

    private sealed class AppController;

    private static bool Reaches(params object[] metadata)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/somewhere";
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test"));
        return PublishableKeyEndpoints.Reaches(context);
    }

    private static MethodInfo LibraryDelegate => typeof(RequestEndpointExtensions).GetMethod(nameof(RequestEndpointExtensions.MapCoworkeeRequests))!;

    private static MethodInfo AppDelegate => typeof(PublishableKeyEndpointsTests).GetMethod(nameof(Reaches), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static ControllerActionDescriptor Action(Type controller) => new() { ControllerTypeInfo = controller.GetTypeInfo() };

    // a request mapped from its [Get]/[Post]/... runs through the library's mapping delegate: the request's assembly decides
    [Fact]
    public void An_attributed_request_counts_by_its_own_assembly()
    {
        Reaches(new RequestEndpointMetadata(typeof(AppRequest)), LibraryDelegate).ShouldBeTrue();
        Reaches(new RequestEndpointMetadata(typeof(CreateApiKeyRequest)), LibraryDelegate).ShouldBeFalse();
    }

    [Fact]
    public void Other_endpoints_count_by_their_delegate_and_nothing_counts_as_the_library()
    {
        Reaches(AppDelegate).ShouldBeTrue();
        Reaches(LibraryDelegate).ShouldBeFalse();
        Reaches().ShouldBeFalse(); // MCP, a bare RequestDelegate
    }

    // app middleware answering without an endpoint would run as the key's owner unchecked; the hub is mapped, its paths pass by name
    [Fact]
    public void No_endpoint_refuses_the_key_except_on_the_hub()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/custom/report";
        PublishableKeyEndpoints.Reaches(context).ShouldBeFalse();

        context.Request.Path = "/hubs/realtime/negotiate";
        PublishableKeyEndpoints.Reaches(context).ShouldBeTrue();
    }

    // the exception is for the library's OData sets, not for every MVC controller
    [Fact]
    public void Only_the_librarys_odata_sets_and_the_apps_controllers_pass()
    {
        Reaches(Action(typeof(EntityODataController<ApiKey>))).ShouldBeTrue();
        Reaches(Action(typeof(EntityODataController<ApiKey, Guid>))).ShouldBeTrue();
        Reaches(Action(typeof(AppController))).ShouldBeTrue();
        Reaches(Action(typeof(ApiKeyOptions))).ShouldBeFalse();
    }
}
