namespace Coworkee.Contracts.Monitoring;

/// <summary>What a resource of the environment view is.</summary>
public enum EnvironmentResourceKind
{
    /// <summary>A project of the app (api, web, auth server): its image comes from the app's own registry.</summary>
    Project,

    /// <summary>A container beside the app (Keycloak, RabbitMQ, SQL Server, ...).</summary>
    Container,

    /// <summary>A job (the migrations).</summary>
    Job,
}
