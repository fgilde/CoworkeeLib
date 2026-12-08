using Coworkee.Core.Modularity;
using Coworkee.Search.Elasticsearch;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Search.OpenSearch;

/// <summary>OpenSearch through its REST API (the one of Elasticsearch 7.10); one alias per schema, physical indexes swapped on reindex.</summary>
public sealed class CoworkeeOpenSearchModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var options = context.Configuration.GetSection(OpenSearchOptions.Section).Get<OpenSearchOptions>() ?? new OpenSearchOptions();
        options.Url ??= context.Configuration.GetConnectionString(OpenSearchOptions.ConnectionStringName) ?? "http://localhost:9200";
        context.Services.TryAddSingleton<ISearchIndex>(_ => new ElasticsearchIndex(options.Url, options.Username, options.Password, "OpenSearch"));
    }
}
