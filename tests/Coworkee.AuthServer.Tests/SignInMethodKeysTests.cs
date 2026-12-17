using Coworkee.Contracts.Configuration;

namespace Coworkee.AuthServer.Tests;

/// <summary>The selection rules of the contracts that the auth server and the admin page share (there is no test project for the contracts alone).</summary>
public sealed class SignInMethodKeysTests
{
    private static readonly string[] Available = ["keycloak", "github"];

    [Theory]
    [InlineData(null, new string[0])]
    [InlineData("", new string[0])]
    [InlineData(" , ", new string[0])]
    [InlineData("password,github", new[] { "password", "github" })]
    [InlineData(" Password, GitHub ,,github,KEYCLOAK ", new[] { "password", "github", "keycloak" })]
    public void Parse_reads_trimmed_lower_case_distinct_keys(string? value, string[] keys) => SignInMethodKeys.Parse(value).ShouldBe(keys);

    [Theory]
    // all on is empty, so providers added later are on as well; the case of the schemes does not matter
    [InlineData(true, new[] { "keycloak", "github" }, "")]
    [InlineData(true, new[] { "GitHub", "KEYCLOAK" }, "")]
    [InlineData(true, new[] { "keycloak" }, "password,keycloak")]
    [InlineData(false, new[] { "keycloak", "github" }, "keycloak,github")]
    [InlineData(false, new[] { "GitHub" }, "github")]
    [InlineData(true, new string[0], "password")]
    public void Format_writes_the_selection_in_order_and_nothing_when_all_are_on(bool password, string[] schemes, string value) =>
        SignInMethodKeys.Format(password, schemes, Available).ShouldBe(value);

    [Fact]
    public void Without_providers_the_password_alone_is_all() => SignInMethodKeys.Format(true, [], []).ShouldBe("");

    [Theory]
    [InlineData("keycloak", true)]
    [InlineData("entra-id", true)]
    [InlineData("Company", false)]
    [InlineData("my_idp", false)]
    [InlineData("corp.sso", false)]
    [InlineData("password", false)]
    [InlineData("x", false)]
    public void A_new_scheme_is_lower_case_with_letters_digits_and_hyphens(string scheme, bool valid)
    {
        SignInMethodKeys.IsNewScheme(scheme).ShouldBe(valid);
        // every new scheme is a valid key; the configuration's may be anything that worked before
        SignInMethodKeys.IsValid(scheme).ShouldBeTrue();
    }

    [Fact]
    public void A_formatted_selection_reads_back_as_its_keys() =>
        SignInMethodKeys.Parse(SignInMethodKeys.Format(true, ["GitHub"], Available)).ShouldBe(["password", "github"]);
}
