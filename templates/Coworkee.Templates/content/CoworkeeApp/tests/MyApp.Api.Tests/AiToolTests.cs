using System.Net;
using Coworkee.Ai;
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Api.Tests;

/// <summary>The assistant and MCP clients get the app's requests as tools without registering them one by one.</summary>
public sealed class AiToolTests(ApiFixture api)
{
    [Fact]
    public void Catalog_and_document_requests_become_tools_but_file_streams_do_not()
    {
        var tools = api.Factory.Services.GetRequiredService<AiToolCatalog>().Tools.Select(t => t.Name).ToList();

        tools.ShouldContain("query_data");
        tools.ShouldContain("add_edit_brand");
        tools.ShouldContain("add_edit_product");
        tools.ShouldContain("get_dashboard");
        tools.ShouldContain("update_document");
        tools.ShouldNotContain("open_document");
        tools.ShouldNotContain("upload_document");
    }

    [Fact]
    public async Task The_mcp_server_asks_for_a_sign_in_and_lists_the_tools_to_the_admin()
    {
        var setup = await api.SetupAsync();
        static HttpRequestMessage ListTools()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", System.Text.Encoding.UTF8, "application/json") };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            return request;
        }

        // with the auth server of the app host the 401 also names the resource metadata, so ChatGPT and Claude find it
        (await api.Factory.CreateClient().SendAsync(ListTools(), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var listed = await api.As(setup.AdminUserId, setup.TenantId).SendAsync(ListTools(), TestContext.Current.CancellationToken);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await listed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("\"query_data\"");
    }
}
