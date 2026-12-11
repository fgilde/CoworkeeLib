using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class AiConfigurationTests : ClientTestBase
{
    private readonly IAiConnectionApi _connections = Substitute.For<IAiConnectionApi>();

    public AiConfigurationTests()
    {
        Services.AddSingleton(_connections);
        _connections.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new AiConnectionStatusDto(true, true, true, AiProviderCatalog.OpenAI, "gpt-5-mini"));
        Api.GetSettingDefinitionsAsync(false, Arg.Any<CancellationToken>()).Returns([new SettingGroupDto("Ai", "AI",
            [new SettingDefinitionDto(AiSettingNames.Endpoint, "Endpoint", null, SettingType.String, null, [SettingScope.Global], null)])]);
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns(
        [
            new SettingValueDto(AiSettingNames.Enabled, "true", true),
            new SettingValueDto(AiSettingNames.Provider, AiProviderCatalog.OpenAI, true),
            new SettingValueDto(AiSettingNames.Model, "gpt-5-mini", true),
            new SettingValueDto(AiSettingNames.ApiKey, null, true),
            new SettingValueDto(AiSettingNames.Endpoint, null, false),
        ]);
    }

    [Fact]
    public void Shows_every_provider_the_active_status_and_the_stored_key_only_masked()
    {
        var page = Render<AiConfiguration>();

        page.WaitForAssertion(() => page.Find("[data-testid='ai-status']").GetAttribute("data-status").ShouldBe("active"));
        page.FindAll("[data-provider]").Select(p => p.GetAttribute("data-provider")).ShouldBe(AiProviderCatalog.Ids);
        page.Find("[data-provider='openAI']").GetAttribute("aria-pressed").ShouldBe("true");
        page.Find("[data-provider='openAI'] [data-provider-logo] svg path").GetAttribute("d").ShouldBe(AiProviderLogos.OpenAI);
        page.Find("[data-testid='ai-key-stored']");
        page.FindAll("[data-testid='ai-key']").ShouldBeEmpty();
        page.Find("[data-testid='ai-key-link']").GetAttribute("href").ShouldBe("https://platform.openai.com/api-keys");
    }

    [Fact]
    public void Discard_test_and_save_stay_in_view_at_the_bottom()
    {
        var page = Render<AiConfiguration>();

        page.WaitForAssertion(() => page.Find(".cw-sticky-actions[role='toolbar']").QuerySelectorAll("[data-testid]")
            .Select(b => b.GetAttribute("data-testid")).ShouldBe(["ai-discard", "ai-test", "ai-save"]));
    }

    [Fact]
    public async Task Mcp_switch_saves_the_setting()
    {
        var page = Render<AiConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='ai-mcp-enabled']"));

        await page.Find("[data-testid='ai-mcp-enabled']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = false });
        await page.Find("[data-testid='ai-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v => v[AiSettingNames.McpEnabled] == "false"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Another_provider_needs_its_own_key_and_saving_drops_the_old_one()
    {
        var page = Render<AiConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-testid='ai-key-stored']"));

        await page.Find("[data-provider='openRouter']").ClickAsync(new());

        page.Find("[data-testid='ai-key']");
        page.Markup.ShouldContain("previous provider");
        await page.Find("[data-testid='ai-save'] ").ClickAsync(new());
        await Api.Received(1).SetSettingsAsync(SettingScope.Global, Arg.Is<IReadOnlyDictionary<string, string?>>(v =>
            v[AiSettingNames.Provider] == AiProviderCatalog.OpenRouter && v.ContainsKey(AiSettingNames.ApiKey) && v[AiSettingNames.ApiKey] == null && v[AiSettingNames.Model] == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Local_providers_need_no_key_and_models_and_tests_use_the_draft()
    {
        _connections.ListModelsAsync(Arg.Any<AiConnectionDraft>(), Arg.Any<CancellationToken>())
            .Returns(new AiModelListDto([new AiModelDto("llama3.2:latest"), new AiModelDto("qwen3:8b")]));
        _connections.TestAsync(Arg.Any<AiConnectionDraft>(), Arg.Any<CancellationToken>()).Returns(new AiConnectionTestDto(true, 420, "OK", false, "did not call the test tool"));
        var page = Render<AiConfiguration>();
        page.WaitForAssertion(() => page.Find("[data-provider='ollama']"));

        await page.Find("[data-provider='ollama']").ClickAsync(new());
        page.Find("[data-testid='ai-key-none']");
        await page.Find("[data-testid='ai-load-models']").ClickAsync(new());
        await page.Find("[data-testid='ai-test']").ClickAsync(new());

        await _connections.Received(1).ListModelsAsync(new AiConnectionDraft(AiProviderCatalog.Ollama, null, null, string.Empty), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Markup.ShouldContain("2 models loaded"));
        var result = page.Find("[data-testid='ai-test-result']");
        result.GetAttribute("data-succeeded").ShouldBe("true");
        result.TextContent.ShouldContain("420 ms");
        result.ClassList.ShouldContain("mud-alert-text-warning");
    }

    [Fact]
    public void Configured_defaults_and_a_configured_key_fill_the_form()
    {
        var form = AiConnectionForm.From([], new Dictionary<string, string?> { [AiSettingNames.Provider] = "openRouter", [AiSettingNames.Model] = "openai/gpt-5" }, hasKey: true);

        (form.Provider, form.Model, form.KeepsStoredKey, form.ToDraft().ApiKey).ShouldBe(("openRouter", "openai/gpt-5", true, null));
    }

    [Fact]
    public void A_stored_false_turns_the_mcp_switch_off()
    {
        var form = AiConnectionForm.From([new SettingValueDto(AiSettingNames.McpEnabled, "false", true)]);

        form.McpEnabled.ShouldBeFalse();
    }

    [Fact]
    public void Local_answers_are_on_by_default_and_the_form_writes_both_settings()
    {
        var form = AiConnectionForm.From([]);
        (form.LocalQueries, form.LocalQueryTimeout).ShouldBe((true, (int?)null));

        form = AiConnectionForm.From([new SettingValueDto(AiSettingNames.LocalQueries, "false", true), new SettingValueDto(AiSettingNames.LocalQueryTimeout, "7", true)]);

        (form.LocalQueries, form.LocalQueryTimeout).ShouldBe((false, (int?)7));
        var settings = form.ToSettings();
        (settings[AiSettingNames.LocalQueries], settings[AiSettingNames.LocalQueryTimeout]).ShouldBe(("false", "7"));
    }

    [Fact]
    public void The_form_keeps_the_stored_key_only_for_its_provider_and_address()
    {
        var form = AiConnectionForm.From([new SettingValueDto(AiSettingNames.Provider, "azureOpenAI", true),
            new SettingValueDto(AiSettingNames.Endpoint, "https://acme.openai.azure.com", true), new SettingValueDto(AiSettingNames.ApiKey, null, true)]);
        form.Model = "gpt-5-deployment";

        (form.KeepsStoredKey, form.IsComplete, form.ToDraft().ApiKey).ShouldBe((true, true, null));
        form.ToSettings().ShouldNotContainKey(AiSettingNames.ApiKey);

        form.Endpoint = "https://other.openai.azure.com";
        (form.KeepsStoredKey, form.DropsStoredKey, form.IsComplete, form.ToDraft().ApiKey).ShouldBe((false, true, false, string.Empty));
        form.ToSettings()[AiSettingNames.ApiKey].ShouldBeNull();

        form.NewKey = " new-key ";
        (form.IsComplete, form.ToDraft().ApiKey, form.ToSettings()[AiSettingNames.ApiKey]).ShouldBe((true, "new-key", "new-key"));
    }
}
