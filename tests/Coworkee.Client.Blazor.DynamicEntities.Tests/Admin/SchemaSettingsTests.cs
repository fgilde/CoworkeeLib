using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

public sealed class SchemaSettingsTests : AdminTestBase
{
    private DynamicSchemaDto? _saved;
    private int _conflicts;

    private IRenderedComponent<SchemaSettingsPanel> Panel(DynamicSchemaDto schema) => Render<SchemaSettingsPanel>(p => p
        .Add(s => s.Schema, schema).Add(s => s.Properties, ["Number", "Volume"]).Add(s => s.OnSaved, saved => _saved = saved).Add(s => s.OnConflict, () => _conflicts++));

    private static IRenderedComponent<MudTextField<string>> Field(IRenderedComponent<SchemaSettingsPanel> panel, string label) =>
        panel.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == label);

    [Fact]
    public async Task The_settings_are_saved_as_a_whole_with_the_token_of_the_schema()
    {
        var schema = Schema("Move") with { Feature = "Moves", TenantIds = [Guid.NewGuid()] };
        Api.UpdateSchemaAsync(default!, default!, default, default).ReturnsForAnyArgs(call => schema with { DisplayTemplate = call.ArgAt<SchemaRequest>(1).DisplayTemplate, ConcurrencyToken = 6 });
        var panel = Panel(schema);
        // key and entity set are fixed once a version is published
        (Field(panel, "Key").Instance.Disabled, Field(panel, "Name of the list (plural)").Instance.Disabled).ShouldBe((true, true));

        // a click on a property adds it to the template
        await panel.Find("[data-template-property='Volume']").ClickAsync(new());
        await panel.InvokeAsync(() => panel.FindComponents<MudSwitch<bool>>().First(s => s.Instance.Label == "Webhooks").Instance.ValueChanged.InvokeAsync(false));
        await panel.Find("[data-testid='schema-settings-save']").ClickAsync(new());

        await Api.Received(1).UpdateSchemaAsync("Move", Arg.Is<SchemaRequest>(r =>
            r.DisplayTemplate == "{{Number}}{{Volume}}" && !r.Webhooks && r.History && r.Feature == "Moves" && r.TenantIds!.Count == 1 && r.Titles["en"] == "Moves"), 5u, Arg.Any<CancellationToken>());
        _saved!.ConcurrencyToken.ShouldBe(6u);
    }

    [Fact]
    public void An_unpublished_schema_may_still_change_key_and_entity_set()
    {
        var panel = Panel(Schema("Move", version: 0));

        (Field(panel, "Key").Instance.Disabled, Field(panel, "Name of the list (plural)").Instance.Disabled).ShouldBe((false, false));
    }

    [Theory]
    [InlineData("dynamic.display_restricted", "displayTemplate", "The display names Price, which only some may read.")]
    [InlineData("dynamic.name_taken", "key", "The key or the entity set is taken already.")]
    public async Task A_refused_setting_shows_the_message_at_its_input(string code, string field, string message)
    {
        Api.UpdateSchemaAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new ApiException(400, code, null, message));
        var panel = Panel(Schema("Move", version: 0));

        await panel.Find("[data-testid='schema-settings-save']").ClickAsync(new());

        panel.WaitForAssertion(() => panel.Find($"[data-field='{field}']").TextContent.ShouldContain(message));
        panel.FindAll("[data-testid='schema-settings-problem']").ShouldBeEmpty();
        _saved.ShouldBeNull();
    }

    [Fact]
    public async Task A_schema_changed_by_someone_else_is_not_saved_over_and_the_form_follows_the_reloaded_one()
    {
        Api.UpdateSchemaAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new ApiException(409, "concurrency.conflict", null, "concurrency.conflict"));
        var schema = Schema("Move");
        var panel = Panel(schema);

        await panel.Find("[data-testid='schema-settings-save']").ClickAsync(new());

        _conflicts.ShouldBe(1);
        panel.Markup.ShouldNotContain("concurrency.conflict");

        // loaded again: their template shows
        panel.Render(p => p.Add(s => s.Schema, schema with { DisplayTemplate = "{{Volume}}", ConcurrencyToken = 9 }));
        Field(panel, "Display template").Instance.Value.ShouldBe("{{Volume}}");
    }
}
