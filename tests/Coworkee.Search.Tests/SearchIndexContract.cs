using System.Text.Json.Nodes;

namespace Coworkee.Search.Tests;

/// <summary>What every engine has to do the same way; each engine runs it against its own container.</summary>
public abstract class SearchIndexContract
{
    protected static readonly SearchSchema Schema = new("tests-" + Guid.NewGuid().ToString("N")[..8], [
        new("tenant", SearchFieldType.Keyword),
        new("name", SearchFieldType.Text),
        new("color", SearchFieldType.Keyword),
        new("pages", SearchFieldType.Long),
        new("price", SearchFieldType.Double),
        new("due", SearchFieldType.Date),
        new("approved", SearchFieldType.Boolean),
        new("readers", SearchFieldType.Keyword),
        new("meta.client", SearchFieldType.Keyword),
    ]);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected abstract ISearchIndex Index { get; }

    /// <summary>Meilisearch has no fuzzy filters and refuses them.</summary>
    protected virtual bool FuzzyFilters => true;

    [Fact]
    public async Task Every_operator_filters_as_described()
    {
        var alias = await SeedAsync();

        async Task<string[]> Ids(params SearchFilter[] filters) => [.. (await Index.SearchAsync(alias, new SearchQuery { Filters = filters, Sort = [new("pages")] }, Ct)).Hits.Select(h => h.Id)];

        (await Ids(new SearchFilter("color", FilterOperator.HasValue))).ShouldBe(["a", "b", "c"]);
        (await Ids(new SearchFilter("color", FilterOperator.HasNoValue))).ShouldBe(["d"]);
        (await Ids(new SearchFilter("color", FilterOperator.Equals, ["red", "blue"]))).ShouldBe(["a", "b"]);
        (await Ids(new SearchFilter("color", FilterOperator.NotEquals, ["red"]))).ShouldBe(["b", "c", "d"]);
        (await Ids(new SearchFilter("name", FilterOperator.Contains, ["sun"]))).ShouldBe(["a", "c"]);
        (await Ids(new SearchFilter("name", FilterOperator.DoesNotContain, ["sun"]))).ShouldBe(["b", "d"]);
        if (FuzzyFilters)
        {
            (await Ids(new SearchFilter("color", FilterOperator.FuzzyEquals, ["grean"]))).ShouldBe(["c"]);
            (await Ids(new SearchFilter("name", FilterOperator.FuzzyContains, ["mountian"]))).ShouldBe(["b"]);
        }
        else
        {
            (await Should.ThrowAsync<SearchIndexException>(() => Ids(new SearchFilter("color", FilterOperator.FuzzyEquals, ["grean"])))).IsInvalidRequest.ShouldBeTrue();
            (await Should.ThrowAsync<SearchIndexException>(() => Ids(new SearchFilter("name", FilterOperator.FuzzyContains, ["mountian"])))).IsInvalidRequest.ShouldBeTrue();
        }
        (await Ids(new SearchFilter("pages", FilterOperator.GreaterThanOrEquals, ["20"]))).ShouldBe(["b", "c", "d"]);
        (await Ids(new SearchFilter("price", FilterOperator.LessThanOrEquals, ["9.5"]))).ShouldBe(["a", "b"]);
        (await Ids(new SearchFilter("due", FilterOperator.Between, ["2026-02-01", "2026-03-31"]))).ShouldBe(["b", "c"]);
        (await Ids(new SearchFilter("readers", FilterOperator.IdentifierEquals, ["u:1", "g:7"]))).ShouldBe(["a", "c"]);
        (await Ids(new SearchFilter("readers", FilterOperator.IdentifierNotEquals, ["u:1"]))).ShouldBe(["b", "c", "d"]);
        (await Ids(new SearchFilter("approved", FilterOperator.Equals, ["true"]), new SearchFilter("meta.client", FilterOperator.Equals, ["acme"]))).ShouldBe(["a"]);
    }

    [Fact]
    public async Task Full_text_facets_sorting_and_cursor_paging_work_together()
    {
        var alias = await SeedAsync();

        var any = await Index.SearchAsync(alias, new SearchQuery { Term = "sunny mountain", AllWords = false, TextFields = ["name"], Facets = ["color", "approved"] }, Ct);
        any.Hits.Select(h => h.Id).ShouldBe(["a", "b", "c"], ignoreOrder: true);
        any.Total.ShouldBe(3);
        any.Facets["color"].ShouldBe([new FacetValue("blue", 1), new FacetValue("green", 1), new FacetValue("red", 1)], ignoreOrder: true);
        (await Index.SearchAsync(alias, new SearchQuery { Term = "sunny beach", Exact = true, TextFields = ["name"] }, Ct)).Hits.Select(h => h.Id).ShouldBe(["a"]);
        (await Index.SearchAsync(alias, new SearchQuery { Term = "night", TextFields = ["name"] }, Ct)).Hits.Select(h => h.Id).ShouldBe(["d"]);
        (await Index.SearchAsync(alias, new SearchQuery { Term = "jpg", TextFields = ["name"] }, Ct)).Hits.Select(h => h.Id).ShouldBe(["d"]);

        var first = await Index.SearchAsync(alias, new SearchQuery { Sort = [new("pages", Descending: true)], Size = 3, Include = ["name"] }, Ct);
        first.Hits.Select(h => h.Id).ShouldBe(["d", "c", "b"]);
        first.Hits[0].Fields!["name"]!.GetValue<string>().ShouldBe("Night city NightCity.jpg");
        var next = await Index.SearchAsync(alias, new SearchQuery { Sort = [new("pages", Descending: true)], Size = 3, Cursor = first.Cursor }, Ct);
        next.Hits.Select(h => h.Id).ShouldBe(["a"]);
    }

    [Fact]
    public async Task Facet_selections_filter_hits_but_keep_their_own_values_countable()
    {
        var alias = await SeedAsync();

        var result = await Index.SearchAsync(alias, new SearchQuery
        {
            FacetFilters = [new("color", FilterOperator.Equals, ["red"]), new("approved", FilterOperator.Equals, ["true"])],
            Facets = ["color", "approved"],
        }, Ct);

        result.Hits.Select(h => h.Id).ShouldBe(["a"]);
        result.Facets["color"].ShouldBe([new FacetValue("red", 1), new FacetValue("green", 1)], ignoreOrder: true);
        result.Facets["approved"].ShouldBe([new FacetValue("true", 1)]);
    }

    [Fact]
    public async Task Wildcards_in_values_are_literal_and_foreign_cursors_are_refused()
    {
        var alias = await SeedAsync();

        (await Index.SearchAsync(alias, new SearchQuery { Filters = [new("name", FilterOperator.Contains, ["*"])] }, Ct)).Hits.ShouldBeEmpty();
        (await Index.SearchAsync(alias, new SearchQuery { Filters = [new("name", FilterOperator.Contains, ["\\"])] }, Ct)).Hits.ShouldBeEmpty();
        (await Should.ThrowAsync<SearchIndexException>(() => Index.SearchAsync(alias, new SearchQuery { Cursor = "not-a-cursor" }, Ct))).IsInvalidRequest.ShouldBeTrue();
        (await Should.ThrowAsync<SearchIndexException>(() => Index.SearchAsync(alias, new SearchQuery { Cursor = Convert.ToBase64String("[1,2,3,4,5]"u8.ToArray()) }, Ct))).IsInvalidRequest.ShouldBeTrue();
    }

    [Fact]
    public async Task Suggestions_find_prefixes_and_typos_within_the_filters()
    {
        var alias = await SeedAsync();

        (await Index.SuggestAsync(alias, "moun", ["name"], [], 10, Ct)).Select(h => h.Id).ShouldBe(["b"]);
        (await Index.SuggestAsync(alias, "sunyy", ["name"], [new("color", FilterOperator.Equals, ["green"])], 10, Ct)).Select(h => h.Id).ShouldBe(["c"]);
    }

    [Fact]
    public async Task Reindexing_swaps_the_alias_and_deletes_by_id_and_by_filter()
    {
        var alias = await SeedAsync();
        var fresh = await Index.CreateIndexAsync(Schema with { Alias = alias }, Ct);
        (await Index.UpsertAsync(fresh, [Doc("z", "Fresh start", "red", 1, 1, "2026-01-01", true, ["u:1"])], Ct)).ShouldBeEmpty();

        await Index.SwapAsync(alias, fresh, Ct);
        (await Index.SearchAsync(alias, new SearchQuery(), Ct)).Hits.Select(h => h.Id).ShouldBe(["z"]);

        await Index.UpsertAsync(alias, [Doc("y", "Other", "blue", 2, 2, "2026-01-02", false, []), Doc("x", "Third", "blue", 3, 3, "2026-01-03", false, [])], Ct);
        await Index.DeleteAsync(alias, ["z"], Ct);
        await Index.DeleteWhereAsync(alias, [new("color", FilterOperator.Equals, ["blue"]), new("pages", FilterOperator.GreaterThanOrEquals, ["3"])], Ct);
        (await Index.SearchAsync(alias, new SearchQuery(), Ct)).Hits.Select(h => h.Id).ShouldBe(["y"]);
    }

    protected async Task<string> SeedAsync()
    {
        var alias = Schema.Alias + "-" + Guid.NewGuid().ToString("N")[..6];
        await Index.EnsureAsync(Schema with { Alias = alias }, Ct);
        (await Index.UpsertAsync(alias, [
            Doc("a", "Sunny beach", "red", 10, 9.5, "2026-01-15", true, ["u:1"], "acme"),
            Doc("b", "Mountain lake", "blue", 20, 4, "2026-02-10", false, ["u:2"]),
            Doc("c", "Sunny meadow", "green", 30, 12, "2026-03-05", true, ["g:7"]),
            Doc("d", "Night city NightCity.jpg", null, 40, 20, "2026-04-01", false, []),
        ], Ct)).ShouldBeEmpty();
        return alias;
    }

    protected static SearchDocument Doc(string id, string name, string? color, long pages, double price, string due, bool approved, string[] readers, string? client = null)
    {
        var body = new JsonObject
        {
            ["tenant"] = "t1",
            ["name"] = name,
            ["pages"] = pages,
            ["price"] = price,
            ["due"] = due,
            ["approved"] = approved,
            ["readers"] = new JsonArray([.. readers.Select(r => (JsonNode)r)]),
        };
        if (color is not null)
        {
            body["color"] = color;
        }

        if (client is not null)
        {
            body["meta.client"] = client;
        }

        return new SearchDocument(id, body);
    }
}
