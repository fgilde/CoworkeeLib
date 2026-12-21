using System.Text.Json.Serialization;
using Coworkee.Contracts.Data;

namespace Coworkee.Contracts.ExternalApis;

[JsonConverter(typeof(JsonStringEnumConverter<ExternalApiAuth>))]
public enum ExternalApiAuth
{
    None,

    /// <summary><c>Authorization: Bearer &lt;secret&gt;</c>.</summary>
    Bearer,

    /// <summary>The secret in the header or query parameter <see cref="ExternalApiConnectionRequest.AuthName"/>.</summary>
    ApiKey,

    /// <summary>User <see cref="ExternalApiConnectionRequest.AuthName"/>, password the secret.</summary>
    Basic,

    /// <summary>A token from <see cref="ExternalApiConnectionRequest.TokenUrl"/> for client <see cref="ExternalApiConnectionRequest.AuthName"/> with the secret.</summary>
    OAuthClientCredentials,
}

[JsonConverter(typeof(JsonStringEnumConverter<ExternalApiKeyLocation>))]
public enum ExternalApiKeyLocation
{
    Header,
    Query,
}

[JsonConverter(typeof(JsonStringEnumConverter<ExternalApiParameterLocation>))]
public enum ExternalApiParameterLocation
{
    Path,
    Query,
    Header,
}

[JsonConverter(typeof(JsonStringEnumConverter<ExternalApiBodyMode>))]
public enum ExternalApiBodyMode
{
    /// <summary>No body; one call per record.</summary>
    None,

    /// <summary>One call per record, the record's body object.</summary>
    PerRecord,

    /// <summary>One call, the records' body objects as a JSON array.</summary>
    Array,

    /// <summary>One call, one object with the records' body objects in an array at <see cref="ExternalApiOperationRequest.ItemsPath"/>.</summary>
    Object,
}

[JsonConverter(typeof(JsonStringEnumConverter<ExternalApiResponseMode>))]
public enum ExternalApiResponseMode
{
    /// <summary>The answer is the result.</summary>
    Direct,

    /// <summary>The answer names an id; the server asks <see cref="ExternalApiOperationRequest.StatusPath"/> until the status is done or failed.</summary>
    Poll,
}

[JsonConverter(typeof(JsonStringEnumConverter<ExternalApiJobStatus>))]
public enum ExternalApiJobStatus
{
    Queued,
    Running,

    /// <summary>Sent; the server asks for the status.</summary>
    Waiting,
    Succeeded,
    Failed,
}

public sealed record ExternalApiConnectionRequest(
    string Key,
    string Title,
    string? BaseUrl,
    string? Service,
    ExternalApiAuth Auth,
    string? AuthName = null,
    ExternalApiKeyLocation KeyLocation = ExternalApiKeyLocation.Header,
    string? TokenUrl = null,
    string? Scope = null,
    // null keeps the stored secret, "" removes it
    string? Secret = null);

/// <summary>A connection; its secret is never answered, <see cref="HasSecret"/> says whether one is stored.</summary>
public sealed record ExternalApiConnectionDto(
    Guid Id,
    string Key,
    string Title,
    string? BaseUrl,
    string? Service,
    ExternalApiAuth Auth,
    string? AuthName,
    ExternalApiKeyLocation KeyLocation,
    string? TokenUrl,
    string? Scope,
    bool HasSecret);

/// <param name="Value">A fixed value, used when no rule of the binding gives one.</param>
public sealed record ExternalApiParameter(string Name, ExternalApiParameterLocation In, bool Required = false, string? Value = null, string? Description = null);

/// <param name="IdempotencyKey">
/// Sends the header <c>Idempotency-Key</c> with the job's id, so the API recognises a repeated call: then a POST or PATCH is tried again after a
/// timeout or 5xx too. Without it only GET, PUT, DELETE (and calls that never left, or 429) are repeated.
/// </param>
public sealed record ExternalApiOperationRequest(
    Guid ConnectionId,
    string Key,
    string Title,
    string Method,
    string Path,
    IReadOnlyList<ExternalApiParameter> Parameters,
    ExternalApiBodyMode BodyMode,
    IReadOnlyList<string>? BodyFields = null,
    string? ItemsPath = null,
    ExternalApiResponseMode ResponseMode = ExternalApiResponseMode.Direct,
    string? ResultIdPath = null,
    string? StatusPath = null,
    string? StatusField = null,
    IReadOnlyList<string>? DoneValues = null,
    IReadOnlyList<string>? FailedValues = null,
    Guid? FollowUpOf = null,
    bool IdempotencyKey = false);

/// <param name="FullKey">How code and workflows name it: <c>&lt;connection&gt;.&lt;operation&gt;</c>.</param>
public sealed record ExternalApiOperationDto(
    Guid Id,
    Guid ConnectionId,
    string Key,
    string FullKey,
    string Title,
    string Method,
    string Path,
    IReadOnlyList<ExternalApiParameter> Parameters,
    ExternalApiBodyMode BodyMode,
    IReadOnlyList<string> BodyFields,
    string? ItemsPath,
    ExternalApiResponseMode ResponseMode,
    string? ResultIdPath,
    string? StatusPath,
    string? StatusField,
    IReadOnlyList<string> DoneValues,
    IReadOnlyList<string> FailedValues,
    Guid? FollowUpOf,
    bool IdempotencyKey = false);

/// <param name="Document">An OpenAPI 3 or Swagger 2 document as JSON or YAML; empty when <paramref name="Url"/> names where to fetch it.</param>
/// <param name="Url">
/// Where the server fetches the document (through the URL guard of outgoing calls): absolute, or a path below the connection's base address;
/// <c>{{Name}}</c> and <c>{setting:Name}</c> take the value of a setting.
/// </param>
/// <param name="WithAuth">Fetch with the connection's sign-in; only for an address of the connection's host.</param>
public sealed record ExternalApiImportRequest(Guid ConnectionId, string? Document, string? Url = null, bool WithAuth = false);

public sealed record ExternalApiImportResultDto(int Added, int Updated, IReadOnlyList<string> Keys, IReadOnlyList<string> Warnings);

/// <param name="Rules">A formula per target: a parameter name, or <c>body.&lt;path&gt;</c> for a field of the record's body object.</param>
public sealed record ExternalApiBindingRequest(Guid OperationId, string EntitySet, string Title, IReadOnlyList<MappingRule> Rules);

public sealed record ExternalApiBindingDto(Guid Id, Guid OperationId, string OperationTitle, string EntitySet, string Title, IReadOnlyList<MappingRule> Rules);

/// <summary>An action the user may start: on records of a set (<see cref="Id"/> the binding), or after a job (<see cref="Id"/> the following operation).</summary>
public sealed record ExternalApiOfferDto(Guid Id, string Title, string OperationKey);

public sealed record ExternalApiJobDto(
    Guid Id,
    Guid OperationId,
    string OperationTitle,
    string? EntitySet,
    IReadOnlyList<Guid> RecordIds,
    ExternalApiJobStatus Status,
    int Attempts,
    string? ResultId,
    int? ResponseStatus,
    string? Error,
    string? Explanation,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    DateTimeOffset? FinishedAt);

/// <summary>One exchange of a job (the send, every status question); secrets masked, bodies cut.</summary>
public sealed record ExternalApiCallDto(Guid Id, string Kind, string Request, string? Response, int? Status, string? Error, long DurationMs, DateTimeOffset CreatedAt);

/// <param name="Result">The last answer (the send's, or the last status answer).</param>
/// <param name="FollowUps">Operations that may follow this one, offered once it succeeded.</param>
public sealed record ExternalApiJobDetailDto(
    ExternalApiJobDto Job,
    string? Result,
    IReadOnlyList<ExternalApiCallDto> Calls,
    IReadOnlyList<ExternalApiOfferDto> FollowUps,
    bool CanExplain);
