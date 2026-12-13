using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.Configuration;

namespace Coworkee.AuthServer.Tests;

public sealed class ExternalLoginOptionsTests
{
    [Fact]
    public void Helpers_add_typed_providers_under_their_scheme()
    {
        var options = new ExternalLoginOptions().AddGoogle("id", "s").AddEntraId("rohlig", "tid", "id2", "s2");

        var google = options.Providers["GOOGLE"];
        Assert.Equal(ExternalProviderType.Google, google.Type);
        Assert.Equal("Google", google.DisplayName);
        Assert.Equal("id", google.ClientId);
        var entra = options.Providers["rohlig"];
        Assert.Equal(ExternalProviderType.EntraId, entra.Type);
        Assert.Equal("tid", entra.TenantId);
    }

    [Fact]
    public void A_bound_provider_without_type_is_generic_openid_connect()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Providers:kc:Authority"] = "http://kc" }).Build();
        var options = configuration.Get<ExternalLoginOptions>()!;

        var provider = options.Providers["kc"];
        Assert.Equal(ExternalProviderType.OpenIdConnect, provider.Type);
        Assert.True(provider.Enabled);
        Assert.Equal(ExternalProviderOptions.DefaultScopes, provider.Scopes);
    }

    [Fact]
    public void Without_secrets_keeps_everything_else()
    {
        var provider = new ExternalProviderOptions { ClientId = "id", ClientSecret = "s", PrivateKey = "k", TenantId = "t" };

        var copy = provider.WithoutSecrets();

        Assert.Null(copy.ClientSecret);
        Assert.Null(copy.PrivateKey);
        Assert.Equal("id", copy.ClientId);
        Assert.Equal("t", copy.TenantId);
        Assert.Equal("s", provider.ClientSecret);
        Assert.Equal("k", provider.PrivateKey);
    }

    [Fact]
    public void Every_type_has_a_brand_with_icon_link_and_required_client_id()
    {
        foreach (var type in Enum.GetValues<ExternalProviderType>())
        {
            var brand = ExternalProviderBrands.For(type);
            Assert.Equal(type, brand.Type);
            Assert.False(string.IsNullOrWhiteSpace(brand.IconPath));
            Assert.StartsWith("https://", brand.HowToUrl);
            Assert.Contains(brand.Fields, f => f.Name == ExternalProviderFields.ClientId && f.Required);
        }
    }

    [Theory]
    [InlineData("password", true)]
    [InlineData("google", true)]
    [InlineData("my-sso-2", true)]
    [InlineData("a", false)]
    [InlineData("1abc", false)]
    [InlineData("Google", false)]
    [InlineData("a_b", false)]
    public void Sign_in_method_keys_are_password_or_a_scheme(string key, bool valid) => Assert.Equal(valid, SignInMethodKeys.IsValid(key));

    [Fact]
    public void Copy_look_copies_the_button_blocks()
    {
        var from = new NamedSignInDesign { ProviderButtons = ProviderButtons.IconOnly, ProviderButtonColors = ProviderButtonColors.Brand };
        var to = new SignInDesign();
        Assert.Null(to.ProviderButtons);
        Assert.Null(to.ProviderButtonColors);

        to.CopyLook(from);

        Assert.Equal(ProviderButtons.IconOnly, to.ProviderButtons);
        Assert.Equal(ProviderButtonColors.Brand, to.ProviderButtonColors);
    }
}
