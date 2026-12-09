using System.Text;
using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Ai.Tests;

/// <summary>Structured output (<see cref="IAiStructuredGenerator"/>) through the real Anthropic client: the schema goes as output format, the answer is read as JSON.</summary>
public sealed class StructuredGeneratorTests(AiApp app) : IAsyncLifetime
{
    private static readonly JsonElement Schema = JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new { total = new { type = new[] { "number", "null" } } },
        required = new[] { "total" },
        additionalProperties = false,
    });

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_schema_goes_to_the_model_with_the_file_and_the_answer_comes_back_as_json()
    {
        app.Claude.Text("""{"total":119.5}""");

        var answer = await GenerateAsync(new AiStructuredRequest("Read the invoice.", "Invoice text", Schema, "invoice",
            [new AiChatFile("invoice.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4 tiny"))]));

        answer.Value.Value.GetProperty("total").GetDecimal().ShouldBe(119.5m);
        answer.Value.Model.ShouldNotBeNullOrEmpty();
        var sent = app.Claude.Requests.Single();
        sent["system"]!.ToJsonString().ShouldContain("Read the invoice.");
        var request = sent.ToJsonString();
        request.ShouldContain("json_schema");
        request.ShouldContain("additionalProperties");
        var content = sent["messages"]!.AsArray()[^1]!["content"]!.AsArray();
        content.Select(c => c!["type"]!.GetValue<string>()).ShouldBe(["text", "document"]);
    }

    [Fact]
    public async Task An_answer_that_is_no_json_or_a_failed_provider_is_an_error()
    {
        app.Claude.Text("Sorry, I cannot.");
        (await GenerateAsync(new AiStructuredRequest("x", "y", Schema))).Error!.Code.ShouldBe("ai.no_json");

        app.Claude.Refuse("overloaded");
        (await GenerateAsync(new AiStructuredRequest("x", "y", Schema))).Error!.Code.ShouldBe("ai.provider");
    }

    [Fact]
    public async Task A_model_that_refuses_the_picture_is_asked_again_without_it()
    {
        app.Claude.Refuse("image not supported");
        app.Claude.Text("""{"total":null}""");
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        var answer = await GenerateAsync(new AiStructuredRequest("x", "y", Schema, Files: [new AiChatFile("scan.png", "image/png", png)]));

        answer.Value.Value.GetProperty("total").ValueKind.ShouldBe(JsonValueKind.Null);
        app.Claude.Requests.Count.ShouldBe(2);
        app.Claude.Requests.Last()["messages"]!.ToJsonString().ShouldNotContain("\"image\"");
    }

    [Fact]
    public async Task A_schema_the_provider_rejects_goes_in_the_instructions_and_the_json_is_read_from_the_text()
    {
        app.Claude.Refuse("Schemas contains too many parameters with union types (38 parameters with type arrays or anyOf).");
        app.Claude.Text("""Here it is: ```json {"total":42} ```""");

        var answer = await GenerateAsync(new AiStructuredRequest("Read the invoice.", "Invoice text", Schema, "invoice"));

        answer.Value.Value.GetProperty("total").GetDecimal().ShouldBe(42m);
        app.Claude.Requests.Count.ShouldBe(2);
        var retry = app.Claude.Requests.Last();
        retry.ToJsonString().ShouldNotContain("json_schema");
        var system = retry["system"]!.ToJsonString();
        system.ShouldContain("Read the invoice.");
        system.ShouldContain("additionalProperties"); // the schema itself
    }

    [Fact]
    public void The_json_part_of_an_answer_is_the_outermost_object()
    {
        AiStructuredGenerator.JsonPart("""{"a":1}""").ShouldBe("""{"a":1}""");
        AiStructuredGenerator.JsonPart("```json\n{\"a\":{\"b\":2}}\n```").ShouldBe("""{"a":{"b":2}}""");
        AiStructuredGenerator.JsonPart("no json").ShouldBe("no json");
    }

    private async Task<Coworkee.Core.Results.Result<AiStructuredAnswer>> GenerateAsync(AiStructuredRequest request)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var generator = scope.ServiceProvider.GetRequiredService<IAiStructuredGenerator>();
        (await generator.IsAvailableAsync(Ct)).ShouldBeTrue();
        (await generator.ReadsAsync("image/png", Ct)).ShouldBeTrue();
        return await generator.GenerateAsync(request, Ct);
    }
}
