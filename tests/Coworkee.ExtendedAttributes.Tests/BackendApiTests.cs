using System.Net.Http.Json;
using Coworkee.Application;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.ExtendedAttributes;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.ExtendedAttributes.Tests;

public sealed class BackendApiTests(AttributesApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private Guid _note;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _note = await app.AddNoteAsync(_setup.TenantId);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_kind_of_value_round_trips_in_its_column()
    {
        await RoundTripAsync("Name", "Ada", ExtendedAttributeType.Text);
        await RoundTripAsync("Pages", 12, ExtendedAttributeType.Decimal);
        await RoundTripAsync("Big", 9_000_000_000L, ExtendedAttributeType.Decimal);
        await RoundTripAsync("Ratio", 1.5, ExtendedAttributeType.Decimal);
        await RoundTripAsync("Price", 12.34m, ExtendedAttributeType.Decimal);
        await RoundTripAsync("Rate", 0.123456789m, ExtendedAttributeType.Decimal);
        await RoundTripAsync("Share", -98765.4321m, ExtendedAttributeType.Decimal);
        await RoundTripAsync("Due", new DateTimeOffset(2026, 12, 4, 10, 30, 0, TimeSpan.FromHours(2)), ExtendedAttributeType.DateTime);
        await RoundTripAsync("Seen", new DateTime(2026, 12, 4, 8, 30, 0, DateTimeKind.Utc), ExtendedAttributeType.DateTime);
        await RoundTripAsync("Day", new DateOnly(2026, 12, 4), ExtendedAttributeType.DateTime);
        await RoundTripAsync("Done", true, ExtendedAttributeType.Json);
        await RoundTripAsync("Ref", Guid.CreateVersion7(), ExtendedAttributeType.Json);
        await RoundTripAsync("Level", DayOfWeek.Friday, ExtendedAttributeType.Json);
        await RoundTripAsync("Tags", new List<string> { "a", "b" }, ExtendedAttributeType.Json, (a, b) => a.SequenceEqual(b));
        await RoundTripAsync("Address", new Address("Main St 1", "Berlin"), ExtendedAttributeType.Json);

        // a date without a kind counts as UTC; stored values convert to related types
        await RunAsync(a => a.SetAsync(typeof(Note), _note, "Local", new DateTime(2026, 12, 4, 8, 30, 0)));
        (await RunAsync(a => a.GetAsync<DateTime>(typeof(Note), _note, "Local"))).ShouldBe(new DateTime(2026, 12, 4, 8, 30, 0, DateTimeKind.Utc));
        (await RunAsync(a => a.GetAsync<int?>(typeof(Note), _note, "Price"))).ShouldBe(12);
        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "Pages"))).ShouldBe("12");
        (await RunAsync(a => a.GetAsync<object>(typeof(Note), _note, "Name"))).ShouldBe("Ada");
        (await RunAsync(a => a.GetAsync<int?>(typeof(Note), _note, "Missing"))).ShouldBeNull();
        (await RunAsync(a => a.GetAsync<int>(typeof(Note), _note, "pages"))).ShouldBe(12);

        // what the client's editor and the HTTP API see
        var dtos = (await app.As(_setup.AdminUserId, _setup.TenantId).GetFromJsonAsync<List<ExtendedAttributeDto>>($"/api/v1/attributes/Notes/{_note}", Ct))!;
        dtos.Single(d => d.Key == "Done").Json.ShouldBe("true");
        dtos.Single(d => d.Key == "Address").Json.ShouldBe("""{"street":"Main St 1","city":"Berlin"}""");
        dtos.Single(d => d.Key == "Pages").GetValue<int>().ShouldBe(12);
        // the column's 18 places do not show as trailing zeros
        (await app.As(_setup.AdminUserId, _setup.TenantId).GetStringAsync($"/api/v1/attributes/Notes/{_note}", Ct)).ShouldContain("\"decimal\":12,");
    }

    [Fact]
    public async Task Setting_one_key_keeps_the_other_attributes_and_the_rows_details()
    {
        var saved = await (await app.As(_setup.AdminUserId, _setup.TenantId).PutAsJsonAsync($"/api/v1/attributes/Notes/{_note}", new SaveExtendedAttributesRequest([
            new ExtendedAttributeDto { Key = "Pages", Type = ExtendedAttributeType.Decimal, Decimal = 1, Group = "Print", Description = "Page count" },
            new ExtendedAttributeDto { Key = "Color", Type = ExtendedAttributeType.Text, Text = "red" },
        ]), Ct)).Content.ReadFromJsonAsync<List<ExtendedAttributeDto>>(Ct);

        var note = new Note { Text = "x", TenantId = _setup.TenantId };
        typeof(Note).GetProperty(nameof(Note.Id))!.SetValue(note, _note);
        await RunAsync(a => a.SetAsync(note, "pages", 2));

        var all = await RunAsync(a => a.GetAllAsync(note));
        all.Count.ShouldBe(2);
        all["Pages"].Id.ShouldBe(saved!.Single(d => d.Key == "Pages").Id);
        (all["Pages"].Decimal, all["Pages"].Group, all["Pages"].Description).ShouldBe((2m, "Print", "Page count"));
        all["color"].Text.ShouldBe("red");

        // a different type replaces the value of the old one
        await RunAsync(a => a.SetAsync(note, "Pages", "two"));
        var pages = (await RunAsync(a => a.GetAllAsync(note)))["Pages"];
        (pages.Type, pages.Text, pages.Decimal).ShouldBe((ExtendedAttributeType.Text, "two", (decimal?)null));
    }

    [Fact]
    public async Task Remove_and_null_delete_the_key()
    {
        await RunAsync(async a =>
        {
            await a.SetAsync(typeof(Note), _note, "A", "1");
            await a.SetAsync(typeof(Note), _note, "B", "2");
        });

        // removed and set again before saving: the row stays (one unique key)
        await RunAsync(async a =>
        {
            (await a.RemoveAsync(typeof(Note), _note, "B")).ShouldBeTrue();
            (await a.GetAsync<string>(typeof(Note), _note, "B")).ShouldBeNull();
            await a.SetAsync(typeof(Note), _note, "b", "3");
        });
        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "B"))).ShouldBe("3");

        (await RunAsync(a => a.RemoveAsync(typeof(Note), _note, "a"))).ShouldBeTrue();
        (await RunAsync(a => a.RemoveAsync(typeof(Note), _note, "A"))).ShouldBeFalse();
        await RunAsync(a => a.SetAsync<string>(typeof(Note), _note, "B", null));

        (await RunAsync(a => a.GetAllAsync(typeof(Note), _note))).ShouldBeEmpty();
        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "A"))).ShouldBeNull();
    }

    [Fact]
    public async Task Many_entities_are_read_with_one_call()
    {
        var second = await app.AddNoteAsync(_setup.TenantId);
        var third = await app.AddNoteAsync(_setup.TenantId);
        await RunAsync(async a =>
        {
            await a.SetAsync(typeof(Note), _note, "Color", "red");
            await a.SetAsync(typeof(Note), second, "color", "blue");
            await a.SetAsync(typeof(Note), third, "Size", 3);
        });

        var colors = await RunAsync(a => a.GetManyAsync<string>(typeof(Note), [_note, second, third, _note], "COLOR"));

        colors.Count.ShouldBe(2);
        (colors[_note], colors[second]).ShouldBe(("red", "blue"));
        colors.ContainsKey(third).ShouldBeFalse();
        (await RunAsync(a => a.GetManyAsync<int>(typeof(Note), [], "Size"))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Unregistered_types_and_bad_keys_are_refused()
    {
        var error = await Should.ThrowAsync<InvalidOperationException>(() => RunAsync(a => a.GetAsync<string>(typeof(Address), _note, "A")));
        error.Message.ShouldContain("AddExtendedAttributes<Address>");
        await Should.ThrowAsync<ArgumentException>(() => RunAsync(a => a.SetAsync(typeof(Note), _note, " ", 1)));
        await Should.ThrowAsync<ArgumentException>(() => RunAsync(a => a.SetAsync(typeof(Note), _note, new string('k', 101), 1)));
    }

    [Fact]
    public async Task Tenants_do_not_see_each_others_attributes()
    {
        var otherTenant = Guid.CreateVersion7();
        await RunAsync(a => a.SetAsync(typeof(Note), _note, "Color", "red"));

        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "Color"), otherTenant)).ShouldBeNull();
        (await RunAsync(a => a.GetManyAsync<string>(typeof(Note), [_note], "Color"), otherTenant)).ShouldBeEmpty();
        (await RunAsync(a => a.RemoveAsync(typeof(Note), _note, "Color"), otherTenant)).ShouldBeFalse();
        await RunAsync(a => a.SetAsync(typeof(Note), _note, "Color", "green"), otherTenant);

        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "Color"))).ShouldBe("red");
        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "Color"), otherTenant)).ShouldBe("green");
    }

    [Fact]
    public async Task Inside_a_command_the_pipeline_saves_and_pending_changes_count()
    {
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, _setup.TenantId)))
        await using (var scope = app.App.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new TagNoteCommand(_note), Ct);
            result.Value.ShouldBe("blue");
        }

        (await RunAsync(a => a.GetAllAsync(typeof(Note), _note))).Keys.ShouldBe(["color"]);
        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "Color"))).ShouldBe("blue");

        // without saving nothing is written
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, _setup.TenantId)))
        await using (var scope = app.App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IExtendedAttributes>().SetAsync(typeof(Note), _note, "Color", "black", Ct);
        }

        (await RunAsync(a => a.GetAsync<string>(typeof(Note), _note, "Color"))).ShouldBe("blue");
    }

    private async Task RoundTripAsync<T>(string key, T value, ExtendedAttributeType type, Func<T, T, bool>? equal = null)
    {
        await RunAsync(a => a.SetAsync(typeof(Note), _note, key, value));
        var read = await RunAsync(a => a.GetAsync<T>(typeof(Note), _note, key));
        (equal?.Invoke(read!, value) ?? Equals(read, value)).ShouldBeTrue($"{key}: {read} is not {value}");
        (await RunAsync(a => a.GetAllAsync(typeof(Note), _note)))[key].Type.ShouldBe(type);
    }

    private Task RunAsync(Func<IExtendedAttributes, Task> work, Guid? tenantId = null) =>
        RunAsync(async a =>
        {
            await work(a);
            return true;
        }, tenantId);

    /// <summary>Like a background job: own scope, acting in the tenant, saving through the unit of work.</summary>
    private async Task<T> RunAsync<T>(Func<IExtendedAttributes, Task<T>> work, Guid? tenantId = null)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenantId ?? _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var result = await work(scope.ServiceProvider.GetRequiredService<IExtendedAttributes>());
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        return result;
    }
}

public sealed record Address(string Street, string City);

/// <summary>Sets, overwrites, removes and sets again in one unit of work; the pipeline saves once at the end.</summary>
public sealed record TagNoteCommand(Guid NoteId) : ICommand<Result<string>>;

internal sealed class TagNoteHandler(IExtendedAttributes attributes) : IHandler<TagNoteCommand, Result<string>>
{
    public async Task<Result<string>> HandleAsync(TagNoteCommand command, CancellationToken cancellationToken)
    {
        await attributes.SetAsync(typeof(Note), command.NoteId, "Color", "red", cancellationToken);
        await attributes.SetAsync(typeof(Note), command.NoteId, "Color", "green", cancellationToken);
        await attributes.SetAsync(typeof(Note), command.NoteId, "Temp", 1, cancellationToken);
        await attributes.RemoveAsync(typeof(Note), command.NoteId, "Temp", cancellationToken);
        await attributes.RemoveAsync(typeof(Note), command.NoteId, "Color", cancellationToken);
        await attributes.SetAsync(typeof(Note), command.NoteId, "color", "blue", cancellationToken);
        return (await attributes.GetAsync<string>(typeof(Note), command.NoteId, "Color", cancellationToken))!;
    }
}
