using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Files.Attachments;

/// <summary>The record types that take attachments, by the name used in the address (usually the OData set name).</summary>
public sealed class RecordAttachmentOptions
{
    internal Dictionary<string, RecordAttachmentType> Types { get; } = new(StringComparer.Ordinal);

    /// <summary>The sources of types known at runtime only (<see cref="IRecordAttachmentTypeSource"/>), set when the options are first resolved.</summary>
    internal IReadOnlyList<IRecordAttachmentTypeSource> Sources { get; set; } = [];

    /// <summary>The type of that name: the one named with AddRecordAttachments, else the first a source knows.</summary>
    public RecordAttachmentType? Find(string entityType) =>
        Types.GetValueOrDefault(entityType) ?? Sources.Select(s => s.Find(entityType)).FirstOrDefault(t => t is not null);

    /// <summary>The options of the app, registered once: resolving them reads the sources, with or without a web host.</summary>
    internal static RecordAttachmentOptions Of(IServiceCollection services)
    {
        if (services.FirstOrDefault(d => d.ServiceType == typeof(Registered))?.ImplementationInstance is Registered registered)
        {
            return registered.Options;
        }

        var options = new RecordAttachmentOptions();
        services.AddSingleton(new Registered(options));
        services.AddSingleton(provider =>
        {
            options.Sources = [.. provider.GetServices<IRecordAttachmentTypeSource>()];
            return options;
        });
        return options;
    }

    private sealed record Registered(RecordAttachmentOptions Options);
}
