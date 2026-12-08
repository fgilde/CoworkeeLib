using System.Net;
using Coworkee.Application.Localization;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Scriban;
using Scriban.Runtime;

namespace Coworkee.Mailing;

internal sealed class MailTemplateRenderer(CoworkeeDbContext db, ICurrentUser currentUser, IMailTemplateCatalog catalog, IEnumerable<IDefaultLanguage> defaultLanguages) : IMailTemplateRenderer
{
    public async Task<RenderedMail> RenderAsync(string name, object model, string? culture, CancellationToken cancellationToken) =>
        await RenderContentAsync(await ResolveAsync(name, culture, cancellationToken), model, culture, cancellationToken);

    public async Task<RenderedMail> RenderContentAsync(MailTemplateContent content, object model, string? culture, CancellationToken cancellationToken) =>
        await RenderContentAsync(content, await ResolveAsync(CoreMailTemplates.Layout, culture, cancellationToken), model, cancellationToken);

    public async Task<RenderedMail> RenderContentAsync(MailTemplateContent content, MailTemplateContent layout, object model, CancellationToken cancellationToken)
    {
        var plain = ToScript(model, escape: false);
        var subject = (await RenderAsync(content.Subject, plain)).Trim();
        var body = await RenderAsync(content.Body, ToScript(model, escape: true));
        var layoutModel = new ScriptObject { ["subject"] = WebUtility.HtmlEncode(subject), ["content"] = body };
        if (plain.TryGetValue("unsubscribe_url", out var unsubscribe) && unsubscribe is string { Length: > 0 } link
            && Uri.TryCreate(link, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            layoutModel["unsubscribe_url"] = WebUtility.HtmlEncode(link);
        }

        return new RenderedMail(subject, await RenderAsync(layout.Body, layoutModel));
    }

    public async Task<MailTemplateContent> ResolveAsync(string name, string? culture, CancellationToken cancellationToken)
    {
        var definition = await catalog.FindAsync(name, cancellationToken) ?? throw new ArgumentException($"Mail template '{name}' is not defined.", nameof(name));
        var custom = catalog.IsCustom(definition);
        var candidates = MailCultures.Candidates(culture, await defaultLanguages.GetAsync(cancellationToken));
        var tenantId = currentUser.TenantId;
        var stored = db.Set<MailTemplateOverride>().AsNoTracking().Where(o => o.Name == name && (o.TenantId == null || o.TenantId == tenantId));
        if (!custom)
        {
            stored = stored.Where(o => candidates.Contains(o.Culture));
        }

        var overrides = (await stored.ToListAsync(cancellationToken)).OrderBy(o => o.CreatedAt).ThenBy(o => MailCultures.FallbackOrder(o.Culture)).ThenBy(o => o.Culture, StringComparer.Ordinal).ToList();

        foreach (var candidate in candidates)
        {
            var match = overrides.FirstOrDefault(o => o.TenantId != null && Same(o.Culture, candidate))
                ?? overrides.FirstOrDefault(o => o.TenantId == null && Same(o.Culture, candidate));
            if (match is not null)
            {
                return new MailTemplateContent(match.Subject, match.Body);
            }

            if (definition.Defaults.FirstOrDefault(d => Same(d.Key, candidate)).Value is { } content)
            {
                return content;
            }
        }

        if (custom)
        {
            return overrides.FirstOrDefault() is { } any ? new MailTemplateContent(any.Subject, any.Body) : new MailTemplateContent(string.Empty, string.Empty);
        }

        return definition.Defaults[MailCultures.Fallback];
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static Task<string> RenderAsync(string text, ScriptObject model) => TemplateScript.RenderAsync(text, model, "Mail template");

    private static ScriptObject ToScript(object model, bool escape) => TemplateScript.Model(model, escape);
}
