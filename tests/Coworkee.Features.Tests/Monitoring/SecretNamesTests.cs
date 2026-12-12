using Coworkee.Features.Monitoring;

namespace Coworkee.Features.Tests.Monitoring;

public sealed class SecretNamesTests
{
    [Theory]
    [InlineData("Mail__Smtp__Password", true)]
    [InlineData("ConnectionStrings__db", true)]
    [InlineData("connectionstrings__redis", true)]
    [InlineData("OPENAI_API_KEY", true)]
    [InlineData("Jwt__SigningKeys", true)]
    [InlineData("ApiKey", true)]
    [InlineData("Auth__ClientSecret", true)]
    [InlineData("GITHUB_TOKEN", true)]
    [InlineData("DB_PWD", true)]
    [InlineData("Coworkee__Keycloak__Url", false)]
    [InlineData("ASPNETCORE_URLS", false)]
    [InlineData("KeyVaultName", false)]
    [InlineData("OTEL_SERVICE_NAME", false)]
    public void Names_that_look_like_secrets_stay_masked(string name, bool secret) => SecretNames.LooksSecret(name).ShouldBe(secret);
}
