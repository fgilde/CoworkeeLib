namespace Coworkee.Cli.Generation;

/// <summary>Where the files of one generated entity live, relative to the solution root with '/' separators.</summary>
internal sealed record EntityFiles(string App, string Module, string Name, string Plural)
{
    private string Contracts => $"src/{App}.Contracts/{Module}";

    private string Root => $"src/{App}.{Module}";

    private string Client => $"src/{App}.Web.Client";

    public string Permissions => $"{Contracts}/{Module}Permissions.{Plural}.cs";

    public string Dto => $"{Contracts}/{Name}Dto.cs";

    public string Request => $"{Contracts}/AddEdit{Name}Request.cs";

    public string Domain => $"{Root}/Domain/{Name}.cs";

    public string ModelContributor => $"{Root}/Persistence/{Name}ModelContributor.cs";

    public string PermissionDefinitions => $"{Root}/Permissions/{Name}PermissionDefinitions.cs";

    public string FeaturesFolder => $"{Root}/Features/{Plural}";

    public string AddEdit => $"{FeaturesFolder}/AddEdit{Name}.cs";

    public string Validator => $"{FeaturesFolder}/AddEdit{Name}Validator.cs";

    public string Delete => $"{FeaturesFolder}/Delete{Plural}.cs";

    public string Mapping => $"{FeaturesFolder}/{Name}Mapping.cs";

    public string Workflow => $"{FeaturesFolder}/{Name}Workflow.cs";

    public string Endpoints => $"{Root}/Endpoints/{Name}Endpoints.cs";

    public string Page => $"{Client}/Pages/{Module}/{Plural}Page.razor";

    public string PageCode => $"{Page}.cs";

    public string ApiInterface => $"{Client}/Api/I{Plural}Api.cs";

    public string Api => $"{Client}/Api/{Plural}Api.cs";

    public string Navigation => $"{Client}/Navigation/{Plural}Navigation.cs";

    /// <summary>The module class all entities of the module share; not part of <see cref="All"/>.</summary>
    public string ModuleClass => $"{Root}/{ServerFiles.ModuleClass(App, Module)}.cs";

    /// <summary>The files of this entity alone: what entity remove deletes.</summary>
    public IEnumerable<string> All =>
        [Permissions, Dto, Request, Domain, ModelContributor, PermissionDefinitions, AddEdit, Validator, Delete, Mapping, Workflow, Endpoints, Page, PageCode, ApiInterface, Api, Navigation];
}
