using System.ComponentModel.DataAnnotations;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Users.Fields;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>User fields declared in code (<c>AddUserFields</c>) and merged with the rows of the admin page.</summary>
public sealed class UserFieldsBuilderTests
{
    private enum Plan
    {
        [Display(Name = "Gold plan")]
        Gold,
        Silver,
    }

    private static UserFieldOptions Options(Action<UserFieldsBuilder> configure)
    {
        var services = new ServiceCollection();
        services.AddUserFields(configure);
        return services.BuildServiceProvider().GetRequiredService<IOptions<UserFieldOptions>>().Value;
    }

    private static UserFieldSet Merge(UserFieldOptions options, bool requireAddress = false, params UserField[] rows) =>
        UserFieldMerge.Merge(options, rows, new RegistrationOptions { RequireAddress = requireAddress });

    private static IEnumerable<string> Asked(UserFieldSet set, UserFieldStep step) =>
        set.Active.Where(f => f.Step == step && f.Registration != UserFieldRegistration.Hidden).Select(f => f.Key);

    [Fact]
    public void The_realtime_two_step_registration_is_expressible_from_code()
    {
        var options = Options(fields => fields
            .BuiltIn("firstName").OnRegistration(UserFieldStep.Account)
            .BuiltIn("lastName").OnRegistration(UserFieldStep.Account)
            .Text("company", "Company").MaxLength(100).OnRegistration()
            .Text("jobTitle", "Job title").MaxLength(100).OnRegistration()
            .Text("location", "Location").MaxLength(100).OnRegistration()
            .BuiltIn("country").Type(UserFieldType.Country).OnRegistration().Order(125)
            .BuiltIn("phoneNumber").OnRegistration().Order(126)
            .Consent("termsAgreed", "I agree to the [terms of use] and the processing of my data per the privacy policy.", link: "/terms", version: 1).Required().OnRegistration()
            .Consent("marketingOpt", "I agree to receive marketing communication.").OnRegistration());

        var set = Merge(options);

        Asked(set, UserFieldStep.Account).ShouldBe(["firstName", "lastName"]);
        Asked(set, UserFieldStep.Profile).ShouldBe(["company", "jobTitle", "location", "country", "phoneNumber", "termsAgreed", "marketingOpt"]);
        var terms = set.Find("termsAgreed")!;
        (terms.Required, terms.Registration, terms.Link).ShouldBe((true, UserFieldRegistration.Required, "/terms"));
        var marketing = set.Find("marketingOpt")!;
        (marketing.Required, marketing.Registration).ShouldBe((false, UserFieldRegistration.Optional));
        set.Find("country")!.Type.ShouldBe(UserFieldType.Country);
        set.Find("lastName")!.Registration.ShouldBe(UserFieldRegistration.Required);
        set.Find("lastName")!.RequiredMessage.ShouldBe("Enter your last name.");
    }

    [Fact]
    public void Modifiers_apply_to_the_last_field_and_labels_default_to_the_key()
    {
        var options = Options(fields => fields.Text("jobTitle").Text("company").Required().OnRegistration().Description("Where you work"));

        options.Fields[0].Label.ShouldBe("Job title");
        options.Fields[0].Registration.ShouldBe(UserFieldRegistration.Hidden);
        options.Fields[0].Order.ShouldBe(100);
        options.Fields[1].Order.ShouldBe(110);
        options.Fields[1].Registration.ShouldBe(UserFieldRegistration.Required);
        options.Fields[1].Description.ShouldBe("Where you work");
        options.Fields.ShouldAllBe(f => f.Source == UserFieldSource.Code);
    }

    [Fact]
    public void Several_calls_add_up()
    {
        var services = new ServiceCollection();
        services.AddUserFields(fields => fields.Text("company"));
        services.AddUserFields(fields => fields.Number("seats").Range(1, 100));

        var options = services.BuildServiceProvider().GetRequiredService<IOptions<UserFieldOptions>>().Value;

        options.Fields.Select(f => (f.Key, f.Order)).ShouldBe([("company", 100), ("seats", 110)]);
        (options.Fields[1].Min, options.Fields[1].Max).ShouldBe((1m, 100m));
    }

    [Fact]
    public void Choice_from_an_enum_takes_its_names_and_display_names()
    {
        var options = Options(fields => fields.Choice<Plan>("plan").Choice("size", "Size", "S", "M"));

        options.Fields[0].Choices.ShouldBe([new UserFieldChoice("Gold", "Gold plan"), new UserFieldChoice("Silver", "Silver")]);
        options.Fields[1].Choices.ShouldBe([new UserFieldChoice("S", "S"), new UserFieldChoice("M", "M")]);
    }

    [Fact]
    public void Only_country_changes_type_and_only_between_text_and_country()
    {
        var builder = new UserFieldsBuilder(new UserFieldOptions());

        Should.Throw<InvalidOperationException>(() => builder.BuiltIn("firstName").Type(UserFieldType.Country))
            .Message.ShouldBe("Only the built-in field country can change its type, between Text and Country.");
        Should.Throw<InvalidOperationException>(() => builder.BuiltIn("country").Type(UserFieldType.Number));
        Should.Throw<InvalidOperationException>(() => builder.Text("company").Type(UserFieldType.Country));
        builder.BuiltIn("country").Type(UserFieldType.Country).Type(UserFieldType.Text);
    }

    [Theory]
    [InlineData("Company")]
    [InlineData("company")]
    [InlineData("firstName")]
    [InlineData("email")]
    [InlineData("claim")]
    [InlineData("range")]
    [InlineData("nope")]
    [InlineData("version")]
    [InlineData("choices")]
    [InlineData("shared")]
    public void Startup_names_the_bad_declaration(string bad)
    {
        var services = new ServiceCollection();
        services.AddUserFields(fields =>
        {
            fields.Text("company");
            _ = bad switch
            {
                "claim" => fields.Text("badge").Claim("email"),
                "range" => fields.Number("seats").Range(5, 1),
                "nope" => fields.BuiltIn("nope"),
                "version" => fields.Consent("terms", "Terms", version: 0),
                "choices" => fields.Choice("plan", "Plan"),
                "shared" => fields.Text("badge").Claim("badge_no").Text("pass").Claim("badge_no"),
                _ => fields.Text(bad),
            };
        });

        var options = services.BuildServiceProvider().GetRequiredService<IOptions<UserFieldOptions>>();

        var error = Should.Throw<OptionsValidationException>(() => options.Value);
        error.Message.ShouldContain(bad switch
        {
            "claim" => "'badge'",
            "range" => "'seats'",
            "nope" => "\"nope\"",
            "version" => "'terms'",
            "choices" => "'plan'",
            "shared" => "'badge' and 'pass' share the claim 'badge_no'",
            _ => $"'{bad}'",
        });
    }

    [Fact]
    public void Reserved_keys_are_the_columns_of_the_users_and_their_import()
    {
        UserFieldKeys.Reserved.ShouldContain("email");
        UserFieldKeys.Reserved.ShouldContain("userName");
        UserFieldKeys.Reserved.ShouldContain("isActive");
        UserFieldKeys.Reserved.ShouldContain("roles");
        UserFieldKeys.Reserved.ShouldContain("groups");
        UserFieldKeys.Reserved.ShouldNotContain("firstName");
        UserFieldKeys.Reserved.ShouldNotContain("company");
    }

    [Fact]
    public void Overrides_replace_only_overridable_values_and_empty_claim_removes_it()
    {
        var options = Options(fields => fields.Text("company", "Company").Claim("company"));

        var entry = Merge(options, false, new UserField { Key = "company", Source = UserFieldSource.Code, Label = "Firm", Type = UserFieldType.Number, Claim = "" })
            .Entries.Single(e => e.Field.Key == "company");

        entry.Field.Label.ShouldBe("Firm");
        entry.Field.Type.ShouldBe(UserFieldType.Text);
        entry.Field.Claim.ShouldBeNull();
        entry.Overridden.ShouldBe(["Label", "Claim"]);
        entry.Default!.Label.ShouldBe("Company");
        entry.Default.Claim.ShouldBe("company");
    }

    [Fact]
    public void Asking_existing_users_is_declared_in_code_and_changed_by_the_admin()
    {
        var options = Options(fields => fields.Consent("terms", "I agree to the terms.").Required().AskExistingUsers(false));
        Merge(options, false).Entries.Single(e => e.Field.Key == "terms").Field.AskExistingUsers.ShouldBeFalse();

        var entry = Merge(options, false, new UserField { Key = "terms", Source = UserFieldSource.Code, AskExistingUsers = true })
            .Entries.Single(e => e.Field.Key == "terms");

        entry.Field.AskExistingUsers.ShouldBeTrue();
        entry.Overridden.ShouldBe(["AskExistingUsers"]);
        entry.Default!.AskExistingUsers.ShouldBeFalse();
    }

    [Fact]
    public void Ui_rows_are_full_fields_and_archived_ones_leave_the_active_list()
    {
        var set = Merge(new UserFieldOptions(), false,
            new UserField
            {
                Key = "badge", Source = UserFieldSource.Ui, Label = "Badge", Type = UserFieldType.Choice, Choices = [new("a", "A")], Order = 5,
                Registration = UserFieldRegistration.Optional, Profile = UserFieldProfile.ReadOnly, Claim = "badge",
            },
            new UserField { Key = "old", Source = UserFieldSource.Ui, Label = "Old", Type = UserFieldType.Text, ArchivedAt = DateTimeOffset.UtcNow },
            new UserField { Key = "gone", Source = UserFieldSource.Code, Label = "Code field removed from the code" });

        var badge = set.Find("badge")!;
        (badge.Type, badge.Choices.Count, badge.Order, badge.Registration, badge.Profile, badge.Claim, badge.Source)
            .ShouldBe((UserFieldType.Choice, 1, 5, UserFieldRegistration.Optional, UserFieldProfile.ReadOnly, "badge", UserFieldSource.Ui));
        set.Entries.Single(e => e.Field.Key == "badge").Default.ShouldBeNull();
        set.Find("old").ShouldBeNull();
        set.Entries.Single(e => e.Field.Key == "old").Archived.ShouldBeTrue();
        set.Entries.ShouldNotContain(e => e.Field.Key == "gone");
        set.Active.Select(f => f.Key).ShouldBe(["firstName", "lastName", "badge", "phoneNumber", "street", "zipCode", "city", "country"]);
    }

    [Fact]
    public void Require_address_drives_the_address_fields_unless_overridden()
    {
        Merge(new UserFieldOptions(), requireAddress: true).Find("street")!.Registration.ShouldBe(UserFieldRegistration.Required);
        Merge(new UserFieldOptions(), requireAddress: false).Find("street")!.Registration.ShouldBe(UserFieldRegistration.Hidden);
        Merge(new UserFieldOptions(), true, new UserField { Key = "street", Source = UserFieldSource.BuiltIn, Registration = UserFieldRegistration.Optional })
            .Find("street")!.Registration.ShouldBe(UserFieldRegistration.Optional);
    }
}
