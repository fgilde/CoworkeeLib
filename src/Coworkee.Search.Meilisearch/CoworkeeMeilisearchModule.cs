using System.Data.Common;
using Coworkee.Core.Modularity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Search.Meilisearch;

/// <summary>Meilisearch through its REST API; one index per schema, a fresh index swapped in on reindex.</summary>
public sealed class CoworkeeMeilisearchModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var options = context.Configuration.GetSection(MeilisearchOptions.Section).Get<MeilisearchOptions>() ?? new MeilisearchOptions();
        Apply(options, context.Configuration.GetConnectionString(MeilisearchOptions.ConnectionStringName));
        context.Services.TryAddSingleton<ISearchIndex>(_ => new MeilisearchIndex(options.Url ?? "http://localhost:7700", options.ApiKey));
    }

    /// <summary>The connection string is an address (http://host:7700) or <c>Endpoint=http://host:7700;MasterKey=...</c> (the format of the Aspire app host); options set explicitly win.</summary>
    internal static void Apply(MeilisearchOptions options, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        if (!connectionString.Contains('=', StringComparison.Ordinal))
        {
            options.Url ??= connectionString;
            return;
        }

        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        options.Url ??= parts.TryGetValue("Endpoint", out var endpoint) ? endpoint.ToString() : null;
        options.ApiKey ??= parts.TryGetValue("MasterKey", out var key) || parts.TryGetValue("ApiKey", out key) ? key.ToString() : null;
    }
}
