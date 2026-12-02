using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using RabbitMQ.Client;
using static Coworkee.Aspire.Tests.RedisToolsTests;

namespace Coworkee.Aspire.Tests;

/// <summary>A real broker started the way the app host starts it with the auth server: its OAuth 2 configuration, the scope alias and the AMQP login.</summary>
public sealed partial class RabbitMqBrokerTests : IAsyncLifetime
{
    private const string Password = "broker-Password1";
    private readonly RSA _key = RSA.Create(2048);
    private readonly string _jwks = Directory.CreateTempSubdirectory("rabbitmq-jwks-").FullName;
    private INetwork _network = null!;
    private IContainer _keys = null!;
    private IContainer _rabbitMq = null!;

    public async ValueTask InitializeAsync()
    {
        var parameters = _key.ExportParameters(false);
        foreach (var folder in new[] { "html", "conf", "certs" })
        {
            Directory.CreateDirectory(Path.Combine(_jwks, folder));
        }

        // RabbitMQ takes key servers at https addresses only; the local run's configuration does not check their certificate
        using (var tls = RSA.Create(2048))
        {
            using var certificate = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=keys", tls, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            await File.WriteAllTextAsync(Path.Combine(_jwks, "certs", "cert.pem"), certificate.ExportCertificatePem());
            await File.WriteAllTextAsync(Path.Combine(_jwks, "certs", "key.pem"), tls.ExportPkcs8PrivateKeyPem());
        }

        await File.WriteAllTextAsync(Path.Combine(_jwks, "conf", "default.conf"),
            "server { listen 443 ssl; ssl_certificate /etc/nginx/certs/cert.pem; ssl_certificate_key /etc/nginx/certs/key.pem; root /usr/share/nginx/html; }");
        await File.WriteAllTextAsync(Path.Combine(_jwks, "html", "jwks.json"), JsonSerializer.Serialize(new
        {
            keys = new[] { new { kty = "RSA", use = "sig", alg = "RS256", kid = "k1", n = Base64Url(parameters.Modulus!), e = Base64Url(parameters.Exponent!) } },
        }));

        // the configuration and the start script of the app host; the keys come from a web server on the same network instead of the auth server
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        var rabbitMq = Allocated(app.RabbitMq!.Resource);
        Allocated(app.AuthServer!.Resource);
        var conf = JwksLine().Replace((await Environment(rabbitMq))[CoworkeeApp.RabbitMqConfVariable]!, "auth_oauth2.jwks_uri = https://keys/jwks.json");
        var args = await rabbitMq.GetArgumentValuesAsync(DistributedApplicationOperation.Publish);
        var image = rabbitMq.Annotations.OfType<ContainerImageAnnotation>().Single();

        _network = new NetworkBuilder().Build();
        _keys = new ContainerBuilder("nginx:1.27-alpine")
            .WithNetwork(_network).WithNetworkAliases("keys")
            .WithBindMount(Path.Combine(_jwks, "html"), "/usr/share/nginx/html", DotNet.Testcontainers.Configurations.AccessMode.ReadOnly)
            .WithBindMount(Path.Combine(_jwks, "conf"), "/etc/nginx/conf.d", DotNet.Testcontainers.Configurations.AccessMode.ReadOnly)
            .WithBindMount(Path.Combine(_jwks, "certs"), "/etc/nginx/certs", DotNet.Testcontainers.Configurations.AccessMode.ReadOnly)
            .Build();
        _rabbitMq = new ContainerBuilder($"{image.Registry}/{image.Image}:{image.Tag}")
            .WithNetwork(_network)
            .WithEntrypoint("/bin/sh")
            .WithCommand([.. args])
            .WithEnvironment(CoworkeeApp.RabbitMqConfVariable, conf)
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "guest")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", Password)
            .WithPortBinding(15672, true)
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
            .Build();
        await _network.CreateAsync();
        await _keys.StartAsync();
        await _rabbitMq.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _rabbitMq.DisposeAsync();
        await _keys.DisposeAsync();
        await _network.DisposeAsync();
        _key.Dispose();
        Directory.Delete(_jwks, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Uri Management => new($"http://{_rabbitMq.Hostname}:{_rabbitMq.GetMappedPublicPort(15672)}/");

    [Fact]
    public async Task The_management_ui_offers_the_sign_on_of_the_auth_server()
    {
        using var http = new HttpClient { BaseAddress = Management };

        // the settings the UI starts its sign-in with (oidc-client-ts in the browser)
        var script = await http.GetStringAsync("js/oidc-oauth/bootstrap.js", Ct);
        var settings = JsonNode.Parse(SettingsCall().Match(script).Groups[1].Value)!;

        settings["oauth_enabled"]!.GetValue<bool>().ShouldBeTrue();
        settings["oauth_client_id"]!.GetValue<string>().ShouldBe("demo-rabbitmq");
        settings["oauth_scopes"]!.GetValue<string>().ShouldBe("openid profile email rabbitmq-admin");
        settings["oauth_resource_servers"]!["rabbitmq"]!["oauth_provider_url"]!.GetValue<string>().ShouldBe("https://localhost:8180");
    }

    [Fact]
    public async Task A_token_with_the_admin_scope_for_rabbitmq_makes_an_administrator_and_others_are_refused()
    {
        (await WhoAmIAsync(Token("rabbitmq", "openid profile email rabbitmq-admin"))).ShouldSatisfyAllConditions(
            response => response.StatusCode.ShouldBe(HttpStatusCode.OK),
            response => JsonNode.Parse(response.Content.ReadAsStringAsync(Ct).Result)!["tags"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldContain("administrator"),
            response => JsonNode.Parse(response.Content.ReadAsStringAsync(Ct).Result)!["name"]!.GetValue<string>().ShouldBe("admin@demo.test"));

        // the token of another client: the user only, or for the app's api
        (await WhoAmIAsync(Token("rabbitmq", "openid profile email"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await WhoAmIAsync(Token("demo_api", "openid profile email rabbitmq-admin"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_services_still_connect_with_user_and_password()
    {
        var factory = new ConnectionFactory { Uri = new Uri($"amqp://guest:{Password}@{_rabbitMq.Hostname}:{_rabbitMq.GetMappedPublicPort(5672)}") };

        await using var connection = await factory.CreateConnectionAsync(Ct);

        connection.IsOpen.ShouldBeTrue();
    }

    private async Task<HttpResponseMessage> WhoAmIAsync(string token)
    {
        using var http = new HttpClient { BaseAddress = Management };
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/whoami");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await http.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }

    // shaped like the access tokens of the auth server (OpenIddict): typ at+jwt, kid, one audience, the scopes as one string
    private string Token(string audience, string scope)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", kid = "k1", typ = "at+jwt" }));
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = "https://localhost:8180/", sub = Guid.NewGuid().ToString(), email = "admin@demo.test", aud = audience, scope, iat = now, nbf = now, exp = now + 600,
            client_id = "demo-rabbitmq",
        }));
        var signature = Base64Url(_key.SignData(Encoding.ASCII.GetBytes($"{header}.{payload}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        return $"{header}.{payload}.{signature}";
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [GeneratedRegex(@"set_oauth_settings\((\{.*?\})\);")]
    private static partial Regex SettingsCall();

    [GeneratedRegex("auth_oauth2.jwks_uri = [^;]*")]
    private static partial Regex JwksLine();
}
