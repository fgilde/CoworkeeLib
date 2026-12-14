using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;

namespace Coworkee.AuthServer.Tests;

public sealed class SignInMethodRulesTests
{
    private static readonly string[] Available = ["keycloak", "trusted"];

    [Theory]
    // nothing new stored: the login mode (stored, else configured) as before
    [InlineData(null, LoginMode.Internal, LoginMode.Both, null, true, "", false)]
    [InlineData(null, LoginMode.External, LoginMode.Both, null, false, "keycloak,trusted", false)]
    [InlineData(null, LoginMode.Both, LoginMode.Internal, null, true, "keycloak,trusted", false)]
    [InlineData(null, null, LoginMode.External, null, false, "keycloak,trusted", false)]
    // a stored selection wins over the login mode
    [InlineData("", LoginMode.Internal, LoginMode.Both, null, true, "keycloak,trusted", false)]
    [InlineData("password,trusted", LoginMode.External, LoginMode.Both, null, true, "trusted", false)]
    [InlineData("trusted", null, LoginMode.Both, null, false, "trusted", false)]
    [InlineData(" Trusted ,KEYCLOAK", null, LoginMode.Both, null, false, "keycloak,trusted", false)]
    // nothing of the selection works: the password stays on
    [InlineData("github", null, LoginMode.Both, null, true, "", true)]
    // the operator's override wins over everything stored
    [InlineData("trusted", null, LoginMode.Both, LoginMode.Internal, true, "", false)]
    [InlineData("password", null, LoginMode.Both, LoginMode.Both, true, "keycloak,trusted", false)]
    [InlineData("password", LoginMode.Internal, LoginMode.Both, LoginMode.External, false, "keycloak,trusted", false)]
    public void Resolves_the_methods(string? stored, LoginMode? legacy, LoginMode configured, LoginMode? forced, bool password, string schemes, bool passwordForced)
    {
        var methods = SignInMethodRules.Resolve(Available, stored, legacy, configured, forced);

        methods.Password.ShouldBe(password);
        string.Join(',', methods.Schemes).ShouldBe(schemes);
        methods.PasswordForced.ShouldBe(passwordForced);
    }

    [Fact]
    public void Without_providers_only_the_password_signs_in_whatever_is_forced()
    {
        var methods = SignInMethodRules.Resolve([], "keycloak", LoginMode.External, LoginMode.External, LoginMode.External);

        methods.Password.ShouldBeTrue();
        methods.Schemes.ShouldBeEmpty();
        methods.PasswordForced.ShouldBeFalse();
        methods.Mode.ShouldBe(LoginMode.Internal);
    }

    [Fact]
    public void The_mode_names_what_the_page_shows()
    {
        new SignInMethodSet(true, ["keycloak"], false).Mode.ShouldBe(LoginMode.Both);
        new SignInMethodSet(false, ["keycloak"], false).Mode.ShouldBe(LoginMode.External);
        new SignInMethodSet(true, [], false).Mode.ShouldBe(LoginMode.Internal);
        new SignInMethodSet(true, ["Keycloak"], false).Offers("keycloak").ShouldBeTrue();
        new SignInMethodSet(true, ["keycloak"], false).Offers("trusted").ShouldBeFalse();
    }

    [Fact]
    public void Parse_reads_trimmed_lower_case_distinct_keys() =>
        SignInMethodRules.Parse(" Password, keycloak ,,KEYCLOAK ").ShouldBe(["password", "keycloak"]);

    [Fact]
    public void Format_writes_nothing_when_everything_is_on()
    {
        SignInMethodRules.Format(true, ["keycloak", "trusted"], Available).ShouldBe("");
        SignInMethodRules.Format(false, ["trusted"], Available).ShouldBe("trusted");
        SignInMethodRules.Format(true, ["trusted"], Available).ShouldBe("password,trusted");
        SignInMethodRules.Format(false, ["keycloak", "trusted"], Available).ShouldBe("keycloak,trusted");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" password , keycloak,,entra-id ", null)]
    [InlineData("password,Bad Key", "Bad Key is no sign-in method: use password or the scheme of a sign-in provider.")]
    [InlineData("PASSWORD,KEYCLOAK,AzureAD,my_idp,corp.sso", null)]
    [InlineData("x", "x is no sign-in method: use password or the scheme of a sign-in provider.")]
    [InlineData("1st", "1st is no sign-in method: use password or the scheme of a sign-in provider.")]
    public void Malformed_keys_are_named_by_the_contracts(string? value, string? problem)
    {
        SignInMethodKeys.Problem(value).ShouldBe(problem);
        SignInMethodRules.CheckFormat(value).ShouldBe(problem);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("password", null)]
    [InlineData("trusted,keycloak", null)]
    [InlineData("nope", "There is no sign-in method nope.")]
    [InlineData("password,nope", "There is no sign-in method nope.")]
    [InlineData("Bad Key", "Bad Key is no sign-in method: use password or the scheme of a sign-in provider.")]
    public void Check_refuses_unknown_and_malformed_keys(string? value, string? message) =>
        SignInMethodRules.Check(value, Available).ShouldBe(message);

    [Fact]
    public void Check_refuses_a_selection_without_a_working_method()
    {
        SignInMethodRules.Check(",", Available).ShouldBe("Keep at least one way to sign in.");
        SignInMethodRules.Check("keycloak", []).ShouldBe("There is no sign-in method keycloak.");
        SignInMethodRules.Check("password", []).ShouldBeNull();
    }
}
