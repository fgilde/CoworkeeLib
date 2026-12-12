using Coworkee.Features.Monitoring;

namespace Coworkee.Features.Tests.Monitoring;

public sealed class SecretNamesTests
{
    [Theory]
    [InlineData("Mail__Smtp__Password", true)]
    [InlineData("ConnectionStrings__db", true)]
    [InlineData("connectionstrings__redis", true)]
    [InlineData("Hub__ConnectionString", true)]
    [InlineData("OPENAI_API_KEY", true)]
    [InlineData("Jwt__SigningKeys", true)]
    [InlineData("ApiKey", true)]
    [InlineData("Auth__ClientSecret", true)]
    [InlineData("GITHUB_TOKEN", true)]
    [InlineData("DB_PWD", true)]
    [InlineData("IDENTITY_HEADER", true)]
    [InlineData("IDENTITY_ENDPOINT", true)]
    [InlineData("MSI_ENDPOINT", true)]
    [InlineData("OTEL_EXPORTER_OTLP_HEADERS", true)]
    [InlineData("Storage__BlobUri", true)]
    [InlineData("AZURE_FEDERATED_CREDENTIALS", true)]
    [InlineData("Coworkee__Keycloak__Url", false)]
    [InlineData("ASPNETCORE_URLS", false)]
    [InlineData("KeyVaultName", false)]
    [InlineData("OTEL_SERVICE_NAME", false)]
    [InlineData("AZURE_CLIENT_ID", false)]
    public void Names_that_look_like_secrets_stay_masked(string name, bool secret) => SecretNames.LooksSecret(name, "plain").ShouldBe(secret);

    // whatever the name, a value with credentials in its address stays masked
    [Theory]
    [InlineData("amqp://guest:fake-pass@rabbitmq:5672", true)]
    [InlineData("redis://:fake-pass@cache:6379", true)]
    [InlineData("https://user@example.com/path", true)]
    [InlineData("Host=db;Port=5432", false)]
    [InlineData("https://example.com/a@b", false)]
    [InlineData("admin@example.com", false)]
    [InlineData(null, false)]
    public void Values_with_credentials_in_an_address_stay_masked(string? value, bool secret) =>
        SecretNames.LooksSecret("SERVICE_ADDRESS", value).ShouldBe(secret);
}
