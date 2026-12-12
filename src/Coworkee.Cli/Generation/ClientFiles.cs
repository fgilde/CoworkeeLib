using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Generation;

/// <summary>Per entity: a list page with create, edit and delete, its API client and a navigation entry in the group of the module.</summary>
internal static class ClientFiles
{
    public static IEnumerable<GeneratedFile> Entity(EntityModel e)
    {
        var files = e.Files;
        yield return new(files.Page, Page(e));
        yield return new(files.PageCode, CodeBehind(e));
        yield return new(files.ApiInterface, $$"""
            using {{e.App}}.Contracts.{{e.Module}};

            namespace {{e.App}}.Web.Client.Api;

            public interface I{{e.Plural}}Api
            {
                Task SaveAsync(Guid? id, AddEdit{{e.Name}}Request request, CancellationToken cancellationToken = default);

                Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
            }

            """);
        yield return new(files.Api, $$"""
            using Coworkee.Client.Blazor.Api;
            using {{e.App}}.Contracts;
            using {{e.App}}.Contracts.{{e.Module}};

            namespace {{e.App}}.Web.Client.Api;

            internal sealed class {{e.Plural}}Api(HttpClient http) : ApiClientBase(http), I{{e.Plural}}Api
            {
                private const string Resource = "{{e.ApiRoute}}";

                public Task SaveAsync(Guid? id, AddEdit{{e.Name}}Request request, CancellationToken cancellationToken = default) =>
                    id is { } existing ? SendAsync(HttpMethod.Put, $"{Resource}/{existing}", request, cancellationToken) : SendAsync(HttpMethod.Post, Resource, request, cancellationToken);

                public Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
                    SendAsync(HttpMethod.Post, $"{Resource}/delete", new IdsRequest(ids), cancellationToken);
            }

            """);
        yield return new(files.Navigation, $$"""
            using Coworkee.Client.Blazor;
            using MudBlazor;
            using {{e.App}}.Contracts.{{e.Module}};

            namespace {{e.App}}.Web.Client.Navigation;

            internal sealed class {{e.Plural}}Navigation : INavigationContributor
            {
                public IEnumerable<CoworkeeNavItem> Items => [new("{{e.PluralTitle}}", "{{e.Route}}", Icons.Material.Outlined.TableRows, {{e.Permissions}}.View, Group: "{{e.Module}}")];
            }

            """);
    }

    /// <summary>The lines Program.cs of the web client needs for an entity.</summary>
    public static string Registration(EntityModel e) => $"""
        builder.Services.AddHttpClient<{e.App}.Web.Client.Api.I{e.Plural}Api, {e.App}.Web.Client.Api.{e.Plural}Api>(client => client.BaseAddress = baseAddress);
        builder.Services.AddSingleton<INavigationContributor, {e.App}.Web.Client.Navigation.{e.Plural}Navigation>();

        """.ReplaceLineEndings("\n");

    private static string Page(EntityModel e)
    {
        var expand = e.References.Any() ? $" Expand=\"{string.Join(",", e.References.Select(p => p.Name))}\"" : string.Empty;
        return $$"""
            @page "{{e.Route}}"
            @using {{e.App}}.Contracts.{{e.Module}}
            @attribute [Authorize(Policy = PermissionPolicy.Prefix + {{e.Permissions}}.View)]

            <PageHeader Title="{{e.PluralTitle}}" Description="Manage {{e.PluralWords}}." />
            <RealtimeSubscription Topic="type:{{e.Name}}" OnEvent="_ => _table.ReloadAsync()" />
            <CoworkeeDataTable @ref="_table" T="{{e.Name}}Dto" EntitySet="{{e.Plural}}"{{expand}} SearchFields="SearchFields" MultiSelection="true" ExportFileName="{{e.PluralWords.Replace(' ', '-')}}" DescribeItem="e => {{e.Describe}}"
                               CreateText="New {{e.Words}}" CreatePermission="@{{e.Permissions}}.Create" EditPermission="@{{e.Permissions}}.Edit" DeletePermission="@{{e.Permissions}}.Delete"
                               OnCreate="CreateAsync" OnEdit="EditAsync" OnDelete="DeleteAsync">
                <Columns>
            {{string.Concat(e.Columns.Select(p => Column(e, p)))}}{{WorkflowFiles.Column(e)}}    </Columns>
            </CoworkeeDataTable>

            """;
    }

    public static string Column(EntityModel e, PropertySpec p)
    {
        var column = $"        <PropertyColumn Property=\"e => e.{Shown(e, p)}\" Title=\"@L[\"{EntityModel.Label(p)}\"]\"{Format(p)}";
        return Cell(p) is { } cell ? $"{column}>\n            <CellTemplate>{cell}</CellTemplate>\n        </PropertyColumn>\n" : $"{column} />\n";
    }

    // the value as people read it: yes/no and enum labels in their language, times in local time, short dates; sorting and filtering stay on the property
    private static string? Cell(PropertySpec p)
    {
        var value = $"context.Item.{p.Name}";
        var maybe = p.Required ? string.Empty : "?";
        return (p.Type, p.Required) switch
        {
            (PropertyType.Bool, true) => $"@L[{value} ? \"Yes\" : \"No\"]",
            (PropertyType.Bool, false) => $"@({value} is {{ }} flag ? L[flag ? \"Yes\" : \"No\"] : null)",
            (PropertyType.Enum, true) => $"@L[Coworkee.Contracts.Data.EnumLabels.Of({value})]",
            (PropertyType.Enum, false) => $"@({value} is {{ }} member ? L[Coworkee.Contracts.Data.EnumLabels.Of(member)] : null)",
            (PropertyType.DateTime, _) => $"@({value}{maybe}.ToLocalTime().ToString(\"g\"))",
            (PropertyType.DateOnly, _) => $"@({value}{maybe}.ToString(\"d\"))",
            _ => null,
        };
    }

    private static string Shown(EntityModel e, PropertySpec p) => p.Type == PropertyType.Reference ? $"{p.Name}!.{e.TargetDisplay(p)}" : p.Name;

    private static string Format(PropertySpec p) => p.Type == PropertyType.Money ? $" Format=\"N{EntityModel.Precision(p)!.Value.Scale}\"" : string.Empty;

    private static string CodeBehind(EntityModel e) => $$"""
        using Coworkee.Client.Blazor.Api;
        using Coworkee.Client.Blazor.Components.Data;
        using Coworkee.Client.Blazor.Localization;
        using Microsoft.AspNetCore.Components;
        using MudBlazor;
        using MudBlazor.Extensions.Components.ObjectEdit;
        using MudBlazor.Extensions.Components.ObjectEdit.Options;
        using {{e.App}}.Contracts.{{e.Module}};
        using {{e.App}}.Web.Client.Api;

        namespace {{e.App}}.Web.Client.Pages.{{e.Module}};

        public partial class {{e.Plural}}Page
        {
            private static readonly string[] SearchFields = [{{string.Join(", ", e.Searchable.Select(p => SearchField(e, p)))}}];
            private CoworkeeDataTable<{{e.Name}}Dto> _table = null!;

            [Inject] private CoworkeeLocalizer L { get; set; } = null!;

            [Inject] private I{{e.Plural}}Api Api { get; set; } = null!;

            [Inject] private IDialogService Dialogs { get; set; } = null!;

            [Inject] private ISnackbar Snackbar { get; set; } = null!;

            private Task CreateAsync() => EditAsync(null, new AddEdit{{e.Name}}Request());

            private Task EditAsync({{e.Name}}Dto item) =>
                EditAsync(item.Id, new AddEdit{{e.Name}}Request { {{string.Join(", ", e.Editable.Select(EditField))}} });

            private async Task EditAsync(Guid? id, AddEdit{{e.Name}}Request model)
            {
                if (await Dialogs.ShowEditAsync(L[id is null ? "New {{e.Words}}" : "Edit {{e.Words}}"], model, saved => Api.SaveAsync(id, saved), Configure))
                {
                    Snackbar.Add(L["{{EntityModel.Sentence(e.Name)}} saved"], Severity.Success);
                }
            }

        #pragma warning disable BL0005 // MudEx configures the wrapping grid items through these instances
            private void Configure(ObjectEditMeta<AddEdit{{e.Name}}Request> meta)
            {
        {{string.Concat(e.Editable.Select((p, i) => ConfigureLine(e, p, i)))}}    }
        #pragma warning restore BL0005

            private Task DeleteAsync(IReadOnlyCollection<{{e.Name}}Dto> items) => Snackbar.RunAsync(() => Api.DeleteAsync([.. items.Select(i => i.Id)]));
        }

        """;

    /// <summary>One entry of the page's SearchFields.</summary>
    public static string SearchField(EntityModel e, PropertySpec p) => $"nameof({e.Name}Dto.{p.Name})";

    /// <summary>One member of the request initializer in EditAsync(item).</summary>
    public static string EditField(PropertySpec p) => $"{EntityModel.Field(p)} = item.{EntityModel.Field(p)}";

    /// <summary>One statement of Configure: the form field of a property at its position.</summary>
    public static string ConfigureLine(EntityModel e, PropertySpec p, int order) =>
        $"        meta.Property(p => p.{EntityModel.Field(p)}).WithLabel(L[\"{EntityModel.Label(p)}\"]).WithOrder({order}){Editor(e, p)};\n";

    private static string Editor(EntityModel e, PropertySpec p) => p.Type switch
    {
        PropertyType.Reference when p.Required =>
            $"\n            .RenderWith<ODataPicker, Guid>(p => p.Value)\n            .WithAdditionalAttribute(nameof(ODataPicker.EntitySet), \"{e.Target(p).Plural}\")"
            + $"\n            .WithAdditionalAttribute(nameof(ODataPicker.TextProperty), \"{e.TargetDisplay(p)}\")\n            .WithAdditionalAttribute(nameof(ODataPicker.Required), true)",
        PropertyType.Reference =>
            $"\n            .RenderWith<OptionalODataPicker, Guid?>(p => p.Value)\n            .WithAdditionalAttribute(nameof(OptionalODataPicker.EntitySet), \"{e.Target(p).Plural}\")"
            + $"\n            .WithAdditionalAttribute(nameof(OptionalODataPicker.TextProperty), \"{e.TargetDisplay(p)}\")",
        PropertyType.Text => ".WithAdditionalAttribute(\"Lines\", 4).WrapInMudItem(i => i.md = 12)",
        _ => string.Empty,
    };
}
