using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

/// <summary>Body, header and footer of a template (Scriban; placeholders are HTML escaped) and its page.</summary>
public sealed record PdfTemplateContent(string Body, string? Header = null, string? Footer = null, PdfPageSettings? Page = null);

/// <summary>A template defined in code; administrators change it per tenant (a stored template of the same key wins).</summary>
/// <param name="SampleModel">The model of the preview and the placeholders the editor offers.</param>
public sealed record PdfTemplateDefinition(string Key, string DisplayName, PdfTemplateKind Kind, PdfTemplateContent Content, object SampleModel)
{
    /// <summary>
    /// A document template for the records of this set (<see cref="DocumentSets.Any"/>: every set): its model is a <see cref="RecordModel"/> and the set's
    /// tables and <c>DocumentDownloadButton</c> offer it. Null: the app's code renders it with its own model.
    /// </summary>
    public string? EntitySet { get; init; }
}

/// <summary>Defines PDF templates in code, like <c>IMailTemplateContributor</c> does mail templates.</summary>
public interface IPdfTemplateContributor
{
    void Define(PdfTemplateContext context);
}

public sealed class PdfTemplateContext
{
    internal Dictionary<string, PdfTemplateDefinition> Definitions { get; } = new(StringComparer.Ordinal);

    /// <summary>Adds the template; a later one with the same key replaces it (an app replaces a library template).</summary>
    public PdfTemplateContext Add(PdfTemplateDefinition definition)
    {
        Definitions[definition.Key] = definition;
        return this;
    }

    /// <summary>A template whose body is the embedded resource <c>Templates/&lt;key&gt;.scriban</c> of the contributor's assembly.</summary>
    /// <param name="entitySet">For a document template: the set whose records it renders (<see cref="DocumentSets.Any"/>: every set).</param>
    public PdfTemplateContext AddEmbedded(System.Reflection.Assembly assembly, string key, string displayName, PdfTemplateKind kind, object sampleModel,
        string? header = null, string? footer = null, PdfPageSettings? page = null, string? entitySet = null) =>
        Add(new(key, displayName, kind, new PdfTemplateContent(Embedded(assembly, key), header, footer, page), sampleModel) { EntitySet = entitySet });

    /// <summary>
    /// A document template for the records of <paramref name="entitySet"/> (an app's <c>Shipments</c>; <see cref="DocumentSets.Any"/>: every set) whose body
    /// is the embedded resource <c>Templates/&lt;key&gt;.scriban</c>; its model is a <see cref="RecordModel"/>, its test data a record with sample values.
    /// </summary>
    public PdfTemplateContext AddRecordTemplate(System.Reflection.Assembly assembly, string key, string displayName, string entitySet,
        string? header = null, string? footer = null, PdfPageSettings? page = null) =>
        AddEmbedded(assembly, key, displayName, PdfTemplateKind.Document, RecordModel.Sample(), header, footer, page, entitySet);

    private static string Embedded(System.Reflection.Assembly assembly, string key)
    {
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(r => r.EndsWith($".Templates.{key}.scriban", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No embedded PDF template '{key}' in {assembly.GetName().Name}.");
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }
}

/// <summary>The templates of every <see cref="IPdfTemplateContributor"/>, read once.</summary>
internal sealed class PdfTemplateDefinitions
{
    public PdfTemplateDefinitions(IEnumerable<IPdfTemplateContributor> contributors)
    {
        var context = new PdfTemplateContext();
        foreach (var contributor in contributors)
        {
            contributor.Define(context);
        }

        All = [.. context.Definitions.Values.OrderBy(d => d.Key, StringComparer.Ordinal)];
    }

    public IReadOnlyList<PdfTemplateDefinition> All { get; }

    public PdfTemplateDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);
}
