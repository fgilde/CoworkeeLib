using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Contracts;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.Mapping;
using Coworkee.Settings;
using Coworkee.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.ExternalApis;

/// <summary>The connections, operations and bindings of the tenant: checked, saved (the pipeline commits) and answered without secrets.</summary>
internal sealed partial class ExternalApiAdmin(
    CoworkeeDbContext db, ExternalApiSecrets secrets, OutgoingRequests outgoing, ODataEntityRegistry registry, MappingEvaluator evaluator, IServiceProvider services)
{
    internal static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,99}$")]
    internal static partial Regex KeyPattern();

    /// <summary>A setting or a constant in an address: <c>{setting:Name}</c>, or <c>{{Name}}</c> as other tools write it.</summary>
    [GeneratedRegex(@"\{\{\s*(?<name>[^{}\s]+)\s*\}\}|\{setting:(?<name>[^}]*)\}")]
    internal static partial Regex SettingPlaceholder();

    [GeneratedRegex(@"\{([^}]+)\}")]
    internal static partial Regex PathParameter();

    private static Error Missing(string what) => Error.NotFound("external_apis.not_found", $"The {what} does not exist.");

    // ---- connections

    public async Task<IReadOnlyList<ExternalApiConnectionDto>> ConnectionsAsync(CancellationToken cancellationToken) =>
        (await db.Set<ExternalApiConnection>().AsNoTracking().OrderBy(c => c.Title).ToListAsync(cancellationToken)).Select(Dto).ToList();

    public async Task<Result<ExternalApiConnectionDto>> SaveConnectionAsync(Guid? id, ExternalApiConnectionRequest request, CancellationToken cancellationToken)
    {
        var connection = id is { } existing ? await db.Set<ExternalApiConnection>().FirstOrDefaultAsync(c => c.Id == existing, cancellationToken) : null;
        if (id is not null && connection is null)
        {
            return Missing("connection");
        }

        if (await CheckAsync(request, connection, cancellationToken) is { } problem)
        {
            return problem;
        }

        var moved = Moved(request, connection);
        if (connection is null)
        {
            connection = new ExternalApiConnection { Key = request.Key, Title = request.Title };
            db.Add(connection);
        }

        connection.Key = request.Key;
        connection.Title = request.Title.Trim();
        connection.BaseUrl = Blank(request.BaseUrl);
        connection.Service = Blank(request.Service);
        connection.Auth = request.Auth;
        connection.AuthName = Blank(request.AuthName);
        connection.KeyLocation = request.KeyLocation;
        connection.TokenUrl = Blank(request.TokenUrl);
        connection.Scope = Blank(request.Scope);
        if (request.Secret is not null)
        {
            connection.ProtectedSecret = request.Secret.Length == 0 ? null : secrets.Protect(request.Secret);
        }
        else if (moved)
        {
            // the secret goes only where it was entered for: a new address or sign-in needs it again (CheckAsync refuses that without one)
            connection.ProtectedSecret = null;
        }

        return Dto(connection);
    }

    private async Task<Error?> CheckAsync(ExternalApiConnectionRequest request, ExternalApiConnection? connection, CancellationToken cancellationToken)
    {
        if (!KeyPattern().IsMatch(request.Key ?? ""))
        {
            return Error.Validation(nameof(request.Key), "A key has letters, digits, '-' and '_' only (at most 100).");
        }

        if (await db.Set<ExternalApiConnection>().AnyAsync(c => c.Key == request.Key && c.Id != (connection == null ? Guid.Empty : connection.Id), cancellationToken))
        {
            return Error.Validation(nameof(request.Key), $"There is a connection '{request.Key}' already.");
        }

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > ExternalApiModel.TitleLength)
        {
            return Error.Validation(nameof(request.Title), "A title is needed (at most 200 characters).");
        }

        var options = await outgoing.OptionsAsync(cancellationToken);
        var baseUrl = Blank(request.BaseUrl);
        if (Blank(request.Service) is { } service)
        {
            if (services.GetService<IServiceDirectory>() is not { } directory || await directory.ResolveAsync(service, cancellationToken) is null)
            {
                return Error.Validation(nameof(request.Service), $"There is no service '{service}'.");
            }

            if (baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out var absolute) && absolute.Scheme.StartsWith("http", StringComparison.Ordinal))
            {
                return Error.Validation(nameof(request.BaseUrl), "With a service, the base is a path below its address.");
            }
        }
        else if (baseUrl is null)
        {
            return Error.Validation(nameof(request.BaseUrl), "A base address or a service is needed.");
        }
        else if (!SettingPlaceholder().IsMatch(baseUrl) && outgoing.Check(baseUrl, options) is { } blocked)
        {
            return Error.Validation(nameof(request.BaseUrl), blocked);
        }

        if (baseUrl?.Length > ExternalApiModel.UrlLength)
        {
            return Error.Validation(nameof(request.BaseUrl), "The base address is too long.");
        }

        foreach (Match match in SettingPlaceholder().Matches(baseUrl ?? ""))
        {
            if (await PlaceholderAsync(match.Groups["name"].Value, cancellationToken) is { } problem)
            {
                return Error.Validation(nameof(request.BaseUrl), problem);
            }
        }

        if (request.Auth is ExternalApiAuth.ApiKey or ExternalApiAuth.Basic or ExternalApiAuth.OAuthClientCredentials && Blank(request.AuthName) is null)
        {
            return Error.Validation(nameof(request.AuthName), request.Auth switch
            {
                ExternalApiAuth.ApiKey => "The name of the key's header or query parameter is needed.",
                ExternalApiAuth.Basic => "The user name is needed.",
                _ => "The client id is needed.",
            });
        }

        if (request.Auth == ExternalApiAuth.OAuthClientCredentials && (Blank(request.TokenUrl) is not { } tokenUrl || outgoing.Check(tokenUrl, options) is not null))
        {
            return Error.Validation(nameof(request.TokenUrl), Blank(request.TokenUrl) is { } url ? outgoing.Check(url, options)! : "The token address is needed.");
        }

        if (request.Secret?.Length > 2000 || request.AuthName?.Length > ExternalApiModel.TitleLength || request.Scope?.Length > 500 || request.TokenUrl?.Length > ExternalApiModel.UrlLength)
        {
            return Error.Validation(nameof(request.Secret), "A value is too long.");
        }

        var hasSecret = request.Secret is null ? connection?.ProtectedSecret is not null : request.Secret.Length > 0;
        if (request.Auth != ExternalApiAuth.None && request.Secret is null && hasSecret && Moved(request, connection))
        {
            return Error.Validation(nameof(request.Secret), "The address or sign-in changed: enter the secret again.");
        }

        return request.Auth != ExternalApiAuth.None && !hasSecret ? Error.Validation(nameof(request.Secret), "The secret is needed.") : null;
    }

    /// <summary>Whether a saved connection gets another destination or sign-in, so that its stored secret would go somewhere else.</summary>
    private static bool Moved(ExternalApiConnectionRequest request, ExternalApiConnection? connection) =>
        connection is not null && (Blank(request.BaseUrl) != connection.BaseUrl || Blank(request.Service) != connection.Service
            || Blank(request.TokenUrl) != connection.TokenUrl || request.Auth != connection.Auth || Blank(request.AuthName) != connection.AuthName
            || request.KeyLocation != connection.KeyLocation);

    /// <summary>
    /// Why the name may not be part of an address, or null. A setting of that name comes first: it must not be a secret (addresses end in logs).
    /// Without one, a constant administrators defined (<see cref="IFormulaConstants"/>, with the dynamic entities) fills it.
    /// </summary>
    internal async Task<string?> PlaceholderAsync(string name, CancellationToken cancellationToken) =>
        services.GetService<ISettingDefinitionManager>()?.Find(name) switch
        {
            { IsEncrypted: true } => $"The setting '{name}' is a secret; secrets do not belong in addresses.",
            { } => null,
            null => (await ConstantAsync(name, cancellationToken)).Found ? null : $"There is no setting or constant '{name}'.",
        };

    private Task<(bool Found, string? Value)> ConstantAsync(string name, CancellationToken cancellationToken) =>
        services.GetService<IFormulaConstants>() is { } constants
            ? constants.ValueAsync(name, DateOnly.FromDateTime((services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().UtcDateTime), cancellationToken)
            : Task.FromResult<(bool, string?)>((false, null));

    /// <summary><paramref name="text"/> with its settings and constants filled in (<see cref="SettingPlaceholder"/>); an error names one that is unknown, secret or empty.</summary>
    internal async Task<(string? Text, string? Error)> SettingsAsync(string text, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in SettingPlaceholder().Matches(text).Select(m => m.Groups["name"].Value).Distinct().ToList())
        {
            if (await PlaceholderAsync(name, cancellationToken) is { } problem)
            {
                return (null, problem);
            }

            string? value;
            if (services.GetService<ISettingDefinitionManager>()?.Find(name) is not null)
            {
                value = services.GetService<ISettingProvider>() is { } settings ? await settings.GetAsync(name, cancellationToken) : null;
                if (string.IsNullOrWhiteSpace(value))
                {
                    return (null, $"The setting '{name}' has no value.");
                }
            }
            else if (string.IsNullOrWhiteSpace(value = (await ConstantAsync(name, cancellationToken)).Value))
            {
                return (null, $"The constant '{name}' has no value today.");
            }

            values[name] = value;
        }

        return (SettingPlaceholder().Replace(text, m => values[m.Groups["name"].Value]), null);
    }

    public async Task<Result> DeleteConnectionAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await db.Set<ExternalApiConnection>().FirstOrDefaultAsync(c => c.Id == id, cancellationToken) is not { } connection)
        {
            return Missing("connection");
        }

        foreach (var operation in await db.Set<ExternalApiOperation>().Where(o => o.ConnectionId == id).ToListAsync(cancellationToken))
        {
            await RemoveAsync(operation, cancellationToken);
        }

        db.Remove(connection);
        return Result.Success();
    }

    // ---- operations

    public async Task<IReadOnlyList<ExternalApiOperationDto>> OperationsAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var connections = await db.Set<ExternalApiConnection>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Key, cancellationToken);
        var operations = await db.Set<ExternalApiOperation>().AsNoTracking().Where(o => connectionId == null || o.ConnectionId == connectionId)
            .OrderBy(o => o.Title).ToListAsync(cancellationToken);
        return operations.Select(o => Dto(o, connections.GetValueOrDefault(o.ConnectionId, "?"))).ToList();
    }

    public async Task<Result<ExternalApiOperationDto>> SaveOperationAsync(Guid? id, ExternalApiOperationRequest request, CancellationToken cancellationToken)
    {
        var operation = id is { } existing ? await db.Set<ExternalApiOperation>().FirstOrDefaultAsync(o => o.Id == existing, cancellationToken) : null;
        if (id is not null && operation is null)
        {
            return Missing("operation");
        }

        if (await db.Set<ExternalApiConnection>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ConnectionId, cancellationToken) is not { } connection)
        {
            return Missing("connection");
        }

        if (Check(request) is { } problem)
        {
            return problem;
        }

        if (await db.Set<ExternalApiOperation>().AnyAsync(o => o.ConnectionId == request.ConnectionId && o.Key == request.Key && o.Id != (operation == null ? Guid.Empty : operation.Id), cancellationToken))
        {
            return Error.Validation(nameof(request.Key), $"The connection has an operation '{request.Key}' already.");
        }

        if (request.FollowUpOf is { } before && (before == operation?.Id || !await db.Set<ExternalApiOperation>().AnyAsync(o => o.Id == before, cancellationToken)))
        {
            return Error.Validation(nameof(request.FollowUpOf), "An operation follows another existing one.");
        }

        if (operation is null)
        {
            operation = new ExternalApiOperation { Key = request.Key, Title = request.Title, Method = request.Method, Path = request.Path };
            db.Add(operation);
        }

        Apply(operation, request);
        return Dto(operation, connection.Key);
    }

    internal static void Apply(ExternalApiOperation operation, ExternalApiOperationRequest request)
    {
        operation.ConnectionId = request.ConnectionId;
        operation.Key = request.Key;
        operation.Title = request.Title.Trim();
        operation.Method = request.Method.ToUpperInvariant();
        operation.Path = request.Path.Trim();
        operation.Parameters = [.. request.Parameters];
        operation.BodyMode = request.BodyMode;
        operation.BodyFields = [.. request.BodyFields ?? []];
        operation.ItemsPath = Blank(request.ItemsPath);
        operation.ResponseMode = request.ResponseMode;
        operation.ResultIdPath = Blank(request.ResultIdPath);
        operation.StatusPath = Blank(request.StatusPath);
        operation.StatusField = Blank(request.StatusField);
        operation.DoneValues = [.. request.DoneValues ?? []];
        operation.FailedValues = [.. request.FailedValues ?? []];
        operation.FollowUpOf = request.FollowUpOf;
        operation.IdempotencyKey = request.IdempotencyKey;
    }

    internal static Error? Check(ExternalApiOperationRequest request)
    {
        if (!KeyPattern().IsMatch(request.Key ?? ""))
        {
            return Error.Validation(nameof(request.Key), "A key has letters, digits, '-' and '_' only (at most 100).");
        }

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > ExternalApiModel.TitleLength)
        {
            return Error.Validation(nameof(request.Title), "A title is needed (at most 200 characters).");
        }

        if (!Methods.Contains(request.Method?.ToUpperInvariant()))
        {
            return Error.Validation(nameof(request.Method), "The method is one of GET, POST, PUT, PATCH and DELETE.");
        }

        if (request.Path is null || request.Path.Length > ExternalApiModel.UrlLength || request.Path.Contains("://", StringComparison.Ordinal))
        {
            return Error.Validation(nameof(request.Path), "The path is below the connection's base address.");
        }

        if (request.Parameters.Count > 100 || request.Parameters.Any(p => string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > ExternalApiModel.KeyLength || p.Value?.Length > 2000)
            || request.Parameters.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            return Error.Validation(nameof(request.Parameters), "Every parameter has its own name (at most 100 parameters).");
        }

        if (PathParameter().Matches(request.Path).Select(m => m.Groups[1].Value).FirstOrDefault(name => !request.Parameters.Any(p => p.In == ExternalApiParameterLocation.Path && p.Name == name)) is { } unknown)
        {
            return Error.Validation(nameof(request.Path), $"The path names '{unknown}', which is no path parameter.");
        }

        if (request.BodyFields?.Count > MappingEvaluator.MostRules)
        {
            return Error.Validation(nameof(request.BodyFields), "At most 200 body fields.");
        }

        if (request.BodyMode == ExternalApiBodyMode.Object && Blank(request.ItemsPath) is null)
        {
            return Error.Validation(nameof(request.ItemsPath), "Where the records go in the body object is needed.");
        }

        if (request.ResponseMode == ExternalApiResponseMode.Poll
            && (Blank(request.ResultIdPath) is null || request.StatusPath?.Contains("{id}", StringComparison.Ordinal) != true || Blank(request.StatusField) is null || request.DoneValues is not { Count: > 0 }))
        {
            return Error.Validation(nameof(request.StatusPath), "Asking for the status needs where the answer has the id, a status path with {id}, the status field and the values that mean done.");
        }

        return null;
    }

    public async Task<Result> DeleteOperationAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await db.Set<ExternalApiOperation>().FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } operation)
        {
            return Missing("operation");
        }

        await RemoveAsync(operation, cancellationToken);
        return Result.Success();
    }

    private async Task RemoveAsync(ExternalApiOperation operation, CancellationToken cancellationToken)
    {
        db.RemoveRange(await db.Set<ExternalApiBinding>().Where(b => b.OperationId == operation.Id).ToListAsync(cancellationToken));
        foreach (var next in await db.Set<ExternalApiOperation>().Where(o => o.FollowUpOf == operation.Id).ToListAsync(cancellationToken))
        {
            next.FollowUpOf = null;
        }

        db.Remove(operation);
    }

    // ---- import

    public async Task<Result<ExternalApiImportResultDto>> ImportAsync(ExternalApiImportRequest request, CancellationToken cancellationToken)
    {
        if (await db.Set<ExternalApiConnection>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ConnectionId, cancellationToken) is not { } connection)
        {
            return Missing("connection");
        }

        var document = request.Document;
        if (Blank(request.Url) is { } url)
        {
            var fetched = await FetchAsync(connection, url, request.WithAuth, cancellationToken);
            if (!fetched.IsSuccess)
            {
                return fetched.Error!;
            }

            document = fetched.Value;
        }

        var read = OpenApiImport.Read(document ?? "");
        if (!read.IsSuccess)
        {
            return read.Error!;
        }

        var existing = await db.Set<ExternalApiOperation>().Where(o => o.ConnectionId == request.ConnectionId).ToDictionaryAsync(o => o.Key, cancellationToken);
        var (added, updated, warnings) = (0, 0, new List<string>(read.Value.Warnings));
        foreach (var operation in read.Value.Operations)
        {
            var wanted = operation with { ConnectionId = request.ConnectionId };
            if (Check(wanted) is { } problem)
            {
                warnings.Add($"{operation.Key}: {problem.Message}");
                continue;
            }

            if (existing.TryGetValue(operation.Key, out var known))
            {
                // what the admin set for the answer (status questions, follow-up), the idempotency key and fixed parameter values stay
                Apply(known, wanted with
                {
                    ResponseMode = known.ResponseMode, ResultIdPath = known.ResultIdPath, StatusPath = known.StatusPath, StatusField = known.StatusField,
                    DoneValues = known.DoneValues, FailedValues = known.FailedValues, FollowUpOf = known.FollowUpOf, ItemsPath = known.ItemsPath ?? wanted.ItemsPath,
                    IdempotencyKey = known.IdempotencyKey,
                    Parameters = [.. wanted.Parameters.Select(p => known.Parameters.FirstOrDefault(k => k.In == p.In && string.Equals(k.Name, p.Name, StringComparison.OrdinalIgnoreCase)) is { } was
                        ? p with { Value = was.Value, Description = p.Description ?? was.Description } : p)],
                });
                updated++;
            }
            else
            {
                var created = new ExternalApiOperation { Key = wanted.Key, Title = wanted.Title, Method = wanted.Method, Path = wanted.Path };
                Apply(created, wanted);
                db.Add(created);
                existing[created.Key] = created;
                added++;
            }
        }

        return new ExternalApiImportResultDto(added, updated, [.. read.Value.Operations.Select(o => o.Key)], warnings);
    }

    /// <summary>
    /// The document at <paramref name="url"/> (settings filled in, a path taken below the connection's base address), fetched by the server through
    /// the URL guard of outgoing calls, read up to <see cref="OpenApiImport.MostCharacters"/>. The connection's sign-in goes only to its own host.
    /// </summary>
    private async Task<Result<string>> FetchAsync(ExternalApiConnection connection, string url, bool withAuth, CancellationToken cancellationToken)
    {
        if (url.Length > ExternalApiModel.UrlLength)
        {
            return Error.Validation("Url", "The address is too long.");
        }

        var (resolved, settingError) = await SettingsAsync(url, cancellationToken);
        if (settingError is not null)
        {
            return Error.Validation("Url", settingError);
        }

        var runner = services.GetRequiredService<ExternalApiJobRunner>();
        string? baseUrl = null;
        // a path ("/api/openapi.yaml") goes below the base address; on Linux Uri reads it as an absolute file address, hence WebAddress.TryAbsolute
        if (withAuth || !WebAddress.TryAbsolute(resolved, out _))
        {
            var (address, baseError) = await runner.BaseUrlAsync(connection, cancellationToken);
            if (baseError is not null)
            {
                return Error.Validation("Url", baseError);
            }

            baseUrl = address;
        }

        if (!WebAddress.TryAbsolute(resolved, out var target))
        {
            if (!Uri.TryCreate($"{baseUrl!.TrimEnd('/')}/{resolved!.TrimStart('/')}", UriKind.Absolute, out target))
            {
                return Error.Validation("Url", "The address is no URL.");
            }
        }

        if (target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps)
        {
            return Error.Validation("Url", "The address is no http or https URL.");
        }

        // the secret goes only where it was entered for: the host (scheme and port) of the connection's base address
        if (withAuth && !(Uri.TryCreate(baseUrl, UriKind.Absolute, out var own) && Uri.Compare(own, target, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0))
        {
            return Error.Validation("Url", "The connection's sign-in goes only to the host of its base address.");
        }

        var policy = await outgoing.OptionsAsync(cancellationToken);
        HttpRequestMessage? request;
        if (withAuth)
        {
            var (signed, _, authError) = await runner.RequestAsync(HttpMethod.Get, target.AbsoluteUri, connection, policy, cancellationToken);
            if (authError is not null)
            {
                return Error.Validation("Url", authError);
            }

            request = signed;
        }
        else
        {
            request = new HttpRequestMessage(HttpMethod.Get, target);
        }

        using (request)
        {
            request!.Headers.Accept.ParseAdd("application/json, application/yaml;q=0.9, text/yaml;q=0.9, */*;q=0.5");
            var response = await outgoing.SendAsync(request, policy, OpenApiImport.MostCharacters, cancellationToken);
            if (response.Error is { } error)
            {
                return Error.Validation("Url", $"The document could not be fetched: {error}");
            }

            return response.Body is { Length: > OpenApiImport.MostCharacters }
                ? Error.Validation("Url", "The document is larger than 5 million characters.")
                : response.Body ?? "";
        }
    }

    // ---- bindings

    public async Task<IReadOnlyList<ExternalApiBindingDto>> BindingsAsync(string? entitySet, CancellationToken cancellationToken)
    {
        var name = entitySet is null ? null : registry.Find(entitySet)?.EntitySet ?? entitySet;
        var titles = await db.Set<ExternalApiOperation>().AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Title, cancellationToken);
        var bindings = await db.Set<ExternalApiBinding>().AsNoTracking().Where(b => name == null || b.EntitySet == name).OrderBy(b => b.Title).ToListAsync(cancellationToken);
        return bindings.Select(b => Dto(b, titles.GetValueOrDefault(b.OperationId, "?"))).ToList();
    }

    public async Task<Result<ExternalApiBindingDto>> SaveBindingAsync(Guid? id, ExternalApiBindingRequest request, CancellationToken cancellationToken)
    {
        var binding = id is { } existing ? await db.Set<ExternalApiBinding>().FirstOrDefaultAsync(b => b.Id == existing, cancellationToken) : null;
        if (id is not null && binding is null)
        {
            return Missing("binding");
        }

        if (await db.Set<ExternalApiOperation>().AsNoTracking().FirstOrDefaultAsync(o => o.Id == request.OperationId, cancellationToken) is not { } operation)
        {
            return Missing("operation");
        }

        if (registry.Find(request.EntitySet ?? "") is not { } set)
        {
            return Error.Validation(nameof(request.EntitySet), $"There is no set '{request.EntitySet}'.");
        }

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > ExternalApiModel.TitleLength)
        {
            return Error.Validation(nameof(request.Title), "A title is needed (at most 200 characters).");
        }

        var readable = await evaluator.ReadableAsync(set.EntitySet, cancellationToken);
        if (!readable.IsSuccess)
        {
            return readable.Error!;
        }

        if (Check(operation, request.Rules, readable.Value) is { } problem)
        {
            return problem;
        }

        if (binding is null)
        {
            binding = new ExternalApiBinding { EntitySet = set.EntitySet, Title = request.Title };
            db.Add(binding);
        }

        binding.OperationId = operation.Id;
        binding.EntitySet = set.EntitySet;
        binding.Title = request.Title.Trim();
        binding.Rules = JsonSerializer.Serialize(request.Rules, JsonSerializerOptions.Web);
        return Dto(binding, operation.Title);
    }

    /// <summary>Whether the rules fit the operation: a target is a parameter or a body field, every required parameter gets a value.</summary>
    internal static Error? Check(ExternalApiOperation operation, IReadOnlyList<MappingRule> rules, IReadOnlyCollection<string>? readable)
    {
        if (rules.Count > MappingEvaluator.MostRules)
        {
            return Error.Validation("Rules", "At most 200 rules.");
        }

        foreach (var rule in rules)
        {
            var body = rule.Target?.StartsWith("body.", StringComparison.Ordinal) == true;
            if (string.IsNullOrWhiteSpace(rule.Target) || (body ? operation.BodyMode == ExternalApiBodyMode.None || rule.Target.Length <= 5 : !operation.Parameters.Any(p => p.Name == rule.Target)))
            {
                return Error.Validation("Rules", $"'{rule.Target}' is no parameter of the operation{(operation.BodyMode == ExternalApiBodyMode.None ? "" : " and does not start with 'body.'")}.");
            }

            if (MappingEvaluator.Problem(rule, readable) is { } problem)
            {
                return Error.Validation("Rules", $"{rule.Target}: {problem}");
            }
        }

        if (rules.GroupBy(r => r.Target).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            return Error.Validation("Rules", $"'{twice.Key}' has two rules.");
        }

        return operation.Parameters.FirstOrDefault(p => (p.Required || p.In == ExternalApiParameterLocation.Path) && p.Value is null && !rules.Any(r => r.Target == p.Name)) is { } open
            ? Error.Validation("Rules", $"The parameter '{open.Name}' needs a rule.")
            : null;
    }

    public async Task<Result> DeleteBindingAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await db.Set<ExternalApiBinding>().FirstOrDefaultAsync(b => b.Id == id, cancellationToken) is not { } binding)
        {
            return Missing("binding");
        }

        db.Remove(binding);
        return Result.Success();
    }

    // ---- shapes

    internal static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static ExternalApiConnectionDto Dto(ExternalApiConnection c) =>
        new(c.Id, c.Key, c.Title, c.BaseUrl, c.Service, c.Auth, c.AuthName, c.KeyLocation, c.TokenUrl, c.Scope, c.ProtectedSecret is not null);

    internal static ExternalApiOperationDto Dto(ExternalApiOperation o, string connectionKey) =>
        new(o.Id, o.ConnectionId, o.Key, $"{connectionKey}.{o.Key}", o.Title, o.Method, o.Path, o.Parameters, o.BodyMode, o.BodyFields, o.ItemsPath, o.ResponseMode,
            o.ResultIdPath, o.StatusPath, o.StatusField, o.DoneValues, o.FailedValues, o.FollowUpOf, o.IdempotencyKey);

    internal static ExternalApiBindingDto Dto(ExternalApiBinding b, string operationTitle) => new(b.Id, b.OperationId, operationTitle, b.EntitySet, b.Title, Rules(b));

    internal static List<MappingRule> Rules(ExternalApiBinding binding) => JsonSerializer.Deserialize<List<MappingRule>>(binding.Rules, JsonSerializerOptions.Web) ?? [];
}
