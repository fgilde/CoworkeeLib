using System.Text.Json;
using Coworkee.Mailing;

namespace Coworkee.Mailing.Tests;

/// <summary>The model of a template: any object graph ends, also entities whose navigations point back.</summary>
public sealed class TemplateScriptTests
{
    private sealed class Customer
    {
        public string Name { get; set; } = "Acme";

        public List<Move> Moves { get; } = [];
    }

    private sealed class Move
    {
        public string Number { get; set; } = "M-1";

        public DateOnly Date { get; set; } = new(2026, 12, 19);

        public Customer? Customer { get; set; }

        public Move? Self => this;
    }

    private sealed class Chain
    {
        public int Level { get; init; }

        public Chain? Next { get; init; }
    }

    [Fact]
    public async Task A_graph_that_refers_back_renders_and_leaves_the_way_back_out()
    {
        var customer = new Customer();
        var move = new Move { Customer = customer };
        customer.Moves.Add(move);
        customer.Moves.Add(new Move { Number = "M-2", Customer = customer });

        var model = TemplateScript.Model(new { move }, escape: true);

        var text = await TemplateScript.RenderAsync(
            "{{ move.number }} {{ move.date }} {{ move.customer.name }}: {{ for m in move.customer.moves }}{{ m.number }}:{{ m.customer == null }} {{ end }}{{ move.self.number }}", model);
        // the move inside its customer's moves is the one it is inside: there with its plain values (no customer), its sibling with the customer's
        text.ShouldStartWith("M-1 ");
        text.ShouldEndWith(" Acme: M-1:true M-2:false M-1");
        // a date is a value, not an object of its parts
        text.ShouldNotContain("day_of_week", Case.Insensitive);
    }

    private readonly struct Point
    {
        public static Point Origin => default;

        public int X { get; init; }
    }

    [Fact]
    public async Task Static_members_are_no_part_of_a_value()
    {
        // DateOnly.MinValue, TimeOnly.MinValue, Point.Origin: each a value of its own type with the same static member, without end
        var model = TemplateScript.Model(new { day = new DateOnly(2026, 12, 8), time = new TimeOnly(9, 30), point = new Point { X = 3 } }, escape: false);
        (await TemplateScript.RenderAsync("{{ point.x }} {{ point.origin }}", model)).ShouldBe("3 ");
        model["day"].ShouldBe(new DateOnly(2026, 12, 8));
        model["time"].ShouldBe(new TimeOnly(9, 30));
    }

    [Fact]
    public void A_chain_deeper_than_the_limit_ends_there()
    {
        Chain? chain = null;
        for (var level = 100; level >= 0; level--)
        {
            chain = new Chain { Level = level, Next = chain };
        }

        var model = TemplateScript.Model(chain!, escape: false);
        var depth = 0;
        for (var current = model; current["next"] is Scriban.Runtime.ScriptObject next; current = next)
        {
            depth++;
        }

        depth.ShouldBe(TemplateScript.MaxDepth);
    }

    [Fact]
    public async Task Json_is_as_deep_as_it_is()
    {
        var json = JsonDocument.Parse("""{"a":{"b":{"c":{"d":{"e":{"f":{"g":{"h":{"i":{"j":"deep"}}}}}}}}}}""").RootElement;
        (await TemplateScript.RenderAsync("{{ a.b.c.d.e.f.g.h.i.j }}", TemplateScript.Model(json, escape: false))).ShouldBe("deep");
    }
}
